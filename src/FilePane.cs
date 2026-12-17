// HyperPane - Designed by Nadhim Al.riyami
// One independent file browser: breadcrumb bar + virtualized details table or Miller columns.
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;

namespace HyperPane
{
    sealed class FilePane : DockPanel
    {
        public string Path = PathUtil.ThisPC;
        public bool Miller, Flat;
        /// <summary>True while the pane shows "search subfolders" results (Flat was switched on by a search).</summary>
        public bool SearchMode;
        public FilterSpec Filter = new FilterSpec();
        public string SortCol = "Name";
        public bool SortDesc;
        public readonly List<string> Back = new List<string>(), Fwd = new List<string>();
        public MainWindow Host;
        public TabView Tab;

        public event Action<FilePane> Activated, PathChanged, SelectionChanged, ItemsLoaded;

        public int ItemCount, HiddenByFilter;
        public long ItemBytes;
        public string StatusNote = "";

        readonly ListView list = new ListView();
        readonly ListBox thumbs = new ListBox();
        /// <summary>Thumbnail grid instead of the details table.</summary>
        public bool Thumbs;
        ListBox Cur { get { return Thumbs ? thumbs : (ListBox)list; } }
        readonly GridView grid = new GridView();
        readonly MillerView miller;
        readonly Border crumbBar = new Border();
        readonly StackPanel crumbs = new StackPanel();
        readonly ScrollViewer crumbScroll = new ScrollViewer();
        readonly TextBox pathBox = new TextBox();
        readonly TextBlock overlay = new TextBlock();
        readonly Border filterBar = new Border();
        readonly TextBlock filterText = new TextBlock();
        bool colsFlat;
        readonly Grid body = new Grid();
        List<FileItem> all = new List<FileItem>(), view = new List<FileItem>();
        CancellationTokenSource cts;
        FileSystemWatcher watcher;
        readonly DispatcherTimer refreshTimer = new DispatcherTimer();
        HashSet<string> pendingSelect;
        double pendingScroll = -1;
        Point dragStart; bool dragArmed, pressOnContent, didDrag; FileItem deferredSelect, pressedItem; ModifierKeys deferredMods; int deferredClicks;
        int rangeAnchor = -1, rangeLo = -1, rangeHi = -1; HashSet<FileItem> rangeBase;
        bool active;

        static readonly string[] AllCols = { "Name", "Folder", "Size", "Age", "Ext", "Dimensions", "Duration", "Modified", "Git" };

        public FilePane(MainWindow host)
        {
            Host = host;
            miller = new MillerView(this);
            LastChildFill = true;
            Focusable = false;

            // ----- breadcrumb bar -----
            crumbBar.Height = 32; crumbBar.BorderThickness = new Thickness(0, 0, 0, 2);
            crumbBar.SetResourceReference(Border.BackgroundProperty, "Panel");
            crumbBar.SetResourceReference(Border.BorderBrushProperty, "Border");
            Grid cg = new Grid();
            crumbs.Orientation = Orientation.Horizontal; crumbs.Margin = new Thickness(4, 0, 4, 0);
            crumbScroll.HorizontalScrollBarVisibility = ScrollBarVisibility.Hidden;
            crumbScroll.VerticalScrollBarVisibility = ScrollBarVisibility.Disabled;
            crumbScroll.Content = crumbs; crumbScroll.Focusable = false;
            pathBox.Visibility = Visibility.Collapsed; pathBox.Margin = new Thickness(4, 3, 4, 3);
            pathBox.KeyDown += delegate(object s, KeyEventArgs e)
            {
                if (e.Key == Key.Enter) { string p = pathBox.Text; EndEdit(); Navigate(p, true); e.Handled = true; }
                else if (e.Key == Key.Escape) { EndEdit(); e.Handled = true; }
            };
            pathBox.LostKeyboardFocus += delegate { EndEdit(); };
            cg.ColumnDefinitions.Add(new ColumnDefinition());
            ColumnDefinition btnCol = new ColumnDefinition(); btnCol.Width = GridLength.Auto; cg.ColumnDefinitions.Add(btnCol);
            cg.Children.Add(crumbScroll); cg.Children.Add(pathBox);
            // far right of the path bar: copy this folder's path / copy the selected item's path
            StackPanel pathBtns = new StackPanel(); pathBtns.Orientation = Orientation.Horizontal; pathBtns.Margin = new Thickness(2, 0, 4, 0);
            pathBtns.Cursor = Cursors.Arrow; pathBtns.VerticalAlignment = VerticalAlignment.Center;
            copyDirBtn = Ui.ToolBtn(G.Copy, null, "Copy this folder's path", delegate
            {
                if (PathUtil.IsVirtual(Path)) return;
                try { Clipboard.SetText(Path); Host.Toast("Copied: " + Path); } catch { }
            });
            copySelBtn = Ui.ToolBtn(G.Link, null, "Copy the path of the selected item", delegate
            {
                List<FileItem> sel = SelectedItems;
                if (sel.Count == 0) return;
                try
                {
                    Clipboard.SetText(string.Join("\r\n", sel.Select(delegate(FileItem f) { return f.FullPath; }).ToArray()));
                    Host.Toast(sel.Count == 1 ? "Copied: " + sel[0].FullPath : "Copied " + sel.Count + " paths");
                }
                catch { }
            });
            Button exportBtn = Ui.ToolBtn(G.Save, null, "Export the folder tree to a CSV file\nLaid out like the columns view: one column per folder level, each name in the column of its level. Exports the selected folder(s), or this folder if nothing is selected. Opens in Excel.", delegate { ExportTreeCsv(); });
            zipBtn = Ui.ToolBtn(G.Zip, null, "Compress the selected items to a .zip here", delegate { Activate(); Host.ZipOrUnzipSelection(); });
            delBtn = Ui.ToolBtn(G.Delete, null, "Move the selected files to the Recycle Bin, no questions asked (undo with Ctrl+Z)", delegate { QuickRecycle(); });
            ((TextBlock)delBtn.Content).Foreground = new SolidColorBrush(Color.FromRgb(0xF4, 0x43, 0x36));
            foreach (Button pb in new Button[] { copyDirBtn, copySelBtn, exportBtn, zipBtn, delBtn })
            {
                if (pb == exportBtn || pb == zipBtn || pb == delBtn)
                {
                    // thin line between the groups: copy path | export | zip
                    Border pl = new Border(); pl.Width = 1; pl.Height = 14; pl.VerticalAlignment = VerticalAlignment.Center; pl.Margin = new Thickness(4, 0, 4, 0);
                    pl.SetResourceReference(Border.BackgroundProperty, "Edge");
                    pathBtns.Children.Add(pl);
                }
                pb.Padding = new Thickness(5, 2, 5, 2); pb.Focusable = false; ToolTipService.SetShowOnDisabled(pb, true); pathBtns.Children.Add(pb);
            }
            Grid.SetColumn(pathBtns, 1); cg.Children.Add(pathBtns);
            UpdatePathButtons();
            crumbBar.Child = cg;
            crumbBar.Cursor = Cursors.IBeam;
            crumbBar.MouseLeftButtonUp += delegate(object s, MouseButtonEventArgs e)
            {
                if (e.OriginalSource == crumbBar || e.OriginalSource == crumbs || e.OriginalSource == crumbScroll || e.OriginalSource is ScrollContentPresenter || e.OriginalSource is Grid) BeginEdit();
            };
            crumbBar.ToolTip = "Click empty space to type or paste a path (Ctrl+L)";
            DockPanel.SetDock(crumbBar, Dock.Top);
            Children.Add(crumbBar);

            // ----- "what am I looking at" bar: visible whenever a filter or a subfolder search is active -----
            filterBar.Visibility = Visibility.Collapsed; filterBar.Padding = new Thickness(10, 4, 6, 4); filterBar.BorderThickness = new Thickness(0, 0, 0, 1);
            filterBar.SetResourceReference(Border.BackgroundProperty, "Sel"); filterBar.SetResourceReference(Border.BorderBrushProperty, "Border");
            DockPanel fb = new DockPanel();
            Button clearBtn = Ui.ToolBtn(G.Close, "Clear", "Show everything again (Esc in the search box)", delegate { Host.ClearSearch(this); });
            clearBtn.Padding = new Thickness(8, 2, 8, 2);
            DockPanel.SetDock(clearBtn, Dock.Right); fb.Children.Add(clearBtn);
            filterText.TextTrimming = TextTrimming.CharacterEllipsis; filterText.VerticalAlignment = VerticalAlignment.Center;
            fb.Children.Add(filterText);
            filterBar.Child = fb;
            DockPanel.SetDock(filterBar, Dock.Top);
            Children.Add(filterBar);

            // ----- details table -----
            list.View = grid;
            BuildColumns();
            list.AddHandler(GridViewColumnHeader.ClickEvent, new RoutedEventHandler(OnHeaderClick));
            list.SizeChanged += delegate { FitNameColumn(); };
            Wire(list);

            // ----- thumbnail grid -----
            thumbs.ItemTemplate = (DataTemplate)Application.Current.FindResource("ThumbCell");
            thumbs.ItemsPanel = new ItemsPanelTemplate(new FrameworkElementFactory(typeof(ThumbPanel)));
            VirtualizingStackPanel.SetVirtualizationMode(thumbs, VirtualizationMode.Standard);
            ScrollViewer.SetCanContentScroll(thumbs, true);
            ScrollViewer.SetHorizontalScrollBarVisibility(thumbs, ScrollBarVisibility.Disabled);
            ScrollViewer.SetVerticalScrollBarVisibility(thumbs, ScrollBarVisibility.Visible);
            thumbs.Visibility = Visibility.Collapsed; thumbs.Padding = new Thickness(6);
            Wire(thumbs);
            thumbs.PreviewMouseWheel += delegate(object s, MouseWheelEventArgs e)
            {
                if (Keyboard.Modifiers != ModifierKeys.Control) return;
                Host.SetThumbSize(S.I("view.thumbPx", 128) + (e.Delta > 0 ? 32 : -32));
                e.Handled = true;
            };

            overlay.HorizontalAlignment = HorizontalAlignment.Center; overlay.VerticalAlignment = VerticalAlignment.Center;
            overlay.IsHitTestVisible = false; overlay.TextAlignment = TextAlignment.Center;
            overlay.SetResourceReference(TextBlock.ForegroundProperty, "TextDim");

            body.SetResourceReference(Panel.BackgroundProperty, "Bg");
            body.Children.Add(list); body.Children.Add(thumbs); body.Children.Add(miller.Host); body.Children.Add(overlay);

            // box selection rectangle, drawn over the list
            marquee.IsHitTestVisible = false; marquee.Visibility = Visibility.Collapsed; marquee.BorderThickness = new Thickness(1);
            marquee.HorizontalAlignment = HorizontalAlignment.Left; marquee.VerticalAlignment = VerticalAlignment.Top;
            marquee.SetResourceReference(Border.BorderBrushProperty, "Accent"); marquee.SetResourceReference(Border.BackgroundProperty, "Sel");
            body.Children.Add(marquee);
            boxTimer.Interval = TimeSpan.FromMilliseconds(30);
            boxTimer.Tick += delegate { BoxAutoScroll(); };
            miller.Host.Visibility = Visibility.Collapsed;
            Children.Add(body);

            PreviewMouseDown += delegate { Activate(); };
            GotKeyboardFocus += delegate { Activate(); };

            refreshTimer.Interval = TimeSpan.FromMilliseconds(450);
            refreshTimer.Tick += delegate { refreshTimer.Stop(); Refresh(); };

            barsTimer.Interval = TimeSpan.FromMilliseconds(400);
            barsTimer.Tick += delegate { barsTimer.Stop(); UpdateSizeBars(); };
            springTimer.Interval = TimeSpan.FromMilliseconds(700);
            springTimer.Tick += delegate { SpringOpen(); };
            springEnded = delegate { SpringDragEnded(); };
            DragFinished += springEnded;
        }

