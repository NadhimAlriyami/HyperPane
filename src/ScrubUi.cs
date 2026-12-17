// HyperPane - Designed by Nadhim Al.riyami
// Clean metadata window: see what every file is hiding, choose how to save, clean, and read a verified result.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;

namespace HyperPane
{
    static class ScrubUi
    {
        internal static string CatColor(string cat)
        {
            if (cat == Scrub.CAI) return "#A371F7"; if (cat == Scrub.CGPS) return "#F85149"; if (cat == Scrub.CPPL) return "#F0883E";
            if (cat == Scrub.CDEV) return "#58A6FF"; if (cat == Scrub.CDATE) return "#E3B341"; if (cat == Scrub.CHID) return "#8B949E"; return "#79C0FF";
        }
        internal static Brush Br(string hex) { return new SolidColorBrush(Theme.C(hex)); }

        public static ScrubOpts ReadOpts(MainWindow h)
        {
            ScrubOpts o = new ScrubOpts();
            o.Author = S.Get("meta.author", "").Trim(); o.Copyright = S.Get("meta.copyright", "").Trim();
            o.Title = S.Get("meta.title", "").Trim(); o.Desc = S.Get("meta.desc", "").Trim(); o.Keywords = S.Get("meta.keywords", "").Trim();
            o.Software = S.Get("meta.software", "").Trim(); o.Company = S.Get("meta.company", "").Trim(); o.Web = S.Get("meta.web", "").Trim();
            o.Stamp = S.B("meta.stamp", true) && (o.Author.Length + o.Copyright.Length + o.Title.Length + o.Desc.Length + o.Keywords.Length + o.Software.Length + o.Company.Length + o.Web.Length > 0);
            string sfx = S.Get("meta.suffix", "_clean").Trim(); foreach (char ch in System.IO.Path.GetInvalidFileNameChars()) sfx = sfx.Replace(ch.ToString(), ""); o.Suffix = sfx.Length > 0 ? sfx : "_clean";
            o.Backup = S.B("meta.backup", true); o.KeepAds = !S.B("meta.ads", true);
            if (S.Get("meta.dates", "Keep") == "Custom") { DateTime cd; if (DateTime.TryParse(S.Get("meta.customDate", ""), out cd)) o.CustomDate = cd; }
            o.KeepIcc = S.B("meta.icc", true); o.KeepOrient = true; o.DatesNow = S.Get("meta.dates", "Keep") == "Now";
            o.Replace = S.Get("meta.mode", "Copy") == "Replace"; o.Unity = S.B("meta.unity", true); o.Ffmpeg = FF.Find();
            return o;
        }

        /// <summary>Entry point: files and folders to look at (folders are searched inside).</summary>
        public static void Show(MainWindow h, List<string> paths)
        {
            if (paths == null || paths.Count == 0) { h.Toast("Select files or a folder first"); return; }
            bool unity = S.B("meta.unity", true); string ff = FF.Find();
            RunScan(h, paths, unity, ff);
        }

