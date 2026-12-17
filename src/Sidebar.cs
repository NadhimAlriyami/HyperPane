// HyperPane - Designed by Nadhim Al.riyami
// Left navigation: favorites, drives with capacity bars, tag smart folders, cloud/remote hubs, recent history.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;

namespace HyperPane
{
    sealed class Sidebar
    {
        public readonly Border Root = new Border();
        readonly StackPanel stack = new StackPanel();
        readonly MainWindow host;
        readonly DispatcherTimer recentTimer = new DispatcherTimer();
        readonly DispatcherTimer driveTimer = new DispatcherTimer();

        public Sidebar(MainWindow h)
        {
            host = h;
            Root.SetResourceReference(Border.BackgroundProperty, "Panel");
            ScrollViewer sv = new ScrollViewer();
            sv.VerticalScrollBarVisibility = ScrollBarVisibility.Auto; sv.HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled;
            sv.Focusable = false;
            stack.Margin = new Thickness(6, 6, 4, 10);
            sv.Content = stack;
            Root.Child = sv;
            recentTimer.Interval = TimeSpan.FromSeconds(1.5);
            recentTimer.Tick += delegate { recentTimer.Stop(); Rebuild(); };
            driveTimer.Interval = TimeSpan.FromSeconds(60);
            driveTimer.Tick += delegate { if (Root.IsVisible) Rebuild(); };
            driveTimer.Start();
            Rebuild();
        }

        public void QueueRecentRefresh() { recentTimer.Stop(); recentTimer.Start(); }

        bool Collapsed(string section) { return S.B("side.collapsed." + section, false); }

        StackPanel Section(string title, string key, Action onAdd, string addTip)
        {
            DockPanel head = new DockPanel(); head.Margin = new Thickness(0, 8, 0, 2);
            bool col = Collapsed(key);
            if (onAdd != null)
            {
                Button add = Ui.ToolBtn(G.Add, null, addTip, onAdd);
                add.Padding = new Thickness(5, 3, 5, 3); ((TextBlock)add.Content).FontSize = 10;
                DockPanel.SetDock(add, Dock.Right); head.Children.Add(add);
            }
            Button hb = Ui.ToolBtn(null, (col ? "▸  " : "▾  ") + title.ToUpperInvariant(), null, delegate { S.Set("side.collapsed." + key, !col); Rebuild(); });
            hb.HorizontalContentAlignment = HorizontalAlignment.Left; hb.Padding = new Thickness(5, 3, 5, 3); hb.FontSize = 11; hb.FontWeight = FontWeights.SemiBold;
            hb.SetResourceReference(Control.ForegroundProperty, "TextDim");
            head.Children.Add(hb);
            stack.Children.Add(head);
            StackPanel body = new StackPanel();
            if (col) body.Visibility = Visibility.Collapsed;
            stack.Children.Add(body);
            return body;
        }

        Button Row(string glyph, string colorHex, string label, string path, string tip)
        {
            Button b = new Button(); b.Style = Ui.St("ToolBtn");
            b.HorizontalContentAlignment = HorizontalAlignment.Left; b.Padding = new Thickness(8, 4, 6, 4);
            DockPanel dp = new DockPanel();
            TextBlock g = Ui.Glyph(glyph, 13); g.Margin = new Thickness(0, 0, 9, 0); g.Width = 16;
            if (colorHex != null) g.Foreground = new SolidColorBrush(Theme.C(colorHex)); else g.SetResourceReference(TextBlock.ForegroundProperty, "Accent");
            DockPanel.SetDock(g, Dock.Left); dp.Children.Add(g);
            TextBlock t = Ui.Label(label, false); t.TextTrimming = TextTrimming.CharacterEllipsis;
            dp.Children.Add(t);
            b.Content = dp; b.ToolTip = tip ?? path;
            if (path != null)
            {
                b.Click += delegate { host.NavigateActive(path); };
                b.PreviewMouseDown += delegate(object s, MouseButtonEventArgs e) { if (e.ChangedButton == MouseButton.Middle) { host.OpenTab(path, true); e.Handled = true; } };
                if (!PathUtil.IsVirtual(path)) DropUtil.Attach(b, delegate(DragEventArgs de) { return path; }, host);
            }
            return b;
        }

        public void AddFavorite(string path)
        {
            if (PathUtil.IsVirtual(path)) return;
            Db.Exec("INSERT OR REPLACE INTO favorites(path, label, sort) VALUES(?, ?, ?)", path, PathUtil.NameOf(path), Db.Now());
            Rebuild();
            host.Toast("Pinned “" + PathUtil.NameOf(path) + "” to favorites");
        }

