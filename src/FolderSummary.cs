// HyperPane - Designed by Nadhim Al.riyami
// Space on a folder: what is inside it, at a glance (size, what kinds of files, biggest and newest files, picture strip).
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace HyperPane
{
    sealed class FolderSummary
    {
        public sealed class Cat { public string Name, Color; public long Files, Bytes; }
        public sealed class Item { public string Path; public long Size; public DateTime When; }

        public long Files, Folders, EmptyFolders, Bytes, DirectFiles, DirectFolders;
        public DateTime Newest = DateTime.MinValue, Oldest = DateTime.MaxValue;
        public bool Partial; public double Seconds;
        public readonly List<Cat> Cats = new List<Cat>();
        public readonly List<Item> Largest = new List<Item>(), Recent = new List<Item>(), Pictures = new List<Item>();

        static readonly string[] CatNames = { "Images", "Video", "Audio", "3D models", "Documents", "Code and data", "Archives", "Other" };
        static readonly string[] CatColors = { "#4FC3F7", "#BA68C8", "#F06292", "#FFB74D", "#81C784", "#4DB6AC", "#FFD54F", "#90A4AE" };
        static readonly Dictionary<string, int> ExtCat = BuildMap();
        static Dictionary<string, int> BuildMap()
        {
            Dictionary<string, int> m = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            Action<int, string> add = delegate(int c, string list) { foreach (string e in list.Split(' ')) m[e] = c; };
            add(0, "png jpg jpeg gif webp bmp tga tif tiff psd exr hdr dds svg ico heic avif kra xcf ai");
            add(1, "mp4 mov mkv avi webm wmv m4v flv mpg mpeg");
            add(2, "wav mp3 ogg flac aac m4a wma aiff opus mid");
            add(3, "fbx obj blend glb gltf dae stl ply abc usd usdz 3ds max ma mb");
            add(4, "pdf doc docx xls xlsx ppt pptx odt ods rtf txt md epub");
            add(5, "cs js ts jsx tsx py json xml yaml yml toml html htm css scss shader hlsl glsl cginc cpp c h hpp java lua rs go bat cmd ps1 sh sql meta unity prefab mat asset asmdef csv tsv log ini cfg");
            add(6, "zip rar 7z tar gz bz2 xz tgz cab iso");
            return m;
        }

        public static FolderSummary Scan(string root, Func<bool> cancel)
        {
            FolderSummary s = new FolderSummary();
            for (int i = 0; i < CatNames.Length; i++) { Cat c = new Cat(); c.Name = CatNames[i]; c.Color = CatColors[i]; s.Cats.Add(c); }
            DateTime t0 = DateTime.UtcNow;
            Stack<string> todo = new Stack<string>(); todo.Push(root);
            bool top = true;
            while (todo.Count > 0)
            {
                if (cancel()) return null;
                if ((DateTime.UtcNow - t0).TotalSeconds > 10 || s.Files > 300000) { s.Partial = true; break; }
                string dir = todo.Pop(); bool any = false;
                try
                {
                    foreach (FileSystemInfo fi in new DirectoryInfo(dir).EnumerateFileSystemInfos())
                    {
                        any = true;
                        if ((fi.Attributes & FileAttributes.ReparsePoint) != 0) continue;
                        if ((fi.Attributes & FileAttributes.Directory) != 0) { s.Folders++; if (top) s.DirectFolders++; todo.Push(fi.FullName); continue; }
                        FileInfo f = (FileInfo)fi; long len = f.Length; DateTime when = f.LastWriteTime;
                        s.Files++; s.Bytes += len; if (top) s.DirectFiles++;
                        if (when > s.Newest) s.Newest = when; if (when < s.Oldest) s.Oldest = when;
                        string ext = f.Extension.Length > 1 ? f.Extension.Substring(1) : ""; int ci;
                        if (!ExtCat.TryGetValue(ext, out ci)) ci = 7;
                        s.Cats[ci].Files++; s.Cats[ci].Bytes += len;
                        Item it = new Item(); it.Path = f.FullName; it.Size = len; it.When = when;
                        Keep(s.Largest, it, 6, delegate(Item a, Item b) { return a.Size.CompareTo(b.Size); });
                        Keep(s.Recent, it, 6, delegate(Item a, Item b) { return a.When.CompareTo(b.When); });
                        if (ci == 0 && ext != "psd" && ext != "svg" && ext != "ico") Keep(s.Pictures, it, 8, delegate(Item a, Item b) { return a.When.CompareTo(b.When); });
                    }
                }
                catch { }
                if (!any && !top) s.EmptyFolders++;
                top = false;
            }
            s.Seconds = (DateTime.UtcNow - t0).TotalSeconds;
            s.Largest.Sort(delegate(Item a, Item b) { return b.Size.CompareTo(a.Size); });
            s.Recent.Sort(delegate(Item a, Item b) { return b.When.CompareTo(a.When); });
            s.Pictures.Sort(delegate(Item a, Item b) { return b.When.CompareTo(a.When); });
            return s;
        }

        /// <summary>Keeps only the n biggest items by the given order.</summary>
        static void Keep(List<Item> list, Item it, int n, Comparison<Item> cmp)
        {
            if (list.Count < n) { list.Add(it); return; }
            int worst = 0; for (int i = 1; i < list.Count; i++) if (cmp(list[i], list[worst]) < 0) worst = i;
            if (cmp(it, list[worst]) > 0) list[worst] = it;
        }

        // ------------------------------------------------------------------ the view
        static Brush Br(string hex) { return new SolidColorBrush(Theme.C(hex)); }
        static TextBlock T(string text, double size, bool bold, string res)
        {
            TextBlock t = new TextBlock { Text = text, FontSize = size, TextTrimming = TextTrimming.CharacterEllipsis };
            if (bold) t.FontWeight = FontWeights.SemiBold;
            t.SetResourceReference(TextBlock.ForegroundProperty, res); return t;
        }
        static Border Card(UIElement child, Thickness margin)
        {
            Border b = new Border { CornerRadius = new CornerRadius(8), Padding = new Thickness(14, 10, 14, 10), Margin = margin, Child = child };
            b.SetResourceReference(Border.BackgroundProperty, "Panel"); return b;
        }
        static string Ago(DateTime d)
        {
            TimeSpan t = DateTime.Now - d;
            if (t.TotalMinutes < 1) return "just now"; if (t.TotalHours < 1) return (int)t.TotalMinutes + " min ago"; if (t.TotalDays < 1) return (int)t.TotalHours + " h ago";
            if (t.TotalDays < 30) return (int)t.TotalDays + (t.TotalDays < 2 ? " day ago" : " days ago"); if (t.TotalDays < 365) return (int)(t.TotalDays / 30) + " months ago";
            return (int)(t.TotalDays / 365) + (t.TotalDays < 730 ? " year ago" : " years ago");
        }
        static string SizeHex(long b) { return b < (1L << 20) ? "#66BB6A" : b < 50L * (1 << 20) ? "#FFD54F" : b < 500L * (1 << 20) ? "#FFA726" : "#EF5350"; }

        public UIElement Build(string path, string name, Action<Panel> thumbsHost)
        {
            ScrollViewer sv = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Focusable = false };
            StackPanel root = new StackPanel { MaxWidth = 860, Margin = new Thickness(24, 14, 24, 24), HorizontalAlignment = HorizontalAlignment.Center };
            sv.Content = root;

            // header
            DockPanel head = new DockPanel { Margin = new Thickness(0, 0, 0, 14) };
            TextBlock ico = Ui.Glyph(G.Folder, 40); ico.Foreground = Br("#FFB300"); ico.Margin = new Thickness(0, 0, 16, 0); ico.VerticalAlignment = VerticalAlignment.Center; DockPanel.SetDock(ico, Dock.Left); head.Children.Add(ico);
            StackPanel hn = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            hn.Children.Add(T(name, 26, true, "Text"));
            TextBlock pt = T(path, 12, false, "TextDim"); pt.ToolTip = path; pt.Margin = new Thickness(0, 2, 0, 0); hn.Children.Add(pt);
            head.Children.Add(hn); root.Children.Add(head);

            if (Files == 0 && Folders == 0)
            {
                root.Children.Add(Card(T("This folder is empty.", 15, false, "TextDim"), new Thickness(0)));
                return sv;
            }

            // stat cards
            UniformGrid stats = new UniformGrid { Columns = 4, Margin = new Thickness(-4, 0, -4, 6) };
            Action<string, string, string, string> stat = delegate(string label, string value, string sub, string color)
            {
                StackPanel sp = new StackPanel();
                sp.Children.Add(T(label.ToUpperInvariant(), 10.5, false, "TextDim"));
                TextBlock v = T(value, 24, true, "Text"); if (color != null) v.Foreground = Br(color); v.Margin = new Thickness(0, 3, 0, 1); sp.Children.Add(v);
                sp.Children.Add(T(sub, 11.5, false, "TextDim"));
                stats.Children.Add(Card(sp, new Thickness(4)));
            };
            stat("Total size", Fmt.Size(Bytes), Partial ? "scan stopped early" : "everything inside", SizeHex(Bytes));
            stat("Files", Files.ToString("N0"), DirectFiles.ToString("N0") + " directly in this folder", null);
            stat("Folders", Folders.ToString("N0"), DirectFolders.ToString("N0") + " directly here" + (EmptyFolders > 0 ? ", " + EmptyFolders + " empty" : ""), null);
            stat("Last change", Files > 0 ? Ago(Newest) : "—", Files > 0 ? "oldest file " + Oldest.ToString("yyyy-MM-dd") : "", null);
            root.Children.Add(stats);

            // composition bar + legend
            List<Cat> used = Cats.Where(delegate(Cat c) { return c.Files > 0; }).OrderByDescending(delegate(Cat c) { return c.Bytes; }).ToList();
            if (used.Count > 0 && Bytes > 0)
            {
                StackPanel comp = new StackPanel();
                comp.Children.Add(T("WHAT IS INSIDE  (by size)", 10.5, false, "TextDim"));
                Grid bar = new Grid { Height = 14, Margin = new Thickness(0, 8, 0, 10) };
                Border clip = new Border { CornerRadius = new CornerRadius(7), ClipToBounds = true, Child = bar }; 
                foreach (Cat c in used)
                {
                    bar.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(Math.Max(0.6, (double)c.Bytes), GridUnitType.Star) });
                    Border seg = new Border { Background = Br(c.Color), ToolTip = c.Name + ": " + Fmt.Size(c.Bytes) }; Grid.SetColumn(seg, bar.ColumnDefinitions.Count - 1); bar.Children.Add(seg);
                }
                comp.Children.Add(clip);
                UniformGrid legend = new UniformGrid { Columns = 2 };
                foreach (Cat c in used)
                {
                    DockPanel r = new DockPanel { Margin = new Thickness(0, 3, 12, 3) };
                    Border dot = new Border { Width = 10, Height = 10, CornerRadius = new CornerRadius(5), Background = Br(c.Color), Margin = new Thickness(0, 0, 8, 0), VerticalAlignment = VerticalAlignment.Center }; DockPanel.SetDock(dot, Dock.Left); r.Children.Add(dot);
                    TextBlock sz = T(Fmt.Size(c.Bytes) + "  ·  " + (Bytes > 0 ? (c.Bytes * 100.0 / Bytes).ToString("0.#") : "0") + "%", 12, false, "TextDim"); DockPanel.SetDock(sz, Dock.Right); sz.Margin = new Thickness(8, 0, 0, 0); r.Children.Add(sz);
                    r.Children.Add(T(c.Name + "  (" + c.Files.ToString("N0") + ")", 13, false, "Text"));
                    legend.Children.Add(r);
                }
                comp.Children.Add(legend);
                root.Children.Add(Card(comp, new Thickness(0, 4, 0, 6)));
            }

            // largest + recent
            Grid two = new Grid { Margin = new Thickness(-4, 0, -4, 0) };
            two.ColumnDefinitions.Add(new ColumnDefinition()); two.ColumnDefinitions.Add(new ColumnDefinition());
            Func<string, List<Item>, bool, Border> list = delegate(string title, List<Item> items, bool bySize)
            {
                StackPanel sp = new StackPanel(); sp.Children.Add(T(title, 10.5, false, "TextDim"));
                foreach (Item it in items.Take(5))
                {
                    DockPanel r = new DockPanel { Margin = new Thickness(0, 6, 0, 0) };
                    TextBlock right = T(bySize ? Fmt.Size(it.Size) : Ago(it.When), 12, bySize, "TextDim"); right.Margin = new Thickness(10, 0, 0, 0);
                    if (bySize) right.Foreground = Br(SizeHex(it.Size));
                    DockPanel.SetDock(right, Dock.Right); r.Children.Add(right);
                    TextBlock nm = T(System.IO.Path.GetFileName(it.Path), 13, false, "Text"); nm.ToolTip = it.Path; r.Children.Add(nm);
                    sp.Children.Add(r);
                }
                return Card(sp, new Thickness(4));
            };
            Border lg = list("LARGEST FILES", Largest, true); Border rc = list("CHANGED MOST RECENTLY", Recent, false);
            Grid.SetColumn(rc, 1); two.Children.Add(lg); two.Children.Add(rc); root.Children.Add(two);

            // picture strip (filled in later, off the UI thread)
            if (Pictures.Count > 0 && thumbsHost != null)
            {
                StackPanel ps = new StackPanel(); ps.Children.Add(T("NEWEST PICTURES", 10.5, false, "TextDim"));
                WrapPanel wp = new WrapPanel { Margin = new Thickness(0, 8, 0, 0) }; ps.Children.Add(wp);
                root.Children.Add(Card(ps, new Thickness(0, 6, 0, 0)));
                thumbsHost(wp);
            }

            TextBlock foot = T((Partial ? "Stopped after " + Seconds.ToString("0") + " s; the real totals are larger.  " : "") + "Press Enter to open the folder.", 11.5, false, "TextDim");
            foot.Margin = new Thickness(2, 12, 0, 0); root.Children.Add(foot);
            return sv;
        }
    }
}
