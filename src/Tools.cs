// HyperPane - Designed by Nadhim Al.riyami
// Power tools: bulk rename, checksums, duplicate finder, folder sync / diff, image / video / audio converter.
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Markup;
using System.Windows.Media.Imaging;

namespace HyperPane
{
    class RowBase : INotifyPropertyChanged
    {
        public event PropertyChangedEventHandler PropertyChanged;
        protected void Raise(string p) { PropertyChangedEventHandler h = PropertyChanged; if (h != null) h(this, new PropertyChangedEventArgs(p)); }
        public double RowOpacity { get { return 1.0; } }
    }

    static class Tools
    {
        static GridViewColumn Col(string header, string binding, double width)
        {
            GridViewColumn c = new GridViewColumn(); c.Header = header; c.Width = width;
            c.DisplayMemberBinding = new Binding(binding);
            return c;
        }
        static GridViewColumn CheckCol()
        {
            GridViewColumn c = new GridViewColumn(); c.Header = ""; c.Width = 34;
            c.CellTemplate = (DataTemplate)XamlReader.Parse("<DataTemplate xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation'><CheckBox IsChecked='{Binding Checked, Mode=TwoWay}' Margin='4,0,0,0'/></DataTemplate>");
            return c;
        }
        static ListView MakeList(params GridViewColumn[] cols)
        {
            ListView lv = new ListView(); GridView gv = new GridView();
            foreach (GridViewColumn c in cols) gv.Columns.Add(c);
            lv.View = gv; lv.Margin = new Thickness(0, 10, 0, 10);
            lv.BorderThickness = new Thickness(1); lv.SetResourceReference(Control.BorderBrushProperty, "Border");
            lv.SetResourceReference(Control.BackgroundProperty, "Input");
            return lv;
        }
        static StackPanel Field(string label, FrameworkElement control, double width)
        {
            StackPanel sp = new StackPanel(); sp.Margin = new Thickness(0, 0, 12, 0);
            TextBlock t = Ui.Label(label, true); t.FontSize = 11; t.Margin = new Thickness(0, 0, 0, 3);
            sp.Children.Add(t); if (width > 0) control.Width = width; sp.Children.Add(control);
            return sp;
        }
        static Button Btn(string text, bool accent, Action click)
        {
            Button b = new Button(); b.Content = text; b.Margin = new Thickness(8, 0, 0, 0); b.MinWidth = 90;
            if (accent) b.Style = Ui.St("AccentBtn");
            b.Click += delegate { click(); };
            return b;
        }

        // ================================================================== batch rename (see Rename.cs)
        public static void BulkRename(MainWindow owner, List<FileItem> items)
        {
            // number files in the order they are shown, not the order they were clicked
            FilePane p = owner.ActivePane;
            if (p != null)
            {
                HashSet<string> sel = new HashSet<string>(items.Select(delegate(FileItem f) { return f.FullPath; }), StringComparer.OrdinalIgnoreCase);
                List<FileItem> ordered = (p.Miller ? p.MillerItems : new List<FileItem>(p.VisibleItems)).Where(delegate(FileItem f) { return sel.Contains(f.FullPath); }).ToList();
                if (ordered.Count == items.Count) items = ordered;
            }
            RenameDialog.Show(owner, items);
        }

        // ================================================================== checksums
        sealed class HashRow : RowBase
        {
            public string Path;
            string md5 = "…", sha = "…", match = "";
            public string Name { get; set; }
            public string MD5 { get { return md5; } set { md5 = value; Raise("MD5"); } }
            public string SHA256 { get { return sha; } set { sha = value; Raise("SHA256"); } }
            public string Match { get { return match; } set { match = value; Raise("Match"); } }
        }

        static string Hex(byte[] b) { StringBuilder sb = new StringBuilder(b.Length * 2); foreach (byte x in b) sb.Append(x.ToString("x2")); return sb.ToString(); }

        public static void Checksums(MainWindow owner, List<FileItem> files)
        {
            if (files.Count == 0) { owner.Toast("Select one or more files first"); return; }
            Window d = Ui.Dialog(owner, "Checksums — MD5 / SHA-256", 980, 480);
            DockPanel root = new DockPanel(); root.Margin = new Thickness(16);
            TextBox expect = new TextBox();
            StackPanel top = Field("Paste an expected hash to verify (MD5 or SHA-256)", expect, 0);
            top.Margin = new Thickness(0);
            DockPanel.SetDock(top, Dock.Top); root.Children.Add(top);
            StackPanel bp = new StackPanel(); bp.Orientation = Orientation.Horizontal; bp.HorizontalAlignment = HorizontalAlignment.Right;
            DockPanel.SetDock(bp, Dock.Bottom); root.Children.Add(bp);
            ListView lv = MakeList(Col("File", "Name", 250), Col("MD5", "MD5", 240), Col("SHA-256", "SHA256", 360), Col("Verify", "Match", 80));
            root.Children.Add(lv);
            List<HashRow> rows = files.Select(delegate(FileItem f) { HashRow r = new HashRow(); r.Path = f.FullPath; r.Name = f.Name; return r; }).ToList();
            lv.ItemsSource = rows;
            CancellationTokenSource cts = new CancellationTokenSource();
            Action verify = delegate
            {
                string e = expect.Text.Trim().ToLowerInvariant().Replace(" ", "");
                foreach (HashRow r in rows) r.Match = e.Length == 0 || r.MD5 == "…" ? "" : (r.MD5 == e || r.SHA256 == e ? "✓ match" : "✗");
            };
            expect.TextChanged += delegate { verify(); };
            Task.Factory.StartNew(delegate
            {
                foreach (HashRow r in rows)
                {
                    if (cts.IsCancellationRequested) return;
                    string m, s;
                    try
                    {
                        using (FileStream fs = new FileStream(r.Path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite, 1 << 20))
                        using (MD5 md5 = MD5.Create()) using (SHA256 sha = SHA256.Create())
                        {
                            byte[] buf = new byte[1 << 20]; int n;
                            while ((n = fs.Read(buf, 0, buf.Length)) > 0)
                            {
                                if (cts.IsCancellationRequested) return;
                                md5.TransformBlock(buf, 0, n, null, 0); sha.TransformBlock(buf, 0, n, null, 0);
                            }
                            md5.TransformFinalBlock(buf, 0, 0); sha.TransformFinalBlock(buf, 0, 0);
                            m = Hex(md5.Hash); s = Hex(sha.Hash);
                        }
                    }
                    catch (Exception ex) { m = "error"; s = ex.Message; }
                    HashRow row = r; string mm = m, ss = s;
                    d.Dispatcher.BeginInvoke(new Action(delegate { row.MD5 = mm; row.SHA256 = ss; verify(); }));
                }
            }, cts.Token, TaskCreationOptions.LongRunning, TaskScheduler.Default);
            bp.Children.Add(Btn("Copy all", true, delegate
            {
                StringBuilder sb = new StringBuilder();
                foreach (HashRow r in rows) sb.AppendLine(r.Name + "\r\n  MD5     " + r.MD5 + "\r\n  SHA-256 " + r.SHA256);
                try { Clipboard.SetText(sb.ToString()); owner.Toast("Checksums copied"); } catch { }
            }));
            bp.Children.Add(Btn("Close", false, delegate { d.Close(); }));
            d.Closed += delegate { cts.Cancel(); };
            d.Content = root;
            d.ShowDialog();
        }

