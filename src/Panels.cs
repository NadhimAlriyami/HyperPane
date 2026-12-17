// HyperPane - Designed by Nadhim Al.riyami
// Bottom dock: transfer queue manager with speed graphs, and the embedded mini terminal.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Windows.Threading;

namespace HyperPane
{
    sealed class QueuePanel
    {
        public readonly Border Root = new Border();
        readonly MainWindow host;
        readonly StackPanel rows = new StackPanel();
        readonly TextBlock summary = new TextBlock();
        readonly Dictionary<TransferJob, JobRow> map = new Dictionary<TransferJob, JobRow>();
        Button pauseAll;

        sealed class JobRow
        {
            public Grid Root = new Grid();
            public TextBlock Title = new TextBlock(), Status = new TextBlock();
            public ProgressBar Bar = new ProgressBar();
            public Polyline Graph = new Polyline();
            public Button Pause, Cancel;
        }

        public QueuePanel(MainWindow h)
        {
            host = h;
            Root.Visibility = Visibility.Collapsed; Root.BorderThickness = new Thickness(0, 1, 0, 0); Root.MaxHeight = 210;
            Root.SetResourceReference(Border.BackgroundProperty, "Panel"); Root.SetResourceReference(Border.BorderBrushProperty, "Border");
            DockPanel dp = new DockPanel();
            DockPanel head = new DockPanel(); head.Margin = new Thickness(10, 5, 8, 3);
            StackPanel hb = new StackPanel(); hb.Orientation = Orientation.Horizontal;
            pauseAll = Ui.ToolBtn(G.Pause, "Pause all", null, delegate { Transfers.PauseAll(Transfers.AnyRunning); });
            hb.Children.Add(pauseAll);
            hb.Children.Add(Ui.ToolBtn(G.Check, "Clear finished", null, delegate { Transfers.ClearFinished(); }));
            hb.Children.Add(Ui.ToolBtn(G.Close, null, "Hide queue", delegate { host.ShowQueue(false); }));
            DockPanel.SetDock(hb, Dock.Right); head.Children.Add(hb);
            TextBlock t = Ui.Label("TRANSFER QUEUE", true); t.FontSize = 11; t.FontWeight = FontWeights.SemiBold; t.Margin = new Thickness(0, 0, 14, 0);
            DockPanel.SetDock(t, Dock.Left); head.Children.Add(t);
            summary.VerticalAlignment = VerticalAlignment.Center; summary.SetResourceReference(TextBlock.ForegroundProperty, "TextDim");
            head.Children.Add(summary);
            DockPanel.SetDock(head, Dock.Top); dp.Children.Add(head);
            ScrollViewer sv = new ScrollViewer(); sv.VerticalScrollBarVisibility = ScrollBarVisibility.Auto; sv.Focusable = false;
            rows.Margin = new Thickness(10, 0, 8, 8);
            sv.Content = rows; dp.Children.Add(sv);
            Root.Child = dp;
        }

