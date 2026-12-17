// HyperPane - Designed by Nadhim Al.riyami
// Rescue tools, part 2: compare two files, image tools (resize / trim / slice), recent actions and overwritten-file copies.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace HyperPane
{
    static partial class Lifesavers
    {
        // ------------------------------------------------------------------ compare two files
        static BitmapSource LoadBmp(string p)
        {
            BitmapImage bi = new BitmapImage(); bi.BeginInit();
            bi.CacheOption = BitmapCacheOption.OnLoad; bi.CreateOptions = BitmapCreateOptions.IgnoreColorProfile; bi.UriSource = new Uri(p);
            bi.EndInit(); bi.Freeze(); return bi;
        }

        static bool LooksBinary(string p)
        {
            try
            {
                using (FileStream fs = File.OpenRead(p))
                {
                    byte[] b = new byte[4096]; int n = fs.Read(b, 0, b.Length);
                    for (int i = 0; i < n; i++) if (b[i] == 0) return true;
                }
            }
            catch { return true; }
            return false;
        }

        public static void Compare(MainWindow h, string a, string b)
        {
            string ea = System.IO.Path.GetExtension(a).TrimStart('.'), eb = System.IO.Path.GetExtension(b).TrimStart('.');
            if (TexExts.Contains(ea) && TexExts.Contains(eb))
            {
                BitmapSource ia = null, ib = null;
                try { ia = LoadBmp(a); ib = LoadBmp(b); } catch { ia = null; }
                if (ia != null && ib != null) { CompareImages(h, a, b, ia, ib); return; }
            }
            long la = new FileInfo(a).Length, lb2 = new FileInfo(b).Length;
            if (!LooksBinary(a) && !LooksBinary(b) && la < 8 * 1024 * 1024 && lb2 < 8 * 1024 * 1024) { CompareText(h, a, b); return; }
            // anything else: same or not, and where the first difference is
            long diffAt = -1;
            try
            {
                using (FileStream fa = File.OpenRead(a)) using (FileStream fb = File.OpenRead(b))
                {
                    byte[] x = new byte[65536], y = new byte[65536]; long pos = 0;
                    while (diffAt < 0)
                    {
                        int n1 = fa.Read(x, 0, x.Length), n2 = fb.Read(y, 0, y.Length);
                        if (n1 == 0 && n2 == 0) break;
                        int n = Math.Min(n1, n2);
                        for (int i = 0; i < n; i++) if (x[i] != y[i]) { diffAt = pos + i; break; }
                        if (diffAt < 0 && n1 != n2) diffAt = pos + n;
                        pos += n;
                    }
                }
            }
            catch (Exception ex) { Ui.Info(h, "Compare", "Could not read the files: " + ex.Message); return; }
            Ui.Info(h, "Compare",
                System.IO.Path.GetFileName(a) + ":  " + Fmt.Size(la) + ",  " + File.GetLastWriteTime(a).ToString("yyyy-MM-dd HH:mm") + "\n" +
                System.IO.Path.GetFileName(b) + ":  " + Fmt.Size(lb2) + ",  " + File.GetLastWriteTime(b).ToString("yyyy-MM-dd HH:mm") + "\n\n" +
                (diffAt < 0 ? "The two files are identical." : "The files differ. The first difference is at byte " + diffAt.ToString("N0") + "."));
        }

        static void CompareImages(MainWindow h, string pa, string pb, BitmapSource sa, BitmapSource sb)
        {
            Window d = Ui.Dialog(h, "Compare images", 1180, 760);
            DockPanel dp = new DockPanel(); dp.Margin = new Thickness(12);
            StackPanel bar = new StackPanel(); bar.Orientation = Orientation.Horizontal; bar.Margin = new Thickness(0, 0, 0, 10);
            DockPanel.SetDock(bar, Dock.Top); dp.Children.Add(bar);
            TextBlock info = Ui.Label("", true); info.Margin = new Thickness(0, 8, 0, 0); info.TextWrapping = TextWrapping.Wrap;
            DockPanel.SetDock(info, Dock.Bottom); dp.Children.Add(info);

            Image ia = new Image { Source = sa, Stretch = Stretch.Uniform }, ib = new Image { Source = sb, Stretch = Stretch.Uniform };
            RenderOptions.SetBitmapScalingMode(ia, BitmapScalingMode.NearestNeighbor); RenderOptions.SetBitmapScalingMode(ib, BitmapScalingMode.NearestNeighbor);
            Image idf = new Image { Stretch = Stretch.Uniform }; RenderOptions.SetBitmapScalingMode(idf, BitmapScalingMode.NearestNeighbor);

            // difference picture
            int W = Math.Max(sa.PixelWidth, sb.PixelWidth), H = Math.Max(sa.PixelHeight, sb.PixelHeight);
            long diffCount = 0;
            try
            {
                FormatConvertedBitmap ca = new FormatConvertedBitmap(sa, PixelFormats.Bgra32, null, 0), cb = new FormatConvertedBitmap(sb, PixelFormats.Bgra32, null, 0);
                byte[] pa4 = new byte[sa.PixelWidth * sa.PixelHeight * 4], pb4 = new byte[sb.PixelWidth * sb.PixelHeight * 4];
                ca.CopyPixels(pa4, sa.PixelWidth * 4, 0); cb.CopyPixels(pb4, sb.PixelWidth * 4, 0);
                byte[] o = new byte[W * H * 4];
                for (int y = 0; y < H; y++)
                    for (int x = 0; x < W; x++)
                    {
                        int oi = (y * W + x) * 4; bool inA = x < sa.PixelWidth && y < sa.PixelHeight, inB = x < sb.PixelWidth && y < sb.PixelHeight;
                        int dv;
                        if (inA && inB)
                        {
                            int ai = (y * sa.PixelWidth + x) * 4, bi = (y * sb.PixelWidth + x) * 4;
                            dv = Math.Abs(pa4[ai] - pb4[bi]) + Math.Abs(pa4[ai + 1] - pb4[bi + 1]) + Math.Abs(pa4[ai + 2] - pb4[bi + 2]) + Math.Abs(pa4[ai + 3] - pb4[bi + 3]);
                        }
                        else dv = 600;
                        if (dv == 0) { o[oi] = 24; o[oi + 1] = 24; o[oi + 2] = 24; o[oi + 3] = 255; }
                        else { diffCount++; o[oi] = 40; o[oi + 1] = 40; o[oi + 2] = (byte)Math.Min(255, 110 + dv); o[oi + 3] = 255; }
                    }
                idf.Source = BitmapSource.Create(W, H, 96, 96, PixelFormats.Bgra32, null, o, W * 4);
            }
            catch (Exception ex) { Log.Error("compare", ex); }

            Grid side = new Grid(); side.ColumnDefinitions.Add(new ColumnDefinition()); side.ColumnDefinitions.Add(new ColumnDefinition());
            Grid.SetColumn(ib, 1); side.Children.Add(ia); side.Children.Add(ib);
            Grid fade = new Grid(); Image fa = new Image { Source = sa, Stretch = Stretch.Uniform }, fb = new Image { Source = sb, Stretch = Stretch.Uniform, Opacity = 0.5 };
            RenderOptions.SetBitmapScalingMode(fa, BitmapScalingMode.NearestNeighbor); RenderOptions.SetBitmapScalingMode(fb, BitmapScalingMode.NearestNeighbor);
            fade.Children.Add(fa); fade.Children.Add(fb);
            Border host = new Border(); host.Child = side;
            Slider sl = new Slider(); sl.Minimum = 0; sl.Maximum = 1; sl.Value = 0.5; sl.Width = 220; sl.Margin = new Thickness(12, 0, 0, 0); sl.Visibility = Visibility.Collapsed; sl.VerticalAlignment = VerticalAlignment.Center;
            sl.ValueChanged += delegate { fb.Opacity = sl.Value; };

            Action<string> show = delegate(string mode)
            {
                host.Child = mode == "diff" ? (UIElement)idf : mode == "fade" ? (UIElement)fade : (UIElement)side;
                sl.Visibility = mode == "fade" ? Visibility.Visible : Visibility.Collapsed;
            };
            foreach (string[] m in new string[][] { new string[] { "Side by side", "side" }, new string[] { "Differences (red)", "diff" }, new string[] { "Fade between", "fade" } })
            {
                string key = m[1];
                Button bt = new Button(); bt.Content = m[0]; bt.Margin = new Thickness(0, 0, 8, 0); bt.MinWidth = 120;
                bt.Click += delegate { show(key); };
                bar.Children.Add(bt);
            }
            bar.Children.Add(sl);
            info.Text = "Left: " + System.IO.Path.GetFileName(pa) + "  " + sa.PixelWidth + " × " + sa.PixelHeight + "      Right: " + System.IO.Path.GetFileName(pb) + "  " + sb.PixelWidth + " × " + sb.PixelHeight + "      " +
                (diffCount == 0 ? "The pictures are identical." : "Different pixels: " + diffCount.ToString("N0") + " (" + (diffCount * 100.0 / ((double)W * H)).ToString("0.00") + "%)");
            dp.Children.Add(host); d.Content = dp; d.Show();
        }

        sealed class DLine { public char Tag; public string Text; public int NoA, NoB; }

        static void CompareText(MainWindow h, string pa, string pb)
        {
            string[] A, B;
            try { A = File.ReadAllLines(pa); B = File.ReadAllLines(pb); }
            catch (Exception ex) { Ui.Info(h, "Compare", "Could not read the files: " + ex.Message); return; }
            int pre = 0;
            while (pre < A.Length && pre < B.Length && A[pre] == B[pre]) pre++;
            int suf = 0;
            while (suf < A.Length - pre && suf < B.Length - pre && A[A.Length - 1 - suf] == B[B.Length - 1 - suf]) suf++;
            int n = A.Length - pre - suf, m = B.Length - pre - suf;
            List<DLine> lines = new List<DLine>();
            for (int i = 0; i < pre; i++) lines.Add(new DLine { Tag = ' ', Text = A[i], NoA = i + 1, NoB = i + 1 });
            if ((long)n * m > 9000000L)
            {
                for (int i = 0; i < n; i++) lines.Add(new DLine { Tag = '-', Text = A[pre + i], NoA = pre + i + 1 });
                for (int j = 0; j < m; j++) lines.Add(new DLine { Tag = '+', Text = B[pre + j], NoB = pre + j + 1 });
            }
            else
            {
                int[,] t = new int[n + 1, m + 1];
                for (int i = n - 1; i >= 0; i--)
                    for (int j = m - 1; j >= 0; j--)
                        t[i, j] = A[pre + i] == B[pre + j] ? t[i + 1, j + 1] + 1 : Math.Max(t[i + 1, j], t[i, j + 1]);
                int x = 0, y = 0;
                while (x < n || y < m)
                {
                    if (x < n && y < m && A[pre + x] == B[pre + y]) { lines.Add(new DLine { Tag = ' ', Text = A[pre + x], NoA = pre + x + 1, NoB = pre + y + 1 }); x++; y++; }
                    else if (y < m && (x >= n || t[x, y + 1] >= t[x + 1, y])) { lines.Add(new DLine { Tag = '+', Text = B[pre + y], NoB = pre + y + 1 }); y++; }
                    else { lines.Add(new DLine { Tag = '-', Text = A[pre + x], NoA = pre + x + 1 }); x++; }
                }
            }
            for (int i = 0; i < suf; i++) lines.Add(new DLine { Tag = ' ', Text = A[A.Length - suf + i], NoA = A.Length - suf + i + 1, NoB = B.Length - suf + i + 1 });
            int adds = lines.Count(delegate(DLine l) { return l.Tag == '+'; }), dels = lines.Count(delegate(DLine l) { return l.Tag == '-'; });

            Window d = Ui.Dialog(h, "Compare text", 1100, 740);
            DockPanel dp = new DockPanel(); dp.Margin = new Thickness(12);
            TextBlock head = Ui.Label(adds + dels == 0 ? "The two files have identical text." : "Red: only in  " + System.IO.Path.GetFileName(pa) + "  (" + dels + " lines)      Green: only in  " + System.IO.Path.GetFileName(pb) + "  (" + adds + " lines)", true);
            head.Margin = new Thickness(0, 0, 0, 10); head.TextWrapping = TextWrapping.Wrap; DockPanel.SetDock(head, Dock.Top); dp.Children.Add(head);
            ListBox lb = new ListBox(); lb.FontFamily = Ui.Mono;
            // show changes with a little context; long runs of equal lines are folded
            int idx = 0;
            while (idx < lines.Count && lb.Items.Count < 6000)
            {
                if (lines[idx].Tag != ' ')
                {
                    DLine l = lines[idx];
                    TextBlock tb = new TextBlock(); tb.Text = l.Tag + " " + (l.Tag == '-' ? l.NoA : l.NoB).ToString().PadLeft(5) + "  " + l.Text; tb.Padding = new Thickness(4, 1, 4, 1);
                    tb.Background = new SolidColorBrush(l.Tag == '+' ? Color.FromArgb(70, 63, 185, 80) : Color.FromArgb(70, 248, 81, 73));
                    ListBoxItem it = new ListBoxItem(); it.Content = tb; lb.Items.Add(it); idx++; continue;
                }
                int end = idx; while (end < lines.Count && lines[end].Tag == ' ') end++;
                int run = end - idx;
                for (int k = idx; k < end; k++)
                {
                    bool near = (k - idx < 3 && idx > 0) || (end - k <= 3 && end < lines.Count);
                    if (run <= 9 || near || (idx == 0 && end == lines.Count && run <= 200))
                    {
                        TextBlock tb = new TextBlock(); tb.Text = "  " + lines[k].NoA.ToString().PadLeft(5) + "  " + lines[k].Text; tb.Padding = new Thickness(4, 1, 4, 1);
                        tb.SetResourceReference(TextBlock.ForegroundProperty, "TextDim");
                        ListBoxItem it = new ListBoxItem(); it.Content = tb; lb.Items.Add(it);
                    }
                    else if (k - idx == 3 || (idx == 0 && k == idx))
                    {
                        TextBlock tb = Ui.Label("⋯  " + (run - 6 > 0 ? run - 6 : run) + " unchanged lines", true); tb.Padding = new Thickness(4, 4, 4, 4);
                        ListBoxItem it = new ListBoxItem(); it.Content = tb; lb.Items.Add(it);
                    }
                }
                idx = end;
            }
            dp.Children.Add(lb); d.Content = dp; d.Show();
        }

        // ------------------------------------------------------------------ image tools: resize, trim, slice
        public static void ImageTools(MainWindow h, List<string> files)
        {
            files = files.Where(delegate(string f) { return TexExts.Contains(System.IO.Path.GetExtension(f).TrimStart('.')); }).ToList();
            if (files.Count == 0) { h.Toast("Select some images first"); return; }
            Window d = Ui.Dialog(h, "Image tools", 520, 10); d.SizeToContent = SizeToContent.Height; d.ResizeMode = ResizeMode.NoResize;
            StackPanel sp = new StackPanel(); sp.Margin = new Thickness(20);
            sp.Children.Add(Ui.Label(files.Count + " image(s). The originals are never changed; new files are written next to them.", true));
            ((TextBlock)sp.Children[0]).TextWrapping = TextWrapping.Wrap; ((TextBlock)sp.Children[0]).Margin = new Thickness(0, 0, 0, 12);
            RadioButton rResize = new RadioButton { Content = "Resize", IsChecked = true, Margin = new Thickness(0, 4, 0, 2) };
            RadioButton rTrim = new RadioButton { Content = "Trim transparent edges", Margin = new Thickness(0, 4, 0, 2) };
            RadioButton rSlice = new RadioButton { Content = "Slice into a grid (sprite sheet to separate images)", Margin = new Thickness(0, 4, 0, 2) };
            sp.Children.Add(rResize);
            StackPanel pr = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(22, 2, 0, 6) };
            TextBox tPct = new TextBox { Text = "50", Width = 60 }, tMax = new TextBox { Text = "", Width = 70 };
            pr.Children.Add(Ui.Label("Scale to", true)); pr.Children.Add(tPct); pr.Children.Add(Ui.Label(" %      or longest side", true)); pr.Children.Add(tMax); pr.Children.Add(Ui.Label(" px (leave empty to use %)", true));
            sp.Children.Add(pr);
            CheckBox sharp = new CheckBox { Content = "Keep pixels sharp (best for pixel art)", Margin = new Thickness(22, 0, 0, 8) };
            sp.Children.Add(sharp);
            sp.Children.Add(rTrim);
            StackPanel pt = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(22, 2, 0, 6) };
            TextBox tPad = new TextBox { Text = "0", Width = 50 };
            pt.Children.Add(Ui.Label("Keep a margin of", true)); pt.Children.Add(tPad); pt.Children.Add(Ui.Label(" px", true));
            sp.Children.Add(pt);
            sp.Children.Add(rSlice);
            StackPanel ps = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(22, 2, 0, 12) };
            TextBox tCols = new TextBox { Text = "4", Width = 50 }, tRows = new TextBox { Text = "4", Width = 50 };
            ps.Children.Add(Ui.Label("Columns", true)); ps.Children.Add(tCols); ps.Children.Add(Ui.Label("   Rows ", true)); ps.Children.Add(tRows);
            sp.Children.Add(ps);
            StackPanel bp = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
            Button go = new Button { Content = "Start", MinWidth = 90, Style = Ui.St("AccentBtn"), IsDefault = true };
            Button cancel = new Button { Content = "Cancel", MinWidth = 84, Margin = new Thickness(8, 0, 0, 0) };
            cancel.Click += delegate { d.Close(); };
            go.Click += delegate
            {
                int mode = rTrim.IsChecked == true ? 1 : rSlice.IsChecked == true ? 2 : 0;
                double pct; int maxSide, pad, cols, rowsN;
                double.TryParse(tPct.Text.Trim(), out pct); int.TryParse(tMax.Text.Trim(), out maxSide); int.TryParse(tPad.Text.Trim(), out pad);
                int.TryParse(tCols.Text.Trim(), out cols); int.TryParse(tRows.Text.Trim(), out rowsN);
                if (mode == 0 && maxSide <= 0 && (pct <= 0 || pct > 800)) { h.Toast("Enter a scale between 1 and 800 %, or a size in px"); return; }
                if (mode == 2 && (cols < 1 || rowsN < 1 || cols * rowsN > 400)) { h.Toast("Columns and rows must be at least 1"); return; }
                bool nn = sharp.IsChecked == true; if (pad < 0) pad = 0;
                d.Close();
                h.Toast("Working on " + files.Count + " image(s)…");
                Task.Factory.StartNew(delegate
                {
                    int made = 0, failed = 0;
                    foreach (string f in files)
                    {
                        try { made += DoImage(f, mode, pct, maxSide, nn, pad, cols, rowsN); }
                        catch (Exception ex) { failed++; Log.Error("imagetools", ex); }
                    }
                    h.Dispatcher.BeginInvoke(new Action(delegate { h.Toast("Wrote " + made + " image(s)" + (failed > 0 ? ", " + failed + " failed" : "")); }));
                });
            };
            bp.Children.Add(go); bp.Children.Add(cancel); sp.Children.Add(bp);
            d.Content = sp; d.ShowDialog();
        }

        static int DoImage(string path, int mode, double pct, int maxSide, bool nearest, int pad, int cols, int rows)
        {
            BitmapSource src = LoadBmp(path);
            string dir = System.IO.Path.GetDirectoryName(path), stem = System.IO.Path.GetFileNameWithoutExtension(path), ext = System.IO.Path.GetExtension(path).ToLowerInvariant();
            int W = src.PixelWidth, H = src.PixelHeight;
            if (mode == 0)
            {
                double k = maxSide > 0 ? (double)maxSide / Math.Max(W, H) : pct / 100.0;
                int nw = Math.Max(1, (int)Math.Round(W * k)), nh = Math.Max(1, (int)Math.Round(H * k));
                DrawingVisual dv = new DrawingVisual();
                RenderOptions.SetBitmapScalingMode(dv, nearest ? BitmapScalingMode.NearestNeighbor : BitmapScalingMode.Fant);
                using (DrawingContext dc = dv.RenderOpen()) dc.DrawImage(src, new Rect(0, 0, nw, nh));
                RenderTargetBitmap rtb = new RenderTargetBitmap(nw, nh, 96, 96, PixelFormats.Pbgra32); rtb.Render(dv);
                SaveImage(rtb, System.IO.Path.Combine(dir, stem + (maxSide > 0 ? "_" + nw + "x" + nh : "_" + (int)Math.Round(k * 100) + "pct") + ext));
                return 1;
            }
            if (mode == 1)
            {
                FormatConvertedBitmap c = new FormatConvertedBitmap(src, PixelFormats.Bgra32, null, 0);
                byte[] px = new byte[W * H * 4]; c.CopyPixels(px, W * 4, 0);
                int x0 = W, y0 = H, x1 = -1, y1 = -1;
                for (int y = 0; y < H; y++)
                    for (int x = 0; x < W; x++)
                        if (px[(y * W + x) * 4 + 3] > 0) { if (x < x0) x0 = x; if (x > x1) x1 = x; if (y < y0) y0 = y; if (y > y1) y1 = y; }
                if (x1 < 0) return 0;
                x0 = Math.Max(0, x0 - pad); y0 = Math.Max(0, y0 - pad); x1 = Math.Min(W - 1, x1 + pad); y1 = Math.Min(H - 1, y1 + pad);
                SaveImage(new CroppedBitmap(src, new Int32Rect(x0, y0, x1 - x0 + 1, y1 - y0 + 1)), System.IO.Path.Combine(dir, stem + "_trim" + ext));
                return 1;
            }
            int cw = W / cols, ch = H / rows, made = 0;
            if (cw < 1 || ch < 1) return 0;
            for (int r = 0; r < rows; r++)
                for (int cc = 0; cc < cols; cc++)
                {
                    SaveImage(new CroppedBitmap(src, new Int32Rect(cc * cw, r * ch, cw, ch)), System.IO.Path.Combine(dir, stem + "_r" + r + "_c" + cc + ext));
                    made++;
                }
            return made;
        }

        static void SaveImage(BitmapSource bmp, string path)
        {
            string ext = System.IO.Path.GetExtension(path).ToLowerInvariant();
            BitmapEncoder enc;
            if (ext == ".jpg" || ext == ".jpeg") enc = new JpegBitmapEncoder { QualityLevel = 92 };
            else if (ext == ".bmp") enc = new BmpBitmapEncoder();
            else if (ext == ".gif") enc = new GifBitmapEncoder();
            else if (ext == ".tif" || ext == ".tiff") enc = new TiffBitmapEncoder();
            else { enc = new PngBitmapEncoder(); }
            enc.Frames.Add(BitmapFrame.Create(bmp));
            string target = PathUtil.Unique(path);
            using (FileStream fs = File.Create(target)) enc.Save(fs);
            Log.Op("IMAGE-TOOL", target, null);
        }

        // ------------------------------------------------------------------ recent actions + copies of overwritten files
        public static void RecentActions(MainWindow h)
        {
            Window d = Ui.Dialog(h, "Recent actions and restore", 820, 640);
            DockPanel dp = new DockPanel(); dp.Margin = new Thickness(16);
            TextBlock t1 = Ui.Label("Latest renames, moves and deletes (newest first). Undo takes back the newest one, and can be repeated.", true); t1.TextWrapping = TextWrapping.Wrap; t1.Margin = new Thickness(0, 0, 0, 8);
            DockPanel.SetDock(t1, Dock.Top); dp.Children.Add(t1);
            StackPanel bar = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 12, 0, 0) };
            DockPanel.SetDock(bar, Dock.Bottom); dp.Children.Add(bar);
            Grid g = new Grid(); g.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) }); g.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); g.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            ListBox acts = new ListBox(); Grid.SetRow(acts, 0); g.Children.Add(acts);
            TextBlock t2 = Ui.Label(Overwritten.On
                ? "Copies of files that were replaced by a paste or move (kept " + S.I("ops.keepOverwrittenDays", 7) + " days). Restore puts the old version back."
                : "Overwrite copies are off. Turn on “Keep a copy of files that get overwritten” in Settings, File Operations & Safety, to be able to restore replaced files here.", true);
            t2.TextWrapping = TextWrapping.Wrap; t2.Margin = new Thickness(0, 14, 0, 6); Grid.SetRow(t2, 1); g.Children.Add(t2);
            ListBox kept = new ListBox(); Grid.SetRow(kept, 2); g.Children.Add(kept);
            dp.Children.Add(g);
            Action refill = delegate
            {
                acts.Items.Clear();
                List<string> hist = Undo.History(40);
                foreach (string s in hist) acts.Items.Add(new ListBoxItem { Content = s });
                if (hist.Count == 0) acts.Items.Add(new ListBoxItem { Content = Ui.Label("Nothing to undo.", true), IsEnabled = false });
                kept.Items.Clear();
                foreach (Overwritten.Entry e in Overwritten.List())
                    kept.Items.Add(new ListBoxItem { Tag = e, Content = e.Orig + "     " + Fmt.Size(e.Size) + "   replaced " + e.At.ToLocalTime().ToString("yyyy-MM-dd HH:mm") });
            };
            refill();
            Button undo = new Button { Content = "Undo the newest", MinWidth = 130, Style = Ui.St("AccentBtn") };
            undo.Click += delegate { h.Toast(Undo.Run()); refill(); };
            Button bin = new Button { Content = "Open Recycle Bin", MinWidth = 130, Margin = new Thickness(8, 0, 0, 0) };
            bin.Click += delegate { try { Shell.Open("shell:RecycleBinFolder"); } catch { } };
            Button rest = new Button { Content = "Restore selected copy", MinWidth = 150, Margin = new Thickness(8, 0, 0, 0) };
            rest.Click += delegate
            {
                ListBoxItem it = kept.SelectedItem as ListBoxItem; Overwritten.Entry e = it == null ? null : it.Tag as Overwritten.Entry;
                if (e == null) { h.Toast("Pick a copy in the lower list first"); return; }
                if (!Ui.Confirm(d, "Restore old version", "Put the old version of\n" + e.Orig + "\nback? The file that is there now is kept as a copy too.", "Restore")) return;
                h.Toast(Overwritten.Restore(e)); refill();
            };
            Button close = new Button { Content = "Close", MinWidth = 84, Margin = new Thickness(8, 0, 0, 0) }; close.Click += delegate { d.Close(); };
            bar.Children.Add(undo); bar.Children.Add(bin); bar.Children.Add(rest); bar.Children.Add(close);
            d.Content = dp; d.Show();
        }
    }

    /// <summary>Optional safety net: before a copy or move replaces a file, the old version is kept for a few days (off by default, size-capped).</summary>
    static class Overwritten
    {
        public sealed class Entry { public string Id, Orig; public long Size; public DateTime At; }
        static readonly object lk = new object();
        static string Dir { get { return System.IO.Path.Combine(Db.DataDir ?? System.IO.Path.GetTempPath(), "Overwritten"); } }
        static string Index { get { return System.IO.Path.Combine(Dir, "index.tsv"); } }
        public static bool On { get { return S.B("ops.keepOverwritten", false); } }

        public static void Stash(string file)
        {
            try
            {
                FileInfo fi = new FileInfo(file); if (!fi.Exists) return;
                if (fi.Length > (long)S.I("ops.keepOverwrittenMaxMB", 200) * 1024 * 1024) return;
                lock (lk)
                {
                    Directory.CreateDirectory(Dir);
                    string id = Guid.NewGuid().ToString("N");
                    File.Copy(file, System.IO.Path.Combine(Dir, id + ".bak"), true);
                    File.AppendAllText(Index, id + "\t" + file + "\t" + fi.Length + "\t" + DateTime.UtcNow.Ticks + Environment.NewLine, Encoding.UTF8);
                }
            }
            catch { }
        }

        public static List<Entry> List()
        {
            List<Entry> res = new List<Entry>();
            lock (lk)
            {
                if (!File.Exists(Index)) return res;
                foreach (string line in File.ReadAllLines(Index))
                {
                    string[] p = line.Split('\t'); if (p.Length < 4) continue;
                    if (!File.Exists(System.IO.Path.Combine(Dir, p[0] + ".bak"))) continue;
                    try { res.Add(new Entry { Id = p[0], Orig = p[1], Size = long.Parse(p[2]), At = new DateTime(long.Parse(p[3]), DateTimeKind.Utc) }); } catch { }
                }
            }
            res.Reverse();
            return res;
        }

        /// <summary>Removes copies older than the chosen number of days, and the oldest ones beyond 2 GB.</summary>
        public static void Prune()
        {
            try
            {
                lock (lk)
                {
                    if (!File.Exists(Index)) return;
                    DateTime cut = DateTime.UtcNow.AddDays(-Math.Max(1, S.I("ops.keepOverwrittenDays", 7)));
                    List<Entry> all = new List<Entry>();
                    foreach (string line in File.ReadAllLines(Index))
                    {
                        string[] p = line.Split('\t'); if (p.Length < 4) continue;
                        try { all.Add(new Entry { Id = p[0], Orig = p[1], Size = long.Parse(p[2]), At = new DateTime(long.Parse(p[3]), DateTimeKind.Utc) }); } catch { }
                    }
                    long total = all.Sum(delegate(Entry e) { return e.Size; }), capBytes = 2L * 1024 * 1024 * 1024;
                    List<Entry> keep = new List<Entry>();
                    foreach (Entry e in all.OrderBy(delegate(Entry x) { return x.At; }))
                    {
                        if (e.At < cut || total > capBytes) { try { File.Delete(System.IO.Path.Combine(Dir, e.Id + ".bak")); } catch { } total -= e.Size; }
                        else keep.Add(e);
                    }
                    File.WriteAllLines(Index, keep.Select(delegate(Entry e) { return e.Id + "\t" + e.Orig + "\t" + e.Size + "\t" + e.At.Ticks; }).ToArray(), Encoding.UTF8);
                }
            }
            catch { }
        }

        public static string Restore(Entry e)
        {
            try
            {
                string bak = System.IO.Path.Combine(Dir, e.Id + ".bak");
                if (!File.Exists(bak)) return "That copy is gone";
                if (File.Exists(e.Orig)) Stash(e.Orig);
                Directory.CreateDirectory(System.IO.Path.GetDirectoryName(e.Orig));
                File.Copy(bak, e.Orig, true);
                Log.Op("RESTORE-OLD", bak, e.Orig);
                return "Restored " + System.IO.Path.GetFileName(e.Orig);
            }
            catch (Exception ex) { return "Could not restore: " + ex.Message; }
        }
    }
}