        /// <summary>Dropping files, apps or folders on this element pins them to favorites (it never moves or copies them).</summary>
        void PinDropZone(FrameworkElement el)
        {
            el.AllowDrop = true;
            DragEventHandler over = delegate(object s, DragEventArgs e)
            {
                e.Handled = true;
                e.Effects = e.Data.GetDataPresent(DataFormats.FileDrop) ? DragDropEffects.Copy : DragDropEffects.None;
            };
            el.DragEnter += over; el.DragOver += over;
            el.Drop += delegate(object s, DragEventArgs e)
            {
                e.Handled = true;
                string[] files = null;
                try { files = e.Data.GetData(DataFormats.FileDrop) as string[]; } catch { }
                if (files == null || files.Length == 0) return;
                int n = 0; string first = null;
                foreach (string f in files)
                {
                    if (string.IsNullOrEmpty(f) || PathUtil.IsVirtual(f)) continue;
                    Db.Exec("INSERT OR REPLACE INTO favorites(path, label, sort) VALUES(?, ?, ?)", f, PathUtil.NameOf(f), Db.Now() + n);
                    if (first == null) first = f;
                    n++;
                }
                if (n == 0) return;
                int count = n; string one = first;
                host.Dispatcher.BeginInvoke(new Action(delegate
                {
                    Rebuild();
                    host.Toast(count == 1 ? "Pinned \u201C" + PathUtil.NameOf(one) + "\u201D to favorites" : count + " items pinned to favorites");
                }));
            };
        }