        JobRow Make(TransferJob j)
        {
            JobRow r = new JobRow();
            r.Root.Margin = new Thickness(0, 4, 0, 4);
            ColumnDefinition c0 = new ColumnDefinition(); c0.Width = new GridLength(1, GridUnitType.Star);
            ColumnDefinition c1 = new ColumnDefinition(); c1.Width = new GridLength(130);
            ColumnDefinition c2 = new ColumnDefinition(); c2.Width = GridLength.Auto;
            r.Root.ColumnDefinitions.Add(c0); r.Root.ColumnDefinitions.Add(c1); r.Root.ColumnDefinitions.Add(c2);
            for (int i = 0; i < 3; i++) { RowDefinition rd = new RowDefinition(); rd.Height = GridLength.Auto; r.Root.RowDefinitions.Add(rd); }
            r.Title.TextTrimming = TextTrimming.CharacterEllipsis;
            r.Status.FontSize = 11.5; r.Status.TextTrimming = TextTrimming.CharacterEllipsis; r.Status.SetResourceReference(TextBlock.ForegroundProperty, "TextDim");
            r.Bar.Margin = new Thickness(0, 4, 0, 3); r.Bar.Maximum = 100;
            Grid.SetRow(r.Bar, 1); Grid.SetRow(r.Status, 2);
            Border gb = new Border(); gb.Height = 34; gb.Margin = new Thickness(12, 0, 8, 0); gb.CornerRadius = new CornerRadius(4); gb.ClipToBounds = true;
            gb.SetResourceReference(Border.BackgroundProperty, "Bg"); gb.ToolTip = "Transfer speed";
            r.Graph.StrokeThickness = 1.5; r.Graph.SetResourceReference(Shape.StrokeProperty, "Accent");
            gb.Child = r.Graph;
            Grid.SetColumn(gb, 1); Grid.SetRowSpan(gb, 3);
            StackPanel bp = new StackPanel(); bp.Orientation = Orientation.Horizontal; bp.VerticalAlignment = VerticalAlignment.Center;
            r.Pause = Ui.ToolBtn(G.Pause, null, "Pause / resume", delegate { Transfers.SetPaused(j, !j.PauseReq); });
            r.Cancel = Ui.ToolBtn(G.Close, null, "Cancel", delegate { if (j.Active) Transfers.Cancel(j); else { lock (Transfers.Jobs) Transfers.Jobs.Remove(j); Transfers.Version++; } });
            bp.Children.Add(r.Pause); bp.Children.Add(r.Cancel);
            Grid.SetColumn(bp, 2); Grid.SetRowSpan(bp, 3);
            r.Root.Children.Add(r.Title); r.Root.Children.Add(r.Bar); r.Root.Children.Add(r.Status); r.Root.Children.Add(gb); r.Root.Children.Add(bp);
            return r;
        }

        public void Update()
        {
            List<TransferJob> jobs = Transfers.Snapshot();
            foreach (TransferJob gone in map.Keys.Where(delegate(TransferJob k) { return !jobs.Contains(k); }).ToList()) { rows.Children.Remove(map[gone].Root); map.Remove(gone); }
            foreach (TransferJob j in jobs)
            {
                JobRow r;
                if (!map.TryGetValue(j, out r)) { r = Make(j); map[j] = r; rows.Children.Add(r.Root); }
                r.Title.Text = j.Title;
                string st = j.StatusText;
                if (j.State == JobState.Running && !j.PauseReq && j.Current.Length > 0) st += "   \u2022   " + System.IO.Path.GetFileName(j.Current);
                if (j.Files > 0) st = j.FilesDone.ToString("N0") + " / " + j.Files.ToString("N0") + " files   \u2022   " + st;
                r.Status.Text = st;
                r.Bar.Value = j.Percent;
                r.Pause.Visibility = j.Active ? Visibility.Visible : Visibility.Collapsed;
                r.Pause.Content = Ui.Glyph(j.PauseReq ? G.Play : G.Pause, 14);
                r.Cancel.ToolTip = j.Active ? "Cancel" : "Remove from list";
                PointCollection pts = new PointCollection();
                double[] h;
                lock (j.SpeedHistory) h = j.SpeedHistory.ToArray();
                if (h.Length > 1)
                {
                    double max = Math.Max(1, h.Max());
                    for (int i = 0; i < h.Length; i++) pts.Add(new Point(i * (130.0 - 20) / 59.0, 32 - (h[i] / max) * 28));
                }
                r.Graph.Points = pts;
            }
            int active = jobs.Count(delegate(TransferJob j) { return j.Active; });
            summary.Text = jobs.Count == 0 ? "No transfers. Copy / move with Ctrl+C / Ctrl+V, drag and drop, or F5 / F6 in dual-pane." : active + " active, " + (jobs.Count - active) + " finished";
            bool running = Transfers.AnyRunning;
            pauseAll.Content = MakeLabel(running ? G.Pause : G.Play, running ? "Pause all" : "Resume all");
            pauseAll.IsEnabled = active > 0;
        }

        static StackPanel MakeLabel(string glyph, string text)
        {
            StackPanel sp = new StackPanel(); sp.Orientation = Orientation.Horizontal;
            TextBlock g = Ui.Glyph(glyph, 14); g.Margin = new Thickness(0, 0, 6, 0);
            sp.Children.Add(g); sp.Children.Add(Ui.Label(text, false));
            return sp;
        }
    }

