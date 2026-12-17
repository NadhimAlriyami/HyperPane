// HyperPane - Designed by Nadhim Al.riyami
// Rescue tools: scan windows, big / old files, Unity asset check, folder snapshots, compare, image tools, recent actions.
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
using System.Windows.Threading;

namespace HyperPane
{
    /// <summary>One line of a result window: left text, right (dim) detail and the path it stands for.</summary>
    sealed class RRow { public string Path, Left, Right; }

    sealed class ScanState { public volatile bool Cancel; public long Files; public volatile string Dir = ""; }

    static partial class Lifesavers
    {
        // ------------------------------------------------------------------ shared pieces
        /// <summary>Runs work on a background thread behind a small progress window with Cancel, then calls done on the UI thread.</summary>
        public static void RunScan(MainWindow h, string title, string what, Func<ScanState, object> work, Action<object> done)
        {
            ScanState sc = new ScanState();
            bool finished = false;
            Window w = Ui.Dialog(h, title, 460, 180); w.ResizeMode = ResizeMode.NoResize;
            StackPanel sp = new StackPanel(); sp.Margin = new Thickness(18);
            TextBlock t1 = Ui.Label(what, false); t1.TextWrapping = TextWrapping.Wrap;
            TextBlock t2 = Ui.Label("Starting…", true); t2.TextTrimming = TextTrimming.CharacterEllipsis; t2.Margin = new Thickness(0, 10, 0, 14);
            Button cancel = new Button(); cancel.Content = "Cancel"; cancel.HorizontalAlignment = HorizontalAlignment.Right; cancel.MinWidth = 84;
            cancel.Click += delegate { sc.Cancel = true; w.Close(); };
            sp.Children.Add(t1); sp.Children.Add(t2); sp.Children.Add(cancel);
            w.Content = sp;
            DispatcherTimer tm = new DispatcherTimer(); tm.Interval = TimeSpan.FromMilliseconds(250);
            tm.Tick += delegate { t2.Text = sc.Files.ToString("N0") + " files  •  " + sc.Dir; };
            tm.Start();
            w.Closed += delegate { tm.Stop(); if (!finished) sc.Cancel = true; };
            w.Show();
            Task.Factory.StartNew(delegate
            {
                object res = null;
                try { res = work(sc); } catch (Exception ex) { Log.Error("scan", ex); }
                h.Dispatcher.BeginInvoke(new Action(delegate
                {
                    finished = true; tm.Stop(); w.Close();
                    if (!sc.Cancel && res != null) done(res);
                }));
            });
        }

        /// <summary>Walks a folder tree without following links; skipDir gets a folder name.</summary>
        public static void Walk(string root, ScanState sc, Func<string, bool> skipDir, Action<DirectoryInfo> onDir, Action<FileInfo> onFile)
        {
            Stack<string> st = new Stack<string>(); st.Push(root);
            while (st.Count > 0 && !sc.Cancel)
            {
                string dir = st.Pop(); sc.Dir = dir;
                DirectoryInfo di = new DirectoryInfo(dir);
                try
                {
                    foreach (DirectoryInfo sub in di.EnumerateDirectories())
                    {
                        if ((sub.Attributes & FileAttributes.ReparsePoint) != 0) continue;
                        if (skipDir != null && skipDir(sub.Name)) continue;
                        if (onDir != null) onDir(sub);
                        st.Push(sub.FullName);
                    }
                }
                catch { }
                try { foreach (FileInfo f in di.EnumerateFiles()) { sc.Files++; if (onFile != null) onFile(f); } }
                catch { }
            }
        }

        static string Rel(string root, string full)
        {
            string r = root.TrimEnd('\\');
            return full.Length > r.Length + 1 && full.StartsWith(r, StringComparison.OrdinalIgnoreCase) ? full.Substring(r.Length + 1) : full;
        }

