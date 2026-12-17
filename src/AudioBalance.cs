// HyperPane - Designed by Nadhim Al.riyami
// Audio balance: measures loudness (EBU R128 through FFmpeg) and writes balanced copies to a "balanced" folder.
// Engine ported from GameAudioBalancer; the profile (platform, style, offsets, quality) lives in HyperPane's settings.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;

namespace HyperPane
{
    enum ACat { SFX = 0, BGM = 1, Speech = 2, Ambience = 3, Foley = 4 }

    sealed class AbPlatform
    {
        public string Name, Devices, Source; public double Anchor; public bool Compress, Estimate;
        public AbPlatform(string n, string d, double a, string s, bool c, bool e) { Name = n; Devices = d; Anchor = a; Source = s; Compress = c; Estimate = e; }
    }

    sealed class AbStyle
    {
        public string Name, Note; public double Sfx, Bgm, Amb, Foley;
        public AbStyle(string n, double sfx, double bgm, double amb, double foley, string note) { Name = n; Sfx = sfx; Bgm = bgm; Amb = amb; Foley = foley; Note = note; }
        public double Offset(ACat c) { switch (c) { case ACat.SFX: return Sfx; case ACat.BGM: return Bgm; case ACat.Ambience: return Amb; case ACat.Foley: return Foley; default: return 0; } }
    }

    /// <summary>The balance profile, read from HyperPane's settings (Settings, Audio Balance, and the setup panel).</summary>
    sealed class AbSettings
    {
        public AbPlatform Platform; public AbStyle Style;
        public bool AutoBalance, ConvertToOgg, SpeechMono, SfxMono, FoleyMono, StripMetadata, TrimSilence, TrimSkipLoops, FadeIn, FadeSkipLoops, FadeSkipSfxFoley;
        public double[] Off = new double[5];
        public int[] Quality = new int[5];
        public int SampleRate, FadeInMs; public double TrimThresholdDb, CeilingDbtp, MaxLimitDb, MaxBoostDb;
        public string Subfolder;

        static double D(string key, double def) { double v; return double.TryParse(S.Get(key, ""), NumberStyles.Float, CultureInfo.InvariantCulture, out v) ? v : def; }
        public static void SetD(string key, double v) { S.Set(key, v.ToString("0.0", CultureInfo.InvariantCulture)); }
        public static readonly string[] OffKeys = { "ab.off.sfx", "ab.off.bgm", "ab.off.speech", "ab.off.amb", "ab.off.foley" };

        public static AbSettings Load()
        {
            AbSettings s = new AbSettings();
            string pn = S.Get("ab.platform", AudioBalance.Platforms[0].Name), sn = S.Get("ab.style", AudioBalance.Styles[0].Name);
            s.Platform = AudioBalance.Platforms.FirstOrDefault(delegate(AbPlatform p) { return p.Name == pn; }) ?? AudioBalance.Platforms[0];
            s.Style = AudioBalance.Styles.FirstOrDefault(delegate(AbStyle p) { return p.Name == sn; }) ?? AudioBalance.Styles[0];
            s.AutoBalance = S.B("ab.auto", true); s.ConvertToOgg = S.Get("ab.format", "OGG Vorbis") != "WAV 24-bit";
            s.SpeechMono = S.B("ab.mono.speech", true); s.SfxMono = S.B("ab.mono.sfx", false); s.FoleyMono = S.B("ab.mono.foley", false);
            s.StripMetadata = S.B("ab.strip", true); s.TrimSilence = S.B("ab.trim", false); s.TrimSkipLoops = S.B("ab.trim.loops", true);
            s.FadeIn = S.B("ab.fade", false); s.FadeSkipLoops = S.B("ab.fade.loops", true); s.FadeSkipSfxFoley = S.B("ab.fade.sfx", true);
            for (int i = 0; i < 5; i++) s.Off[i] = D(AbSettings.OffKeys[i], 0);
            s.Quality[(int)ACat.SFX] = S.I("ab.q.sfx", 5); s.Quality[(int)ACat.BGM] = S.I("ab.q.bgm", 6); s.Quality[(int)ACat.Speech] = S.I("ab.q.speech", 4);
            s.Quality[(int)ACat.Ambience] = S.I("ab.q.amb", 5); s.Quality[(int)ACat.Foley] = S.I("ab.q.foley", 4);
            string sr = S.Get("ab.rate", "48000"); int r; s.SampleRate = sr == "Keep" ? 0 : (int.TryParse(sr, out r) ? r : 48000);
            s.FadeInMs = S.I("ab.fade.ms", 1000); s.TrimThresholdDb = D("ab.trim.db", -60); s.CeilingDbtp = D("ab.ceiling", -1.0);
            s.MaxLimitDb = 6.0; s.MaxBoostDb = 24.0;
            string sub = S.Get("ab.sub", "balanced").Trim(); s.Subfolder = sub.Length == 0 ? "balanced" : sub;
            return s;
        }

