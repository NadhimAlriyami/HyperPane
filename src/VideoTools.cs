// HyperPane - Designed by Nadhim Al.riyami
// Join 2-4 videos into one, and reverse a video. Originals are never touched.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;

namespace HyperPane
{
    static class VideoTools
    {
        static readonly HashSet<string> Exts = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "mp4", "m4v", "mov", "wmv", "avi", "mkv", "webm", "mpg", "mpeg", "flv", "ts", "mts", "m2ts", "3gp", "ogv" };
        public static bool IsVideo(FileItem f) { return f != null && !f.IsDir && Exts.Contains(f.Ext); }

        sealed class Info { public int W = 1920, H = 1080; public double Fps = 30; public bool Audio, Ok; }

        static Info Probe(string ff, string path)
        {
            Info i = new Info();
            try
            {
                ProcessStartInfo psi = new ProcessStartInfo(ff, "-hide_banner -i \"" + path + "\""); psi.CreateNoWindow = true; psi.UseShellExecute = false; psi.RedirectStandardError = true;
                string err;
                using (Process p = Process.Start(psi)) { err = p.StandardError.ReadToEnd(); p.WaitForExit(15000); }
                string vl = err.Split('\n').FirstOrDefault(delegate(string l) { return l.Contains("Video:"); });
                if (vl == null) return i;
                Match m = Regex.Match(vl, ", (\\d{2,5})x(\\d{2,5})"); if (m.Success) { i.W = int.Parse(m.Groups[1].Value); i.H = int.Parse(m.Groups[2].Value); i.Ok = true; }
                Match f = Regex.Match(vl, "([\\d.]+) fps"); if (!f.Success) f = Regex.Match(vl, "([\\d.]+) tbr");
                double fp; if (f.Success && double.TryParse(f.Groups[1].Value, NumberStyles.Float, CultureInfo.InvariantCulture, out fp) && fp >= 1 && fp <= 240) i.Fps = fp;
                Match r = Regex.Match(err, "rotat(?:e|ion)\\s*(?:of\\s*|:\\s*)(-?\\d+)");
                if (r.Success) { int deg = Math.Abs(int.Parse(r.Groups[1].Value)) % 180; if (deg == 90) { int t = i.W; i.W = i.H; i.H = t; } }
                i.Audio = err.Contains("Audio:");
            }
            catch { }
            return i;
        }

        static string Quote(string s) { return "\"" + s + "\""; }

        /// <summary>Runs ffmpeg, polling for Cancel. Returns null on success, otherwise the error text.</summary>
        static string Run(string ff, string args, ScanState sc)
        {
            ProcessStartInfo psi = new ProcessStartInfo(ff, args); psi.CreateNoWindow = true; psi.UseShellExecute = false; psi.RedirectStandardError = true;
            using (Process p = Process.Start(psi))
            {
                System.Threading.Tasks.Task<string> err = p.StandardError.ReadToEndAsync();
                while (!p.WaitForExit(300)) if (sc.Cancel) { try { p.Kill(); } catch { } return "Cancelled"; }
                if (p.ExitCode != 0) { string e = err.Result.Trim(); string[] ls = e.Split('\n'); return ls.Length > 0 ? ls[ls.Length - 1].Trim() : "FFmpeg failed"; }
            }
            return null;
        }

        static void Reveal(string path) { try { Process.Start("explorer.exe", "/select,\"" + path + "\""); } catch { } }

