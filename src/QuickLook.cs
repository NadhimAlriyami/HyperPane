// HyperPane - Designed by Nadhim Al.riyami
// Quick Look: press Space on a file for a large preview, like macOS.
// Space or Esc closes it, the arrow keys step through the folder, Enter opens the file.
using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace HyperPane
{
    sealed class QuickLookWindow
    {
        static QuickLookWindow open;

        static readonly HashSet<string> ImageExt = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "png", "jpg", "jpeg", "jfif", "bmp", "gif", "tif", "tiff", "ico", "webp" };
        static readonly HashSet<string> AudioExt = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "mp3", "wav", "wma", "m4a", "aac", "flac", "ogg" };
        static readonly HashSet<string> VideoExt = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "mp4", "m4v", "mov", "wmv", "avi", "mkv", "webm", "mpg", "mpeg" };
        static readonly HashSet<string> TextExt = new HashSet<string>(StringComparer.OrdinalIgnoreCase) {
            "txt", "md", "log", "ini", "cfg", "conf", "json", "xml", "yaml", "yml", "toml", "csv", "tsv", "cs", "c", "cpp", "h", "hpp", "java", "js", "ts", "jsx", "tsx",
            "py", "rb", "go", "rs", "swift", "kt", "php", "html", "htm", "css", "scss", "shader", "hlsl", "glsl", "cginc", "compute", "bat", "cmd", "ps1", "sh", "sql", "lua",
            "xaml", "csproj", "sln", "gitignore", "gitattributes", "meta", "asmdef", "unity", "prefab", "mat", "obj", "mtl", "svg", "srt", "vtt", "reg", "iss", "editorconfig" };

        readonly MainWindow host;
        readonly FilePane pane;
        readonly Window win;
        readonly Grid body = new Grid();
        readonly TextBlock info = new TextBlock();
        readonly DispatcherTimer timer = new DispatcherTimer();
        readonly Action<FilePane> selHandler;
        MediaElement media; Slider scrub; TextBlock time;
        PipePlayer pipe;   // FFmpeg playback for files Windows cannot decode
        // Every player this window ever started. Stopping goes through these lists, so a player can never be left
        // running in the background (Windows may report the same failure twice, which used to start two FFmpeg players).
        readonly List<PipePlayer> allPipes = new List<PipePlayer>();
        readonly List<MediaElement> allMedia = new List<MediaElement>();
        int pipeReq;
        Viewer3D v3;   // the 3D viewer lives as long as only 3D models are previewed
        bool scrubbing, paused, shownDir;
        int token;
        string shownPath, baseInfo = "";

        public static bool IsOpen { get { return open != null; } }
        static int closedTick = -100000, openedTick = -100000;

        /// <summary>Space in a file list: opens the preview for the selected item, or closes it if it is already open.</summary>
        public static void Toggle(MainWindow host, FilePane pane)
        {
            if (open != null) { open.win.Close(); return; }
            if (unchecked(Environment.TickCount - closedTick) < 350) return;   // the same key press that just closed it must not open it again
            List<FileItem> sel = pane.SelectedItems;
            if (sel.Count == 0) { host.Toast("Select a file, then press Space to preview it"); return; }
            QuickLookWindow q = new QuickLookWindow(host, pane);
            open = q;
            openedTick = Environment.TickCount;
            q.Show(sel[0]);
            q.win.Show();
        }

        QuickLookWindow(MainWindow h, FilePane p)
        {
            host = h; pane = p;
            win = Ui.Dialog(h, "Quick Look", Math.Max(720, Math.Min(1500, h.ActualWidth * 0.66)), Math.Max(500, Math.Min(1000, h.ActualHeight * 0.78)));
            win.MinWidth = 420; win.MinHeight = 320; win.ResizeMode = ResizeMode.CanResize;

            DockPanel root = new DockPanel();
            DockPanel foot = new DockPanel(); foot.Margin = new Thickness(14, 8, 14, 10);
            TextBlock hint = new TextBlock(); hint.Text = "Space / Esc  close      ← →  previous / next      Enter  open"; hint.FontSize = 11.5; hint.Margin = new Thickness(20, 0, 0, 0);
            hint.SetResourceReference(TextBlock.ForegroundProperty, "TextDim"); hint.Opacity = 0.75;
            DockPanel.SetDock(hint, Dock.Right); foot.Children.Add(hint);
            info.FontSize = 12; info.TextTrimming = TextTrimming.CharacterEllipsis;
            info.SetResourceReference(TextBlock.ForegroundProperty, "TextDim");
            foot.Children.Add(info);
            DockPanel.SetDock(foot, Dock.Bottom); root.Children.Add(foot);
            body.Margin = new Thickness(10, 10, 10, 0);
            root.Children.Add(body);
            win.Content = root;

            win.PreviewKeyDown += OnKey;
            selHandler = delegate(FilePane fp)
            {
                if (open != this) return;
                List<FileItem> s = fp.SelectedItems;
                if (s.Count > 0) Show(s[0]);
            };
            pane.SelectionChanged += selHandler;
            win.Closed += delegate
            {
                pane.SelectionChanged -= selHandler;
                token++;
                StopMedia();
                DisposeV3();
                try { body.Children.Clear(); } catch { }
                if (open == this) open = null;
                closedTick = Environment.TickCount;
                try { host.Activate(); pane.FocusList(); } catch { }
            };

            timer.Interval = TimeSpan.FromMilliseconds(250);
            timer.Tick += delegate
            {
                if (media == null || scrub == null || scrubbing || !media.NaturalDuration.HasTimeSpan) return;
                scrub.Value = media.Position.TotalSeconds;
                time.Text = Fmt.Duration(media.Position) + " / " + Fmt.Duration(media.NaturalDuration.TimeSpan);
            };
        }

        void OnKey(object s, KeyEventArgs e)
        {
            if (e.Key == Key.Space)
            {
                e.Handled = true;
                if (e.IsRepeat || unchecked(Environment.TickCount - openedTick) < 350) return;   // still the key press that opened it
                win.Close();
            }
            else if (e.Key == Key.Down || e.Key == Key.Right) { pane.StepSelection(1); e.Handled = true; }
            else if (e.Key == Key.Up || e.Key == Key.Left) { pane.StepSelection(-1); e.Handled = true; }
            else if (e.Key == Key.Enter)
            {
                string p = shownPath; bool dir = shownDir;
                win.Close();
                if (p != null && !dir) Shell.Open(p);
                e.Handled = true;
            }
        }

        void Show(FileItem it)
        {
            if (it == null || it.FullPath == shownPath) return;
            shownPath = it.FullPath; shownDir = it.IsDir || it.IsDrive;
            int my = ++token;
            bool want3d = !shownDir && Viewer3D.Supports(it.Ext) && S.B("ql.model3d", true);
            if (!want3d) DisposeV3();
            StopMedia();
            if (!(want3d && v3 != null)) body.Children.Clear();
            body.Margin = new Thickness(10, 10, 10, 0);
            win.Title = it.Name;
            string type = "";
            try { type = it.IsDrive ? "Drive" : Native.GetTypeName(it.FullPath, it.IsDir); } catch { }
            baseInfo = type + (shownDir || it.Size < 0 ? "" : "   •   " + Fmt.Size(it.Size)) + (it.Mtime > 0 ? "   •   " + it.ModifiedText : "");
            info.Text = baseInfo;

            string ext = it.Ext;
            if (shownDir && !it.IsDrive) ShowFolder(it, my);
            else if (shownDir) ShowThumb(it, my, null);
            else if (ImageExt.Contains(ext)) ShowImage(it, my);
            else if (want3d) ShowModel(it, my);
            else if (VideoExt.Contains(ext) || AudioExt.Contains(ext)) ShowMedia(it, my);
            else if (TextExt.Contains(ext) || (ext.Length == 0 && it.Size >= 0 && it.Size < 512 * 1024)) ShowText(it, my);
            else if (!ShowHandler(it, my)) ShowDoc(it, my);   // PDF, Office and other documents
        }

        // ------------------------------------------------------------------ 3D models (FBX, OBJ, GLB, glTF, .blend)
        void DisposeV3() { if (v3 != null) { Viewer3D old = v3; v3 = null; try { body.Children.Remove(old.Element); } catch { } old.Dispose(); } }

        void OnViewerKey(string k)
        {
            if (k == " " ) { if (unchecked(Environment.TickCount - openedTick) < 350) return; win.Close(); }
            else if (k == "Escape") win.Close();
            else if (k == "ArrowRight" || k == "ArrowDown") pane.StepSelection(1);
            else if (k == "ArrowLeft" || k == "ArrowUp") pane.StepSelection(-1);
            else if (k == "Enter") { string p = shownPath; win.Close(); if (p != null) Shell.Open(p); }
        }

        void ShowModel(FileItem it, int my)
        {
            string dir = Viewer3D.WebDir();
            if (dir == null) { ShowThumb(it, my, "The 3D viewer files (web3d folder next to HyperPane) are missing"); return; }
            if (v3 == null)
            {
                Viewer3D mine = new Viewer3D(dir); v3 = mine;
                mine.Failed += delegate(string m) { if (v3 != mine) return; DisposeV3(); body.Children.Clear(); ShowThumb(it, token, "3D preview unavailable: " + m); };
                mine.Status += delegate(string m) { if (v3 == mine) info.Text = baseInfo + "   \u2022   " + m; };
                mine.KeyPressed += OnViewerKey;
                body.Children.Clear(); body.Children.Add(mine.Element);
            }
            info.Text = baseInfo + "   \u2022   drag to rotate, right-drag to move, wheel to zoom, F to frame";
            v3.Open(it.FullPath);
        }

        // ------------------------------------------------------------------ images
        void ShowImage(FileItem it, int my)
        {
            string path = it.FullPath;
            Task.Factory.StartNew(delegate
            {
                BitmapSource bmp = null; int w = 0, h = 0;
                try
                {
                    using (FileStream fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                    {
                        BitmapDecoder dec = BitmapDecoder.Create(fs, BitmapCreateOptions.DelayCreation, BitmapCacheOption.None);
                        w = dec.Frames[0].PixelWidth; h = dec.Frames[0].PixelHeight;
                    }
                    BitmapImage bi = new BitmapImage();
                    bi.BeginInit(); bi.CacheOption = BitmapCacheOption.OnLoad; bi.CreateOptions = BitmapCreateOptions.IgnoreColorProfile;
                    if (w > 2560) bi.DecodePixelWidth = 2560;
                    bi.UriSource = new Uri(path); bi.EndInit(); bi.Freeze();
                    bmp = bi;
                }
                catch { }
                win.Dispatcher.BeginInvoke(new Action(delegate
                {
                    if (my != token) return;
                    if (bmp == null) { ShowThumb(it, my, null); return; }
                    info.Text = baseInfo + "   •   " + w + " × " + h;
                    Image img = new Image(); img.Source = bmp; img.Stretch = Stretch.Uniform; img.StretchDirection = StretchDirection.Both;
                    RenderOptions.SetBitmapScalingMode(img, (w <= 256 && h <= 256) ? BitmapScalingMode.NearestNeighbor : BitmapScalingMode.HighQuality);
                    img.HorizontalAlignment = HorizontalAlignment.Center; img.VerticalAlignment = VerticalAlignment.Center;
                    body.Children.Clear(); body.Children.Add(img);
                }));
            });
        }

        // ------------------------------------------------------------------ anything else: the largest thumbnail Windows can give
        void ShowFolder(FileItem it, int my)
        {
            string path = it.FullPath, name = it.Name;
            TextBlock wait = new TextBlock { Text = "Looking inside\u2026", HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, FontSize = 15 };
            wait.SetResourceReference(TextBlock.ForegroundProperty, "TextDim"); body.Children.Clear(); body.Children.Add(wait);
            Task.Factory.StartNew(delegate
            {
                FolderSummary fs = null;
                try { fs = FolderSummary.Scan(path, delegate { return my != token; }); } catch { }
                if (fs == null) return;
                win.Dispatcher.BeginInvoke(new Action(delegate
                {
                    if (my != token) return;
                    UIElement view = fs.Build(path, name, delegate(Panel host2)
                    {
                        List<FolderSummary.Item> pics = new List<FolderSummary.Item>(fs.Pictures);
                        System.Threading.Thread th = new System.Threading.Thread(delegate()
                        {
                            foreach (FolderSummary.Item p in pics)
                            {
                                if (my != token) return;
                                BitmapSource bs = null; try { bs = Native.GetShellThumbnail(p.Path, 160); } catch { }
                                if (bs == null) continue;
                                string pp = p.Path;
                                win.Dispatcher.BeginInvoke(new Action(delegate
                                {
                                    if (my != token) return;
                                    Border b = new Border { Width = 96, Height = 96, Margin = new Thickness(0, 0, 8, 8), CornerRadius = new CornerRadius(6), ClipToBounds = true, ToolTip = System.IO.Path.GetFileName(pp) };
                                    b.SetResourceReference(Border.BackgroundProperty, "Bg");
                                    Image im = new Image { Source = bs, Stretch = Stretch.UniformToFill }; b.Child = im; host2.Children.Add(b);
                                }));
                            }
                        });
                        th.SetApartmentState(System.Threading.ApartmentState.STA); th.IsBackground = true; th.Start();
                    });
                    body.Children.Clear(); body.Children.Add(view);
                }));
            });
        }

        void ShowThumb(FileItem it, int my, string note)
        {
            string path = it.FullPath;
            System.Threading.Thread th = new System.Threading.Thread(delegate()
            {
                BitmapSource bs = null;
                try { bs = Native.GetShellThumbnail(path, 512); } catch { }
                win.Dispatcher.BeginInvoke(new Action(delegate
                {
                    if (my != token) return;
                    StackPanel sp = new StackPanel(); sp.HorizontalAlignment = HorizontalAlignment.Center; sp.VerticalAlignment = VerticalAlignment.Center;
                    if (bs != null)
                    {
                        Image img = new Image(); img.Source = bs; img.Stretch = Stretch.Uniform; img.StretchDirection = StretchDirection.DownOnly; img.MaxWidth = 512; img.MaxHeight = 512;
                        sp.Children.Add(img);
                    }
                    TextBlock t = new TextBlock(); t.Text = note ?? (bs == null ? "No preview for this item. Press Enter to open it." : "");
                    t.TextAlignment = TextAlignment.Center; t.TextWrapping = TextWrapping.Wrap; t.Margin = new Thickness(0, 14, 0, 0); t.MaxWidth = 520;
                    t.SetResourceReference(TextBlock.ForegroundProperty, "TextDim");
                    if (t.Text.Length > 0) sp.Children.Add(t);
                    body.Children.Clear(); body.Children.Add(sp);
                }));
            });
            th.SetApartmentState(System.Threading.ApartmentState.STA); th.IsBackground = true; th.Start();
        }

        // ------------------------------------------------------------------ text and code
        void ShowText(FileItem it, int my)
        {
            string path = it.FullPath;
            Task.Factory.StartNew(delegate
            {
                string text = null;
                try
                {
                    using (FileStream fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                    using (StreamReader sr = new StreamReader(fs, Encoding.UTF8, true))
                    {
                        char[] buf = new char[200000];
                        int n = sr.ReadBlock(buf, 0, buf.Length);
                        text = new string(buf, 0, n);
                        if (!sr.EndOfStream) text += "\r\n\r\n… preview stops here (first 200,000 characters)";
                    }
                }
                catch { }
                win.Dispatcher.BeginInvoke(new Action(delegate
                {
                    if (my != token) return;
                    if (text == null || text.IndexOf('\0') >= 0) { ShowThumb(it, my, null); return; }
                    TextBox tb = new TextBox(); tb.Text = text; tb.IsReadOnly = true; tb.FontFamily = new FontFamily("Consolas"); tb.FontSize = 12.5;
                    tb.TextWrapping = TextWrapping.NoWrap; tb.AcceptsReturn = true; tb.BorderThickness = new Thickness(0);
                    tb.VerticalContentAlignment = VerticalAlignment.Top; tb.Padding = new Thickness(8);
                    tb.VerticalScrollBarVisibility = ScrollBarVisibility.Auto; tb.HorizontalScrollBarVisibility = ScrollBarVisibility.Auto;
                    body.Children.Clear(); body.Children.Add(tb);
                }));
            });
        }

        // ------------------------------------------------------------------ video and audio
        void ShowMedia(FileItem it, int my)
        {
            bool audio = AudioExt.Contains(it.Ext);
            DockPanel dp = new DockPanel();
            DockPanel bar = new DockPanel(); bar.Margin = new Thickness(14, 8, 14, 0); DockPanel.SetDock(bar, Dock.Bottom);
            TextBlock tl = new TextBlock(); tl.Text = "0:00"; tl.Margin = new Thickness(10, 0, 0, 0); tl.VerticalAlignment = VerticalAlignment.Center; tl.FontSize = 12;
            tl.SetResourceReference(TextBlock.ForegroundProperty, "TextDim");
            DockPanel.SetDock(tl, Dock.Right); bar.Children.Add(tl);
            Slider sl = new Slider(); sl.Minimum = 0; sl.Maximum = 1; sl.IsMoveToPointEnabled = true; sl.Focusable = false; sl.VerticalAlignment = VerticalAlignment.Center;
            bar.Children.Add(sl);
            dp.Children.Add(bar);

            Grid stage = new Grid(); stage.Background = Brushes.Transparent; stage.Cursor = Cursors.Hand; stage.ToolTip = "Click to pause or play";
            if (audio)
            {
                TextBlock note = new TextBlock(); note.Text = "♪"; note.FontSize = 120; note.Opacity = 0.35;
                note.HorizontalAlignment = HorizontalAlignment.Center; note.VerticalAlignment = VerticalAlignment.Center;
                note.SetResourceReference(TextBlock.ForegroundProperty, "TextDim");
                stage.Children.Add(note);
            }
            MediaElement me = new MediaElement(); me.LoadedBehavior = MediaState.Manual; me.UnloadedBehavior = MediaState.Manual;
            me.Stretch = Stretch.Uniform; me.Volume = 0.6; me.ScrubbingEnabled = true;
            stage.Children.Add(me);
            allMedia.Add(me);
            dp.Children.Add(stage);
            body.Margin = new Thickness(0);   // video and audio use the full window, edge to edge
            body.Children.Clear(); body.Children.Add(dp);
            media = me; scrub = sl; time = tl; paused = false; scrubbing = false;

            me.MediaOpened += delegate
            {
                if (my != token) return;
                if (me.NaturalDuration.HasTimeSpan) sl.Maximum = Math.Max(0.1, me.NaturalDuration.TimeSpan.TotalSeconds);
                if (me.NaturalVideoWidth > 0) info.Text = baseInfo + "   •   " + me.NaturalVideoWidth + " × " + me.NaturalVideoHeight;
            };
            me.MediaEnded += delegate { if (my != token || media != me) return; me.Position = TimeSpan.Zero; me.Play(); };
            me.MediaFailed += delegate(object s, ExceptionRoutedEventArgs e)
            {
                if (my != token) return;
                StopMedia();
                ShowPipe(it, my);
            };
            stage.MouseLeftButtonUp += delegate
            {
                if (media != me) return;
                if (paused) me.Play(); else me.Pause();
                paused = !paused;
            };
            sl.PreviewMouseLeftButtonDown += delegate { scrubbing = true; };
            sl.PreviewMouseLeftButtonUp += delegate { scrubbing = false; if (media == me) me.Position = TimeSpan.FromSeconds(sl.Value); };
            sl.ValueChanged += delegate { if (scrubbing && media == me) me.Position = TimeSpan.FromSeconds(sl.Value); };
            try { me.Source = new Uri(it.FullPath); me.Play(); timer.Start(); }
            catch { StopMedia(); ShowPipe(it, my); }
        }

        /// <summary>Windows has no decoder for this file: play it through FFmpeg instead, filling the window the same way.</summary>
        void ShowPipe(FileItem it, int my)
        {
            if (FF.Find() == null)
            {
                ShowThumb(it, my, "Windows cannot play this file. Set the path to ffmpeg.exe in Settings (FFmpeg) and Quick Look will play any format. Press Enter to open it in its own app.");
                return;
            }
            string path = it.FullPath;
            int req = ++pipeReq;   // only the newest request may start a player
            Task.Factory.StartNew(delegate
            {
                MediaInfo mi = null;
                try { mi = FF.Probe(path); } catch { }
                win.Dispatcher.BeginInvoke(new Action(delegate
                {
                    if (my != token || req != pipeReq || open != this) return;
                    StopMedia(); pipeReq = req;
                    if (mi == null) { ShowThumb(it, my, "FFmpeg could not read this file. Press Enter to open it in its own app."); return; }
                    PipePlayer pp = new PipePlayer(path, mi, win.Dispatcher, 720);
                    pipe = pp; allPipes.Add(pp);
                    DockPanel dp = new DockPanel();
                    DockPanel bar = new DockPanel(); bar.Margin = new Thickness(14, 8, 14, 0); DockPanel.SetDock(bar, Dock.Bottom);
                    TextBlock tl = new TextBlock(); tl.Text = "0:00"; tl.Margin = new Thickness(10, 0, 0, 0); tl.VerticalAlignment = VerticalAlignment.Center; tl.FontSize = 12;
                    tl.SetResourceReference(TextBlock.ForegroundProperty, "TextDim");
                    DockPanel.SetDock(tl, Dock.Right); bar.Children.Add(tl);
                    Slider sl = new Slider(); sl.Minimum = 0; sl.Maximum = Math.Max(1, pp.Duration); sl.IsMoveToPointEnabled = true; sl.Focusable = false; sl.VerticalAlignment = VerticalAlignment.Center;
                    bar.Children.Add(sl);
                    dp.Children.Add(bar);
                    Grid stage = new Grid(); stage.Background = Brushes.Transparent; stage.Cursor = Cursors.Hand; stage.ToolTip = "Click to pause or play";
                    if (pp.HasVideo) { Image img = new Image(); img.Source = pp.Bitmap; img.Stretch = Stretch.Uniform; stage.Children.Add(img); }
                    else
                    {
                        TextBlock note = new TextBlock(); note.Text = "\u266A"; note.FontSize = 120; note.Opacity = 0.35;
                        note.HorizontalAlignment = HorizontalAlignment.Center; note.VerticalAlignment = VerticalAlignment.Center;
                        note.SetResourceReference(TextBlock.ForegroundProperty, "TextDim");
                        stage.Children.Add(note);
                    }
                    dp.Children.Add(stage);
                    body.Margin = new Thickness(0);
                    body.Children.Clear(); body.Children.Add(dp);
                    if (mi.W > 0) info.Text = baseInfo + "   \u2022   " + mi.W + " \u00D7 " + mi.H;

                    bool dragging = false;
                    stage.MouseLeftButtonUp += delegate { if (pipe != pp) return; if (pp.Playing) pp.Pause(); else pp.Play(); };
                    pp.Ended += delegate { if (pipe == pp) pp.Play(); };   // loop, like the normal player
                    sl.PreviewMouseLeftButtonDown += delegate { dragging = true; };
                    sl.PreviewMouseLeftButtonUp += delegate
                    {
                        win.Dispatcher.BeginInvoke(DispatcherPriority.Input, new Action(delegate { if (pipe == pp) pp.Seek(sl.Value); dragging = false; }));
                    };
                    DispatcherTimer t = new DispatcherTimer(); t.Interval = TimeSpan.FromMilliseconds(200);
                    t.Tick += delegate
                    {
                        if (pipe != pp) { t.Stop(); return; }
                        if (!dragging) sl.Value = pp.Position;
                        tl.Text = Fmt.Duration(TimeSpan.FromSeconds(dragging ? sl.Value : pp.Position)) + (pp.Duration > 0 ? " / " + Fmt.Duration(TimeSpan.FromSeconds(pp.Duration)) : "");
                    };
                    t.Start();
                    pp.Play();
                }));
            });
        }

        static void Silence(MediaElement m)
        {
            // Each step on its own: if one of them refuses, the others must still run, and the sound is cut first.
            try { m.IsMuted = true; m.Volume = 0; } catch { }
            try { m.Pause(); } catch { }
            try { m.Stop(); } catch { }
            try { m.Close(); } catch { }
            try { m.Source = null; } catch { }
            try { Panel parent = m.Parent as Panel; if (parent != null) parent.Children.Remove(m); } catch { }
        }

        // ------------------------------------------------------------------ documents (PDF, Word, Excel, PowerPoint ...)
        object handler;   // the Windows preview handler that is showing the current document

        /// <summary>Shows the file with the preview handler Windows has for its type. False when there is none.</summary>
        bool ShowHandler(FileItem it, int my)
        {
            Guid? clsid = PreviewHandlers.Find(it.Ext);
            if (clsid == null) return false;
            Guid id = clsid.Value; string file = it.FullPath;
            PreviewHost ph = new PreviewHost();
            RoutedEventHandler loaded = null;
            loaded = delegate
            {
                ph.Loaded -= loaded;
                if (my != token || open != this) return;
                object h = PreviewHandlers.Open(id, file, ph.Hwnd);
                if (my != token || open != this) { PreviewHandlers.Close(h); return; }
                if (h == null) { body.Children.Clear(); ShowDoc(it, my); return; }
                handler = h;
                ph.Resized += delegate { if (handler == h) PreviewHandlers.Resize(h, ph.Hwnd); };
                // keep the keyboard here so Space, Esc and the arrow keys go on working
                win.Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Input, new Action(delegate { try { if (open == this) { win.Activate(); win.Focus(); } } catch { } }));
            };
            ph.Loaded += loaded;
            body.Children.Clear(); body.Children.Add(ph);
            return true;
        }

        /// <summary>No preview handler on this PC for the type: show what HyperPane can read by itself.</summary>
        void ShowDoc(FileItem it, int my)
        {
            string ext = it.Ext, file = it.FullPath;
            if (ext == "rtf")
            {
                try
                {
                    RichTextBox rb = new RichTextBox(); rb.IsReadOnly = true; rb.BorderThickness = new Thickness(0); rb.Padding = new Thickness(18);
                    rb.Background = Brushes.White; rb.Foreground = Brushes.Black; rb.VerticalScrollBarVisibility = ScrollBarVisibility.Auto;
                    using (FileStream fs = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                        new System.Windows.Documents.TextRange(rb.Document.ContentStart, rb.Document.ContentEnd).Load(fs, DataFormats.Rtf);
                    body.Children.Clear(); body.Children.Add(rb);
                    return;
                }
                catch { }
            }
            if (DocText.Handles(ext))
            {
                Task.Factory.StartNew(delegate
                {
                    string text = DocText.Read(file, ext);
                    win.Dispatcher.BeginInvoke(new Action(delegate
                    {
                        if (my != token) return;
                        if (string.IsNullOrWhiteSpace(text)) { ShowThumb(it, my, null); return; }
                        TextBox tb = new TextBox(); tb.Text = text; tb.IsReadOnly = true; tb.FontSize = 14; tb.TextWrapping = TextWrapping.Wrap; tb.AcceptsReturn = true;
                        tb.BorderThickness = new Thickness(0); tb.Padding = new Thickness(26, 18, 26, 18); tb.VerticalContentAlignment = VerticalAlignment.Top;
                        tb.VerticalScrollBarVisibility = ScrollBarVisibility.Auto; tb.MaxWidth = 980;
                        body.Children.Clear(); body.Children.Add(tb);
                        info.Text = baseInfo + "   \u2022   text only (no Word preview is installed on this PC)";
                    }));
                });
                return;
            }
            ShowThumb(it, my, null);
        }

        void StopMedia()
        {
            if (handler != null) { object old0 = handler; handler = null; PreviewHandlers.Close(old0); }
            timer.Stop();
            pipeReq++;   // cancels an FFmpeg player that is still being prepared
            foreach (MediaElement old in allMedia) Silence(old);
            allMedia.Clear();
            foreach (PipePlayer old in allPipes) { try { old.Dispose(); } catch { } }
            allPipes.Clear();
            if (media != null)
            {
                MediaElement m = media; media = null;
                Silence(m);
            }
            scrub = null; time = null;
            if (pipe != null) { PipePlayer p = pipe; pipe = null; try { p.Dispose(); } catch { } }
        }
    }
}