        static void RunScan(MainWindow h, List<string> paths, bool unity, string ff)
        {
            Lifesavers.RunScan(h, "Looking for hidden metadata", "Reading " + paths.Count + " item(s). Nothing is changed in this step.", delegate(ScanState sc)
            {
                List<string> files = new List<string>(); int skipped = 0;
                foreach (string p in paths)
                {
                    if (sc.Cancel) break;
                    try
                    {
                        if (Directory.Exists(p))
                            foreach (string f in Directory.EnumerateFiles(p, "*", S.B("meta.sub", true) ? SearchOption.AllDirectories : SearchOption.TopDirectoryOnly))
                            {
                                if (sc.Cancel || files.Count >= 5000) break;
                                if (Scrub.KindOf(f) == null) continue;
                                if (unity && Scrub.UnitySkip(f)) { skipped++; continue; }
                                files.Add(f);
                            }
                        else if (Scrub.KindOf(p) != null) { if (unity && Scrub.UnitySkip(p)) skipped++; else files.Add(p); }
                    }
                    catch { }
                }
                List<ScrubInfo> infos = new List<ScrubInfo>();
                foreach (string f in files) { if (sc.Cancel) break; sc.Dir = Path.GetFileName(f); infos.Add(Scrub.Inspect(f, ff)); sc.Files++; }
                return new object[] { infos, skipped };
            }, delegate(object res)
            {
                object[] r = (object[])res; List<ScrubInfo> infos = (List<ScrubInfo>)r[0];
                if (infos.Count == 0) { Ui.Info(h, "Clean metadata", "No supported files here. Supported: JPEG, PNG, WebP, GIF, Word, Excel, PowerPoint, OpenDocument, MP3 and (with FFmpeg) MP4, MOV, MKV, WebM, M4A, FLAC, OGG, WAV." + ((int)r[1] > 0 ? " " + (int)r[1] + " Unity-managed file(s) were skipped." : "")); return; }
                Dialog(h, infos, (int)r[1]);
            });
        }