        public double Offset(ACat c) { return Off[(int)c]; }
        public bool Mono(ACat c) { return c == ACat.SFX ? SfxMono : c == ACat.Speech ? SpeechMono : c == ACat.Foley ? FoleyMono : false; }
        public double BaseTarget(ACat c) { return Platform.Anchor + Style.Offset(c); }
        public double Target(ACat c) { return BaseTarget(c) + Offset(c); }
    }

    sealed class AbItem
    {
        public string Path; public ACat Category; public bool AutoCat, CompDone, Analyzed, Silent, Failed;
        public double Duration, Integrated = double.NegativeInfinity, MaxM = double.NegativeInfinity, Tp = double.NegativeInfinity;
        public double CompI = double.NegativeInfinity, CompMaxM = double.NegativeInfinity, CompTp = double.NegativeInfinity;
        public string Method = "", Error, OutputPath; public double PlannedGain = double.NaN, OutputPeak = double.NaN; public int PeakCorrections;
        public AbItem(string p) { Path = p; }
        public double Loudness { get { return Method == "M" ? MaxM : Integrated; } }
        public double LoudnessFor(bool comp) { return !comp ? Loudness : (Method == "M" ? CompMaxM : CompI); }
        public double PeakFor(bool comp) { return comp ? CompTp : Tp; }
    }

    sealed class AbPlan { public double GainDb, TargetLufs, ExpectedPeak, ExtraHeadroom; public bool UseLimiter; }
    sealed class AbMeas { public double Dur, I, MaxM, Tp; }

    static class AudioBalance
    {
        public static readonly string[] Exts = { ".wav", ".mp3", ".flac", ".ogg", ".oga", ".aif", ".aiff", ".aifc", ".m4a", ".aac", ".wma", ".opus", ".mp2", ".ac3", ".caf", ".w64", ".mka" };
        public static bool IsAudio(string path) { return Array.IndexOf(Exts, System.IO.Path.GetExtension(path).ToLowerInvariant()) >= 0; }

        public static readonly AbPlatform[] Platforms = new AbPlatform[]
        {
            new AbPlatform("PC", "Desktop \u00B7 Steam", -21.5, "No published PC standard. Console -24 plus a +2.5 LU offset, because PC players listen at lower system volume and measured games run louder than -24. Peaks -1 dBTP.", false, true),
            new AbPlatform("Console", "PS5 \u00B7 Xbox Series X|S", -24, "Sony ASWG-R001 and GANG IESD console target: -24 LUFS \u00B12, true peak -1 dBTP.", false, false),
            new AbPlatform("Handheld", "Switch \u00B7 Steam Deck", -18, "Sony ASWG-R001 portable target: -18 LUFS \u00B12, true peak -1 dBTP, with gentle compression (EBU R128).", true, false),
            new AbPlatform("Mobile", "iOS \u00B7 Android", -16, "GANG IESD mobile target: -16 LUFS, true peak -1 dBTP, with gentle compression (EBU R128).", true, false),
            new AbPlatform("VR Standalone", "Meta Quest", -16, "Meta Quest audio guideline: -16 LUFS.", false, false),
            new AbPlatform("PC VR", "Quest Link \u00B7 SteamVR", -18, "Meta guideline for PC VR through Link: -18 LUFS.", false, false),
            new AbPlatform("Trailer / Video", "Broadcast \u00B7 cutscene video", -23, "EBU R128 broadcast: -23 LUFS \u00B10.5, true peak -1 dBTP.", false, false),
        };