        // ------------------------------------------------------------------ join
        public static void Join(MainWindow h, List<string> files)
        {
            if (files.Count < 2) return; if (files.Count > 4) files = files.Take(4).ToList();
            string ff = FF.Find();
            if (ff == null) { Ui.Info(h, "Join videos", "FFmpeg was not found. Set its path in Settings (FFmpeg)."); return; }
            List<string> order = new List<string>(files); bool go = false;
            Window d = Ui.Dialog(h, "Join videos", 520, 10); d.SizeToContent = SizeToContent.Height; d.ResizeMode = ResizeMode.NoResize;
            StackPanel sp = new StackPanel(); sp.Margin = new Thickness(20);
            TextBlock intro = Ui.Label("The videos play one after another in this order. Use the arrows to change it.", false); intro.TextWrapping = TextWrapping.Wrap; intro.Margin = new Thickness(0, 0, 0, 10); sp.Children.Add(intro);
            DockPanel row = new DockPanel();
            StackPanel arrows = new StackPanel(); arrows.Margin = new Thickness(10, 0, 0, 0); DockPanel.SetDock(arrows, Dock.Right);
            ListBox lb = new ListBox(); lb.Height = 150;
            Action fill = delegate { int s = lb.SelectedIndex; lb.Items.Clear(); for (int i = 0; i < order.Count; i++) lb.Items.Add((i + 1) + ".  " + Path.GetFileName(order[i])); if (s >= 0 && s < order.Count) lb.SelectedIndex = s; };
            Action<int> move = delegate(int dlt)
            {
                int i = lb.SelectedIndex, j = i + dlt; if (i < 0 || j < 0 || j >= order.Count) return;
                string t = order[i]; order[i] = order[j]; order[j] = t; lb.SelectedIndex = j; fill(); lb.SelectedIndex = j;
            };
            Button up = new Button { Content = "▲ Up", Padding = new Thickness(10, 4, 10, 4), Margin = new Thickness(0, 0, 0, 6) }; up.Click += delegate { move(-1); };
            Button dn = new Button { Content = "▼ Down", Padding = new Thickness(10, 4, 10, 4) }; dn.Click += delegate { move(1); };
            arrows.Children.Add(up); arrows.Children.Add(dn); row.Children.Add(arrows); row.Children.Add(lb); sp.Children.Add(row);
            TextBlock note = Ui.Label("Saved next to the first video as name_joined.mp4. Clips are matched to the first one’s size and frame rate (black bars if the shape differs) and encoded as high-quality H.264. Audio is kept when every clip has it.", true);
            note.TextWrapping = TextWrapping.Wrap; note.Margin = new Thickness(0, 10, 0, 14); note.FontSize = 11; sp.Children.Add(note);
            StackPanel bp = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
            Button ok = new Button { Content = "Join " + order.Count + " videos", MinWidth = 130, Padding = new Thickness(12, 5, 12, 5), Style = Ui.St("AccentBtn"), IsDefault = true };
            Button cancel = new Button { Content = "Cancel", MinWidth = 84, Margin = new Thickness(8, 0, 0, 0) };
            ok.Click += delegate { go = true; d.Close(); }; cancel.Click += delegate { d.Close(); };
            bp.Children.Add(ok); bp.Children.Add(cancel); sp.Children.Add(bp);
            d.Content = sp; fill(); d.ShowDialog();
            if (!go) return;

            string first = order[0];
            RunScanJoin(h, ff, order, first);
        }

        static void RunScanJoin(MainWindow h, string ff, List<string> order, string first)
        {
            Lifesavers.RunScan(h, "Joining videos", "Joining " + order.Count + " videos. Long videos take a while; Cancel stops it and removes the partial file.", delegate(ScanState sc)
            {
                sc.Dir = "Reading the videos…";
                List<Info> infos = order.Select(delegate(string f) { return Probe(ff, f); }).ToList();
                Info a = infos[0]; int W = a.W / 2 * 2, H = a.H / 2 * 2; if (W < 2) W = 2; if (H < 2) H = 2;
                bool audio = infos.All(delegate(Info x) { return x.Audio; });
                string fps = a.Fps.ToString("0.###", CultureInfo.InvariantCulture);
                System.Text.StringBuilder g = new System.Text.StringBuilder(), cat = new System.Text.StringBuilder();
                for (int i = 0; i < order.Count; i++)
                {
                    g.Append("[" + i + ":v]scale=" + W + ":" + H + ":force_original_aspect_ratio=decrease,pad=" + W + ":" + H + ":(ow-iw)/2:(oh-ih)/2,setsar=1,fps=" + fps + ",format=yuv420p[v" + i + "];");
                    if (audio) g.Append("[" + i + ":a]aresample=48000,aformat=sample_fmts=fltp:channel_layouts=stereo[a" + i + "];");
                    cat.Append("[v" + i + "]"); if (audio) cat.Append("[a" + i + "]");
                }
                g.Append(cat.ToString() + "concat=n=" + order.Count + ":v=1:a=" + (audio ? 1 : 0) + "[v]" + (audio ? "[a]" : ""));
                string outp = PathUtil.Unique(Path.Combine(Path.GetDirectoryName(first), Path.GetFileNameWithoutExtension(first) + "_joined.mp4"));
                string inputs = string.Join(" ", order.Select(delegate(string f) { return "-i " + Quote(f); }).ToArray());
                string args = "-y -hide_banner -loglevel error " + inputs + " -filter_complex " + Quote(g.ToString()) + " -map [v]" + (audio ? " -map [a]" : "") + " -c:v libx264 -preset medium -crf 17 -pix_fmt yuv420p" + (audio ? " -c:a aac -b:a 192k" : "") + " -movflags +faststart " + Quote(outp);
                sc.Dir = Path.GetFileName(outp);
                string err = Run(ff, args, sc);
                if (err != null) { try { File.Delete(outp); } catch { } return new object[] { null, err, audio }; }
                Log.Op("JOIN", first, outp);
                return new object[] { outp, null, audio };
            }, delegate(object res)
            {
                object[] r = (object[])res; string outp = (string)r[0];
                if (outp == null) { if ((string)r[1] != "Cancelled") Ui.Info(h, "Join videos", "Could not join: " + r[1]); return; }
                string pick = Ui.Choose(h, "Videos joined", Path.GetFileName(outp) + " is ready, " + Fmt.Size(new FileInfo(outp).Length) + "." + ((bool)r[2] ? "" : " At least one clip had no sound, so the result has none."), "Show in folder", "Close");
                if (pick == "Show in folder") Reveal(outp);
            });
        }

