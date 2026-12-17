// HyperPane - Designed by Nadhim Al.riyami
// Entry point: single instance, system tray, global hotkey, Start-with-Windows registration.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Markup;
using System.Windows.Threading;
using Microsoft.Win32;
using System.Windows.Controls;
using WF = System.Windows.Forms;

namespace HyperPane
{
    static class App
    {
        public static MainWindow Window;
        static WF.NotifyIcon tray;
        static WF.ToolStripMenuItem pauseItem, workspacesItem;
        static Mutex mutex;
        static EventWaitHandle showEvent;
        static HwndSource hwndSource;
        const int HotkeyId = 0x4850;
        const string InstanceName = "HyperPane.NadhimAlriyami.SingleInstance";
        const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";

        public static bool TrayAvailable { get { return tray != null; } }

        [STAThread]
        static int Main(string[] args)
        {
            // multicore JIT: Windows compiles the start-up code on spare cores from the second launch on (faster start)
            try
            {
                string jitDir = System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "HyperPane");
                System.IO.Directory.CreateDirectory(jitDir);
                System.Runtime.ProfileOptimization.SetProfileRoot(jitDir);
                System.Runtime.ProfileOptimization.StartProfile("startup.jit");
            }
            catch { }
            bool minimized = args.Any(delegate(string a) { return string.Equals(a, "--minimized", StringComparison.OrdinalIgnoreCase); });
            string openPath = args.FirstOrDefault(delegate(string a) { return !a.StartsWith("--"); });
            if (openPath != null)
            {
                openPath = openPath.Trim().Trim('"');
                if (openPath.Length == 2 && openPath[1] == ':') openPath += "\\";
                if (openPath.Length == 0) openPath = null;
                else if (!Directory.Exists(openPath) && !File.Exists(openPath))
                {
                    // Control Panel, Recycle Bin, shell: and ::{CLSID} locations only exist inside Windows Explorer.
                    // Guard: if the same request bounces straight back to us, stop forwarding (prevents any launch loop).
                    bool bounced = false;
                    try
                    {
                        string dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "HyperPane");
                        Directory.CreateDirectory(dir);
                        string mark = Path.Combine(dir, "forward.txt");
                        if (File.Exists(mark))
                        {
                            string[] parts = File.ReadAllText(mark).Split('|');
                            long ticks;
                            bounced = parts.Length == 2 && parts[0] == openPath && long.TryParse(parts[1], out ticks) && (DateTime.UtcNow.Ticks - ticks) < TimeSpan.FromSeconds(15).Ticks;
                        }
                        if (!bounced) File.WriteAllText(mark, openPath + "|" + DateTime.UtcNow.Ticks);
                    }
                    catch { bounced = true; }
                    if (!bounced)
                    {
                        try { System.Diagnostics.Process.Start("explorer.exe", "\"" + openPath + "\""); } catch { }
                        return 0;
                    }
                    openPath = null;
                }
            }
            bool summon = args.Length == 0 || openPath != null;

            bool created;
            mutex = new Mutex(true, InstanceName, out created);
            if (!created)
            {
                // hand the request to the running instance and leave
                try
                {
                    if (openPath != null)
                    {
                        string dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "HyperPane");
                        Directory.CreateDirectory(dir);
                        File.WriteAllText(Path.Combine(dir, "open-request.txt"), openPath);
                    }
                    if (summon || !minimized) EventWaitHandle.OpenExisting(InstanceName + ".Show").Set();
                }
                catch { }
                return 0;
            }
            showEvent = new EventWaitHandle(false, EventResetMode.AutoReset, InstanceName + ".Show");

#if HPTEST
            System.Windows.Media.RenderOptions.ProcessRenderMode = System.Windows.Interop.RenderMode.SoftwareOnly;