    /// <summary>
    /// Small floating progress window, like Explorer's copy dialog: one plain progress bar per transfer.
    /// Opens when a copy / move starts and closes by itself when everything finished without errors.
    /// </summary>
    sealed class TransferWindow
    {
        readonly MainWindow host;
        Window win; StackPanel rows;
        readonly Dictionary<TransferJob, Row> map = new Dictionary<TransferJob, Row>();
        readonly HashSet<TransferJob> dismissed = new HashSet<TransferJob>();   // closed by the user: do not pop up again for these
        bool closingByCode;

        sealed class Row
        {
            public StackPanel Root = new StackPanel();
            public TextBlock Title = new TextBlock(), Status = new TextBlock();
            public ProgressBar Bar = new ProgressBar();
            public Button Pause, Cancel;
            public StackPanel Lanes = new StackPanel();
            public List<ProgressBar> LaneBars = new List<ProgressBar>();
            public List<TextBlock> LaneTexts = new List<TextBlock>();
        }

        public TransferWindow(MainWindow h) { host = h; }
        /// <summary>The open progress window, or null. Questions about a transfer are owned by it so they always sit in front.</summary>
        public Window Window { get { return win; } }

        public void Close()
        {
            if (win == null) return;
            closingByCode = true; try { win.Close(); } catch { } closingByCode = false;
            win = null; map.Clear();
        }

        public void Update()
        {
            List<TransferJob> all = Transfers.Snapshot();
            dismissed.RemoveWhere(delegate(TransferJob j) { return !all.Contains(j); });
            List<TransferJob> jobs = all.Where(delegate(TransferJob j)
            {
                return !dismissed.Contains(j) && !(j.Restored && j.PauseReq) && (j.Active || j.State == JobState.Failed || (j.State == JobState.Done && j.Errors > 0));
            }).ToList();
            if (jobs.Count == 0) { Close(); return; }
            if (win == null) Open();
            foreach (TransferJob gone in map.Keys.Where(delegate(TransferJob k) { return !jobs.Contains(k); }).ToList()) { rows.Children.Remove(map[gone].Root); map.Remove(gone); }
            double total = 0, done = 0; int active = 0;
            foreach (TransferJob j0 in jobs)
            {
                TransferJob j = j0;
                Row r;
                if (!map.TryGetValue(j, out r)) { r = Make(j); map[j] = r; rows.Children.Add(r.Root); }
                r.Title.Text = j.Title;
                string st = j.StatusText;
                if (j.Active) st = ((int)j.Percent) + "%   \u2022   " + st;
                if (j.Files > 1) st += "   \u2022   " + j.FilesDone.ToString("N0") + " of " + j.Files.ToString("N0") + " files";
                if (j.State == JobState.Running && !j.PauseReq && j.Current.Length > 0) st += "\n" + System.IO.Path.GetFileName(j.Current);
                r.Status.Text = st;
                r.Bar.Value = j.Percent; r.Bar.IsIndeterminate = j.Active && j.Total <= 0;
                // one thin bar per parallel lane
                string[] ln = j.LaneNames; int[] lf = j.LaneFiles;
                if (ln == null || lf == null || !j.Active) r.Lanes.Visibility = Visibility.Collapsed;
                else
                {
                    r.Lanes.Visibility = Visibility.Visible;
                    while (r.LaneBars.Count < ln.Length)
                    {
                        DockPanel lr = new DockPanel(); lr.Margin = new Thickness(0, 3, 0, 0);
                        ProgressBar lb = new ProgressBar(); lb.Maximum = 100; lb.Height = 4; lb.Width = 120; lb.VerticalAlignment = VerticalAlignment.Center; lb.Margin = new Thickness(0, 0, 8, 0);
                        TextBlock lt = new TextBlock(); lt.FontSize = 10.5; lt.TextTrimming = TextTrimming.CharacterEllipsis;
                        lt.SetResourceReference(TextBlock.ForegroundProperty, "TextDim");
                        DockPanel.SetDock(lb, Dock.Left); lr.Children.Add(lb); lr.Children.Add(lt);
                        r.LaneBars.Add(lb); r.LaneTexts.Add(lt); r.Lanes.Children.Add(lr);
                    }
                    for (int li = 0; li < r.LaneBars.Count; li++)
                    {
                        UIElement le = r.Lanes.Children[li];
                        if (li >= ln.Length || li >= lf.Length || ln[li] == null) { le.Visibility = Visibility.Collapsed; continue; }
                        le.Visibility = Visibility.Visible;
                        r.LaneBars[li].Value = li == 0 ? j.BigPct : Math.Min(100.0, lf[li] * 100.0 / j.LaneGoal);
                        r.LaneTexts[li].Text = (li == 0 ? "Large files  " : li + "  ") + "\u2022  " + lf[li].ToString("N0") + " done" + (ln[li].Length > 0 ? "  \u2022  " + ln[li] : "");
                    }
                }
                r.Pause.Visibility = j.Active ? Visibility.Visible : Visibility.Collapsed;
                r.Pause.Content = Ui.Glyph(j.PauseReq ? G.Play : G.Pause, 13);
                r.Cancel.ToolTip = j.Active ? "Cancel" : "Dismiss";
                if (j.Active) { active++; total += j.Total; done += j.Done; }
            }
            win.Title = active == 0 ? "Finished with errors" : (total > 0 ? ((int)Math.Min(100, done * 100.0 / total)) + "% complete" : "Preparing\u2026");
        }