        // ------------------------------------------------------------------ reverse
        static string VideoUtilities()
        {
            string set = S.Get("media.videoUtils", ""); if (set.Length > 0 && File.Exists(set)) return set;
            try
            {
                string here = Path.GetDirectoryName(AppInfo.ExePath), parent = Path.GetDirectoryName(here);
                if (parent != null) { string p = Path.Combine(parent, "Video Utilities", "Video Utilities.exe"); if (File.Exists(p)) return p; }
            }
            catch { }
            return null;
        }

        public static void Reverse(MainWindow h, string file)
        {
            string vu = VideoUtilities();
            if (vu != null)
            {
                // the Video Utilities app keeps resolution, codec, bit rate and audio of the source and handles long videos
                try { Process.Start(new ProcessStartInfo(vu, Quote(file)) { UseShellExecute = false, WorkingDirectory = Path.GetDirectoryName(vu) }); h.Toast("Reversing in Video Utilities — the result is saved next to the video as name_reversed"); return; }
                catch (Exception ex) { Log.Error("reverse", ex); }
            }
            string ff = FF.Find();
            if (ff == null) { Ui.Info(h, "Reverse video", "FFmpeg was not found. Set its path in Settings (FFmpeg)."); return; }
            long size = new FileInfo(file).Length;
            if (size > 200L * 1024 * 1024) { Ui.Info(h, "Reverse video", "This video is large (" + Fmt.Size(size) + "). Reversing needs the whole clip in memory, so only videos up to 200 MB are reversed here. Use Video Utilities for long videos."); return; }
            Lifesavers.RunScan(h, "Reversing video", "Reversing " + Path.GetFileName(file) + ". Cancel stops it and removes the partial file.", delegate(ScanState sc)
            {
                Info i = Probe(ff, file);
                string ext = Path.GetExtension(file).ToLowerInvariant(); if (ext != ".mp4" && ext != ".mov" && ext != ".mkv" && ext != ".webm") ext = ".mp4";
                string outp = PathUtil.Unique(Path.Combine(Path.GetDirectoryName(file), Path.GetFileNameWithoutExtension(file) + "_reversed" + ext));
                string args = "-y -hide_banner -loglevel error -i " + Quote(file) + " -vf reverse" + (i.Audio ? " -af areverse" : "") + " -c:v libx264 -preset medium -crf 17 -pix_fmt yuv420p" + (i.Audio ? " -c:a aac -b:a 192k" : "") + " " + Quote(outp);
                sc.Dir = Path.GetFileName(outp);
                string err = Run(ff, args, sc);
                if (err != null) { try { File.Delete(outp); } catch { } return new object[] { null, err }; }
                Log.Op("REVERSE", file, outp); return new object[] { outp, null };
            }, delegate(object res)
            {
                object[] r = (object[])res; string outp = (string)r[0];
                if (outp == null) { if ((string)r[1] != "Cancelled") Ui.Info(h, "Reverse video", "Could not reverse: " + r[1]); return; }
                string pick = Ui.Choose(h, "Video reversed", Path.GetFileName(outp) + " is ready.", "Show in folder", "Close");
                if (pick == "Show in folder") Reveal(outp);
            });
        }
    }
}