        public static readonly AbStyle[] Styles = new AbStyle[]
        {
            new AbStyle("Action", 3, -3, -8, -4, "Punchy SFX above dialogue, music under the action, ambience as a low bed."),
            new AbStyle("Stealth / Ambient", -1, -5, -4, -1, "Detailed foley and ambience carry the scene; music is a low bed."),
            new AbStyle("Horror", 2, -6, -4, -2, "Low music, present ambience and foley so stingers and scares hit hard."),
            new AbStyle("Dialogue-Heavy", -4, -8, -10, -6, "Voice always on top, everything else well under it."),
            new AbStyle("RPG / Cinematic", -1, -3, -6, -4, "Music-forward score near dialogue level, ambience and foley supportive."),
            new AbStyle("Casual / Puzzle", 1, -3, -8, -4, "Clear UI and SFX, relaxed music, light ambience."),
            new AbStyle("Flat (engine mix)", 0, 0, 0, 0, "All categories at the platform level. Your engine mixer groups set the balance."),
        };

        public static string Describe(AbSettings s) { return s.Platform.Name + " \u00B7 " + s.Style.Name; }

        // ---------- category auto-detect
        static readonly string[] SpeechWords = { "vo", "voice", "voices", "dialog", "dialogue", "dialogues", "speech", "line", "lines", "narrat", "narration", "narrator", "vox", "talk", "bark", "barks", "conversation", "conv", "say", "says", "spoken", "monologue", "whisper", "npc_line" };
        static readonly string[] AmbWords = { "amb", "ambience", "ambiance", "ambient", "atmo", "atmos", "atmosphere", "roomtone", "room_tone", "environment", "env", "bed", "loop_amb", "wind", "rain", "crowd", "birds", "drone", "weather" };
        static readonly string[] FoleyWords = { "foley", "footstep", "footsteps", "foot", "step", "steps", "fs", "cloth", "clothes", "clothing", "rustle", "movement", "handling", "grab", "pickup", "putdown", "equip", "gear", "jump", "land", "landing" };
        static readonly string[] BgmWords = { "bgm", "music", "mus", "theme", "song", "score", "ost", "soundtrack", "track", "melody", "stinger_music", "menu_music", "battle_music", "bgm_", "jingle" };

        static string Match(string[] words, string[] toks, string full)
        {
            foreach (string t in toks) if (Array.IndexOf(words, t) >= 0) return t;
            foreach (string w in words) if (w.Length >= 5 && full.Contains(w)) return w;
            return null;
        }

        public static ACat Guess(string path, double duration) { string why; return GuessWhy(path, duration, out why); }

