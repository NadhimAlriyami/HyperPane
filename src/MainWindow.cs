// HyperPane - Designed by Nadhim Al.riyami
// Main window: 5-zone layout (tab/command bar, sidebar, multi-pane workspace, inspector, status/queue bar).
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;

namespace HyperPane
{
    /// <summary>One tab = 1, 2 or 4 independent panes plus its pin / lock / colour state.</summary>
    sealed class TabView
    {
        public readonly MainWindow Host;
        public string CustomTitle = "", Color = "", LockRoot = "";
        public bool Pinned, Locked;
        public int Layout = 1, ActiveIndex;
        public readonly List<FilePane> Panes = new List<FilePane>();
        public readonly Grid Root = new Grid();
        public WebTab Web;   // set for a browser tab: the page replaces the folder panes
        public bool FolderOn;   // browser tab with a folder pane shown beside the page (the "Folder" switch)
        public WebTab Side; public bool SideOn;   // a web page shown beside the folder panes (the "Web" switch in the command bar)

        public TabView(MainWindow host) { Host = host; }

        public FilePane Active { get { return Panes[Math.Max(0, Math.Min(ActiveIndex, Math.Min(Layout, Panes.Count) - 1))]; } }
        public string Title { get { return CustomTitle.Length > 0 ? CustomTitle : Web != null ? Web.Title : PathUtil.NameOf(Active.Path); } }

        public FilePane AddPane(string path, bool navigate)
        {
            FilePane p = new FilePane(Host);
            p.Tab = this;
            Panes.Add(p);
            Host.WirePane(p);
            if (navigate) p.Navigate(path, false);
            return p;
        }

        public void SetLayout(int n)
        {
            if (Web != null) return;
            if (n != 1 && n != 2 && n != 4) n = 1;
            while (Panes.Count < n) AddPane(Active.Path, true);
            Layout = n;
            if (ActiveIndex >= n) ActiveIndex = 0;
            BuildGrid();
        }

        public void ToggleSide()
        {
            if (Web != null || !S.B("web.enabled", true)) return;
            if (Side == null) { Side = new WebTab(Host, this, S.Get("web.home", "https://www.google.com"), true); SideOn = true; }
            else SideOn = !SideOn;
            BuildGrid(); Host.SyncCommandBar();
        }

        Grid grid;
        public void BuildGrid()
        {
            if (grid != null && grid != Root) { grid.Children.Clear(); grid.ColumnDefinitions.Clear(); grid.RowDefinitions.Clear(); }   // release the panes from the old inner grid first
            Root.Children.Clear(); Root.ColumnDefinitions.Clear(); Root.RowDefinitions.Clear();
            if (Web != null)
            {
                if (FolderOn) { Grid.SetRow(Panes[0], 0); Split(Panes[0], Web.Root); }
                else Root.Children.Add(Web.Root);
                return;
            }
            if (Side != null && SideOn)
            {
                // folder panes on the left, the web page on the right
                Grid inner = new Grid(); grid = inner; BuildPanes(inner);
                Split(inner, Side.Root);
                return;
            }
            grid = Root; BuildPanes(Root);
        }