        static void Dialog(MainWindow h, List<ScrubInfo> all, int skippedUnity)
        {
            Window d = Ui.Dialog(h, "Clean metadata", 1000, 700); d.MinWidth = 820; d.MinHeight = 560;
            DockPanel root = new DockPanel(); root.Margin = new Thickness(18, 14, 18, 14);

            // ---- header
            int dirty = all.Count(delegate(ScrubInfo i) { return i.Supported && i.Removable > 0; });
            int ai = all.Count(delegate(ScrubInfo i) { return i.Has(Scrub.CAI); }), gps = all.Count(delegate(ScrubInfo i) { return i.Has(Scrub.CGPS); });
            StackPanel head = new StackPanel(); DockPanel.SetDock(head, Dock.Top);
            TextBlock title = new TextBlock(); title.Text = all.Count + " file" + (all.Count == 1 ? "" : "s") + " inspected — " + (dirty == 0 ? "nothing to clean" : dirty + " carry hidden data");
            title.FontSize = 18; title.FontWeight = FontWeights.SemiBold; head.Children.Add(title);
            string sub = (ai > 0 ? ai + " with AI prompts or provenance  ·  " : "") + (gps > 0 ? gps + " with GPS location  ·  " : "") + "Nothing is re-encoded. Originals stay untouched unless you choose Replace." + (skippedUnity > 0 ? "  " + skippedUnity + " Unity-managed file(s) skipped." : "");
            TextBlock st = Ui.Label(sub, true); st.TextWrapping = TextWrapping.Wrap; st.Margin = new Thickness(0, 3, 0, 10); head.Children.Add(st);
            WrapPanel chips = new WrapPanel(); chips.Margin = new Thickness(0, 0, 0, 10); head.Children.Add(chips);
            root.Children.Add(head);

            // ---- options (bottom)
            ScrubOpts opt = ReadOpts(h);
            Border optBox = new Border(); optBox.CornerRadius = new CornerRadius(6); optBox.Padding = new Thickness(14, 10, 14, 10); optBox.Margin = new Thickness(0, 12, 0, 10);
            optBox.SetResourceReference(Border.BackgroundProperty, "Panel"); DockPanel.SetDock(optBox, Dock.Bottom);
            Grid og = new Grid(); og.ColumnDefinitions.Add(new ColumnDefinition()); og.ColumnDefinitions.Add(new ColumnDefinition());
            StackPanel left = new StackPanel(), right = new StackPanel(); Grid.SetColumn(right, 1); right.Margin = new Thickness(18, 0, 0, 0);
            TextBlock l1 = Ui.Label("SAVE AS", true); l1.FontSize = 11; left.Children.Add(l1);
            RadioButton rCopy = new RadioButton { Content = "New copy next to the original  (name_clean)", GroupName = "m", IsChecked = !opt.Replace, Margin = new Thickness(0, 5, 0, 2) };
            RadioButton rRep = new RadioButton { Content = "Replace the original, keep a backup  (name_original)", GroupName = "m", IsChecked = opt.Replace, Margin = new Thickness(0, 2, 0, 2) };
            left.Children.Add(rCopy); left.Children.Add(rRep);
            bool anyUnity = all.Any(delegate(ScrubInfo i) { return opt.Unity && Scrub.UnityRoot(i.Path) != null; });
            if (anyUnity) { TextBlock u = Ui.Label("Unity project found: cleaned copies go to _Scrubbed next to Assets, so GUIDs and references stay intact.", true); u.TextWrapping = TextWrapping.Wrap; u.FontSize = 11; u.Margin = new Thickness(0, 4, 0, 0); left.Children.Add(u); }
            TextBlock l2 = Ui.Label("OPTIONS", true); l2.FontSize = 11; right.Children.Add(l2);
            CheckBox cStamp = new CheckBox { IsChecked = opt.Stamp, Margin = new Thickness(0, 5, 0, 2) };
            Action showStamp = delegate
            {
                ScrubOpts n = ReadOpts(h);
                string who = n.Author.Length > 0 || n.Copyright.Length > 0 ? (n.Author + (n.Author.Length > 0 && n.Copyright.Length > 0 ? " · " : "") + n.Copyright) : "not set";
                cStamp.Content = "Stamp my metadata: " + who; cStamp.IsEnabled = n.Author.Length > 0 || n.Copyright.Length > 0;
                if (!cStamp.IsEnabled) cStamp.IsChecked = false;
            };
            showStamp();
            Button setDef = new Button { Content = "Edit my metadata…", Padding = new Thickness(8, 1, 8, 1), Margin = new Thickness(6, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
            setDef.Click += delegate { h.OpenSettings("Metadata"); showStamp(); };
            StackPanel stampRow = new StackPanel { Orientation = Orientation.Horizontal }; stampRow.Children.Add(cStamp); stampRow.Children.Add(setDef);
            CheckBox cIcc = new CheckBox { Content = "Keep colour profile (ICC), so colours do not shift", IsChecked = opt.KeepIcc, Margin = new Thickness(0, 2, 0, 2) };
            CheckBox cNow = new CheckBox { Content = "Set file dates to now (otherwise they stay as they were)", IsChecked = opt.DatesNow, Margin = new Thickness(0, 2, 0, 2) };
            right.Children.Add(stampRow); right.Children.Add(cIcc); right.Children.Add(cNow);
            og.Children.Add(left); og.Children.Add(right); optBox.Child = og; root.Children.Add(optBox);

            // ---- buttons
            Grid bar = new Grid(); DockPanel.SetDock(bar, Dock.Bottom);
            bar.ColumnDefinitions.Add(new ColumnDefinition()); bar.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            TextBlock hint = Ui.Label("Tip: click a category above to show only those files, Ctrl+A selects all.", true); hint.VerticalAlignment = VerticalAlignment.Center; bar.Children.Add(hint);
            StackPanel bp = new StackPanel { Orientation = Orientation.Horizontal }; Grid.SetColumn(bp, 1);
            Button go = new Button { MinWidth = 170, Padding = new Thickness(14, 5, 14, 5), Style = Ui.St("AccentBtn"), IsDefault = true };
            Button cancel = new Button { Content = "Close", MinWidth = 84, Margin = new Thickness(8, 0, 0, 0) }; cancel.Click += delegate { d.Close(); };
            bp.Children.Add(go); bp.Children.Add(cancel); bar.Children.Add(bp); root.Children.Add(bar);

            // ---- list + details
            Grid mid = new Grid(); mid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(0.42, GridUnitType.Star) }); mid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(0.58, GridUnitType.Star) });
            ListBox lb = new ListBox(); lb.SelectionMode = SelectionMode.Extended; lb.Margin = new Thickness(0, 0, 10, 0);
            ScrollViewer sv = new ScrollViewer(); sv.VerticalScrollBarVisibility = ScrollBarVisibility.Auto; Grid.SetColumn(sv, 1);
            Border detBox = new Border(); detBox.CornerRadius = new CornerRadius(6); detBox.SetResourceReference(Border.BackgroundProperty, "Panel"); Grid.SetColumn(detBox, 1);
            StackPanel det = new StackPanel(); det.Margin = new Thickness(14, 10, 14, 12); sv.Content = det; detBox.Child = sv;
            mid.Children.Add(lb); mid.Children.Add(detBox); root.Children.Add(mid);