        /// <summary>The type of a sound and the reason, e.g. "name contains \u201Cvoice\u201D" or "folder name contains \u201Cmusic\u201D".</summary>
        public static ACat GuessWhy(string path, double duration, out string why)
        {
            string name = System.IO.Path.GetFileNameWithoutExtension(path).ToLowerInvariant();
            string dir = (System.IO.Path.GetDirectoryName(path) ?? "").ToLowerInvariant();
            string[] tokens = Regex.Split(name, "[^a-z0-9]+|(?<=[a-z])(?=[0-9])").Where(delegate(string t) { return t.Length > 0; }).ToArray();
            string[] dirTokens = Regex.Split(dir, "[^a-z0-9]+").Where(delegate(string t) { return t.Length > 0; }).ToArray();
            string[] last = dirTokens.Reverse().Take(3).ToArray();
            string m;
            if ((m = Match(SpeechWords, tokens, name)) != null) { why = "file name contains \u201C" + m + "\u201D"; return ACat.Speech; }
            if ((m = Match(BgmWords, tokens, name)) != null) { why = "file name contains \u201C" + m + "\u201D"; return ACat.BGM; }
            if ((m = Match(AmbWords, tokens, name)) != null) { why = "file name contains \u201C" + m + "\u201D"; return ACat.Ambience; }
            if ((m = Match(FoleyWords, tokens, name)) != null) { why = "file name contains \u201C" + m + "\u201D"; return ACat.Foley; }
            if ((m = Match(SpeechWords, last, "")) != null) { why = "folder name contains \u201C" + m + "\u201D"; return ACat.Speech; }
            if ((m = Match(BgmWords, last, "")) != null) { why = "folder name contains \u201C" + m + "\u201D"; return ACat.BGM; }
            if ((m = Match(AmbWords, last, "")) != null) { why = "folder name contains \u201C" + m + "\u201D"; return ACat.Ambience; }
            if ((m = Match(FoleyWords, last, "")) != null) { why = "folder name contains \u201C" + m + "\u201D"; return ACat.Foley; }
            if (duration >= 60) { why = "longer than 60 seconds"; return ACat.BGM; }
            why = "no hint in the name, so treated as a short sound effect"; return ACat.SFX;
        }

        // ---------- measuring
        const string Compressor = "acompressor=threshold=0.01:ratio=1.4:attack=20:release=1000:makeup=1:knee=4";
        static readonly Regex FrameRx = new Regex(@"\bt:\s*([\d.]+).*?\bM:\s*(-?[\d.]+|-?inf)", RegexOptions.Compiled);
        static readonly Regex IntRx = new Regex(@"Integrated loudness:\s*\r?\n\s*I:\s*(-?[\d.]+|-?inf)", RegexOptions.Compiled);
        static readonly Regex TpRx = new Regex(@"True peak:\s*\r?\n\s*Peak:\s*(-?[\d.]+|-?inf)", RegexOptions.Compiled);
        static readonly Regex DurRx = new Regex(@"Duration:\s*(\d+):(\d+):([\d.]+)", RegexOptions.Compiled);

        static double ParseDb(string s) { return s.Contains("inf") ? double.NegativeInfinity : double.Parse(s, CultureInfo.InvariantCulture); }
        static string Inv(double d) { return d.ToString("0.0###", CultureInfo.InvariantCulture); }
        static string Q(string s) { return "\"" + s + "\""; }

        static string Run(string ff, string args, Func<bool> cancel, out int code)
        {
            ProcessStartInfo psi = new ProcessStartInfo(ff, args); psi.UseShellExecute = false; psi.CreateNoWindow = true;
            psi.RedirectStandardError = true; psi.RedirectStandardOutput = true; psi.StandardErrorEncoding = Encoding.UTF8;
            using (Process p = Process.Start(psi))
            {
                Task<string> err = p.StandardError.ReadToEndAsync(); Task<string> so = p.StandardOutput.ReadToEndAsync();
                while (!p.WaitForExit(250)) if (cancel()) { try { p.Kill(); } catch { } throw new OperationCanceledException(); }
                code = p.ExitCode; return err.Result;
            }
        }

        static string LastLine(string err)
        {
            string[] l = err.Split(new char[] { '\n' }, StringSplitOptions.RemoveEmptyEntries); return l.Length == 0 ? "ffmpeg failed" : l[l.Length - 1].Trim();
        }