        void Open()
        {
            win = Ui.Dialog(host, "Preparing\u2026", 480, 10);
            win.SizeToContent = SizeToContent.Height; win.ResizeMode = ResizeMode.NoResize; win.ShowActivated = false; win.MaxHeight = 460;
            rows = new StackPanel(); rows.Margin = new Thickness(18, 12, 14, 14);
            ScrollViewer sv = new ScrollViewer(); sv.VerticalScrollBarVisibility = ScrollBarVisibility.Auto; sv.Focusable = false; sv.Content = rows;
            win.Content = sv;
            win.Closed += delegate
            {
                if (closingByCode) return;
                // closed with X / Esc: transfers keep running (status bar shows them); stay out of the way until a new one starts
                foreach (TransferJob j in map.Keys) dismissed.Add(j);
                win = null; map.Clear();
            };
            win.Show();
        }

        Row Make(TransferJob j)
        {
            Row r = new Row();
            r.Root.Margin = new Thickness(0, 4, 0, 8);
            r.Title.TextTrimming = TextTrimming.CharacterEllipsis; r.Title.Margin = new Thickness(0, 0, 0, 6);
            DockPanel line = new DockPanel();
            StackPanel bp = new StackPanel(); bp.Orientation = Orientation.Horizontal; bp.Margin = new Thickness(8, 0, 0, 0);
            r.Pause = Ui.ToolBtn(G.Pause, null, "Pause / resume", delegate { Transfers.SetPaused(j, !j.PauseReq); });
            r.Cancel = Ui.ToolBtn(G.Close, null, "Cancel", delegate
            {
                if (j.Active) Transfers.Cancel(j);
                else { lock (Transfers.Jobs) Transfers.Jobs.Remove(j); Transfers.Version++; }
            });
            bp.Children.Add(r.Pause); bp.Children.Add(r.Cancel);
            DockPanel.SetDock(bp, Dock.Right); line.Children.Add(bp);
            r.Bar.Maximum = 100; r.Bar.Height = 8; r.Bar.VerticalAlignment = VerticalAlignment.Center;
            line.Children.Add(r.Bar);
            r.Status.FontSize = 11.5; r.Status.TextWrapping = TextWrapping.Wrap; r.Status.Margin = new Thickness(0, 5, 0, 0);
            r.Status.SetResourceReference(TextBlock.ForegroundProperty, "TextDim");
            r.Root.Children.Add(r.Title); r.Root.Children.Add(line); r.Root.Children.Add(r.Status);
            r.Lanes.Margin = new Thickness(0, 4, 0, 0); r.Lanes.Visibility = Visibility.Collapsed; r.Root.Children.Add(r.Lanes);
            return r;
        }
    }

    /// <summary>Inline command bar that runs PowerShell / CMD / Git Bash commands in the active pane's folder.</summary>
    sealed class TerminalPanel
    {
        public readonly Border Root = new Border();
        readonly MainWindow host;
        readonly TextBox output = new TextBox(), input = new TextBox();
        readonly TextBlock prompt = new TextBlock();
        readonly ComboBox shell = new ComboBox();
        readonly List<string> history = new List<string>();
        int histPos; string cwd = "";
        Process proc;