#endif
            Application app = new Application();
            app.ShutdownMode = ShutdownMode.OnExplicitShutdown;
            app.DispatcherUnhandledException += delegate(object s, DispatcherUnhandledExceptionEventArgs e)
            {
                Log.Error("ui", e.Exception);
                e.Handled = true;
                try { if (Window != null) Window.Toast("Something went wrong: " + e.Exception.Message + " (details in error.log)"); } catch { }
            };
            AppDomain.CurrentDomain.UnhandledException += delegate(object s, UnhandledExceptionEventArgs e) { Exception ex = e.ExceptionObject as Exception; if (ex != null) Log.Error("fatal", ex); };

            Db.Open();
            S.Load();
            Theme.Apply();
            using (Stream st = typeof(App).Assembly.GetManifestResourceStream("theme.xaml"))
                app.Resources.MergedDictionaries.Add((ResourceDictionary)XamlReader.Load(st));
            Tags.Load();
            RepairRegistrations();
            System.Threading.ThreadPool.QueueUserWorkItem(delegate { FF.TrimCache(false); ThumbLoader.TrimDisk(S.I("perf.thumbCacheMB", 512)); });

            Window = new MainWindow();
            InitTray();
            try
            {
                IntPtr h = new WindowInteropHelper(Window).EnsureHandle();
                hwndSource = HwndSource.FromHwnd(h);
                hwndSource.AddHook(WndProc);
                RegisterHotkey();
            }
            catch (Exception ex) { Log.Error("hotkey", ex); }

            Thread waiter = new Thread(delegate()
            {
                while (true)
                {
                    showEvent.WaitOne();
                    Window.Dispatcher.BeginInvoke(new Action(delegate
                    {
                        Window.ShowFromTray();
                        try
                        {
                            string req = Path.Combine(Db.DataDir ?? "", "open-request.txt");
                            if (File.Exists(req)) { string p = File.ReadAllText(req).Trim(); File.Delete(req); if (p.Length > 0) Window.OpenTab(p, false); }
                        }
                        catch { }
                    }));
                }
            });
            waiter.IsBackground = true; waiter.Start();

            if (openPath != null) { try { Window.OpenTab(openPath, false); } catch { } }
            if (!(minimized && TrayAvailable))
            {
                if (S.B("win.max", false)) Window.WindowState = WindowState.Maximized;
                Window.Show();
            }
#if HPTEST
            TestHarness.Start();