        static AbMeas Measure(string ff, string path, string pre, Func<bool> cancel)
        {
            string chain = (pre != null ? pre + "," : "") + "apad=whole_dur=0.8,ebur128=peak=true:framelog=info";
            int code; string err = Run(ff, "-hide_banner -nostdin -nostats -i " + Q(path) + " -map 0:a:0 -vn -sn -dn -af " + Q(chain) + " -f null -", cancel, out code);
            if (code != 0 && !err.Contains("Summary:")) throw new Exception(LastLine(err));
            double maxM = double.NegativeInfinity, lastT = 0;
            foreach (Match m in FrameRx.Matches(err)) { lastT = double.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture); double mv = ParseDb(m.Groups[2].Value); if (mv > maxM) maxM = mv; }
            Match im = IntRx.Match(err), tp = TpRx.Match(err), dm = DurRx.Match(err);
            double dur = lastT;
            if (dm.Success) dur = int.Parse(dm.Groups[1].Value) * 3600 + int.Parse(dm.Groups[2].Value) * 60 + double.Parse(dm.Groups[3].Value, CultureInfo.InvariantCulture);
            AbMeas r = new AbMeas(); r.Dur = dur; r.I = im.Success ? ParseDb(im.Groups[1].Value) : double.NegativeInfinity; r.MaxM = maxM; r.Tp = tp.Success ? ParseDb(tp.Groups[1].Value) : double.NegativeInfinity;
            return r;
        }

        static void Apply(AbItem it, AbMeas plain, AbMeas comp)
        {
            it.Duration = plain.Dur; it.Integrated = plain.I; it.MaxM = plain.MaxM; it.Tp = plain.Tp;
            it.CompI = comp.I; it.CompMaxM = comp.MaxM; it.CompTp = comp.Tp;
            bool intValid = it.Integrated > -69.5 && !double.IsInfinity(it.Integrated);
            it.Method = (plain.Dur >= 3.0 && intValid) ? "I" : "M";
            if (it.Method == "M" && !(plain.MaxM > -69.5)) it.Method = intValid ? "I" : "M";
            it.Silent = !(it.Loudness > -69.5) || it.Tp < -70; it.Analyzed = true;
        }

        /// <summary>Quick measurement for the panel: the plain loudness only. The handheld/mobile compressor pass is added when needed.</summary>
        public static void AnalyzePlain(string ff, AbItem it, Func<bool> cancel) { AbMeas plain = Measure(ff, it.Path, null, cancel); Apply(it, plain, plain); it.CompDone = false; }

        public static bool AbNeedsComp() { return AbSettings.Load().Platform.Compress; }

        public static void AnalyzeComp(string ff, AbItem it, Func<bool> cancel)
        {
            AbMeas comp = Measure(ff, it.Path, Compressor, cancel); it.CompI = comp.I; it.CompMaxM = comp.MaxM; it.CompTp = comp.Tp; it.CompDone = true;
        }

        public static void Analyze(string ff, AbItem it, AbSettings s, Func<bool> cancel)
        {
            if (it.Analyzed && (!s.Platform.Compress || it.CompDone)) return;
            AbMeas plain = Measure(ff, it.Path, null, cancel);
            AbMeas comp = s.Platform.Compress ? Measure(ff, it.Path, Compressor, cancel) : plain;
            Apply(it, plain, comp); it.CompDone = true;
        }

        // ---------- planning
        public static bool ShouldTrim(AbItem it, AbSettings s)
        {
            if (!s.TrimSilence) return false; if (!s.TrimSkipLoops) return true;
            if (it.Category == ACat.BGM || it.Category == ACat.Ambience) return false;
            return System.IO.Path.GetFileNameWithoutExtension(it.Path).IndexOf("loop", StringComparison.OrdinalIgnoreCase) < 0;
        }
        public static string TrimFilter(AbSettings s)
        {
            string thr = Inv(s.TrimThresholdDb);
            return "silenceremove=start_periods=1:start_threshold=" + thr + "dB:start_silence=0.005:detection=peak,areverse,silenceremove=start_periods=1:start_threshold=" + thr + "dB:start_silence=0.05:detection=peak,areverse";
        }
        public static bool ShouldFade(AbItem it, AbSettings s)
        {
            if (!s.FadeIn || s.FadeInMs <= 0) return false;
            if (s.FadeSkipSfxFoley && (it.Category == ACat.SFX || it.Category == ACat.Foley)) return false;
            if (s.FadeSkipLoops && System.IO.Path.GetFileNameWithoutExtension(it.Path).IndexOf("loop", StringComparison.OrdinalIgnoreCase) >= 0) return false;
            return true;
        }
        static double FadeSeconds(AbItem it, AbSettings s) { double d = s.FadeInMs / 1000.0; return it.Duration > 0 ? Math.Min(d, it.Duration * 0.25) : d; }

