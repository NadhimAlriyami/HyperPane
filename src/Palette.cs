// HyperPane - Designed by Nadhim Al.riyami
// Command palette (Ctrl+K / Ctrl+P): type a few letters to jump to an open tab, a workspace, a favorite,
// a recent folder, or to run any command, without touching the mouse.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace HyperPane
{
    static class Palette
    {
        sealed class Entry
        {
            public string Title = "", Kind = "", Detail = "";
            public Action Run;
            public int Score;
        }

        static bool isOpen;

        public static void Show(MainWindow host)
        {
            if (isOpen) return;
            List<Entry> all = Collect(host);

            Window w = Ui.Dialog(host, "Command palette", 760, 470);
            w.WindowStyle = WindowStyle.None; w.ResizeMode = ResizeMode.NoResize;
            bool closing = false;

            DockPanel root = new DockPanel(); root.Margin = new Thickness(12);
            TextBox box = new TextBox(); box.FontSize = 16; box.Padding = new Thickness(8, 7, 8, 7); box.Margin = new Thickness(0, 0, 0, 8);
            box.ToolTip = "Type part of a tab, workspace, folder or command name. Up / Down to choose, Enter to go, Esc to close.";
            DockPanel.SetDock(box, Dock.Top); root.Children.Add(box);
            TextBlock hint = Ui.Label("↑ ↓  choose      Enter  go      Esc  close", true); hint.FontSize = 11; hint.Margin = new Thickness(4, 8, 0, 0); hint.Opacity = 0.75;
            DockPanel.SetDock(hint, Dock.Bottom); root.Children.Add(hint);
            ListBox list = new ListBox(); list.BorderThickness = new Thickness(0); list.Background = Brushes.Transparent; list.Focusable = false;
            ScrollViewer.SetHorizontalScrollBarVisibility(list, ScrollBarVisibility.Disabled);
            root.Children.Add(list);
            w.Content = root;

            Action<Entry> go = delegate(Entry e)
            {
                if (e == null || e.Run == null) return;
                closing = true; w.Close();
                Action run = e.Run;
                host.Dispatcher.BeginInvoke(new Action(delegate { try { run(); } catch (Exception ex) { Log.Error("palette", ex); } }));
            };

            Action fill = delegate
            {
                string q = box.Text.Trim().ToLowerInvariant();
                foreach (Entry e in all) e.Score = Score(e, q);
                List<Entry> hits = all.Where(delegate(Entry e) { return e.Score > 0; }).OrderByDescending(delegate(Entry e) { return e.Score; }).Take(60).ToList();
                list.Items.Clear();
                foreach (Entry e0 in hits)
                {
                    Entry e = e0;
                    ListBoxItem li = new ListBoxItem(); li.Tag = e; li.Padding = new Thickness(8, 5, 8, 5);
                    DockPanel dp = new DockPanel();
                    TextBlock kind = Ui.Label(e.Kind, true); kind.FontSize = 11; kind.Margin = new Thickness(12, 0, 0, 0);
                    DockPanel.SetDock(kind, Dock.Right); dp.Children.Add(kind);
                    TextBlock title = new TextBlock(); title.Text = e.Title; title.TextTrimming = TextTrimming.CharacterEllipsis;
                    DockPanel.SetDock(title, Dock.Left); dp.Children.Add(title);
                    TextBlock detail = Ui.Label(e.Detail, true); detail.FontSize = 11.5; detail.Margin = new Thickness(12, 0, 0, 0); detail.TextTrimming = TextTrimming.CharacterEllipsis; detail.Opacity = 0.8;
                    dp.Children.Add(detail);
                    li.Content = dp;
                    li.PreviewMouseLeftButtonUp += delegate { go(e); };
                    list.Items.Add(li);
                }
                if (list.Items.Count > 0) list.SelectedIndex = 0;
            };

            box.TextChanged += delegate { fill(); };
            w.PreviewKeyDown += delegate(object s, KeyEventArgs e)
            {
                int n = list.Items.Count;
                if (e.Key == Key.Down || e.Key == Key.Up || e.Key == Key.PageDown || e.Key == Key.PageUp)
                {
                    if (n > 0)
                    {
                        int step = e.Key == Key.Down ? 1 : e.Key == Key.Up ? -1 : e.Key == Key.PageDown ? 8 : -8;
                        int i = Math.Max(0, Math.Min(n - 1, list.SelectedIndex + step));
                        list.SelectedIndex = i; list.ScrollIntoView(list.Items[i]);
                    }
                    e.Handled = true;
                }
                else if (e.Key == Key.Enter)
                {
                    ListBoxItem li = list.SelectedItem as ListBoxItem;
                    e.Handled = true;
                    if (li != null) go(li.Tag as Entry);
                }
            };
            w.Deactivated += delegate { if (!closing) { closing = true; try { w.Close(); } catch { } } };
            w.Closed += delegate { isOpen = false; };
            w.Loaded += delegate { box.Focus(); };

            isOpen = true;
            fill();
            w.Show();
        }

        static List<Entry> Collect(MainWindow host)
        {
            List<Entry> all = new List<Entry>();
            try
            {
                foreach (TabView t0 in host.Tabs)
                {
                    TabView t = t0; Entry e = new Entry();
                    e.Title = t.Title; e.Kind = "Tab"; e.Detail = t.Active != null ? t.Active.Path : "";
                    e.Run = delegate { host.SelectTab(t); };
                    all.Add(e);
                }
            }
            catch { }
            try
            {
                foreach (string n0 in MainWindow.WorkspaceNames())
                {
                    string n = n0; Entry e = new Entry();
                    e.Title = n; e.Kind = "Workspace"; e.Run = delegate { host.LoadWorkspace(n); };
                    all.Add(e);
                }
            }
            catch { }
            HashSet<string> seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            try
            {
                foreach (object[] r in Db.Query("SELECT path, label FROM favorites ORDER BY sort"))
                {
                    string p = (string)r[0]; Entry e = new Entry();
                    e.Title = (string)r[1]; e.Kind = "Favorite"; e.Detail = p; e.Run = delegate { Go(host, p); };
                    all.Add(e); seen.Add(p);
                }
            }
            catch { }
            try
            {
                foreach (object[] r in Db.Query("SELECT path FROM history ORDER BY visited_at DESC LIMIT 60"))
                {
                    string p = (string)r[0];
                    if (PathUtil.IsVirtual(p) || !seen.Add(p)) continue;
                    Entry e = new Entry();
                    e.Title = PathUtil.NameOf(p); e.Kind = "Recent"; e.Detail = p; e.Run = delegate { Go(host, p); };
                    all.Add(e);
                }
            }
            catch { }
            foreach (Cmd c0 in Keymap.All)
            {
                Cmd c = c0;
                if (c.Id.StartsWith("app.palette") || c.Run == null) continue;
                Entry e = new Entry();
                e.Title = c.Title; e.Kind = string.IsNullOrEmpty(c.Gesture) ? c.Group : c.Group + "   " + c.Gesture; e.Run = c.Run;
                all.Add(e);
            }
            return all;
        }

        /// <summary>A pinned file or app opens; a folder is shown in the active pane.</summary>
        static void Go(MainWindow host, string path)
        {
            if (File.Exists(path)) Shell.Open(path); else host.NavigateActive(path);
        }

        /// <summary>0 = no match. A straight substring beats scattered letters; a match at the start of a word beats one in the middle.</summary>
        static int Score(Entry e, string q)
        {
            if (q.Length == 0) return e.Kind == "Tab" ? 5 : e.Kind == "Workspace" ? 4 : e.Kind == "Favorite" ? 3 : e.Kind == "Recent" ? 2 : 1;
            int best = Match(e.Title.ToLowerInvariant(), q);
            int d = Match(e.Detail.ToLowerInvariant(), q) / 3;
            return Math.Max(best, d);
        }
        static int Match(string t, string q)
        {
            if (t.Length == 0) return 0;
            int idx = t.IndexOf(q, StringComparison.Ordinal);
            if (idx >= 0) return 1000 + (idx == 0 || !char.IsLetterOrDigit(t[idx - 1]) ? 300 : 0) - Math.Min(200, idx * 3) - Math.Min(150, (t.Length - q.Length) / 2);
            int ti = 0, score = 0, last = -2;
            foreach (char ch in q)
            {
                if (ch == ' ') continue;
                int f = t.IndexOf(ch, ti);
                if (f < 0) return 0;
                score += f == last + 1 ? 14 : 4;
                if (f == 0 || !char.IsLetterOrDigit(t[f - 1])) score += 10;
                last = f; ti = f + 1;
            }
            return Math.Max(1, score - t.Length / 6);
        }
    }
}