#endif
            app.Run();
            return 0;
        }

        // ------------------------------------------------------------------ tray
        sealed class DarkColors : WF.ProfessionalColorTable
        {
            static System.Drawing.Color C(int r, int g, int b) { return System.Drawing.Color.FromArgb(r, g, b); }
            public override System.Drawing.Color ToolStripDropDownBackground { get { return C(22, 27, 34); } }
            public override System.Drawing.Color ImageMarginGradientBegin { get { return C(22, 27, 34); } }
            public override System.Drawing.Color ImageMarginGradientMiddle { get { return C(22, 27, 34); } }
            public override System.Drawing.Color ImageMarginGradientEnd { get { return C(22, 27, 34); } }
            public override System.Drawing.Color MenuBorder { get { return C(48, 54, 61); } }
            public override System.Drawing.Color MenuItemBorder { get { return C(48, 54, 61); } }
            public override System.Drawing.Color MenuItemSelected { get { return C(31, 38, 48); } }
            public override System.Drawing.Color MenuItemSelectedGradientBegin { get { return C(31, 38, 48); } }
            public override System.Drawing.Color MenuItemSelectedGradientEnd { get { return C(31, 38, 48); } }
            public override System.Drawing.Color MenuItemPressedGradientBegin { get { return C(31, 38, 48); } }
            public override System.Drawing.Color MenuItemPressedGradientEnd { get { return C(31, 38, 48); } }
            public override System.Drawing.Color SeparatorDark { get { return C(48, 54, 61); } }
            public override System.Drawing.Color SeparatorLight { get { return C(48, 54, 61); } }
        }

        static WF.ToolStripMenuItem Item(string text, Action click)
        {
            WF.ToolStripMenuItem i = new WF.ToolStripMenuItem(text);
            i.ForeColor = System.Drawing.Color.FromArgb(230, 237, 243);
            if (click != null) i.Click += delegate { Window.Dispatcher.BeginInvoke(new Action(click)); };
            return i;
        }

        static void InitTray()
        {
            try
            {
                tray = new WF.NotifyIcon();
                try { tray.Icon = System.Drawing.Icon.ExtractAssociatedIcon(AppInfo.ExePath); } catch { tray.Icon = System.Drawing.SystemIcons.Application; }
                tray.Text = AppInfo.Name;
                WF.ContextMenuStrip menu = new WF.ContextMenuStrip();
                menu.Renderer = new WF.ToolStripProfessionalRenderer(new DarkColors());
                menu.BackColor = System.Drawing.Color.FromArgb(22, 27, 34);
                WF.ToolStripMenuItem open = Item("Open HyperPane", delegate { Window.ShowFromTray(); });
                open.Font = new System.Drawing.Font(open.Font, System.Drawing.FontStyle.Bold);
                menu.Items.Add(open);
                menu.Items.Add(Item("New Tab", delegate { Window.ShowFromTray(); Window.OpenTab(null, false); }));
                workspacesItem = Item("Saved Workspaces", null);
                menu.Items.Add(workspacesItem);
                pauseItem = Item("Pause Active Transfers", delegate { Transfers.PauseAll(Transfers.AnyRunning); });
                menu.Items.Add(pauseItem);
                menu.Items.Add(new WF.ToolStripSeparator());
                menu.Items.Add(Item("Settings", delegate { Window.OpenSettings(null); }));
                menu.Items.Add(new WF.ToolStripSeparator());
                menu.Items.Add(Item("Exit Completely", delegate { ExitCompletely(); }));
                menu.Opening += delegate { RefreshTrayMenu(); UpdateTrayTransfers(); };
                tray.ContextMenuStrip = menu;
                tray.MouseClick += delegate(object s, WF.MouseEventArgs e)
                {
                    if (e.Button != WF.MouseButtons.Left) return;
                    Window.Dispatcher.BeginInvoke(new Action(delegate { if (Window.IsVisible && Window.IsActive) Window.HideToTray(); else Window.ShowFromTray(); }));
                };
                tray.Visible = true;
                RefreshTrayMenu();
            }
            catch (Exception ex) { Log.Error("tray", ex); tray = null; }
        }

        public static void RefreshTrayMenu()
        {
            if (tray == null || workspacesItem == null) return;
            try
            {
                workspacesItem.DropDownItems.Clear();
                List<string> names = MainWindow.WorkspaceNames();
                foreach (string n0 in names)
                {
                    string n = n0;
                    workspacesItem.DropDownItems.Add(Item(n, delegate { Window.ShowFromTray(); Window.LoadWorkspace(n); }));
                }
                if (names.Count == 0) { WF.ToolStripMenuItem none = Item("(none saved yet)", null); none.Enabled = false; workspacesItem.DropDownItems.Add(none); }
                WF.ToolStripDropDownMenu dd = workspacesItem.DropDown as WF.ToolStripDropDownMenu;
                if (dd != null) dd.BackColor = System.Drawing.Color.FromArgb(22, 27, 34);
            }
            catch { }
        }

        public static void UpdateTrayTransfers()
        {
            if (tray == null) return;
            try
            {
                List<TransferJob> jobs = Transfers.Snapshot();
                int active = jobs.Count(delegate(TransferJob j) { return j.Active; });
                pauseItem.Enabled = active > 0;
                pauseItem.Text = Transfers.AnyRunning || active == 0 ? "Pause Active Transfers" : "Resume Active Transfers";
                tray.Text = active == 0 ? AppInfo.Name : AppInfo.Name + " — " + active + (active == 1 ? " transfer" : " transfers");
            }
            catch { }
        }

        public static void Balloon(string title, string text)
        {
            try { if (tray != null) tray.ShowBalloonTip(4000, title, text, WF.ToolTipIcon.Info); } catch { }
        }

        public static void ExitCompletely()
        {
            if (S.B("general.protectTransfers", true) && Transfers.AnyRunning)
            {
                if (!Window.IsVisible) Window.ShowFromTray();
                if (!Ui.Confirm(Window, "Transfers are still running", "Exiting now stops the active copy / move queue. Unfinished jobs are kept and come back paused next time.\n\nExit anyway?", "Exit HyperPane")) return;
            }
            try
            {
                Window.ReallyClose = true;
                Window.SaveSession();
                if (hwndSource != null) Native.UnregisterHotKey(hwndSource.Handle, HotkeyId);
                if (tray != null) { tray.Visible = false; tray.Dispose(); tray = null; }
                Db.Close();
            }
            catch { }
            Application.Current.Shutdown();
        }

        // ------------------------------------------------------------------ global hotkey
        static IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
        {
            if (msg == 0x0312 && wParam.ToInt32() == HotkeyId)
            {
                handled = true;
                if (Window.IsVisible && Window.IsActive && Window.WindowState != WindowState.Minimized) Window.HideToTray(); else Window.ShowFromTray();
            }
            return IntPtr.Zero;
        }

        /// <summary>Returns false when the combination could not be registered (already in use).</summary>
        public static bool RegisterHotkey()
        {
            if (hwndSource == null) return false;
            Native.UnregisterHotKey(hwndSource.Handle, HotkeyId);
            if (!S.B("hotkey.enabled", true)) return true;
            uint mods, vk;
            if (!Keymap.ParseHotkey(S.Get("hotkey.gesture", "Ctrl+Alt+E"), out mods, out vk)) return false;
            return Native.RegisterHotKey(hwndSource.Handle, HotkeyId, mods | 0x4000 /* MOD_NOREPEAT */, vk);
        }

        // ------------------------------------------------------------------ Start with Windows / folder menu
        public static bool GetAutoStart()
        {
            try { using (RegistryKey k = Registry.CurrentUser.OpenSubKey(RunKey)) return k != null && k.GetValue(AppInfo.Name) != null; } catch { return false; }
        }
        public static void SetAutoStart(bool on)
        {
            try
            {
                using (RegistryKey k = Registry.CurrentUser.CreateSubKey(RunKey))
                {
                    if (on) k.SetValue(AppInfo.Name, "\"" + AppInfo.ExePath + "\"" + (S.B("general.startMinimized", true) ? " --minimized" : ""));
                    else k.DeleteValue(AppInfo.Name, false);
                }
            }
            catch (Exception ex) { Log.Error("autostart", ex); }
        }

        // ----- default file manager (per-user, reversible; Windows Explorer itself is never touched) -----
        static readonly string[] DefaultKeys = {
            @"Software\Classes\Folder\shell\open\command",
            @"Software\Classes\Directory\shell\open\command",
            @"Software\Classes\Drive\shell\open\command",
            @"Software\Classes\Folder\shell\explore\command",
            @"Software\Classes\CLSID\{52205fd8-5dfb-447d-801a-d0b52f2e83e1}\shell\opennewwindow\command"   // Win+E / "File Explorer" launches
        };
        const string DefaultMarker = "HyperPaneDefault";

        public static bool IsDefaultFileManager()
        {
            try
            {
                using (RegistryKey k = Registry.CurrentUser.OpenSubKey(DefaultKeys[0]))
                    return k != null && Convert.ToString(k.GetValue("")).IndexOf("HyperPane", StringComparison.OrdinalIgnoreCase) >= 0;
            }
            catch { return false; }
        }

        /// <summary>
        /// HyperPane no longer offers to replace Explorer as the default file manager: rewriting the folder "open"
        /// handlers is what shell hijackers do, and security software blocks it. Restore-Explorer.cmd stays in the
        /// folder only to undo a switch made by an earlier version.
        /// </summary>
        public const string RestoreScript = "Restore-Explorer.cmd";

        /// <summary>If the exe was moved, point the Run entry / default-file-manager / folder-menu registrations at the new location.</summary>
        static void RepairRegistrations()
        {
            try
            {
                string exe = AppInfo.ExePath;
                if (GetAutoStart())
                {
                    using (RegistryKey k = Registry.CurrentUser.OpenSubKey(RunKey))
                        if (k != null && Convert.ToString(k.GetValue(AppInfo.Name)).IndexOf(exe, StringComparison.OrdinalIgnoreCase) < 0) SetAutoStart(true);
                }
                if (HasFolderVerb())
                {
                    using (RegistryKey k = Registry.CurrentUser.OpenSubKey(VerbDir + @"\command"))
                        if (k != null && Convert.ToString(k.GetValue("")).IndexOf(exe, StringComparison.OrdinalIgnoreCase) < 0) SetFolderVerb(true);
                }
            }
            catch (Exception ex) { Log.Error("repair", ex); }
        }

        const string VerbDir = @"Software\Classes\Directory\shell\HyperPane";
        const string VerbBg = @"Software\Classes\Directory\Background\shell\HyperPane";
        public static bool HasFolderVerb()
        {
            try { using (RegistryKey k = Registry.CurrentUser.OpenSubKey(VerbDir)) return k != null; } catch { return false; }
        }
        public static void SetFolderVerb(bool on)
        {
            try
            {
                if (!on) { Registry.CurrentUser.DeleteSubKeyTree(VerbDir, false); Registry.CurrentUser.DeleteSubKeyTree(VerbBg, false); return; }
                string exe = AppInfo.ExePath;
                foreach (string[] v in new string[][] { new string[] { VerbDir, "%1" }, new string[] { VerbBg, "%V" } })
                {
                    using (RegistryKey k = Registry.CurrentUser.CreateSubKey(v[0])) { k.SetValue("", "Open in HyperPane"); k.SetValue("Icon", "\"" + exe + "\""); }
                    using (RegistryKey k = Registry.CurrentUser.CreateSubKey(v[0] + @"\command")) k.SetValue("", "\"" + exe + "\" \"" + v[1] + "\"");
                }
            }
            catch (Exception ex) { Log.Error("verb", ex); }
        }
    }