        public void Rebuild()
        {
            stack.Children.Clear();

            // ---------- pinned favorites ----------
            StackPanel fav = Section("Pinned / Favorites", "fav", delegate { FilePane p = host.ActivePane; if (p != null) AddFavorite(p.CurrentDir); }, "Pin the current folder");
            // drag any file, app or folder onto the Favorites heading or the space under the list to pin it
            bool dropPin = S.B("side.dropPin", true);
            if (dropPin)
            {
                PinDropZone((FrameworkElement)stack.Children[stack.Children.Count - 2]);
                fav.Background = Brushes.Transparent; PinDropZone(fav);
            }
            List<object[]> rows = Db.Query("SELECT path, label FROM favorites ORDER BY sort");
            if (rows.Count == 0 && S.Get("fav.seeded", "") == "")
            {
                Environment.SpecialFolder[] defs = { Environment.SpecialFolder.Desktop, Environment.SpecialFolder.MyDocuments, Environment.SpecialFolder.MyPictures };
                int n = 0;
                string dl = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads");
                if (Directory.Exists(dl)) Db.Exec("INSERT OR IGNORE INTO favorites(path, label, sort) VALUES(?, ?, ?)", dl, "Downloads", n++);
                foreach (Environment.SpecialFolder sf in defs)
                {
                    string p = Environment.GetFolderPath(sf);
                    if (p.Length > 0 && Directory.Exists(p)) Db.Exec("INSERT OR IGNORE INTO favorites(path, label, sort) VALUES(?, ?, ?)", p, PathUtil.NameOf(p), n++);
                }
                S.Set("fav.seeded", "1");
                rows = Db.Query("SELECT path, label FROM favorites ORDER BY sort");
            }
            foreach (object[] r in rows)
            {
                string path = (string)r[0];
                bool isFile = false;
                try { isFile = File.Exists(path); } catch { }
                // a pinned file or app opens on click; a pinned folder navigates (and still accepts dropped files)
                Button b = isFile ? Row(G.File, "#E3B341", (string)r[1], null, path) : Row(G.Star, "#E3B341", (string)r[1], path, null);
                if (isFile) b.Click += delegate { Shell.Open(path); };
                b.MouseRightButtonUp += delegate(object s, MouseButtonEventArgs e)
                {
                    ContextMenu m = new ContextMenu();
                    if (isFile) m.Items.Add(Ui.MI("Show in folder", G.Folder, delegate { string favDir = Path.GetDirectoryName(path); if (!string.IsNullOrEmpty(favDir)) host.NavigateActive(favDir); }));
                    else m.Items.Add(Ui.MI("Open in new tab", G.Add, delegate { host.OpenTab(path, false); }));
                    m.Items.Add(Ui.MI("Rename…", G.Rename, delegate
                    {
                        string n = Ui.Prompt(host, "Rename favorite", "Label", PathUtil.NameOf(path));
                        if (!string.IsNullOrWhiteSpace(n)) { Db.Exec("UPDATE favorites SET label=? WHERE path=?", n.Trim(), path); Rebuild(); }
                    }));
                    m.Items.Add(Ui.MI("Unpin", G.Close, delegate { Db.Exec("DELETE FROM favorites WHERE path=?", path); Rebuild(); }));
                    Ui.OpenMenu(m, b, true); e.Handled = true;
                };
                fav.Children.Add(b);
            }
            TextBlock pinHint = Ui.Label("Drag files, apps or folders here to pin", true);
            pinHint.FontSize = 10.5; pinHint.Opacity = 0.7; pinHint.Margin = new Thickness(9, 4, 6, 6); pinHint.TextWrapping = TextWrapping.Wrap;
            if (dropPin) fav.Children.Add(pinHint);

            // ---------- local drives with capacity bars ----------
            StackPanel drv = Section("Local Drives", "drives", null, null);
            foreach (DriveInfo d in DriveInfo.GetDrives())
            {
                try
                {
                    string label = d.Name.TrimEnd('\\');
                    long total = 0, free = 0; bool ready = false;
                    try { ready = d.IsReady; if (ready) { total = d.TotalSize; free = d.AvailableFreeSpace; if (d.VolumeLabel.Length > 0) label = d.VolumeLabel + " (" + label + ")"; else label = (d.DriveType == DriveType.Fixed ? "Local Disk" : d.DriveType.ToString()) + " (" + label + ")"; } } catch { }
                    Button b = Row(d.DriveType == DriveType.Network ? G.Network : G.Drive, null, label, d.Name, ready ? Fmt.Size(free) + " free of " + Fmt.Size(total) : "Not ready");
                    drv.Children.Add(b);
                    if (ready && total > 0)
                    {
                        double used = 1.0 - (double)free / total;
                        Grid bar = new Grid(); bar.Height = 4; bar.Margin = new Thickness(33, 0, 10, 1);
                        Border track = new Border(); track.CornerRadius = new CornerRadius(2); track.SetResourceReference(Border.BackgroundProperty, "Border");
                        Border fill = new Border(); fill.CornerRadius = new CornerRadius(2); fill.HorizontalAlignment = HorizontalAlignment.Left;
                        fill.SetResourceReference(Border.BackgroundProperty, used > 0.9 ? "Bad" : used > 0.75 ? "Warn" : "Accent");
                        bar.Children.Add(track); bar.Children.Add(fill);
                        bar.SizeChanged += delegate { fill.Width = Math.Max(2, bar.ActualWidth * used); };
                        drv.Children.Add(bar);
                        TextBlock cap = Ui.Label(Fmt.Size(free) + " free of " + Fmt.Size(total), true);
                        cap.FontSize = 10.5; cap.Margin = new Thickness(33, 0, 0, 5);
                        drv.Children.Add(cap);
                    }
                }
                catch { }
            }

            // ---------- saved searches: a folder plus its search text and filters, one click away ----------
            StackPanel ssBox = Section("Saved Searches", "searches", delegate { host.SaveCurrentSearch(); }, "Save the active pane's current search and filters");
            foreach (string[] sa0 in host.SavedSearches())
            {
                string[] sa = sa0;
                Button ssBtn = Row(G.Search, null, sa[0], null, sa[1] + "\n" + (sa[4] + " " + sa[5].Replace('\u001F', ' ')).Trim() + (sa[2] == "1" ? "\n(includes subfolders)" : ""));
                ssBtn.Click += delegate { host.RunSavedSearch(sa); };
                ssBtn.MouseRightButtonUp += delegate(object s, MouseButtonEventArgs e)
                {
                    ContextMenu ssMenu = new ContextMenu();
                    ssMenu.Items.Add(Ui.MI("Delete saved search", G.Delete, delegate { host.DeleteSavedSearch(sa[0]); }));
                    Ui.OpenMenu(ssMenu, ssBtn, true); e.Handled = true;
                };
                ssBox.Children.Add(ssBtn);
            }
            if (ssBox.Children.Count == 0)
            {
                TextBlock ssHint = Ui.Label("Search or filter a folder, then press + to keep it here", true);
                ssHint.FontSize = 10.5; ssHint.Opacity = 0.7; ssHint.Margin = new Thickness(9, 2, 6, 4); ssHint.TextWrapping = TextWrapping.Wrap;
                ssBox.Children.Add(ssHint);
            }

            // ---------- tag-based smart folders ----------
            StackPanel tg = Section("Tag Smart Folders", "tags", delegate { host.NewTagPrompt(); }, "New tag");
            WrapPanel wp = new WrapPanel(); wp.Margin = new Thickness(8, 4, 0, 0);
            foreach (KeyValuePair<string, string> kv in Tags.Colors.ToList())
            {
                string tag = kv.Key;
                int count = Tags.PathsOf(tag).Count;
                Border pill = Ui.Pill(tag + (count > 0 ? "  " + count : ""), kv.Value, false);
                pill.ToolTip = "Show everything tagged “" + tag + "”";
                pill.MouseLeftButtonUp += delegate { host.NavigateActive(PathUtil.TagPrefix + tag); };
                pill.MouseDown += delegate(object s, MouseButtonEventArgs e) { if (e.ChangedButton == MouseButton.Middle) { host.OpenTab(PathUtil.TagPrefix + tag, true); e.Handled = true; } };
                pill.MouseRightButtonUp += delegate(object s, MouseButtonEventArgs e)
                {
                    ContextMenu m = new ContextMenu();
                    m.Items.Add(Ui.MI("Change colour…", G.Edit, delegate { string c = Ui.PickColor(host, Tags.Colors[tag]); if (c != null) Tags.AddTag(tag, c); }));
                    m.Items.Add(Ui.MI("Delete tag", G.Delete, delegate { if (Ui.Confirm(host, "Delete tag", "Remove the tag “" + tag + "” from all files? The files themselves are not touched.", "Delete tag")) Tags.RemoveTag(tag); }));
                    Ui.OpenMenu(m, pill, true); e.Handled = true;
                };
                wp.Children.Add(pill);
            }
            tg.Children.Add(wp);

            // ---------- cloud & remote hubs ----------
            StackPanel cl = Section("Cloud & Remote", "cloud", delegate
            {
                string p = Ui.Prompt(host, "Connect to network location", "UNC path (SMB share, NAS, WSL…)  e.g.  \\\\server\\share   or   \\\\wsl.localhost\\Ubuntu", "\\\\");
                if (string.IsNullOrWhiteSpace(p) || p.Trim().Length < 4) return;
                p = p.Trim();
                List<string> saved = S.Get("remote.paths", "").Split(new char[] { '|' }, StringSplitOptions.RemoveEmptyEntries).ToList();
                if (!saved.Contains(p)) { saved.Add(p); S.Set("remote.paths", string.Join("|", saved.ToArray())); }
                Rebuild(); host.NavigateActive(p);
            }, "Add a network / SMB / WSL location");
            // Google Drive always sits first: connected -> opens it, not connected -> offers to connect
            string gd = GoogleDrivePath();
            Button gdRow = Row(G.Cloud, "#3FB950", gd != null ? "Google Drive" : "Google Drive \u2014 connect\u2026", gd, gd ?? "Connect the folder or drive letter that Google Drive for desktop syncs to");
            if (gd == null) gdRow.Click += delegate { ConnectGoogleDrive(); };
            gdRow.MouseRightButtonUp += delegate(object s, MouseButtonEventArgs e)
            {
                ContextMenu m = new ContextMenu();
                m.Items.Add(Ui.MI("Choose Google Drive folder\u2026", G.Folder, delegate { ConnectGoogleDrive(); }));
                if (S.Get("cloud.gdrive", "").Length > 0) m.Items.Add(Ui.MI("Disconnect (auto-detect again)", G.Close, delegate { S.Set("cloud.gdrive", ""); Rebuild(); }));
                Ui.OpenMenu(m, gdRow, true); e.Handled = true;
            };
            cl.Children.Add(gdRow);
            foreach (KeyValuePair<string, string> c in CloudFolders()) cl.Children.Add(Row(G.Cloud, "#39C5CF", c.Key, c.Value, null));
            foreach (string rp0 in S.Get("remote.paths", "").Split(new char[] { '|' }, StringSplitOptions.RemoveEmptyEntries))
            {
                string rp = rp0;
                Button b = Row(G.Network, "#A371F7", rp.TrimStart('\\'), rp, null);
                b.MouseRightButtonUp += delegate(object s, MouseButtonEventArgs e)
                {
                    ContextMenu m = new ContextMenu();
                    m.Items.Add(Ui.MI("Remove", G.Close, delegate
                    {
                        List<string> saved = S.Get("remote.paths", "").Split(new char[] { '|' }, StringSplitOptions.RemoveEmptyEntries).ToList();
                        saved.Remove(rp); S.Set("remote.paths", string.Join("|", saved.ToArray())); Rebuild();
                    }));
                    Ui.OpenMenu(m, b, true); e.Handled = true;
                };
                cl.Children.Add(b);
            }
            if (cl.Children.Count == 0) { TextBlock none = Ui.Label("No cloud folders found. Use + to add a network path.", true); none.TextWrapping = TextWrapping.Wrap; none.Margin = new Thickness(10, 2, 6, 2); none.FontSize = 11.5; cl.Children.Add(none); }

            // ---------- chronological history ----------
            StackPanel hist = Section("Recent Folders", "recent", null, null);
            if (!Collapsed("recent"))
            {
                Db.Exec("DELETE FROM history WHERE path NOT IN (SELECT path FROM history ORDER BY visited_at DESC LIMIT 60)");
                foreach (object[] r in Db.Query("SELECT path, visited_at FROM history ORDER BY visited_at DESC LIMIT 12"))
                {
                    string p = (string)r[0];
                    DateTime when = new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc).AddSeconds(Convert.ToInt64(r[1])).ToLocalTime();
                    hist.Children.Add(Row(G.History, "#8B949E", PathUtil.NameOf(p), p, p + "\n" + Fmt.Age(when)));
                }
            }
        }