        /// <summary>A list of findings. Rows with a path can be shown in a folder tab or (when allowed) sent to the Recycle Bin.</summary>
        public static Window Report(MainWindow h, string title, string intro, List<RRow> rows, bool canDelete)
        {
            Window d = Ui.Dialog(h, title, 920, 640);
            DockPanel root = new DockPanel(); root.Margin = new Thickness(16);
            TextBlock hint = Ui.Label(intro, true); hint.TextWrapping = TextWrapping.Wrap; hint.Margin = new Thickness(0, 0, 0, 10);
            DockPanel.SetDock(hint, Dock.Top); root.Children.Add(hint);
            StackPanel bar = new StackPanel(); bar.Orientation = Orientation.Horizontal; bar.HorizontalAlignment = HorizontalAlignment.Right; bar.Margin = new Thickness(0, 12, 0, 0);
            DockPanel.SetDock(bar, Dock.Bottom); root.Children.Add(bar);
            ListBox lb = new ListBox(); lb.SelectionMode = SelectionMode.Extended;
            int shown = Math.Min(rows.Count, 1000);
            for (int i = 0; i < shown; i++)
            {
                RRow r = rows[i];
                Grid g = new Grid(); g.ColumnDefinitions.Add(new ColumnDefinition()); g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                TextBlock l = Ui.Label(r.Left, false); l.TextTrimming = TextTrimming.CharacterEllipsis; l.ToolTip = r.Path ?? r.Left;
                TextBlock rt = Ui.Label(r.Right ?? "", true); rt.Margin = new Thickness(14, 0, 0, 0); Grid.SetColumn(rt, 1);
                g.Children.Add(l); g.Children.Add(rt);
                ListBoxItem it = new ListBoxItem(); it.Content = g; it.Tag = r; lb.Items.Add(it);
            }
            if (rows.Count > shown) hint.Text += "   (showing the first " + shown.ToString("N0") + " of " + rows.Count.ToString("N0") + ")";
            if (rows.Count == 0) { ListBoxItem none = new ListBoxItem(); none.Content = Ui.Label("Nothing found.", true); lb.Items.Add(none); }
            root.Children.Add(lb);

            Func<List<RRow>> selected = delegate
            {
                List<RRow> l = new List<RRow>();
                foreach (object o in lb.SelectedItems) { ListBoxItem it = o as ListBoxItem; RRow r = it == null ? null : it.Tag as RRow; if (r != null) l.Add(r); }
                return l;
            };
            Button show = new Button(); show.Content = "Show in folder"; show.MinWidth = 110; show.Margin = new Thickness(8, 0, 0, 0);
            show.Click += delegate
            {
                List<RRow> s = selected(); RRow first = s.FirstOrDefault(delegate(RRow x) { return x.Path != null; });
                if (first == null) return;
                string dir = Directory.Exists(first.Path) ? first.Path : System.IO.Path.GetDirectoryName(first.Path);
                if (!string.IsNullOrEmpty(dir)) h.OpenTab(dir, false);
            };
            bar.Children.Add(show);
            if (canDelete)
            {
                Button del = new Button(); del.Content = "Move to Recycle Bin"; del.MinWidth = 140; del.Margin = new Thickness(8, 0, 0, 0);
                del.Click += delegate
                {
                    List<RRow> s = selected().Where(delegate(RRow x) { return x.Path != null && (File.Exists(x.Path) || Directory.Exists(x.Path)); }).ToList();
                    if (s.Count == 0) return;
                    if (!Ui.Confirm(d, "Recycle Bin", s.Count.ToString("N0") + " selected item(s) will be moved to the Recycle Bin. You can restore them from there.", "Move to Recycle Bin")) return;
                    if (Native.Recycle(s.Select(delegate(RRow x) { return x.Path; }).ToArray()))
                    {
                        foreach (RRow x in s) Undo.Record("RECYCLE", x.Path, null);
                        foreach (object o in lb.SelectedItems.Cast<object>().ToList()) lb.Items.Remove(o);
                        h.Toast("Moved " + s.Count + " item(s) to the Recycle Bin");
                    }
                };
                bar.Children.Add(del);
            }
            Button copy = new Button(); copy.Content = "Copy list"; copy.MinWidth = 90; copy.Margin = new Thickness(8, 0, 0, 0);
            copy.Click += delegate
            {
                try { Clipboard.SetText(string.Join(Environment.NewLine, rows.Select(delegate(RRow x) { return (x.Path ?? x.Left) + (string.IsNullOrEmpty(x.Right) ? "" : "\t" + x.Right); }).ToArray())); h.Toast("List copied"); } catch { }
            };
            bar.Children.Add(copy);
            Button close = new Button(); close.Content = "Close"; close.MinWidth = 84; close.Margin = new Thickness(8, 0, 0, 0); close.Click += delegate { d.Close(); };
            bar.Children.Add(close);
            d.Content = root; d.Show();
            return d;
        }

