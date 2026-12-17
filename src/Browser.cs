// HyperPane - Designed by Nadhim Al.riyami
// Browser tab: a web page inside a normal tab, drawn by the Edge (WebView2) engine.
using System;
using System.Collections.Generic;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace HyperPane
{
    /// <summary>All WebView2 code lives in this one class, so a missing DLL or runtime only breaks browser tabs and never the app.</summary>
    sealed class WebHost
    {
        static readonly HashSet<string> claimed = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        /// <summary>A free file name in the folder. Names handed to downloads that are still running count as taken, so several files started at once (e.g. "download all images") never share one name.</summary>
        static string ClaimName(string dir, string name)
        {
            lock (claimed)
            {
                string stem = System.IO.Path.GetFileNameWithoutExtension(name), ext = System.IO.Path.GetExtension(name);
                string p = System.IO.Path.Combine(dir, name); int n = 1;
                while (File.Exists(p) || Directory.Exists(p) || claimed.Contains(p)) { n++; p = System.IO.Path.Combine(dir, stem + " (" + n + ")" + ext); }
                claimed.Add(p); return p;
            }
        }
        static void Release(string p) { lock (claimed) { claimed.Remove(p); } }

        readonly Microsoft.Web.WebView2.Wpf.WebView2 wv = new Microsoft.Web.WebView2.Wpf.WebView2();
        public event Action<string> UrlChanged, TitleChanged, NewWindow, Failed;
        public event Action<bool> Loading;
        public FrameworkElement Element { get { return wv; } }
        public bool CanBack { get { return wv.CoreWebView2 != null && wv.CoreWebView2.CanGoBack; } }
        public bool CanForward { get { return wv.CoreWebView2 != null && wv.CoreWebView2.CanGoForward; } }

        public WebHost()
        {
            wv.CreationProperties = new Microsoft.Web.WebView2.Wpf.CoreWebView2CreationProperties
            {
                UserDataFolder = System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "HyperPane", "WebView2")
            };
            wv.CoreWebView2InitializationCompleted += delegate(object s, Microsoft.Web.WebView2.Core.CoreWebView2InitializationCompletedEventArgs e)
            {
                if (!e.IsSuccess) { if (Failed != null) Failed(e.InitializationException == null ? "WebView2 could not start." : e.InitializationException.Message); return; }
                Microsoft.Web.WebView2.Core.CoreWebView2 c = wv.CoreWebView2;
                c.DocumentTitleChanged += delegate { if (TitleChanged != null) TitleChanged(c.DocumentTitle); };
                c.SourceChanged += delegate { if (UrlChanged != null) UrlChanged(c.Source); };
                c.NavigationStarting += delegate { if (Loading != null) Loading(true); };
                c.NavigationCompleted += delegate { if (Loading != null) Loading(false); };
                try { double z; if (double.TryParse(S.Get("web.zoom", "100"), out z) && z > 0) wv.ZoomFactor = z / 100.0; } catch { }
                c.DownloadStarting += delegate(object s3, Microsoft.Web.WebView2.Core.CoreWebView2DownloadStartingEventArgs a)
                {
                    Action<string> say = delegate(string msg) { try { Log.Op("web download", msg, ""); } catch { } wv.Dispatcher.BeginInvoke(new Action(delegate { if (App.Window != null) App.Window.Toast(msg); })); };
                    try
                    {
                        string orig = a.ResultFilePath ?? "";
                        string name = System.IO.Path.GetFileName(orig);
                        if (name.Length == 0) name = "download";
                        string dir = S.Get("web.dlFolder", "").Trim();
                        if (dir.Length > 0 && !Directory.Exists(dir)) { try { Directory.CreateDirectory(dir); } catch { } }
                        if (dir.Length == 0 || !Directory.Exists(dir))
                        {
                            say("Downloading " + name + " \u2192 " + (orig.Length > 0 ? System.IO.Path.GetDirectoryName(orig) : "the browser\u2019s default folder") + (dir.Length > 0 ? "  (your download folder was not found)" : "  (no download folder set in Settings)"));
                            return;   // normal browser behaviour
                        }
                        string target = ClaimName(dir, name);
                        a.ResultFilePath = target;
                        if (!S.B("web.dlAsk", false)) a.Handled = true;   // save quietly; otherwise Edge asks, starting in this folder
                        say("Downloading " + System.IO.Path.GetFileName(target) + " \u2192 " + dir);
                        Microsoft.Web.WebView2.Core.CoreWebView2DownloadOperation op = a.DownloadOperation;
                        op.StateChanged += delegate
                        {
                            if (op.State == Microsoft.Web.WebView2.Core.CoreWebView2DownloadState.Interrupted) { Release(target); say("Download failed: " + System.IO.Path.GetFileName(target) + " (" + op.InterruptReason + ")"); return; }
                            if (op.State != Microsoft.Web.WebView2.Core.CoreWebView2DownloadState.Completed) return;
                            Release(target); string done = op.ResultFilePath;
                            wv.Dispatcher.BeginInvoke(new Action(delegate
                            {
                                if (App.Window != null) App.Window.Toast("Saved " + System.IO.Path.GetFileName(done) + " in " + System.IO.Path.GetDirectoryName(done));
                                if (S.B("web.dlReveal", false)) { try { System.Diagnostics.Process.Start("explorer.exe", "/select,\"" + done + "\""); } catch { } }
                            }));
                        };
                    }
                    catch (Exception ex) { Log.Error("web download", ex); say("Download setup failed: " + ex.Message); }
                };
                c.NewWindowRequested += delegate(object s2, Microsoft.Web.WebView2.Core.CoreWebView2NewWindowRequestedEventArgs a)
                {
                    a.Handled = true; if (NewWindow != null) NewWindow(a.Uri);   // pop-ups and target=_blank open as their own tab
                };
            };
        }

        public void Navigate(string url)
        {
            try
            {
                if (wv.CoreWebView2 != null) wv.CoreWebView2.Navigate(url);
                else wv.Source = new Uri(url);   // first navigation also starts the engine
            }
            catch (Exception ex) { if (Failed != null) Failed(ex.Message); }
        }
        public void Back() { if (CanBack) wv.CoreWebView2.GoBack(); }
        public void Forward() { if (CanForward) wv.CoreWebView2.GoForward(); }
        public void Reload() { if (wv.CoreWebView2 != null) wv.CoreWebView2.Reload(); }
        public void ClearData() { try { if (wv.CoreWebView2 != null) wv.CoreWebView2.Profile.ClearBrowsingDataAsync(); } catch { } }
        public void Stop() { if (wv.CoreWebView2 != null) wv.CoreWebView2.Stop(); }
        public void FocusPage() { try { wv.Focus(); } catch { } }
        public void Dispose() { try { wv.Dispose(); } catch { } }
    }

    /// <summary>The toolbar (back, forward, reload, home, address) and the page of one browser tab.</summary>
    sealed class WebTab
    {
        public readonly Grid Root = new Grid();
        readonly MainWindow host; readonly TabView tab; readonly bool isSide;
        sealed class Page { public WebHost Web; public string Url = "", Title = "", Pending = ""; public bool Loading; public bool Lazy; public string Color; /* null = automatic per site, "" = none */ }
        readonly List<Page> pages = new List<Page>(); Page cur;
        readonly StackPanel strip = new StackPanel(); Border stripBar;
        WebHost web { get { return cur == null ? null : cur.Web; } }
        string url { get { return cur == null ? "" : cur.Url; } }
        string title { get { return cur == null ? "" : cur.Title; } }
        string pending { get { return cur == null ? "" : cur.Pending; } set { if (cur != null) cur.Pending = value; } }
        bool loading { get { return cur != null && cur.Loading; } }
        string firstUrl = "";
        readonly TextBox addr = new TextBox();
        Button backBtn, fwdBtn, reloadBtn;
        readonly Button[] setBtn0 = new Button[1];

        void ShowMenu(Button anchor)
        {
            ContextMenu m = new ContextMenu();
            m.Items.Add(Ui.MI("Home page\u2026", G.Home, delegate
            {
                string h = Ui.Prompt(host, "Browser home page", "Address opened by new browser tabs and the Home button", S.Get("web.home", "https://www.google.com"));
                if (h != null && h.Trim().Length > 0) S.Set("web.home", h.Trim());
            }));
            MenuItem se = Ui.MI("Search engine", G.Search, null);
            foreach (string name in new string[] { "Google", "Bing", "DuckDuckGo" })
            {
                string n = name;
                MenuItem mi = Ui.MI(n, null, delegate { S.Set("web.search", n); });
                mi.IsChecked = S.Get("web.search", "Google") == n; se.Items.Add(mi);
            }
            m.Items.Add(se);
            MenuItem inner = Ui.MI("Open links in a new tab inside this page", G.OpenNew, delegate { S.Set("web.inner", !S.B("web.inner", true)); });
            inner.IsChecked = S.B("web.inner", true); m.Items.Add(inner);
            m.Items.Add(Ui.MI("Clear cookies and cache", G.Delete, delegate
            {
                if (Ui.Confirm(host, "Clear browsing data", "This signs you out of websites and clears the browser cache.", "Clear")) { if (web != null) web.ClearData(); host.Toast("Browsing data cleared"); }
            }));
            m.Items.Add(new Separator());
            m.Items.Add(Ui.MI("All browser settings", G.Settings, delegate { host.OpenSettings("Tabs & Workspaces"); }));
            if (!isSide) m.Items.Add(Ui.MI("Turn off browser tabs", G.Power, delegate
            {
                S.Set("web.enabled", false); host.CloseTab(tab, true); host.RenderTabs();
                host.Toast("Browser tabs turned off \u2014 turn them on again in Settings, Tabs & Workspaces");
            }));
            Ui.OpenMenu(m, anchor, false);
        }

        public string Url { get { return url.Length > 0 ? url : pending; } }
        public string Title { get { return title.Length > 0 ? title : Url.Length > 0 ? Url : "New browser tab"; } }

        public WebTab(MainWindow h, TabView t, string start) : this(h, t, start, false) { }
        public WebTab(MainWindow h, TabView t, string start, bool side)
        {
            host = h; tab = t; isSide = side; firstUrl = start ?? "";
            Root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            Root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            Root.RowDefinitions.Add(new RowDefinition());
            Border bar = new Border(); bar.Padding = new Thickness(8, 6, 8, 6); bar.SetResourceReference(Border.BackgroundProperty, "Panel");
            DockPanel dp = new DockPanel();
            backBtn = Ui.ToolBtn(G.Back, null, "Back", delegate { if (web != null) web.Back(); });
            fwdBtn = Ui.ToolBtn(G.Forward, null, "Forward", delegate { if (web != null) web.Forward(); });
            reloadBtn = Ui.ToolBtn(G.Refresh, null, "Reload", delegate { if (web == null) return; if (loading) web.Stop(); else web.Reload(); });
            Button homeBtn = Ui.ToolBtn(G.Home, null, "Home page (set in Settings)", delegate { Go(S.Get("web.home", "https://www.google.com")); });
            Button tabBtn = Ui.ToolBtn(G.OpenNew, null, "Open this page in your normal browser", delegate { if (Url.Length > 0) Shell.Open(Url); });
            Button setBtn = Ui.ToolBtn(G.Settings, null, "Browser settings", delegate { ShowMenu(setBtn0[0]); });
            setBtn0[0] = setBtn;
            DockPanel.SetDock(setBtn, Dock.Right); dp.Children.Add(setBtn);
            foreach (Button b in new Button[] { backBtn, fwdBtn, reloadBtn, homeBtn }) { DockPanel.SetDock(b, Dock.Left); dp.Children.Add(b); }
            DockPanel.SetDock(tabBtn, Dock.Right); dp.Children.Add(tabBtn);
            Button newBtn = Ui.ToolBtn(G.Add, null, "New tab in this browser", delegate { AddPage(S.Get("web.home", "https://www.google.com")); addr.Focus(); addr.SelectAll(); });
            DockPanel.SetDock(newBtn, Dock.Right); dp.Children.Add(newBtn);
            addr.Height = 30; addr.Margin = new Thickness(6, 0, 6, 0); addr.VerticalContentAlignment = VerticalAlignment.Center;
            addr.KeyDown += delegate(object s, KeyEventArgs e) { if (e.Key == Key.Enter) { Go(addr.Text); if (web != null) web.FocusPage(); e.Handled = true; } };
            addr.GotKeyboardFocus += delegate { addr.SelectAll(); };
            dp.Children.Add(addr);
            bar.Child = dp; Grid.SetRow(bar, 0); Root.Children.Add(bar);
            stripBar = new Border(); stripBar.Padding = new Thickness(6, 4, 6, 0); stripBar.Visibility = Visibility.Collapsed; stripBar.SetResourceReference(Border.BackgroundProperty, "Bg");
            strip.Orientation = Orientation.Horizontal; stripBar.Child = strip; Grid.SetRow(stripBar, 1); Root.Children.Add(stripBar);
            try { AddPage(firstUrl); }
            catch (Exception ex)
            {
                ShowProblem("Browser tabs need Microsoft.Web.WebView2.Core.dll, Microsoft.Web.WebView2.Wpf.dll and WebView2Loader.dll next to HyperPane.exe, and the Edge WebView2 Runtime (included with Windows 11).\n\n" + ex.Message);
            }
            UpdateButtons();
        }

        void ShowProblem(string msg)
        {
            TextBlock tb = new TextBlock(); tb.Text = msg; tb.TextWrapping = TextWrapping.Wrap; tb.MaxWidth = 560; tb.Margin = new Thickness(24);
            tb.HorizontalAlignment = HorizontalAlignment.Center; tb.VerticalAlignment = VerticalAlignment.Center;
            tb.SetResourceReference(TextBlock.ForegroundProperty, "TextDim");
            Grid.SetRow(tb, 2); Root.Children.Add(tb);
        }

        /// <summary>The inner tabs for a workspace or session; null when "save browser tabs" is off (then only the page you are on is kept).</summary>
        public List<object> PagesJson(out int active)
        {
            active = Math.Max(0, pages.IndexOf(cur));
            if (!S.B("ws.webTabs", true) || pages.Count < 2) return null;
            List<object> l = new List<object>();
            foreach (Page p in pages)
            {
                Dictionary<string, object> d = new Dictionary<string, object>();
                d["url"] = p.Url.Length > 0 ? p.Url : p.Pending; d["title"] = p.Title; if (p.Color != null) d["color"] = p.Color;
                l.Add(d);
            }
            return l;
        }

        /// <summary>Brings back saved inner tabs. The first one already exists; the others load only when you click them.</summary>
        public void RestorePages(List<object> list, int active, Dictionary<string, object> first)
        {
            if (list == null || list.Count < 2) return;
            if (first != null && cur != null) { cur.Color = Json.Str(first, "color", null); cur.Title = Json.Str(first, "title", ""); }
            for (int i = 1; i < list.Count; i++)
            {
                Dictionary<string, object> d = Json.Obj(list[i]); if (d == null) continue;
                AddPage(Json.Str(d, "url", ""), true);
                cur.Color = Json.Str(d, "color", null); cur.Title = Json.Str(d, "title", "");
            }
            SelectPage(pages[Math.Max(0, Math.Min(active, pages.Count - 1))]);
        }

        void AddPage(string u) { AddPage(u, false); }
        void AddPage(string u, bool lazy)
        {
            Page p = new Page(); p.Pending = u ?? ""; p.Lazy = lazy;
            p.Web = new WebHost();
            p.Web.UrlChanged += delegate(string nu) { p.Url = nu ?? ""; if (p == cur) { if (!addr.IsKeyboardFocusWithin) addr.Text = p.Url; UpdateButtons(); } host.RenderTabs(); };
            p.Web.TitleChanged += delegate(string tt) { p.Title = tt ?? ""; RenderStrip(); host.RenderTabs(); if (!isSide && p == cur && host.Current == tab) host.Title = Title + " \u2014 " + AppInfo.Name; };
            p.Web.Loading += delegate(bool on) { p.Loading = on; if (p == cur) UpdateButtons(); };
            p.Web.NewWindow += delegate(string nu) { if (S.B("web.inner", true)) AddPage(nu); else host.OpenWeb(nu, false); };
            p.Web.Failed += delegate(string msg) { ShowProblem("The browser engine could not start. Windows 11 normally includes it (Microsoft Edge WebView2 Runtime).\n\n" + msg); };
            Grid.SetRow(p.Web.Element, 2); Root.Children.Add(p.Web.Element);
            pages.Add(p);
            if (lazy) { p.Web.Element.Visibility = Visibility.Collapsed; RenderStrip(); return; }
            SelectPage(p);
            if (p.Pending.Length > 0) p.Web.Navigate(p.Pending);
        }

        void SelectPage(Page p)
        {
            cur = p;
            if (p.Lazy) { p.Lazy = false; if (p.Pending.Length > 0) p.Web.Navigate(p.Pending); }
            foreach (Page x in pages) x.Web.Element.Visibility = x == p ? Visibility.Visible : Visibility.Collapsed;
            addr.Text = p.Url.Length > 0 ? p.Url : p.Pending;
            UpdateButtons(); RenderStrip(); host.RenderTabs();
            if (!isSide && host.Current == tab) host.Title = Title + " \u2014 " + AppInfo.Name;
            p.Web.FocusPage();
        }

        void ClosePage(Page p)
        {
            if (pages.Count <= 1) { if (isSide) tab.ToggleSide(); else { host.CloseTab(tab, true); host.RenderTabs(); } return; }
            int i = pages.IndexOf(p); pages.Remove(p); Root.Children.Remove(p.Web.Element); p.Web.Dispose();
            if (cur == p) SelectPage(pages[Math.Min(i, pages.Count - 1)]); else RenderStrip();
        }

        static readonly string[] Palette = { "#4FC3F7", "#81C784", "#FFB74D", "#E57373", "#BA68C8", "#4DB6AC", "#F06292", "#FFD54F" };
        static readonly string[] PaletteNames = { "Blue", "Green", "Orange", "Red", "Purple", "Teal", "Pink", "Yellow" };

        string ColorOf(Page p)
        {
            if (p.Color != null) return p.Color.Length == 0 ? null : p.Color;
            string host = "";
            try { host = new Uri(p.Url.Length > 0 ? p.Url : p.Pending).Host.ToLowerInvariant(); } catch { }
            if (host.StartsWith("www.")) host = host.Substring(4);
            if (host.Length == 0) return null;
            int h = 17; foreach (char ch in host) h = h * 31 + ch;
            return Palette[(h & 0x7fffffff) % Palette.Length];
        }

        void TabMenu(Page p, FrameworkElement anchor)
        {
            ContextMenu m = new ContextMenu();
            MenuItem col = Ui.MI("Colour", G.Star, null);
            for (int i = 0; i < Palette.Length; i++)
            {
                string hex = Palette[i];
                MenuItem mi = Ui.MI(PaletteNames[i], null, delegate { p.Color = hex; RenderStrip(); });
                mi.Foreground = new SolidColorBrush(Theme.C(hex)); mi.IsChecked = p.Color == hex; col.Items.Add(mi);
            }
            col.Items.Add(new Separator());
            col.Items.Add(Ui.MI("Automatic (by website)", null, delegate { p.Color = null; RenderStrip(); }));
            col.Items.Add(Ui.MI("No colour", null, delegate { p.Color = ""; RenderStrip(); }));
            m.Items.Add(col);
            int at = pages.IndexOf(p);
            MenuItem l = Ui.MI("Move left", G.Back, delegate { MovePage(p, at - 1); }); l.IsEnabled = at > 0; m.Items.Add(l);
            MenuItem r = Ui.MI("Move right", G.Forward, delegate { MovePage(p, at + 1); }); r.IsEnabled = at < pages.Count - 1; m.Items.Add(r);
            m.Items.Add(new Separator());
            m.Items.Add(Ui.MI("Reload", G.Refresh, delegate { p.Web.Reload(); }));
            m.Items.Add(Ui.MI("Close tab", G.Close, delegate { ClosePage(p); }));
            Ui.OpenMenu(m, anchor, false);
        }

        void MovePage(Page p, int to)
        {
            to = Math.Max(0, Math.Min(pages.Count - 1, to)); int from = pages.IndexOf(p);
            if (from < 0 || from == to) return;
            pages.RemoveAt(from); pages.Insert(to, p); RenderStrip();
        }

        void RenderStrip()
        {
            strip.Children.Clear();
            stripBar.Visibility = pages.Count > 1 ? Visibility.Visible : Visibility.Collapsed;
            foreach (Page pg in pages)
            {
                Page p = pg;
                Border c = new Border(); c.CornerRadius = new CornerRadius(5, 5, 0, 0); c.Padding = new Thickness(10, 5, 4, 5); c.Margin = new Thickness(0, 0, 3, 0); c.Cursor = Cursors.Hand;
                c.SetResourceReference(Border.BackgroundProperty, p == cur ? "Panel" : "Input");
                string cx = ColorOf(p);
                if (cx != null) { c.BorderBrush = new SolidColorBrush(Theme.C(cx)); c.BorderThickness = new Thickness(0, p == cur ? 3 : 2, 0, 0); if (p != cur) c.Opacity = 0.85; }
                c.AllowDrop = true;
                DockPanel d = new DockPanel();
                TextBlock x = Ui.Glyph(G.Close, 9); x.Margin = new Thickness(8, 0, 2, 0); x.VerticalAlignment = VerticalAlignment.Center; x.ToolTip = "Close tab";
                x.SetResourceReference(TextBlock.ForegroundProperty, "TextDim");
                x.MouseLeftButtonUp += delegate(object s, MouseButtonEventArgs e) { e.Handled = true; ClosePage(p); };
                DockPanel.SetDock(x, Dock.Right); d.Children.Add(x);
                string t = p.Title.Length > 0 ? p.Title : p.Url.Length > 0 ? p.Url : "New tab";
                TextBlock tt = new TextBlock { Text = t, MaxWidth = 170, TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center, ToolTip = t };
                tt.SetResourceReference(TextBlock.ForegroundProperty, p == cur ? "Text" : "TextDim");
                d.Children.Add(tt); c.Child = d;
                Point down = new Point(-1, -1);
                c.MouseLeftButtonDown += delegate(object s, MouseButtonEventArgs e) { down = e.GetPosition(null); SelectPage(p); };
                c.MouseMove += delegate(object s, MouseEventArgs e)
                {
                    if (e.LeftButton != MouseButtonState.Pressed || down.X < 0) return;
                    Point q = e.GetPosition(null);
                    if (Math.Abs(q.X - down.X) < 8 && Math.Abs(q.Y - down.Y) < 8) return;
                    down = new Point(-1, -1);
                    DragDrop.DoDragDrop(c, new DataObject("hp.webtab", pages.IndexOf(p).ToString()), DragDropEffects.Move);
                };
                c.DragOver += delegate(object s, DragEventArgs e) { e.Effects = e.Data.GetDataPresent("hp.webtab") ? DragDropEffects.Move : DragDropEffects.None; e.Handled = true; };
                c.Drop += delegate(object s, DragEventArgs e)
                {
                    e.Handled = true; if (!e.Data.GetDataPresent("hp.webtab")) return;
                    int from; if (!int.TryParse((string)e.Data.GetData("hp.webtab"), out from) || from < 0 || from >= pages.Count) return;
                    MovePage(pages[from], pages.IndexOf(p));
                };
                c.MouseRightButtonUp += delegate(object s, MouseButtonEventArgs e) { e.Handled = true; TabMenu(p, c); };
                c.MouseDown += delegate(object s, MouseButtonEventArgs e) { if (e.ChangedButton == MouseButton.Middle) { e.Handled = true; ClosePage(p); } };
                strip.Children.Add(c);
            }
        }

        void UpdateButtons()
        {
            backBtn.IsEnabled = web != null && web.CanBack; fwdBtn.IsEnabled = web != null && web.CanForward;
            ((TextBlock)reloadBtn.Content).Text = loading ? G.Close : G.Refresh;
            reloadBtn.ToolTip = loading ? "Stop loading" : "Reload";
        }

        /// <summary>A web address opens as is; a file path opens the file; anything else is searched.</summary>
        public static string ToUrl(string t)
        {
            t = (t ?? "").Trim();
            if (t.Length == 0) return "about:blank";
            string low = t.ToLowerInvariant();
            if (low.StartsWith("http://") || low.StartsWith("https://") || low.StartsWith("file:") || low.StartsWith("about:") || low.StartsWith("edge:")) return t;
            try { if (File.Exists(t)) return new Uri(t).AbsoluteUri; } catch { }
            if (t.IndexOf(' ') < 0 && (t.IndexOf('.') > 0 || low.StartsWith("localhost"))) return "https://" + t;
            string se = S.Get("web.search", "Google");
            string baseUrl = se == "Bing" ? "https://www.bing.com/search?q=" : se == "DuckDuckGo" ? "https://duckduckgo.com/?q=" : "https://www.google.com/search?q=";
            return baseUrl + Uri.EscapeDataString(t);
        }

        public void Go(string input)
        {
            string u = ToUrl(input);
            pending = u; addr.Text = u;
            if (web != null) web.Navigate(u);
        }

        public void FocusAddress() { addr.Focus(); addr.SelectAll(); }
        public void Dispose() { foreach (Page p in pages) p.Web.Dispose(); }
    }

    sealed partial class MainWindow
    {
        public TabView OpenWeb(string url, bool background)
        {
            if (!S.B("web.enabled", true)) { Toast("Browser tabs are turned off in Settings"); return null; }
            bool blank = string.IsNullOrEmpty(url);
            if (blank) url = S.Get("web.home", "https://www.google.com");
            TabView t = new TabView(this);
            t.AddPane(DefaultTabPath(), true);   // every tab keeps a (hidden) folder pane so the rest of the app always has a folder to refer to
            t.Web = new WebTab(this, t, url);
            t.BuildGrid();
            int at = Current == null ? Tabs.Count : Tabs.IndexOf(Current) + 1;
            Tabs.Insert(Math.Min(at, Tabs.Count), t);
            SortPinned();
            if (background) RenderTabs(); else { SelectTab(t); if (blank) t.Web.FocusAddress(); }
            return t;
        }
    }
}