        public static AbPlan Plan(AbItem it, AbSettings s)
        {
            double target = s.Target(it.Category), gain;
            if (s.AutoBalance && !it.Silent) gain = Math.Min(target - it.LoudnessFor(s.Platform.Compress), s.MaxBoostDb);
            else gain = s.Offset(it.Category);
            if (!s.AutoBalance) target = double.NaN;
            double tpk = it.PeakFor(s.Platform.Compress), peak = tpk + gain; bool limiter = false;
            if (!double.IsInfinity(tpk) && peak > s.CeilingDbtp)
            {
                double over = peak - s.CeilingDbtp; if (over > s.MaxLimitDb) gain -= over - s.MaxLimitDb;
                limiter = true; peak = s.CeilingDbtp;
            }
            AbPlan p = new AbPlan(); p.GainDb = Math.Round(gain, 2); p.UseLimiter = limiter; p.TargetLufs = target; p.ExpectedPeak = peak; return p;
        }

        static AbPlan PlanExact(string ff, AbItem it, AbSettings s, Func<bool> cancel)
        {
            bool trim = ShouldTrim(it, s), fade = ShouldFade(it, s);
            if (!trim && !fade) return Plan(it, s);
            List<string> pre = new List<string>();
            if (trim) pre.Add(TrimFilter(s));
            if (fade) pre.Add("afade=t=in:st=0:d=" + Inv(Math.Max(0.001, FadeSeconds(it, s))) + ":curve=qsin");
            string chain = string.Join(",", pre.ToArray());
            AbItem shaped = new AbItem(it.Path); shaped.Category = it.Category;
            AbMeas plain = Measure(ff, it.Path, chain, cancel);
            AbMeas comp = s.Platform.Compress ? Measure(ff, it.Path, chain + "," + Compressor, cancel) : plain;
            Apply(shaped, plain, comp);
            return shaped.Silent ? Plan(it, s) : Plan(shaped, s);
        }

        static string BuildFilter(AbItem it, AbPlan p, AbSettings s)
        {
            List<string> f = new List<string>();
            if (ShouldTrim(it, s)) f.Add(TrimFilter(s));
            if (ShouldFade(it, s)) f.Add("afade=t=in:st=0:d=" + Inv(Math.Max(0.001, FadeSeconds(it, s))) + ":curve=qsin");
            if (s.Platform.Compress) f.Add(Compressor);
            f.Add("volume=" + Inv(p.GainDb) + "dB:precision=double");
            if (p.UseLimiter) { double lin = Math.Pow(10, (s.CeilingDbtp - 0.5 - p.ExtraHeadroom) / 20.0); f.Add("alimiter=limit=" + Inv(lin) + ":attack=1:release=60:level=0:latency=1"); }
            if (s.SampleRate > 0) f.Add("aresample=" + s.SampleRate);
            return string.Join(",", f.ToArray());
        }

        static string EncodeArgs(AbItem it, AbPlan p, AbSettings s, string output)
        {
            StringBuilder a = new StringBuilder("-hide_banner -nostdin -nostats -y -i " + Q(it.Path) + " -map 0:a:0 -vn -sn -dn -af " + Q(BuildFilter(it, p, s)));
            if (s.Mono(it.Category)) a.Append(" -ac 1");
            if (s.StripMetadata) a.Append(" -map_metadata -1");
            if (!s.ConvertToOgg) a.Append(" -c:a pcm_s24le"); else a.Append(" -c:a libvorbis -q:a " + s.Quality[(int)it.Category].ToString(CultureInfo.InvariantCulture));
            a.Append(" " + Q(output));
            return a.ToString();
        }