            string filter = null;
            Action refreshButton = null, refreshDetails = null;
            Func<List<ScrubInfo>> targets = delegate
            {
                List<ScrubInfo> sel = lb.SelectedItems.Cast<ListBoxItem>().Select(delegate(ListBoxItem i) { return (ScrubInfo)i.Tag; }).ToList();
                if (sel.Count == 0) sel = lb.Items.Cast<ListBoxItem>().Select(delegate(ListBoxItem i) { return (ScrubInfo)i.Tag; }).ToList();
                return sel.Where(delegate(ScrubInfo i) { return i.Supported && i.Removable > 0; }).ToList();
            };
            Action fill = delegate
            {
                lb.Items.Clear();
                foreach (ScrubInfo si in all)
                {
                    if (filter != null && !si.Has(filter)) continue;
                    ListBoxItem it = new ListBoxItem(); it.Tag = si;
                    Grid g = new Grid(); g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto }); g.ColumnDefinitions.Add(new ColumnDefinition()); g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                    string col = !si.Supported ? "#6E7681" : si.Has(Scrub.CAI) || si.Has(Scrub.CGPS) ? "#F85149" : si.Removable > 0 ? "#F0883E" : "#3FB950";
                    System.Windows.Shapes.Ellipse dot = new System.Windows.Shapes.Ellipse { Width = 9, Height = 9, Fill = Br(col), Margin = new Thickness(0, 0, 9, 0), VerticalAlignment = VerticalAlignment.Center };
                    TextBlock nm = new TextBlock { Text = Path.GetFileName(si.Path), TextTrimming = TextTrimming.CharacterEllipsis, ToolTip = si.Path }; Grid.SetColumn(nm, 1);
                    TextBlock ct = Ui.Label(!si.Supported ? "skipped" : si.Removable > 0 ? si.Removable + " found" : "clean", true); ct.Margin = new Thickness(10, 0, 0, 0); Grid.SetColumn(ct, 2);
                    g.Children.Add(dot); g.Children.Add(nm); g.Children.Add(ct); it.Content = g; lb.Items.Add(it);
                }
                refreshDetails(); refreshButton();
            };
            refreshButton = delegate
            {
                int n = targets().Count; bool sel = lb.SelectedItems.Count > 0;
                go.Content = n == 0 ? "Nothing to clean" : sel ? "Clean " + n + " selected" : n == 1 ? "Clean this file" : "Clean all " + n + " files";
                go.IsEnabled = n > 0;
            };
            refreshDetails = delegate
            {
                det.Children.Clear();
                List<ScrubInfo> sel = lb.SelectedItems.Cast<ListBoxItem>().Select(delegate(ListBoxItem i) { return (ScrubInfo)i.Tag; }).ToList();
                if (sel.Count == 0) sel = lb.Items.Cast<ListBoxItem>().Select(delegate(ListBoxItem i) { return (ScrubInfo)i.Tag; }).ToList();
                if (sel.Count == 0) { det.Children.Add(Ui.Label("No files match this filter.", true)); return; }
                TextBlock h1 = new TextBlock { FontSize = 15, FontWeight = FontWeights.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis };
                if (sel.Count == 1)
                {
                    h1.Text = Path.GetFileName(sel[0].Path); det.Children.Add(h1);
                    TextBlock p = Ui.Label(sel[0].Path + "  ·  " + Fmt.Size(sel[0].Size), true); p.TextWrapping = TextWrapping.Wrap; p.FontSize = 11; p.Margin = new Thickness(0, 2, 0, 8); det.Children.Add(p);
                    if (!sel[0].Supported) { det.Children.Add(Ui.Label(sel[0].Note ?? "Not supported", false)); return; }
                }
                else { h1.Text = lb.SelectedItems.Count > 0 ? sel.Count + " files selected" : "All " + sel.Count + " files shown"; det.Children.Add(h1); TextBlock p = Ui.Label("What is hidden across them, with how many files each item appears in.", true); p.FontSize = 11; p.Margin = new Thickness(0, 2, 0, 8); det.Children.Add(p); }
                bool any = false;
                foreach (string cat in Scrub.Cats)
                {
                    Dictionary<string, int> agg = new Dictionary<string, int>(); Dictionary<string, int> mode = new Dictionary<string, int>(); List<string> order = new List<string>();
                    foreach (ScrubInfo si in sel) foreach (Trace t in si.Traces.Where(delegate(Trace x) { return x.Cat == cat; }))
                    { string k = sel.Count == 1 ? t.What : GenericWhat(t.What); if (!agg.ContainsKey(k)) { agg[k] = 0; mode[k] = t.Mode; order.Add(k); } agg[k]++; }
                    if (order.Count == 0) continue; any = true;
                    StackPanel hr = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 8, 0, 3) };
                    hr.Children.Add(new System.Windows.Shapes.Ellipse { Width = 9, Height = 9, Fill = Br(CatColor(cat)), Margin = new Thickness(0, 0, 8, 0), VerticalAlignment = VerticalAlignment.Center });
                    TextBlock ch = new TextBlock { Text = cat, FontWeight = FontWeights.SemiBold, Foreground = Br(CatColor(cat)) }; hr.Children.Add(ch); det.Children.Add(hr);
                    foreach (string k in order)
                    {
                        string txt = "• " + k + (sel.Count > 1 ? "   ×" + agg[k] : "") + (mode[k] == 1 ? "   (kept on purpose)" : mode[k] == 2 ? "   (cannot be removed yet)" : "");
                        TextBlock tb = new TextBlock { Text = txt, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(17, 1, 0, 1) };
                        if (mode[k] != 0) tb.Opacity = 0.6; det.Children.Add(tb);
                    }
                }
                if (!any) det.Children.Add(Ui.Label("Nothing hidden here. This file is already clean.", true));
            };
            lb.SelectionChanged += delegate { refreshDetails(); refreshButton(); };

            // category chips: click to filter
            List<Action<bool>> chipStyle = new List<Action<bool>>(); List<string> chipCat = new List<string>();
            Action<string, string, int> addChip = delegate(string cat, string label, int n)
            {
                Border b = new Border(); b.Margin = new Thickness(0, 0, 6, 6); b.Padding = new Thickness(11, 4, 11, 4); b.CornerRadius = new CornerRadius(5); b.BorderThickness = new Thickness(1); b.Cursor = System.Windows.Input.Cursors.Hand;
                StackPanel sp = new StackPanel { Orientation = Orientation.Horizontal };
                if (cat != null) sp.Children.Add(new System.Windows.Shapes.Ellipse { Width = 8, Height = 8, Fill = Br(CatColor(cat)), Margin = new Thickness(0, 0, 7, 0), VerticalAlignment = VerticalAlignment.Center });
                TextBlock tx = new TextBlock { Text = label + "  " + n, VerticalAlignment = VerticalAlignment.Center }; sp.Children.Add(tx); b.Child = sp;
                Action<bool> style = delegate(bool on)
                {
                    b.SetResourceReference(Border.BackgroundProperty, on ? "Accent" : "Panel");
                    b.SetResourceReference(Border.BorderBrushProperty, on ? "Accent" : "Border");
                    tx.SetResourceReference(TextBlock.ForegroundProperty, on ? "OnAccent" : "Text");
                };
                style(cat == null); chipStyle.Add(style); chipCat.Add(cat);
                b.MouseLeftButtonUp += delegate { filter = cat; for (int k = 0; k < chipStyle.Count; k++) chipStyle[k](chipCat[k] == cat); fill(); };
                chips.Children.Add(b);
            };
            addChip(null, "All files", all.Count);
            foreach (string cat in Scrub.Cats) { int n = all.Count(delegate(ScrubInfo i) { return i.Has(cat); }); if (n > 0) addChip(cat, cat, n); }

            d.PreviewKeyDown += delegate(object s, System.Windows.Input.KeyEventArgs e) { if (e.Key == System.Windows.Input.Key.A && (System.Windows.Input.Keyboard.Modifiers & System.Windows.Input.ModifierKeys.Control) != 0 && lb.IsKeyboardFocusWithin) { lb.SelectAll(); e.Handled = true; } };
            go.Click += delegate
            {
                List<ScrubInfo> t = targets(); if (t.Count == 0) return;
                S.Set("meta.mode", rRep.IsChecked == true ? "Replace" : "Copy"); S.Set("meta.icc", cIcc.IsChecked == true); S.Set("meta.dates", cNow.IsChecked == true ? "Now" : "Keep");
                ScrubOpts o = ReadOpts(h); o.Replace = rRep.IsChecked == true; o.KeepIcc = cIcc.IsChecked == true; o.DatesNow = cNow.IsChecked == true; o.Stamp = cStamp.IsChecked == true && cStamp.IsEnabled;
                if (o.Replace && t.Count > 1 && !Ui.Confirm(h, "Replace originals", "Replace " + t.Count + " original files? Each original is kept next to it as name_original, so nothing is lost, but it uses extra disk space.", "Replace")) return;
                d.Close(); RunClean(h, t, o);
            };
            d.Content = root; fill(); d.ShowDialog();
        }

        /// <summary>For several files: group alike items ("Author: Bob" and "Author: Ann" become "Author").</summary>
        static string GenericWhat(string w) { int c = w.IndexOf(':'); return c > 0 && c < 28 ? w.Substring(0, c) : w; }

        static void RunClean(MainWindow h, List<ScrubInfo> files, ScrubOpts o)
        {
            Lifesavers.RunScan(h, "Cleaning metadata", "Cleaning " + files.Count + " file(s). Each result is re-read and checked before it is kept.", delegate(ScanState sc)
            {
                List<ScrubResult> rs = new List<ScrubResult>();
                foreach (ScrubInfo si in files)
                {
                    if (sc.Cancel) break; sc.Dir = Path.GetFileName(si.Path);
                    rs.Add(Scrub.Clean(si, o, delegate { return sc.Cancel; })); sc.Files++;
                }
                return rs;
            }, delegate(object res)
            {
                List<ScrubResult> rs = (List<ScrubResult>)res; int ok = rs.Count(delegate(ScrubResult x) { return x.Ok; });
                List<RRow> rows = new List<RRow>();
                foreach (ScrubResult r in rs)
                {
                    RRow row = new RRow(); row.Path = r.Ok ? r.Out : r.Path;
                    row.Left = r.Ok ? Path.GetFileName(r.Path) + (r.Out != r.Path ? "  →  " + Path.GetFileName(r.Out) : "") : Path.GetFileName(r.Path);
                    row.Right = r.Ok ? "✓ verified · " + r.Removed + " removed · " + Fmt.Size(r.Before) + " → " + Fmt.Size(r.After) + (r.Msg != null ? " · " + r.Msg : "") : (r.Msg ?? "failed");
                    rows.Add(row);
                }
                Lifesavers.Report(h, "Metadata cleaned", ok + " of " + rs.Count + " file(s) cleaned and verified. " + (o.Replace ? "Originals were kept as name_original." : "Originals were not touched.") + (rs.Count - ok > 0 ? " Files marked with a reason were left exactly as they were." : "") + "  Pixel data and audio/video streams are unchanged.", rows, false);
            });
        }
    }
}