        /// <summary>Where Google Drive for desktop is mounted: the saved choice, else its virtual drive or mirror folder.</summary>
        static string GoogleDrivePath()
        {
            try
            {
                string saved = S.Get("cloud.gdrive", "");
                if (saved.Length > 0 && Directory.Exists(saved)) return saved;
                foreach (DriveInfo d in DriveInfo.GetDrives())
                {
                    try
                    {
                        if (!d.IsReady || d.VolumeLabel.IndexOf("Google Drive", StringComparison.OrdinalIgnoreCase) < 0) continue;
                        string my = Path.Combine(d.Name, "My Drive");
                        return Directory.Exists(my) ? my : d.Name;
                    }
                    catch { }
                }
                string home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
                foreach (string c in new string[] { Path.Combine(home, "My Drive"), Path.Combine(home, "Google Drive"), Path.Combine(home, "GoogleDrive") })
                    if (Directory.Exists(c)) return c;
            }
            catch { }
            return null;
        }

        void ConnectGoogleDrive()
        {
            string r = Ui.Choose(host, "Connect Google Drive",
                "HyperPane browses Google Drive through Google Drive for desktop, which shows your Drive as a drive letter (usually G:) or a folder.\n\n" +
                "\u2022 Already installed and signed in?  Choose its drive or folder.\n\u2022 Not installed yet?  Get it from Google, sign in, then come back here.",
                "Choose folder\u2026", "Get Google Drive for desktop", "Cancel");
            if (r == "Get Google Drive for desktop") { Shell.Open("https://www.google.com/drive/download/"); return; }
            if (r != "Choose folder\u2026") return;
            try
            {
                using (System.Windows.Forms.FolderBrowserDialog f = new System.Windows.Forms.FolderBrowserDialog())
                {
                    f.Description = "Select your Google Drive drive or folder (for example G:\\My Drive)";
                    if (f.ShowDialog() != System.Windows.Forms.DialogResult.OK) return;
                    S.Set("cloud.gdrive", f.SelectedPath);
                    Rebuild(); host.NavigateActive(f.SelectedPath);
                }
            }
            catch (Exception ex) { host.Toast(ex.Message); }
        }

        static List<KeyValuePair<string, string>> CloudFolders()
        {
            List<KeyValuePair<string, string>> res = new List<KeyValuePair<string, string>>();
            HashSet<string> seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            Action<string, string> add = delegate(string label, string path)
            {
                if (!string.IsNullOrEmpty(path) && Directory.Exists(path) && seen.Add(path)) res.Add(new KeyValuePair<string, string>(label, path));
            };
            try
            {
                add("OneDrive", Environment.GetEnvironmentVariable("OneDriveConsumer"));
                add("OneDrive (Work)", Environment.GetEnvironmentVariable("OneDriveCommercial"));
                add("OneDrive", Environment.GetEnvironmentVariable("OneDrive"));
                string home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
                add("Dropbox", Path.Combine(home, "Dropbox"));
                add("iCloud Drive", Path.Combine(home, "iCloudDrive"));
            }
            catch { }
            return res;
        }
    }
}
