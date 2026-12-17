// HyperPane - Designed by Nadhim Al.riyami
// Optimize: make images and videos smaller. Originals are never changed; "_small" copies are written next to them.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace HyperPane
{
    static partial class Lifesavers
    {
        static readonly HashSet<string> OptImg = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "png", "jpg", "jpeg", "bmp", "tif", "tiff" };
        static readonly HashSet<string> OptVid = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "mp4", "mov", "mkv", "avi", "webm", "wmv", "m4v", "flv", "mpg", "mpeg", "ts" };

        public static bool CanOptimize(FileItem f) { return !f.IsDir && (OptImg.Contains(f.Ext) || OptVid.Contains(f.Ext)); }

        public static void Optimize(MainWindow h, List<string> files)
        {
            List<string> imgs = files.Where(delegate(string f) { return OptImg.Contains(System.IO.Path.GetExtension(f).TrimStart('.')); }).ToList();
            List<string> vids = files.Where(delegate(string f) { return OptVid.Contains(System.IO.Path.GetExtension(f).TrimStart('.')); }).ToList();
            if (imgs.Count + vids.Count == 0) { h.Toast("Select images or videos first"); return; }
            string ff = vids.Count > 0 ? FF.Find() : null;
            if (vids.Count > 0 && ff == null) { Ui.Info(h, "Optimize", "Videos need FFmpeg. Set its path in Settings (FFmpeg) or put ffmpeg.exe next to HyperPane. Images can still be optimized: select only images."); if (imgs.Count == 0) return; vids.Clear(); }

            Window d = Ui.Dialog(h, "Optimize (make smaller)", 540, 10); d.SizeToContent = SizeToContent.Height; d.ResizeMode = ResizeMode.NoResize;
            StackPanel sp = new StackPanel(); sp.Margin = new Thickness(20);
            TextBlock intro = Ui.Label(imgs.Count + " image(s), " + vids.Count + " video(s). Smaller copies named “…_small” are written next to the originals; the originals are not touched. If a copy would not be smaller it is thrown away.", true);
            intro.TextWrapping = TextWrapping.Wrap; intro.Margin = new Thickness(0, 0, 0, 12); sp.Children.Add(intro);
            RadioButton rLight = new RadioButton { Content = "Light — hardly visible change (images quality 90, video CRF 23)", Margin = new Thickness(0, 3, 0, 3) };
            RadioButton rBal = new RadioButton { Content = "Balanced — good for most files (images quality 82, video CRF 26)", IsChecked = true, Margin = new Thickness(0, 3, 0, 3) };
            RadioButton rStrong = new RadioButton { Content = "Strong — smallest size (images quality 72, video CRF 30)", Margin = new Thickness(0, 3, 0, 8) };
            sp.Children.Add(rLight); sp.Children.Add(rBal); sp.Children.Add(rStrong);
            StackPanel cp = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 6) };
            cp.Children.Add(Ui.Label("Limit size to   ", true));
            ComboBox cap = new ComboBox { Width = 230 };
            string[] capNames = new string[] { "Keep the original size", "Longest side 4096 px  (video 2160p)", "Longest side 2560 px  (video 1440p)", "Longest side 1920 px  (video 1080p)", "Longest side 1280 px  (video 720p)" };
            int[] capPx = new int[] { 0, 4096, 2560, 1920, 1280 }; int[] capVid = new int[] { 0, 2160, 1440, 1080, 720 };
            foreach (string c in capNames) cap.Items.Add(c);
            cap.SelectedIndex = 0; cp.Children.Add(cap); sp.Children.Add(cp);
            TextBlock note = Ui.Label("PNG pictures are shrunk without any quality loss (unused transparency removed, small colour sets packed). JPEG and video are re-compressed, which loses a little quality.", true);
            note.TextWrapping = TextWrapping.Wrap; note.Margin = new Thickness(0, 4, 0, 14); sp.Children.Add(note);
            StackPanel bp = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
            Button go = new Button { Content = "Start", MinWidth = 90, Style = Ui.St("AccentBtn"), IsDefault = true };
            Button cancel = new Button { Content = "Cancel", MinWidth = 84, Margin = new Thickness(8, 0, 0, 0) }; cancel.Click += delegate { d.Close(); };
            bool started = false;
            go.Click += delegate
            {
                started = true;
                int lvl = rLight.IsChecked == true ? 0 : rStrong.IsChecked == true ? 2 : 1, ci = Math.Max(0, cap.SelectedIndex);
                d.Close();
                RunOptimize(h, imgs, vids, ff, lvl, capPx[ci], capVid[ci]);
            };
            bp.Children.Add(go); bp.Children.Add(cancel); sp.Children.Add(bp);
            d.Content = sp; d.ShowDialog();
        }

        static void RunOptimize(MainWindow h, List<string> imgs, List<string> vids, string ff, int lvl, int maxPx, int maxVid)
        {
            int total = imgs.Count + vids.Count;
            RunScan(h, "Making files smaller", "Optimizing " + total + " file(s). Videos can take a while; Cancel stops after the current file.", delegate(ScanState sc)
            {
                List<RRow> rows = new List<RRow>(); long before = 0, after = 0;
                int[] jpgQ = new int[] { 90, 82, 72 }, crf = new int[] { 23, 26, 30 };
                foreach (string f in imgs.Concat(vids))
                {
                    if (sc.Cancel) break;
                    sc.Dir = System.IO.Path.GetFileName(f);
                    bool isVid = OptVid.Contains(System.IO.Path.GetExtension(f).TrimStart('.'));
                    string outp = null; long orig = 0, now = 0; string why = null;
                    try
                    {
                        orig = new FileInfo(f).Length;
                        string dir = System.IO.Path.GetDirectoryName(f), stem = System.IO.Path.GetFileNameWithoutExtension(f), ext = System.IO.Path.GetExtension(f).ToLowerInvariant();
                        if (isVid)
                        {
                            outp = PathUtil.Unique(System.IO.Path.Combine(dir, stem + "_small.mp4"));
                            string vf = maxVid > 0 ? "-vf \"scale=-2:'min(trunc(ih/2)*2," + maxVid + ")'\" " : "-vf \"scale=trunc(iw/2)*2:trunc(ih/2)*2\" ";
                            string args = "-y -hide_banner -loglevel error -i \"" + f + "\" -map_metadata 0 " + vf + "-c:v libx264 -preset medium -crf " + crf[lvl] + " -pix_fmt yuv420p -c:a aac -b:a 128k -movflags +faststart \"" + outp + "\"";
                            ProcessStartInfo psi = new ProcessStartInfo(ff, args); psi.CreateNoWindow = true; psi.UseShellExecute = false; psi.RedirectStandardError = true;
                            using (Process p = Process.Start(psi))
                            {
                                System.Threading.Tasks.Task<string> err = p.StandardError.ReadToEndAsync();
                                while (!p.WaitForExit(300)) if (sc.Cancel) { try { p.Kill(); } catch { } break; }
                                if (sc.Cancel) { try { File.Delete(outp); } catch { } outp = null; break; }
                                if (p.ExitCode != 0) { why = "FFmpeg could not convert it"; try { File.Delete(outp); } catch { } outp = null; }
                            }
                        }
                        else
                        {
                            bool lossless = ext == ".png" || ext == ".bmp" || ext == ".tif" || ext == ".tiff";
                            string oext = lossless ? ".png" : ext;
                            outp = PathUtil.Unique(System.IO.Path.Combine(dir, stem + "_small" + oext));
                            byte[] data = OptimizeImage(f, ext == ".png" || ext == ".bmp" || ext == ".tif" || ext == ".tiff", jpgQ[lvl], maxPx);
                            if (data == null) { why = "could not be read"; outp = null; }
                            else File.WriteAllBytes(outp, data);
                        }
                        if (outp != null)
                        {
                            now = new FileInfo(outp).Length;
                            if (now >= orig - orig / 50) { try { File.Delete(outp); } catch { } why = "already as small as it gets"; outp = null; }
                        }
                    }
                    catch (Exception ex) { Log.Error("optimize", ex); why = "failed: " + ex.Message; if (outp != null) { try { File.Delete(outp); } catch { } outp = null; } }
                    sc.Files++;
                    if (outp != null)
                    {
                        before += orig; after += now; Log.Op("OPTIMIZE", f, outp);
                        rows.Add(new RRow { Path = f, Left = System.IO.Path.GetFileName(f) + "  →  " + System.IO.Path.GetFileName(outp), Right = Fmt.Size(orig) + " → " + Fmt.Size(now) + "  (−" + (100 - now * 100 / Math.Max(1, orig)) + "%)" });
                    }
                    else rows.Add(new RRow { Path = f, Left = System.IO.Path.GetFileName(f) + "  —  " + (why ?? "skipped"), Right = Fmt.Size(orig) });
                }
                return new object[] { rows, before, after };
            }, delegate(object res)
            {
                object[] r = (object[])res; long b = (long)r[1], a = (long)r[2];
                Report(h, "Optimize finished", (b > 0 ? "Saved " + Fmt.Size(b - a) + " (" + Fmt.Size(b) + " → " + Fmt.Size(a) + "). " : "No file got smaller. ") +
                    "Check a few results, then select the rows of files you no longer need and use Move to Recycle Bin: that removes the ORIGINALS (the small copies stay).", (List<RRow>)r[0], true);
            });
        }

        /// <summary>Returns the smallest encoding found, or null if the picture cannot be read.</summary>
        static byte[] OptimizeImage(string path, bool png, int jpgQuality, int maxPx)
        {
            BitmapSource src = LoadBmp(path);
            int W = src.PixelWidth, H = src.PixelHeight;
            if (maxPx > 0 && Math.Max(W, H) > maxPx)
            {
                double k = (double)maxPx / Math.Max(W, H); int nw = Math.Max(1, (int)Math.Round(W * k)), nh = Math.Max(1, (int)Math.Round(H * k));
                DrawingVisual dv = new DrawingVisual(); RenderOptions.SetBitmapScalingMode(dv, BitmapScalingMode.Fant);
                using (DrawingContext dc = dv.RenderOpen()) dc.DrawImage(src, new Rect(0, 0, nw, nh));
                RenderTargetBitmap rtb = new RenderTargetBitmap(nw, nh, 96, 96, PixelFormats.Pbgra32); rtb.Render(dv); rtb.Freeze();
                src = rtb; W = nw; H = nh;
            }
            if (!png)
            {
                FormatConvertedBitmap rgb = new FormatConvertedBitmap(src, PixelFormats.Bgr24, null, 0);
                JpegBitmapEncoder je = new JpegBitmapEncoder { QualityLevel = jpgQuality }; je.Frames.Add(BitmapFrame.Create(rgb));
                using (MemoryStream ms = new MemoryStream()) { je.Save(ms); return ms.ToArray(); }
            }
            // lossless: drop an unused alpha channel, or pack up to 256 colours into a palette
            FormatConvertedBitmap c = new FormatConvertedBitmap(src, PixelFormats.Bgra32, null, 0);
            byte[] px = new byte[W * H * 4]; c.CopyPixels(px, W * 4, 0);
            bool opaque = true; Dictionary<int, int> pal = new Dictionary<int, int>(); bool tooMany = false;
            for (int i = 0; i < px.Length; i += 4)
            {
                if (px[i + 3] != 255) opaque = false;
                if (!tooMany)
                {
                    int key = px[i] | (px[i + 1] << 8) | (px[i + 2] << 16) | (px[i + 3] << 24);
                    if (!pal.ContainsKey(key)) { if (pal.Count >= 256) tooMany = true; else pal[key] = pal.Count; }
                }
            }
            byte[] best = null;
            Action<BitmapSource> tryEnc = delegate(BitmapSource bs)
            {
                PngBitmapEncoder pe = new PngBitmapEncoder(); pe.Frames.Add(BitmapFrame.Create(bs));
                using (MemoryStream ms = new MemoryStream()) { pe.Save(ms); if (best == null || ms.Length < best.Length) best = ms.ToArray(); }
            };
            if (!tooMany)
            {
                List<Color> cols = new List<Color>(new Color[pal.Count]);
                foreach (KeyValuePair<int, int> kv in pal) cols[kv.Value] = Color.FromArgb((byte)(kv.Key >> 24), (byte)(kv.Key >> 16), (byte)(kv.Key >> 8), (byte)kv.Key);
                byte[] idx = new byte[W * H];
                for (int i = 0, j = 0; i < px.Length; i += 4, j++) idx[j] = (byte)pal[px[i] | (px[i + 1] << 8) | (px[i + 2] << 16) | (px[i + 3] << 24)];
                tryEnc(BitmapSource.Create(W, H, 96, 96, PixelFormats.Indexed8, new BitmapPalette(cols), idx, W));
            }
            if (opaque) tryEnc(new FormatConvertedBitmap(src, PixelFormats.Bgr24, null, 0));
            tryEnc(c);
            return best;
        }
    }
}