        public TerminalPanel(MainWindow h)
        {
            host = h;
            Root.Visibility = Visibility.Collapsed; Root.Height = 210; Root.BorderThickness = new Thickness(0, 1, 0, 0);
            Root.SetResourceReference(Border.BackgroundProperty, "Bg"); Root.SetResourceReference(Border.BorderBrushProperty, "Border");
            DockPanel dp = new DockPanel();

            DockPanel bar = new DockPanel(); bar.Margin = new Thickness(8, 4, 8, 6);
            shell.Items.Add("PowerShell"); shell.Items.Add("CMD"); shell.Items.Add("Git Bash");
            shell.SelectedItem = S.Get("term.shell", "PowerShell"); if (shell.SelectedIndex < 0) shell.SelectedIndex = 0;
            shell.Width = 118; shell.SelectionChanged += delegate { S.Set("term.shell", (string)shell.SelectedItem); };
            DockPanel.SetDock(shell, Dock.Left); bar.Children.Add(shell);
            StackPanel rb = new StackPanel(); rb.Orientation = Orientation.Horizontal;
            rb.Children.Add(Ui.ToolBtn(G.Stop, null, "Stop the running command", Kill));
            rb.Children.Add(Ui.ToolBtn(G.Delete, null, "Clear output", delegate { output.Clear(); }));
            rb.Children.Add(Ui.ToolBtn(G.OpenNew, null, "Open a full terminal window here", delegate { Shell.TerminalHere(cwd); }));
            rb.Children.Add(Ui.ToolBtn(G.Close, null, "Hide terminal", delegate { host.ShowTerminal(false); }));
            DockPanel.SetDock(rb, Dock.Right); bar.Children.Add(rb);
            prompt.VerticalAlignment = VerticalAlignment.Center; prompt.Margin = new Thickness(10, 0, 6, 0); prompt.FontFamily = Ui.Mono; prompt.MaxWidth = 360;
            prompt.TextTrimming = TextTrimming.CharacterEllipsis; prompt.SetResourceReference(TextBlock.ForegroundProperty, "Accent");
            DockPanel.SetDock(prompt, Dock.Left); bar.Children.Add(prompt);
            input.FontFamily = Ui.Mono; input.ToolTip = "Type a command and press Enter. \u201Ccd <folder>\u201D navigates the active pane.";
            input.PreviewKeyDown += OnKey;
            bar.Children.Add(input);
            DockPanel.SetDock(bar, Dock.Bottom); dp.Children.Add(bar);

            output.IsReadOnly = true; output.FontFamily = Ui.Mono; output.FontSize = 12; output.BorderThickness = new Thickness(0); output.Background = Brushes.Transparent;
            output.VerticalScrollBarVisibility = ScrollBarVisibility.Auto; output.HorizontalScrollBarVisibility = ScrollBarVisibility.Auto;
            output.VerticalContentAlignment = VerticalAlignment.Top; output.Padding = new Thickness(10, 6, 6, 2);
            output.Text = "HyperPane mini terminal \u2014 commands run in the active pane's folder.\n";
            dp.Children.Add(output);
            Root.Child = dp;
        }

        public void FocusInput() { input.Dispatcher.BeginInvoke(DispatcherPriority.Input, new Action(delegate { input.Focus(); })); }
        public void SetCwd(string dir)
        {
            cwd = PathUtil.IsVirtual(dir) ? Environment.GetFolderPath(Environment.SpecialFolder.UserProfile) : dir;
            prompt.Text = cwd + ">"; prompt.ToolTip = cwd;
        }

        void Append(string s)
        {
            if (output.Text.Length > 400000) output.Text = output.Text.Substring(200000);
            output.AppendText(s); output.ScrollToEnd();
        }

        void OnKey(object s, KeyEventArgs e)
        {
            if (e.Key == Key.Enter) { string c = input.Text.Trim(); input.Text = ""; if (c.Length > 0) Run(c); e.Handled = true; }
            else if (e.Key == Key.Up) { if (history.Count > 0) { histPos = Math.Max(0, histPos - 1); input.Text = history[histPos]; input.CaretIndex = input.Text.Length; } e.Handled = true; }
            else if (e.Key == Key.Down) { if (histPos < history.Count - 1) { histPos++; input.Text = history[histPos]; input.CaretIndex = input.Text.Length; } else { histPos = history.Count; input.Text = ""; } e.Handled = true; }
            else if (e.Key == Key.C && Keyboard.Modifiers == ModifierKeys.Control && input.SelectionLength == 0) { Kill(); e.Handled = true; }
            else if (e.Key == Key.Escape) { FilePane p = host.ActivePane; if (p != null) p.FocusList(); e.Handled = true; }
        }

