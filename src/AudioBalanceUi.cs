// HyperPane - Designed by Nadhim Al.riyami
// Audio Balance window (import list with type and loudness, profile, export) and the one-step run.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace HyperPane
{
    static class AudioBalanceUi
    {
        public static bool Wanted(FileItem f) { return f.IsDir ? !f.IsDrive : AudioBalance.IsAudio(f.FullPath); }
        static string N1(double v) { return v.ToString("0.0", CultureInfo.InvariantCulture); }

        // ------------------------------------------------------------------ one step: saved profile, types from the names
        public static void Quick(MainWindow h, List<string> paths)
        {
            if (FF.Find() == null) { Ui.Info(h, "Balance audio", "FFmpeg was not found. Set its path in Settings (FFmpeg)."); return; }
            AbSettings s = AbSettings.Load();
            Lifesavers.RunScan(h, "Audio Balance", "Looking for audio files…", delegate(ScanState sc)
            {
                return AudioBalance.Collect(paths, s.Subfolder, delegate { return sc.Cancel; });
            }, delegate(object res)
            {
                List<string> files = (List<string>)res;
                if (files.Count == 0) { Ui.Info(h, "Balance audio", "No audio files found in the selection."); return; }
                RunItems(h, files.Select(delegate(string f) { AbItem it = new AbItem(f); it.Category = AudioBalance.Guess(f, 0); it.AutoCat = true; return it; }).ToList());
            });
        }

        static void RunItems(MainWindow h, List<AbItem> items)
        {
            string ff = FF.Find(); AbSettings s = AbSettings.Load();
            Lifesavers.RunScan(h, "Balancing audio  —  " + AudioBalance.Describe(s), "Writing balanced " + (s.ConvertToOgg ? "OGG" : "WAV") + " files into a “" + s.Subfolder + "” folder next to the originals. Originals are never changed. Cancel stops after the current files.", delegate(ScanState sc)
            {
                Func<bool> cancel = delegate { return sc.Cancel; };
                HashSet<string> claimed = new HashSet<string>();
                List<string> outs = items.Select(delegate(AbItem it) { return AudioBalance.OutputPathFor(it, s, claimed); }).ToList();
                ParallelOptions po = new ParallelOptions(); po.MaxDegreeOfParallelism = Math.Max(1, Environment.ProcessorCount / 2);
                try
                {
                    Parallel.For(0, items.Count, po, delegate(int i, ParallelLoopState st)
                    {
                        if (sc.Cancel) { st.Stop(); return; }
                        AbItem it = items[i]; sc.Dir = Path.GetFileName(it.Path);
                        try { AudioBalance.ProcessFile(ff, it, s, outs[i], cancel); }
                        catch (OperationCanceledException) { it.Error = "Cancelled"; }
                        catch (Exception ex) { it.Failed = true; it.Error = ex.Message; }
                        System.Threading.Interlocked.Increment(ref sc.Files);
                    });
                }
                catch (AggregateException) { }
                return items;
            }, delegate(object res)
            {
                List<RRow> rows = new List<RRow>(); int ok = 0;
                foreach (AbItem it in items)
                {
                    RRow r = new RRow();
                    if (it.OutputPath != null)
                    {
                        ok++; r.Path = it.OutputPath;
                        r.Left = Path.GetFileName(it.Path) + "  →  " + s.Subfolder + "\\" + Path.GetFileName(it.OutputPath) + "   [" + it.Category + "]";
                        string was = double.IsInfinity(it.Loudness) ? "silent" : N1(it.Loudness) + " LUFS";
                        r.Right = (it.PlannedGain >= 0 ? "+" : "") + N1(it.PlannedGain) + " dB  (was " + was + ")" + (it.Silent ? "  · silent file" : "");
                    }
                    else { r.Path = it.Path; r.Left = Path.GetFileName(it.Path); r.Right = it.Error ?? "not written"; }
                    rows.Add(r);
                }
                Lifesavers.Report(h, "Audio balanced", ok + " of " + items.Count + " file(s) written to the “" + s.Subfolder + "” folder next to the originals.  Profile: " + AudioBalance.Describe(s) + ", " + (s.ConvertToOgg ? "OGG" : "WAV") + (s.AutoBalance ? "" : ", manual gain") + ".  Originals were not touched.", rows, false);
            });
        }

        // ------------------------------------------------------------------ the window
        public static void Open(MainWindow h, List<string> paths)
        {
            string ff = FF.Find();
            if (ff == null) { Ui.Info(h, "Audio Balance", "FFmpeg was not found. Set its path in Settings (FFmpeg)."); return; }
            AbSettings s0 = AbSettings.Load();
            Lifesavers.RunScan(h, "Audio Balance", "Looking for audio files…", delegate(ScanState sc)
            {
                return AudioBalance.Collect(paths, s0.Subfolder, delegate { return sc.Cancel; });
            }, delegate(object res)
            {
                List<string> files = (List<string>)res;
                if (files.Count == 0) { Ui.Info(h, "Balance audio", "No audio files found in the selection."); return; }
                Window(h, files, ff);
            });
        }

        sealed class Row
        {
            public AbItem It; public ComboBox Type; public TextBlock Len, Lufs, Tp, Gain, Status; public string Why = ""; public bool Setting;
        }

        const double WType = 112, WLen = 58, WLufs = 74, WTp = 74, WGain = 70, WStat = 96;

        static Grid Cols()
        {
            Grid g = new Grid();
            g.ColumnDefinitions.Add(new ColumnDefinition());
            foreach (double w in new double[] { WType, WLen, WLufs, WTp, WGain, WStat }) g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(w) });
            return g;
        }

        static void Window(MainWindow h, List<string> files, string ff)
        {
            Window d = Ui.Dialog(h, "Audio Balance", 1240, 760); d.MinWidth = 980; d.MinHeight = 600;
            DockPanel root = new DockPanel(); root.Margin = new Thickness(18, 14, 18, 14);
            bool closed = false; volatileCancel cancel = new volatileCancel();

            // ---- header: the profile in one line, always visible
            StackPanel head = new StackPanel(); DockPanel.SetDock(head, Dock.Top);
            TextBlock title = new TextBlock { Text = "Audio Balance", FontSize = 18, FontWeight = FontWeights.SemiBold }; head.Children.Add(title);
            TextBlock profile = new TextBlock { FontSize = 13, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 4, 0, 2), TextWrapping = TextWrapping.Wrap };
            profile.SetResourceReference(TextBlock.ForegroundProperty, "Accent"); head.Children.Add(profile);
            TextBlock how = Ui.Label("Type is worked out from words in the file and folder names (vo, dialogue = Speech; music, bgm = BGM; amb, wind = Ambience; foley, step = Foley; 60 s or longer = BGM; everything else = SFX). Hover a type to see why. Change any row that is wrong.", true);
            how.TextWrapping = TextWrapping.Wrap; how.FontSize = 11; how.Margin = new Thickness(0, 0, 0, 10); head.Children.Add(how); root.Children.Add(head);

            // ---- bottom bar
            Grid bar = new Grid(); DockPanel.SetDock(bar, Dock.Bottom); bar.Margin = new Thickness(0, 12, 0, 0);
            bar.ColumnDefinitions.Add(new ColumnDefinition()); bar.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            TextBlock outInfo = Ui.Label("", true); outInfo.VerticalAlignment = VerticalAlignment.Center; outInfo.TextTrimming = TextTrimming.CharacterEllipsis; bar.Children.Add(outInfo);
            StackPanel bp = new StackPanel { Orientation = Orientation.Horizontal }; Grid.SetColumn(bp, 1);
            Button go = new Button { MinWidth = 210, Padding = new Thickness(14, 6, 14, 6), Style = Ui.St("AccentBtn"), IsDefault = true };
            Button cancelBtn = new Button { Content = "Close", MinWidth = 84, Margin = new Thickness(8, 0, 0, 0) }; cancelBtn.Click += delegate { d.Close(); };
            bp.Children.Add(go); bp.Children.Add(cancelBtn); bar.Children.Add(bp); root.Children.Add(bar);

            Grid mid = new Grid(); mid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(0.62, GridUnitType.Star) }); mid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(0.38, GridUnitType.Star) });
            root.Children.Add(mid);

            // ---- left: import list
            DockPanel left = new DockPanel(); left.Margin = new Thickness(0, 0, 14, 0);
            DockPanel lt = new DockPanel(); DockPanel.SetDock(lt, Dock.Top); lt.Margin = new Thickness(0, 0, 0, 6);
            TextBlock count = new TextBlock { FontSize = 15, FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center }; lt.Children.Add(count);
            StackPanel setAll = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
            setAll.Children.Add(new TextBlock { Text = "Set all to  ", VerticalAlignment = VerticalAlignment.Center, Opacity = 0.7 });
            ComboBox allType = new ComboBox { Width = 130 }; allType.Items.Add("(keep as guessed)"); foreach (ACat c in Enum.GetValues(typeof(ACat))) allType.Items.Add(c.ToString()); allType.SelectedIndex = 0;
            setAll.Children.Add(allType); DockPanel.SetDock(setAll, Dock.Right); lt.Children.Insert(0, setAll); left.Children.Add(lt);
            Grid hdr = Cols(); hdr.Margin = new Thickness(8, 0, 8, 4); DockPanel.SetDock(hdr, Dock.Top);
            string[] hn = { "FILE", "TYPE", "LENGTH", "LUFS", "PEAK dBTP", "GAIN dB", "STATUS" };
            for (int i = 0; i < hn.Length; i++) { TextBlock t = Ui.Label(hn[i], true); t.FontSize = 10.5; if (i > 1 && i < 6) t.TextAlignment = TextAlignment.Right; Grid.SetColumn(t, i); hdr.Children.Add(t); }
            left.Children.Add(hdr);
            ListBox lb = new ListBox(); lb.HorizontalContentAlignment = HorizontalAlignment.Stretch; left.Children.Add(lb);
            mid.Children.Add(left);

            List<Row> rows = new List<Row>();
            Action refreshRows = null, refreshHead = null;
            int shown = Math.Min(files.Count, 1500);
            for (int i = 0; i < files.Count; i++)
            {
                AbItem it = new AbItem(files[i]); string why; it.Category = AudioBalance.GuessWhy(files[i], 0, out why); it.AutoCat = true;
                Row r = new Row(); r.It = it; r.Why = why;
                Grid g = Cols(); g.Margin = new Thickness(0, 1, 0, 1);
                TextBlock nm = new TextBlock { Text = Path.GetFileName(files[i]), TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center, ToolTip = files[i] }; g.Children.Add(nm);
                ComboBox cb = new ComboBox { Margin = new Thickness(0, 0, 6, 0) }; Grid.SetColumn(cb, 1);
                foreach (ACat c in Enum.GetValues(typeof(ACat))) cb.Items.Add(c.ToString());
                cb.SelectedItem = it.Category.ToString(); cb.ToolTip = "Guessed: " + why; r.Type = cb;
                cb.SelectionChanged += delegate
                {
                    if (r.Setting) return; ACat nc; if (!Enum.TryParse<ACat>(cb.SelectedItem as string, out nc)) return;
                    it.Category = nc; it.AutoCat = false; cb.ToolTip = "Set by you"; refreshRows(); refreshHead();
                };
                g.Children.Add(cb);
                Func<int, bool, TextBlock> cell = delegate(int col, bool right) { TextBlock t = new TextBlock { VerticalAlignment = VerticalAlignment.Center, TextAlignment = right ? TextAlignment.Right : TextAlignment.Left, Opacity = 0.9 }; Grid.SetColumn(t, col); g.Children.Add(t); return t; };
                r.Len = cell(2, true); r.Lufs = cell(3, true); r.Tp = cell(4, true); r.Gain = cell(5, true); r.Status = cell(6, false); r.Status.Margin = new Thickness(10, 0, 0, 0); r.Status.Text = "Analyzing…";
                rows.Add(r);
                if (i < shown) lb.Items.Add(g);
            }
            if (files.Count > shown) lb.Items.Add(Ui.Label("… and " + (files.Count - shown) + " more are included automatically", true));
            allType.SelectionChanged += delegate
            {
                if (allType.SelectedIndex <= 0) return; ACat nc; if (!Enum.TryParse<ACat>(allType.SelectedItem as string, out nc)) return;
                foreach (Row r in rows) { r.Setting = true; r.It.Category = nc; r.It.AutoCat = false; r.Type.SelectedItem = nc.ToString(); r.Type.ToolTip = "Set by you"; r.Setting = false; }
                refreshRows(); refreshHead();
            };

            // ---- right: profile
            ScrollViewer sv = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto }; Grid.SetColumn(sv, 1);
            Border box = new Border(); box.CornerRadius = new CornerRadius(6); box.SetResourceReference(Border.BackgroundProperty, "Panel");
            StackPanel rp = new StackPanel { Margin = new Thickness(16, 12, 16, 14) }; box.Child = rp; sv.Content = box; mid.Children.Add(sv);
            Func<string, TextBlock> sh = delegate(string t) { TextBlock x = Ui.Label(t, true); x.FontSize = 11; x.Margin = new Thickness(0, 12, 0, 4); return x; };
            AbSettings cur = AbSettings.Load();
            TextBlock platInfo = Ui.Label("", true), styleInfo = Ui.Label("", true); platInfo.TextWrapping = TextWrapping.Wrap; styleInfo.TextWrapping = TextWrapping.Wrap; platInfo.FontSize = 11; styleInfo.FontSize = 11; platInfo.Margin = new Thickness(0, 4, 0, 0); styleInfo.Margin = new Thickness(0, 4, 0, 0);
            List<TextBlock> targetLbls = new List<TextBlock>(); List<TextBox> offBoxes = new List<TextBox>();

            rp.Children.Add(sh("TARGET PLATFORM"));
            ComboBox cp = new ComboBox(); foreach (AbPlatform p in AudioBalance.Platforms) cp.Items.Add(p.Name); cp.SelectedItem = cur.Platform.Name; rp.Children.Add(cp); rp.Children.Add(platInfo);
            rp.Children.Add(sh("GAME STYLE"));
            ComboBox cs = new ComboBox(); foreach (AbStyle p in AudioBalance.Styles) cs.Items.Add(p.Name); cs.SelectedItem = cur.Style.Name; rp.Children.Add(cs); rp.Children.Add(styleInfo);
            CheckBox auto = new CheckBox { Content = "Balance every file to its target loudness", IsChecked = cur.AutoBalance, Margin = new Thickness(0, 12, 0, 0), ToolTip = "Off = the adjustments below are applied as plain dB gain" };
            rp.Children.Add(auto);
            rp.Children.Add(sh("TARGET AND ADJUST PER TYPE  (dB on top of the target)"));
            string[] names = { "SFX", "BGM", "Speech", "Ambience", "Foley" };
            for (int i = 0; i < 5; i++)
            {
                int idx = i; Grid g = new Grid(); g.Margin = new Thickness(0, 2, 0, 2);
                g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(80) }); g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto }); g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(58) }); g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto }); g.ColumnDefinitions.Add(new ColumnDefinition());
                g.Children.Add(new TextBlock { Text = names[i], VerticalAlignment = VerticalAlignment.Center });
                Button minus = Stepper("\u2212"); Grid.SetColumn(minus, 1);
                TextBox tb = new TextBox { Text = N1(cur.Off[i]), TextAlignment = TextAlignment.Center, Margin = new Thickness(4, 0, 4, 0), VerticalContentAlignment = VerticalAlignment.Center }; Grid.SetColumn(tb, 2);
                Button plus = Stepper("+"); Grid.SetColumn(plus, 3);
                TextBlock tl = Ui.Label("", true); tl.Margin = new Thickness(10, 0, 0, 0); tl.VerticalAlignment = VerticalAlignment.Center; Grid.SetColumn(tl, 4);
                targetLbls.Add(tl); offBoxes.Add(tb);
                Action<double> setv = delegate(double v) { v = Math.Max(-24, Math.Min(24, Math.Round(v, 1))); tb.Text = N1(v); AbSettings.SetD(AbSettings.OffKeys[idx], v); refreshHead(); refreshRows(); };
                minus.Click += delegate { double v; double.TryParse(tb.Text, NumberStyles.Float, CultureInfo.InvariantCulture, out v); setv(v - 0.5); };
                plus.Click += delegate { double v; double.TryParse(tb.Text, NumberStyles.Float, CultureInfo.InvariantCulture, out v); setv(v + 0.5); };
                tb.LostFocus += delegate { double v; if (double.TryParse(tb.Text.Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out v)) setv(v); else setv(0); };
                g.Children.Add(minus); g.Children.Add(tb); g.Children.Add(plus); g.Children.Add(tl); rp.Children.Add(g);
            }
            Button reset = new Button { Content = "Reset adjustments", Padding = new Thickness(10, 3, 10, 3), HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 6, 0, 0) };
            reset.Click += delegate { for (int i = 0; i < 5; i++) { AbSettings.SetD(AbSettings.OffKeys[i], 0); offBoxes[i].Text = "0.0"; } refreshHead(); refreshRows(); };
            rp.Children.Add(reset);
            rp.Children.Add(sh("OUTPUT FORMAT"));
            ComboBox cf = new ComboBox(); cf.Items.Add("OGG Vorbis  —  small, what most game engines use"); cf.Items.Add("WAV 24-bit  —  full quality, large files"); cf.SelectedIndex = cur.ConvertToOgg ? 0 : 1; rp.Children.Add(cf);
            StackPanel fr = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 8, 0, 6) };
            fr.Children.Add(new TextBlock { Text = "Folder  ", VerticalAlignment = VerticalAlignment.Center, Opacity = 0.7 }); TextBox sub = new TextBox { Text = cur.Subfolder, Width = 140 }; fr.Children.Add(sub);
            fr.Children.Add(new TextBlock { Text = "   next to each original", VerticalAlignment = VerticalAlignment.Center, Opacity = 0.7 }); rp.Children.Add(fr);
            CheckBox smono = new CheckBox { Content = "Speech as mono (smaller files)", IsChecked = cur.SpeechMono, Margin = new Thickness(0, 2, 0, 2) };
            CheckBox strip = new CheckBox { Content = "Remove tags and metadata from the new files", IsChecked = cur.StripMetadata, Margin = new Thickness(0, 2, 0, 2) };
            rp.Children.Add(smono); rp.Children.Add(strip);
            Button more = new Button { Content = "More options: quality, trim, fade…", Padding = new Thickness(10, 3, 10, 3), HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 10, 0, 0) };
            more.Click += delegate { h.OpenSettings("Audio Balance"); refreshHead(); refreshRows(); };
            rp.Children.Add(more);

            // ---- live updates
            refreshHead = delegate
            {
                AbSettings s = AbSettings.Load();
                profile.Text = "Profile: " + s.Platform.Name + "  ·  " + s.Style.Name + "  ·  " + (s.ConvertToOgg ? "OGG Vorbis" : "WAV 24-bit") + "  →  folder “" + s.Subfolder + "”";
                platInfo.Text = s.Platform.Devices + "  ·  speech at " + s.Platform.Anchor.ToString("0.#", CultureInfo.InvariantCulture) + " LUFS" + (s.Platform.Compress ? "  ·  gentle compression" : "") + (s.Platform.Estimate ? "  ·  estimate" : "") + "\n" + s.Platform.Source;
                styleInfo.Text = s.Style.Note;
                for (int i = 0; i < 5; i++) targetLbls[i].Text = s.AutoBalance ? "→ " + N1(s.Target((ACat)i)) + " LUFS" : "plain gain";
                int[] n = new int[5]; foreach (Row r in rows) n[(int)r.It.Category]++;
                outInfo.Text = "Types:  " + string.Join("   ", Enumerable.Range(0, 5).Where(delegate(int i) { return n[i] > 0; }).Select(delegate(int i) { return names[i] + " " + n[i]; }).ToArray());
                count.Text = "Files  (" + files.Count + ")";
                go.Content = "Balance & Export  " + files.Count + " file" + (files.Count == 1 ? "" : "s");
            };
            refreshRows = delegate
            {
                AbSettings s = AbSettings.Load();
                foreach (Row r in rows)
                {
                    AbItem it = r.It; if (!it.Analyzed) continue;
                    if (it.Failed) { r.Status.Text = "Error"; r.Status.ToolTip = it.Error; continue; }
                    r.Len.Text = Fmt.Duration(TimeSpan.FromSeconds(Math.Max(0, it.Duration)));
                    bool comp = s.Platform.Compress;
                    if (comp && !it.CompDone) { r.Status.Text = "Measuring…"; continue; }
                    double l = it.LoudnessFor(comp);
                    r.Lufs.Text = it.Silent || double.IsInfinity(l) ? "silent" : N1(l) + (it.Method == "M" ? " M" : "");
                    r.Tp.Text = double.IsInfinity(it.PeakFor(comp)) ? "—" : N1(it.PeakFor(comp));
                    AbPlan p = AudioBalance.Plan(it, s);
                    r.Gain.Text = (p.GainDb >= 0 ? "+" : "") + N1(p.GainDb);
                    r.Status.Text = it.Silent ? "Silent" : p.UseLimiter ? "Limiter" : "OK";
                    r.Status.ToolTip = it.Silent ? "No sound found; the file is copied with the type level only" : p.UseLimiter ? "The loudest peaks are limited to stay under the ceiling" : "Reaches its target without limiting";
                }
            };
            cp.SelectionChanged += delegate
            {
                S.Set("ab.platform", cp.SelectedItem as string); refreshHead(); refreshRows();
                AbSettings s = AbSettings.Load();
                if (s.Platform.Compress) System.Threading.ThreadPool.QueueUserWorkItem(delegate
                {
                    foreach (Row r in rows.ToArray())
                    {
                        if (closed || cancel.Value) return; if (!r.It.Analyzed || r.It.CompDone) continue;
                        try { AudioBalance.AnalyzeComp(ff, r.It, delegate { return closed || cancel.Value; }); } catch { }
                        d.Dispatcher.BeginInvoke(new Action(delegate { if (!closed) refreshRows(); }));
                    }
                });
            };
            cs.SelectionChanged += delegate { S.Set("ab.style", cs.SelectedItem as string); refreshHead(); refreshRows(); };
            auto.Click += delegate { S.Set("ab.auto", auto.IsChecked == true); refreshHead(); refreshRows(); };
            cf.SelectionChanged += delegate { S.Set("ab.format", cf.SelectedIndex == 1 ? "WAV 24-bit" : "OGG Vorbis"); refreshHead(); };
            sub.LostFocus += delegate { string t = sub.Text.Trim(); foreach (char c in Path.GetInvalidFileNameChars()) t = t.Replace(c.ToString(), ""); if (t.Length == 0) t = "balanced"; sub.Text = t; S.Set("ab.sub", t); refreshHead(); };
            smono.Click += delegate { S.Set("ab.mono.speech", smono.IsChecked == true); };
            strip.Click += delegate { S.Set("ab.strip", strip.IsChecked == true); };
            go.Click += delegate
            {
                string t = sub.Text.Trim(); if (t.Length > 0) S.Set("ab.sub", t);
                cancel.Value = true; d.Close(); RunItems(h, rows.Select(delegate(Row r) { return r.It; }).ToList());
            };
            d.Closed += delegate { closed = true; cancel.Value = true; };

            // ---- measure every file in the background; rows fill in as results arrive
            System.Threading.ThreadPool.QueueUserWorkItem(delegate
            {
                Func<bool> stop = delegate { return closed || cancel.Value; };
                ParallelOptions po = new ParallelOptions(); po.MaxDegreeOfParallelism = Math.Max(1, Environment.ProcessorCount / 2);
                try
                {
                    Parallel.For(0, rows.Count, po, delegate(int i, ParallelLoopState st)
                    {
                        if (stop()) { st.Stop(); return; }
                        Row r = rows[i];
                        try
                        {
                            AudioBalance.AnalyzePlain(ff, r.It, stop);
                            if (AudioBalance.AbNeedsComp()) AudioBalance.AnalyzeComp(ff, r.It, stop);
                        }
                        catch (OperationCanceledException) { return; }
                        catch (Exception ex) { r.It.Failed = true; r.It.Error = ex.Message; r.It.Analyzed = true; }
                        d.Dispatcher.BeginInvoke(new Action(delegate
                        {
                            if (closed) return;
                            if (r.It.AutoCat && !r.It.Failed) { string why; ACat c = AudioBalance.GuessWhy(r.It.Path, r.It.Duration, out why); if (c != r.It.Category) { r.Setting = true; r.It.Category = c; r.Type.SelectedItem = c.ToString(); r.Setting = false; } r.Type.ToolTip = "Guessed: " + why; }
                            refreshRows(); refreshHead();
                        }));
                    });
                }
                catch (AggregateException) { }
            });
            d.Content = root; refreshHead(); d.ShowDialog();
        }

        static Button Stepper(string sign)
        {
            Button x = new Button(); x.Width = 30; x.Height = 26; x.Padding = new Thickness(0); x.Style = Ui.St("ToolBtn");
            TextBlock t = new TextBlock { Text = sign, FontSize = 17, FontWeight = FontWeights.SemiBold, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
            t.SetResourceReference(TextBlock.ForegroundProperty, "Text"); x.Content = t; return x;
        }

        sealed class volatileCancel { public volatile bool Value; }
    }
}