        // ================================================================== duplicate finder
        sealed class DupRow : RowBase
        {
            bool chk;
            public string Path; public long Bytes;
            public bool Checked { get { return chk; } set { chk = value; Raise("Checked"); } }
            public string Group { get; set; } public string Name { get; set; } public string Folder { get; set; } public string Size { get; set; } public string Modified { get; set; }
        }

        static string HashFile(string path, long maxBytes, CancellationToken ct)
        {
            using (FileStream fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite, 1 << 18))
            using (SHA256 sha = SHA256.Create())
            {
                byte[] buf = new byte[1 << 18]; long left = maxBytes; int n;
                while (left > 0 && (n = fs.Read(buf, 0, (int)Math.Min(buf.Length, left))) > 0)
                {
                    if (ct.IsCancellationRequested) return null;
                    sha.TransformBlock(buf, 0, n, null, 0); left -= n;
                }
                sha.TransformFinalBlock(buf, 0, 0);
                return Hex(sha.Hash);
            }
        }

        public static void Duplicates(MainWindow owner, string dir)
        {
            Window d = Ui.Dialog(owner, "Duplicate Finder — " + dir, 980, 620);
            DockPanel root = new DockPanel(); root.Margin = new Thickness(16);
            TextBlock status = Ui.Label("Scanning…", true);
            DockPanel.SetDock(status, Dock.Top); root.Children.Add(status);
            StackPanel bp = new StackPanel(); bp.Orientation = Orientation.Horizontal; bp.HorizontalAlignment = HorizontalAlignment.Right;
            DockPanel.SetDock(bp, Dock.Bottom); root.Children.Add(bp);
            ListView lv = MakeList(CheckCol(), Col("Set", "Group", 46), Col("Name", "Name", 250), Col("Folder", "Folder", 380), Col("Size", "Size", 90), Col("Modified", "Modified", 130));
            root.Children.Add(lv);
            List<DupRow> rows = new List<DupRow>();
            CancellationTokenSource cts = new CancellationTokenSource();
            CancellationToken ct = cts.Token;
            bool hidden = S.ShowHidden;

            Task.Factory.StartNew(delegate
            {
                try
                {
                    List<FileItem> all = Lister.ListFlat(dir, hidden, ct, delegate(int n) { d.Dispatcher.BeginInvoke(new Action(delegate { status.Text = "Listing files… " + n.ToString("N0"); })); });
                    List<List<FileItem>> bySize = all.Where(delegate(FileItem f) { return f.Size > 0; }).GroupBy(delegate(FileItem f) { return f.Size; })
                        .Where(delegate(IGrouping<long, FileItem> g) { return g.Count() > 1; }).Select(delegate(IGrouping<long, FileItem> g) { return g.ToList(); }).ToList();
                    int candidates = bySize.Sum(delegate(List<FileItem> g) { return g.Count; }), done = 0, groupNo = 0; long wasted = 0;
                    List<DupRow> found = new List<DupRow>();
                    foreach (List<FileItem> g in bySize.OrderByDescending(delegate(List<FileItem> x) { return x[0].Size; }))
                    {
                        if (ct.IsCancellationRequested) return;
                        Dictionary<string, List<FileItem>> quick = new Dictionary<string, List<FileItem>>();
                        foreach (FileItem f in g)
                        {
                            if (ct.IsCancellationRequested) return;
                            string hsh = null;
                            try { hsh = HashFile(f.FullPath, 64 * 1024, ct); } catch { }
                            done++;
                            if (hsh == null) continue;
                            List<FileItem> l; if (!quick.TryGetValue(hsh, out l)) { l = new List<FileItem>(); quick[hsh] = l; }
                            l.Add(f);
                        }
                        foreach (List<FileItem> q in quick.Values)
                        {
                            if (q.Count < 2) continue;
                            Dictionary<string, List<FileItem>> full = new Dictionary<string, List<FileItem>>();
                            if (q[0].Size <= 64 * 1024) full["same"] = q;
                            else foreach (FileItem f in q)
                            {
                                if (ct.IsCancellationRequested) return;
                                string hsh = null;
                                try { hsh = HashFile(f.FullPath, long.MaxValue, ct); } catch { }
                                if (hsh == null) continue;
                                List<FileItem> l; if (!full.TryGetValue(hsh, out l)) { l = new List<FileItem>(); full[hsh] = l; }
                                l.Add(f);
                            }
                            foreach (List<FileItem> set in full.Values)
                            {
                                if (set.Count < 2) continue;
                                groupNo++; wasted += set[0].Size * (set.Count - 1);
                                List<FileItem> ordered = set.OrderBy(delegate(FileItem f) { return f.Mtime; }).ToList();
                                for (int i = 0; i < ordered.Count; i++)
                                {
                                    FileItem f = ordered[i];
                                    DupRow r = new DupRow();
                                    r.Path = f.FullPath; r.Bytes = f.Size; r.Group = groupNo.ToString(); r.Name = f.Name; r.Folder = Path.GetDirectoryName(f.FullPath);
                                    r.Size = Fmt.Size(f.Size); r.Modified = f.ModifiedText; r.Checked = i > 0;   // keep the oldest copy
                                    found.Add(r);
                                }
                            }
                        }
                        int dn = done;
                        d.Dispatcher.BeginInvoke(new Action(delegate { status.Text = "Comparing content… " + dn.ToString("N0") + " / " + candidates.ToString("N0") + " candidate files"; }));
                    }
                    int gn = groupNo; long w = wasted;
                    d.Dispatcher.BeginInvoke(new Action(delegate
                    {
                        rows.AddRange(found); lv.ItemsSource = rows;
                        status.Text = gn == 0 ? "No duplicates found in " + all.Count.ToString("N0") + " files." : gn.ToString("N0") + " duplicate sets in " + all.Count.ToString("N0") + " files  •  " + Fmt.Size(w) + " reclaimable. The oldest copy of each set is kept unchecked.";
                    }));
                }
                catch (Exception ex) { d.Dispatcher.BeginInvoke(new Action(delegate { status.Text = "Scan failed: " + ex.Message; })); }
            }, ct, TaskCreationOptions.LongRunning, TaskScheduler.Default);

            bp.Children.Add(Btn("Uncheck all", false, delegate { foreach (DupRow r in rows) r.Checked = false; }));
            bp.Children.Add(Btn("Delete checked", true, delegate
            {
                List<DupRow> del = rows.Where(delegate(DupRow r) { return r.Checked; }).ToList();
                if (del.Count == 0) return;
                bool recycle = S.B("ops.recycle", true);
                long bytes = del.Sum(delegate(DupRow r) { return r.Bytes; });
                if (!Ui.Confirm(d, "Delete duplicates", (recycle ? "Move " : "Permanently delete ") + del.Count.ToString("N0") + " duplicate files (" + Fmt.Size(bytes) + ")" + (recycle ? " to the Recycle Bin?" : "?\n\nThis cannot be undone."), "Delete")) return;
                string[] paths = del.Select(delegate(DupRow r) { return r.Path; }).ToArray();
                int fail = 0;
                foreach (string lp in paths) Log.Op(recycle ? "RECYCLE (duplicates)" : "DELETE (duplicates)", lp, null);
                if (recycle) { if (!Native.Recycle(paths)) fail = 1; }
                else foreach (string p in paths) { try { File.Delete(p); } catch { fail++; } }
                foreach (DupRow r in del) if (!File.Exists(r.Path)) rows.Remove(r);
                lv.ItemsSource = null; lv.ItemsSource = rows;
                status.Text = (del.Count - fail).ToString("N0") + " files removed" + (fail > 0 ? ", some could not be deleted" : "") + ".";
                FilePane ap = owner.ActivePane; if (ap != null) ap.Refresh();
            }));
            bp.Children.Add(Btn("Close", false, delegate { d.Close(); }));
            d.Closed += delegate { cts.Cancel(); };
            d.Content = root;
            d.ShowDialog();
        }