        public static bool ImgSize(string p, out int w, out int hh)
        {
            w = 0; hh = 0;
            try
            {
                using (FileStream fs = File.OpenRead(p))
                {
                    byte[] b = new byte[32]; int n = fs.Read(b, 0, 32);
                    if (n >= 24 && b[0] == 0x89 && b[1] == 0x50 && b[2] == 0x4E && b[3] == 0x47)
                    {
                        w = (b[16] << 24) | (b[17] << 16) | (b[18] << 8) | b[19]; hh = (b[20] << 24) | (b[21] << 16) | (b[22] << 8) | b[23];
                        return true;
                    }
                }
                BitmapDecoder dec = BitmapDecoder.Create(new Uri(p), BitmapCreateOptions.DelayCreation | BitmapCreateOptions.IgnoreColorProfile, BitmapCacheOption.None);
                BitmapFrame f = dec.Frames[0]; w = f.PixelWidth; hh = f.PixelHeight;
                return true;
            }
            catch { return false; }
        }

        // ------------------------------------------------------------------ big and old files
        sealed class FRec { public long Len; public string Path; public DateTime T; }

        public static void BigOld(MainWindow h, string root)
        {
            string mode = Ui.Choose(h, "Find big and old files", "Look through\n" + root + "\n\nWhat do you want to see?", "Largest files", "Largest folders", "Old big files (untouched 2 years)", "Cancel");
            if (mode == null || mode == "Cancel") return;
            RunScan(h, "Measuring", "Measuring\n" + root, delegate(ScanState sc)
            {
                List<RRow> rows = new List<RRow>();
                if (mode == "Largest folders")
                {
                    Dictionary<string, long> sizes = new Dictionary<string, long>(StringComparer.OrdinalIgnoreCase);
                    string rt = root.TrimEnd('\\');
                    Walk(root, sc, null, null, delegate(FileInfo f)
                    {
                        string rel = Rel(root, f.DirectoryName);
                        if (rel.Length == 0 || rel == f.DirectoryName) return;
                        string[] parts = rel.Split('\\');
                        string k1 = parts[0]; long len; try { len = f.Length; } catch { return; }
                        long v; sizes.TryGetValue(k1, out v); sizes[k1] = v + len;
                        if (parts.Length > 1) { string k2 = k1 + "\\" + parts[1]; sizes.TryGetValue(k2, out v); sizes[k2] = v + len; }
                    });
                    foreach (KeyValuePair<string, long> kv in sizes.OrderByDescending(delegate(KeyValuePair<string, long> x) { return x.Value; }).Take(200))
                        rows.Add(new RRow { Path = System.IO.Path.Combine(rt, kv.Key), Left = kv.Key, Right = Fmt.Size(kv.Value) });
                    return rows;
                }
                bool old = mode.StartsWith("Old"); DateTime cut = DateTime.Now.AddYears(-2);
                List<FRec> top = new List<FRec>();
                Walk(root, sc, null, null, delegate(FileInfo f)
                {
                    try
                    {
                        long len = f.Length; DateTime t = f.LastWriteTime;
                        if (old && (t > cut || len < 1024 * 1024)) return;
                        top.Add(new FRec { Len = len, Path = f.FullName, T = t });
                        if (top.Count > 3000) { top.Sort(delegate(FRec a, FRec b) { return b.Len.CompareTo(a.Len); }); top.RemoveRange(300, top.Count - 300); }
                    }
                    catch { }
                });
                top.Sort(delegate(FRec a, FRec b) { return b.Len.CompareTo(a.Len); });
                foreach (FRec r in top.Take(300)) rows.Add(new RRow { Path = r.Path, Left = Rel(root, r.Path), Right = Fmt.Size(r.Len) + "   " + r.T.ToString("yyyy-MM-dd") });
                return rows;
            }, delegate(object res)
            {
                List<RRow> rows = (List<RRow>)res;
                Report(h, mode, (mode == "Largest folders" ? "Biggest folders under " : mode.StartsWith("Old") ? "Big files not changed for two years, under " : "Biggest files under ") + root + ". Select and move to the Recycle Bin, or open them in a tab.", rows, true);
            });
        }