        /// <summary>Selection, drag-and-drop, keyboard and context-menu behaviour shared by the details table and the grid.</summary>
        void Wire(ListBox lb)
        {
            lb.SelectionMode = SelectionMode.Extended;
            lb.AllowDrop = true;
            TextSearch.SetTextPath(lb, "Name");
            lb.SelectionChanged += delegate { if (lb == Cur) RaiseSelection(); };
            lb.MouseDoubleClick += OnDoubleClick;
            lb.PreviewMouseDown += OnPreviewMouseDown;
            lb.PreviewMouseLeftButtonUp += OnPreviewMouseUp;
            lb.PreviewMouseMove += OnPreviewMouseMove;
            lb.PreviewMouseRightButtonUp += delegate(object s, MouseButtonEventArgs e)
            {
                if (Ui.FindParent<GridViewColumnHeader>(e.OriginalSource as DependencyObject) != null) { ShowColumnMenu(); e.Handled = true; return; }
                if (Ui.FindParent<ScrollBar>(e.OriginalSource as DependencyObject) != null) return;
                if (ItemAt(e.OriginalSource) == null) lb.UnselectAll();
                Host.ShowContextMenu(this, lb);
                e.Handled = true;
            };
            lb.PreviewKeyDown += OnListKey;
            lb.DragEnter += OnDragOver;
            lb.DragOver += OnDragOver;
            lb.Drop += OnDrop;
            lb.DragLeave += OnDragLeave;
            lb.LostMouseCapture += delegate { if (boxActive) BoxEnd(); };
        }

        // ------------------------------------------------------------------ activation
        void Activate() { if (Activated != null) Activated(this); }
        public void SetActive(bool on)
        {
            active = on;
            crumbBar.SetResourceReference(Border.BorderBrushProperty, on ? "Accent" : "Border");
        }
        public void FocusList()
        {
            if (Miller) { miller.Focus(); return; }
            Dispatcher.BeginInvoke(DispatcherPriority.Input, new Action(delegate
            {
                if (Cur.SelectedItem != null)
                {
                    ListBoxItem c = Cur.ItemContainerGenerator.ContainerFromItem(Cur.SelectedItem) as ListBoxItem;
                    if (c != null) { c.Focus(); return; }
                }
                Cur.Focus();
            }));
        }

        // ------------------------------------------------------------------ columns
        void BuildColumns()
        {
            grid.Columns.Clear();
            colsFlat = Flat;
            string hidden = "," + S.Get("cols.hidden", "Modified") + ",";
            foreach (string c in AllCols)
            {
                if (c == "Folder" && !Flat) continue;
                if (c == "Git" && Flat) continue;
                if (c != "Name" && c != "Folder" && hidden.IndexOf("," + c + ",", StringComparison.Ordinal) >= 0) continue;
                GridViewColumn col = new GridViewColumn();
                GridViewColumnHeader h = new GridViewColumnHeader();
                h.Tag = c; h.Content = HeaderText(c);
                if (c == "Size" || c == "Duration") h.HorizontalContentAlignment = HorizontalAlignment.Right;
                col.Header = h;
                col.CellTemplate = (DataTemplate)Application.Current.FindResource(c == "Name" ? "NameCell" : c == "Folder" ? "FolderCell" : c == "Size" ? "SizeCell" : c == "Age" ? "AgeCell" : c == "Ext" ? "ExtCell" : c == "Dimensions" ? "DimCell" : c == "Duration" ? "DurCell" : c == "Modified" ? "ModCell" : "GitCell");
                col.Width = c == "Name" ? 320 : c == "Folder" ? 230 : c == "Size" ? 92 : c == "Age" ? 112 : c == "Ext" ? 62 : c == "Dimensions" ? 112 : c == "Duration" ? 74 : c == "Modified" ? 138 : 46;
                grid.Columns.Add(col);
            }
            FitNameColumn();
        }
        /// <summary>Lets the Name column take whatever width the other columns leave free.</summary>
        void FitNameColumn()
        {
            if (grid.Columns.Count == 0 || list.ActualWidth < 50) return;
            double others = 0;
            for (int i = 1; i < grid.Columns.Count; i++) others += grid.Columns[i].ActualWidth > 0 ? grid.Columns[i].ActualWidth : grid.Columns[i].Width;
            double w = Math.Max(170, list.ActualWidth - others - 66);
            if (Math.Abs(grid.Columns[0].Width - w) > 1) grid.Columns[0].Width = w;
        }

        string HeaderText(string c)
        {
            string label = c == "Age" ? "File Age" : c == "Ext" ? "Ext" : c;
            return c == SortCol ? label + (SortDesc ? "  ▾" : "  ▴") : label;
        }
        void UpdateHeaders()
        {
            foreach (GridViewColumn col in grid.Columns)
            {
                GridViewColumnHeader h = col.Header as GridViewColumnHeader;
                if (h != null) h.Content = HeaderText((string)h.Tag);
            }
        }
        void OnHeaderClick(object s, RoutedEventArgs e)
        {
            GridViewColumnHeader h = e.OriginalSource as GridViewColumnHeader;
            if (h == null || h.Tag == null) return;
            string c = (string)h.Tag;
            if (SortCol == c) SortDesc = !SortDesc; else { SortCol = c; SortDesc = c == "Size" || c == "Age" || c == "Modified" || c == "Dimensions" || c == "Duration"; }
            UpdateHeaders();
            Reload(true);
        }
        void ShowColumnMenu()
        {
            ContextMenu m = new ContextMenu();
            string hidden = "," + S.Get("cols.hidden", "Modified") + ",";
            foreach (string c0 in AllCols)
            {
                if (c0 == "Name" || c0 == "Folder") continue;
                string c = c0;
                MenuItem mi = Ui.MI(c == "Age" ? "File Age" : c == "Ext" ? "Extension" : c == "Git" ? "Git Status" : c, null, delegate
                {
                    List<string> h = S.Get("cols.hidden", "Modified").Split(new char[] { ',' }, StringSplitOptions.RemoveEmptyEntries).ToList();
                    if (h.Contains(c)) h.Remove(c); else h.Add(c);
                    S.Set("cols.hidden", string.Join(",", h.ToArray()));
                    Host.ForEachPane(delegate(FilePane p) { p.BuildColumns(); });
                });
                mi.IsChecked = hidden.IndexOf("," + c + ",", StringComparison.Ordinal) < 0;
                m.Items.Add(mi);
            }
            Ui.OpenMenu(m, list, true);
        }

        // ------------------------------------------------------------------ navigation
        public List<FileItem> MillerItems { get { return Miller ? miller.ActiveItems : new List<FileItem>(); } }
        public string CurrentDir { get { return Miller ? miller.ActiveDir : Path; } }

        public void Navigate(string path, bool record)
        {
            path = PathUtil.Norm(path);
            if (!PathUtil.IsVirtual(path))
            {
                if (!Directory.Exists(path))
                {
                    if (File.Exists(path))
                    {
                        string file = path;
                        pendingSelect = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { System.IO.Path.GetFileName(file) };
                        path = System.IO.Path.GetDirectoryName(file);
                    }
                    else { Host.Toast("Folder not found: " + path); return; }
                }
            }
            if (Tab != null && Tab.Locked && record && !string.Equals(path, Path, StringComparison.OrdinalIgnoreCase)
                && !path.StartsWith(Tab.LockRoot.TrimEnd('\\') + "\\", StringComparison.OrdinalIgnoreCase)
                && !string.Equals(path, Tab.LockRoot, StringComparison.OrdinalIgnoreCase))
            {
                Host.OpenTab(path, false);     // locked tabs never leave their root folder
                return;
            }
            if (record && !string.Equals(path, Path, StringComparison.OrdinalIgnoreCase))
            {
                Back.Add(Path); if (Back.Count > 100) Back.RemoveAt(0);
                Fwd.Clear();
            }
            if (record && SearchMode && !string.Equals(path, Path, StringComparison.OrdinalIgnoreCase)) { SearchMode = false; Flat = false; }
            if (record && Filter.Text.Length > 0 && !string.Equals(path, Path, StringComparison.OrdinalIgnoreCase))
            {
                FilterSpec nf = Filter.Clone(); nf.Text = ""; Filter = nf;      // typed search belongs to the folder you were in; chips stay
            }
            Path = path;
            BuildCrumbs();
            Watch();
            if (Miller) miller.SetRoot(Path, null);
            Reload(false);
            if (PathChanged != null) PathChanged(this);
            if (!PathUtil.IsVirtual(path)) Host.RecordHistory(path);
        }

        public void GoBack()
        {
            if (Back.Count == 0) return;
            string p = Back[Back.Count - 1]; Back.RemoveAt(Back.Count - 1);
            Fwd.Add(Path); Navigate(p, false);
        }
        public void GoForward()
        {
            if (Fwd.Count == 0) return;
            string p = Fwd[Fwd.Count - 1]; Fwd.RemoveAt(Fwd.Count - 1);
            Back.Add(Path); Navigate(p, false);
        }
        public void GoUp()
        {
            string par = PathUtil.Parent(Path);
            string arc = ArchiveFs.ArchiveAtRoot(Path);   // top of an archive: "up" goes back to the folder the archive is in
            if (arc != null)
            {
                string arcDir = null;
                try { arcDir = System.IO.Path.GetDirectoryName(arc); } catch { }
                if (!string.IsNullOrEmpty(arcDir))
                {
                    pendingSelect = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { System.IO.Path.GetFileName(arc) };
                    Navigate(arcDir, true);
                    return;
                }
            }
            if (par == null) return;
            pendingSelect = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { PathUtil.NameOf(Path) };
            Navigate(par, true);
        }

        void ShowViews()
        {
            list.Visibility = !Miller && !Thumbs ? Visibility.Visible : Visibility.Collapsed;
            thumbs.Visibility = !Miller && Thumbs ? Visibility.Visible : Visibility.Collapsed;
            miller.Host.Visibility = Miller ? Visibility.Visible : Visibility.Collapsed;
            if (!Thumbs) thumbs.ItemsSource = null; else list.ItemsSource = null;
        }

        public void SetGrid(bool on)
        {
            List<string> sel = SelectedItems.Select(delegate(FileItem f) { return f.Name; }).Take(2000).ToList();
            bool wasMiller = Miller; string mDir = wasMiller ? miller.ActiveDir : null;
            Thumbs = on; if (on) Miller = false;
            ShowViews();
            if (wasMiller && LeaveMillerTo(mDir, sel)) return;
            if (sel.Count > 0) SelectNames(sel);
            Reload(!wasMiller);   // Miller never filled the pane's own listing, so it must be read again
        }

        public void SetSort(string col, bool desc)
        {
            SortCol = col; SortDesc = desc; UpdateHeaders(); if (Miller) miller.Reload(); else Reload(true);
        }

        public void SetMiller(bool on)
        {
            bool wasMiller = Miller; string mDir = wasMiller ? miller.ActiveDir : null;
            List<string> mSel = wasMiller ? SelectedItems.Select(delegate(FileItem f) { return f.Name; }).Take(2000).ToList() : null;
            Miller = on; if (on) Thumbs = false;
            ShowViews();
            if (on) { overlay.Text = ""; filterBar.Visibility = Visibility.Collapsed; miller.SetRoot(Path, null); }
            else if (!(wasMiller && LeaveMillerTo(mDir, mSel))) Reload(false);
            RaiseSelection();
        }

        /// <summary>Leaving Miller: open the folder of the column you were in and keep the selected files selected there.</summary>
        bool LeaveMillerTo(string dir, List<string> names)
        {
            if (string.IsNullOrEmpty(dir) || PathUtil.IsVirtual(dir) || string.Equals(dir, Path, StringComparison.OrdinalIgnoreCase)) return false;
            pendingSelect = new HashSet<string>(names ?? new List<string>(), StringComparer.OrdinalIgnoreCase);
            Navigate(dir, true);
            return true;
        }

        public void Refresh()
        {
            if (Miller) { miller.Reload(); return; }
            pendingSelect = new HashSet<string>(SelectedItems.Select(delegate(FileItem f) { return f.Name; }).Take(2000), StringComparer.OrdinalIgnoreCase);
            ScrollViewer sv = Ui.FindChild<ScrollViewer>(Cur);
            if (sv != null) pendingScroll = sv.VerticalOffset;
            Reload(false);
        }
        public void Refilter() { if (Miller) miller.Reload(); else Reload(true); }

        // ------------------------------------------------------------------ inline folder expand (tree in the details table)
        readonly HashSet<string> expanded = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        string expandedPath = "";

        /// <summary>Puts the contents of every opened folder right under it, indented. Runs on the listing thread.</summary>
        static void ExpandInline(List<FileItem> list, HashSet<string> open, bool hidden, string sortCol, bool sortDesc, CancellationToken ct)
        {
            if (open.Count == 0) return;
            for (int i = 0; i < list.Count; i++)
            {
                if (ct.IsCancellationRequested) return;
                FileItem f = list[i];
                if (!f.CanExpand || f.Depth > 12 || !open.Contains(f.FullPath)) continue;
                List<FileItem> kids;
                try { kids = Lister.List(f.FullPath, hidden, ct); } catch { continue; }
                Lister.Sort(kids, sortCol, sortDesc);
                foreach (FileItem k in kids) { k.Depth = f.Depth + 1; k.TwistyW = 20; k.CanExpand = k.IsDir && !k.IsDrive; }
                f.Expanded = true;
                list.InsertRange(i + 1, kids);   // the loop reaches the children next, so opened folders inside them expand too
            }
        }

