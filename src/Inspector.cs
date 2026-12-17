// HyperPane - Designed by Nadhim Al.riyami
// Right-hand inspector: quick preview (image / code / media), metadata card, tags, folder notes + checklist.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace HyperPane
{
    sealed class Inspector
    {
        public readonly Border Root = new Border();
        readonly MainWindow host;
        readonly StackPanel stack = new StackPanel();
        readonly TextBlock title = new TextBlock();
        readonly Border previewBox = new Border();
        readonly Grid meta = new Grid();
        readonly WrapPanel tagPanel = new WrapPanel();
        readonly TextBlock notesTitle = new TextBlock();
        readonly TextBox notes = new TextBox();
        readonly StackPanel todos = new StackPanel();
        readonly TextBox todoBox = new TextBox();
        readonly StackPanel notesSection = new StackPanel();
        readonly DispatcherTimer notesTimer = new DispatcherTimer();
        readonly DispatcherTimer mediaTimer = new DispatcherTimer();

        int token;
        string shownKey = "", notesDir = "";
        bool loadingNotes;
        List<string> tagTargets = new List<string>();
        List<FileItem> convTargets = new List<FileItem>();
        readonly StackPanel actions = new StackPanel();
        MediaElement media; Slider scrub; TextBlock timeLabel; bool scrubbing, playing;

        static readonly HashSet<string> ImageExt = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "png", "jpg", "jpeg", "bmp", "gif", "tif", "tiff", "ico", "webp", "jfif" };
        static readonly HashSet<string> MediaExt = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "mp4", "m4v", "mov", "wmv", "avi", "mkv", "webm", "mpg", "mpeg", "mp3", "wav", "wma", "m4a", "aac", "flac", "ogg" };
        static readonly HashSet<string> AudioExt = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "mp3", "wav", "wma", "m4a", "aac", "flac", "ogg" };
        static readonly HashSet<string> TextExt = new HashSet<string>(StringComparer.OrdinalIgnoreCase) {
            "txt", "md", "log", "ini", "cfg", "conf", "json", "xml", "yaml", "yml", "toml", "csv", "tsv", "cs", "c", "cpp", "h", "hpp", "java", "js", "ts", "jsx", "tsx",
            "py", "rb", "go", "rs", "swift", "kt", "php", "html", "htm", "css", "scss", "shader", "hlsl", "glsl", "cginc", "compute", "bat", "cmd", "ps1", "sh", "sql", "lua",
            "xaml", "csproj", "sln", "gitignore", "gitattributes", "meta", "asmdef", "unity", "prefab", "mat", "obj", "mtl", "svg", "srt", "vtt", "reg", "iss", "editorconfig" };

        public Inspector(MainWindow h)
        {
            host = h;
            Root.SetResourceReference(Border.BackgroundProperty, "Panel");
            ScrollViewer sv = new ScrollViewer(); sv.VerticalScrollBarVisibility = ScrollBarVisibility.Auto; sv.HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled; sv.Focusable = false;
            stack.Margin = new Thickness(12, 10, 10, 14);
            sv.Content = stack; Root.Child = sv;

            title.FontWeight = FontWeights.SemiBold; title.TextWrapping = TextWrapping.Wrap; title.Margin = new Thickness(0, 0, 0, 8); title.FontSize = 14;
            stack.Children.Add(title);

            previewBox.Height = 230; previewBox.CornerRadius = new CornerRadius(6); previewBox.ClipToBounds = true; previewBox.BorderThickness = new Thickness(1);
            previewBox.SetResourceReference(Border.BackgroundProperty, "Bg"); previewBox.SetResourceReference(Border.BorderBrushProperty, "Border");
            stack.Children.Add(previewBox);

            stack.Children.Add(Head("Metadata"));
            ColumnDefinition c0 = new ColumnDefinition(); c0.Width = GridLength.Auto;
            meta.ColumnDefinitions.Add(c0); meta.ColumnDefinitions.Add(new ColumnDefinition());
            stack.Children.Add(meta);

            // Convert shows only while the selection holds files the converter can read (images, video, audio)
            actions.Margin = new Thickness(0, 14, 0, 0); actions.Visibility = Visibility.Collapsed;
            Button conv = new Button(); conv.Style = Ui.St("PrimaryBtn");
            StackPanel convContent = new StackPanel(); convContent.Orientation = Orientation.Horizontal;
            TextBlock convIcon = Ui.Glyph(G.Convert, 15); convIcon.Margin = new Thickness(0, 0, 9, 0);
            TextBlock convText = new TextBlock(); convText.Text = "Convert"; convText.FontSize = 13; convText.VerticalAlignment = VerticalAlignment.Center;
            convIcon.SetResourceReference(TextBlock.ForegroundProperty, "OnAccent"); convText.SetResourceReference(TextBlock.ForegroundProperty, "OnAccent");
            convContent.Children.Add(convIcon); convContent.Children.Add(convText);
            conv.Content = convContent;
            conv.ToolTip = "Convert the selected images, videos or audio files to another format. Copies are written next to the originals.";
            conv.Click += delegate { Tools.ConvertFiles(host, convTargets.ToList()); };
            actions.Children.Add(conv); convBtn = conv;
            Button cleanBtn = new Button(); cleanBtn.Margin = new Thickness(0, 8, 0, 0); cleanBtn.Padding = new Thickness(10, 7, 10, 7);
            StackPanel scrubContent = new StackPanel(); scrubContent.Orientation = Orientation.Horizontal; scrubContent.HorizontalAlignment = HorizontalAlignment.Center;
            TextBlock scrubIcon = Ui.Glyph(G.Lock, 15); scrubIcon.Margin = new Thickness(0, 0, 9, 0);
            TextBlock scrubText = new TextBlock(); scrubText.Text = "Clean metadata"; scrubText.FontSize = 13; scrubText.VerticalAlignment = VerticalAlignment.Center;
            scrubContent.Children.Add(scrubIcon); scrubContent.Children.Add(scrubText); cleanBtn.Content = scrubContent;
            cleanBtn.ToolTip = "Find and remove hidden data: GPS location, AI prompts, author names, camera and software info. Opens a window where you can review everything first.";
            cleanBtn.Click += delegate { ScrubUi.Show(host, scrubTargets.ToList()); };
            actions.Children.Add(cleanBtn); scrubBtn = cleanBtn;
            stack.Children.Add(actions);

            stack.Children.Add(Head("Tags"));
            stack.Children.Add(tagPanel);

            notesTitle.FontWeight = FontWeights.SemiBold; notesTitle.Margin = new Thickness(0, 16, 0, 6); notesTitle.FontSize = 11;
            notesTitle.SetResourceReference(TextBlock.ForegroundProperty, "TextDim");
            notesSection.Children.Add(notesTitle);
            notes.AcceptsReturn = true; notes.TextWrapping = TextWrapping.Wrap; notes.MinHeight = 84; notes.MaxHeight = 260;
            notes.VerticalContentAlignment = VerticalAlignment.Top; notes.VerticalScrollBarVisibility = ScrollBarVisibility.Auto;
            notes.ToolTip = "Markdown notes for this folder. Stored in HyperPane's database, never inside the folder.";
            notes.TextChanged += delegate { if (!loadingNotes) { notesTimer.Stop(); notesTimer.Start(); } };
            notes.LostKeyboardFocus += delegate { SaveNotes(); };
            notesSection.Children.Add(notes);
            notesSection.Children.Add(Head("Checklist"));
            notesSection.Children.Add(todos);
            todoBox.Margin = new Thickness(0, 4, 0, 0); todoBox.ToolTip = "Type a to-do and press Enter";
            todoBox.KeyDown += delegate(object s, KeyEventArgs e)
            {
                if (e.Key != Key.Enter || todoBox.Text.Trim().Length == 0 || notesDir.Length == 0) return;
                Db.Exec("INSERT INTO folder_todos(path, text, done, sort) VALUES(?, ?, 0, ?)", notesDir, todoBox.Text.Trim(), Db.Now());
                todoBox.Text = ""; LoadTodos(); e.Handled = true;
            };
            notesSection.Children.Add(todoBox);
            StackPanel exp = new StackPanel(); exp.Orientation = Orientation.Horizontal; exp.Margin = new Thickness(0, 8, 0, 0);
            exp.Children.Add(Ui.ToolBtn(G.Save, "Export notes to folder", "Writes HyperPane-notes.md into this folder", ExportNotes));
            notesSection.Children.Add(exp);
            stack.Children.Add(notesSection);

            notesTimer.Interval = TimeSpan.FromMilliseconds(900);
            notesTimer.Tick += delegate { notesTimer.Stop(); SaveNotes(); };
            mediaTimer.Interval = TimeSpan.FromMilliseconds(250);
            mediaTimer.Tick += delegate
            {
                if (media == null || scrubbing || !media.NaturalDuration.HasTimeSpan) return;
                scrub.Value = media.Position.TotalSeconds;
                timeLabel.Text = Fmt.Duration(media.Position) + " / " + Fmt.Duration(media.NaturalDuration.TimeSpan);
            };
        }

        static TextBlock Head(string s)
        {
            TextBlock t = new TextBlock(); t.Text = s.ToUpperInvariant(); t.FontSize = 11; t.FontWeight = FontWeights.SemiBold; t.Margin = new Thickness(0, 16, 0, 6);
            t.SetResourceReference(TextBlock.ForegroundProperty, "TextDim");
            return t;
        }

        /// <summary>Green for small, yellow, orange and red for big: the size reads at a glance.</summary>
        static string SizeColor(long bytes)
        {
            return bytes < 1024L * 1024 ? "#3FB950" : bytes < 50L * 1024 * 1024 ? "#E3B341" : bytes < 500L * 1024 * 1024 ? "#F0883E" : "#F85149";
        }

        Button convBtn, scrubBtn; List<string> scrubTargets = new List<string>();

        void Row(string k, string v) { Row(k, v, null); }

        void Row(string k, string v, string colorHex)
        {
            if (string.IsNullOrEmpty(v)) return;
            int r = meta.RowDefinitions.Count;
            RowDefinition rd = new RowDefinition(); rd.Height = GridLength.Auto; meta.RowDefinitions.Add(rd);
            TextBlock a = Ui.Label(k, true); a.Margin = new Thickness(0, 2, 14, 2); a.VerticalAlignment = VerticalAlignment.Top;
            TextBox b = new TextBox(); b.Text = v; b.IsReadOnly = true; b.BorderThickness = new Thickness(0); b.Background = Brushes.Transparent;
            b.Padding = new Thickness(0); b.Margin = new Thickness(0, 2, 0, 2); b.TextWrapping = TextWrapping.Wrap;
            if (colorHex != null) { b.Foreground = new SolidColorBrush(Theme.C(colorHex)); b.FontWeight = FontWeights.SemiBold; }
            Grid.SetRow(a, r); Grid.SetRow(b, r); Grid.SetColumn(b, 1);
            meta.Children.Add(a); meta.Children.Add(b);
        }

        // ------------------------------------------------------------------ entry point
        public void Show(List<FileItem> sel, string dir)
        {
            FileItem item = sel.Count == 1 ? sel[0] : null;
            string key = sel.Count == 0 ? "dir:" + dir : sel.Count == 1 ? item.FullPath + "|" + item.Mtime + "|" + item.Size : "multi:" + sel.Count + ":" + sel[0].FullPath;
            tagTargets = sel.Select(delegate(FileItem f) { return f.FullPath; }).ToList();
            convTargets = sel.Where(delegate(FileItem f) { return Tools.CanConvert(f); }).ToList();
            scrubTargets = sel.Where(delegate(FileItem f) { return f.IsDir ? !f.IsDrive : Scrub.KindOf(f.FullPath) != null; }).Select(delegate(FileItem f) { return f.FullPath; }).ToList();
            convBtn.Visibility = convTargets.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
            scrubBtn.Visibility = scrubTargets.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
            actions.Visibility = convTargets.Count > 0 || scrubTargets.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
            BuildTags();
            LoadNotes(PathUtil.IsVirtual(dir) ? "" : dir);
            if (key == shownKey) return;
            shownKey = key;
            int my = ++token;
            StopMedia();
            meta.Children.Clear(); meta.RowDefinitions.Clear();
            previewBox.Child = null; previewBox.Height = 230;

            if (sel.Count > 1)
            {
                long bytes = 0; int dirs = 0;
                foreach (FileItem f in sel) { if (f.IsDir) dirs++; else if (f.Size > 0) bytes += f.Size; }
                title.Text = sel.Count.ToString("N0") + " items selected";
                Row("Files", (sel.Count - dirs).ToString("N0")); Row("Folders", dirs.ToString("N0")); Row("Total size", Fmt.Size(bytes), SizeColor(bytes));
                SetPlaceholder(G.Copy, null);
                PreviewMulti(sel, my, sel.Count);
                return;
            }
            if (item == null)
            {
                if (PathUtil.IsVirtual(dir)) { title.Text = PathUtil.NameOf(dir); SetPlaceholder(dir == PathUtil.ThisPC ? G.PC : G.Tag, null); return; }
                item = FileItem.FromPath(dir);
                if (item == null) { title.Text = PathUtil.NameOf(dir); SetPlaceholder(G.Folder, null); return; }
            }
            title.Text = item.Name;
            FileItem it = item;
            Row("Type", it.IsDrive ? "Drive" : Native.GetTypeName(it.FullPath, it.IsDir));
            if (!it.IsDir) Row("Size", Fmt.Size(it.Size) + "  (" + it.Size.ToString("N0") + " bytes)", SizeColor(it.Size));
            if (it.Mtime > 0) Row("Modified", it.Modified.ToString("yyyy-MM-dd HH:mm:ss") + "  •  " + it.AgeText);
            try { if (!it.IsDrive) Row("Created", (it.IsDir ? Directory.GetCreationTime(it.FullPath) : File.GetCreationTime(it.FullPath)).ToString("yyyy-MM-dd HH:mm:ss")); } catch { }
            string attrs = "";
            if ((it.Attr & 1) != 0) attrs += "Read-only  "; if ((it.Attr & 2) != 0) attrs += "Hidden  "; if ((it.Attr & 4) != 0) attrs += "System  "; if ((it.Attr & 0x400) != 0) attrs += "Link  ";
            Row("Attributes", attrs.Trim());
            Row("Location", it.IsDrive ? it.FullPath : System.IO.Path.GetDirectoryName(it.FullPath.TrimEnd('\\')));

            string ext = it.Ext;
            if (it.IsDir) PreviewFolder(it, my);
            else if (ImageExt.Contains(ext)) PreviewImage(it, my);
            else if (MediaExt.Contains(ext)) PreviewMedia(it, my);
            else if (TextExt.Contains(ext) || (ext.Length == 0 && it.Size < 512 * 1024)) PreviewText(it, my);
            else PreviewThumb(it, my, true);
        }

        void SetPlaceholder(string glyph, string text)
        {
            StackPanel sp = new StackPanel(); sp.VerticalAlignment = VerticalAlignment.Center;
            TextBlock g = Ui.Glyph(glyph, 54); g.SetResourceReference(TextBlock.ForegroundProperty, "Scroll");
            sp.Children.Add(g);
            if (text != null) { TextBlock t = Ui.Label(text, true); t.HorizontalAlignment = HorizontalAlignment.Center; t.Margin = new Thickness(8, 10, 8, 0); t.TextWrapping = TextWrapping.Wrap; t.TextAlignment = TextAlignment.Center; sp.Children.Add(t); }
            previewBox.Child = sp;
        }

        // ------------------------------------------------------------------ previews
        void PreviewFolder(FileItem it, int my)
        {
            SetPlaceholder(it.IsDrive ? G.Drive : G.Folder, null);
            string path = it.FullPath;
            Task.Factory.StartNew(delegate
            {
                int files = 0, dirs = 0;
                List<FileItem> firstF = new List<FileItem>(), firstD = new List<FileItem>();
                try
                {
                    foreach (FileItem f in Lister.List(path, true, System.Threading.CancellationToken.None)) { if (f.IsDir) { dirs++; if (firstD.Count < 9) firstD.Add(f); } else { files++; if (firstF.Count < 9) firstF.Add(f); } }
                }
                catch { }
                string git = GitInfo.FindRoot(path);
                Root.Dispatcher.BeginInvoke(new Action(delegate
                {
                    if (my != token) return;
                    Row("Contains", files.ToString("N0") + " files, " + dirs.ToString("N0") + " folders");
                    if (!it.IsDrive && files + dirs > 0)
                    {
                        List<FileItem> show = new List<FileItem>(firstF); foreach (FileItem fd in firstD) if (show.Count < 9) show.Add(fd);
                        PreviewMulti(show, my, files + dirs);
                    }
                    if (git != null) Row("Git repo", git);
                    if (!it.IsDrive)
                    {
                        Button calc = Ui.ToolBtn(G.Hash, "Calculate total size", "Recursively measure this folder", null);
                        calc.HorizontalAlignment = HorizontalAlignment.Left; calc.Margin = new Thickness(-6, 4, 0, 0);
                        int r = meta.RowDefinitions.Count; RowDefinition rd = new RowDefinition(); rd.Height = GridLength.Auto; meta.RowDefinitions.Add(rd);
                        Grid.SetRow(calc, r); Grid.SetColumnSpan(calc, 2); meta.Children.Add(calc);
                        calc.Click += delegate
                        {
                            calc.IsEnabled = false;
                            Task.Factory.StartNew(delegate
                            {
                                long size = FolderSizer.Measure(path, System.Threading.CancellationToken.None);
                                FolderSizer.Put(path, size);
                                Root.Dispatcher.BeginInvoke(new Action(delegate { if (my != token) return; meta.Children.Remove(calc); Row("Total size", Fmt.Size(size) + "  (" + size.ToString("N0") + " bytes)", SizeColor(size)); }));
                            });
                        };
                    }
                    else
                    {
                        try { DriveInfo d = new DriveInfo(path); if (d.IsReady) { Row("Capacity", Fmt.Size(d.TotalSize)); Row("Free", Fmt.Size(d.AvailableFreeSpace)); Row("File system", d.DriveFormat); } } catch { }
                    }
                }));
            });
        }

        void PreviewImage(FileItem it, int my)
        {
            string path = it.FullPath;
            Task.Factory.StartNew(delegate
            {
                BitmapSource bmp = null; int w = 0, h = 0; string fmt = "";
                try
                {
                    using (FileStream fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                    {
                        BitmapDecoder dec = BitmapDecoder.Create(fs, BitmapCreateOptions.DelayCreation, BitmapCacheOption.None);
                        w = dec.Frames[0].PixelWidth; h = dec.Frames[0].PixelHeight;
                        fmt = dec.Frames[0].Format.BitsPerPixel + " bpp" + (dec.Frames.Count > 1 ? ", " + dec.Frames.Count + " frames" : "");
                    }
                    BitmapImage bi = new BitmapImage();
                    bi.BeginInit(); bi.CacheOption = BitmapCacheOption.OnLoad; bi.CreateOptions = BitmapCreateOptions.IgnoreColorProfile;
                    if (w > 1600) bi.DecodePixelWidth = 1600;
                    bi.UriSource = new Uri(path); bi.EndInit(); bi.Freeze();
                    bmp = bi;
                }
                catch { }
                Root.Dispatcher.BeginInvoke(new Action(delegate
                {
                    if (my != token) return;
                    if (bmp == null) { PreviewThumb(it, my, true); return; }
                    Row("Resolution", w + " × " + h + " px"); Row("Colour", fmt);
                    previewBox.Child = ZoomImage(bmp);
                }));
            });
        }

        UIElement ZoomImage(BitmapSource bmp)
        {
            Grid g = new Grid(); g.ClipToBounds = true; g.Background = Brushes.Transparent; g.Cursor = Cursors.SizeAll;
            Image img = new Image(); img.Source = bmp; img.Stretch = Stretch.Uniform; img.Margin = new Thickness(4);
            if (bmp.PixelWidth < 200 && bmp.PixelHeight < 200) { RenderOptions.SetBitmapScalingMode(img, BitmapScalingMode.NearestNeighbor); }
            ScaleTransform sc = new ScaleTransform(1, 1); TranslateTransform tr = new TranslateTransform();
            TransformGroup tg = new TransformGroup(); tg.Children.Add(sc); tg.Children.Add(tr);
            img.RenderTransform = tg; img.RenderTransformOrigin = new Point(0.5, 0.5);
            g.Children.Add(img);
            g.ToolTip = "Scroll to zoom, drag to pan, double-click to reset";
            Point last = new Point(); bool drag = false;
            g.MouseWheel += delegate(object s, MouseWheelEventArgs e)
            {
                double f = e.Delta > 0 ? 1.2 : 1 / 1.2;
                double ns = Math.Max(1, Math.Min(24, sc.ScaleX * f));
                sc.ScaleX = ns; sc.ScaleY = ns;
                if (ns == 1) { tr.X = 0; tr.Y = 0; }
                e.Handled = true;
            };
            g.MouseLeftButtonDown += delegate(object s, MouseButtonEventArgs e)
            {
                if (e.ClickCount == 2) { sc.ScaleX = 1; sc.ScaleY = 1; tr.X = 0; tr.Y = 0; return; }
                drag = true; last = e.GetPosition(g); g.CaptureMouse();
            };
            g.MouseLeftButtonUp += delegate { drag = false; g.ReleaseMouseCapture(); };
            g.MouseMove += delegate(object s, MouseEventArgs e)
            {
                if (!drag) return;
                Point p = e.GetPosition(g); tr.X += p.X - last.X; tr.Y += p.Y - last.Y; last = p;
            };
            return g;
        }

        // several items selected: a grid of their thumbnails (first 9), "+N" for the rest
        void PreviewMulti(List<FileItem> sel, int my, int total)
        {
            int n = Math.Min(sel.Count, 9), cols = n <= 4 ? 2 : 3;
            System.Windows.Controls.Primitives.UniformGrid grid = new System.Windows.Controls.Primitives.UniformGrid();
            grid.Columns = cols; grid.Margin = new Thickness(10);
            Border[] tiles = new Border[n];
            for (int i = 0; i < n; i++)
            {
                Border t = new Border(); t.Margin = new Thickness(3); t.CornerRadius = new CornerRadius(5); t.ClipToBounds = true;
                t.SetResourceReference(Border.BackgroundProperty, "Panel");
                TextBlock lab = new TextBlock(); lab.HorizontalAlignment = HorizontalAlignment.Center; lab.VerticalAlignment = VerticalAlignment.Center; lab.FontSize = 11;
                lab.SetResourceReference(TextBlock.ForegroundProperty, "TextDim");
                lab.Text = (i == 8 && total > 9) ? "+" + (total - 8).ToString("N0") : (sel[i].IsDir ? "folder" : (sel[i].Ext ?? "").TrimStart('.').ToLowerInvariant());
                t.Child = lab; tiles[i] = t; grid.Children.Add(t);
            }
            previewBox.Child = grid;
            int last = (total > 9) ? 8 : n;       // the "+N" tile keeps its label
            string[] paths = new string[last];
            for (int i = 0; i < last; i++) paths[i] = sel[i].FullPath;
            System.Threading.Thread th = new System.Threading.Thread(delegate()
            {
                for (int i = 0; i < paths.Length; i++)
                {
                    if (my != token) return;
                    BitmapSource bs = null;
                    try { bs = Native.GetShellThumbnail(paths[i], 128); } catch { }
                    if (bs == null) continue;
                    int k = i; BitmapSource got = bs;
                    Root.Dispatcher.BeginInvoke(new Action(delegate
                    {
                        if (my != token) return;
                        Image img = new Image(); img.Source = got; img.Stretch = Stretch.Uniform; img.Margin = new Thickness(4);
                        tiles[k].Child = img;
                    }));
                }
            });
            th.SetApartmentState(System.Threading.ApartmentState.STA); th.IsBackground = true; th.Start();
        }

        void PreviewThumb(FileItem it, int my, bool allowPlaceholder)
        {
            if (allowPlaceholder) SetPlaceholder(G.File, null);
            string path = it.FullPath;
            System.Threading.Thread th = new System.Threading.Thread(delegate()
            {
                BitmapSource bs = Native.GetShellThumbnail(path, 256);
                if (bs == null) return;
                Root.Dispatcher.BeginInvoke(new Action(delegate
                {
                    if (my != token || previewBox.Child is Grid) return;
                    Image img = new Image(); img.Source = bs; img.Stretch = Stretch.Uniform; img.Margin = new Thickness(22); img.MaxWidth = 256; img.MaxHeight = 256;
                    previewBox.Child = img;
                }));
            });
            th.SetApartmentState(System.Threading.ApartmentState.STA); th.IsBackground = true; th.Start();
        }

        void PreviewText(FileItem it, int my)
        {
            string path = it.FullPath; string ext = it.Ext; long size = it.Size;
            Task.Factory.StartNew(delegate
            {
                string text = null; long lines = -1; bool binary = false; bool truncated = false;
                long verts = -1, faces = -1;
                try
                {
                    using (FileStream fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                    {
                        byte[] head = new byte[(int)Math.Min(size, 160 * 1024)];
                        int n = fs.Read(head, 0, head.Length);
                        for (int i = 0; i < Math.Min(n, 8000); i++) if (head[i] == 0 && !(n >= 2 && (head[0] == 0xFF || head[0] == 0xFE))) { binary = true; break; }
                        if (!binary)
                        {
                            using (StreamReader sr = new StreamReader(new MemoryStream(head, 0, n), Encoding.UTF8, true)) text = sr.ReadToEnd();
                            truncated = size > n;
                            if (size <= 64L * 1024 * 1024)
                            {
                                fs.Position = 0; lines = 0; byte[] buf = new byte[1 << 16]; int r; byte lastByte = 10;
                                bool isObj = ext == "obj"; if (isObj) { verts = 0; faces = 0; }
                                byte prev = 10;
                                while ((r = fs.Read(buf, 0, buf.Length)) > 0)
                                {
                                    for (int i = 0; i < r; i++)
                                    {
                                        byte b = buf[i];
                                        if (b == 10) lines++;
                                        if (isObj && prev == 10)
                                        {
                                            byte nx = i + 1 < r ? buf[i + 1] : (byte)0;
                                            if (b == (byte)'v' && nx == (byte)' ') verts++; else if (b == (byte)'f' && nx == (byte)' ') faces++;
                                        }
                                        prev = b;
                                    }
                                    lastByte = buf[r - 1];
                                }
                                if (size > 0 && lastByte != 10) lines++;
                            }
                        }
                    }
                }
                catch { }
                Root.Dispatcher.BeginInvoke(new Action(delegate
                {
                    if (my != token) return;
                    if (text == null) { PreviewThumb(it, my, true); return; }
                    if (lines >= 0) Row("Lines", lines.ToString("N0"));
                    if (verts >= 0) { Row("Vertices", verts.ToString("N0")); Row("Faces", faces.ToString("N0")); }
                    RichTextBox rtb = new RichTextBox();
                    rtb.IsReadOnly = true; rtb.BorderThickness = new Thickness(0); rtb.FontFamily = Ui.Mono; rtb.FontSize = 11.5; rtb.Padding = new Thickness(6);
                    rtb.SetResourceReference(Control.BackgroundProperty, "Bg"); rtb.SetResourceReference(Control.ForegroundProperty, "Text");
                    rtb.VerticalScrollBarVisibility = ScrollBarVisibility.Auto; rtb.HorizontalScrollBarVisibility = ScrollBarVisibility.Auto;
                    FlowDocument doc = new FlowDocument(); doc.PageWidth = 2400; doc.PagePadding = new Thickness(0); doc.LineHeight = 15;
                    doc.Blocks.Add(Highlighter.Build(text + (truncated ? "\n… preview truncated …" : ""), ext));
                    rtb.Document = doc;
                    previewBox.Height = 330;
                    previewBox.Child = rtb;
                }));
            });
        }

        void PreviewMedia(FileItem it, int my)
        {
            bool forced = S.B("media.alwaysFfmpeg", false);
            if ((nativeBroken || forced) && FF.Find() != null) MediaFallback(it, my, AudioExt.Contains(it.Ext));
            else PreviewMedia(it, my, it.FullPath, false);
        }

        void PreviewMedia(FileItem it, int my, string playPath, bool isProxy)
        {
            bool audio = AudioExt.Contains(it.Ext);
            DockPanel dp = new DockPanel(); dp.LastChildFill = true;
            DockPanel bar = new DockPanel(); bar.Margin = new Thickness(6, 2, 8, 6);
            Button play = Ui.ToolBtn(G.Play, null, "Play / pause", null);
            DockPanel.SetDock(play, Dock.Left); bar.Children.Add(play);
            timeLabel = Ui.Label("0:00", true); timeLabel.FontSize = 11; timeLabel.Margin = new Thickness(8, 0, 0, 0);
            DockPanel.SetDock(timeLabel, Dock.Right); bar.Children.Add(timeLabel);
            scrub = new Slider(); scrub.Minimum = 0; scrub.Maximum = 1; scrub.VerticalAlignment = VerticalAlignment.Center; scrub.Margin = new Thickness(6, 0, 0, 0);
            scrub.IsMoveToPointEnabled = true; scrub.Focusable = false;
            bar.Children.Add(scrub);
            DockPanel.SetDock(bar, Dock.Bottom); dp.Children.Add(bar);
            Grid stage = new Grid();
            if (audio) { TextBlock g = Ui.Glyph("\uE8D6", 60); g.SetResourceReference(TextBlock.ForegroundProperty, "Accent"); stage.Children.Add(g); }
            MediaElement me = new MediaElement();
            me.LoadedBehavior = MediaState.Manual; me.UnloadedBehavior = MediaState.Manual; me.ScrubbingEnabled = true; me.Volume = 0.6; me.Stretch = Stretch.Uniform;
            stage.Children.Add(me);
            if (isProxy)
            {
                TextBlock badge = Ui.Label("converted preview", true); badge.FontSize = 10.5; badge.HorizontalAlignment = HorizontalAlignment.Right; badge.VerticalAlignment = VerticalAlignment.Top; badge.Margin = new Thickness(0, 5, 8, 0);
                badge.ToolTip = "Windows has no decoder for this file, so HyperPane plays a small FFmpeg-converted copy. The original is untouched.";
                stage.Children.Add(badge);
            }
            dp.Children.Add(stage);
            previewBox.Child = dp;
            media = me; playing = false;
            long size = it.Size;
            me.MediaOpened += delegate
            {
                if (my != token) return;
                if (me.NaturalDuration.HasTimeSpan)
                {
                    TimeSpan d = me.NaturalDuration.TimeSpan;
                    scrub.Maximum = Math.Max(1, d.TotalSeconds);
                    if (!isProxy)
                    {
                        Row("Duration", Fmt.Duration(d));
                        if (d.TotalSeconds > 0.5 && FF.Find() == null) Row("Avg bitrate", (size * 8 / d.TotalSeconds / 1000).ToString("N0") + " kbps");
                    }
                }
                if (me.NaturalVideoWidth > 0 && !isProxy && FF.Find() == null) Row("Video size", me.NaturalVideoWidth + " \u00D7 " + me.NaturalVideoHeight + " px");
                if (!playing) me.Pause();
            };
            me.MediaFailed += delegate(object s, ExceptionRoutedEventArgs e)
            {
                if (my != token) return;
                StopMedia();
                if (isProxy) SetPlaceholder(G.Warning, "The converted preview could not be played.");
                else MediaFallback(it, my, audio);
            };
            me.MediaEnded += delegate { playing = false; play.Content = Ui.Glyph(G.Play, 14); me.Position = TimeSpan.Zero; me.Pause(); };
            play.Click += delegate
            {
                if (media != me) return;
                playing = !playing;
                if (playing) me.Play(); else me.Pause();
                play.Content = Ui.Glyph(playing ? G.Pause : G.Play, 14);
            };
            scrub.PreviewMouseLeftButtonDown += delegate { scrubbing = true; };
            scrub.PreviewMouseLeftButtonUp += delegate
            {
                Root.Dispatcher.BeginInvoke(DispatcherPriority.Input, new Action(delegate { if (media == me) me.Position = TimeSpan.FromSeconds(scrub.Value); scrubbing = false; }));
            };
            scrub.ValueChanged += delegate { if (scrubbing && media == me) me.Position = TimeSpan.FromSeconds(scrub.Value); };
            try { me.Source = new Uri(playPath); me.Play(); me.Pause(); } catch { }
            mediaTimer.Start();

            // codec details straight from the file (needs FFmpeg; silently skipped without it)
            if (!isProxy)
            {
                string path = it.FullPath;
                Task.Factory.StartNew(delegate
                {
                    MediaInfo mi = FF.Probe(path);
                    if (mi == null) return;
                    Root.Dispatcher.BeginInvoke(new Action(delegate
                    {
                        if (my != token) return;
                        Row("Video codec", mi.Video); Row("Video size", mi.Size); Row("Frame rate", mi.Fps);
                        Row("Audio codec", mi.Audio); Row("Bitrate", mi.Bitrate);
                    }));
                });
            }
        }

        PipePlayer pipe;
        static bool nativeBroken;     // Windows could not decode even common formats: go straight to FFmpeg next time

        /// <summary>Windows could not decode the file: play it through FFmpeg instead (no Windows codecs involved).</summary>
        void MediaFallback(FileItem it, int my, bool audio)
        {
            if (FF.Find() == null)
            {
                SetPlaceholder(G.Warning, "Windows has no codec for this file.\nPoint HyperPane at ffmpeg.exe (Settings \u2192 Performance \u2192 FFmpeg) to preview any format, or double-click to open it in your player.");
                PreviewThumb(it, my, false);
                return;
            }
            SetPlaceholder(audio ? "\uE8D6" : G.Play, "Loading preview\u2026");
            string path = it.FullPath;
            Task.Factory.StartNew(delegate
            {
                MediaInfo mi = FF.Probe(path);
                Root.Dispatcher.BeginInvoke(new Action(delegate
                {
                    if (my != token) return;
                    if (mi == null) { SetPlaceholder(G.Warning, "FFmpeg could not read this file."); return; }
                    nativeBroken = true;
                    Row("Duration", mi.Seconds > 0 ? Fmt.Duration(TimeSpan.FromSeconds(mi.Seconds)) : "");
                    Row("Video codec", mi.Video); Row("Video size", mi.Size); Row("Frame rate", mi.Fps); Row("Audio codec", mi.Audio); Row("Bitrate", mi.Bitrate);
                    PreviewPipe(it, my, mi);
                }));
            });
        }

        void PreviewPipe(FileItem it, int my, MediaInfo mi)
        {
            PipePlayer pp = new PipePlayer(it.FullPath, mi, Root.Dispatcher);
            pipe = pp;
            DockPanel dp = new DockPanel(); dp.LastChildFill = true;
            DockPanel bar = new DockPanel(); bar.Margin = new Thickness(6, 2, 8, 6);
            Button play = Ui.ToolBtn(G.Play, null, "Play / pause", null);
            DockPanel.SetDock(play, Dock.Left); bar.Children.Add(play);
            TextBlock time = Ui.Label("0:00", true); time.FontSize = 11; time.Margin = new Thickness(8, 0, 0, 0);
            DockPanel.SetDock(time, Dock.Right); bar.Children.Add(time);
            Slider sl = new Slider(); sl.Minimum = 0; sl.Maximum = Math.Max(1, pp.Duration); sl.VerticalAlignment = VerticalAlignment.Center; sl.Margin = new Thickness(6, 0, 0, 0);
            sl.IsMoveToPointEnabled = true; sl.Focusable = false;
            bar.Children.Add(sl);
            DockPanel.SetDock(bar, Dock.Bottom); dp.Children.Add(bar);
            Grid stage = new Grid(); stage.Background = Brushes.Transparent; stage.Cursor = Cursors.Hand;
            if (pp.HasVideo) { Image img = new Image(); img.Source = pp.Bitmap; img.Stretch = Stretch.Uniform; stage.Children.Add(img); }
            else { TextBlock g = Ui.Glyph("\uE8D6", 60); g.SetResourceReference(TextBlock.ForegroundProperty, "Accent"); stage.Children.Add(g); }
            dp.Children.Add(stage);
            previewBox.Child = dp;
            bool dragging = false;
            Action toggle = delegate
            {
                if (pipe != pp) return;
                if (pp.Playing) pp.Pause(); else pp.Play();
                play.Content = Ui.Glyph(pp.Playing ? G.Pause : G.Play, 14);
            };
            play.Click += delegate { toggle(); };
            stage.MouseLeftButtonUp += delegate { toggle(); };
            pp.Ended += delegate { if (pipe == pp) play.Content = Ui.Glyph(G.Play, 14); };
            sl.PreviewMouseLeftButtonDown += delegate { dragging = true; };
            sl.PreviewMouseLeftButtonUp += delegate
            {
                Root.Dispatcher.BeginInvoke(DispatcherPriority.Input, new Action(delegate { if (pipe == pp) pp.Seek(sl.Value); dragging = false; }));
            };
            DispatcherTimer t = new DispatcherTimer(); t.Interval = TimeSpan.FromMilliseconds(200);
            t.Tick += delegate
            {
                if (pipe != pp) { t.Stop(); return; }
                if (!dragging) sl.Value = pp.Position;
                time.Text = Fmt.Duration(TimeSpan.FromSeconds(dragging ? sl.Value : pp.Position)) + (pp.Duration > 0 ? " / " + Fmt.Duration(TimeSpan.FromSeconds(pp.Duration)) : "");
            };
            t.Start();
            pp.ShowFrame();
        }

        /// <summary>Stops any playing preview so the file it was reading can be overwritten.</summary>
        public void ReleaseMedia() { StopMedia(); }
        void StopMedia()
        {
            mediaTimer.Stop();
            if (media != null) { try { media.Stop(); media.Close(); } catch { } media = null; }
            if (pipe != null) { try { pipe.Dispose(); } catch { } pipe = null; }
        }

        // ------------------------------------------------------------------ tags
        void BuildTags()
        {
            tagPanel.Children.Clear();
            if (tagTargets.Count == 0)
            {
                tagPanel.Children.Add(Ui.Label("Select files or folders to tag them.", true));
                return;
            }
            foreach (KeyValuePair<string, string> kv in Tags.Colors.ToList())
            {
                string tag = kv.Key;
                bool on = tagTargets.All(delegate(string p) { return Tags.Has(p, tag); });
                Border pill = Ui.Pill(tag, kv.Value, on);
                pill.ToolTip = on ? "Remove tag" : "Add tag";
                List<string> targets = tagTargets;
                pill.MouseLeftButtonUp += delegate { Tags.Toggle(targets, tag); };
                tagPanel.Children.Add(pill);
            }
            Button add = Ui.ToolBtn(G.Add, null, "New tag", delegate { string t = host.NewTagPrompt(); if (t != null && tagTargets.Count > 0) Tags.Toggle(tagTargets, t); });
            add.Padding = new Thickness(6, 3, 6, 3); add.VerticalAlignment = VerticalAlignment.Top;
            tagPanel.Children.Add(add);
        }

        // ------------------------------------------------------------------ folder notes + checklist
        void LoadNotes(string dir)
        {
            if (dir == notesDir) return;
            SaveNotes();
            notesDir = dir;
            notesSection.Visibility = dir.Length == 0 ? Visibility.Collapsed : Visibility.Visible;
            if (dir.Length == 0) return;
            notesTitle.Text = "FOLDER NOTES — " + PathUtil.NameOf(dir).ToUpperInvariant();
            loadingNotes = true;
            notes.Text = Db.Scalar("SELECT notes FROM folder_notes WHERE path=?", dir) ?? "";
            loadingNotes = false;
            LoadTodos();
        }

        void SaveNotes()
        {
            notesTimer.Stop();
            if (notesDir.Length == 0 || loadingNotes) return;
            string old = Db.Scalar("SELECT notes FROM folder_notes WHERE path=?", notesDir) ?? "";
            if (old == notes.Text) return;
            if (notes.Text.Trim().Length == 0) Db.Exec("DELETE FROM folder_notes WHERE path=?", notesDir);
            else Db.Exec("INSERT OR REPLACE INTO folder_notes(path, notes, updated_at) VALUES(?, ?, ?)", notesDir, notes.Text, Db.Now());
        }

        void LoadTodos()
        {
            todos.Children.Clear();
            foreach (object[] r in Db.Query("SELECT id, text, done FROM folder_todos WHERE path=? ORDER BY sort, id", notesDir))
            {
                long id = (long)r[0];
                DockPanel dp = new DockPanel(); dp.Margin = new Thickness(0, 2, 0, 2);
                Button del = Ui.ToolBtn(G.Close, null, "Remove", delegate { Db.Exec("DELETE FROM folder_todos WHERE id=?", id); LoadTodos(); });
                del.Padding = new Thickness(4, 3, 4, 3); ((TextBlock)del.Content).FontSize = 8;
                DockPanel.SetDock(del, Dock.Right); dp.Children.Add(del);
                CheckBox cb = new CheckBox();
                TextBlock tx = new TextBlock(); tx.Text = (string)r[1]; tx.TextWrapping = TextWrapping.Wrap;
                bool done = Convert.ToInt64(r[2]) != 0;
                cb.IsChecked = done; cb.Content = tx;
                if (done) { tx.TextDecorations = TextDecorations.Strikethrough; tx.SetResourceReference(TextBlock.ForegroundProperty, "TextDim"); }
                cb.Click += delegate { Db.Exec("UPDATE folder_todos SET done=? WHERE id=?", cb.IsChecked == true, id); LoadTodos(); };
                dp.Children.Add(cb);
                todos.Children.Add(dp);
            }
        }

        void ExportNotes()
        {
            if (notesDir.Length == 0) return;
            SaveNotes();
            try
            {
                StringBuilder sb = new StringBuilder();
                sb.AppendLine("# Notes — " + PathUtil.NameOf(notesDir)).AppendLine();
                sb.AppendLine(notes.Text).AppendLine();
                List<object[]> rows = Db.Query("SELECT text, done FROM folder_todos WHERE path=? ORDER BY sort, id", notesDir);
                if (rows.Count > 0) sb.AppendLine("## Checklist").AppendLine();
                foreach (object[] r in rows) sb.AppendLine("- [" + (Convert.ToInt64(r[1]) != 0 ? "x" : " ") + "] " + r[0]);
                File.WriteAllText(System.IO.Path.Combine(notesDir, "HyperPane-notes.md"), sb.ToString(), Encoding.UTF8);
                host.Toast("Exported HyperPane-notes.md");
            }
            catch (Exception ex) { host.Toast("Export failed: " + ex.Message); }
        }
    }

    /// <summary>Lightweight regex syntax colouring for the code preview.</summary>
    static class Highlighter
    {
        const string CKeys = "abstract|as|async|await|base|bool|break|case|catch|char|class|const|continue|default|delegate|do|double|else|enum|export|extends|extern|false|final|finally|float|fn|for|foreach|from|func|function|go|if|implements|import|in|int|interface|internal|is|let|long|namespace|new|null|object|out|override|package|private|protected|public|readonly|ref|return|sealed|short|static|string|struct|switch|this|throw|true|try|typeof|uint|ulong|using|var|virtual|void|volatile|while|yield|half|fixed|sampler2D|uniform|varying|vec2|vec3|vec4|mat4|float2|float3|float4|Shader|Properties|SubShader|Pass|pub|impl|mut|match|use|mod|type|undefined|nil";
        const string PyKeys = "and|as|assert|async|await|break|class|continue|def|del|elif|else|except|False|finally|for|from|global|if|import|in|is|lambda|None|nonlocal|not|or|pass|raise|return|True|try|while|with|yield|self|echo|function|then|fi|do|done|param|foreach|end|local";
        static readonly Regex CLike = new Regex(@"(?<c>//[^\n]*|/\*[\s\S]*?\*/)|(?<s>""(?:\\.|[^""\\\n])*""|'(?:\\.|[^'\\\n])*')|(?<n>\b\d+(?:\.\d+)?[fFuUlL]?\b)|(?<k>\b(?:" + CKeys + @")\b)", RegexOptions.Compiled);
        static readonly Regex Hash = new Regex(@"(?<c>#[^\n]*)|(?<s>""(?:\\.|[^""\\\n])*""|'(?:\\.|[^'\\\n])*')|(?<n>\b\d+(?:\.\d+)?\b)|(?<k>\b(?:" + PyKeys + @")\b)", RegexOptions.Compiled);
        static readonly Regex Xml = new Regex(@"(?<c><!--[\s\S]*?-->)|(?<s>""[^""\n]*""|'[^'\n]*')|(?<k></?[\w:.\-]+|/?>)", RegexOptions.Compiled);
        static readonly Regex JsonRx = new Regex(@"(?<k>""(?:\\.|[^""\\\n])*""(?=\s*:))|(?<s>""(?:\\.|[^""\\\n])*"")|(?<n>-?\b\d+(?:\.\d+)?(?:[eE][+-]?\d+)?\b)|(?<c>\b(?:true|false|null)\b)", RegexOptions.Compiled);
        static readonly Regex Md = new Regex(@"(?<k>^#{1,6} [^\n]*)|(?<s>`[^`\n]+`)|(?<n>^\s*[-*+] )|(?<c>^>[^\n]*)", RegexOptions.Compiled | RegexOptions.Multiline);

        static readonly HashSet<string> cExt = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "cs", "c", "cpp", "h", "hpp", "java", "js", "ts", "jsx", "tsx", "go", "rs", "swift", "kt", "php", "css", "scss", "shader", "hlsl", "glsl", "cginc", "compute", "sql", "lua" };
        static readonly HashSet<string> hashExt = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "py", "rb", "sh", "ps1", "yaml", "yml", "toml", "ini", "cfg", "conf", "gitignore", "gitattributes", "bat", "cmd", "editorconfig", "meta", "unity", "prefab", "mat", "obj", "mtl" };
        static readonly HashSet<string> xmlExt = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "xml", "html", "htm", "xaml", "svg", "csproj" };

        static Brush Br(string hex) { SolidColorBrush b = new SolidColorBrush(Theme.C(hex)); b.Freeze(); return b; }
        static readonly Brush cDark = Br("#6E7681"), sDark = Br("#A5D6FF"), nDark = Br("#79C0FF"), kDark = Br("#FF7B72");
        static readonly Brush cLight = Br("#6E7781"), sLight = Br("#0A3069"), nLight = Br("#0550AE"), kLight = Br("#CF222E");

        public static Paragraph Build(string text, string ext)
        {
            Paragraph p = new Paragraph(); p.Margin = new Thickness(0);
            Regex rx = cExt.Contains(ext) ? CLike : hashExt.Contains(ext) ? Hash : xmlExt.Contains(ext) ? Xml : ext == "json" || ext == "asmdef" ? JsonRx : ext == "md" ? Md : null;
            text = text.Replace("\r\n", "\n").Replace("\t", "    ");
            if (rx == null) { p.Inlines.Add(new Run(text)); return p; }
            const int limit = 70000;
            string head = text.Length > limit ? text.Substring(0, limit) : text;
            int pos = 0; int runs = 0;
            Brush cBrush = Theme.IsLight ? cLight : cDark, sBrush = Theme.IsLight ? sLight : sDark, nBrush = Theme.IsLight ? nLight : nDark, kBrush = Theme.IsLight ? kLight : kDark;
            foreach (Match m in rx.Matches(head))
            {
                if (runs++ > 9000) break;
                if (m.Index > pos) p.Inlines.Add(new Run(head.Substring(pos, m.Index - pos)));
                Run r = new Run(m.Value);
                r.Foreground = m.Groups["c"].Success ? cBrush : m.Groups["s"].Success ? sBrush : m.Groups["n"].Success ? nBrush : kBrush;
                p.Inlines.Add(r);
                pos = m.Index + m.Length;
            }
            if (pos < text.Length) p.Inlines.Add(new Run(text.Substring(pos)));
            return p;
        }
    }
}