        // ================================================================== folder sync / diff
        sealed class DiffRow : RowBase
        {
            bool chk;
            public string Rel { get; set; } public string State { get; set; } public string Left { get; set; } public string Right { get; set; }
            public bool Checked { get { return chk; } set { chk = value; Raise("Checked"); } }
            public bool HasLeft, HasRight;
            public string Sub, LRoot, RRoot;   // real relative path and the folder pair it belongs to
        }

        static string Browse(string start)
        {
            try
            {
                using (System.Windows.Forms.FolderBrowserDialog f = new System.Windows.Forms.FolderBrowserDialog())
                {
                    if (!string.IsNullOrEmpty(start) && Directory.Exists(start)) f.SelectedPath = start;
                    return f.ShowDialog() == System.Windows.Forms.DialogResult.OK ? f.SelectedPath : null;
                }
            }
            catch { return null; }
        }

        public static void SyncDiff(MainWindow owner, string left, string right)
        {
            Window d = Ui.Dialog(owner, "Folder Sync / Diff", 1040, 660);
            DockPanel root = new DockPanel(); root.Margin = new Thickness(16);
            Grid top = new Grid();
            top.ColumnDefinitions.Add(new ColumnDefinition()); ColumnDefinition ca = new ColumnDefinition(); ca.Width = GridLength.Auto; top.ColumnDefinitions.Add(ca);
            top.ColumnDefinitions.Add(new ColumnDefinition()); ColumnDefinition cb = new ColumnDefinition(); cb.Width = GridLength.Auto; top.ColumnDefinitions.Add(cb);
            ColumnDefinition cc = new ColumnDefinition(); cc.Width = GridLength.Auto; top.ColumnDefinitions.Add(cc);
            bool autoCompare = left.Length > 0 && right.Length > 0;
            if (left.Length == 0) left = S.Get("sync.lastLeft", "");
            if (right.Length == 0) right = S.Get("sync.lastRight", "");
            TextBox lb = new TextBox(), rb = new TextBox(); lb.Text = left; rb.Text = right;
            Button bl = Ui.ToolBtn(G.Folder, null, "Browse left folder", delegate { string p = Browse(lb.Text); if (p != null) lb.Text = p; });
            Button br = Ui.ToolBtn(G.Folder, null, "Browse right folder", delegate { string p = Browse(rb.Text); if (p != null) rb.Text = p; });
            bl.Margin = new Thickness(2, 0, 10, 0); br.Margin = new Thickness(2, 0, 10, 0);
            Button cmp = new Button(); cmp.Content = "Compare"; cmp.Style = Ui.St("AccentBtn"); cmp.Width = 92;
            Grid.SetColumn(bl, 1); Grid.SetColumn(rb, 2); Grid.SetColumn(br, 3); Grid.SetColumn(cmp, 4);
            top.Children.Add(lb); top.Children.Add(bl); top.Children.Add(rb); top.Children.Add(br); top.Children.Add(cmp);
            DockPanel.SetDock(top, Dock.Top); root.Children.Add(top);

            // more folder pairs, compared and synced in the same run (like the rows in FreeFileSync)
            StackPanel extra = new StackPanel();
            DockPanel.SetDock(extra, Dock.Top); root.Children.Add(extra);
            List<TextBox[]> more = new List<TextBox[]>();
            Action<string, string> addPair = delegate(string xl0, string xr0)
            {
                Grid xg = new Grid(); xg.Margin = new Thickness(0, 6, 0, 0);
                xg.ColumnDefinitions.Add(new ColumnDefinition()); ColumnDefinition xa = new ColumnDefinition(); xa.Width = GridLength.Auto; xg.ColumnDefinitions.Add(xa);
                xg.ColumnDefinitions.Add(new ColumnDefinition()); ColumnDefinition xb = new ColumnDefinition(); xb.Width = GridLength.Auto; xg.ColumnDefinitions.Add(xb);
                ColumnDefinition xc = new ColumnDefinition(); xc.Width = new GridLength(92); xg.ColumnDefinitions.Add(xc);
                TextBox xl = new TextBox(), xr = new TextBox(); xl.Text = xl0; xr.Text = xr0;
                Button xbl = Ui.ToolBtn(G.Folder, null, "Browse left folder", delegate { string xp = Browse(xl.Text); if (xp != null) xl.Text = xp; });
                Button xbr = Ui.ToolBtn(G.Folder, null, "Browse right folder", delegate { string xq = Browse(xr.Text); if (xq != null) xr.Text = xq; });
                xbl.Margin = new Thickness(2, 0, 10, 0); xbr.Margin = new Thickness(2, 0, 10, 0);
                TextBox[] xpair = new TextBox[] { xl, xr };
                Button xdel = Ui.ToolBtn(G.Close, "Remove", "Remove this folder pair", delegate { extra.Children.Remove(xg); more.Remove(xpair); });
                xdel.HorizontalAlignment = HorizontalAlignment.Left;
                Grid.SetColumn(xbl, 1); Grid.SetColumn(xr, 2); Grid.SetColumn(xbr, 3); Grid.SetColumn(xdel, 4);
                xg.Children.Add(xl); xg.Children.Add(xbl); xg.Children.Add(xr); xg.Children.Add(xbr); xg.Children.Add(xdel);
                more.Add(xpair); extra.Children.Add(xg);
            };
            Func<List<KeyValuePair<string, string>>> allPairs = delegate
            {
                List<KeyValuePair<string, string>> ap = new List<KeyValuePair<string, string>>();
                if (lb.Text.Trim().Length > 0 || rb.Text.Trim().Length > 0) ap.Add(new KeyValuePair<string, string>(PathUtil.Norm(lb.Text), PathUtil.Norm(rb.Text)));
                foreach (TextBox[] tb in more)
                    if (tb[0].Text.Trim().Length > 0 || tb[1].Text.Trim().Length > 0) ap.Add(new KeyValuePair<string, string>(PathUtil.Norm(tb[0].Text), PathUtil.Norm(tb[1].Text)));
                return ap;
            };
            Button addBtn = Ui.ToolBtn(G.Add, "Add folder pair", "Add another left / right pair. All pairs are compared and synced together.", delegate { addPair("", ""); });
            addBtn.Margin = new Thickness(0, 0, 8, 0);

            // saved sync profiles: folder pair + which rows get checked after a compare
            string[] presetNames = { "Update the RIGHT side  (left \u2192 right: new and changed files)", "Update the LEFT side  (right \u2192 left: new and changed files)", "Tick every difference  (direction is asked when you synchronize)", "Tick nothing  (I tick the rows myself)" };
            StackPanel prof = new StackPanel(); prof.Orientation = Orientation.Horizontal; prof.Margin = new Thickness(0, 8, 0, 0);
            ComboBox profBox = new ComboBox(); profBox.Width = 220;
            ComboBox autoBox = new ComboBox(); autoBox.Width = 300; autoBox.Margin = new Thickness(8, 0, 0, 0);
            foreach (string pn in presetNames) autoBox.Items.Add(pn);
            autoBox.SelectedIndex = Math.Max(0, Math.Min(presetNames.Length - 1, S.I("sync.lastPreset", 0)));
            autoBox.ToolTip = "Which rows are ticked automatically after Compare. Saved with the profile.";
            Func<Dictionary<string, object>> profiles = delegate { return Json.Obj(Json.Parse(S.Get("sync.profiles", ""))) ?? new Dictionary<string, object>(); };
            Action fillProfiles = delegate
            {
                profBox.Items.Clear(); profBox.Items.Add("(saved sync profiles)");
                foreach (string k in profiles().Keys.OrderBy(delegate(string x) { return x; })) profBox.Items.Add(k);
                profBox.SelectedIndex = 0;
            };
            prof.Children.Add(addBtn); prof.Children.Add(profBox); prof.Children.Add(autoBox);
            Button saveProf = Ui.ToolBtn(G.Save, "Save profile", "Save these two folders and the selection rule under a name", null);
            Button delProf = Ui.ToolBtn(G.Delete, null, "Delete the selected profile", null);
            saveProf.Margin = new Thickness(6, 0, 0, 0);
            prof.Children.Add(saveProf); prof.Children.Add(delProf);
            DockPanel.SetDock(prof, Dock.Top); root.Children.Add(prof);
            TextBlock status = Ui.Label("Pick two folders and press Compare. Use Add folder pair to sync several pairs in one run. Identical files are not listed.", true); status.Margin = new Thickness(0, 8, 0, 0);
            DockPanel.SetDock(status, Dock.Top); root.Children.Add(status);
            StackPanel bp = new StackPanel(); bp.Orientation = Orientation.Horizontal; bp.HorizontalAlignment = HorizontalAlignment.Right;
            DockPanel.SetDock(bp, Dock.Bottom); root.Children.Add(bp);
            ListView lv = MakeList(CheckCol(), Col("Relative path", "Rel", 420), Col("Difference", "State", 130), Col("Left", "Left", 190), Col("Right", "Right", 190));
            root.Children.Add(lv);
            List<DiffRow> rows = new List<DiffRow>();
            CancellationTokenSource cts = new CancellationTokenSource();

            Button syncBtn = null;   // stays grey until a compare has found something to copy
            cmp.Click += delegate
            {
                // Different folder names usually mean the right side is a place to PUT the folder (Desktop, a drive),
                // not its twin. Never pour the contents loose into it without asking.
                List<TextBox[]> boxes = new List<TextBox[]>(); boxes.Add(new TextBox[] { lb, rb }); boxes.AddRange(more);
                foreach (TextBox[] bx in boxes)
                {
                    string sideL = PathUtil.Norm(bx[0].Text), sideR = PathUtil.Norm(bx[1].Text);
                    if (sideL.Trim().Length < 3 || sideR.Trim().Length < 3 || !Directory.Exists(sideL)) continue;
                    string nameL = PathUtil.NameOf(sideL), nameR = PathUtil.NameOf(sideR);
                    if (nameL.Length == 0 || string.Equals(nameL, nameR, StringComparison.OrdinalIgnoreCase)) continue;
                    string into = PathUtil.Combine(sideR, nameL);
                    string useInto = "Use  " + into;
                    string pick = Ui.Choose(d, "Where should the files go?", "Left folder:   " + sideL + "\nRight folder:  " + sideR + "\n\nThese two folders have different names. Usually that means the right one is where a \u201C" + nameL + "\u201D folder should be put, not where its contents should be poured in loose.\n\nRecommended: use  " + into + "  (it is created if it does not exist).", useInto, "Mix the contents loose into  " + nameR, "Cancel");
                    if (pick != useInto && (pick == null || !pick.StartsWith("Mix "))) return;
                    if (pick == useInto) bx[1].Text = into;
                }
                List<KeyValuePair<string, string>> ps = allPairs();
                if (ps.Count == 0) { status.Text = "Fill in both folders."; return; }
                foreach (KeyValuePair<string, string> pc in ps)
                {
                    if (pc.Key.Trim().Length < 3 || pc.Value.Trim().Length < 3) { status.Text = "Fill in both folders of every pair."; return; }
                    // one side may not exist yet: it counts as empty and is created when you synchronize
                    if (!Directory.Exists(pc.Key) && !Directory.Exists(pc.Value)) { status.Text = "Neither folder exists:  " + pc.Key + "   |   " + pc.Value; return; }
                    if (string.Equals(pc.Key, pc.Value, StringComparison.OrdinalIgnoreCase)) { status.Text = "Left and right are the same folder:  " + pc.Key; return; }
                }
                status.Text = "Comparing\u2026"; cmp.IsEnabled = false;
                CancellationToken ct = cts.Token;
                Task.Factory.StartNew(delegate
                {
                    List<DiffRow> res = new List<DiffRow>(); int same = 0;
                    try
                    {
                        for (int pi = 0; pi < ps.Count; pi++)
                        {
                            string L = ps[pi].Key, R = ps[pi].Value;
                            string mark = ps.Count > 1 ? "[" + (pi + 1) + "]  " : "";   // which pair a row belongs to
                            Dictionary<string, FileItem> lm = new Dictionary<string, FileItem>(StringComparer.OrdinalIgnoreCase), rm = new Dictionary<string, FileItem>(StringComparer.OrdinalIgnoreCase);
                            int lp = L.TrimEnd('\\').Length + 1, rp = R.TrimEnd('\\').Length + 1;
                            if (Directory.Exists(L)) foreach (FileItem f in Lister.ListFlat(L, true, ct, null)) lm[f.FullPath.Substring(lp)] = f;
                            if (Directory.Exists(R)) foreach (FileItem f in Lister.ListFlat(R, true, ct, null)) rm[f.FullPath.Substring(rp)] = f;
                            foreach (KeyValuePair<string, FileItem> kv in lm)
                            {
                                FileItem o; DiffRow r = new DiffRow(); r.Sub = kv.Key; r.Rel = mark + kv.Key; r.LRoot = L; r.RRoot = R; r.HasLeft = true;
                                r.Left = Fmt.Size(kv.Value.Size) + "  " + kv.Value.ModifiedText;
                                if (!rm.TryGetValue(kv.Key, out o)) { r.State = "Only in left"; r.Right = "\u2014"; r.Checked = true; res.Add(r); continue; }
                                r.HasRight = true; r.Right = Fmt.Size(o.Size) + "  " + o.ModifiedText;
                                long dt = (kv.Value.Mtime - o.Mtime) / 10000000L;
                                if (Math.Abs(dt) <= 2 && kv.Value.Size == o.Size) { same++; continue; }
                                r.State = dt > 2 ? "Left is newer" : dt < -2 ? "Right is newer" : "Different size";
                                res.Add(r);
                            }
                            foreach (KeyValuePair<string, FileItem> kv in rm)
                            {
                                if (lm.ContainsKey(kv.Key)) continue;
                                DiffRow r = new DiffRow(); r.Sub = kv.Key; r.Rel = mark + kv.Key; r.LRoot = L; r.RRoot = R; r.HasRight = true; r.State = "Only in right"; r.Left = "\u2014";
                                r.Right = Fmt.Size(kv.Value.Size) + "  " + kv.Value.ModifiedText;
                                res.Add(r);
                            }
                        }
                        res.Sort(delegate(DiffRow a, DiffRow b) { return Native.StrCmpLogicalW(a.Rel, b.Rel); });
                    }
                    catch (Exception ex) { d.Dispatcher.BeginInvoke(new Action(delegate { status.Text = "Compare failed: " + ex.Message; cmp.IsEnabled = true; })); return; }
                    d.Dispatcher.BeginInvoke(new Action(delegate
                    {
                        rows.Clear(); rows.AddRange(res);
                        int rule = autoBox.SelectedIndex;
                        foreach (DiffRow r in rows)
                            r.Checked = rule == 0 ? (r.State == "Only in left" || r.State == "Left is newer") : rule == 1 ? (r.State == "Only in right" || r.State == "Right is newer") : rule == 2;
                        lv.ItemsSource = null; lv.ItemsSource = rows; cmp.IsEnabled = true;
                        if (syncBtn != null) { syncBtn.IsEnabled = rows.Count > 0; syncBtn.Opacity = rows.Count > 0 ? 1.0 : 0.4; }
                        status.Text = res.Count.ToString("N0") + " differences, " + same.ToString("N0") + " identical files" + (ps.Count > 1 ? " in " + ps.Count + " folder pairs ([1], [2]\u2026 = pair, top to bottom)" : "") + ". Ticked rows are copied when you press Synchronize." + (ps.Any(delegate(KeyValuePair<string, string> pm) { return !Directory.Exists(pm.Key) || !Directory.Exists(pm.Value); }) ? "  A folder that does not exist yet is created at that point." : "");
                    }));
                }, ct, TaskCreationOptions.LongRunning, TaskScheduler.Default);
            };

            autoBox.SelectionChanged += delegate
            {
                S.Set("sync.lastPreset", autoBox.SelectedIndex);
                int rule = autoBox.SelectedIndex;
                foreach (DiffRow r in rows)
                    r.Checked = rule == 0 ? (r.State == "Only in left" || r.State == "Left is newer") : rule == 1 ? (r.State == "Only in right" || r.State == "Right is newer") : rule == 2;
            };
            profBox.SelectionChanged += delegate
            {
                if (profBox.SelectedIndex <= 0) return;
                object o; if (!profiles().TryGetValue((string)profBox.SelectedItem, out o)) return;
                Dictionary<string, object> pd = Json.Obj(o);
                lb.Text = Json.Str(pd, "left", ""); rb.Text = Json.Str(pd, "right", "");
                extra.Children.Clear(); more.Clear();
                List<object> ml = Json.List(pd, "more");
                for (int mi = 0; mi + 1 < ml.Count; mi += 2) addPair(Convert.ToString(ml[mi]), Convert.ToString(ml[mi + 1]));
                autoBox.SelectedIndex = Math.Max(0, Math.Min(presetNames.Length - 1, Json.Int(pd, "rule", 0)));
                cmp.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
            };
            saveProf.Click += delegate
            {
                if (lb.Text.Trim().Length == 0 || rb.Text.Trim().Length == 0) { status.Text = "Fill in both folders before saving a profile."; return; }
                string n = Ui.Prompt(d, "Save sync profile", "Profile name", profBox.SelectedIndex > 0 ? (string)profBox.SelectedItem : PathUtil.NameOf(PathUtil.Norm(lb.Text)) + " \u2192 " + PathUtil.NameOf(PathUtil.Norm(rb.Text)));
                if (string.IsNullOrWhiteSpace(n)) return;
                Dictionary<string, object> all = profiles();
                Dictionary<string, object> pd = new Dictionary<string, object>(); pd["left"] = lb.Text.Trim(); pd["right"] = rb.Text.Trim(); pd["rule"] = autoBox.SelectedIndex;
                List<object> sm = new List<object>();
                foreach (TextBox[] tb in more) if (tb[0].Text.Trim().Length > 0 && tb[1].Text.Trim().Length > 0) { sm.Add(tb[0].Text.Trim()); sm.Add(tb[1].Text.Trim()); }
                if (sm.Count > 0) pd["more"] = sm;
                all[n.Trim()] = pd; S.Set("sync.profiles", Json.Write(all));
                fillProfiles(); status.Text = "Profile \u201C" + n.Trim() + "\u201D saved.";
            };
            delProf.Click += delegate
            {
                if (profBox.SelectedIndex <= 0) return;
                Dictionary<string, object> all = profiles(); all.Remove((string)profBox.SelectedItem); S.Set("sync.profiles", Json.Write(all)); fillProfiles();
            };
            fillProfiles();

            Action<bool> copy = delegate(bool toRight)
            {
                List<KeyValuePair<string, string>> ps = allPairs();
                TransferJob j = new TransferJob(); j.Kind = "pairs"; j.Conflict = "Overwrite"; j.Dest = ps.Count == 0 ? "" : (toRight ? ps[0].Value : ps[0].Key);
                j.Pairs = new List<KeyValuePair<string, string>>();
                foreach (DiffRow r in rows)
                {
                    if (!r.Checked || r.Sub == null) continue;
                    if (toRight && r.HasLeft) j.Pairs.Add(new KeyValuePair<string, string>(PathUtil.Combine(r.LRoot, r.Sub), PathUtil.Combine(r.RRoot, r.Sub)));
                    else if (!toRight && r.HasRight) j.Pairs.Add(new KeyValuePair<string, string>(PathUtil.Combine(r.RRoot, r.Sub), PathUtil.Combine(r.LRoot, r.Sub)));
                }
                if (j.Pairs.Count == 0) { status.Text = "Nothing ticked that exists on the source side."; return; }
                // say exactly what is about to happen and wait for a yes
                int fresh = 0, replaced = 0, downgrade = 0;
                foreach (DiffRow r in rows)
                {
                    if (!r.Checked || r.Sub == null || !(toRight ? r.HasLeft : r.HasRight)) continue;
                    if (toRight ? r.HasRight : r.HasLeft) replaced++; else fresh++;
                    if (r.State == (toRight ? "Right is newer" : "Left is newer")) downgrade++;
                }
                string srcSide = toRight ? "LEFT" : "RIGHT", dstSide = toRight ? "RIGHT" : "LEFT";
                string msg = "Copy " + j.Pairs.Count.ToString("N0") + " files from the " + srcSide + " side to the " + dstSide + " side" + (ps.Count > 1 ? " (" + ps.Count + " folder pairs)" : "") + ":\n\n"
                    + "\u2022  " + fresh.ToString("N0") + " new files are added on the " + dstSide + " side\n"
                    + "\u2022  " + replaced.ToString("N0") + " existing files on the " + dstSide + " side are REPLACED\n"
                    + (downgrade > 0 ? "\n\u26A0  WARNING: " + downgrade.ToString("N0") + " of those are NEWER on the " + dstSide + " side and would be replaced by older versions. Untick the \u201C" + (toRight ? "Right is newer" : "Left is newer") + "\u201D rows if that is not what you want.\n" : "")
                    + string.Join("", ps.Select(delegate(KeyValuePair<string, string> pm) { return toRight ? pm.Value : pm.Key; }).Where(delegate(string pf) { return !Directory.Exists(pf); }).Select(delegate(string pf) { return "\n\u2022  This folder does not exist yet and is created:  " + pf; }).ToArray())
                    + "\nNothing is deleted on either side. Replaced files cannot be brought back.";
                if (!Ui.Confirm(d, "Synchronize  " + srcSide + " \u2192 " + dstSide, msg, downgrade > 0 ? "Synchronize anyway" : "Synchronize")) return;
                Transfers.Enqueue(j);
                d.Close(); owner.ShowTransferUi();
                owner.Toast("Queued " + j.Pairs.Count.ToString("N0") + " files to sync");
            };
            TextBlock safe = Ui.Label("Only ticked rows are copied. Nothing is ever deleted. You confirm before anything starts.", true);
            safe.VerticalAlignment = VerticalAlignment.Center; safe.Margin = new Thickness(0, 0, 16, 0);
            bp.Children.Add(safe);
            bp.Children.Add(Btn("Tick all", false, delegate { foreach (DiffRow r in rows) r.Checked = true; }));
            bp.Children.Add(Btn("Tick none", false, delegate { foreach (DiffRow r in rows) r.Checked = false; }));
            syncBtn = Btn("Synchronize", true, delegate
            {
                if (rows.Count == 0) { status.Text = "Press Compare first."; return; }
                int rule = autoBox.SelectedIndex;
                if (rule == 0) { copy(true); return; }
                if (rule == 1) { copy(false); return; }
                string dir = Ui.Choose(d, "Synchronize", "Which side should receive the ticked files?", "Left \u2192 Right", "Right \u2192 Left", "Cancel");
                if (dir == "Left \u2192 Right") copy(true); else if (dir == "Right \u2192 Left") copy(false);
            });
            syncBtn.IsEnabled = false; syncBtn.Opacity = 0.4; syncBtn.ToolTip = "Press Compare first. Synchronize copies the ticked rows after you confirm.";
            ToolTipService.SetShowOnDisabled(syncBtn, true);
            bp.Children.Add(syncBtn);
            bp.Children.Add(Btn("Close", false, delegate { d.Close(); }));
            d.Closed += delegate { cts.Cancel(); };
            d.Content = root;
            if (autoCompare) d.Loaded += delegate { cmp.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent)); };
            d.ShowDialog();
        }

        // ================================================================== image converter
        static readonly HashSet<string> Decodable = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "png", "jpg", "jpeg", "jfif", "bmp", "gif", "tif", "tiff", "ico", "webp" };

        public static void ConvertImages(MainWindow owner, List<FileItem> files)
        {
            List<FileItem> imgs = files.Where(delegate(FileItem f) { return Decodable.Contains(f.Ext); }).ToList();
            if (imgs.Count == 0) { owner.Toast("Select PNG / JPG / BMP / GIF / TIFF / WebP images to convert"); return; }
            Window d = Ui.Dialog(owner, "Image Converter — " + imgs.Count.ToString("N0") + " images", 520, 10);
            d.SizeToContent = SizeToContent.Height; d.ResizeMode = ResizeMode.NoResize;
            StackPanel root = new StackPanel(); root.Margin = new Thickness(20);
            ComboBox fmt = new ComboBox(); foreach (string s in new string[] { "PNG", "JPG", "BMP", "TIFF", "GIF" }) fmt.Items.Add(s); fmt.SelectedIndex = 0;
            TextBox quality = new TextBox(); quality.Text = "90";
            TextBox scale = new TextBox(); scale.Text = "100";
            WrapPanel wp = new WrapPanel();
            wp.Children.Add(Field("Convert to", fmt, 110)); wp.Children.Add(Field("JPG quality (1-100)", quality, 110)); wp.Children.Add(Field("Resize %", scale, 80));
            root.Children.Add(wp);
            TextBlock note = Ui.Label("Converted copies are written next to the originals. Originals are never modified; existing names get “ (2)”.", true);
            note.TextWrapping = TextWrapping.Wrap; note.Margin = new Thickness(0, 14, 0, 12);
            root.Children.Add(note);
            ProgressBar bar = new ProgressBar(); bar.Maximum = imgs.Count; bar.Margin = new Thickness(0, 0, 0, 14);
            root.Children.Add(bar);
            StackPanel bp = new StackPanel(); bp.Orientation = Orientation.Horizontal; bp.HorizontalAlignment = HorizontalAlignment.Right;
            Button go = null;
            go = Btn("Convert", true, delegate
            {
                string f = (string)fmt.SelectedItem; int q, pct;
                if (!int.TryParse(quality.Text, out q)) q = 90; q = Math.Max(1, Math.Min(100, q));
                if (!int.TryParse(scale.Text, out pct)) pct = 100; pct = Math.Max(1, Math.Min(1000, pct));
                go.IsEnabled = false;
                Task.Factory.StartNew(delegate
                {
                    int ok = 0, fail = 0, i = 0; List<string> outNames = new List<string>();
                    foreach (FileItem img in imgs)
                    {
                        try
                        {
                            BitmapSource src;
                            using (FileStream fs = new FileStream(img.FullPath, FileMode.Open, FileAccess.Read, FileShare.Read))
                            {
                                BitmapDecoder dec = BitmapDecoder.Create(fs, BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad);
                                src = dec.Frames[0];
                            }
                            if (pct != 100) src = new TransformedBitmap(src, new System.Windows.Media.ScaleTransform(pct / 100.0, pct / 100.0));
                            BitmapEncoder enc;
                            if (f == "JPG") { JpegBitmapEncoder j = new JpegBitmapEncoder(); j.QualityLevel = q; enc = j; }
                            else if (f == "BMP") enc = new BmpBitmapEncoder();
                            else if (f == "TIFF") enc = new TiffBitmapEncoder();
                            else if (f == "GIF") enc = new GifBitmapEncoder();
                            else enc = new PngBitmapEncoder();
                            enc.Frames.Add(BitmapFrame.Create(src));
                            string target = PathUtil.Unique(Path.Combine(Path.GetDirectoryName(img.FullPath), Path.GetFileNameWithoutExtension(img.Name) + "." + f.ToLowerInvariant().Replace("tiff", "tif")));
                            using (FileStream outp = new FileStream(target, FileMode.Create)) enc.Save(outp);
                            ok++; outNames.Add(Path.GetFileName(target));
                        }
                        catch { fail++; }
                        int n = ++i;
                        d.Dispatcher.BeginInvoke(new Action(delegate { bar.Value = n; }));
                    }
                    d.Dispatcher.BeginInvoke(new Action(delegate
                    {
                        d.Close();
                        owner.Toast(ok.ToString("N0") + " converted" + (fail > 0 ? ", " + fail + " failed" : ""));
                        FilePane p = owner.ActivePane; if (p != null) { p.SelectNames(outNames); p.Refresh(); }
                    }));
                });
            });
            bp.Children.Add(go); bp.Children.Add(Btn("Cancel", false, delegate { d.Close(); }));
            root.Children.Add(bp);
            d.Content = root;
            d.ShowDialog();
        }
        // ================================================================== convert: one entry point for images, video and audio
        static readonly HashSet<string> VideoConv = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "mp4", "m4v", "mov", "wmv", "avi", "mkv", "webm", "mpg", "mpeg", "flv", "ts", "mts", "m2ts", "3gp", "ogv", "vob" };
        static readonly HashSet<string> AudioConv = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "mp3", "wav", "wma", "m4a", "aac", "flac", "ogg", "opus", "aiff", "aif", "ac3" };

        /// <summary>True for files the converter can read. Used to show Convert only where it applies.</summary>
        public static bool CanConvert(FileItem f)
        {
            if (f == null || f.IsDir || f.IsDrive) return false;
            string e = f.Ext;
            return Decodable.Contains(e) || VideoConv.Contains(e) || AudioConv.Contains(e);
        }

        public static void ConvertFiles(MainWindow owner, List<FileItem> files)
        {
            List<FileItem> imgs = files.Where(delegate(FileItem f) { return !f.IsDir && Decodable.Contains(f.Ext); }).ToList();
            List<FileItem> media = files.Where(delegate(FileItem f) { return !f.IsDir && (VideoConv.Contains(f.Ext) || AudioConv.Contains(f.Ext)); }).ToList();
            if (imgs.Count == 0 && media.Count == 0) { owner.Toast("Select images, videos or audio files to convert"); return; }
            if (imgs.Count > 0) ConvertImages(owner, imgs);
            if (media.Count > 0) ConvertMedia(owner, media);
        }

        static bool IsVideoTarget(string f) { return f.StartsWith("MP4") || f.StartsWith("MOV") || f.StartsWith("MKV") || f.StartsWith("WebM") || f.StartsWith("GIF"); }

        /// <summary>FFmpeg arguments (between input and output) and the output extension for a target format. q: 0 = high, 1 = medium, 2 = small file.</summary>
        static void MediaArgs(string f, int q, int maxH, out string ext, out string args)
        {
            string scale = maxH > 0 ? "-vf \"scale=-2:'min(trunc(ih/2)*2," + maxH + ")'\" " : "-vf \"scale=trunc(iw/2)*2:trunc(ih/2)*2\" ";
            string aac = "-c:a aac -b:a " + (q == 0 ? "192k" : q == 1 ? "160k" : "128k");
            if (f == "MP4 (H.264)" || f == "MOV (H.264)" || f == "MKV (H.264)")
            {
                ext = f.StartsWith("MP4") ? "mp4" : f.StartsWith("MOV") ? "mov" : "mkv";
                args = scale + "-c:v libx264 -preset medium -crf " + (q == 0 ? 18 : q == 1 ? 23 : 28) + " -pix_fmt yuv420p " + aac + (ext == "mkv" ? "" : " -movflags +faststart");
            }
            else if (f == "MP4 (H.265)")
            {
                ext = "mp4";
                args = scale + "-c:v libx265 -preset medium -crf " + (q == 0 ? 22 : q == 1 ? 26 : 30) + " -tag:v hvc1 -pix_fmt yuv420p " + aac + " -movflags +faststart";
            }
            else if (f == "WebM (VP9)")
            {
                ext = "webm";
                args = scale + "-c:v libvpx-vp9 -b:v 0 -crf " + (q == 0 ? 24 : q == 1 ? 32 : 40) + " -row-mt 1 -pix_fmt yuv420p -c:a libopus -b:a " + (q == 0 ? "160k" : q == 1 ? "128k" : "96k");
            }
            else if (f == "GIF (animated)")
            {
                ext = "gif";
                string sc = maxH > 0 ? "scale=-2:'min(ih," + maxH + ")'" : "scale='min(iw,640)':-2";
                args = "-an -vf \"fps=" + (q == 0 ? 20 : q == 1 ? 15 : 10) + "," + sc + ":flags=lanczos,split[s0][s1];[s0]palettegen[p];[s1][p]paletteuse\"";
            }
            else if (f == "MP3") { ext = "mp3"; args = "-vn -c:a libmp3lame -q:a " + (q == 0 ? 0 : q == 1 ? 2 : 5); }
            else if (f == "OGG") { ext = "ogg"; args = "-vn -c:a libvorbis -q:a " + (q == 0 ? 8 : q == 1 ? 5 : 3); }
            else if (f == "WAV") { ext = "wav"; args = "-vn -c:a pcm_s16le"; }
            else if (f == "FLAC") { ext = "flac"; args = "-vn -c:a flac"; }
            else { ext = "m4a"; args = "-vn -c:a aac -b:a " + (q == 0 ? "256k" : q == 1 ? "192k" : "128k"); }
        }

        static double FfSeconds(Match m)
        {
            System.Globalization.CultureInfo inv = System.Globalization.CultureInfo.InvariantCulture;
            return int.Parse(m.Groups[1].Value, inv) * 3600 + int.Parse(m.Groups[2].Value, inv) * 60 + double.Parse(m.Groups[3].Value, inv);
        }

        static void ConvertMedia(MainWindow owner, List<FileItem> files)
        {
            string ff = FF.Find();
            if (ff == null) { owner.Toast("Video and audio conversion needs FFmpeg. Set the path to ffmpeg.exe in Settings (FFmpeg)."); return; }
            bool anyVideo = files.Any(delegate(FileItem f) { return VideoConv.Contains(f.Ext); });
            Window d = Ui.Dialog(owner, (anyVideo ? "Video / Audio Converter" : "Audio Converter") + " — " + files.Count.ToString("N0") + (files.Count == 1 ? " file" : " files"), 580, 10);
            d.SizeToContent = SizeToContent.Height; d.ResizeMode = ResizeMode.NoResize;
            StackPanel root = new StackPanel(); root.Margin = new Thickness(20);
            ComboBox fmt = new ComboBox();
            if (anyVideo) foreach (string vf in new string[] { "MP4 (H.264)", "MP4 (H.265)", "WebM (VP9)", "MOV (H.264)", "MKV (H.264)", "GIF (animated)" }) fmt.Items.Add(vf);
            foreach (string af in new string[] { "MP3", "OGG", "WAV", "FLAC", "M4A (AAC)" }) fmt.Items.Add(anyVideo ? "Audio only: " + af : af);
            fmt.SelectedIndex = 0;
            ComboBox qual = new ComboBox(); foreach (string qs in new string[] { "High", "Medium", "Small file" }) qual.Items.Add(qs); qual.SelectedIndex = 0;
            ComboBox size = new ComboBox(); foreach (string zs in new string[] { "Original", "1080p", "720p", "480p" }) size.Items.Add(zs); size.SelectedIndex = 0;
            WrapPanel wp = new WrapPanel();
            wp.Children.Add(Field("Convert to", fmt, 190)); wp.Children.Add(Field("Quality", qual, 120));
            if (anyVideo) wp.Children.Add(Field("Video size", size, 110));
            root.Children.Add(wp);
            TextBlock note = Ui.Label("Converted copies are written next to the originals. Originals are never modified; existing names get “ (2)”. Video size never enlarges a clip.", true);
            note.TextWrapping = TextWrapping.Wrap; note.Margin = new Thickness(0, 14, 0, 10);
            root.Children.Add(note);
            TextBlock status = Ui.Label("", true); status.Margin = new Thickness(0, 0, 0, 6); status.TextTrimming = TextTrimming.CharacterEllipsis;
            root.Children.Add(status);
            ProgressBar bar = new ProgressBar(); bar.Maximum = files.Count; bar.Margin = new Thickness(0, 0, 0, 14);
            root.Children.Add(bar);
            StackPanel bp = new StackPanel(); bp.Orientation = Orientation.Horizontal; bp.HorizontalAlignment = HorizontalAlignment.Right;

            object gate = new object();
            bool[] cancelled = { false };
            bool[] running = { false };
            System.Diagnostics.Process[] current = { null };
            Action stop = delegate
            {
                cancelled[0] = true;
                lock (gate) { if (current[0] != null) { try { current[0].Kill(); } catch { } } }
            };

            Button go = null;
            go = Btn("Convert", true, delegate
            {
                string f = ((string)fmt.SelectedItem).Replace("Audio only: ", "");
                int q = qual.SelectedIndex < 0 ? 0 : qual.SelectedIndex;
                int maxH = size.SelectedIndex == 1 ? 1080 : size.SelectedIndex == 2 ? 720 : size.SelectedIndex == 3 ? 480 : 0;
                go.IsEnabled = false; fmt.IsEnabled = false; qual.IsEnabled = false; size.IsEnabled = false;
                running[0] = true;
                Task.Factory.StartNew(delegate
                {
                    int ok = 0, fail = 0, skipped = 0, i = 0; List<string> outNames = new List<string>();
                    foreach (FileItem m in files)
                    {
                        if (cancelled[0]) break;
                        int idx = i++;
                        string name = m.Name;
                        if (IsVideoTarget(f) && !VideoConv.Contains(m.Ext)) { skipped++; continue; }   // an audio file cannot become a video
                        string ext, args;
                        MediaArgs(f, q, maxH, out ext, out args);
                        string target = PathUtil.Unique(Path.Combine(Path.GetDirectoryName(m.FullPath), Path.GetFileNameWithoutExtension(m.Name) + "." + ext));
                        double[] total = { 0 };
                        d.Dispatcher.BeginInvoke(new Action(delegate { status.Text = (idx + 1) + " / " + files.Count + "   " + name; bar.Value = idx; }));
                        try
                        {
                            FF.Run(ff, "-hide_banner -nostdin -y -i \"" + m.FullPath + "\" " + args + " \"" + target + "\"", 6 * 3600 * 1000,
                                delegate(System.Diagnostics.Process proc) { lock (gate) current[0] = proc; },
                                delegate(string line)
                                {
                                    try
                                    {
                                        if (total[0] <= 0) { Match dm = Regex.Match(line, @"Duration:\s*(\d+):(\d+):(\d+(?:\.\d+)?)"); if (dm.Success) total[0] = FfSeconds(dm); }
                                        Match tm = Regex.Match(line, @"time=(\d+):(\d+):(\d+(?:\.\d+)?)");
                                        if (tm.Success && total[0] > 0)
                                        {
                                            double frac = Math.Max(0, Math.Min(1, FfSeconds(tm) / total[0]));
                                            d.Dispatcher.BeginInvoke(new Action(delegate { bar.Value = idx + frac; }));
                                        }
                                    }
                                    catch { }
                                });
                        }
                        catch (Exception ex) { Log.Error("convert-media", ex); }
                        lock (gate) current[0] = null;
                        bool good = false;
                        try { good = !cancelled[0] && File.Exists(target) && new FileInfo(target).Length > 0; } catch { }
                        if (good) { ok++; outNames.Add(Path.GetFileName(target)); }
                        else
                        {
                            if (!cancelled[0]) fail++;
                            for (int t = 0; t < 5; t++) { try { if (File.Exists(target)) File.Delete(target); break; } catch { Thread.Sleep(200); } }
                        }
                    }
                    d.Dispatcher.BeginInvoke(new Action(delegate
                    {
                        running[0] = false;
                        d.Close();
                        owner.Toast((cancelled[0] ? "Cancelled — " : "") + ok.ToString("N0") + " converted" + (fail > 0 ? ", " + fail + " failed" : "") + (skipped > 0 ? ", " + skipped + " skipped (audio cannot become video)" : ""));
                        FilePane pane = owner.ActivePane; if (pane != null) { pane.SelectNames(outNames); pane.Refresh(); }
                    }));
                });
            });
            bp.Children.Add(go);
            bp.Children.Add(Btn("Cancel", false, delegate { if (running[0]) { status.Text = "Stopping…"; stop(); } else d.Close(); }));
            root.Children.Add(bp);
            d.Closing += delegate(object snd, System.ComponentModel.CancelEventArgs ce) { if (running[0]) { ce.Cancel = true; status.Text = "Stopping…"; stop(); } };
            d.Content = root;
            d.ShowDialog();
        }
    }
}