        /// <summary>Ctrl + click on the arrow: opens the folder with all of its subfolders, or closes them all again.</summary>
        void ToggleExpandDeep(FileItem f)
        {
            if (f == null || !f.CanExpand) return;
            string root = f.FullPath, prefix = root.TrimEnd('\\') + "\\";
            if (f.Expanded)
            {
                expanded.Remove(root);
                expanded.RemoveWhere(delegate(string p) { return p.StartsWith(prefix, StringComparison.OrdinalIgnoreCase); });
                ToggleExpandReload();
                return;
            }
            bool hidden = S.ShowHidden; string forPath = Path;
            Task.Factory.StartNew(delegate
            {
                // collect the subfolders off the UI thread; stop at 2,000 folders so a huge tree cannot freeze the list
                List<string> found = new List<string>(); found.Add(root);
                Stack<string> todo = new Stack<string>(); todo.Push(root);
                while (todo.Count > 0 && found.Count < 2000)
                {
                    string d = todo.Pop();
                    try
                    {
                        foreach (DirectoryInfo di in new DirectoryInfo(d).GetDirectories())
                        {
                            if ((di.Attributes & FileAttributes.ReparsePoint) != 0) continue;
                            if (!hidden && (di.Attributes & FileAttributes.Hidden) != 0) continue;
                            found.Add(di.FullName); todo.Push(di.FullName);
                            if (found.Count >= 2000) break;
                        }
                    }
                    catch { }
                }
                Dispatcher.BeginInvoke(new Action(delegate
                {
                    if (!string.Equals(forPath, Path, StringComparison.OrdinalIgnoreCase)) return;   // the pane moved on meanwhile
                    foreach (string p in found) expanded.Add(p);
                    if (found.Count >= 2000) Host.Toast("Opened the first 2,000 folders; the tree is larger than that");
                    ToggleExpandReload();
                }));
            });
        }
        void ToggleExpandReload()
        {
            pendingSelect = new HashSet<string>(SelectedItems.Select(delegate(FileItem x) { return x.Name; }).Take(2000), StringComparer.OrdinalIgnoreCase);
            ScrollViewer sv = Ui.FindChild<ScrollViewer>(Cur);
            if (sv != null) pendingScroll = sv.VerticalOffset;
            Reload(true);
        }

        void ToggleExpand(FileItem f)
        {
            if (f == null || !f.CanExpand) return;
            if (!expanded.Remove(f.FullPath)) expanded.Add(f.FullPath);
            pendingSelect = new HashSet<string>(SelectedItems.Select(delegate(FileItem x) { return x.Name; }).Take(2000), StringComparer.OrdinalIgnoreCase);
            ScrollViewer sv = Ui.FindChild<ScrollViewer>(Cur);
            if (sv != null) pendingScroll = sv.VerticalOffset;
            Reload(true);
        }

        // ------------------------------------------------------------------ select / deselect by pattern (Num + / Num -)
        string lastPattern = "*.png";
        public void SelectPattern(bool select)
        {
            ListBox tgt = Miller ? miller.ActiveBox : Cur; if (tgt == null) return;   // Miller: the column in use
            string p = Ui.Prompt(Host, select ? "Select by pattern" : "Deselect by pattern", "Wildcard, for example  *.png   or   *_backup*   (several: *.png;*.jpg)", lastPattern);
            if (string.IsNullOrWhiteSpace(p)) return;
            lastPattern = p.Trim();
            List<System.Text.RegularExpressions.Regex> rx = new List<System.Text.RegularExpressions.Regex>();
            foreach (string part0 in lastPattern.Split(';', ',', '|'))
            {
                string part = part0.Trim(); if (part.Length == 0) continue;
                if (part.IndexOf('*') < 0 && part.IndexOf('?') < 0) part = "*" + part + "*";   // plain text = "contains"
                rx.Add(new System.Text.RegularExpressions.Regex("^" + System.Text.RegularExpressions.Regex.Escape(part).Replace("\\*", ".*").Replace("\\?", ".") + "$", System.Text.RegularExpressions.RegexOptions.IgnoreCase));
            }
            if (rx.Count == 0) return;
            HashSet<FileItem> now = new HashSet<FileItem>(SelectedItems);
            int n = 0;
            foreach (FileItem f in (IList<FileItem>)(Miller ? (IList<FileItem>)miller.ActiveItems : view))
            {
                bool hit = false;
                foreach (System.Text.RegularExpressions.Regex r in rx) if (r.IsMatch(f.Name)) { hit = true; break; }
                if (!hit) continue;
                if (select && !now.Contains(f)) { tgt.SelectedItems.Add(f); n++; }
                else if (!select && now.Contains(f)) { tgt.SelectedItems.Remove(f); n++; }
            }
            Host.Toast(n.ToString("N0") + (n == 1 ? " item " : " items ") + (select ? "selected" : "deselected") + " by " + lastPattern);
            FocusList();
        }

        public void SelectNames(IEnumerable<string> names)
        {
            pendingSelect = new HashSet<string>(names, StringComparer.OrdinalIgnoreCase);
        }

        // ------------------------------------------------------------------ loading
        void Reload(bool reuseListing)
        {
            if (cts != null) cts.Cancel();
            cts = new CancellationTokenSource();
            CancellationToken ct = cts.Token;
            if (Miller) return;
            string path = Path; bool flat = Flat && !PathUtil.IsVirtual(path);
            if (!string.Equals(expandedPath, path, StringComparison.OrdinalIgnoreCase)) { expanded.Clear(); expandedPath = path; }   // another folder: nothing is expanded yet
            bool expandOn = !flat && !Thumbs && !PathUtil.IsVirtual(path) && S.B("view.inlineExpand", true);
            HashSet<string> expandSet = new HashSet<string>(expanded, StringComparer.OrdinalIgnoreCase);
            FilterSpec filter = Filter.Clone();
            string sortCol = SortCol; bool sortDesc = SortDesc; bool hiddenFiles = S.ShowHidden;
            List<FileItem> source = reuseListing ? all : null;
            if (!reuseListing) { overlay.Text = flat ? "Scanning subfolders…" : (view.Count == 0 ? "Loading…" : ""); }
            Dispatcher disp = Dispatcher;

            Task.Factory.StartNew(delegate
            {
                try
                {
                    List<FileItem> items = source;
                    string note = "";
                    if (items == null)
                    {
                        if (flat)
                        {
                            items = Lister.ListFlat(path, hiddenFiles, ct, delegate(int n)
                            {
                                disp.BeginInvoke(new Action(delegate { if (!ct.IsCancellationRequested) overlay.Text = "Scanning subfolders… " + n.ToString("N0") + " files"; }));
                            });
                            if (items.Count >= Lister.FlatCap) note = "Flat view capped at " + Lister.FlatCap.ToString("N0") + " files";
                        }
                        else items = Lister.List(path, hiddenFiles, ct);
                    }
                    if (ct.IsCancellationRequested) return;
                    List<FileItem> shown;
                    if (filter.IsEmpty) shown = new List<FileItem>(items);
                    else
                    {
                        shown = new List<FileItem>();
                        for (int i = 0; i < items.Count; i++) { try { if (filter.Match(items[i])) shown.Add(items[i]); } catch { } }
                    }
                    if (sortCol == "Dimensions" || sortCol == "Duration")
                    {
                        int n = 0;
                        foreach (FileItem f in shown)
                        {
                            if (ct.IsCancellationRequested) return;
                            Meta.Ensure(f);
                            if ((++n & 0xFF) == 0) { int done = n; disp.BeginInvoke(new Action(delegate { if (!ct.IsCancellationRequested) overlay.Text = "Reading " + sortCol.ToLowerInvariant() + "\u2026 " + done.ToString("N0") + " / " + shown.Count.ToString("N0"); })); }
                        }
                    }
                    if (!(path == PathUtil.ThisPC)) Lister.Sort(shown, sortCol, sortDesc);
                    foreach (FileItem xi in shown) { xi.Depth = 0; xi.Expanded = false; xi.TwistyW = expandOn ? 20 : 0; xi.CanExpand = expandOn && xi.IsDir && !xi.IsDrive; }
                    if (expandOn) ExpandInline(shown, expandSet, hiddenFiles, sortCol, sortDesc, ct);
                    long bytes = 0;
                    for (int i = 0; i < shown.Count; i++) if (shown[i].Size > 0 && !shown[i].IsDrive) bytes += shown[i].Size;
                    if (ct.IsCancellationRequested) return;
                    disp.BeginInvoke(new Action(delegate
                    {
                        if (ct.IsCancellationRequested) return;
                        all = items; view = shown;
                        ItemCount = shown.Count; ItemBytes = bytes; HiddenByFilter = items.Count - shown.Count; StatusNote = note;
                        if (colsFlat != Flat) BuildColumns();
                        UpdateSizeBars();
                        Cur.ItemsSource = view;
                        UpdateFilterBar(path, shown.Count, items.Count);
                        overlay.Text = shown.Count == 0 ? (items.Count == 0 ? (PathUtil.IsVirtual(path) || Directory.Exists(path) ? "This folder is empty" : "Folder is not available") : "No items match the filter") : "";
                        RestoreSelection();
                        if (ItemsLoaded != null) ItemsLoaded(this);
                        RaiseSelection();
                        if (!reuseListing) StartBackgroundInfo(path, flat, shown, ct);
                    }));
                }
                catch (Exception ex)
                {
                    Log.Error("Cur", ex);
                    disp.BeginInvoke(new Action(delegate { if (!ct.IsCancellationRequested) overlay.Text = "Could not read this folder\n" + ex.Message; }));
                }
            }, ct, TaskCreationOptions.LongRunning, TaskScheduler.Default);
        }

        void UpdateFilterBar(string path, int shown, int total)
        {
            if (SearchMode)
            {
                filterText.Text = "Search results for \u201C" + FilterSummary() + "\u201D in " + PathUtil.NameOf(path) + " and all its subfolders  \u2014  " + shown.ToString("N0") + " found";
                filterBar.Visibility = Visibility.Visible;
            }
            else if (!Filter.IsEmpty)
            {
                filterText.Text = "Filter \u201C" + FilterSummary() + "\u201D  \u2014  showing " + shown.ToString("N0") + " of " + total.ToString("N0") + (Flat ? " files (flat view)" : " items in this folder.  Press Enter in the search box to search subfolders too.");
                filterBar.Visibility = Visibility.Visible;
            }
            else filterBar.Visibility = Visibility.Collapsed;
        }
        string FilterSummary()
        {
            List<string> parts = new List<string>(Filter.Chips);
            if (Filter.Text.Length > 0) parts.Add(Filter.Text);
            return string.Join("  ", parts.ToArray());
        }

        void RestoreSelection()
        {
            HashSet<string> sel = pendingSelect; pendingSelect = null;
            double scroll = pendingScroll; pendingScroll = -1;
            if (sel != null && sel.Count > 0)
            {
                FileItem first = null; int n = 0;
                if (sel.Count == 1)
                {
                    foreach (FileItem f in view) if (sel.Contains(f.Name)) { first = f; break; }
                    if (first != null) Cur.SelectedItem = first;
                }
                else
                {
                    foreach (FileItem f in view)
                        if (sel.Contains(f.Name)) { Cur.SelectedItems.Add(f); if (first == null) first = f; if (++n >= sel.Count) break; }
                }
                if (first != null && scroll < 0) Cur.ScrollIntoView(first);
            }
            if (scroll >= 0)
            {
                Dispatcher.BeginInvoke(DispatcherPriority.Loaded, new Action(delegate
                {
                    ScrollViewer sv = Ui.FindChild<ScrollViewer>(Cur);
                    if (sv != null) sv.ScrollToVerticalOffset(scroll);
                }));
            }
            else if (sel == null)
            {
                ScrollViewer sv = Ui.FindChild<ScrollViewer>(Cur);
                if (sv != null) sv.ScrollToTop();
            }
        }

