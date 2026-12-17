// HyperPane - Designed by Nadhim Al.riyami
// Optional FFmpeg bridge: codec details for any video/audio file, plus a converted preview when Windows has no decoder.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;

namespace HyperPane
{
    sealed class MediaInfo
    {
        public string Video = "", Audio = "", Fps = "", Bitrate = "", Duration = "", Size = "";
        public int W, H; public double Seconds;
    }

    static class FF
    {
        static string cached; static bool searched;

        public static string CacheDir
        {
            get
            {
                string d = Path.Combine(Db.DataDir ?? Path.GetTempPath(), "preview");
                try { Directory.CreateDirectory(d); } catch { }
                return d;
            }
        }

        /// <summary>Looks for ffmpeg.exe: the Settings path, next to HyperPane, in sibling app folders, on PATH, then common install spots.</summary>
        public static string Find()
        {
            string set = S.Get("media.ffmpeg", "");
            if (set.Length > 0 && File.Exists(set)) return set;
            if (searched) return cached;
            searched = true;
            List<string> cands = new List<string>();
            try
            {
                string here = Path.GetDirectoryName(AppInfo.ExePath);
                cands.Add(Path.Combine(here, "ffmpeg.exe"));
                cands.Add(Path.Combine(here, "tools", "ffmpeg.exe"));
                string parent = Path.GetDirectoryName(here);
                if (parent != null)
                    foreach (string sib in Directory.GetDirectories(parent)) { cands.Add(Path.Combine(sib, "ffmpeg.exe")); cands.Add(Path.Combine(sib, "bin", "ffmpeg.exe")); }
            }
            catch { }
            try
            {
                foreach (string p in (Environment.GetEnvironmentVariable("PATH") ?? "").Split(';'))
                    if (p.Trim().Length > 0) cands.Add(Path.Combine(p.Trim().Trim('"'), "ffmpeg.exe"));
            }
            catch { }
            cands.Add(@"C:\ffmpeg\bin\ffmpeg.exe");
            cands.Add(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), @"Microsoft\WinGet\Links\ffmpeg.exe"));
            cands.Add(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), @"ffmpeg\bin\ffmpeg.exe"));
            foreach (string c in cands) { try { if (File.Exists(c)) { cached = c; break; } } catch { } }
            return cached;
        }
        public static void Reset() { searched = false; cached = null; }

        internal static string Run(string exe, string args, int timeoutMs, Action<Process> started, Action<string> onLine)
        {
            ProcessStartInfo psi = new ProcessStartInfo(exe, args);
            psi.UseShellExecute = false; psi.CreateNoWindow = true; psi.RedirectStandardError = true; psi.RedirectStandardOutput = true;
            psi.StandardErrorEncoding = Encoding.UTF8;
            StringBuilder sb = new StringBuilder();
            using (Process p = new Process())
            {
                p.StartInfo = psi;
                p.ErrorDataReceived += delegate(object s, DataReceivedEventArgs e) { if (e.Data == null) return; lock (sb) sb.AppendLine(e.Data); if (onLine != null) onLine(e.Data); };
                p.OutputDataReceived += delegate { };
                p.Start();
                if (started != null) started(p);
                p.BeginErrorReadLine(); p.BeginOutputReadLine();
                if (!p.WaitForExit(timeoutMs)) { try { p.Kill(); } catch { } }
                else p.WaitForExit();
            }
            lock (sb) return sb.ToString();
        }

        /// <summary>Parses "ffmpeg -i file" output. Returns null if FFmpeg is missing or the file is not media.</summary>
        public static MediaInfo Probe(string file)
        {
            string ff = Find();
            if (ff == null) return null;
            try
            {
                string o = Run(ff, "-hide_banner -i \"" + file + "\"", 15000, null, null);
                MediaInfo mi = new MediaInfo();
                Match d = Regex.Match(o, @"Duration:\s*([\d:.]+).*?bitrate:\s*(\d+)\s*kb/s");
                if (d.Success)
                {
                    mi.Duration = d.Groups[1].Value; mi.Bitrate = int.Parse(d.Groups[2].Value).ToString("N0") + " kbps";
                    TimeSpan ts; if (TimeSpan.TryParse(mi.Duration, System.Globalization.CultureInfo.InvariantCulture, out ts)) mi.Seconds = ts.TotalSeconds;
                }
                else
                {
                    Match d2 = Regex.Match(o, @"Duration:\s*([\d:.]+)");
                    TimeSpan ts; if (d2.Success && TimeSpan.TryParse(d2.Groups[1].Value, System.Globalization.CultureInfo.InvariantCulture, out ts)) { mi.Duration = d2.Groups[1].Value; mi.Seconds = ts.TotalSeconds; }
                }
                Match v = Regex.Match(o, @"Stream #[^\n]*?Video:\s*([^\n]+)");
                if (v.Success)
                {
                    string line = v.Groups[1].Value;
                    Match codec = Regex.Match(line, @"^(\w+)(?:\s*\(([^)]+)\))?");
                    Match size = Regex.Match(line, @"(\d{2,5})x(\d{2,5})");
                    Match fps = Regex.Match(line, @"([\d.]+)\s*fps");
                    Match pix = Regex.Match(line, @"\b(yuv\w+|rgb\w*|gbr\w+|nv\d+\w*|gray\w*)");
                    Match vb = Regex.Match(line, @"(\d+)\s*kb/s");
                    mi.Video = Pretty(codec.Groups[1].Value) + (codec.Groups[2].Success ? " (" + codec.Groups[2].Value + ")" : "")
                        + (pix.Success ? ", " + pix.Groups[1].Value : "") + (vb.Success ? ", " + int.Parse(vb.Groups[1].Value).ToString("N0") + " kbps" : "");
                    if (size.Success) { mi.Size = size.Groups[1].Value + " \u00D7 " + size.Groups[2].Value + " px"; mi.W = int.Parse(size.Groups[1].Value); mi.H = int.Parse(size.Groups[2].Value); }
                    if (fps.Success) mi.Fps = fps.Groups[1].Value + " fps";
                }
                Match a = Regex.Match(o, @"Stream #[^\n]*?Audio:\s*([^\n]+)");
                if (a.Success)
                {
                    string line = a.Groups[1].Value;
                    Match codec = Regex.Match(line, @"^(\w+)");
                    Match hz = Regex.Match(line, @"(\d+)\s*Hz");
                    Match ch = Regex.Match(line, @"Hz,\s*([^,]+)");
                    Match ab = Regex.Match(line, @"(\d+)\s*kb/s");
                    mi.Audio = Pretty(codec.Groups[1].Value) + (hz.Success ? ", " + int.Parse(hz.Groups[1].Value).ToString("N0") + " Hz" : "")
                        + (ch.Success ? ", " + ch.Groups[1].Value.Trim() : "") + (ab.Success ? ", " + ab.Groups[1].Value + " kbps" : "");
                }
                return mi.Video.Length == 0 && mi.Audio.Length == 0 ? null : mi;
            }
            catch (Exception ex) { Log.Error("ffprobe", ex); return null; }
        }

        static string Pretty(string codec)
        {
            switch (codec.ToLowerInvariant())
            {
                case "hevc": return "HEVC / H.265";
                case "h264": return "H.264 / AVC";
                case "av1": return "AV1";
                case "vp9": return "VP9";
                case "vp8": return "VP8";
                case "prores": return "Apple ProRes";
                case "mpeg4": return "MPEG-4 Part 2";
                case "aac": return "AAC";
                case "mp3": return "MP3";
                case "opus": return "Opus";
                case "vorbis": return "Vorbis";
                case "flac": return "FLAC";
                case "pcm_s16le": return "PCM 16-bit";
                case "pcm_s24le": return "PCM 24-bit";
                default: return codec.ToUpperInvariant();
            }
        }

        static string KeyFor(string file)
        {
            FileInfo fi = new FileInfo(file);
            using (MD5 md5 = MD5.Create())
                return BitConverter.ToString(md5.ComputeHash(Encoding.UTF8.GetBytes(file.ToLowerInvariant() + "|" + fi.Length + "|" + fi.LastWriteTimeUtc.Ticks))).Replace("-", "").Substring(0, 20);
        }

        /// <summary>Returns the path of a cached still frame, creating it if needed.</summary>
        public static string Poster(string file)
        {
            string ff = Find(); if (ff == null) return null;
            try
            {
                string outp = Path.Combine(CacheDir, KeyFor(file) + ".jpg");
                if (File.Exists(outp) && new FileInfo(outp).Length > 0) return outp;
                Run(ff, "-hide_banner -loglevel error -ss 0.5 -i \"" + file + "\" -frames:v 1 -vf scale=640:-2 -y \"" + outp + "\"", 20000, null, null);
                if (!File.Exists(outp) || new FileInfo(outp).Length == 0)
                    Run(ff, "-hide_banner -loglevel error -i \"" + file + "\" -frames:v 1 -vf scale=640:-2 -y \"" + outp + "\"", 20000, null, null);
                return File.Exists(outp) && new FileInfo(outp).Length > 0 ? outp : null;
            }
            catch { return null; }
        }

        /// <summary>Keeps the preview cache small: drops files older than a week or beyond ~1.5 GB.</summary>
        public static void TrimCache(bool all)
        {
            try
            {
                long total = 0;
                foreach (FileInfo f in new DirectoryInfo(CacheDir).GetFiles().OrderByDescending(delegate(FileInfo x) { return x.LastWriteTimeUtc; }))
                {
                    total += f.Length;
                    if (all || total > 1500L * 1024 * 1024 || (DateTime.UtcNow - f.LastWriteTimeUtc).TotalDays > 7) { try { f.Delete(); } catch { } }
                }
            }
            catch { }
        }
    }

    /// <summary>Minimal audio output through winmm waveOut (16-bit stereo PCM).</summary>
    sealed class WaveOut : IDisposable
    {
        [StructLayout(LayoutKind.Sequential, Pack = 1)]
        struct WAVEFORMATEX { public ushort wFormatTag, nChannels; public uint nSamplesPerSec, nAvgBytesPerSec; public ushort nBlockAlign, wBitsPerSample, cbSize; }
        [StructLayout(LayoutKind.Sequential)]
        struct WAVEHDR { public IntPtr lpData; public uint dwBufferLength, dwBytesRecorded; public IntPtr dwUser; public uint dwFlags, dwLoops; public IntPtr lpNext, reserved; }
        [DllImport("winmm.dll")] static extern int waveOutOpen(out IntPtr h, uint dev, ref WAVEFORMATEX fmt, IntPtr cb, IntPtr inst, uint flags);
        [DllImport("winmm.dll")] static extern int waveOutPrepareHeader(IntPtr h, IntPtr hdr, int size);
        [DllImport("winmm.dll")] static extern int waveOutUnprepareHeader(IntPtr h, IntPtr hdr, int size);
        [DllImport("winmm.dll")] static extern int waveOutWrite(IntPtr h, IntPtr hdr, int size);
        [DllImport("winmm.dll")] static extern int waveOutReset(IntPtr h);
        [DllImport("winmm.dll")] static extern int waveOutClose(IntPtr h);

        IntPtr handle; readonly int hdrSize = Marshal.SizeOf(typeof(WAVEHDR));
        readonly Queue<IntPtr> pending = new Queue<IntPtr>();
        public bool Ok;

        public WaveOut(int rate, int channels)
        {
            WAVEFORMATEX f = new WAVEFORMATEX();
            f.wFormatTag = 1; f.nChannels = (ushort)channels; f.nSamplesPerSec = (uint)rate; f.wBitsPerSample = 16;
            f.nBlockAlign = (ushort)(channels * 2); f.nAvgBytesPerSec = (uint)(rate * channels * 2);
            try { Ok = waveOutOpen(out handle, 0xFFFFFFFF, ref f, IntPtr.Zero, IntPtr.Zero, 0) == 0; } catch { Ok = false; }
        }

        void Free(IntPtr block) { try { waveOutUnprepareHeader(handle, block, hdrSize); } catch { } Marshal.FreeHGlobal(block); }

        /// <summary>Queues a block; blocks while more than ~0.4 s is already waiting. "alive" lets the caller abort.</summary>
        public void Write(byte[] data, int count, Func<bool> alive)
        {
            if (!Ok || count <= 0) return;
            while (pending.Count >= 4 && alive())
            {
                IntPtr head = pending.Peek();
                WAVEHDR h = (WAVEHDR)Marshal.PtrToStructure(head, typeof(WAVEHDR));
                if ((h.dwFlags & 1) != 0) { pending.Dequeue(); Free(head); } else Thread.Sleep(8);   // WHDR_DONE
            }
            if (!alive()) return;
            IntPtr block = Marshal.AllocHGlobal(hdrSize + count);
            WAVEHDR hdr = new WAVEHDR(); hdr.lpData = new IntPtr(block.ToInt64() + hdrSize); hdr.dwBufferLength = (uint)count;
            Marshal.StructureToPtr(hdr, block, false);
            Marshal.Copy(data, 0, hdr.lpData, count);
            if (waveOutPrepareHeader(handle, block, hdrSize) != 0 || waveOutWrite(handle, block, hdrSize) != 0) { Marshal.FreeHGlobal(block); return; }
            pending.Enqueue(block);
        }

        public void Dispose()
        {
            if (!Ok) return;
            Ok = false;
            try { waveOutReset(handle); } catch { }
            while (pending.Count > 0) Free(pending.Dequeue());
            try { waveOutClose(handle); } catch { }
        }
    }

    /// <summary>
    /// Plays any file FFmpeg can read, without Windows codecs: FFmpeg decodes to raw frames / PCM on its
    /// standard output and HyperPane paints the frames into a bitmap and feeds the sound to waveOut.
    /// </summary>
    sealed class PipePlayer : IDisposable
    {
        public readonly string File; public readonly int W, H; public readonly double Duration; public readonly bool HasVideo, HasAudio;
        public readonly System.Windows.Media.Imaging.WriteableBitmap Bitmap;
        public bool Playing; public event Action Ended;
        const double Fps = 24;
        readonly System.Windows.Threading.Dispatcher disp;
        readonly object gate = new object();
        double basePos; Stopwatch clock = new Stopwatch();
        Process vproc, aproc; volatile int gen; byte[] front; bool framePending;

        public PipePlayer(string file, MediaInfo mi, System.Windows.Threading.Dispatcher d) : this(file, mi, d, 360) { }

        /// <summary>maxHeight: decode height. 360 for the small inspector preview, more for the large Quick Look window.</summary>
        public PipePlayer(string file, MediaInfo mi, System.Windows.Threading.Dispatcher d, int maxHeight)
        {
            File = file; disp = d; Duration = mi.Seconds; HasAudio = mi.Audio.Length > 0;
            HasVideo = mi.W > 0 && mi.H > 0;
            if (HasVideo)
            {
                H = Math.Min(Math.Max(120, maxHeight), mi.H); if (H % 2 == 1) H--; H = Math.Max(2, H);
                W = Math.Max(2, (int)Math.Round(mi.W * (double)H / mi.H / 2.0) * 2);
                Bitmap = new System.Windows.Media.Imaging.WriteableBitmap(W, H, 96, 96, System.Windows.Media.PixelFormats.Bgr32, null);
                front = new byte[W * H * 4];
            }
        }

        public double Position
        {
            get { double p = basePos + (Playing ? clock.Elapsed.TotalSeconds : 0); return Duration > 0 ? Math.Min(Duration, p) : p; }
        }

        static string T(double s) { return Math.Max(0, s).ToString("0.###", System.Globalization.CultureInfo.InvariantCulture); }

        Process Spawn(string args)
        {
            ProcessStartInfo psi = new ProcessStartInfo(FF.Find(), args);
            psi.UseShellExecute = false; psi.CreateNoWindow = true; psi.RedirectStandardOutput = true;
            return Process.Start(psi);
        }

        static bool ReadFull(Stream st, byte[] buf, int count)
        {
            int off = 0;
            while (off < count) { int n = st.Read(buf, off, count - off); if (n <= 0) return false; off += n; }
            return true;
        }

        void Present(byte[] frame)
        {
            lock (gate) { Buffer.BlockCopy(frame, 0, front, 0, front.Length); if (framePending) return; framePending = true; }
            disp.BeginInvoke(System.Windows.Threading.DispatcherPriority.Render, new Action(delegate
            {
                lock (gate)
                {
                    framePending = false;
                    try { Bitmap.WritePixels(new System.Windows.Int32Rect(0, 0, W, H), front, W * 4, 0); } catch { }
                }
            }));
        }

        public void Play()
        {
            if (Playing) return;
            if (Duration > 0 && basePos >= Duration - 0.05) basePos = 0;
            Kill();
            int my = ++gen; double from = basePos;
            clock = new Stopwatch(); Playing = true;
            Stopwatch myClock = clock;
            if (HasVideo)
            {
                Thread vt = new Thread(delegate()
                {
                    try
                    {
                        Process p = Spawn("-hide_banner -loglevel quiet -ss " + T(from) + " -i \"" + File + "\" -an -vf scale=" + W + ":" + H + ",fps=" + Fps + " -pix_fmt bgra -f rawvideo -");
                        vproc = p;
                        Stream st = p.StandardOutput.BaseStream; byte[] frame = new byte[W * H * 4]; long i = 0;
                        while (my == gen && ReadFull(st, frame, frame.Length))
                        {
                            if (!myClock.IsRunning) myClock.Start();
                            double due = i / Fps;
                            while (my == gen && myClock.Elapsed.TotalSeconds < due) Thread.Sleep(3);
                            if (my != gen) break;
                            if (myClock.Elapsed.TotalSeconds - due < 0.2) Present(frame);    // drop frames if we are late
                            i++;
                        }
                        // stopped while FFmpeg was still starting: Kill() could not see this process yet, so end it here
                        if (my != gen) { try { if (!p.HasExited) p.Kill(); } catch { } }
                        if (my == gen) Finish(my);
                    }
                    catch (Exception ex) { Log.Error("pipe-video", ex); }
                });
                vt.IsBackground = true; vt.Start();
            }
            if (HasAudio)
            {
                Thread at = new Thread(delegate()
                {
                    try
                    {
                        Process p = Spawn("-hide_banner -loglevel quiet -ss " + T(from) + " -i \"" + File + "\" -vn -ac 2 -ar 44100 -f s16le -");
                        aproc = p;
                        Stream st = p.StandardOutput.BaseStream; byte[] buf = new byte[17640];   // 0.1 s
                        using (WaveOut wo = new WaveOut(44100, 2))
                        {
                            while (my == gen)
                            {
                                int got = 0;
                                while (got < buf.Length) { int n = st.Read(buf, got, buf.Length - got); if (n <= 0) break; got += n; }
                                if (got <= 0) break;
                                if (!HasVideo && !myClock.IsRunning) myClock.Start();
                                if (wo.Ok) wo.Write(buf, got - got % 4, delegate { return my == gen; });
                                else { double due = 0.1; Thread.Sleep((int)(due * 1000)); }
                                if (got < buf.Length) break;
                            }
                            if (my == gen && wo.Ok) Thread.Sleep(450);    // let the tail play out
                        }
                        if (my != gen) { try { if (!p.HasExited) p.Kill(); } catch { } }
                        if (my == gen && !HasVideo) Finish(my);
                    }
                    catch (Exception ex) { Log.Error("pipe-audio", ex); }
                });
                at.IsBackground = true; at.Start();
            }
        }

        void Finish(int my)
        {
            if (my != gen) return;
            basePos = Duration > 0 ? Duration : Position; Playing = false; gen++;
            Action e = Ended; if (e != null) disp.BeginInvoke(e);
        }

        void Kill()
        {
            foreach (Process p in new Process[] { vproc, aproc }) { try { if (p != null && !p.HasExited) p.Kill(); } catch { } }
            vproc = null; aproc = null;
        }

        public void Pause()
        {
            if (!Playing) return;
            basePos = Position; Playing = false; gen++; Kill();
        }

        public void Seek(double seconds)
        {
            bool was = Playing;
            Playing = false; gen++; Kill();
            basePos = Math.Max(0, Duration > 0 ? Math.Min(Duration, seconds) : seconds);
            if (was) Play(); else ShowFrame();
        }

        /// <summary>Decodes one frame at the current position (poster / paused scrubbing).</summary>
        public void ShowFrame()
        {
            if (!HasVideo) return;
            int my = gen; double at = basePos;
            ThreadPool.QueueUserWorkItem(delegate
            {
                try
                {
                    using (Process p = Spawn("-hide_banner -loglevel quiet -ss " + T(at) + " -i \"" + File + "\" -an -frames:v 1 -vf scale=" + W + ":" + H + " -pix_fmt bgra -f rawvideo -"))
                    {
                        byte[] frame = new byte[W * H * 4];
                        bool ok = ReadFull(p.StandardOutput.BaseStream, frame, frame.Length);
                        try { if (!p.HasExited) p.Kill(); } catch { }
                        if (ok && my == gen) Present(frame);
                    }
                }
                catch { }
            });
        }

        public void Dispose() { Playing = false; gen++; Kill(); }
    }
}