        // ------------------------------------------------------------------ Unity / asset check
        static readonly HashSet<string> SkipUnityDirs = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "Library", "Temp", "obj", "Logs", "node_modules", "UserSettings" };
        static readonly HashSet<string> TexExts = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "png", "jpg", "jpeg", "bmp", "gif", "tif", "tiff" };

        public static void AssetCheck(MainWindow h, string root)
        {
            RunScan(h, "Checking assets", "Looking for problems in\n" + root, delegate(ScanState sc)
            {
                List<RRow> rows = new List<RRow>();
                bool unity = root.IndexOf("\\Assets", StringComparison.OrdinalIgnoreCase) >= 0 || Directory.Exists(System.IO.Path.Combine(root, "Assets"));
                HashSet<string> files = new HashSet<string>(StringComparer.OrdinalIgnoreCase), dirs = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                List<FileInfo> list = new List<FileInfo>(); List<string> dlist = new List<string>();
                Walk(root, sc, delegate(string n) { return n.StartsWith(".") || n.EndsWith("~") || SkipUnityDirs.Contains(n); },
                    delegate(DirectoryInfo d) { dirs.Add(d.FullName); dlist.Add(d.FullName); },
                    delegate(FileInfo f) { files.Add(f.FullName); list.Add(f); });
                Action<string, string, string> add = delegate(string kind, string path, string detail)
                {
                    if (rows.Count < 3000) rows.Add(new RRow { Path = path, Left = "[" + kind + "]  " + Rel(root, path), Right = detail });
                };
                if (unity)
                    foreach (string d in dlist) if (!files.Contains(d + ".meta")) add("Missing .meta", d, "folder");
                foreach (FileInfo f in list)
                {
                    if (sc.Cancel) return null;
                    string p = f.FullName, n = f.Name;
                    if (n.EndsWith(".meta", StringComparison.OrdinalIgnoreCase))
                    {
                        string asset = p.Substring(0, p.Length - 5);
                        if (!files.Contains(asset) && !dirs.Contains(asset)) add("Orphan .meta", p, "its asset was deleted");
                        continue;
                    }
                    if (n.StartsWith(".") || n.EndsWith("~")) continue;
                    if (unity && !files.Contains(p + ".meta")) add("Missing .meta", p, "file");
                    string stem = System.IO.Path.GetFileNameWithoutExtension(n), ext = f.Extension.TrimStart('.');
                    if (stem.IndexOf(' ') >= 0) add("Space in name", p, "");
                    if (n.Any(delegate(char c) { return c > 127; })) add("Non-ASCII characters", p, "");
                    if (ext.Length > 0 && ext != ext.ToLowerInvariant()) add("Upper-case extension", p, "." + ext);
                    if (p.Length > 200) add("Very long path", p, p.Length + " characters");
                    long len; try { len = f.Length; } catch { continue; }
                    if (len >= 50L * 1024 * 1024) add("Very large file", p, Fmt.Size(len));
                    if (TexExts.Contains(ext))
                    {
                        int w, hh;
                        if (ImgSize(p, out w, out hh) && (w > 4096 || hh > 4096)) add("Texture over 4096 px", p, w + " × " + hh);
                    }
                }
                rows.Sort(delegate(RRow a, RRow b) { return string.Compare(a.Left, b.Left, StringComparison.OrdinalIgnoreCase); });
                return rows;
            }, delegate(object res)
            {
                List<RRow> rows = (List<RRow>)res;
                Report(h, "Asset check", rows.Count.ToString("N0") + " thing(s) to look at in " + root + ". Nothing was changed." + (rows.Count >= 3000 ? " (list limited to 3,000)" : ""), rows, false);
            });
        }

        // ------------------------------------------------------------------ folder snapshots
        static string SnapDir()
        {
            string d = System.IO.Path.Combine(Db.DataDir ?? System.IO.Path.GetTempPath(), "Snapshots");
            Directory.CreateDirectory(d); return d;
        }

        sealed class SnapInfo { public string File, Dir, Name; public long Ticks; }

        static List<SnapInfo> ListSnaps(string root)
        {
            List<SnapInfo> res = new List<SnapInfo>();
            foreach (string f in Directory.GetFiles(SnapDir(), "*.tsv"))
            {
                try
                {
                    string[] head = File.ReadLines(f).Take(3).ToArray();
                    if (head.Length < 3 || !head[0].StartsWith("#dir\t")) continue;
                    SnapInfo s = new SnapInfo(); s.File = f; s.Dir = head[0].Substring(5); s.Name = head[1].Substring(6); s.Ticks = long.Parse(head[2].Substring(6));
                    if (string.Equals(s.Dir.TrimEnd('\\'), root.TrimEnd('\\'), StringComparison.OrdinalIgnoreCase)) res.Add(s);
                }
                catch { }
            }
            res.Sort(delegate(SnapInfo a, SnapInfo b) { return b.Ticks.CompareTo(a.Ticks); });
            return res;
        }

        static Dictionary<string, KeyValuePair<long, long>> ScanTree(string root, ScanState sc)
        {
            Dictionary<string, KeyValuePair<long, long>> d = new Dictionary<string, KeyValuePair<long, long>>(StringComparer.OrdinalIgnoreCase);
            Walk(root, sc, null, null, delegate(FileInfo f)
            {
                try { if (d.Count < 500000) d[Rel(root, f.FullName)] = new KeyValuePair<long, long>(f.Length, f.LastWriteTimeUtc.Ticks); } catch { }
            });
            return d;
        }

        public static void Snapshots(MainWindow h, string root)
        {
            Window d = Ui.Dialog(h, "Folder snapshots", 760, 540);
            DockPanel dp = new DockPanel(); dp.Margin = new Thickness(16);
            TextBlock hint = Ui.Label("A snapshot remembers the names, sizes and dates of everything in\n" + root + "\nTake one before a big cleanup, then compare later to see exactly what was added, removed or changed. Snapshots hold no file contents, so they take almost no space.", true);
            hint.TextWrapping = TextWrapping.Wrap; hint.Margin = new Thickness(0, 0, 0, 10); DockPanel.SetDock(hint, Dock.Top); dp.Children.Add(hint);
            StackPanel bar = new StackPanel(); bar.Orientation = Orientation.Horizontal; bar.HorizontalAlignment = HorizontalAlignment.Right; bar.Margin = new Thickness(0, 12, 0, 0);
            DockPanel.SetDock(bar, Dock.Bottom); dp.Children.Add(bar);
            ListBox lb = new ListBox(); dp.Children.Add(lb);
            Action refill = delegate
            {
                lb.Items.Clear();
                foreach (SnapInfo s in ListSnaps(root))
                {
                    ListBoxItem it = new ListBoxItem(); it.Tag = s;
                    it.Content = s.Name + "     " + new DateTime(s.Ticks).ToString("yyyy-MM-dd HH:mm");
                    lb.Items.Add(it);
                }
                if (lb.Items.Count == 0) { ListBoxItem n = new ListBoxItem(); n.Content = Ui.Label("No snapshots of this folder yet.", true); n.IsEnabled = false; lb.Items.Add(n); }
            };
            refill();
            Button take = new Button(); take.Content = "Take snapshot now"; take.MinWidth = 140; take.Style = Ui.St("AccentBtn");
            take.Click += delegate
            {
                string name = Ui.Prompt(d, "Snapshot name", "Name for this snapshot", "Snapshot " + DateTime.Now.ToString("yyyy-MM-dd HH:mm"));
                if (name == null || name.Trim().Length == 0) return;
                RunScan(h, "Taking snapshot", "Reading\n" + root, delegate(ScanState sc)
                {
                    Dictionary<string, KeyValuePair<long, long>> t = ScanTree(root, sc);
                    if (sc.Cancel) return null;
                    StringBuilder sb = new StringBuilder();
                    sb.Append("#dir\t").Append(root).Append('\n').Append("#name\t").Append(name.Trim().Replace('\t', ' ').Replace('\n', ' ')).Append('\n').Append("#time\t").Append(DateTime.Now.Ticks).Append('\n');
                    foreach (KeyValuePair<string, KeyValuePair<long, long>> kv in t) sb.Append(kv.Key).Append('\t').Append(kv.Value.Key).Append('\t').Append(kv.Value.Value).Append('\n');
                    File.WriteAllText(System.IO.Path.Combine(SnapDir(), Guid.NewGuid().ToString("N") + ".tsv"), sb.ToString(), new UTF8Encoding(false));
                    return t.Count;
                }, delegate(object res) { h.Toast("Snapshot saved (" + ((int)res).ToString("N0") + " files)"); refill(); });
            };
            Button cmp = new Button(); cmp.Content = "Compare with now"; cmp.MinWidth = 140; cmp.Margin = new Thickness(8, 0, 0, 0);
            cmp.Click += delegate
            {
                ListBoxItem it = lb.SelectedItem as ListBoxItem; SnapInfo s = it == null ? null : it.Tag as SnapInfo;
                if (s == null) { h.Toast("Pick a snapshot first"); return; }
                RunScan(h, "Comparing", "Reading\n" + root, delegate(ScanState sc)
                {
                    Dictionary<string, KeyValuePair<long, long>> now = ScanTree(root, sc);
                    if (sc.Cancel) return null;
                    Dictionary<string, KeyValuePair<long, long>> was = new Dictionary<string, KeyValuePair<long, long>>(StringComparer.OrdinalIgnoreCase);
                    foreach (string line in File.ReadLines(s.File).Skip(3))
                    {
                        string[] p = line.Split('\t'); if (p.Length < 3) continue;
                        was[p[0]] = new KeyValuePair<long, long>(long.Parse(p[1]), long.Parse(p[2]));
                    }
                    List<RRow> gone = new List<RRow>(), changed = new List<RRow>(), added = new List<RRow>();
                    string rt = root.TrimEnd('\\');
                    foreach (KeyValuePair<string, KeyValuePair<long, long>> kv in was)
                    {
                        KeyValuePair<long, long> cur;
                        if (!now.TryGetValue(kv.Key, out cur)) gone.Add(new RRow { Left = "[Removed]  " + kv.Key, Right = Fmt.Size(kv.Value.Key) });
                        else if (cur.Key != kv.Value.Key || Math.Abs(cur.Value - kv.Value.Value) > 20000000L)
                            changed.Add(new RRow { Path = rt + "\\" + kv.Key, Left = "[Changed]  " + kv.Key, Right = Fmt.Size(kv.Value.Key) + " → " + Fmt.Size(cur.Key) });
                    }
                    foreach (KeyValuePair<string, KeyValuePair<long, long>> kv in now)
                        if (!was.ContainsKey(kv.Key)) added.Add(new RRow { Path = rt + "\\" + kv.Key, Left = "[New]  " + kv.Key, Right = Fmt.Size(kv.Value.Key) });
                    List<RRow> all = new List<RRow>(); all.AddRange(gone); all.AddRange(changed); all.AddRange(added);
                    return new object[] { all, gone.Count, changed.Count, added.Count };
                }, delegate(object res)
                {
                    object[] r = (object[])res;
                    Report(h, "Changes since “" + s.Name + "”", "Compared with the snapshot of " + new DateTime(s.Ticks).ToString("yyyy-MM-dd HH:mm") + ":  " + r[1] + " removed,  " + r[2] + " changed,  " + r[3] + " new.", (List<RRow>)r[0], false);
                });
            };
            Button del = new Button(); del.Content = "Delete snapshot"; del.MinWidth = 120; del.Margin = new Thickness(8, 0, 0, 0);
            del.Click += delegate
            {
                ListBoxItem it = lb.SelectedItem as ListBoxItem; SnapInfo s = it == null ? null : it.Tag as SnapInfo;
                if (s == null) return;
                if (Ui.Confirm(d, "Delete snapshot", "Delete “" + s.Name + "”? Only the saved list is removed, never any of your files.", "Delete")) { try { File.Delete(s.File); } catch { } refill(); }
            };
            Button close = new Button(); close.Content = "Close"; close.MinWidth = 84; close.Margin = new Thickness(8, 0, 0, 0); close.Click += delegate { d.Close(); };
            bar.Children.Add(take); bar.Children.Add(cmp); bar.Children.Add(del); bar.Children.Add(close);
            d.Content = dp; d.Show();
        }
    }
}

namespace HyperPane
{
    sealed partial class MainWindow
    {
        string RealDir()
        {
            string d = ActivePane.CurrentDir;
            if (PathUtil.IsVirtual(d) || !Directory.Exists(d)) { Toast("Open a real folder first"); return null; }
            return d;
        }

        void CompareSelected()
        {
            List<FileItem> sel = ActivePane.SelectedItems.Where(delegate(FileItem f) { return !f.IsDir; }).ToList();
            string a = null, b = null;
            if (sel.Count == 2) { a = sel[0].FullPath; b = sel[1].FullPath; }
            else if (sel.Count == 1 && Current.Layout > 1)
            {
                FilePane o = OtherPane();
                if (o != null)
                {
                    List<FileItem> os = o.SelectedItems.Where(delegate(FileItem f) { return !f.IsDir; }).ToList();
                    if (os.Count == 1) { a = sel[0].FullPath; b = os[0].FullPath; }
                }
            }
            if (a == null) { Toast("Select two files (or one file in each of two panes)"); return; }
            Lifesavers.Compare(this, a, b);
        }
    }
}