        void StartBackgroundInfo(string path, bool flat, List<FileItem> shown, CancellationToken ct)
        {
            if (PathUtil.IsVirtual(path)) return;
            bool wantGit = S.GitStatus && !flat, wantSizes = S.FolderSizes && !flat;
            if (!wantGit && !wantSizes) return;
            Dispatcher disp = Dispatcher;
            Task.Factory.StartNew(delegate
            {
                try
                {
                    if (wantGit)
                    {
                        Dictionary<string, string> st = GitInfo.StatusFor(path);
                        if (st != null && !ct.IsCancellationRequested)
                            disp.BeginInvoke(new Action(delegate
                            {
                                if (ct.IsCancellationRequested) return;
                                foreach (FileItem f in shown)
                                {
                                    string code;
                                    f.Git = f.Name == ".git" ? "" : st.TryGetValue(f.Name, out code) ? code : "✓";
                                }
                            }));
                    }
                    if (wantSizes)
                    {
                        int done = 0;
                        foreach (FileItem f in shown)
                        {
                            if (ct.IsCancellationRequested) return;
                            if (!f.IsDir || f.IsDrive) continue;
                            if (++done > 3000) break;
                            long size;
                            if (!FolderSizer.TryGet(f.FullPath, out size)) { size = FolderSizer.Measure(f.FullPath, ct); if (ct.IsCancellationRequested) return; FolderSizer.Put(f.FullPath, size); }
                            FileItem item = f; long sz = size;
                            disp.BeginInvoke(DispatcherPriority.Background, new Action(delegate { item.SetSize(sz); barsTimer.Stop(); barsTimer.Start(); }));
                        }
                    }
                }
                catch (Exception ex) { Log.Error("bginfo", ex); }
            }, ct, TaskCreationOptions.LongRunning, TaskScheduler.Default);
        }

        void Watch()
        {
            try
            {
                if (watcher != null) { watcher.EnableRaisingEvents = false; watcher.Dispose(); watcher = null; }
                if (PathUtil.IsVirtual(Path) || !Directory.Exists(Path)) return;
                watcher = new FileSystemWatcher(Path);
                watcher.NotifyFilter = NotifyFilters.FileName | NotifyFilters.DirectoryName | NotifyFilters.LastWrite | NotifyFilters.Size;
                watcher.IncludeSubdirectories = false;
                FileSystemEventHandler h = delegate { Dispatcher.BeginInvoke(new Action(QueueRefresh)); };
                watcher.Created += h; watcher.Deleted += h; watcher.Changed += h;
                watcher.Renamed += delegate { Dispatcher.BeginInvoke(new Action(QueueRefresh)); };
                watcher.EnableRaisingEvents = true;
            }
            catch { watcher = null; }
        }
        void QueueRefresh() { refreshTimer.Stop(); refreshTimer.Start(); }

        public void DisposePane()
        {
            if (cts != null) cts.Cancel();
            refreshTimer.Stop();
            springTimer.Stop(); DragFinished -= springEnded; barsTimer.Stop();
            try { if (watcher != null) { watcher.EnableRaisingEvents = false; watcher.Dispose(); } } catch { }
        }

        // ------------------------------------------------------------------ selection
        public List<FileItem> SelectedItems
        {
            get
            {
                if (Miller) return miller.Selected;
                List<FileItem> l = new List<FileItem>();
                foreach (object o in Cur.SelectedItems) { FileItem f = o as FileItem; if (f != null) l.Add(f); }
                return l;
            }
        }
        public List<string> SelectedPaths { get { return SelectedItems.Select(delegate(FileItem f) { return f.FullPath; }).ToList(); } }
        public IList<FileItem> VisibleItems { get { return view; } }
        public void SelectAll() { if (Miller) { ListBox mb = miller.ActiveBox; if (mb != null) mb.SelectAll(); } else Cur.SelectAll(); }
        public void InvertSelection()
        {
            ListBox ib = Miller ? miller.ActiveBox : Cur; if (ib == null) return;   // Miller: the column in use
            HashSet<FileItem> was = new HashSet<FileItem>(SelectedItems);
            ib.SelectAll();
            foreach (FileItem f in was) ib.SelectedItems.Remove(f);
        }
        internal void RaiseSelection() { UpdatePathButtons(); if (SelectionChanged != null) SelectionChanged(this); }
        Button copyDirBtn, copySelBtn;
        /// <summary>The "copy selected item path" button is greyed out while nothing is selected.</summary>
        /// <summary>Writes the whole tree under the selected folders (or this folder) to a CSV file: one line per folder and file.</summary>
        void ExportTreeCsv()
        {
            if (Path == null || PathUtil.IsVirtual(Path)) { Host.Toast("Open a real folder first"); return; }
            List<string> roots = SelectedItems.Where(delegate(FileItem f) { return f.IsDir && !f.IsDrive; }).Select(delegate(FileItem f) { return f.FullPath; }).ToList();
            if (roots.Count == 0) roots.Add(Path);
            Microsoft.Win32.SaveFileDialog sfd = new Microsoft.Win32.SaveFileDialog();
            sfd.Filter = "CSV file|*.csv"; sfd.FileName = PathUtil.NameOf(roots[0]).Replace(":", "").Replace("\\", "") + (roots.Count > 1 ? " and others" : "") + " - folder tree.csv";
            try { sfd.InitialDirectory = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory); } catch { }
            if (sfd.ShowDialog(Host) != true) return;
            string outFile = sfd.FileName; bool hidden = S.ShowHidden;
            // Excel splits columns on the list separator of the Windows region (often ; outside the US), so "Auto" uses that one
            string sepChoice = S.Get("ops.csvSeparator", "Auto"), sep;
            if (sepChoice == "Comma ,") sep = ","; else if (sepChoice == "Semicolon ;") sep = ";"; else if (sepChoice == "Tab") sep = "\t";
            else { sep = System.Globalization.CultureInfo.CurrentCulture.TextInfo.ListSeparator; if (string.IsNullOrEmpty(sep)) sep = ","; }
            Host.Toast("Exporting the folder tree\u2026");
            Task.Factory.StartNew(delegate
            {
                int folders = 0, files = 0; string error = null;
                try
                {
                    // Laid out like the columns view: every level of the tree has its own column and each name sits in
                    // the column of its level, so the sheet reads as an indented tree. Size and date follow at the end.
                    Func<string, string> q = delegate(string v) { return "\"" + (v ?? "").Replace("\"", "\"\"") + "\""; };
                    List<object[]> lines = new List<object[]>();   // level, name, is folder, size, modified
                    int deepest = 0;
                    Stack<KeyValuePair<string, int>> todo = new Stack<KeyValuePair<string, int>>();
                    for (int i = roots.Count - 1; i >= 0; i--) todo.Push(new KeyValuePair<string, int>(roots[i], 0));
                    while (todo.Count > 0)
                    {
                        KeyValuePair<string, int> cur = todo.Pop();
                        DirectoryInfo di = new DirectoryInfo(cur.Key);
                        folders++;
                        lines.Add(new object[] { cur.Value, di.Name, true, 0L, di.LastWriteTime });
                        if (cur.Value > deepest) deepest = cur.Value;
                        FileSystemInfo[] kids;
                        try { kids = di.GetFileSystemInfos(); } catch { continue; }
                        Array.Sort(kids, delegate(FileSystemInfo a, FileSystemInfo b2) { return Native.StrCmpLogicalW(a.Name, b2.Name); });
                        List<string> sub = new List<string>();
                        foreach (FileSystemInfo k in kids)
                        {
                            if (!hidden && (k.Attributes & FileAttributes.Hidden) != 0) continue;
                            if ((k.Attributes & FileAttributes.Directory) != 0)
                            {
                                if ((k.Attributes & FileAttributes.ReparsePoint) == 0) sub.Add(k.FullName);   // links are not followed
                                continue;
                            }
                            FileInfo fi = k as FileInfo; files++;
                            lines.Add(new object[] { cur.Value + 1, k.Name, false, fi == null ? 0L : fi.Length, k.LastWriteTime });
                            if (cur.Value + 1 > deepest) deepest = cur.Value + 1;
                        }
                        for (int i = sub.Count - 1; i >= 0; i--) todo.Push(new KeyValuePair<string, int>(sub[i], cur.Value + 1));   // a folder's files first, then its subfolders in order
                    }
                    using (StreamWriter w = new StreamWriter(outFile, false, new System.Text.UTF8Encoding(true)))   // with a byte-order mark so Excel reads Arabic and other names correctly
                    {
                        System.Text.StringBuilder head = new System.Text.StringBuilder();
                        for (int c = 0; c <= deepest; c++) head.Append(c == 0 ? "Folder" : "Level " + (c + 1)).Append(sep);
                        w.WriteLine(head + "Type" + sep + "Size" + sep + "Modified");
                        foreach (object[] ln in lines)
                        {
                            int level = (int)ln[0]; bool isFolder = (bool)ln[2];
                            System.Text.StringBuilder row = new System.Text.StringBuilder();
                            for (int c = 0; c <= deepest; c++) { if (c == level) row.Append(q((string)ln[1])); row.Append(sep); }
                            row.Append(isFolder ? "Folder" : "File").Append(sep);
                            row.Append(isFolder ? "" : q(Fmt.Size((long)ln[3]))).Append(sep);
                            row.Append(q(((DateTime)ln[4]).ToString("yyyy-MM-dd HH:mm")));
                            w.WriteLine(row.ToString());
                        }
                    }
                }
                catch (Exception ex) { error = ex.Message; }
                int fo = folders, fl = files;
                Dispatcher.BeginInvoke(new Action(delegate
                {
                    if (error != null) Host.Toast("Could not export: " + error);
                    else Host.Toast("Exported " + fo.ToString("N0") + " folders and " + fl.ToString("N0") + " files to " + System.IO.Path.GetFileName(outFile));
                }));
            });
        }

        Button zipBtn, delBtn;

        static bool CanRecycle(FileItem f)
        {
            if (f.IsDir || f.IsDrive || string.IsNullOrEmpty(f.FullPath) || f.FullPath.StartsWith("\\\\")) return false;
            try { return new System.IO.DriveInfo(f.FullPath.Substring(0, 1)).DriveType == System.IO.DriveType.Fixed; } catch { return false; }
        }