        void Kill()
        {
            try { if (proc != null && !proc.HasExited) { proc.Kill(); Append("^C\n"); } } catch { }
        }

        void Run(string cmd)
        {
            history.Remove(cmd); history.Add(cmd); histPos = history.Count;
            Append("\n" + cwd + "> " + cmd + "\n");
            string lower = cmd.ToLowerInvariant();
            if (lower == "cls" || lower == "clear") { output.Clear(); return; }
            if (lower == "exit") { host.ShowTerminal(false); return; }
            if (lower == "cd.." || lower == "cd .." ) { FilePane p = host.ActivePane; if (p != null) p.GoUp(); return; }
            if (lower.StartsWith("cd ") || lower.StartsWith("cd\\") || lower.StartsWith("chdir "))
            {
                string arg = cmd.Substring(cmd.IndexOf(lower.StartsWith("cd\\") ? '\\' : ' ')).Trim().Trim('"');
                if (arg.StartsWith("/d ", StringComparison.OrdinalIgnoreCase)) arg = arg.Substring(3).Trim().Trim('"');
                try
                {
                    string target = System.IO.Path.GetFullPath(System.IO.Path.Combine(cwd, Environment.ExpandEnvironmentVariables(arg)));
                    if (Directory.Exists(target)) host.NavigateActive(target); else Append("The system cannot find the path specified.\n");
                }
                catch (Exception ex) { Append(ex.Message + "\n"); }
                return;
            }
            if (proc != null && !proc.HasExited) { Append("A command is still running. Stop it first (Ctrl+C).\n"); return; }
            try
            {
                string sh = (string)shell.SelectedItem;
                ProcessStartInfo psi;
                if (sh == "CMD") psi = new ProcessStartInfo("cmd.exe", "/d /c " + cmd);
                else if (sh == "Git Bash")
                {
                    string bash = new string[] { @"C:\Program Files\Git\bin\bash.exe", @"C:\Program Files (x86)\Git\bin\bash.exe" }.FirstOrDefault(File.Exists);
                    if (bash == null) { Append("Git Bash was not found in Program Files\\Git.\n"); return; }
                    psi = new ProcessStartInfo(bash, "-lc \"" + cmd.Replace("\\", "\\\\").Replace("\"", "\\\"") + "\"");
                }
                else psi = new ProcessStartInfo("powershell.exe", "-NoLogo -NoProfile -NonInteractive -Command " + cmd);
                psi.WorkingDirectory = Directory.Exists(cwd) ? cwd : Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
                psi.UseShellExecute = false; psi.CreateNoWindow = true; psi.RedirectStandardOutput = true; psi.RedirectStandardError = true; psi.RedirectStandardInput = true;
                try { psi.StandardOutputEncoding = Console.OutputEncoding; psi.StandardErrorEncoding = Console.OutputEncoding; } catch { }
                Process p = new Process(); p.StartInfo = psi; p.EnableRaisingEvents = true;
                DataReceivedEventHandler onData = delegate(object s, DataReceivedEventArgs e)
                {
                    if (e.Data == null) return;
                    string line = e.Data + "\n";
                    output.Dispatcher.BeginInvoke(new Action(delegate { Append(line); }));
                };
                p.OutputDataReceived += onData; p.ErrorDataReceived += onData;
                p.Exited += delegate { output.Dispatcher.BeginInvoke(DispatcherPriority.Background, new Action(delegate { FilePane ap = host.ActivePane; if (ap != null && !ap.Miller) ap.Refresh(); })); };
                p.Start();
                try { p.StandardInput.Close(); } catch { }
                p.BeginOutputReadLine(); p.BeginErrorReadLine();
                proc = p;
            }
            catch (Exception ex) { Append("Could not start the shell: " + ex.Message + "\n"); }
        }
    }
}