        public static string OutputPathFor(AbItem it, AbSettings s, HashSet<string> claimed)
        {
            string srcDir = System.IO.Path.GetDirectoryName(it.Path), outDir = System.IO.Path.Combine(srcDir, s.Subfolder);
            string ext = s.ConvertToOgg ? ".ogg" : ".wav", baseName = System.IO.Path.GetFileNameWithoutExtension(it.Path);
            string cand = System.IO.Path.Combine(outDir, baseName + ext);
            lock (claimed)
            {
                if (claimed.Contains(cand.ToLowerInvariant()))
                {
                    string srcExt = System.IO.Path.GetExtension(it.Path).TrimStart('.').ToLowerInvariant();
                    cand = System.IO.Path.Combine(outDir, baseName + "_" + srcExt + ext); int n = 2;
                    while (claimed.Contains(cand.ToLowerInvariant())) cand = System.IO.Path.Combine(outDir, baseName + "_" + srcExt + "_" + (n++) + ext);
                }
                claimed.Add(cand.ToLowerInvariant());
            }
            return cand;
        }

        /// <summary>Measures, plans and writes one balanced file. Throws on failure.</summary>
        public static void ProcessFile(string ff, AbItem it, AbSettings s, string output, Func<bool> cancel)
        {
            Analyze(ff, it, s, cancel);
            AbPlan plan = PlanExact(ff, it, s, cancel); it.PlannedGain = plan.GainDb;
            Directory.CreateDirectory(System.IO.Path.GetDirectoryName(output));
            string tmp = output + ".tmp" + System.IO.Path.GetExtension(output);
            try
            {
                for (int attempt = 0; ; attempt++)
                {
                    int code; string err = Run(ff, EncodeArgs(it, plan, s, tmp), cancel, out code);
                    if (code != 0 || !File.Exists(tmp)) throw new Exception(LastLine(err));
                    if (attempt >= 3 || plan.ExpectedPeak < s.CeilingDbtp - 2.0) break;
                    AbMeas m = Measure(ff, tmp, null, cancel); it.OutputPeak = m.Tp;
                    double over = m.Tp - s.CeilingDbtp; if (!(over > 0)) break;
                    if (plan.UseLimiter) plan.ExtraHeadroom += over + 0.1; else plan.GainDb = Math.Round(plan.GainDb - over - 0.1, 2);
                    it.PeakCorrections++;
                }
                it.PlannedGain = plan.GainDb;
                if (File.Exists(output)) File.Delete(output);
                File.Move(tmp, output);
            }
            finally { try { if (File.Exists(tmp)) File.Delete(tmp); } catch { } }
            it.OutputPath = output;
        }

        /// <summary>Files from a mixed selection: audio files as they are, folders searched inside (the output folder itself is skipped).</summary>
        public static List<string> Collect(IEnumerable<string> paths, string subfolder, Func<bool> cancel)
        {
            List<string> files = new List<string>();
            foreach (string p in paths)
            {
                if (cancel()) break;
                try
                {
                    if (Directory.Exists(p))
                        foreach (string f in Directory.EnumerateFiles(p, "*", SearchOption.AllDirectories))
                        {
                            if (cancel() || files.Count >= 5000) break;
                            if (!IsAudio(f)) continue;
                            string dn = System.IO.Path.GetFileName(System.IO.Path.GetDirectoryName(f));
                            if (string.Equals(dn, subfolder, StringComparison.OrdinalIgnoreCase)) continue;
                            files.Add(f);
                        }
                    else if (IsAudio(p)) files.Add(p);
                }
                catch { }
            }
            return files;
        }
    }
}