        /// <summary>The red button: selected files go straight to the Recycle Bin. Only files on a normal hard drive; folders, network and USB drives are not offered.</summary>
        void QuickRecycle()
        {
            List<FileItem> sel = SelectedItems;
            if (sel.Count == 0 || !sel.All(CanRecycle)) return;
            string[] paths = sel.Select(delegate(FileItem f) { return f.FullPath; }).ToArray();
            string firstName = sel[0].Name; int n = paths.Length;
            System.Threading.Tasks.Task.Factory.StartNew(delegate
            {
                foreach (string lp in paths) Log.Op("RECYCLE", lp, null);
                bool ok = Native.RecycleOnly(paths);
                Dispatcher.BeginInvoke(new Action(delegate
                {
                    Host.Toast(ok ? (n == 1 ? "Moved to Recycle Bin: " + firstName : "Moved " + n + " files to Recycle Bin") : "Could not recycle everything");
                    Refresh();
                }));
            });
        }
        static readonly HashSet<string> ZipExts = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "zip", "7z", "rar", "tar", "tgz", "gz", "bz2", "tbz2", "xz", "txz" };
        void UpdatePathButtons()
        {
            if (copySelBtn == null) return;
            bool any = false;
            try { any = SelectedItems.Count > 0; } catch { }
            copySelBtn.IsEnabled = any; copySelBtn.Opacity = any ? 1 : 0.3;
            if (delBtn != null)
            {
                bool canDel = false;
                try { List<FileItem> ds = SelectedItems; canDel = ds.Count > 0 && ds.All(CanRecycle); } catch { }
                delBtn.IsEnabled = canDel; delBtn.Opacity = canDel ? 1 : 0.3;
            }
            if (zipBtn != null)
            {
                // the same icon compresses, or extracts when everything selected is an archive
                bool unzip = false;
                try { List<FileItem> zs = SelectedItems; unzip = zs.Count > 0 && zs.All(delegate(FileItem z) { return !z.IsDir && ZipExts.Contains(z.Ext); }); } catch { }
                zipBtn.IsEnabled = any; zipBtn.Opacity = any ? 1 : 0.3;
                zipBtn.ToolTip = unzip ? "Unzip here: extract the selected archive into this folder" : "Compress the selected items to a .zip here";
                TextBlock zg = zipBtn.Content as TextBlock;
                if (zg != null) { if (unzip) zg.SetResourceReference(TextBlock.ForegroundProperty, "Accent"); else zg.ClearValue(TextBlock.ForegroundProperty); }
            }
            bool real = Path != null && !PathUtil.IsVirtual(Path);
            copyDirBtn.IsEnabled = real; copyDirBtn.Opacity = real ? 1 : 0.3;
        }
        public void RefreshTagDots() { foreach (FileItem f in view) f.RefreshTags(); }

        FileItem ItemAt(object source)
        {
            ListBoxItem c = Ui.FindParent<ListBoxItem>(source as DependencyObject);
            return c == null ? null : c.DataContext as FileItem;
        }

        public void OpenItem(FileItem f)
        {
            if (f == null) return;
            if (f.IsDir) Navigate(f.FullPath, true);
            else if (ArchiveFs.IsArchive(f))
            {
                // archives open like folders; only the folder being looked at is unpacked
                string root = ArchiveFs.MountArchive(f.FullPath);
                if (root != null) Navigate(root, true); else Shell.Open(f.FullPath);
            }
            else Shell.Open(f.FullPath);
        }

        // ------------------------------------------------------------------ mouse / keyboard
        void OnDoubleClick(object s, MouseButtonEventArgs e)
        {
            if (e.ChangedButton != MouseButton.Left) return;
            if (deferredSelect != null) { e.Handled = true; return; }   // pressed on a multi-selection: decided on release (drag or open)
            FileItem f = ItemAt(e.OriginalSource);
            if (f != null) { OpenItem(f); e.Handled = true; }
        }

        // ------------------------------------------------------------------ size bars (Size column)
        readonly DispatcherTimer barsTimer = new DispatcherTimer();
        /// <summary>Gives every row its share of the largest item, so a bloated folder or file stands out at a glance.</summary>
        void UpdateSizeBars()
        {
            bool on = S.B("view.sizeBars", true);
            long max = 0;
            if (on) foreach (FileItem f in view) if (!f.IsDrive && f.Size > max) max = f.Size;
            foreach (FileItem f in view) f.SetSizeFrac(on && max > 0 && f.Size > 0 && !f.IsDrive ? (double)f.Size / max : 0);
        }

        void OnPreviewMouseDown(object s, MouseButtonEventArgs e)
        {
            FileItem f = ItemAt(e.OriginalSource);
            if (e.ChangedButton == MouseButton.Middle)
            {
                if (f != null && f.IsDir) { Host.OpenTab(f.FullPath, true); e.Handled = true; }
                return;
            }
            if (e.ChangedButton != MouseButton.Left) return;
            TextBlock twisty = e.OriginalSource as TextBlock;
            if (twisty != null && (twisty.Tag as string) == "twisty" && f != null && f.CanExpand)
            {
                // plain click: this folder only. Ctrl + click: this folder and every folder inside it.
                if ((Keyboard.Modifiers & ModifierKeys.Control) != 0) ToggleExpandDeep(f); else ToggleExpand(f);
                e.Handled = true; return;
            }   // the small arrow before a folder
            DependencyObject src = e.OriginalSource as DependencyObject;
            dragArmed = false; deferredSelect = null; pressedItem = null; pressOnContent = false; didDrag = false;
            rangeAnchor = -1; rangeLo = -1; rangeHi = -1; rangeBase = null;
            if (Ui.FindParent<ScrollBar>(src) != null || Ui.FindParent<GridViewColumnHeader>(src) != null) return;
            dragStart = e.GetPosition(Cur);
            if (f == null)
            {
                // empty space: clears the selection like Explorer does, and dragging from here draws a selection box
                BoxBegin(e, null);
                return;
            }
            pressedItem = f;
            // Pressing on a name / icon / any cell text starts a file drag. Pressing on the empty part of a row
            // and dragging selects a range of rows instead (WPF's built-in drag selection).
            pressOnContent = e.OriginalSource is TextBlock || e.OriginalSource is Image || e.OriginalSource is System.Windows.Shapes.Ellipse;
            bool selected = Cur.SelectedItems.Contains(f);
            dragArmed = pressOnContent || selected;
            if (Thumbs && !dragArmed && (Keyboard.Modifiers & ModifierKeys.Shift) == 0 && e.ClickCount == 1)
            {
                // Grid: the blank part of a cell (around the picture and the name) starts a selection box.
                // A plain click there, without dragging, still selects that item.
                BoxBegin(e, f);
                return;
            }
            if (!dragArmed && (Keyboard.Modifiers & ModifierKeys.Shift) == 0 && e.ClickCount == 1)
            {
                // Empty part of an unselected row: select it ourselves and let a drag from here sweep a range of rows.
                // (Handled here so the Cur's own "selection follows the pointer" behaviour stays out of the way.)
                ListBoxItem c = Ui.FindParent<ListBoxItem>(src);
                rangeAnchor = c == null ? -1 : Cur.ItemContainerGenerator.IndexFromContainer(c);
                if ((Keyboard.Modifiers & ModifierKeys.Control) != 0) { rangeBase = new HashSet<FileItem>(SelectedItems); Cur.SelectedItems.Add(f); }
                else Cur.SelectedItem = f;
                e.Handled = true;
                if (c != null) c.Focus(); else Cur.Focus();
                Mouse.Capture(Cur);
                return;
            }
            // An already-selected item keeps the whole selection while the button is down, whatever modifier is held
            // (Shift = move, Ctrl = copy). The click is only applied on release if no drag happened.
            // This must also hold for a quick second press on the same row (Windows counts it as a double-click):
            // selecting with Shift+click and grabbing that row straight away used to collapse the selection to one file.
            if (selected && (e.ClickCount == 1 || Cur.SelectedItems.Count > 1))
            {
                deferredSelect = f; deferredMods = Keyboard.Modifiers; deferredClicks = e.ClickCount;
                e.Handled = true; Cur.Focus();
            }
        }

        void OnPreviewMouseUp(object s, MouseButtonEventArgs e)
        {
            if (boxActive) BoxEnd();
            dragArmed = false;
            if (rangeAnchor >= 0) { rangeAnchor = -1; if (Mouse.Captured == Cur) Cur.ReleaseMouseCapture(); }
            if (deferredSelect != null && !didDrag)
            {
                FileItem f = deferredSelect;
                if (deferredClicks >= 2 && deferredMods == ModifierKeys.None) { deferredSelect = null; pressedItem = null; Cur.SelectedItem = f; OpenItem(f); return; }   // a real double-click
                if ((deferredMods & ModifierKeys.Control) != 0) Cur.SelectedItems.Remove(f);
                else if ((deferredMods & ModifierKeys.Shift) == 0 && Cur.SelectedItems.Count > 1) Cur.SelectedItem = f;
            }
            deferredSelect = null;
            if (S.SingleClick && !didDrag && Keyboard.Modifiers == ModifierKeys.None && pressOnContent && pressedItem != null)
            {
                FileItem f = ItemAt(e.OriginalSource);
                if (f == pressedItem && Cur.SelectedItems.Count <= 1) OpenItem(f);
            }
            pressedItem = null;
        }

        /// <summary>Selects every row between the row where the button went down and the row under the pointer.</summary>
        void SweepSelect(MouseEventArgs e)
        {
            Point p = e.GetPosition(Cur);
            if (rangeLo < 0 && Math.Abs(p.Y - dragStart.Y) < 4 && Math.Abs(p.X - dragStart.X) < 4) return;
            e.Handled = true; didDrag = true;
            ScrollViewer sv = Ui.FindChild<ScrollViewer>(Cur);
            if (sv != null) { if (p.Y > Cur.ActualHeight - 14) sv.LineDown(); else if (p.Y < 34) sv.LineUp(); }
            double y = Math.Max(34, Math.Min(Cur.ActualHeight - 6, p.Y));
            ListBoxItem c = Ui.FindParent<ListBoxItem>(Cur.InputHitTest(new Point(Math.Max(4, Math.Min(Cur.ActualWidth - 24, p.X)), y)) as DependencyObject);
            int idx = c == null ? -1 : Cur.ItemContainerGenerator.IndexFromContainer(c);
            if (idx < 0) { if (p.Y > dragStart.Y && view.Count > 0 && rangeLo >= 0 && c == null && p.Y > 34) idx = Math.Max(rangeHi, rangeAnchor); else return; }
            int lo = Math.Min(rangeAnchor, idx), hi = Math.Min(view.Count - 1, Math.Max(rangeAnchor, idx));
            if (lo == rangeLo && hi == rangeHi) return;
            if (rangeLo < 0)
            {
                if (rangeBase == null) Cur.SelectedItems.Clear();
                for (int i = lo; i <= hi; i++) if (!Cur.SelectedItems.Contains(view[i])) Cur.SelectedItems.Add(view[i]);
            }
            else
            {
                for (int i = rangeLo; i <= rangeHi; i++)
                    if ((i < lo || i > hi) && i < view.Count && (rangeBase == null || !rangeBase.Contains(view[i]))) Cur.SelectedItems.Remove(view[i]);
                for (int i = lo; i <= hi; i++)
                    if (i < rangeLo || i > rangeHi) { if (!Cur.SelectedItems.Contains(view[i])) Cur.SelectedItems.Add(view[i]); }
            }
            rangeLo = lo; rangeHi = hi;
        }

        // ------------------------------------------------------------------ box (rubber-band) selection
        readonly Border marquee = new Border();
        readonly DispatcherTimer boxTimer = new DispatcherTimer();
        readonly HashSet<FileItem> boxHits = new HashSet<FileItem>();
        HashSet<FileItem> boxBase = new HashSet<FileItem>();
        bool boxActive, boxMoved; Point boxStart; double boxStartOffset; FileItem boxClick;

        /// <summary>Pixel scroll position of the grid, so a box can keep growing while the view scrolls. The details table scrolls by rows, so it uses 0.</summary>
        double BoxOffset()
        {
            if (!Thumbs) return 0;
            ScrollViewer sv = Ui.FindChild<ScrollViewer>(Cur);
            return sv == null ? 0 : sv.VerticalOffset;
        }

        void BoxBegin(MouseButtonEventArgs e, FileItem clicked)
        {
            bool keep = (Keyboard.Modifiers & (ModifierKeys.Control | ModifierKeys.Shift)) != 0;   // Ctrl / Shift adds to the selection
            boxBase = keep ? new HashSet<FileItem>(SelectedItems) : new HashSet<FileItem>();
            if (!keep && Cur.SelectedItems.Count > 0) Cur.UnselectAll();
            boxHits.Clear(); boxMoved = false; boxActive = true; boxClick = clicked;
            boxStart = e.GetPosition(Cur); boxStartOffset = BoxOffset();
            Cur.Focus(); Mouse.Capture(Cur);
            e.Handled = true;
        }

        void BoxUpdate(Point p)
        {
            if (!boxMoved && Math.Abs(p.X - boxStart.X) < 4 && Math.Abs(p.Y - boxStart.Y) < 4) return;
            boxMoved = true; didDrag = true;
            double w = Cur.ActualWidth, h = Cur.ActualHeight;
            double x0 = boxStart.X, y0 = boxStart.Y + boxStartOffset - BoxOffset();   // where the box started, in today's view
            double x1 = Math.Max(0, Math.Min(w, p.X)), y1 = Math.Max(0, Math.Min(h, p.Y));
            Rect r = new Rect(new Point(Math.Min(x0, x1), Math.Min(y0, y1)), new Point(Math.Max(x0, x1), Math.Max(y0, y1)));
            double top = Math.Max(0, r.Top), bottom = Math.Min(h, r.Bottom);
            marquee.Margin = new Thickness(Math.Max(0, r.Left), top, 0, 0);
            marquee.Width = Math.Max(0, r.Width); marquee.Height = Math.Max(0, bottom - top);
            marquee.Visibility = Visibility.Visible;

            // only rows / cells that are on screen have containers; ones scrolled away keep the state they had
            bool changed = false;
            VirtualizingPanel hostPanel = Ui.FindChild<VirtualizingPanel>(Cur);
            if (hostPanel != null)
            {
                foreach (UIElement child in hostPanel.Children)
                {
                    ListBoxItem c = child as ListBoxItem;
                    FileItem f = c == null ? null : c.DataContext as FileItem;
                    if (f == null) continue;
                    bool hit = false;
                    try
                    {
                        Rect b = c.TransformToAncestor(Cur).TransformBounds(new Rect(0, 0, c.ActualWidth, c.ActualHeight));
                        hit = b.IntersectsWith(r);
                    }
                    catch { continue; }
                    if (hit) { if (boxHits.Add(f)) changed = true; }
                    else if (boxHits.Remove(f)) changed = true;
                }
            }
            if (changed)
            {
                HashSet<FileItem> now = new HashSet<FileItem>(SelectedItems);
                foreach (FileItem f in now) if (!boxHits.Contains(f) && !boxBase.Contains(f)) Cur.SelectedItems.Remove(f);
                foreach (FileItem f in boxHits) if (!now.Contains(f)) Cur.SelectedItems.Add(f);
            }
            if (Thumbs && (p.Y < 0 || p.Y > h)) { if (!boxTimer.IsEnabled) boxTimer.Start(); }
            else boxTimer.Stop();
        }

        /// <summary>Grid only: holding the box past the top or bottom edge scrolls the view.</summary>
        void BoxAutoScroll()
        {
            if (!boxActive || !Thumbs) { boxTimer.Stop(); return; }
            ScrollViewer sv = Ui.FindChild<ScrollViewer>(Cur);
            if (sv == null) { boxTimer.Stop(); return; }
            Point p = Mouse.GetPosition(Cur);
            double h = Cur.ActualHeight;
            double step = p.Y < 0 ? Math.Max(-70, p.Y) : p.Y > h ? Math.Min(70, p.Y - h) : 0;
            if (step == 0) { boxTimer.Stop(); return; }
            sv.ScrollToVerticalOffset(sv.VerticalOffset + step);
            BoxUpdate(p);
        }

        void BoxEnd()
        {
            if (!boxActive) return;
            boxActive = false; boxTimer.Stop(); marquee.Visibility = Visibility.Collapsed;
            if (Mouse.Captured == Cur) Cur.ReleaseMouseCapture();
            if (!boxMoved && boxClick != null)
            {
                // a click on the blank part of a grid cell, without dragging: select that item
                if ((Keyboard.Modifiers & ModifierKeys.Control) != 0)
                {
                    if (Cur.SelectedItems.Contains(boxClick)) Cur.SelectedItems.Remove(boxClick); else Cur.SelectedItems.Add(boxClick);
                }
                else Cur.SelectedItem = boxClick;
            }
            boxClick = null;
        }

        void OnPreviewMouseMove(object s, MouseEventArgs e)
        {
            if (boxActive)
            {
                if (e.LeftButton == MouseButtonState.Pressed) BoxUpdate(e.GetPosition(Cur)); else BoxEnd();
                return;
            }
            if (rangeAnchor >= 0 && e.LeftButton == MouseButtonState.Pressed) { SweepSelect(e); return; }
            if (!dragArmed || e.LeftButton != MouseButtonState.Pressed) return;
            Point p = e.GetPosition(Cur);
            if (Math.Abs(p.X - dragStart.X) < 10 && Math.Abs(p.Y - dragStart.Y) < 10) { e.Handled = true; return; }   // a firm drag only; meanwhile WPF must not drag-select the neighbouring row: a shaky click must never start moving files
            dragArmed = false; didDrag = true;
            List<string> paths = SelectedItems.Where(delegate(FileItem f) { return !f.IsDrive; }).Select(delegate(FileItem f) { return f.FullPath; }).ToList();
            if (paths.Count == 0) return;
            try
            {
                DataObject data = new DataObject(DataFormats.FileDrop, paths.ToArray());
                data.SetData("HyperPane.Source", Path);
                DragDrop.DoDragDrop(Cur, data, DragDropEffects.Copy | DragDropEffects.Move);
            }
            catch (Exception ex) { Log.Error("drag", ex); }
            if (DragFinished != null) DragFinished();   // dropped or cancelled: spring-loaded panes go back to where they were
        }

        // ------------------------------------------------------------------ spring-loaded folders (like macOS)
        // Holding a dragged file over a folder for a moment opens that folder in this pane, so a file can be dropped
        // several levels deep in one motion. When the drag ends the pane returns to the folder it started in.
        readonly DispatcherTimer springTimer = new DispatcherTimer();
        Action springEnded;
        string springPath, springOrigin;
        static event Action DragFinished;
        [System.Runtime.InteropServices.DllImport("user32.dll")]
        static extern short GetAsyncKeyState(int vKey);

        void SpringOver(DragEventArgs e)
        {
            string p = null;
            if (!Miller && S.B("ops.springFolders", true) && e.Data.GetDataPresent(DataFormats.FileDrop))
            {
                FileItem f = ItemAt(e.OriginalSource);
                if (f != null && f.IsDir) p = f.FullPath;
            }
            if (p == springPath) return;
            springTimer.Stop(); springPath = null;
            if (p == null) return;
            try
            {
                // a folder that is itself being dragged never springs open
                string[] dragged = e.Data.GetData(DataFormats.FileDrop) as string[];
                if (dragged != null)
                    foreach (string d in dragged)
                        if (string.Equals(d.TrimEnd('\\'), p.TrimEnd('\\'), StringComparison.OrdinalIgnoreCase)) return;
            }
            catch { }
            springPath = p; springTimer.Start();
        }
        void SpringCancel() { springTimer.Stop(); springPath = null; }
        void SpringOpen()
        {
            springTimer.Stop();
            string p = springPath; springPath = null;
            if (p == null) return;
            if (GetAsyncKeyState(1) >= 0 && GetAsyncKeyState(2) >= 0) return;   // no mouse button held any more: the drag is over
            try { if (!Directory.Exists(p)) return; } catch { return; }
            if (springOrigin == null) springOrigin = Path;
            Navigate(p, true);
        }
        void SpringDragEnded()
        {
            SpringCancel();
            string back = springOrigin; springOrigin = null;
            if (back != null && !string.Equals(back, Path, StringComparison.OrdinalIgnoreCase)) Navigate(back, true);
        }
        void OnDragLeave(object s, DragEventArgs e)
        {
            FrameworkElement fe = s as FrameworkElement;
            if (fe == null) return;
            Point pt = e.GetPosition(fe);
            if (pt.X < 0 || pt.Y < 0 || pt.X >= fe.ActualWidth || pt.Y >= fe.ActualHeight) SpringCancel();
        }

        string DropTarget(DragEventArgs e)
        {
            FileItem f = ItemAt(e.OriginalSource);
            if (f != null && f.IsDir) return f.FullPath;
            return PathUtil.IsVirtual(Path) ? null : Path;
        }
        /// <summary>
        /// True when files dragged out of this same folder view are dropped back on its empty area. In Flat view or
        /// search results the rows come from subfolders, so "moving them here" would silently pull them out of their
        /// folders: that drop is ignored.
        /// </summary>
        bool IsDropOnOwnList(DragEventArgs e, string target)
        {
            try
            {
                if (target == null || !e.Data.GetDataPresent("HyperPane.Source")) return false;
                string from = e.Data.GetData("HyperPane.Source") as string;
                return from != null && string.Equals(from.TrimEnd('\\'), Path.TrimEnd('\\'), StringComparison.OrdinalIgnoreCase)
                    && string.Equals(target.TrimEnd('\\'), Path.TrimEnd('\\'), StringComparison.OrdinalIgnoreCase);
            }
            catch { return false; }
        }
        void OnDragOver(object s, DragEventArgs e)
        {
            string t = DropTarget(e);
            SpringOver(e);
            if (IsDropOnOwnList(e, t)) { e.Handled = true; e.Effects = DragDropEffects.None; return; }
            DropUtil.Over(e, t);
        }
        void OnDrop(object s, DragEventArgs e)
        {
            string t = DropTarget(e);
            SpringCancel();
            if (IsDropOnOwnList(e, t)) { e.Handled = true; return; }
            DropUtil.Drop(e, t, Host);
            // a drop that came from outside HyperPane (e.g. Windows Explorer) also sends a sprung pane back
            if (springOrigin != null) Dispatcher.BeginInvoke(new Action(delegate { SpringDragEnded(); }));
        }

        void OnListKey(object s, KeyEventArgs e)
        {
            if (e.OriginalSource is TextBox) return;
            ModifierKeys mods = Keyboard.Modifiers;
            if (e.Key == Key.Enter && mods == ModifierKeys.None)
            {
                List<FileItem> sel = SelectedItems;
                if (sel.Count == 1) OpenItem(sel[0]);
                else foreach (FileItem f in sel.Take(15)) if (!f.IsDir) Shell.Open(f.FullPath);
                e.Handled = true;
            }
            else if (e.Key == Key.Back && mods == ModifierKeys.None) { GoUp(); e.Handled = true; }
            else if (e.Key == Key.Space && mods == ModifierKeys.None && S.B("view.quickLook", true)) { if (!e.IsRepeat) QuickLookWindow.Toggle(Host, this); e.Handled = true; }   // Quick Look, like macOS
            else if (e.Key == Key.Apps) { Host.ShowContextMenu(this, Cur); e.Handled = true; }
            else if ((e.Key == Key.Add || e.Key == Key.Subtract) && mods == ModifierKeys.None) { SelectPattern(e.Key == Key.Add); e.Handled = true; }
            else if ((e.Key == Key.Right || e.Key == Key.Left) && mods == ModifierKeys.None && !Thumbs)
            {
                // like Finder: Right opens the selected folder in place, Left closes it
                List<FileItem> one = SelectedItems;
                if (one.Count == 1 && one[0].CanExpand && one[0].Expanded != (e.Key == Key.Right)) { ToggleExpand(one[0]); e.Handled = true; }
            }
            else if (S.VimKeys && mods == ModifierKeys.None)
            {
                if (e.Key == Key.J) { MoveSel(1); e.Handled = true; }
                else if (e.Key == Key.K) { MoveSel(-1); e.Handled = true; }
                else if (e.Key == Key.H) { GoUp(); e.Handled = true; }
                else if (e.Key == Key.L) { List<FileItem> sel = SelectedItems; if (sel.Count == 1) OpenItem(sel[0]); e.Handled = true; }
                else if (e.Key == Key.G) { MoveSel(-int.MaxValue / 2); e.Handled = true; }
            }
            else if (S.VimKeys && mods == ModifierKeys.Shift && e.Key == Key.G) { MoveSel(int.MaxValue / 2); e.Handled = true; }
        }

        public void SelectIndex(int i)
        {
            if (Miller)
            {
                ListBox mb = miller.ActiveBox;
                if (mb != null && i >= 0 && i < mb.Items.Count) { mb.SelectedIndex = i; mb.ScrollIntoView(mb.Items[i]); }
                return;
            }
            if (i < 0 || i >= view.Count) return;
            Cur.SelectedIndex = i; Cur.ScrollIntoView(view[i]);
        }

        /// <summary>Quick Look: moves the selection one item without pulling keyboard focus back to the list.</summary>
        public void StepSelection(int delta)
        {
            if (Miller) { miller.Step(delta); return; }
            if (view.Count == 0) return;
            int i = Math.Max(0, Math.Min(view.Count - 1, (Cur.SelectedIndex < 0 ? 0 : Cur.SelectedIndex) + delta));
            Cur.SelectedIndex = i;
            Cur.ScrollIntoView(view[i]);
        }

        void MoveSel(int delta)
        {
            if (view.Count == 0) return;
            int i = Math.Max(0, Math.Min(view.Count - 1, (Cur.SelectedIndex < 0 ? 0 : Cur.SelectedIndex) + delta));
            Cur.SelectedIndex = i;
            Cur.ScrollIntoView(view[i]);
            FocusList();
        }

        // ------------------------------------------------------------------ breadcrumbs
        public void BeginEdit()
        {
            pathBox.Text = PathUtil.IsVirtual(Path) ? "" : Path;
            crumbScroll.Visibility = Visibility.Collapsed; pathBox.Visibility = Visibility.Visible;
            pathBox.Focus(); pathBox.SelectAll();
        }
        void EndEdit()
        {
            if (pathBox.Visibility != Visibility.Visible) return;
            pathBox.Visibility = Visibility.Collapsed; crumbScroll.Visibility = Visibility.Visible;
        }

        void BuildCrumbs()
        {
            UpdatePathButtons();
            crumbs.Children.Clear();
            List<KeyValuePair<string, string>> segs = new List<KeyValuePair<string, string>>();
            segs.Add(new KeyValuePair<string, string>(PathUtil.ThisPC, PathUtil.ThisPC));
            if (Path.StartsWith(PathUtil.TagPrefix)) segs.Add(new KeyValuePair<string, string>(PathUtil.NameOf(Path), Path));
            else if (!PathUtil.IsVirtual(Path))
            {
                string root;
                try { root = System.IO.Path.GetPathRoot(Path); } catch { root = Path; }
                if (string.IsNullOrEmpty(root)) root = Path;
                segs.Add(new KeyValuePair<string, string>(root.TrimEnd('\\'), root));
                string acc = root;
                foreach (string part in Path.Substring(root.Length).Split(new char[] { '\\' }, StringSplitOptions.RemoveEmptyEntries))
                {
                    acc = PathUtil.Combine(acc, part);
                    segs.Add(new KeyValuePair<string, string>(part, acc));
                }
            }
            for (int i = 0; i < segs.Count; i++)
            {
                string full = segs[i].Value; bool last = i == segs.Count - 1;
                Button b = Ui.ToolBtn(i == 0 ? G.PC : null, i == 0 ? null : segs[i].Key, full, delegate { Navigate(full, true); });
                b.Padding = new Thickness(6, 3, 6, 3); b.Cursor = Cursors.Arrow;
                if (last) b.FontWeight = FontWeights.SemiBold;
                DropUtil.Attach(b, delegate(DragEventArgs de) { return full; }, Host);
                b.PreviewMouseDown += delegate(object s, MouseButtonEventArgs e) { if (e.ChangedButton == MouseButton.Middle) { Host.OpenTab(full, true); e.Handled = true; } };
                crumbs.Children.Add(b);
                Button chev = Ui.ToolBtn(null, "›", "Sibling folders", null);
                chev.Padding = new Thickness(4, 2, 4, 3); chev.Cursor = Cursors.Arrow;
                chev.SetResourceReference(Control.ForegroundProperty, "TextDim");
                chev.Click += delegate { ShowSubfolderMenu(chev, full); };
                crumbs.Children.Add(chev);
            }
            Dispatcher.BeginInvoke(DispatcherPriority.Loaded, new Action(delegate { crumbScroll.ScrollToRightEnd(); }));
        }

        void ShowSubfolderMenu(UIElement anchor, string dir)
        {
            ContextMenu m = new ContextMenu();
            try
            {
                List<FileItem> items = Lister.List(dir, S.ShowHidden, CancellationToken.None);
                List<FileItem> dirs = items.Where(delegate(FileItem f) { return f.IsDir; }).ToList();
                if (dir != PathUtil.ThisPC) Lister.Sort(dirs, "Name", false);
                foreach (FileItem f0 in dirs.Take(300))
                {
                    FileItem f = f0;
                    MenuItem mi = Ui.MI(f.Name.Replace("_", "__"), G.Folder, delegate { Navigate(f.FullPath, true); });
                    if (Path.StartsWith(f.FullPath, StringComparison.OrdinalIgnoreCase)) mi.FontWeight = FontWeights.Bold;
                    m.Items.Add(mi);
                }
                if (dirs.Count == 0) { MenuItem none = Ui.MI("(no subfolders)", null, null); none.IsEnabled = false; m.Items.Add(none); }
            }
            catch { }
            Ui.OpenMenu(m, anchor, false);
        }

        // ------------------------------------------------------------------ persistence
        public Dictionary<string, object> ToJson()
        {
            Dictionary<string, object> d = new Dictionary<string, object>();
            d["path"] = Path; d["miller"] = Miller; d["grid"] = Thumbs; d["flat"] = Flat; d["sort"] = SortCol; d["desc"] = SortDesc;
            d["chips"] = new List<string>(Filter.Chips); d["text"] = Filter.Text; d["regex"] = Filter.UseRegex;
            return d;
        }
        public void FromJson(Dictionary<string, object> d)
        {
            SortCol = Json.Str(d, "sort", "Name"); SortDesc = Json.Bool(d, "desc", false);
            Flat = Json.Bool(d, "flat", false);
            Filter = new FilterSpec();
            foreach (object c in Json.List(d, "chips")) Filter.Chips.Add(Convert.ToString(c));
            Filter.Text = Json.Str(d, "text", ""); Filter.UseRegex = Json.Bool(d, "regex", false);
            UpdateHeaders();
            Miller = Json.Bool(d, "miller", false);
            Thumbs = !Miller && Json.Bool(d, "grid", false);
            ShowViews();
            string p = Json.Str(d, "path", PathUtil.ThisPC);
            if (!PathUtil.IsVirtual(p) && !Directory.Exists(p)) p = PathUtil.ThisPC;
            Navigate(p, false);
        }
    }

    /// <summary>Shared drag-and-drop rules: same drive = move, other drive = copy, Shift forces move, Ctrl forces copy.</summary>
    static class DropUtil
    {
        public static bool WantsMove(DragEventArgs e, string[] files, string target)
        {
            if ((e.KeyStates & DragDropKeyStates.ShiftKey) != 0) return true;
            if ((e.KeyStates & DragDropKeyStates.ControlKey) != 0) return false;
            try { return files.Length > 0 && string.Equals(System.IO.Path.GetPathRoot(files[0]), System.IO.Path.GetPathRoot(target), StringComparison.OrdinalIgnoreCase); }
            catch { return false; }
        }

        static string[] Files(DragEventArgs e)
        {
            try { return e.Data.GetDataPresent(DataFormats.FileDrop) ? e.Data.GetData(DataFormats.FileDrop) as string[] : null; } catch { return null; }
        }

        public static void Over(DragEventArgs e, string target)
        {
            e.Handled = true; e.Effects = DragDropEffects.None;
            if (target == null || PathUtil.IsVirtual(target)) return;
            string[] files = Files(e);
            if (files == null || files.Length == 0) return;
            e.Effects = WantsMove(e, files, target) ? DragDropEffects.Move : DragDropEffects.Copy;
        }

        public static void Drop(DragEventArgs e, string target, MainWindow host)
        {
            e.Handled = true;
            string[] files = Files(e);
            if (files == null || files.Length == 0 || target == null || PathUtil.IsVirtual(target)) return;
            if ((e.KeyStates & DragDropKeyStates.AltKey) != 0) { host.OfferLinks(files, target); return; }   // Alt + drop = make a link instead of copying
            bool move = WantsMove(e, files, target);
            string srcDir = "";
            try { srcDir = System.IO.Path.GetDirectoryName(files[0].TrimEnd('\\')) ?? ""; } catch { }
            if (move && string.Equals(srcDir.TrimEnd('\\'), target.TrimEnd('\\'), StringComparison.OrdinalIgnoreCase)) return;   // dropped where it already is
            foreach (string f in files)
                if (string.Equals(f.TrimEnd('\\'), target.TrimEnd('\\'), StringComparison.OrdinalIgnoreCase)) { host.Toast("Cannot drop a folder onto itself"); return; }
            if (move && S.B("ops.confirmDragMove", true))
            {
                string what = files.Length == 1 ? "\u201C" + PathUtil.NameOf(files[0]) + "\u201D" : files.Length.ToString("N0") + " items";
                if (!Ui.Confirm(host, "Move", "Move " + what + " to\n" + target + " ?", "Move")) return;
            }
            // Folder merge (like Finder): a dropped folder that already exists at the target is not blindly overwritten
            string conflict = null;
            if (S.B("ops.folderMerge", true))
            {
                List<string> clash = new List<string>();
                foreach (string f in files)
                {
                    try
                    {
                        string from = f.TrimEnd('\\');
                        string name = System.IO.Path.GetFileName(from);
                        string to = PathUtil.Combine(target, name);
                        if (Directory.Exists(from) && Directory.Exists(to) && !string.Equals(from, to.TrimEnd('\\'), StringComparison.OrdinalIgnoreCase)) clash.Add(name);
                    }
                    catch { }
                }
                if (clash.Count > 0)
                {
                    string exists = clash.Count == 1 ? "A folder named \u201C" + clash[0] + "\u201D already exists" : clash.Count + " folders with the same names already exist";
                    string pick = Ui.Choose(host, "Merge folders?", exists + " in\n" + target + "\n\nMerge adds the files that are missing there and replaces only the ones that are older than yours. Everything else in the existing folder is left alone.", "Merge", "Overwrite all", "Ask for each file", "Cancel");
                    if (pick == null || pick == "Cancel") return;
                    conflict = pick == "Merge" ? "Overwrite if newer" : pick == "Overwrite all" ? "Overwrite" : "Ask";
                }
            }
            Transfers.Copy(files, target, move, conflict);
            host.Toast((move ? "Moving " : "Copying ") + files.Length + (files.Length == 1 ? " item to " : " items to ") + PathUtil.NameOf(target));
            host.ShowTransferUi();
        }

        public static void Attach(FrameworkElement el, Func<DragEventArgs, string> target, MainWindow host)
        {
            el.AllowDrop = true;
            DragEventHandler over = delegate(object s, DragEventArgs e) { Over(e, target(e)); };
            el.DragEnter += over; el.DragOver += over;
            el.Drop += delegate(object s, DragEventArgs e) { Drop(e, target(e), host); };
        }
    }

    /// <summary>macOS-style cascading columns. Each column is its own virtualized list.</summary>
    /// <summary>The blue rectangle drawn while box-selecting in a Miller column.</summary>
    sealed class BoxAdorner : System.Windows.Documents.Adorner
    {
        public Rect R; readonly Brush fill; readonly Pen pen;
        public BoxAdorner(UIElement el, Brush fill, Brush line) : base(el)
        {
            IsHitTestVisible = false; this.fill = fill;
            pen = new Pen(line ?? Brushes.DodgerBlue, 1);
        }
        protected override void OnRender(DrawingContext dc) { if (R.Width > 0 || R.Height > 0) dc.DrawRectangle(fill, pen, R); }
    }

    sealed class MillerView
    {
        public readonly ScrollViewer Host = new ScrollViewer();
        readonly StackPanel cols = new StackPanel();
        readonly FilePane pane;
        readonly List<ListBox> boxes = new List<ListBox>();
        readonly List<string> dirs = new List<string>();
        int activeIndex;

        public MillerView(FilePane p)
        {
            pane = p;
            cols.Orientation = Orientation.Horizontal;
            Host.HorizontalScrollBarVisibility = ScrollBarVisibility.Auto;
            Host.VerticalScrollBarVisibility = ScrollBarVisibility.Disabled;
            Host.Content = cols; Host.Focusable = false;
        }

        /// <summary>Quick Look: move the selection up or down in the column that is in use.</summary>
        public void Step(int delta)
        {
            if (boxes.Count == 0) return;
            ListBox lb = boxes[Math.Max(0, Math.Min(activeIndex, boxes.Count - 1))];
            int n = lb.Items.Count; if (n == 0) return;
            int keep = activeIndex;
            int i = Math.Max(0, Math.Min(n - 1, (lb.SelectedIndex < 0 ? 0 : lb.SelectedIndex) + delta));
            lb.SelectedIndex = i; lb.ScrollIntoView(lb.Items[i]);
            activeIndex = Math.Min(keep, Math.Max(0, boxes.Count - 1));   // stay in the same column while stepping
        }
        public ListBox ActiveBox { get { return boxes.Count == 0 ? null : boxes[Math.Max(0, Math.Min(activeIndex, boxes.Count - 1))]; } }
        public List<FileItem> ActiveItems
        {
            get
            {
                List<FileItem> l = new List<FileItem>(); ListBox b = ActiveBox;
                if (b != null) foreach (object o in b.Items) { FileItem f = o as FileItem; if (f != null) l.Add(f); }
                return l;
            }
        }
        public string ActiveDir { get { return dirs.Count == 0 ? pane.Path : dirs[Math.Max(0, Math.Min(activeIndex, dirs.Count - 1))]; } }
        public List<FileItem> Selected
        {
            get
            {
                List<FileItem> l = new List<FileItem>();
                if (boxes.Count == 0) return l;
                ListBox b = boxes[Math.Max(0, Math.Min(activeIndex, boxes.Count - 1))];
                foreach (object o in b.SelectedItems) { FileItem f = o as FileItem; if (f != null) l.Add(f); }
                return l;
            }
        }
        public void Focus() { if (boxes.Count > 0) boxes[Math.Max(0, Math.Min(activeIndex, boxes.Count - 1))].Focus(); }

        public void SetRoot(string root, List<string> chain)
        {
            cols.Children.Clear(); boxes.Clear(); dirs.Clear(); activeIndex = 0;
            AddColumn(root, 0, chain);
        }
        public void Reload()
        {
            List<string> chain = new List<string>(dirs);
            SetRoot(pane.Path, chain);
        }

        void Trim(int keep)
        {
            while (boxes.Count > keep)
            {
                cols.Children.RemoveAt(cols.Children.Count - 1);
                boxes.RemoveAt(boxes.Count - 1); dirs.RemoveAt(dirs.Count - 1);
            }
            if (activeIndex >= boxes.Count) activeIndex = Math.Max(0, boxes.Count - 1);
        }

        void AddColumn(string dir, int index, List<string> chain)
        {
            Trim(index);
            ListBox lb = new ListBox();
            lb.Width = 250; lb.SelectionMode = SelectionMode.Extended;
            lb.ItemTemplate = (DataTemplate)Application.Current.FindResource("MillerCell");
            TextSearch.SetTextPath(lb, "Name");
            Border wrap = new Border(); wrap.BorderThickness = new Thickness(0, 0, 1, 0);
            wrap.SetResourceReference(Border.BorderBrushProperty, "Border");
            wrap.Child = lb;
            cols.Children.Add(wrap); boxes.Add(lb); dirs.Add(dir);
            int my = index;
            bool hidden = S.ShowHidden;
            // columns follow the pane's sort and filter (folders are never filtered out, so you can still walk the tree)
            string colSort = pane.SortCol; bool colDesc = pane.SortDesc; FilterSpec colFilter = pane.Filter == null ? null : pane.Filter.Clone();
            if (colSort != "Name" && colSort != "Size" && colSort != "Age" && colSort != "Ext" && colSort != "Modified") { colSort = "Name"; colDesc = false; }
            Task.Factory.StartNew(delegate
            {
                List<FileItem> items;
                try
                {
                    items = Lister.List(dir, hidden, CancellationToken.None);
                    if (colFilter != null && dir != PathUtil.ThisPC)
                    {
                        List<FileItem> kept = new List<FileItem>();
                        foreach (FileItem fi in items) { try { if (fi.IsDir || colFilter.Match(fi)) kept.Add(fi); } catch { kept.Add(fi); } }
                        items = kept;
                    }
                    if (dir != PathUtil.ThisPC) Lister.Sort(items, colSort, colDesc);
                }
                catch { items = new List<FileItem>(); }
                lb.Dispatcher.BeginInvoke(new Action(delegate
                {
                    lb.ItemsSource = items;
                    if (chain != null && chain.Count > my + 1)
                    {
                        string next = chain[my + 1];
                        FileItem hit = items.FirstOrDefault(delegate(FileItem f) { return string.Equals(f.FullPath, next, StringComparison.OrdinalIgnoreCase); });
                        if (hit != null) { lb.Tag = chain; lb.SelectedItem = hit; lb.Tag = null; lb.ScrollIntoView(hit); }
                    }
                }));
            });
            lb.SelectionChanged += delegate
            {
                if (boxes.IndexOf(lb) != my) return;
                List<string> ch = lb.Tag as List<string>;
                if (ch == null) activeIndex = my;
                FileItem sel = lb.SelectedItems.Count == 1 ? lb.SelectedItem as FileItem : null;
                if (sel != null && sel.IsDir) AddColumn(sel.FullPath, my + 1, ch); else Trim(my + 1);
                Host.Dispatcher.BeginInvoke(DispatcherPriority.Loaded, new Action(delegate { Host.ScrollToRightEnd(); }));
                pane.RaiseSelection();
            };
            lb.GotKeyboardFocus += delegate { int i = boxes.IndexOf(lb); if (i >= 0) activeIndex = i; };
            // box (rubber-band) selection: drag from empty space inside a column
            bool mbOn = false, mbMoved = false; Point mbStart = new Point(); HashSet<FileItem> mbBase = new HashSet<FileItem>(); BoxAdorner mbAd = null;
            Action mbEnd = delegate
            {
                if (!mbOn) return;
                mbOn = false;
                if (mbAd != null) { System.Windows.Documents.AdornerLayer al = System.Windows.Documents.AdornerLayer.GetAdornerLayer(lb); if (al != null) al.Remove(mbAd); mbAd = null; }
                if (lb.IsMouseCaptured) lb.ReleaseMouseCapture();
            };
            // clicking anywhere in a column, empty space included, makes that column's folder the target for Paste / New folder
            lb.PreviewMouseLeftButtonDown += delegate(object se, MouseButtonEventArgs ee)
            {
                int ai = boxes.IndexOf(lb); if (ai >= 0) activeIndex = ai;
                DependencyObject os = ee.OriginalSource as DependencyObject;
                if (Ui.FindParent<ListBoxItem>(os) == null && Ui.FindParent<System.Windows.Controls.Primitives.ScrollBar>(os) == null)
                {
                    bool keep = (Keyboard.Modifiers & (ModifierKeys.Control | ModifierKeys.Shift)) != 0;   // Ctrl / Shift adds to the selection
                    mbBase = new HashSet<FileItem>();
                    if (keep) { foreach (object so in lb.SelectedItems) { FileItem sf = so as FileItem; if (sf != null) mbBase.Add(sf); } }
                    else lb.UnselectAll();
                    lb.Focus();
                    if (ai >= 0) activeIndex = ai;
                    pane.RaiseSelection();
                    mbOn = true; mbMoved = false; mbStart = ee.GetPosition(lb); lb.CaptureMouse();
                }
            };
            lb.PreviewMouseMove += delegate(object bs, MouseEventArgs be)
            {
                if (!mbOn) return;
                if (be.LeftButton != MouseButtonState.Pressed) { mbEnd(); return; }
                Point bp = be.GetPosition(lb);
                if (!mbMoved && Math.Abs(bp.X - mbStart.X) < 4 && Math.Abs(bp.Y - mbStart.Y) < 4) return;
                mbMoved = true;
                double bw = lb.ActualWidth, bh = lb.ActualHeight;
                Point bq = new Point(Math.Max(0, Math.Min(bw, bp.X)), Math.Max(0, Math.Min(bh, bp.Y)));
                Rect br = new Rect(mbStart, bq);
                if (mbAd == null)
                {
                    System.Windows.Documents.AdornerLayer al = System.Windows.Documents.AdornerLayer.GetAdornerLayer(lb);
                    Brush fill = Host.TryFindResource("Sel") as Brush; if (fill != null) { fill = fill.CloneCurrentValue(); fill.Opacity = 0.45; }
                    Brush line = Host.TryFindResource("Accent") as Brush;
                    if (al != null) { mbAd = new BoxAdorner(lb, fill, line); al.Add(mbAd); }
                }
                if (mbAd != null) { mbAd.R = br; mbAd.InvalidateVisual(); }
                for (int bi = 0; bi < lb.Items.Count; bi++)
                {
                    FileItem bf = lb.Items[bi] as FileItem; ListBoxItem bc = lb.ItemContainerGenerator.ContainerFromIndex(bi) as ListBoxItem;
                    if (bf == null || bc == null) continue;
                    bool hit;
                    try { hit = bc.TransformToAncestor(lb).TransformBounds(new Rect(0, 0, bc.ActualWidth, bc.ActualHeight)).IntersectsWith(br); }
                    catch { continue; }
                    bool want = hit || mbBase.Contains(bf);
                    if (want != lb.SelectedItems.Contains(bf)) { if (want) lb.SelectedItems.Add(bf); else lb.SelectedItems.Remove(bf); }
                }
                be.Handled = true;
            };
            lb.PreviewMouseLeftButtonUp += delegate { mbEnd(); };
            lb.LostMouseCapture += delegate { mbEnd(); };
            Point down = new Point(); bool armed = false, dragged = false;
            // Mouse position in screen pixels. A click on a folder rebuilds the columns and scrolls them sideways under the cursor; measured
            // inside the column that looked like the mouse had moved, and a plain click started a drag (and a "Move" question).
            Func<MouseEventArgs, Point> scr = delegate(MouseEventArgs me) { try { return lb.PointToScreen(me.GetPosition(lb)); } catch { return me.GetPosition(null); } };
            FileItem deferred = null; ModifierKeys deferredMods = ModifierKeys.None; int deferredClicks = 0;
            lb.PreviewMouseLeftButtonDown += delegate(object s, MouseButtonEventArgs e)
            {
                DependencyObject src = e.OriginalSource as DependencyObject;
                deferred = null; dragged = false; armed = false;
                if (Ui.FindParent<ScrollBar>(src) != null) return;
                ListBoxItem c = Ui.FindParent<ListBoxItem>(src);
                armed = c != null; down = scr(e);
                FileItem f = c == null ? null : c.DataContext as FileItem;
                // Pressing on a file that is part of a multi-selection keeps the whole selection while the button is down,
                // so all of it can be dragged. The click itself is applied on release if no drag happened.
                if (f != null && lb.SelectedItems.Count > 1 && lb.SelectedItems.Contains(f))
                {
                    deferred = f; deferredMods = Keyboard.Modifiers; deferredClicks = e.ClickCount;
                    e.Handled = true; lb.Focus();
                }
            };
            lb.PreviewMouseLeftButtonUp += delegate
            {
                armed = false;
                FileItem f = deferred; deferred = null;
                if (f == null || dragged) return;
                if ((deferredMods & ModifierKeys.Control) != 0) lb.SelectedItems.Remove(f);
                else if ((deferredMods & ModifierKeys.Shift) == 0)
                {
                    lb.SelectedItem = f;
                    if (deferredClicks >= 2) { if (f.IsDir) pane.Navigate(f.FullPath, true); else Shell.Open(f.FullPath); }
                }
            };
            lb.PreviewMouseMove += delegate(object s, MouseEventArgs e)
            {
                if (!armed || e.LeftButton != MouseButtonState.Pressed) return;
                Point p = scr(e);
                if (Math.Abs(p.X - down.X) < 10 && Math.Abs(p.Y - down.Y) < 10) { e.Handled = true; return; }   // WPF must not drag-select the neighbouring row meanwhile
                armed = false; dragged = true;
                List<string> paths = new List<string>();
                foreach (object o in lb.SelectedItems) { FileItem f = o as FileItem; if (f != null && !f.IsDrive) paths.Add(f.FullPath); }
                if (paths.Count == 0) return;
                try { DragDrop.DoDragDrop(lb, new DataObject(DataFormats.FileDrop, paths.ToArray()), DragDropEffects.Copy | DragDropEffects.Move); }
                catch (Exception ex) { Log.Error("drag", ex); }
            };
            DropUtil.Attach(lb, delegate(DragEventArgs de)
            {
                ListBoxItem c = Ui.FindParent<ListBoxItem>(de.OriginalSource as DependencyObject);
                FileItem f = c == null ? null : c.DataContext as FileItem;
                if (f != null && f.IsDir) return f.FullPath;
                return PathUtil.IsVirtual(dir) ? null : dir;
            }, pane.Host);
            lb.MouseDoubleClick += delegate(object s, MouseButtonEventArgs e)
            {
                ListBoxItem c = Ui.FindParent<ListBoxItem>(e.OriginalSource as DependencyObject);
                FileItem f = c == null ? null : c.DataContext as FileItem;
                if (f == null) return;
                if (deferred != null) { e.Handled = true; return; }   // pressed on a multi-selection: decided on release
                if (f.IsDir) pane.Navigate(f.FullPath, true); else Shell.Open(f.FullPath);
                e.Handled = true;
            };
            lb.PreviewMouseDown += delegate(object s, MouseButtonEventArgs e)
            {
                if (e.ChangedButton != MouseButton.Middle) return;
                ListBoxItem c = Ui.FindParent<ListBoxItem>(e.OriginalSource as DependencyObject);
                FileItem f = c == null ? null : c.DataContext as FileItem;
                if (f != null && f.IsDir) { pane.Host.OpenTab(f.FullPath, true); e.Handled = true; }
            };
            lb.PreviewMouseRightButtonUp += delegate(object s, MouseButtonEventArgs e)
            {
                // keep the keyboard focus in this column: when the menu closes Windows gives focus back to where it was, and that decides the target folder
                if (!lb.IsKeyboardFocusWithin) lb.Focus();
                int i = boxes.IndexOf(lb); if (i >= 0) activeIndex = i;
                if (Ui.FindParent<ListBoxItem>(e.OriginalSource as DependencyObject) == null) lb.UnselectAll();
                if (i >= 0) activeIndex = i;
                pane.Host.ShowContextMenu(pane, lb);
                e.Handled = true;
            };
            lb.PreviewKeyDown += delegate(object s, KeyEventArgs e)
            {
                int i = boxes.IndexOf(lb);
                if (e.Key == Key.Right && i + 1 < boxes.Count)
                {
                    ListBox nx = boxes[i + 1];
                    if (nx.Items.Count > 0 && nx.SelectedIndex < 0) nx.SelectedIndex = 0;
                    FocusItem(nx); e.Handled = true;
                }
                else if (e.Key == Key.Left && i > 0) { FocusItem(boxes[i - 1]); e.Handled = true; }
                else if (e.Key == Key.Space && Keyboard.Modifiers == ModifierKeys.None && S.B("view.quickLook", true))
                {
                    if (!e.IsRepeat) QuickLookWindow.Toggle(pane.Host, pane);   // Quick Look works in the columns view too
                    e.Handled = true;
                }
                else if (e.Key == Key.Enter)
                {
                    FileItem f = lb.SelectedItem as FileItem;
                    if (f != null && !f.IsDir) Shell.Open(f.FullPath);
                    e.Handled = true;
                }
            };
        }

        static void FocusItem(ListBox lb)
        {
            lb.Dispatcher.BeginInvoke(DispatcherPriority.Input, new Action(delegate
            {
                ListBoxItem c = lb.SelectedItem == null ? null : lb.ItemContainerGenerator.ContainerFromItem(lb.SelectedItem) as ListBoxItem;
                if (c != null) c.Focus(); else lb.Focus();
            }));
        }
    }
}