#if HPTEST
    /// <summary>Scripted UI driver used only by the automated smoke test build.</summary>
    static class TestHarness
    {
        public static void Start()
        {
            string script = Environment.GetEnvironmentVariable("HP_TEST");
            if (string.IsNullOrEmpty(script)) return;
            Queue<string> steps = new Queue<string>(script.Split(';'));
            DispatcherTimer t = new DispatcherTimer(); t.Interval = TimeSpan.FromSeconds(3);
            t.Tick += delegate
            {
                if (steps.Count == 0) { t.Stop(); return; }
                string s = steps.Dequeue().Trim(); string arg = s.Contains(":") ? s.Substring(s.IndexOf(':') + 1) : "";
                try
                {
                    File.AppendAllText(Path.Combine(Db.DataDir, "test.log"), s + "\n");
                    MainWindow w = App.Window;
                    if (s.StartsWith("cmd:")) w.Dispatcher.BeginInvoke(new Action(delegate { w.Do(arg); }));
                    else if (s.StartsWith("nav:")) w.NavigateActive(arg);
                    else if (s.StartsWith("tab:")) w.OpenTab(arg, false);
                    else if (s.StartsWith("savews:")) w.SaveWorkspace(arg);
                    else if (s == "updatews") w.UpdateWorkspace();
                    else if (s.StartsWith("cliptext:")) { Clipboard.SetText(arg); }
                    else if (s.StartsWith("clipimg:")) { Clipboard.SetImage(new System.Windows.Media.Imaging.BitmapImage(new Uri(arg))); }
                    else if (s == "wsmenu") w.Dispatcher.BeginInvoke(new Action(delegate { w.ShowWorkspaceMenu(w.ActivePane); }));
                    else if (s.StartsWith("select:")) foreach (string n in arg.Split(',')) { if (n == arg.Split(',')[0]) w.ActivePane.SelectIndex(int.Parse(n)); }
                    else if (s.StartsWith("filter:")) { w.ActivePane.Filter = new FilterSpec(); foreach (string c in arg.Split(' ')) w.ActivePane.Filter.Chips.Add(c); w.ActivePane.Refilter(); w.SyncCommandBar(); }
                    else if (s == "menu") w.Dispatcher.BeginInvoke(new Action(delegate { w.ShowContextMenu(w.ActivePane, w.ActivePane); }));
                    else if (s.StartsWith("settings:")) w.Dispatcher.BeginInvoke(new Action(delegate { w.OpenSettings(arg); }));
                    else if (s == "closedialog") { foreach (Window x in Application.Current.Windows) if (x != w) { x.Close(); break; } }
                    else if (s == "terminal") w.ShowTerminal(true);
                    else if (s == "queue") w.ShowQueue(true);
                    else if (s.StartsWith("copy:")) { string[] p = arg.Split('>'); Transfers.Copy(new string[] { p[0] }, p[1], false); }
                    else if (s.StartsWith("tag:")) Tags.Toggle(w.ActivePane.SelectedPaths, arg);
                    else if (s == "quit") { App.ExitCompletely(); }
                    else if (s == "renametest") RenameTest();
                    else if (s.StartsWith("ffraw:")) { string o; try { o = FF.Run(FF.Find(), "-hide_banner -i \"" + arg + "\"", 15000, null, null); } catch (Exception ex2) { o = "EX " + ex2; } File.AppendAllText(Path.Combine(Db.DataDir, "test.log"), "FF=" + FF.Find() + " OUT=[" + o + "]\n"); }
                    else if (s.StartsWith("set:")) { string[] kv = arg.Split(new char[] { '=' }, 2); S.Set(kv[0], kv[1]); FF.Reset(); }
                    else if (s == "enter") w.Dispatcher.BeginInvoke(new Action(delegate
                    {
                        UIElement fe = System.Windows.Input.Keyboard.FocusedElement as UIElement; if (fe == null) return;
                        System.Windows.Input.KeyEventArgs k = new System.Windows.Input.KeyEventArgs(System.Windows.Input.Keyboard.PrimaryDevice, PresentationSource.FromVisual(w), 0, System.Windows.Input.Key.Enter);
                        k.RoutedEvent = System.Windows.Input.Keyboard.PreviewKeyDownEvent; fe.RaiseEvent(k);
                    }));
                    else if (s.StartsWith("type:")) w.Dispatcher.BeginInvoke(new Action(delegate { TextBox fb = Ui.FindChild<TextBox>(w); if (fb != null) { fb.Focus(); fb.Text = arg; } }));
                }
                catch (Exception ex) { File.AppendAllText(Path.Combine(Db.DataDir, "test.log"), "ERR " + ex + "\n"); }
            };
            t.Start();
        }

        static void RenameTest()
        {
            string log = Path.Combine(Db.DataDir, "rename.log");
            string[] names = { "2k_1.mp4", "2K_final.mp4", "a_b_c_d.txt", "abcdef.png", "hello world of DJ mixes.wav" };
            List<FileItem> files = new List<FileItem>();
            foreach (string n in names) { FileItem f = new FileItem(); f.Name = n; f.FullPath = "C:\\data\\Shots\\" + n; f.Size = 1234; f.Mtime = new DateTime(2026, 3, 9, 14, 5, 6).ToFileTime(); files.Add(f); }
            Action<string, RenameSpec> run = delegate(string title, RenameSpec sp)
            {
                Renamer.Ctx c = Renamer.NewCtx(sp, files.Count);
                System.Text.StringBuilder sb = new System.Text.StringBuilder(title + ": ");
                for (int i = 0; i < files.Count; i++) sb.Append("[" + Renamer.Apply(sp, c, files[i], i) + "] ");
                File.AppendAllText(log, sb.ToString() + "\n");
            };
            RenameSpec x;
            x = new RenameSpec(); x.ReplaceOn = true; x.Find = "*"; x.Repl = "Shot"; run("star=all", x);
            x = new RenameSpec(); x.ReplaceOn = true; x.Find = "*"; x.Repl = "Clip_<Counter>"; run("star+counter", x);
            x = new RenameSpec(); x.AddOn = true; x.AddText = "_<Counter>"; x.AddFromEnd = true; x.CPadAuto = false; x.CPad = 3; x.CStart = 10; x.CStep = 10; run("add counter at end, step 10", x);
            x = new RenameSpec(); x.AddOn = true; x.AddText = "xxx"; x.AddPos = 2; run("add pos2", x);
            x = new RenameSpec(); x.AddOn = true; x.AddText = "xxx"; x.AddPos = 2; x.AddOverwrite = true; run("overwrite pos2", x);
            x = new RenameSpec(); x.ReplaceOn = true; x.Find = "_"; x.Repl = " "; x.Skip = 1; x.Count = 1; run("skip1 count1", x);
            x = new RenameSpec(); x.CounterOn = true; x.CStart = 5; x.CStep = 5; x.CPadAuto = false; x.CPad = 3; run("counter first", x);
            x = new RenameSpec(); x.CounterOn = true; x.CounterWhere = "Last"; x.CounterSep = "_"; x.CounterReplaceName = true; x.CounterNewName = "Take"; run("counter last replace", x);
            x = new RenameSpec(); x.CaseOn = true; x.CaseName = "Title Case"; x.CaseExt = "UPPER CASE"; run("title", x);
            x = new RenameSpec(); x.FormatOn = true; x.Format = "<Parent>_<Name>_<Date-yyyyMMdd>"; run("format", x);
            x = new RenameSpec(); x.ReplaceOn = true; x.Find = "2k?"; x.Repl = "4K-"; run("wild ?", x);
            x = new RenameSpec(); x.RemoveOn = true; x.RemCount = 999; x.RemPos = 3; run("remove 999@3", x);
            x = new RenameSpec(); x.RemoveOn = true; x.RemCount = 2; x.RemFromEnd = true; run("remove 2 from end", x);
            x = new RenameSpec(); x.MoveOn = true; x.MoveCount = 2; x.MoveFrom = 0; x.MoveTo = 2; run("move 2 from0 to2", x);
            x = new RenameSpec(); x.ReplaceOn = true; x.UseRegex = true; x.Find = "(\\w+)_(\\w+)"; x.Repl = "$2-$1"; run("regex swap groups", x);
            x = new RenameSpec(); x.ReplaceOn = true; x.Find = "a"; x.Repl = "b"; x.Swap = true; run("swap a<->b", x);
            x = new RenameSpec(); x.PadOn = true; x.PadDigits = 3; x.SpaceOn = true; x.UnderscoreToSpace = true; run("pad+underscore", x);
            x = new RenameSpec(); x.ProcExt = true; x.ProcName = false; x.ReplaceOn = true; x.Find = "mp4"; x.Repl = "mov"; run("ext only", x);
            RenameSpec round = RenameSpec.FromDict(Json.Obj(Json.Parse(Json.Write(x.ToDict()))));
            File.AppendAllText(log, "preset roundtrip: " + (round.Find == "mp4" && round.ProcExt && !round.ProcName) + "\n");
            FilterSpec fs = new FilterSpec(); fs.Text = ".mp4 .PNG final"; 
            File.AppendAllText(log, "filter .mp4 .PNG final: " + string.Join(",", files.Where(delegate(FileItem f) { return fs.Match(f); }).Select(delegate(FileItem f) { return f.Name; }).ToArray()) + "\n");
            FilterSpec fs2 = new FilterSpec(); fs2.Chips.Add(".wav,.txt");
            File.AppendAllText(log, "chip .wav,.txt: " + string.Join(",", files.Where(delegate(FileItem f) { return fs2.Match(f); }).Select(delegate(FileItem f) { return f.Name; }).ToArray()) + "\n");
        }
    }
#endif
}
