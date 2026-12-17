// HyperPane - Designed by Nadhim Al.riyami
// Properties (Alt+Enter): one wide window with a preview, where the file lives, what it is, media details,
// attributes, tags, checksums and the usual actions. The classic Windows dialog is one button away.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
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
    sealed class PropertiesWindow
    {
        static readonly HashSet<string> ImageExt = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "png", "jpg", "jpeg", "jfif", "bmp", "gif", "tif", "tiff", "ico", "webp" };
        static readonly HashSet<string> MediaExt = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "mp4", "m4v", "mov", "wmv", "avi", "mkv", "webm", "mpg", "mpeg", "flv", "ts", "mts", "m2ts", "3gp", "ogv", "mp3", "wav", "wma", "m4a", "aac", "flac", "ogg", "opus", "aiff", "aif" };

        [DllImport("shlwapi.dll", CharSet = CharSet.Unicode)]
        static extern int AssocQueryStringW(int flags, int str, string assoc, string extra, StringBuilder buf, ref int len);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        static extern uint GetFileAttributesW(string path);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        static extern bool DeleteFileW(string path);

        readonly MainWindow host;
        readonly Window win;
        readonly FileItem item;
        readonly string path;
        readonly bool isDir;
        readonly CancellationTokenSource cts = new CancellationTokenSource();
        readonly Border previewBox = new Border();
        readonly TextBlock badge = new TextBlock();
        readonly WrapPanel tagPanel = new WrapPanel();
        Grid generalGrid, mediaGrid, audioGrid;
        Border mediaCard, audioCard;
        bool closed;

        public static void Show(MainWindow host, string path, Action rename)
        {
            FileItem it = null;
            try { it = FileItem.FromPath(path); } catch { }
            if (it == null) { Native.ShellVerb(path, "properties"); return; }
            new PropertiesWindow(host, it, rename);
        }

        PropertiesWindow(MainWindow h, FileItem it, Action rename)
        {
            host = h; item = it; path = it.FullPath; isDir = it.IsDir || it.IsDrive;
            win = Ui.Dialog(h, "Properties — " + it.Name, Math.Max(980, Math.Min(1320, h.ActualWidth * 0.82)), Math.Max(620, Math.Min(860, h.ActualHeight * 0.88)));
            win.MinWidth = 820; win.MinHeight = 520; win.ResizeMode = ResizeMode.CanResize;

            DockPanel root = new DockPanel(); root.Margin = new Thickness(24, 20, 24, 18);

            // ---------- header: name + rename / copy name
            DockPanel head = new DockPanel(); head.Margin = new Thickness(0, 0, 0, 16);
            StackPanel headBtns = new StackPanel(); headBtns.Orientation = Orientation.Horizontal; headBtns.VerticalAlignment = VerticalAlignment.Top;
            if (rename != null && !it.IsDrive) headBtns.Children.Add(Act(G.Rename, "Rename", "Close this window and rename the item (F2)", delegate { win.Close(); rename(); }));
            headBtns.Children.Add(Act(G.Copy, "Copy name", null, delegate { Clip(it.Name, "Name copied"); }));
            if (!it.IsDrive) headBtns.Children.Add(Act(G.Folder, "Open containing folder", "Go to the folder that holds this item and select it", delegate { GoToParent(); }));
            DockPanel.SetDock(headBtns, Dock.Right); head.Children.Add(headBtns);
            TextBlock title = new TextBlock(); title.Text = it.Name; title.FontSize = 20; title.FontWeight = FontWeights.SemiBold; title.TextWrapping = TextWrapping.Wrap; title.Margin = new Thickness(0, 0, 16, 0);
            head.Children.Add(title);
            DockPanel.SetDock(head, Dock.Top); root.Children.Add(head);

            // ---------- footer
            StackPanel foot = new StackPanel(); foot.Orientation = Orientation.Horizontal; foot.HorizontalAlignment = HorizontalAlignment.Right; foot.Margin = new Thickness(0, 14, 0, 0);
            Button winProps = new Button(); winProps.Content = "Windows properties…"; winProps.Margin = new Thickness(0, 0, 8, 0);
            winProps.ToolTip = "Open the classic Windows Properties dialog (security, previous versions, sharing)";
            winProps.Click += delegate { Native.ShellVerb(path, "properties"); };
            Button close = new Button(); close.Content = "Close"; close.MinWidth = 96; close.Style = Ui.St("AccentBtn"); close.IsDefault = true;
            close.Click += delegate { win.Close(); };
            foot.Children.Add(winProps); foot.Children.Add(close);
            DockPanel.SetDock(foot, Dock.Bottom); root.Children.Add(foot);

            // ---------- body: wide preview on top, two columns of cards under it (everything scrolls together)
            ScrollViewer sv = new ScrollViewer(); sv.VerticalScrollBarVisibility = ScrollBarVisibility.Auto; sv.HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled; sv.Focusable = false;
            StackPanel page = new StackPanel(); page.Margin = new Thickness(0, 0, 8, 0);
            sv.Content = page;
            root.Children.Add(sv);
            win.Content = root;

            previewBox.CornerRadius = new CornerRadius(8); previewBox.ClipToBounds = true; previewBox.BorderThickness = new Thickness(1);
            previewBox.Height = 168; previewBox.Margin = new Thickness(0, 0, 0, 14);   // a short banner: the picture is zoomed to fill the width
            previewBox.SetResourceReference(Border.BackgroundProperty, "Input"); previewBox.SetResourceReference(Border.BorderBrushProperty, "Border");
            page.Children.Add(previewBox);

            Grid cols = new Grid();
            ColumnDefinition c0 = new ColumnDefinition(); c0.Width = new GridLength(1, GridUnitType.Star);
            ColumnDefinition c1 = new ColumnDefinition(); c1.Width = new GridLength(1, GridUnitType.Star);
            cols.ColumnDefinitions.Add(c0); cols.ColumnDefinitions.Add(c1);
            StackPanel left = new StackPanel(); left.Margin = new Thickness(0, 0, 7, 0);
            StackPanel right = new StackPanel(); right.Margin = new Thickness(7, 0, 0, 0);
            Grid.SetColumn(right, 1); cols.Children.Add(left); cols.Children.Add(right);
            page.Children.Add(cols);

            // ---- left: where it is
            StackPanel loc = new StackPanel();
            WrapPanel crumbs = new WrapPanel(); crumbs.Margin = new Thickness(0, 0, 0, 10);
            BuildCrumbs(crumbs);
            loc.Children.Add(crumbs);
            WrapPanel locBtns = new WrapPanel();
            locBtns.Children.Add(Act(G.Copy, "Copy path", "Copy the full path of this item", delegate { Clip(path, "Path copied"); }));
            if (!isDir) locBtns.Children.Add(Act(G.Copy, "Copy folder path", "Copy the path of the folder that holds it", delegate { Clip(ParentDir(), "Folder path copied"); }));
            locBtns.Children.Add(Act(G.Folder, isDir ? "Open here" : "Show in folder", isDir ? "Go to this folder in the active pane" : "Go to the folder that holds this file and select it", delegate { GoTo(); }));
            locBtns.Children.Add(Act(G.Terminal, "Terminal", "Open a terminal in this folder", delegate { Shell.TerminalHere(isDir ? path : ParentDir()); }));
            locBtns.Children.Add(Act(null, "Explorer", "Open Windows Explorer with this item selected", delegate { Native.RevealInExplorer(path); }));
            loc.Children.Add(locBtns);
            left.Children.Add(Card("Full path", loc));

            // ---- left: what it is
            generalGrid = NewGrid();
            string type = "";
            try { type = it.IsDrive ? "Drive" : Native.GetTypeName(path, it.IsDir); } catch { }
            Row(generalGrid, "Type", type);
            Row(generalGrid, "Size", isDir ? "Calculating…" : Fmt.Size(it.Size) + "     (" + it.Size.ToString("N0") + " bytes)");
            if (!isDir) { long onDisk = SizeOnDisk(path); if (onDisk >= 0) Row(generalGrid, "Size on disk", Fmt.Size(onDisk) + "     (" + onDisk.ToString("N0") + " bytes)"); }
            if (isDir) Row(generalGrid, "Contains", "…");
            try
            {
                if (!it.IsDrive)
                {
                    Row(generalGrid, "Created", Stamp(File.GetCreationTime(path)));
                    Row(generalGrid, "Modified", Stamp(File.GetLastWriteTime(path)));
                    Row(generalGrid, "Accessed", Stamp(File.GetLastAccessTime(path)));
                }
            }
            catch { }
            StackPanel general = new StackPanel(); general.Children.Add(generalGrid);
            if (!it.IsDrive)
            {
                Button touch = Act(null, "Touch (now)", "Set the Modified time of this item to the current time", delegate
                {
                    try
                    {
                        if (isDir) Directory.SetLastWriteTime(path, DateTime.Now); else File.SetLastWriteTime(path, DateTime.Now);
                        SetRow("Modified", Stamp(File.GetLastWriteTime(path)));
                        FilePane tp = host.ActivePane; if (tp != null) tp.Refresh();
                    }
                    catch (Exception ex) { host.Toast("Could not change the time: " + ex.Message); }
                });
                touch.Margin = new Thickness(130, 6, 0, 0); touch.HorizontalAlignment = HorizontalAlignment.Left;
                general.Children.Add(touch);
            }
            if (!isDir)
            {
                string app = OpensWith(it.Ext);
                DockPanel ow = new DockPanel(); ow.Margin = new Thickness(0, 8, 0, 0);
                Button change = Act(null, "Change…", "Choose which app opens this kind of file", delegate { Native.ShellVerb(path, "openas"); });
                change.Margin = new Thickness(8, 0, 0, 0); DockPanel.SetDock(change, Dock.Right); ow.Children.Add(change);
                Button openBtn = Act(G.OpenNew, "Open", "Open with the default app", delegate { Shell.Open(path); });
                openBtn.Margin = new Thickness(8, 0, 0, 0); DockPanel.SetDock(openBtn, Dock.Right); ow.Children.Add(openBtn);
                TextBlock owl = Ui.Label("Opens with", true); owl.Width = 130; DockPanel.SetDock(owl, Dock.Left); ow.Children.Add(owl);
                TextBlock owv = Ui.Label(app.Length > 0 ? app : "No default app", false); owv.TextTrimming = TextTrimming.CharacterEllipsis; ow.Children.Add(owv);
                general.Children.Add(ow);
            }
            left.Children.Add(Card("File info & association", general));

            // ---- left: attributes, star and tags
            StackPanel at = new StackPanel();
            if (!it.IsDrive) { UIElement attrs = BuildAttributes(); at.Children.Add(attrs); }
            tagPanel.Margin = new Thickness(0, it.IsDrive ? 0 : 12, 0, 0);
            BuildTags();
            at.Children.Add(tagPanel);
            left.Children.Add(Card("Attributes & tagging", at));

            // ---- right: media / image details (filled in the background)
            mediaGrid = NewGrid();
            mediaCard = Card(ImageExt.Contains(it.Ext) ? "Image" : "Video stream", mediaGrid);
            mediaCard.Visibility = Visibility.Collapsed;
            right.Children.Add(mediaCard);
            audioGrid = NewGrid();
            audioCard = Card("Audio stream", audioGrid);
            audioCard.Visibility = Visibility.Collapsed;
            right.Children.Add(audioCard);

            // ---- right: checksums
            if (!isDir) right.Children.Add(Card("Security & checksums", BuildHashes()));

            // ---- right: hidden metadata (GPS, AI prompts, author, camera...) read in the background
            if (!isDir && Scrub.KindOf(path) != null && Scrub.KindOf(path) != "pdf")
            {
                StackPanel mp = new StackPanel();
                TextBlock mw = Ui.Label("Reading hidden metadata\u2026", true); mp.Children.Add(mw);
                right.Children.Add(Card("Hidden metadata", mp));
                string mpath = path, mff = FF.Find();
                System.Threading.ThreadPool.QueueUserWorkItem(delegate
                {
                    ScrubInfo si = Scrub.Inspect(mpath, mff);
                    win.Dispatcher.BeginInvoke(new Action(delegate
                    {
                        if (closed) return;
                        mp.Children.Clear();
                        if (!si.Supported) { mp.Children.Add(Ui.Label(si.Note ?? "Not supported", true)); return; }
                        foreach (string cat in Scrub.Cats)
                        {
                            List<Trace> ts = si.Traces.Where(delegate(Trace x) { return x.Cat == cat; }).ToList(); if (ts.Count == 0) continue;
                            StackPanel hr = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 6, 0, 2) };
                            hr.Children.Add(new System.Windows.Shapes.Ellipse { Width = 8, Height = 8, Fill = ScrubUi.Br(ScrubUi.CatColor(cat)), Margin = new Thickness(0, 0, 8, 0), VerticalAlignment = VerticalAlignment.Center });
                            hr.Children.Add(new TextBlock { Text = cat, FontWeight = FontWeights.SemiBold, Foreground = ScrubUi.Br(ScrubUi.CatColor(cat)) });
                            mp.Children.Add(hr);
                            foreach (Trace t in ts) { TextBlock tb = new TextBlock { Text = "\u2022 " + t.What + (t.Mode == 1 ? "  (kept on purpose)" : t.Mode == 2 ? "  (cannot be removed yet)" : ""), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(16, 1, 0, 1) }; if (t.Mode != 0) tb.Opacity = 0.6; mp.Children.Add(tb); }
                        }
                        if (si.Traces.Count == 0) mp.Children.Add(Ui.Label("Nothing hidden. This file is clean.", true));
                        if (si.Removable > 0)
                        {
                            Button cb = Act(G.Lock, "Clean metadata\u2026", "Review and remove the hidden data above", delegate { ScrubUi.Show(host, new List<string> { mpath }); });
                            cb.Margin = new Thickness(0, 10, 0, 0); mp.Children.Add(cb);
                        }
                    }));
                });
            }

            // ---- right: quick tools
            bool isMedia = !isDir && MediaExt.Contains(it.Ext);
            if (Tools.CanConvert(it) || isMedia)
            {
                WrapPanel tools = new WrapPanel();
                if (isMedia) { Button chk = null; chk = Act(null, "Check integrity", "Decodes the whole file with FFmpeg and reports any damage", delegate { CheckIntegrity(chk); }); tools.Children.Add(chk); }
                if (Tools.CanConvert(it)) tools.Children.Add(Act(G.Convert, "Convert…", "Convert to another format (images, video, audio)", delegate { Tools.ConvertFiles(host, new List<FileItem> { item }); }));
                right.Children.Add(Card("Quick tools & conversion", tools));
            }

            win.Closed += delegate { closed = true; cts.Cancel(); };
            LoadPreview();
            if (isDir && !it.IsDrive) MeasureFolder();
            else if (it.IsDrive) MeasureDrive();
            win.Show();
        }

        // ------------------------------------------------------------------ small builders
        static Button Act(string glyph, string label, string tip, Action click)
        {
            Button b = new Button(); b.Margin = new Thickness(0, 0, 8, 8); b.Padding = new Thickness(12, 6, 12, 6);
            StackPanel sp = new StackPanel(); sp.Orientation = Orientation.Horizontal;
            if (glyph != null) { TextBlock g = Ui.Glyph(glyph, 13); g.Margin = new Thickness(0, 0, 7, 0); sp.Children.Add(g); }
            TextBlock t = new TextBlock(); t.Text = label; t.VerticalAlignment = VerticalAlignment.Center; sp.Children.Add(t);
            b.Content = sp; if (tip != null) b.ToolTip = tip;
            b.Click += delegate { click(); };
            return b;
        }

        static Border Card(string title, UIElement content)
        {
            Border b = new Border(); b.CornerRadius = new CornerRadius(8); b.Padding = new Thickness(16, 12, 16, 14); b.Margin = new Thickness(0, 0, 0, 12); b.BorderThickness = new Thickness(1);
            b.SetResourceReference(Border.BackgroundProperty, "Panel"); b.SetResourceReference(Border.BorderBrushProperty, "Border");
            StackPanel sp = new StackPanel();
            TextBlock h = new TextBlock(); h.Text = title.ToUpperInvariant(); h.FontSize = 11; h.FontWeight = FontWeights.SemiBold; h.Margin = new Thickness(0, 0, 0, 9);
            h.SetResourceReference(TextBlock.ForegroundProperty, "TextDim");
            sp.Children.Add(h); sp.Children.Add(content);
            b.Child = sp;
            return b;
        }

        static Grid NewGrid()
        {
            Grid g = new Grid();
            ColumnDefinition a = new ColumnDefinition(); a.Width = new GridLength(130);
            g.ColumnDefinitions.Add(a); g.ColumnDefinitions.Add(new ColumnDefinition());
            return g;
        }

        void Row(Grid g, string label, string value)
        {
            if (string.IsNullOrEmpty(value)) return;
            int r = g.RowDefinitions.Count;
            RowDefinition rd = new RowDefinition(); rd.Height = GridLength.Auto; g.RowDefinitions.Add(rd);
            TextBlock l = Ui.Label(label, true); l.Margin = new Thickness(0, 3, 12, 3); l.VerticalAlignment = VerticalAlignment.Top;
            Grid.SetRow(l, r); g.Children.Add(l);
            TextBox v = new TextBox(); v.Text = value; v.IsReadOnly = true; v.BorderThickness = new Thickness(0); v.Background = Brushes.Transparent; v.Padding = new Thickness(0);
            v.TextWrapping = TextWrapping.Wrap; v.Margin = new Thickness(0, 3, 0, 3); v.IsTabStop = false;
            Grid.SetRow(v, r); Grid.SetColumn(v, 1); g.Children.Add(v);
            if (g == generalGrid) rowBoxes[label] = v;
        }
        readonly Dictionary<string, TextBox> rowBoxes = new Dictionary<string, TextBox>();
        void SetRow(string label, string value) { TextBox v; if (rowBoxes.TryGetValue(label, out v)) v.Text = value; }

        static string Stamp(DateTime d) { return d.ToString("yyyy-MM-dd  HH:mm:ss") + "     " + Fmt.Age(d); }
        string ParentDir() { try { return Path.GetDirectoryName(path.TrimEnd('\\')) ?? path; } catch { return path; } }
        void Clip(string text, string toast) { try { Clipboard.SetText(text); host.Toast(toast); } catch { } }

        void GoTo()
        {
            try
            {
                if (isDir) host.NavigateActive(path);
                else
                {
                    host.NavigateActive(ParentDir());
                    FilePane p = host.ActivePane;
                    if (p != null) { p.SelectNames(new string[] { item.Name }); p.Refresh(); }
                }
                win.Close();
            }
            catch { }
        }

        void GoToParent()
        {
            try
            {
                host.NavigateActive(ParentDir());
                FilePane p = host.ActivePane;
                if (p != null) { p.SelectNames(new string[] { item.Name }); p.Refresh(); }
                win.Close();
            }
            catch { }
        }

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        static extern uint GetCompressedFileSizeW(string path, out uint high);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        static extern bool GetDiskFreeSpaceW(string root, out uint sectorsPerCluster, out uint bytesPerSector, out uint freeClusters, out uint totalClusters);

        /// <summary>Space the file really takes on the drive: its stored size rounded up to whole clusters. -1 if unknown.</summary>
        static long SizeOnDisk(string file)
        {
            try
            {
                uint high; uint low = GetCompressedFileSizeW(file, out high);
                if (low == 0xFFFFFFFF && Marshal.GetLastWin32Error() != 0) return -1;
                long size = ((long)high << 32) | low;
                uint spc, bps, fc, tc;
                string root = Path.GetPathRoot(file);
                if (!string.IsNullOrEmpty(root) && GetDiskFreeSpaceW(root, out spc, out bps, out fc, out tc))
                {
                    long cluster = (long)spc * bps;
                    if (cluster > 0) size = (size + cluster - 1) / cluster * cluster;
                }
                return size;
            }
            catch { return -1; }
        }

        void CheckIntegrity(Button btn)
        {
            string ff = FF.Find();
            if (ff == null) { host.Toast("Check integrity needs FFmpeg. Set the path to ffmpeg.exe in Settings (FFmpeg)."); return; }
            btn.IsEnabled = false; host.Toast("Checking the file, this can take a while for long videos");
            Task.Factory.StartNew(delegate
            {
                string outp = "";
                try { outp = FF.Run(ff, "-hide_banner -nostdin -v error -i \"" + path + "\" -f null -", 30 * 60 * 1000, null, null) ?? ""; }
                catch (Exception ex) { outp = ex.Message; }
                string[] lines = outp.Split(new char[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);
                win.Dispatcher.BeginInvoke(new Action(delegate
                {
                    if (closed) return;
                    btn.IsEnabled = true;
                    if (lines.Length == 0) Ui.Info(win, "Check integrity", "No errors found. The whole file decodes cleanly.");
                    else Ui.Info(win, "Check integrity", lines.Length.ToString("N0") + (lines.Length == 1 ? " problem" : " problems") + " reported while decoding:\n\n" + string.Join("\n", lines.Take(12).ToArray()) + (lines.Length > 12 ? "\n(more not shown)" : ""));
                }));
            });
        }

        static string OpensWith(string ext)
        {
            try
            {
                if (string.IsNullOrEmpty(ext)) return "";
                StringBuilder sb = new StringBuilder(512); int len = sb.Capacity;
                if (AssocQueryStringW(0, 4, "." + ext, null, sb, ref len) == 0) return sb.ToString();   // 4 = friendly app name
            }
            catch { }
            return "";
        }

        // ------------------------------------------------------------------ location: every folder on the way is a link
        void BuildCrumbs(WrapPanel wp)
        {
            string dir = isDir ? path : ParentDir();
            List<KeyValuePair<string, string>> segs = new List<KeyValuePair<string, string>>();
            try
            {
                string cur = dir.TrimEnd('\\');
                while (!string.IsNullOrEmpty(cur))
                {
                    string parent = Path.GetDirectoryName(cur);
                    string name = parent == null ? cur : Path.GetFileName(cur);
                    segs.Insert(0, new KeyValuePair<string, string>(name, parent == null ? cur + "\\" : cur));
                    if (parent == null) break;
                    cur = parent.TrimEnd('\\');
                    if (cur.Length == 2 && cur[1] == ':') { segs.Insert(0, new KeyValuePair<string, string>(cur, cur + "\\")); break; }
                }
            }
            catch { }
            if (segs.Count == 0) segs.Add(new KeyValuePair<string, string>(dir, dir));
            for (int i = 0; i < segs.Count; i++)
            {
                string target = segs[i].Value;
                TextBlock t = new TextBlock(); t.Text = segs[i].Key; t.Cursor = Cursors.Hand; t.Margin = new Thickness(0, 2, 0, 2); t.ToolTip = "Go to " + target;
                t.SetResourceReference(TextBlock.ForegroundProperty, "Accent");
                t.MouseLeftButtonUp += delegate { try { host.NavigateActive(target); win.Close(); } catch { } };
                t.MouseEnter += delegate { t.TextDecorations = TextDecorations.Underline; };
                t.MouseLeave += delegate { t.TextDecorations = null; };
                wp.Children.Add(t);
                if (i < segs.Count - 1) { TextBlock sep = Ui.Label("  ›  ", true); sep.Margin = new Thickness(0, 2, 0, 2); wp.Children.Add(sep); }
            }
        }

        // ------------------------------------------------------------------ preview + media details
        void LoadPreview()
        {
            Grid g = new Grid();
            TextBlock wait = Ui.Label("Loading preview…", true); wait.HorizontalAlignment = HorizontalAlignment.Center;
            g.Children.Add(wait);
            previewBox.Child = g;
            if (isDir) previewBox.Visibility = Visibility.Collapsed;
            badge.FontSize = 12; badge.Foreground = Brushes.White; badge.TextWrapping = TextWrapping.Wrap;

            string ext = item.Ext;
            bool image = !isDir && ImageExt.Contains(ext), media = !isDir && MediaExt.Contains(ext);
            Thread th = new Thread(delegate()
            {
                BitmapSource bmp = null; int w = 0, h = 0; string bpp = "", dpi = ""; int frames = 1;
                MediaInfo mi = null;
                try
                {
                    if (image)
                    {
                        using (FileStream fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                        {
                            BitmapDecoder dec = BitmapDecoder.Create(fs, BitmapCreateOptions.DelayCreation, BitmapCacheOption.None);
                            BitmapFrame f0 = dec.Frames[0];
                            w = f0.PixelWidth; h = f0.PixelHeight; bpp = f0.Format.BitsPerPixel + " bits per pixel"; frames = dec.Frames.Count;
                            dpi = Math.Round(f0.DpiX) + " × " + Math.Round(f0.DpiY) + " dpi";
                        }
                        BitmapImage bi = new BitmapImage();
                        bi.BeginInit(); bi.CacheOption = BitmapCacheOption.OnLoad; bi.CreateOptions = BitmapCreateOptions.IgnoreColorProfile;
                        if (w > 1600) bi.DecodePixelWidth = 1600;
                        bi.UriSource = new Uri(path); bi.EndInit(); bi.Freeze();
                        bmp = bi;
                    }
                }
                catch { bmp = null; }
                if (bmp == null && !isDir) { try { bmp = Native.GetShellThumbnail(path, 1024, 0x8); } catch { } }   // a real thumbnail only, never a plain icon
                if (media)
                {
                    try { mi = FF.Probe(path); } catch { }
                    if (bmp == null && mi != null && mi.W > 0)
                    {
                        try
                        {
                            string poster = FF.Poster(path);
                            if (poster != null)
                            {
                                BitmapImage pi = new BitmapImage();
                                pi.BeginInit(); pi.CacheOption = BitmapCacheOption.OnLoad; pi.UriSource = new Uri(poster); pi.EndInit(); pi.Freeze();
                                bmp = pi;
                            }
                        }
                        catch { }
                    }
                }
                win.Dispatcher.BeginInvoke(new Action(delegate
                {
                    if (closed) return;
                    Grid pg = new Grid(); pg.ClipToBounds = true;
                    if (bmp != null)
                    {
                        Image img = new Image(); img.Source = bmp; img.Stretch = Stretch.UniformToFill;
                        img.HorizontalAlignment = HorizontalAlignment.Center; img.VerticalAlignment = VerticalAlignment.Center;
                        pg.Children.Add(img);
                    }
                    else previewBox.Visibility = Visibility.Collapsed;   // nothing worth showing: no banner at all

                    List<string> parts = new List<string>();
                    if (image && w > 0)
                    {
                        mediaCard.Visibility = Visibility.Visible;
                        Row(mediaGrid, "Dimensions", w + " × " + h + " px     " + (w * (double)h / 1000000).ToString("0.0") + " megapixels");
                        Row(mediaGrid, "Aspect ratio", Aspect(w, h));
                        Row(mediaGrid, "Colour depth", bpp);
                        Row(mediaGrid, "Resolution", dpi);
                        if (frames > 1) Row(mediaGrid, "Frames", frames.ToString("N0"));
                        parts.Add(w + " × " + h); parts.Add(item.Ext.ToUpperInvariant());
                    }
                    if (mi != null)
                    {
                        if (mi.W > 0)
                        {
                            mediaCard.Visibility = Visibility.Visible;
                            Row(mediaGrid, "Resolution", mi.Size + "     (" + Aspect(mi.W, mi.H) + ")");
                            Row(mediaGrid, "Frame rate", mi.Fps);
                            Row(mediaGrid, "Codec", mi.Video);
                            if (mi.Seconds > 0) Row(mediaGrid, "Duration", Fmt.Duration(TimeSpan.FromSeconds(mi.Seconds)));
                            Row(mediaGrid, "Bitrate", mi.Bitrate);
                        }
                        if (mi.Audio.Length > 0)
                        {
                            audioCard.Visibility = Visibility.Visible;
                            Row(audioGrid, "Codec", mi.Audio);
                            if (mi.W <= 0)
                            {
                                if (mi.Seconds > 0) Row(audioGrid, "Duration", Fmt.Duration(TimeSpan.FromSeconds(mi.Seconds)));
                                Row(audioGrid, "Bitrate", mi.Bitrate);
                            }
                        }
                        if (mi.W > 0) parts.Add(mi.W + " × " + mi.H);
                        if (mi.Fps.Length > 0) parts.Add(mi.Fps);
                        if (mi.Video.Length > 0) parts.Add(mi.Video.Split(' ', ',', '(')[0]);
                        if (mi.Audio.Length > 0) parts.Add("Audio: " + mi.Audio.Split(' ', ',', '(')[0]);
                        if (mi.Seconds > 0) parts.Add(Fmt.Duration(TimeSpan.FromSeconds(mi.Seconds)));
                        if (mi.Bitrate.Length > 0) parts.Add(mi.Bitrate);
                    }
                    else if (media && FF.Find() == null)
                    {
                        mediaCard.Visibility = Visibility.Visible;
                        Row(mediaGrid, "Details", "Set the path to ffmpeg.exe in Settings (FFmpeg) to see codec, frame rate and bitrate here.");
                    }
                    if (parts.Count > 0)
                    {
                        Border bb = new Border(); bb.Background = new SolidColorBrush(Color.FromArgb(200, 0, 0, 0)); bb.CornerRadius = new CornerRadius(6); bb.Padding = new Thickness(10, 5, 10, 6);
                        bb.HorizontalAlignment = HorizontalAlignment.Left; bb.VerticalAlignment = VerticalAlignment.Bottom; bb.Margin = new Thickness(10);
                        badge.Text = string.Join("   •   ", parts.ToArray());
                        bb.Child = badge; pg.Children.Add(bb);
                    }
                    previewBox.Child = pg;
                }));
            });
            th.SetApartmentState(ApartmentState.STA); th.IsBackground = true; th.Start();
        }

        static string Aspect(int w, int h)
        {
            if (w <= 0 || h <= 0) return "";
            int a = w, b = h; while (b != 0) { int t = a % b; a = b; b = t; }
            int rw = w / a, rh = h / a;
            if (rw > 40 || rh > 40) return (w / (double)h).ToString("0.00") + " : 1";
            return rw + " : " + rh;
        }

        // ------------------------------------------------------------------ folder / drive size
        void MeasureFolder()
        {
            CancellationToken ct = cts.Token; string root = path;
            Task.Factory.StartNew(delegate
            {
                long bytes = 0, files = 0, dirs = 0; int tick = Environment.TickCount;
                Stack<string> todo = new Stack<string>(); todo.Push(root);
                while (todo.Count > 0 && !ct.IsCancellationRequested)
                {
                    string d = todo.Pop();
                    try
                    {
                        DirectoryInfo di = new DirectoryInfo(d);
                        foreach (FileSystemInfo fi in di.EnumerateFileSystemInfos())
                        {
                            if (ct.IsCancellationRequested) return;
                            if ((fi.Attributes & FileAttributes.Directory) != 0)
                            {
                                dirs++;
                                if ((fi.Attributes & FileAttributes.ReparsePoint) == 0) todo.Push(fi.FullName);   // do not follow links
                            }
                            else { files++; FileInfo f = fi as FileInfo; if (f != null) bytes += f.Length; }
                        }
                    }
                    catch { }
                    if (unchecked(Environment.TickCount - tick) > 300)
                    {
                        tick = Environment.TickCount;
                        long b0 = bytes, f0 = files, d0 = dirs;
                        win.Dispatcher.BeginInvoke(new Action(delegate { if (!closed) ShowFolder(b0, f0, d0, false); }));
                    }
                }
                long b1 = bytes, f1 = files, d1 = dirs;
                win.Dispatcher.BeginInvoke(new Action(delegate { if (!closed) ShowFolder(b1, f1, d1, true); }));
            });
        }
        void ShowFolder(long bytes, long files, long dirs, bool done)
        {
            SetRow("Size", Fmt.Size(bytes) + "     " + bytes.ToString("N0") + " bytes" + (done ? "" : "   (still counting…)"));
            SetRow("Contains", files.ToString("N0") + (files == 1 ? " file, " : " files, ") + dirs.ToString("N0") + (dirs == 1 ? " folder" : " folders"));
        }
        void MeasureDrive()
        {
            try
            {
                DriveInfo d = new DriveInfo(path);
                if (d.IsReady)
                {
                    SetRow("Size", Fmt.Size(d.TotalSize) + " total     " + Fmt.Size(d.AvailableFreeSpace) + " free");
                    SetRow("Contains", d.DriveFormat + (string.IsNullOrEmpty(d.VolumeLabel) ? "" : "     " + d.VolumeLabel));
                }
                else SetRow("Size", "Not ready");
            }
            catch { SetRow("Size", ""); }
        }

        // ------------------------------------------------------------------ attributes
        UIElement BuildAttributes()
        {
            WrapPanel wp = new WrapPanel();
            FileAttributes cur = 0;
            try { cur = File.GetAttributes(path); } catch { }
            wp.Children.Add(AttrBox("Read-only", FileAttributes.ReadOnly, cur));
            wp.Children.Add(AttrBox("Hidden", FileAttributes.Hidden, cur));
            wp.Children.Add(AttrBox("Archive", FileAttributes.Archive, cur));
            if ((cur & FileAttributes.System) != 0) { TextBlock s = Ui.Label("System", true); s.Margin = new Thickness(0, 0, 22, 0); wp.Children.Add(s); }
            if ((cur & FileAttributes.ReparsePoint) != 0) { TextBlock s2 = Ui.Label("Link", true); s2.Margin = new Thickness(0, 0, 22, 0); wp.Children.Add(s2); }
            if (!isDir && GetFileAttributesW(path + ":Zone.Identifier") != 0xFFFFFFFF)
            {
                Button un = null;
                un = Act(null, "Unblock", "This file came from another computer and Windows marks it as blocked. Unblock removes that mark.", delegate
                {
                    if (DeleteFileW(path + ":Zone.Identifier")) { un.Visibility = Visibility.Collapsed; host.Toast("Unblocked"); }
                    else host.Toast("Could not unblock this file");
                });
                un.Margin = new Thickness(0);
                wp.Children.Add(un);
            }
            return wp;
        }
        CheckBox AttrBox(string label, FileAttributes flag, FileAttributes cur)
        {
            CheckBox cb = new CheckBox(); cb.Content = label; cb.IsChecked = (cur & flag) != 0; cb.Margin = new Thickness(0, 0, 22, 0); cb.VerticalAlignment = VerticalAlignment.Center;
            cb.Click += delegate
            {
                try
                {
                    FileAttributes a = File.GetAttributes(path);
                    a = cb.IsChecked == true ? (a | flag) : (a & ~flag);
                    File.SetAttributes(path, a);
                    FilePane p = host.ActivePane; if (p != null) p.Refresh();
                }
                catch (Exception ex) { cb.IsChecked = !(cb.IsChecked == true); host.Toast("Could not change the attribute: " + ex.Message); }
            };
            return cb;
        }

        // ------------------------------------------------------------------ star + tags
        void BuildTags()
        {
            tagPanel.Children.Clear();
            string[] one = new string[] { path };
            bool starred = Tags.Has(path, Tags.Star);
            Border star = Ui.Pill(starred ? "★  Starred" : "☆  Mark with star", "#F5C518", starred);
            star.MouseLeftButtonUp += delegate { Tags.ToggleStar(one); BuildTags(); };
            tagPanel.Children.Add(star);
            foreach (KeyValuePair<string, string> kv in Tags.Colors.ToList())
            {
                string tag = kv.Key;
                bool on = Tags.Has(path, tag);
                Border pill = Ui.Pill(tag, kv.Value, on);
                pill.Opacity = on ? 1 : 0.6; pill.ToolTip = on ? "Click to remove this tag" : "Click to add this tag";
                pill.MouseLeftButtonUp += delegate { Tags.Toggle(one, tag); BuildTags(); };
                tagPanel.Children.Add(pill);
            }
        }

        // ------------------------------------------------------------------ checksums
        UIElement BuildHashes()
        {
            StackPanel sp = new StackPanel();
            Grid g = NewGrid(); g.Visibility = Visibility.Collapsed;
            ProgressBar bar = new ProgressBar(); bar.Height = 4; bar.Maximum = 1; bar.Margin = new Thickness(0, 8, 0, 0); bar.Visibility = Visibility.Collapsed;
            Button go = null;
            go = Act(null, "Calculate checksums", "Reads the whole file once. Useful to check that a copy or a download is identical.", delegate
            {
                go.IsEnabled = false; bar.Visibility = Visibility.Visible;
                CancellationToken ct = cts.Token;
                Task.Factory.StartNew(delegate
                {
                    string md5 = null, sha1 = null, sha256 = null, err = null;
                    try
                    {
                        using (FileStream fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, 1 << 20))
                        using (MD5 h1 = MD5.Create()) using (SHA1 h2 = SHA1.Create()) using (SHA256 h3 = SHA256.Create())
                        {
                            byte[] buf = new byte[1 << 20]; long total = Math.Max(1, fs.Length), done = 0; int n, tick = Environment.TickCount;
                            while ((n = fs.Read(buf, 0, buf.Length)) > 0)
                            {
                                if (ct.IsCancellationRequested) return;
                                h1.TransformBlock(buf, 0, n, null, 0); h2.TransformBlock(buf, 0, n, null, 0); h3.TransformBlock(buf, 0, n, null, 0);
                                done += n;
                                if (unchecked(Environment.TickCount - tick) > 120)
                                {
                                    tick = Environment.TickCount; double frac = done / (double)total;
                                    win.Dispatcher.BeginInvoke(new Action(delegate { if (!closed) bar.Value = frac; }));
                                }
                            }
                            h1.TransformFinalBlock(buf, 0, 0); h2.TransformFinalBlock(buf, 0, 0); h3.TransformFinalBlock(buf, 0, 0);
                            md5 = Hex(h1.Hash); sha1 = Hex(h2.Hash); sha256 = Hex(h3.Hash);
                        }
                    }
                    catch (Exception ex) { err = ex.Message; }
                    win.Dispatcher.BeginInvoke(new Action(delegate
                    {
                        if (closed) return;
                        bar.Visibility = Visibility.Collapsed;
                        if (err != null) { go.IsEnabled = true; go.Visibility = Visibility.Visible; host.Toast("Could not read the file: " + err); return; }
                        go.Visibility = Visibility.Collapsed; g.Visibility = Visibility.Visible;
                        HashRow(g, "SHA-256", sha256); HashRow(g, "SHA-1", sha1); HashRow(g, "MD5", md5);
                    }));
                });
            });
            go.Margin = new Thickness(0); go.HorizontalAlignment = HorizontalAlignment.Left;
            sp.Children.Add(go); sp.Children.Add(bar); sp.Children.Add(g);
            // up to 2 GB the hashes are worked out straight away in the background; larger files wait for the button
            if (item.Size >= 0 && item.Size <= (2L << 30))
            {
                go.Visibility = Visibility.Collapsed;
                go.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
            }
            return sp;
        }
        void HashRow(Grid g, string label, string value)
        {
            int r = g.RowDefinitions.Count;
            RowDefinition rd = new RowDefinition(); rd.Height = GridLength.Auto; g.RowDefinitions.Add(rd);
            TextBlock l = Ui.Label(label, true); l.Margin = new Thickness(0, 3, 12, 3);
            Grid.SetRow(l, r); g.Children.Add(l);
            DockPanel dp = new DockPanel();
            Button copy = Ui.ToolBtn(G.Copy, null, "Copy " + label, delegate { Clip(value, label + " copied"); });
            DockPanel.SetDock(copy, Dock.Right); dp.Children.Add(copy);
            TextBox v = new TextBox(); v.Text = value; v.IsReadOnly = true; v.BorderThickness = new Thickness(0); v.Background = Brushes.Transparent; v.Padding = new Thickness(0);
            v.FontFamily = Ui.Mono; v.TextWrapping = TextWrapping.Wrap; v.VerticalAlignment = VerticalAlignment.Center; v.IsTabStop = false;
            dp.Children.Add(v);
            Grid.SetRow(dp, r); Grid.SetColumn(dp, 1); g.Children.Add(dp);
        }
        static string Hex(byte[] b) { StringBuilder sb = new StringBuilder(b.Length * 2); foreach (byte x in b) sb.Append(x.ToString("x2")); return sb.ToString(); }
    }
}