        void Split(UIElement left, UIElement right)
        {
            Root.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star), MinWidth = 220 });
            Root.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(5) });
            Root.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star), MinWidth = 220 });
            Grid.SetColumn(left, 0); Root.Children.Add(left);
            GridSplitter sp = new GridSplitter(); sp.Width = 5; sp.HorizontalAlignment = HorizontalAlignment.Stretch; sp.VerticalAlignment = VerticalAlignment.Stretch;
            sp.ResizeBehavior = GridResizeBehavior.PreviousAndNext; sp.SetResourceReference(Control.BackgroundProperty, "Border");
            Grid.SetColumn(sp, 1); Root.Children.Add(sp);
            Grid.SetColumn(right, 2); Root.Children.Add(right);
        }

        public void ToggleFolder()
        {
            if (Web == null) return;
            FolderOn = !FolderOn; BuildGrid(); Host.SyncCommandBar();
            if (FolderOn) Active.FocusList();
        }

        void BuildPanes(Grid Root)
        {
            if (Layout == 1) { Place(Root, Panes[0], 0, 0); return; }
            Root.ColumnDefinitions.Add(new ColumnDefinition());
            ColumnDefinition sc = new ColumnDefinition(); sc.Width = new GridLength(5); Root.ColumnDefinitions.Add(sc);
            Root.ColumnDefinitions.Add(new ColumnDefinition());
            if (Layout == 4)
            {
                Root.RowDefinitions.Add(new RowDefinition());
                RowDefinition sr = new RowDefinition(); sr.Height = new GridLength(5); Root.RowDefinitions.Add(sr);
                Root.RowDefinitions.Add(new RowDefinition());
            }
            Place(Root, Panes[0], 0, 0); Place(Root, Panes[1], 0, 2);
            GridSplitter v = new GridSplitter();
            v.Width = 5; v.HorizontalAlignment = HorizontalAlignment.Stretch; v.VerticalAlignment = VerticalAlignment.Stretch;
            v.ResizeBehavior = GridResizeBehavior.PreviousAndNext; v.SetResourceReference(Control.BackgroundProperty, "Border");
            Grid.SetColumn(v, 1); if (Layout == 4) Grid.SetRowSpan(v, 3);
            Root.Children.Add(v);
            if (Layout == 4)
            {
                Place(Root, Panes[2], 2, 0); Place(Root, Panes[3], 2, 2);
                GridSplitter h = new GridSplitter();
                h.Height = 5; h.HorizontalAlignment = HorizontalAlignment.Stretch; h.VerticalAlignment = VerticalAlignment.Stretch;
                h.ResizeDirection = GridResizeDirection.Rows; h.ResizeBehavior = GridResizeBehavior.PreviousAndNext;
                h.SetResourceReference(Control.BackgroundProperty, "Border");
                Grid.SetRow(h, 1); Grid.SetColumnSpan(h, 3);
                Root.Children.Add(h);
            }
        }
        static void Place(Grid g, FilePane p, int row, int col) { Grid.SetRow(p, row); Grid.SetColumn(p, col); g.Children.Add(p); }

        public Dictionary<string, object> ToJson()
        {
            Dictionary<string, object> d = new Dictionary<string, object>();
            d["title"] = CustomTitle; d["color"] = Color; d["pinned"] = Pinned; d["locked"] = Locked; d["lockRoot"] = LockRoot;
            d["layout"] = Layout; d["active"] = ActiveIndex;
            if (Web == null && Side != null) d["side"] = Side.Url;
            if (Web == null) d["sideOn"] = SideOn && Side != null;
            if (Web != null) d["folderOn"] = FolderOn;
            if (Web != null)
            {
                int act; List<object> wp = Web.PagesJson(out act);
                d["web"] = wp != null ? Json.Str(Json.Obj(wp[0]), "url", Web.Url) : Web.Url;
                if (wp != null) { d["webTabs"] = wp; d["webActive"] = act; }
            }
            List<object> ps = new List<object>();
            for (int i = 0; i < Math.Min(Layout, Panes.Count); i++) ps.Add(Panes[i].ToJson());
            d["panes"] = ps;
            return d;
        }

        public static TabView FromJson(MainWindow host, Dictionary<string, object> d)
        {
            TabView t = new TabView(host);
            t.CustomTitle = Json.Str(d, "title", ""); t.Color = Json.Str(d, "color", "");
            t.Pinned = Json.Bool(d, "pinned", false);
            List<object> ps = Json.List(d, "panes");
            if (ps.Count == 0) { t.AddPane(PathUtil.ThisPC, true); }
            foreach (object o in ps)
            {
                Dictionary<string, object> pd = Json.Obj(o);
                FilePane p = t.AddPane(null, false);
                if (pd != null) p.FromJson(pd); else p.Navigate(PathUtil.ThisPC, false);
            }
            int layout = Json.Int(d, "layout", 1);
            t.Layout = layout == 4 && t.Panes.Count >= 4 ? 4 : layout == 2 && t.Panes.Count >= 2 ? 2 : 1;
            t.ActiveIndex = Math.Max(0, Math.Min(Json.Int(d, "active", 0), t.Layout - 1));
            t.Locked = Json.Bool(d, "locked", false); t.LockRoot = Json.Str(d, "lockRoot", "");
            string webUrl = Json.Str(d, "web", "");
            if (webUrl.Length > 0 && S.B("web.enabled", true))
            {
                t.Web = new WebTab(host, t, webUrl);
                List<object> wt = Json.List(d, "webTabs");
                if (wt.Count > 1) t.Web.RestorePages(wt, Json.Int(d, "webActive", 0), Json.Obj(wt[0]));
            }
            string sideUrl = Json.Str(d, "side", "");
            if (t.Web == null && sideUrl.Length > 0 && S.B("web.enabled", true)) { t.Side = new WebTab(host, t, sideUrl, true); t.SideOn = Json.Bool(d, "sideOn", false); }
            if (t.Web != null) t.FolderOn = Json.Bool(d, "folderOn", false);
            t.BuildGrid();
            return t;
        }

        public void Dispose() { foreach (FilePane p in Panes) p.DisposePane(); if (Web != null) Web.Dispose(); if (Side != null) Side.Dispose(); }
    }

    sealed partial class MainWindow : Window
    {
        public readonly List<TabView> Tabs = new List<TabView>();
        public TabView Current;

        readonly StackPanel tabStrip = new StackPanel();
        readonly Grid workspace = new Grid();
        readonly Grid center = new Grid();
        Sidebar sidebar; Inspector inspector;
        ColumnDefinition sidebarCol, inspectorCol;
        GridSplitter sidebarSplit, inspectorSplit;

        // command bar
        readonly StackPanel chipPanel = new StackPanel();
        readonly TextBox filterBox = new TextBox();
        readonly TextBlock filterHint = new TextBlock();
        ToggleButton regexBtn, flatBtn, millerBtn, gridBtn, lay1, lay2, lay4, sidebarBtn, inspectorBtn, termBtn, queueBtn;
        Button backBtn, fwdBtn, upBtn;
        bool syncing;
        readonly DispatcherTimer filterTimer = new DispatcherTimer();
        readonly DispatcherTimer selTimer = new DispatcherTimer();
        readonly DispatcherTimer uiTimer = new DispatcherTimer();
        readonly DispatcherTimer toastTimer = new DispatcherTimer();
        readonly DispatcherTimer sessionTimer = new DispatcherTimer();

        // status bar
        readonly TextBlock statusLeft = new TextBlock(), statusToast = new TextBlock(), statusQueue = new TextBlock(), statusLink = new TextBlock();
        QueuePanel queuePanel; TerminalPanel terminal; TransferWindow transferWin;
        int lastTransferVersion = -1, lastActiveJobs;
        public bool ReallyClose;

        public FilePane ActivePane { get { return Current == null ? null : Current.Active; } }

        public MainWindow()
        {
            Title = AppInfo.Name;
            Width = Math.Max(900, S.I("win.w", 1500)); Height = Math.Max(560, S.I("win.h", 900));
            MinWidth = 760; MinHeight = 440;
            WindowStartupLocation = WindowStartupLocation.CenterScreen;
            UseLayoutRounding = true;
            SetResourceReference(BackgroundProperty, "Bg");
            SetResourceReference(ForegroundProperty, "Text");
            SetResourceReference(FontSizeProperty, "FontSz");
            SetResourceReference(FontFamilyProperty, "FontFam");
            TextOptions.SetTextFormattingMode(this, TextFormattingMode.Display);
            SourceInitialized += delegate { Native.DarkTitleBar(this, Theme.Bg); };
            try { Icon = System.Windows.Media.Imaging.BitmapFrame.Create(new Uri(AppInfo.ExePath)); } catch { }
            try
            {
                using (System.Drawing.Icon ic = System.Drawing.Icon.ExtractAssociatedIcon(AppInfo.ExePath))
                    Icon = System.Windows.Interop.Imaging.CreateBitmapSourceFromHIcon(ic.Handle, Int32Rect.Empty, System.Windows.Media.Imaging.BitmapSizeOptions.FromEmptyOptions());
            }
            catch { }

            RegisterCommands();
            Keymap.Load();
            BuildUi();

            Transfers.AskConflict = AskConflict;
            Transfers.ReleaseFile = delegate(string path) { Dispatcher.Invoke(new Action(delegate { if (inspector != null) inspector.ReleaseMedia(); })); };
            Transfers.LoadPersisted();
            Transfers.Start();
            Tags.Changed += delegate { ForEachPane(delegate(FilePane p) { p.RefreshTagDots(); }); sidebar.Rebuild(); UpdateInspector(); };
            S.Changed += OnSettingChanged;

            filterTimer.Interval = TimeSpan.FromMilliseconds(170);
            filterTimer.Tick += delegate { filterTimer.Stop(); FilePane p = ActivePane; if (p != null) p.Refilter(); };
            selTimer.Interval = TimeSpan.FromMilliseconds(90);
            selTimer.Tick += delegate { selTimer.Stop(); UpdateInspector(); };
            uiTimer.Interval = TimeSpan.FromMilliseconds(300);
            uiTimer.Tick += delegate { PollTransfers(); };
            uiTimer.Start();
            toastTimer.Interval = TimeSpan.FromSeconds(5);
            toastTimer.Tick += delegate { toastTimer.Stop(); statusToast.Text = ""; };
            sessionTimer.Interval = TimeSpan.FromSeconds(45);
            sessionTimer.Tick += delegate { SaveSession(); };
            sessionTimer.Start();

            PreviewKeyDown += OnPreviewKey;
            Activated += delegate { UpdateQuickBar(); };   // something may have been copied in another program
            ContentRendered += delegate
            {
                if (StartupMs > 0) return;
                try { StartupMs = (DateTime.Now - System.Diagnostics.Process.GetCurrentProcess().StartTime).TotalMilliseconds; } catch { StartupMs = 1; }
                System.Threading.ThreadPool.QueueUserWorkItem(delegate { Overwritten.Prune(); });
                AutoBackup.Start();
                DispatcherTimer perfOnce = new DispatcherTimer(); perfOnce.Interval = TimeSpan.FromSeconds(8);
                perfOnce.Tick += delegate { perfOnce.Stop(); PerfReport(true); };
                perfOnce.Start();
            };
            Closing += OnClosing;
            StateChanged += delegate
            {
                if (WindowState == WindowState.Minimized) Dispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle, new Action(Native.TrimMemory));   // hand unused memory back
                if (WindowState == WindowState.Minimized && S.B("general.minimizeToTray", false)) HideToTray();
            };

            RestoreStartupSession();
            if (Transfers.AnyActive) ShowTransferUi();
        }

        // ================================================================== layout
        void BuildUi()
        {
            DockPanel root = new DockPanel();

            // ---------- zone 1a: tab bar ----------
            Border tabBar = new Border(); tabBar.Height = 38; tabBar.SetResourceReference(Border.BackgroundProperty, "Bg");
            DockPanel tb = new DockPanel(); tb.LastChildFill = true;
            sidebarBtn = Ui.Toggle(G.DockLeft, null, "Toggle sidebar", delegate(bool on) { S.Set("ui.sidebar", on); ApplyPanels(); });
            sidebarBtn.Margin = new Thickness(6, 0, 4, 0);
            DockPanel.SetDock(sidebarBtn, Dock.Left); tb.Children.Add(sidebarBtn);
            StackPanel right = new StackPanel(); right.Orientation = Orientation.Horizontal; right.Margin = new Thickness(4, 0, 6, 0);
            right.Children.Add(Ui.ToolBtn(G.Library, "Workspaces", "Save / load named workspaces", null));
            ((Button)right.Children[0]).Click += delegate(object s, RoutedEventArgs e) { ShowWorkspaceMenu((UIElement)s); };
            Button undoHist = Ui.ToolBtn("\uE7A7", "Undo", "Undo history: your last renames, moves and deletes, newest first. Pick one to undo everything back to it.", null);
            undoHist.Click += delegate(object s, RoutedEventArgs e) { ShowUndoMenu((UIElement)s); };
            right.Children.Add(undoHist);
            inspectorBtn = Ui.Toggle(G.DockRight, null, "Toggle inspector", delegate(bool on) { S.Set("ui.inspector", on); ApplyPanels(); });
            right.Children.Add(inspectorBtn);
            right.Children.Add(Ui.ToolBtn(G.Settings, null, "Settings", delegate { OpenSettings(null); }));
            DockPanel.SetDock(right, Dock.Right); tb.Children.Add(right);
            ScrollViewer tabScroll = new ScrollViewer();
            tabScroll.HorizontalScrollBarVisibility = ScrollBarVisibility.Hidden; tabScroll.VerticalScrollBarVisibility = ScrollBarVisibility.Disabled;
            tabStrip.Orientation = Orientation.Horizontal; tabStrip.VerticalAlignment = VerticalAlignment.Bottom;
            tabScroll.Content = tabStrip; tabScroll.Focusable = false;
            tabScroll.PreviewMouseWheel += delegate(object s, MouseWheelEventArgs e) { tabScroll.ScrollToHorizontalOffset(tabScroll.HorizontalOffset - e.Delta); e.Handled = true; };
            tb.Children.Add(tabScroll);
            tabBar.Child = tb;
            DockPanel.SetDock(tabBar, Dock.Top); root.Children.Add(tabBar);

            // ---------- zone 1b: command bar ----------
            Border cmdBar = new Border(); cmdBar.Height = 42; cmdBar.BorderThickness = new Thickness(0, 1, 0, 1);
            cmdBar.SetResourceReference(Border.BackgroundProperty, "Panel"); cmdBar.SetResourceReference(Border.BorderBrushProperty, "Border");
            DockPanel cb = new DockPanel(); cb.LastChildFill = true;
            StackPanel nav = new StackPanel(); nav.Orientation = Orientation.Horizontal; nav.Margin = new Thickness(6, 0, 2, 0);
            backBtn = Ui.ToolBtn(G.Back, null, "Back", delegate { Do("nav.back"); });
            fwdBtn = Ui.ToolBtn(G.Forward, null, "Forward", delegate { Do("nav.forward"); });
            upBtn = Ui.ToolBtn(G.Up, null, "Up one level", delegate { Do("nav.up"); });
            nav.Children.Add(backBtn); nav.Children.Add(fwdBtn); nav.Children.Add(upBtn);
            nav.Children.Add(Ui.ToolBtn(G.Refresh, null, "Refresh", delegate { Do("nav.refresh"); }));
            nav.Children.Add(Ui.ToolBtn(G.Home, null, "This PC", delegate { Do("nav.home"); }));
            DockPanel.SetDock(nav, Dock.Left); cb.Children.Add(nav);

            StackPanel tools = new StackPanel(); tools.Orientation = Orientation.Horizontal; tools.Margin = new Thickness(2, 0, 6, 0);
            flatBtn = Ui.Toggle(G.Flat, "Flat", "Flatten folder: show every file in all subfolders as one list", delegate(bool on) { FilePane p = ActivePane; if (p == null) return; p.Flat = on; p.SearchMode = false; if (p.Miller && on) p.SetMiller(false); else p.Navigate(p.Path, false); SyncCommandBar(); });
            millerBtn = Ui.Toggle(G.Columns, "Miller", "Miller columns / details table", delegate(bool on) { FilePane p = ActivePane; if (p == null) return; if (on) p.Flat = false; p.SetMiller(on); SyncCommandBar(); });
            gridBtn = Ui.Toggle(G.Picture, "Grid", "Thumbnail grid / details table  (Ctrl+scroll changes thumbnail size)", delegate(bool on) { FilePane p = ActivePane; if (p == null) return; p.SetGrid(on); SyncCommandBar(); });
            lay1 = Ui.Toggle(null, "1", "Single pane", delegate { SetLayout(1); });
            lay2 = Ui.Toggle(null, "2", "Dual pane", delegate { SetLayout(2); });
            lay4 = Ui.Toggle(null, "4", "Quad pane", delegate { SetLayout(4); });
            tools.Children.Add(flatBtn); tools.Children.Add(millerBtn); tools.Children.Add(gridBtn);
            tools.Children.Add(Sep()); tools.Children.Add(lay1); tools.Children.Add(lay2); tools.Children.Add(lay4);
            linkBtn = Ui.Toggle(G.Link, "Link", "Link panes: opening a subfolder (or going back up) in the active pane does the same in the other panes. Needs two or four panes. Ctrl+Alt+L", delegate(bool on) { S.Set("panes.linked", on); });
            linkBtn.IsChecked = S.B("panes.linked", false);
            tools.Children.Add(linkBtn);
            webSideBtn = Ui.Toggle(G.Network, "Web", "Show a web page beside the folder: a browser on the right half of this tab. Click again to hide it (the page is kept).", delegate(bool on) { if (syncing) return; if (Current != null && Current.Web == null && (Current.SideOn != on)) Current.ToggleSide(); });
            folderSideBtn = Ui.Toggle(G.Folder, "Folder", "Show a folder beside this web page. Click again to hide it.", delegate(bool on) { if (syncing) return; if (Current != null && Current.Web != null && Current.FolderOn != on) Current.ToggleFolder(); });
            folderSideBtn.Visibility = Visibility.Collapsed;
            tools.Children.Add(webSideBtn); tools.Children.Add(folderSideBtn); tools.Children.Add(Sep());
            tools.Children.Add(Ui.ToolBtn(G.Rename, "Rename", "Bulk rename", delegate { Do("tool.rename"); }));
            tools.Children.Add(Ui.ToolBtn(G.Sync, "Sync", "Folder sync / diff", delegate { Do("tool.sync"); }));
            tools.Children.Add(Ui.ToolBtn(G.Duplicate, "Duplicates", "Find duplicate files", delegate { Do("tool.duplicates"); }));
            tools.Children.Add(Ui.ToolBtn(G.Terminal, "Terminal", "Open terminal here", delegate { Do("tool.terminalHere"); }));
            DockPanel.SetDock(tools, Dock.Right); cb.Children.Add(tools);

            cb.Children.Add(BuildFilterBox());
            cmdBar.Child = cb;
            DockPanel.SetDock(cmdBar, Dock.Top); root.Children.Add(cmdBar);

            // ---------- zone 5: status bar ----------
            Border status = new Border(); status.Height = 28; status.BorderThickness = new Thickness(0, 1, 0, 0);
            status.SetResourceReference(Border.BackgroundProperty, "Panel"); status.SetResourceReference(Border.BorderBrushProperty, "Border");
            DockPanel sb = new DockPanel(); sb.LastChildFill = true;
            StackPanel sr = new StackPanel(); sr.Orientation = Orientation.Horizontal; sr.Margin = new Thickness(0, 0, 8, 0);
            statusQueue.VerticalAlignment = VerticalAlignment.Center; statusQueue.Margin = new Thickness(0, 0, 6, 0);
            statusQueue.SetResourceReference(TextBlock.ForegroundProperty, "Accent");
            sr.Children.Add(statusQueue);
            queueBtn = Ui.Toggle(G.Download, null, "Transfer queue", delegate(bool on) { ShowQueue(on); });
            termBtn = Ui.Toggle(G.Terminal, null, "Mini terminal", delegate(bool on) { ShowTerminal(on); });
            queueBtn.Padding = new Thickness(6, 2, 6, 2); termBtn.Padding = new Thickness(6, 2, 6, 2);
            sr.Children.Add(BuildZoom());
            sr.Children.Add(queueBtn); sr.Children.Add(termBtn);
            TextBlock credit = Ui.Label(AppInfo.Credit, true); credit.Margin = new Thickness(10, 0, 0, 0); credit.FontSize = 11.5;
            sr.Children.Add(credit);
            DockPanel.SetDock(sr, Dock.Right); sb.Children.Add(sr);
            statusToast.VerticalAlignment = VerticalAlignment.Center; statusToast.Margin = new Thickness(14, 0, 0, 0);
            statusToast.SetResourceReference(TextBlock.ForegroundProperty, "Warn");
            DockPanel.SetDock(statusToast, Dock.Right); sb.Children.Add(statusToast);
            statusLeft.VerticalAlignment = VerticalAlignment.Center; statusLeft.Margin = new Thickness(10, 0, 0, 0);
            statusLeft.TextTrimming = TextTrimming.CharacterEllipsis;
            statusLeft.SetResourceReference(TextBlock.ForegroundProperty, "TextDim");
            // yellow reminder in the status bar while panes are linked
            statusLink.Text = "LINKED PANES ON  \u2014  folders open together in every pane (Ctrl+Alt+L to turn off)";
            statusLink.VerticalAlignment = VerticalAlignment.Center; statusLink.Margin = new Thickness(12, 0, 0, 0); statusLink.FontWeight = FontWeights.SemiBold;
            statusLink.SetResourceReference(TextBlock.ForegroundProperty, "Warn");
            statusLink.Visibility = S.B("panes.linked", false) ? Visibility.Visible : Visibility.Collapsed;
            DockPanel.SetDock(statusLink, Dock.Left); DockPanel.SetDock(statusLeft, Dock.Left);
            sb.Children.Add(statusLeft);
            sb.Children.Add(statusLink);
            status.Child = sb;
            DockPanel.SetDock(status, Dock.Bottom); root.Children.Add(status);
            Border qb = BuildQuickBar(); DockPanel.SetDock(qb, Dock.Bottom); root.Children.Add(qb);

            // ---------- zone 5b: dockable queue + terminal ----------
            queuePanel = new QueuePanel(this);
            DockPanel.SetDock(queuePanel.Root, Dock.Bottom); root.Children.Add(queuePanel.Root);
            terminal = new TerminalPanel(this);
            DockPanel.SetDock(terminal.Root, Dock.Bottom); root.Children.Add(terminal.Root);

            // ---------- zones 2-4: sidebar | workspace | inspector ----------
            sidebarCol = new ColumnDefinition(); sidebarCol.Width = new GridLength(S.I("ui.sidebarW", 236)); sidebarCol.MinWidth = 0;
            ColumnDefinition s1 = new ColumnDefinition(); s1.Width = new GridLength(4);
            ColumnDefinition mid = new ColumnDefinition(); mid.Width = new GridLength(1, GridUnitType.Star); mid.MinWidth = 200;
            ColumnDefinition s2 = new ColumnDefinition(); s2.Width = new GridLength(4);
            inspectorCol = new ColumnDefinition(); inspectorCol.Width = new GridLength(S.I("ui.inspectorW", 320)); inspectorCol.MinWidth = 0;
            center.ColumnDefinitions.Add(sidebarCol); center.ColumnDefinitions.Add(s1); center.ColumnDefinitions.Add(mid);
            center.ColumnDefinitions.Add(s2); center.ColumnDefinitions.Add(inspectorCol);

            sidebar = new Sidebar(this);
            Grid.SetColumn(sidebar.Root, 0); center.Children.Add(sidebar.Root);
            sidebarSplit = new GridSplitter(); sidebarSplit.Width = 4; sidebarSplit.HorizontalAlignment = HorizontalAlignment.Stretch;
            sidebarSplit.ResizeBehavior = GridResizeBehavior.PreviousAndNext;
            Grid.SetColumn(sidebarSplit, 1); center.Children.Add(sidebarSplit);
            Grid.SetColumn(workspace, 2); center.Children.Add(workspace);
            inspectorSplit = new GridSplitter(); inspectorSplit.Width = 4; inspectorSplit.HorizontalAlignment = HorizontalAlignment.Stretch;
            inspectorSplit.ResizeBehavior = GridResizeBehavior.PreviousAndNext;
            Grid.SetColumn(inspectorSplit, 3); center.Children.Add(inspectorSplit);
            inspector = new Inspector(this);
            Grid.SetColumn(inspector.Root, 4); center.Children.Add(inspector.Root);
            root.Children.Add(center);

            Content = root;
            ApplyPanels();
        }

        static Border Sep()
        {
            Border b = new Border(); b.Width = 1; b.Height = 18; b.Margin = new Thickness(6, 0, 6, 0);
            b.SetResourceReference(Border.BackgroundProperty, "Scroll");
            return b;
        }

        public void ApplyPanels()
        {
            bool sb = S.B("ui.sidebar", true), ins = S.B("ui.inspector", true);
            sidebarBtn.IsChecked = sb; inspectorBtn.IsChecked = ins;
            if (sidebar.Root.Visibility == Visibility.Visible && sidebarCol.ActualWidth > 60) S.Set("ui.sidebarW", (int)sidebarCol.ActualWidth);
            if (inspector.Root.Visibility == Visibility.Visible && inspectorCol.ActualWidth > 60) S.Set("ui.inspectorW", (int)inspectorCol.ActualWidth);
            sidebar.Root.Visibility = sb ? Visibility.Visible : Visibility.Collapsed;
            sidebarSplit.Visibility = sb ? Visibility.Visible : Visibility.Collapsed;
            sidebarCol.Width = new GridLength(sb ? Math.Max(140, S.I("ui.sidebarW", 236)) : 0);
            inspector.Root.Visibility = ins ? Visibility.Visible : Visibility.Collapsed;
            inspectorSplit.Visibility = ins ? Visibility.Visible : Visibility.Collapsed;
            inspectorCol.Width = new GridLength(ins ? Math.Max(200, S.I("ui.inspectorW", 320)) : 0);
            if (ins) UpdateInspector();
        }

        /// <summary>Called when a copy / move starts: progress shows in the small floating window, or in the docked queue if that is switched off.</summary>
        public void ShowTransferUi() { if (!S.B("ops.progressWindow", true)) ShowQueue(true); }
        public void ShowQueue(bool on) { queuePanel.Root.Visibility = on ? Visibility.Visible : Visibility.Collapsed; queueBtn.IsChecked = on; if (on) queuePanel.Update(); }
        public void ShowTerminal(bool on) { terminal.Root.Visibility = on ? Visibility.Visible : Visibility.Collapsed; termBtn.IsChecked = on; if (on) terminal.FocusInput(); }
        public bool TerminalVisible { get { return terminal.Root.Visibility == Visibility.Visible; } }
        public bool QueueVisible { get { return queuePanel.Root.Visibility == Visibility.Visible; } }

        public void Toast(string msg)
        {
            statusToast.Text = msg; toastTimer.Stop(); toastTimer.Start();
        }

        // ================================================================== filter chips
        UIElement BuildFilterBox()
        {
            Border box = new Border(); box.Height = 30; box.Margin = new Thickness(6, 0, 6, 0); box.CornerRadius = new CornerRadius(6);
            box.BorderThickness = new Thickness(1); box.MinWidth = 160;
            box.SetResourceReference(Border.BackgroundProperty, "Input"); box.SetResourceReference(Border.BorderBrushProperty, "Border");
            DockPanel dp = new DockPanel(); dp.LastChildFill = true;
            TextBlock mag = Ui.Glyph(G.Search, 13); mag.Margin = new Thickness(9, 0, 6, 0); mag.SetResourceReference(TextBlock.ForegroundProperty, "TextDim");
            DockPanel.SetDock(mag, Dock.Left); dp.Children.Add(mag);

            StackPanel rb = new StackPanel(); rb.Orientation = Orientation.Horizontal;
            regexBtn = Ui.Toggle(null, ".*", "Treat the typed text as a regular expression", delegate(bool on) { MutateFilter(delegate(FilterSpec f) { f.UseRegex = on; }); });
            regexBtn.Padding = new Thickness(6, 1, 6, 2); regexBtn.FontFamily = Ui.Mono;
            Button add = Ui.ToolBtn(G.Filter, null, "Quick filters: by type, size, date, tag\u2026", null);
            add.Padding = new Thickness(6, 3, 6, 3);
            add.Click += delegate { ShowChipMenu(add); };
            Button clear = Ui.ToolBtn(G.Close, null, "Clear the search / filter (Esc)", delegate { FilePane p = ActivePane; if (p != null) ClearSearch(p); });
            clear.Padding = new Thickness(6, 3, 6, 3); ((TextBlock)clear.Content).FontSize = 10;
            rb.Children.Add(regexBtn); rb.Children.Add(add); rb.Children.Add(clear);
            rb.Margin = new Thickness(0, 0, 3, 0);
            DockPanel.SetDock(rb, Dock.Right); dp.Children.Add(rb);

            chipPanel.Orientation = Orientation.Horizontal; chipPanel.VerticalAlignment = VerticalAlignment.Center;
            DockPanel.SetDock(chipPanel, Dock.Left); dp.Children.Add(chipPanel);

            Grid tg = new Grid();
            filterBox.BorderThickness = new Thickness(0); filterBox.Background = Brushes.Transparent; filterBox.Padding = new Thickness(2, 0, 2, 0);
            filterHint.Text = "Filter…   ext:png,fbx   size:>100MB   modified:today   tag:urgent";
            filterHint.IsHitTestVisible = false; filterHint.VerticalAlignment = VerticalAlignment.Center; filterHint.Margin = new Thickness(5, 0, 0, 0);
            filterHint.TextTrimming = TextTrimming.CharacterEllipsis;
            filterHint.SetResourceReference(TextBlock.ForegroundProperty, "Scroll");
            tg.Children.Add(filterHint); tg.Children.Add(filterBox);
            dp.Children.Add(tg);
            box.Child = dp;

            filterBox.TextChanged += delegate
            {
                filterHint.Visibility = filterBox.Text.Length == 0 && chipPanel.Children.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
                if (syncing) return;
                string t = filterBox.Text;
                // "ext:png " -> typing a space after a key:value token turns it into a chip
                if (t.EndsWith(" "))
                {
                    string[] toks = t.Trim().Split(' ');
                    string lastTok = toks.Length > 0 ? toks[toks.Length - 1] : "";
                    if (FilterSpec.IsChip(lastTok))
                    {
                        string rest = string.Join(" ", toks, 0, toks.Length - 1);
                        MutateFilter(delegate(FilterSpec f) { f.Chips.Add(lastTok); f.Text = rest; });
                        SyncCommandBar(); filterBox.CaretIndex = filterBox.Text.Length;
                        return;
                    }
                }
                MutateFilter(delegate(FilterSpec f) { f.Text = t.Trim(); });
            };
            filterBox.PreviewKeyDown += delegate(object s, KeyEventArgs e)
            {
                if (e.Key == Key.Enter)
                {
                    // Enter = look for it in this folder AND every subfolder
                    FilePane p = ActivePane;
                    if (p != null && (filterBox.Text.Trim().Length > 0 || p.Filter.Chips.Count > 0)) StartSearch(p);
                    e.Handled = true;
                }
                else if (e.Key == Key.Back && filterBox.Text.Length == 0)
                {
                    MutateFilter(delegate(FilterSpec f) { if (f.Chips.Count > 0) f.Chips.RemoveAt(f.Chips.Count - 1); });
                    SyncCommandBar(); e.Handled = true;
                }
                else if (e.Key == Key.Escape)
                {
                    FilePane p = ActivePane;
                    if (p != null) { ClearSearch(p); p.FocusList(); }
                    e.Handled = true;
                }
                else if (e.Key == Key.Down) { FilePane p = ActivePane; if (p != null) p.FocusList(); e.Handled = true; }
            };
            return box;
        }

        /// <summary>Runs the current filter over the folder and all of its subfolders (Enter in the search box).</summary>
        void StartSearch(FilePane p)
        {
            if (PathUtil.IsVirtual(p.Path)) { Toast("Open a folder or drive first, then search inside it"); return; }
            filterTimer.Stop();
            FilterSpec f = p.Filter.Clone(); f.Text = filterBox.Text.Trim(); f.UseRegex = regexBtn.IsChecked == true; p.Filter = f;
            if (p.Miller) p.SetMiller(false);
            p.SearchMode = true; p.Flat = true;
            p.Navigate(p.Path, false);
            SyncCommandBar();
        }

        public void ClearSearch(FilePane p)
        {
            filterTimer.Stop();
            bool wasSearch = p.SearchMode;
            p.Filter = new FilterSpec();
            if (wasSearch) { p.SearchMode = false; p.Flat = false; p.Navigate(p.Path, false); }
            else p.Refilter();
            if (p == ActivePane) SyncCommandBar();
        }

        void MutateFilter(Action<FilterSpec> change)
        {
            FilePane p = ActivePane; if (p == null) return;
            FilterSpec f = p.Filter.Clone();
            change(f);
            p.Filter = f;
            filterTimer.Stop(); filterTimer.Start();
        }

        void ShowChipMenu(UIElement anchor)
        {
            ContextMenu m = new ContextMenu();
            string[] presets = { "type:file", "type:dir", "modified:today", "modified:week", "modified:>30d", "size:>100MB", "size:>1GB", "size:<10KB",
                                 "ext:png,jpg,jpeg,tga,psd", "ext:fbx,obj,blend", "ext:wav,mp3,ogg", "ext:mp4,mkv,mov", "ext:cs,shader,json,py" };
            foreach (string p0 in presets)
            {
                string p = p0;
                m.Items.Add(Ui.MI(p, null, delegate { MutateFilter(delegate(FilterSpec f) { if (!f.Chips.Contains(p)) f.Chips.Add(p); }); SyncCommandBar(); }));
            }
            m.Items.Add(new Separator());
            foreach (string tag0 in Tags.Colors.Keys.ToList())
            {
                string tag = tag0;
                m.Items.Add(Ui.MI("tag:" + tag, G.Tag, delegate { MutateFilter(delegate(FilterSpec f) { f.Chips.Add("tag:" + tag); }); SyncCommandBar(); }));
            }
            Ui.OpenMenu(m, anchor, false);
        }

        /// <summary>Pushes the active pane's state into the command bar (chips, toggles, nav buttons).</summary>
        public void SyncCommandBar()
        {
            UpdateQuickBar();
            FilePane p = ActivePane; if (p == null) return;
            syncing = true;
            chipPanel.Children.Clear();
            foreach (string chip0 in p.Filter.Chips)
            {
                string chip = chip0;
                Border b = new Border(); b.CornerRadius = new CornerRadius(4); b.Padding = new Thickness(7, 1, 3, 1); b.Margin = new Thickness(0, 0, 4, 0);
                b.SetResourceReference(Border.BackgroundProperty, "Sel");
                StackPanel sp = new StackPanel(); sp.Orientation = Orientation.Horizontal;
                sp.Children.Add(Ui.Label(chip, false));
                Button x = Ui.ToolBtn(G.Close, null, "Remove", delegate { MutateFilter(delegate(FilterSpec f) { f.Chips.Remove(chip); }); SyncCommandBar(); });
                x.Padding = new Thickness(4, 3, 4, 3); ((TextBlock)x.Content).FontSize = 8; x.Margin = new Thickness(3, 0, 0, 0);
                sp.Children.Add(x);
                b.Child = sp;
                chipPanel.Children.Add(b);
            }
            if (filterBox.Text.Trim() != p.Filter.Text) filterBox.Text = p.Filter.Text;
            filterHint.Visibility = filterBox.Text.Length == 0 && chipPanel.Children.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
            regexBtn.IsChecked = p.Filter.UseRegex;
            flatBtn.IsChecked = p.Flat; millerBtn.IsChecked = p.Miller; gridBtn.IsChecked = p.Thumbs;
            lay1.IsChecked = Current.Layout == 1; lay2.IsChecked = Current.Layout == 2; lay4.IsChecked = Current.Layout == 4; if (webSideBtn != null) { bool sv = syncing; syncing = true; webSideBtn.IsChecked = Current.SideOn; webSideBtn.Visibility = Current.Web == null ? Visibility.Visible : Visibility.Collapsed; folderSideBtn.Visibility = Current.Web != null ? Visibility.Visible : Visibility.Collapsed; folderSideBtn.IsChecked = Current.FolderOn; syncing = sv; }
            backBtn.IsEnabled = p.Back.Count > 0; fwdBtn.IsEnabled = p.Fwd.Count > 0; upBtn.IsEnabled = PathUtil.Parent(p.Path) != null;
            syncing = false;
        }

        // ================================================================== tabs
        public void WirePane(FilePane p)
        {
            p.Activated += delegate(FilePane x) { SetActivePane(x); };
            p.PathChanged += delegate(FilePane x)
            {
                LinkedNav(x);
                if (x.Tab == Current) { RenderTabs(); if (x == ActivePane) { SyncCommandBar(); Title = PathUtil.NameOf(x.Path) + " — " + AppInfo.Name; terminal.SetCwd(x.CurrentDir); } }
                sidebar.QueueRecentRefresh();
            };
            p.SelectionChanged += delegate(FilePane x) { if (x == ActivePane) { UpdateStatus(); selTimer.Stop(); selTimer.Start(); } };
            p.ItemsLoaded += delegate(FilePane x) { if (x == ActivePane) UpdateStatus(); };
        }

        void SetActivePane(FilePane p)
        {
            TabView t = p.Tab;
            if (t != Current) return;
            int i = t.Panes.IndexOf(p);
            if (i < 0 || i >= t.Layout) return;
            if (t.ActiveIndex == i && activeMarked == p) return;
            t.ActiveIndex = i;
            MarkActive();
        }
        FilePane activeMarked;
        void MarkActive()
        {
            if (Current == null) return;
            foreach (FilePane p in Current.Panes) p.SetActive(p == Current.Active && Current.Layout > 1);
            activeMarked = Current.Active;
            SyncCommandBar(); UpdateStatus(); UpdateInspector(); RenderTabs();
            Title = (Current.Web != null ? Current.Web.Title : PathUtil.NameOf(Current.Active.Path)) + " — " + AppInfo.Name;
            terminal.SetCwd(Current.Active.CurrentDir);
        }

        public TabView OpenTab(string path, bool background)
        {
            if (string.IsNullOrEmpty(path)) path = DefaultTabPath();
            if (S.B("tabs.noDuplicates", false))
            {
                TabView ex = Tabs.FirstOrDefault(delegate(TabView x) { return x.Layout == 1 && string.Equals(x.Active.Path, PathUtil.Norm(path), StringComparison.OrdinalIgnoreCase); });
                if (ex != null) { if (!background) SelectTab(ex); return ex; }
            }
            TabView t = new TabView(this);
            t.AddPane(path, true);
            t.BuildGrid();
            int at = Current == null ? Tabs.Count : Tabs.IndexOf(Current) + 1;
            if (S.B("tabs.autoColor", true) && background)
            {
                string key = GroupKey(PathUtil.Norm(path));
                int lastSame = Tabs.FindLastIndex(delegate(TabView x) { return key.Length > 0 && GroupKey(x.Active.Path) == key; });
                if (lastSame >= 0) at = lastSame + 1;
            }
            Tabs.Insert(Math.Min(at, Tabs.Count), t);
            SortPinned();
            if (background) RenderTabs(); else SelectTab(t);
            return t;
        }

        string DefaultTabPath()
        {
            string p = S.Get("tabs.newTabPath", "");
            return p.Length > 0 && Directory.Exists(p) ? p : PathUtil.ThisPC;
        }

        void SortPinned()
        {
            List<TabView> pinned = Tabs.Where(delegate(TabView t) { return t.Pinned; }).ToList();
            List<TabView> rest = Tabs.Where(delegate(TabView t) { return !t.Pinned; }).ToList();
            Tabs.Clear(); Tabs.AddRange(pinned); Tabs.AddRange(rest);
        }

        public void SelectTab(TabView t)
        {
            if (t == null) return;
            Current = t;
            workspace.Children.Clear();
            workspace.Children.Add(t.Root);
            activeMarked = null;
            MarkActive();
            if (t.Web == null) t.Active.FocusList();
        }

        public void CloseTab(TabView t, bool force)
        {
            if (t == null) return;
            if (t.Pinned && !force) { Toast("Pinned tab — unpin it first or use the tab menu"); return; }
            int i = Tabs.IndexOf(t);
            closedTabs.Add(t.ToJson()); if (closedTabs.Count > 20) closedTabs.RemoveAt(0);
            Tabs.Remove(t); t.Dispose();
            if (Tabs.Count == 0) { Current = null; OpenTab(null, false); return; }
            if (Current == t)
            {
                bool left = S.Get("tabs.closeGoes", "Right") == "Left";
                int ni = left ? Math.Max(0, i - 1) : Math.Min(i, Tabs.Count - 1);
                SelectTab(Tabs[ni]);
            }
            else RenderTabs();
        }

        TabView dragTab, armedTab; Point tabDown;   // kept on the window: selecting a tab rebuilds the strip
        readonly List<Dictionary<string, object>> closedTabs = new List<Dictionary<string, object>>();
        void ReopenTab()
        {
            if (closedTabs.Count == 0) { Toast("No closed tab to reopen"); return; }
            Dictionary<string, object> d = closedTabs[closedTabs.Count - 1]; closedTabs.RemoveAt(closedTabs.Count - 1);
            TabView n = TabView.FromJson(this, d);
            Tabs.Add(n); SortPinned(); SelectTab(n);
        }

        void SetLayout(int n)
        {
            if (Current == null) return;
            Current.SetLayout(n);
            activeMarked = null; MarkActive();
        }

        public void SetThumbSize(int px)
        {
            px = Math.Max(64, Math.Min(256, px));
            S.Set("view.thumbPx", px);
            Application.Current.Resources["ThumbPx"] = (double)px;
            ForEachPane(delegate(FilePane p) { if (p.Thumbs) p.SetGrid(true); });
        }

        // ----- dragging files over a tab: the tab opens only after the pointer rests on it for a while,
        //       so passing over the tab strip on the way somewhere else does not switch tabs -----
        TabView hoverTab; DispatcherTimer tabHoverTimer;
        void ArmTabHover(TabView t)
        {
            int ms = Math.Max(0, Math.Min(10000, S.I("tabs.dragSwitchMs", 2000)));
            if (tabHoverTimer == null)
            {
                tabHoverTimer = new DispatcherTimer();
                tabHoverTimer.Tick += delegate
                {
                    tabHoverTimer.Stop();
                    TabView h = hoverTab; hoverTab = null;
                    if (h != null && h != Current && Tabs.Contains(h)) SelectTab(h);
                };
            }
            tabHoverTimer.Stop();
            hoverTab = t;
            if (ms == 0) { hoverTab = null; Dispatcher.BeginInvoke(new Action(delegate { if (Tabs.Contains(t)) SelectTab(t); })); return; }
            tabHoverTimer.Interval = TimeSpan.FromMilliseconds(ms);
            tabHoverTimer.Start();
        }
        void CancelTabHover(TabView t)
        {
            if (t != null && hoverTab != t) return;
            hoverTab = null; if (tabHoverTimer != null) tabHoverTimer.Stop();
        }

        /// <summary>Moves a tab to sit before (or after) another one; pinned tabs stay in front.</summary>
        void MoveTab(TabView t, TabView target, bool after)
        {
            if (t == null || target == null || t == target) return;
            Tabs.Remove(t);
            int i = Tabs.IndexOf(target); if (i < 0) i = Tabs.Count - 1;
            Tabs.Insert(Math.Max(0, Math.Min(Tabs.Count, after ? i + 1 : i)), t);
            SortPinned(); RenderTabs();
        }
        void ShiftTab(int d)
        {
            if (Current == null) return;
            int i = Tabs.IndexOf(Current), n = i + d;
            if (n < 0 || n >= Tabs.Count || Tabs[n].Pinned != Current.Pinned) return;
            Tabs.RemoveAt(i); Tabs.Insert(n, Current); RenderTabs();
        }

        public void ForEachPane(Action<FilePane> a)
        {
            foreach (TabView t in Tabs) foreach (FilePane p in t.Panes) a(p);
        }

        // ---------- automatic tab colour groups: tabs under the same top-level folder share a colour ----------
        static string GroupKey(string path)
        {
            if (PathUtil.IsVirtual(path)) return "";
            try
            {
                string root = System.IO.Path.GetPathRoot(path) ?? "";
                string rest = path.Substring(root.Length).Trim('\\');
                int i = rest.IndexOf('\\');
                string first = i >= 0 ? rest.Substring(0, i) : rest;
                return (root.TrimEnd('\\') + (first.Length > 0 ? "\\" + first : "")).ToLowerInvariant();
            }
            catch { return ""; }
        }

        Dictionary<string, object> groupColors;
        string TabColor(TabView t)
        {
            if (t.Color.Length > 0) return t.Color == "none" ? "" : t.Color;
            if (!S.B("tabs.autoColor", true)) return "";
            string key = GroupKey(t.Active.Path);
            if (key.Length == 0) return "";
            if (groupColors == null) groupColors = Json.Obj(Json.Parse(S.Get("tabs.groupColors", ""))) ?? new Dictionary<string, object>();
            object c;
            if (groupColors.TryGetValue(key, out c)) return Convert.ToString(c);
            if (groupColors.Count > 400) groupColors.Clear();
            // pick the palette colour used by the fewest groups so neighbours stay distinct
            string best = Tags.Palette[0]; int bestN = int.MaxValue;
            foreach (string p in Tags.Palette)
            {
                int n = groupColors.Values.Count(delegate(object v) { return string.Equals(Convert.ToString(v), p, StringComparison.OrdinalIgnoreCase); });
                if (n < bestN) { bestN = n; best = p; }
            }
            groupColors[key] = best;
            S.Set("tabs.groupColors", Json.Write(groupColors));
            return best;
        }

        public void RenderTabs()
        {
            tabStrip.Children.Clear();
            foreach (TabView t0 in Tabs)
            {
                TabView t = t0;
                bool sel = t == Current;
                string tcol = TabColor(t);
                Border b = new Border();
                b.CornerRadius = new CornerRadius(7, 7, 0, 0); b.Margin = new Thickness(0, 5, 2, 0); b.Padding = new Thickness(10, 0, 4, 0);
                b.Height = 33; b.MinWidth = t.Pinned ? 0 : 110; b.MaxWidth = 230;
                b.SetResourceReference(Border.BackgroundProperty, sel ? "Panel" : "Bg");
                b.BorderThickness = new Thickness(0, 2, 0, 0);
                if (tcol.Length > 0) b.BorderBrush = new SolidColorBrush(Theme.C(tcol));
                else if (sel) b.SetResourceReference(Border.BorderBrushProperty, "Accent");
                else b.BorderBrush = Brushes.Transparent;
                DockPanel dp = new DockPanel(); dp.LastChildFill = true;
                if (!t.Pinned)
                {
                    Button x = Ui.ToolBtn(G.Close, null, "Close tab (" + Keymap.GestureFor("tab.close") + ")", delegate { CloseTab(t, true); });
                    x.Padding = new Thickness(5, 4, 5, 4); ((TextBlock)x.Content).FontSize = 8; x.Margin = new Thickness(4, 0, 0, 0);
                    DockPanel.SetDock(x, Dock.Right); dp.Children.Add(x);
                }
                StackPanel lead = new StackPanel(); lead.Orientation = Orientation.Horizontal;
                TextBlock ic = Ui.Glyph(t.Pinned ? G.Pin : t.Web != null ? G.Network : t.Layout > 1 ? G.Columns : G.Folder, 12);
                ic.Margin = new Thickness(0, 0, 7, 0);
                if (tcol.Length > 0) ic.Foreground = new SolidColorBrush(Theme.C(tcol)); else ic.SetResourceReference(TextBlock.ForegroundProperty, "Accent");
                lead.Children.Add(ic);
                if (t.Locked) { TextBlock lk = Ui.Glyph(G.Lock, 10); lk.Margin = new Thickness(0, 0, 6, 0); lk.SetResourceReference(TextBlock.ForegroundProperty, "Warn"); lead.Children.Add(lk); }
                DockPanel.SetDock(lead, Dock.Left); dp.Children.Add(lead);
                TextBlock title = Ui.Label(t.Title, !sel); title.TextTrimming = TextTrimming.CharacterEllipsis;
                if (t.Pinned) { title.MaxWidth = 90; title.Margin = new Thickness(0, 0, 6, 0); }
                dp.Children.Add(title);
                b.Child = dp;
                b.ToolTip = t.Web != null ? t.Web.Url : t.Layout > 1 ? string.Join("\n", t.Panes.Take(t.Layout).Select(delegate(FilePane p) { return p.Path; }).ToArray()) : t.Active.Path;
                b.MouseLeftButtonDown += delegate(object s, MouseButtonEventArgs e)
                {
                    if (e.OriginalSource is Button || Ui.FindParent<Button>(e.OriginalSource as DependencyObject) != null) return;
                    armedTab = t; tabDown = e.GetPosition(this);
                    if (t != Current) SelectTab(t);
                };
                b.MouseLeftButtonUp += delegate { armedTab = null; };
                b.MouseMove += delegate(object s, MouseEventArgs e)
                {
                    if (armedTab != t) return;
                    if (e.LeftButton != MouseButtonState.Pressed) { armedTab = null; return; }
                    if (Math.Abs(e.GetPosition(this).X - tabDown.X) < 10) return;
                    armedTab = null; dragTab = t;
                    try { DragDrop.DoDragDrop(tabStrip, new DataObject("HyperPane.Tab", "tab"), DragDropEffects.Move); } catch { }
                    dragTab = null;
                };
                b.MouseDown += delegate(object s, MouseButtonEventArgs e) { if (e.ChangedButton == MouseButton.Middle) { CloseTab(t, false); e.Handled = true; } };
                b.MouseRightButtonUp += delegate(object s, MouseButtonEventArgs e) { ShowTabMenu(t, b); e.Handled = true; };
                // drag files onto a tab: hovering switches to it, dropping sends them to its active folder
                b.AllowDrop = true;
                b.DragEnter += delegate(object s, DragEventArgs e) { if (dragTab != null) { e.Effects = DragDropEffects.Move; e.Handled = true; return; } if (t != Current && e.Data.GetDataPresent(DataFormats.FileDrop)) ArmTabHover(t); DropUtil.Over(e, t.Active.CurrentDir); };
                b.DragOver += delegate(object s, DragEventArgs e)
                {
                    if (dragTab == null) { if (t != Current && hoverTab != t && e.Data.GetDataPresent(DataFormats.FileDrop)) ArmTabHover(t); DropUtil.Over(e, t.Active.CurrentDir); return; }
                    e.Effects = DragDropEffects.Move; e.Handled = true;
                    // reorder live while the tab is dragged across its neighbours
                    if (dragTab != t && dragTab.Pinned == t.Pinned)
                    {
                        bool after = e.GetPosition(b).X > b.ActualWidth / 2;
                        int from = Tabs.IndexOf(dragTab), to = Tabs.IndexOf(t);
                        if ((after && from != to + 1) || (!after && from != to - 1)) { TabView moving = dragTab; Dispatcher.BeginInvoke(new Action(delegate { MoveTab(moving, t, after); })); }
                    }
                };
                b.DragLeave += delegate(object s, DragEventArgs e)
                {
                    // leaving for real (not just moving between the tab's icon and text) cancels the pending switch
                    Point pt = e.GetPosition(b);
                    if (pt.X < 0 || pt.Y < 0 || pt.X >= b.ActualWidth || pt.Y >= b.ActualHeight) CancelTabHover(t);
                };
                b.Drop += delegate(object s, DragEventArgs e) { CancelTabHover(null); if (dragTab != null) { e.Handled = true; return; } DropUtil.Drop(e, t.Active.CurrentDir, this); };
                tabStrip.Children.Add(b);
            }
            Button plus = Ui.ToolBtn(G.Add, null, "New tab (" + Keymap.GestureFor("tab.new") + ")", delegate { OpenTab(null, false); });
            plus.Margin = new Thickness(4, 5, 0, 0); plus.Padding = new Thickness(8, 6, 8, 6); ((TextBlock)plus.Content).FontSize = 11;
            tabStrip.Children.Add(plus);
            if (S.B("web.enabled", true))
            {
                Button web = Ui.ToolBtn(G.Network, null, "New browser tab (" + Keymap.GestureFor("tab.web") + ")", delegate { OpenWeb(null, false); });
                web.Margin = new Thickness(0, 5, 0, 0); web.Padding = new Thickness(8, 6, 8, 6); ((TextBlock)web.Content).FontSize = 11;
                tabStrip.Children.Add(web);
            }
        }

        void ShowTabMenu(TabView t, UIElement anchor)
        {
            ContextMenu m = new ContextMenu();
            m.Items.Add(Ui.MI(t.Pinned ? "Unpin tab" : "Pin tab", G.Pin, delegate { t.Pinned = !t.Pinned; SortPinned(); RenderTabs(); }));
            m.Items.Add(Ui.MI(t.Locked ? "Unlock tab" : "Lock tab to this folder", G.Lock, delegate
            {
                t.Locked = !t.Locked; t.LockRoot = t.Active.Path; RenderTabs();
                if (t.Locked) Toast("Locked: leaving “" + PathUtil.NameOf(t.LockRoot) + "” opens a new tab instead");
            }));
            MenuItem color = Ui.MI("Tab colour / group", G.Tag, null);
            MenuItem grid = new MenuItem();
            WrapPanel wp = new WrapPanel(); wp.Width = 6 * 30;
            foreach (string c0 in Tags.Palette)
            {
                string c = c0;
                Border sw = new Border(); sw.Width = 24; sw.Height = 24; sw.CornerRadius = new CornerRadius(5); sw.Margin = new Thickness(3); sw.Cursor = Cursors.Hand;
                sw.Background = new SolidColorBrush(Theme.C(c));
                sw.MouseLeftButtonUp += delegate(object s, MouseButtonEventArgs e) { t.Color = c; RenderTabs(); m.IsOpen = false; e.Handled = true; };
                wp.Children.Add(sw);
            }
            grid.Header = wp; grid.StaysOpenOnClick = true;
            color.Items.Add(grid);
            color.Items.Add(new Separator());
            color.Items.Add(Ui.MI("Automatic (group by folder)", null, delegate { t.Color = ""; RenderTabs(); }));
            color.Items.Add(Ui.MI("No colour", null, delegate { t.Color = "none"; RenderTabs(); }));
            m.Items.Add(color);
            m.Items.Add(Ui.MI("Rename tab…", G.Rename, delegate
            {
                string n = Ui.Prompt(this, "Rename tab", "Tab title (leave empty to follow the folder name)", t.CustomTitle);
                if (n != null) { t.CustomTitle = n.Trim(); RenderTabs(); }
            }));
            m.Items.Add(Ui.MI("Duplicate tab", G.Copy, delegate
            {
                TabView n = TabView.FromJson(this, t.ToJson()); n.Pinned = false;
                Tabs.Insert(Tabs.IndexOf(t) + 1, n); SortPinned(); SelectTab(n);
            }));
            m.Items.Add(new Separator());
            m.Items.Add(Ui.MI("Close tab", G.Close, Keymap.GestureFor("tab.close"), delegate { CloseTab(t, true); }));
            m.Items.Add(Ui.MI("Close other tabs", null, delegate
            {
                foreach (TabView o in Tabs.ToList()) if (o != t && !o.Pinned) { Tabs.Remove(o); o.Dispose(); }
                SelectTab(t);
            }));
            m.Items.Add(Ui.MI("Close tabs to the right", null, delegate
            {
                int i = Tabs.IndexOf(t);
                foreach (TabView o in Tabs.Skip(i + 1).ToList()) if (!o.Pinned) { Tabs.Remove(o); o.Dispose(); }
                if (!Tabs.Contains(Current)) SelectTab(t); else RenderTabs();
            }));
            Ui.OpenMenu(m, anchor, true);
        }

        // ================================================================== sessions & workspaces
        public Dictionary<string, object> CaptureSession()
        {
            Dictionary<string, object> d = new Dictionary<string, object>();
            List<object> ts = new List<object>();
            foreach (TabView t in Tabs) ts.Add(t.ToJson());
            d["tabs"] = ts; d["active"] = Current == null ? 0 : Tabs.IndexOf(Current);
            d["sidebar"] = S.B("ui.sidebar", true); d["inspector"] = S.B("ui.inspector", true);
            d["app"] = AppInfo.Name; d["version"] = AppInfo.Version;
            return d;
        }

        public bool ApplySession(Dictionary<string, object> d)
        {
            if (d == null) return false;
            List<object> ts = Json.List(d, "tabs");
            if (ts.Count == 0) return false;
            foreach (TabView old in Tabs) old.Dispose();
            Tabs.Clear(); Current = null;
            foreach (object o in ts)
            {
                Dictionary<string, object> td = Json.Obj(o);
                if (td == null) continue;
                try { Tabs.Add(TabView.FromJson(this, td)); } catch (Exception ex) { Log.Error("session", ex); }
            }
            if (Tabs.Count == 0) return false;
            SortPinned();
            object sbv, insv;
            if (d.TryGetValue("sidebar", out sbv) && sbv is bool) S.Set("ui.sidebar", (bool)sbv);
            if (d.TryGetValue("inspector", out insv) && insv is bool) S.Set("ui.inspector", (bool)insv);
            ApplyPanels();
            SelectTab(Tabs[Math.Max(0, Math.Min(Json.Int(d, "active", 0), Tabs.Count - 1))]);
            return true;
        }

        void RestoreStartupSession()
        {
            string mode = S.Get("general.startup", "Restore last session");
            bool ok = false;
            try
            {
                if (mode == "Load default workspace")
                {
                    string js = Db.Scalar("SELECT json FROM workspaces WHERE is_default=1 LIMIT 1");
                    ok = ApplySession(Json.Obj(Json.Parse(js)));
                }
                else if (mode == "Open specific path")
                {
                    string p = S.Get("general.startupPath", "");
                    if (p.Length > 0 && Directory.Exists(p)) { OpenTab(p, false); ok = true; }
                }
                if (!ok && mode == "Restore last session") ok = ApplySession(Json.Obj(Json.Parse(S.Get("session.last", ""))));
            }
            catch (Exception ex) { Log.Error("restore", ex); }
            if (!ok || Tabs.Count == 0) OpenTab(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), false);
        }

        public void SaveSession()
        {
            try { if (S.B("tabs.wsAutoUpdate", false) && Tabs.Count > 0) { string ws = ActiveWorkspace(); if (ws != null) SaveWorkspace(ws, true); } }
            catch (Exception ex) { Log.Error("workspace", ex); }
            try
            {
                if (Tabs.Count > 0) S.Set("session.last", Json.Write(CaptureSession()));
                if (WindowState == WindowState.Normal && IsVisible) { S.Set("win.w", (int)Width); S.Set("win.h", (int)Height); }
                S.Set("win.max", WindowState == WindowState.Maximized);
            }
            catch (Exception ex) { Log.Error("savesession", ex); }
        }

        public static List<string> WorkspaceNames()
        {
            return Db.Query("SELECT name FROM workspaces ORDER BY name COLLATE NOCASE").Select(delegate(object[] r) { return (string)r[0]; }).ToList();
        }
        /// <summary>Name of the workspace that was last loaded or saved (the one "Update" writes back to); null if none.</summary>
        public static string ActiveWorkspace()
        {
            string n = S.Get("ws.current", "");
            if (n == "" || Db.Scalar("SELECT COUNT(*) FROM workspaces WHERE name=?", n) == "0") return null;
            return n;
        }
        public void SaveWorkspace(string name) { SaveWorkspace(name, false); }
        public void SaveWorkspace(string name, bool silent)
        {
            string js = Json.Write(CaptureSession());
            if (Db.Scalar("SELECT COUNT(*) FROM workspaces WHERE name=?", name) != "0")
            {
                if (silent && Db.Scalar("SELECT json FROM workspaces WHERE name=?", name) == js) return;
                Db.Exec("UPDATE workspaces SET json=?, updated_at=? WHERE name=?", js, Db.Now(), name);
            }
            else Db.Exec("INSERT INTO workspaces(name, json, is_default, updated_at) VALUES(?, ?, 0, ?)", name, js, Db.Now());
            S.Set("ws.current", name);
            if (silent) return;
            Toast("Workspace \u201C" + name + "\u201D saved (" + Tabs.Count + (Tabs.Count == 1 ? " tab)" : " tabs)"));
            App.RefreshTrayMenu();
        }
        /// <summary>Writes the tabs that are open now back into the active workspace.</summary>
        public void UpdateWorkspace()
        {
            string n = ActiveWorkspace();
            if (n == null) { SaveWorkspacePrompt(); return; }
            SaveWorkspace(n);
        }
        public void LoadWorkspace(string name)
        {
            string js = Db.Scalar("SELECT json FROM workspaces WHERE name=?", name);
            if (js == null) { Toast("Workspace not found"); return; }
            SaveSession();
            if (ApplySession(Json.Obj(Json.Parse(js)))) { S.Set("ws.current", name); Toast("Workspace \u201C" + name + "\u201D loaded"); }
        }

        internal void ShowWorkspaceMenu(UIElement anchor)
        {
            ContextMenu m = new ContextMenu();
            m.Items.Add(Ui.MI("Save current tabs as workspace…", G.Save, Keymap.GestureFor("workspace.save"), delegate { Do("workspace.save"); }));
            string active = ActiveWorkspace();
            if (active != null)
                m.Items.Add(Ui.MI("Update \u201C" + active.Replace("_", "__") + "\u201D with current tabs", G.Save, Keymap.GestureFor("workspace.update"), delegate { UpdateWorkspace(); }));
            List<string> names = WorkspaceNames();
            if (names.Count > 0) m.Items.Add(new Separator());
            foreach (string n0 in names)
            {
                string n = n0;
                MenuItem wi = Ui.MI(null, G.Library, delegate { LoadWorkspace(n); });
                // name on the left, a small "update with current tabs" button on the right of every workspace row
                DockPanel row = new DockPanel(); row.MinWidth = 230;
                Button up = Ui.ToolBtn(G.Save, null, "Update \u201C" + n + "\u201D with the tabs that are open now", null);
                up.Padding = new Thickness(5, 1, 5, 1); up.Margin = new Thickness(14, -2, -4, -2); up.Focusable = false;
                up.Click += delegate(object s, RoutedEventArgs e) { e.Handled = true; m.IsOpen = false; SaveWorkspace(n); };
                DockPanel.SetDock(up, Dock.Right); row.Children.Add(up);
                TextBlock nameText = new TextBlock(); nameText.Text = n; nameText.VerticalAlignment = VerticalAlignment.Center; nameText.TextTrimming = TextTrimming.CharacterEllipsis; nameText.MaxWidth = 320;
                row.Children.Add(nameText);
                wi.Header = row;
                if (n == active) { wi.IsChecked = true; nameText.FontWeight = FontWeights.SemiBold; }
                m.Items.Add(wi);
            }
            m.Items.Add(new Separator());
            m.Items.Add(Ui.MI("Manage workspaces…", G.Settings, delegate { OpenSettings("Tabs & Workspaces"); }));
            Ui.OpenMenu(m, anchor, false);
        }

        // ================================================================== status / inspector / transfers
        public void UpdateStatus()
        {
            FilePane p = ActivePane; if (p == null) return;
            List<FileItem> sel = p.SelectedItems;
            List<string> parts = new List<string>();
            if (sel.Count > 0)
            {
                long bytes = 0; foreach (FileItem f in sel) if (f.Size > 0 && !f.IsDrive) bytes += f.Size;
                parts.Add(sel.Count.ToString("N0") + " selected" + (bytes > 0 ? " (" + Fmt.Size(bytes) + ")" : ""));
            }
            if (p.Miller)
            {
                // Miller: the column in use
                List<FileItem> colItems = p.MillerItems; long colBytes = 0;
                foreach (FileItem ci in colItems) if (ci.Size > 0 && !ci.IsDrive) colBytes += ci.Size;
                parts.Add(colItems.Count.ToString("N0") + (colItems.Count == 1 ? " item" : " items") + (colBytes > 0 ? "  \u2022  " + Fmt.Size(colBytes) : ""));
            }
            else
            {
                parts.Add(p.ItemCount.ToString("N0") + (p.ItemCount == 1 ? " item" : " items") + (p.ItemBytes > 0 ? "  •  " + Fmt.Size(p.ItemBytes) : ""));
                if (p.HiddenByFilter > 0) parts.Add(p.HiddenByFilter.ToString("N0") + " filtered out");
                if (p.StatusNote.Length > 0) parts.Add(p.StatusNote);
            }
            try
            {
                string dir = p.CurrentDir;
                if (!PathUtil.IsVirtual(dir) && !dir.StartsWith("\\\\"))
                {
                    DriveInfo di = new DriveInfo(System.IO.Path.GetPathRoot(dir));
                    if (di.IsReady) parts.Add(Fmt.Size(di.AvailableFreeSpace) + " free on " + di.Name.TrimEnd('\\'));
                }
            }
            catch { }
            statusLeft.Text = string.Join("     │     ", parts.ToArray());
        }

        public void UpdateInspector()
        {
            if (inspector == null || inspector.Root.Visibility != Visibility.Visible) return;
            FilePane p = ActivePane; if (p == null) return;
            // Miller columns: a selected folder is the folder that is open to the right, so its notes (and Export notes) belong to it,
            // not to the column it sits in
            List<FileItem> insSel = p.SelectedItems; string insDir = p.CurrentDir;
            if (p.Miller && insSel.Count == 1 && insSel[0].IsDir && !insSel[0].IsDrive) insDir = insSel[0].FullPath;
            inspector.Show(insSel, insDir);
        }

        void PollTransfers()
        {
            int v = Transfers.Version;
            if (v == lastTransferVersion) return;
            lastTransferVersion = v;
            List<TransferJob> jobs = Transfers.Snapshot();
            int active = jobs.Count(delegate(TransferJob j) { return j.Active; });
            if (active == 0) statusQueue.Text = "";
            else
            {
                double speed = jobs.Where(delegate(TransferJob j) { return j.State == JobState.Running; }).Sum(delegate(TransferJob j) { return j.Speed; });
                bool paused = jobs.Where(delegate(TransferJob j) { return j.Active; }).All(delegate(TransferJob j) { return j.PauseReq; });
                statusQueue.Text = active + (active == 1 ? " transfer" : " transfers") + (paused ? " paused" : "  •  " + Fmt.Size((long)speed) + "/s");
            }
            if (QueueVisible) queuePanel.Update();
            if (transferWin == null) transferWin = new TransferWindow(this);
            if (S.B("ops.progressWindow", true)) transferWin.Update(); else transferWin.Close();
            App.UpdateTrayTransfers();
            int finished = Transfers.FinishedCount;
            if (finished != lastActiveJobs && active == 0)
            {
                if (Current != null) foreach (FilePane p in Current.Panes.Take(Current.Layout)) p.Refresh();
                sidebar.Rebuild();
                if (S.B("ops.queueAutoHide", true))
                {
                    DispatcherTimer t = new DispatcherTimer(); t.Interval = TimeSpan.FromSeconds(2);
                    t.Tick += delegate
                    {
                        t.Stop();
                        List<TransferJob> now = Transfers.Snapshot();
                        if (now.Any(delegate(TransferJob j) { return j.Active; })) return;
                        bool problems = now.Any(delegate(TransferJob j) { return j.State == JobState.Failed || j.Errors > 0; });
                        if (problems) { if (!S.B("ops.progressWindow", true)) Toast("Some transfers had errors \u2014 see the queue"); return; }   // keep it open so the errors can be read
                        Transfers.ClearFinished(); ShowQueue(false);
                    };
                    t.Start();
                }
            }
            if (active == 0) lastActiveJobs = finished;
        }

        string AskConflict(string src, string dst)
        {
            return (string)Dispatcher.Invoke(new Func<string>(delegate
            {
                bool hidden = !IsVisible;
                string msg = "“" + System.IO.Path.GetFileName(dst) + "” already exists in\n" + System.IO.Path.GetDirectoryName(dst);
                try
                {
                    FileInfo si = new FileInfo(src), di = new FileInfo(dst);
                    msg += "\n\nComing in:  " + Fmt.Size(si.Length) + "   " + si.LastWriteTime.ToString("yyyy-MM-dd HH:mm") + "\nAlready there:  " + Fmt.Size(di.Length) + "   " + di.LastWriteTime.ToString("yyyy-MM-dd HH:mm") +
                        (si.LastWriteTimeUtc > di.LastWriteTimeUtc ? "\nThe one coming in is NEWER." : si.LastWriteTimeUtc < di.LastWriteTimeUtc ? "\nThe one already there is NEWER." : "\nBoth have the same date.");
                }
                catch { }
                msg += "\n\nWhat should happen to this and the remaining conflicts?";
                // open the progress window first and make the question its child: an owned window is always in front of
                // its owner, so the overwrite question can never end up hidden behind the progress window
                Window owner = hidden ? null : this;
                if (S.B("ops.progressWindow", true))
                {
                    if (transferWin == null) transferWin = new TransferWindow(this);
                    transferWin.Update();
                    if (transferWin.Window != null && transferWin.Window.IsVisible) owner = transferWin.Window;
                }
                string r = Ui.Choose(owner, "File conflict", msg, "Rename all", "Skip all", "Overwrite all", "Rename", "Skip", "Overwrite", "Cancel job");
                if (r == null || r == "Cancel job") return "Cancel";
                return r.Replace(" all", "All");
            }));
        }

        public void RecordHistory(string path)
        {
            Db.Exec("INSERT OR REPLACE INTO history(path, visited_at) VALUES(?, ?)", path, Db.Now());
        }

        ToggleButton webSideBtn, folderSideBtn;
        void OnSettingChanged(string key)
        {
            if (key == "tabs.autoColor") { RenderTabs(); return; }
            UpdateQuickBar();   // a switch may have changed: relight the quick bar icons
            UpdateZoomText();
            if (key.StartsWith("ui.quickBar")) return;
            if (key == "panes.linked")
            {
                bool linked = S.B("panes.linked", false);
                if (linkBtn != null) linkBtn.IsChecked = linked;
                statusLink.Visibility = linked ? Visibility.Visible : Visibility.Collapsed;
                return;
            }
            if (key == "view.thumbPx") { SetThumbSize(S.I("view.thumbPx", 128)); return; }
            if (key == "perf.thumbCacheMB") { System.Threading.ThreadPool.QueueUserWorkItem(delegate { ThumbLoader.TrimDisk(S.I("perf.thumbCacheMB", 512)); }); return; }
            if (key.StartsWith("ui.theme") || key == "ui.accent" || key == "ui.density" || key == "ui.fontSize" || key == "ui.font" || key == "ui.rowHeight" || key == "ui.zoom")
            {
                if (key == "ui.zoom") ForEachPane(delegate(FilePane zp) { zp.Refresh(); });   // reload the icons at their new size
                Theme.Apply(); Native.DarkTitleBar(this, Theme.Bg); RenderTabs(); sidebar.Rebuild();
            }
            else if (key == "view.showHidden" || key == "view.gitStatus" || key == "perf.folderSizes" || key == "view.extIcons" || key == "view.foldersFirst" || key == "view.sizeBars" || key == "view.inlineExpand")
                ForEachPane(delegate(FilePane p) { p.Refresh(); });
            else if (key == "side.dropPin") sidebar.Rebuild();
        }

        // ================================================================== window lifetime
        void OnClosing(object s, System.ComponentModel.CancelEventArgs e)
        {
            if (ReallyClose) { SaveSession(); return; }
            if (S.B("general.closeToTray", true) && App.TrayAvailable) { e.Cancel = true; HideToTray(); return; }
            e.Cancel = true;
            App.ExitCompletely();
        }

        public void HideToTray()
        {
            SaveSession();
            if (!App.TrayAvailable) { WindowState = WindowState.Minimized; return; }
            Hide();
            if (!S.B("tray.hintShown", false)) { App.Balloon("HyperPane is still running", "Transfers and the session stay alive in the tray. Right-click the icon for options."); S.Set("tray.hintShown", true); }
            Dispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle, new Action(Native.TrimMemory));
        }

        public void ShowFromTray()
        {
            Show();
            if (WindowState == WindowState.Minimized) WindowState = S.B("win.max", false) ? WindowState.Maximized : WindowState.Normal;
            Activate();
            try { Native.SetForegroundWindow(new System.Windows.Interop.WindowInteropHelper(this).Handle); } catch { }
            FilePane p = ActivePane; if (p != null) p.FocusList();
        }
    }
}
