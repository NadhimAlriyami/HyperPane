// HyperPane - Designed by Nadhim Al.riyami
// Advanced batch renamer: stackable functions (free format, find & replace with wildcards, add / remove / move at position,
// counter, casing, spaces, zero padding), <tags>, presets, live preview and undo.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace HyperPane
{
    /// <summary>All rename settings. Public fields are saved to / loaded from presets by reflection.</summary>
    sealed class RenameSpec
    {
        public bool ProcName = true, ProcExt = false;

        public bool FormatOn; public string Format = "<Name>";

        public bool ReplaceOn; public string Find = "", Repl = ""; public bool UseRegex, CaseSens, Swap; public int Skip, Count;

        public bool RemoveOn; public int RemCount = 1, RemPos; public bool RemFromEnd;

        public bool AddOn; public string AddText = ""; public int AddPos; public bool AddFromEnd, AddOverwrite;

        public bool MoveOn; public int MoveCount = 1, MoveFrom, MoveTo; public bool MoveFromEnd;

        public bool CounterOn; public string CounterWhere = "First", CounterSep = " - "; public bool CounterReplaceName; public string CounterNewName = "";
        public int CStart = 1, CStep = 1, CPad = 3; public bool CPadAuto = true, CResetFolder;

        public bool CaseOn; public string CaseName = "Title Case", CaseExt = "lower case"; public bool KeepUpper = true;

        public bool SpaceOn; public bool TrimLead = true, TrimTrail = true, Shrink = true, UnderscoreToSpace, SpaceToUnderscore;

        public bool PadOn; public int PadDigits = 3;

        // rename from a CSV list: one column holds the current name, another the new one
        public bool CsvOn; public string CsvFile = "", CsvSep = "Comma"; public int CsvFrom = 1, CsvTo = 2; public bool CsvCase;
        // filename editor: one new name per line, in list order
        public bool EditOn; public string EditText = "";

        public Dictionary<string, object> ToDict()
        {
            Dictionary<string, object> d = new Dictionary<string, object>();
            foreach (FieldInfo f in typeof(RenameSpec).GetFields(BindingFlags.Public | BindingFlags.Instance)) d[f.Name] = f.GetValue(this);
            return d;
        }
        public static RenameSpec FromDict(Dictionary<string, object> d)
        {
            RenameSpec s = new RenameSpec();
            if (d == null) return s;
            foreach (FieldInfo f in typeof(RenameSpec).GetFields(BindingFlags.Public | BindingFlags.Instance))
            {
                object v; if (!d.TryGetValue(f.Name, out v) || v == null) continue;
                try
                {
                    if (f.FieldType == typeof(bool)) f.SetValue(s, v is bool ? (bool)v : false);
                    else if (f.FieldType == typeof(int)) f.SetValue(s, Convert.ToInt32(v, CultureInfo.InvariantCulture));
                    else f.SetValue(s, Convert.ToString(v, CultureInfo.InvariantCulture));
                }
                catch { }
            }
            return s;
        }
        public bool AnyOn { get { return FormatOn || ReplaceOn || RemoveOn || AddOn || MoveOn || CounterOn || CaseOn || SpaceOn || PadOn; } }
    }

    static class Renamer
    {
        static readonly string[] SmallWords = { "a", "an", "and", "as", "at", "but", "by", "for", "in", "nor", "of", "on", "or", "the", "to", "vs", "via" };
        static readonly Random rnd = new Random();

        public sealed class Ctx
        {
            public string[] EditLines; public Dictionary<string, string> Csv;   // read once per preview
            public int Total; public DateTime Now = DateTime.Now; public string Clipboard = "";
            public Dictionary<string, int> PerFolder = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            public int Pad;
        }

        public static Ctx NewCtx(RenameSpec s, int total)
        {
            Ctx c = new Ctx(); c.Total = total;
            long last = (long)s.CStart + (long)s.CStep * Math.Max(0, total - 1);
            c.Pad = s.CPadAuto ? Math.Max(Math.Abs(last).ToString().Length, Math.Abs((long)s.CStart).ToString().Length) : Math.Max(0, s.CPad);
            try { if (System.Windows.Clipboard.ContainsText()) c.Clipboard = System.Windows.Clipboard.GetText().Trim(); } catch { }
            return c;
        }

        static string CounterText(RenameSpec s, Ctx c, FileItem f, int index)
        {
            int k = index;
            if (s.CResetFolder)
            {
                string dir = Path.GetDirectoryName(f.FullPath) ?? "";
                // index within its own folder, in list order
                if (!c.PerFolder.TryGetValue("#" + dir + "#" + f.FullPath, out k))
                {
                    c.PerFolder.TryGetValue("@" + dir, out k);
                    c.PerFolder["#" + dir + "#" + f.FullPath] = k;
                    c.PerFolder["@" + dir] = k + 1;
                }
            }
            long v = (long)s.CStart + (long)s.CStep * k;
            string t = Math.Abs(v).ToString(CultureInfo.InvariantCulture);
            if (c.Pad > 0) t = t.PadLeft(c.Pad, '0');
            return v < 0 ? "-" + t : t;
        }

        static string SafeDate(DateTime d, string fmt)
        {
            try { return d.ToString(fmt, CultureInfo.InvariantCulture).Replace(':', '-').Replace('/', '-'); } catch { return ""; }
        }

        /// <summary>Replaces &lt;Tags&gt; with values for this file. Unknown tags are left as typed (and then show up as an invalid name).</summary>
        public static string Tags(string text, RenameSpec s, Ctx c, FileItem f, int index)
        {
            if (string.IsNullOrEmpty(text) || text.IndexOf('<') < 0) return text ?? "";
            string stem = f.IsDir ? f.Name : Path.GetFileNameWithoutExtension(f.Name);
            string ext = f.IsDir ? "" : Path.GetExtension(f.Name).TrimStart('.');
            return Regex.Replace(text, @"<([^<>]+)>", delegate(Match m)
            {
                string raw = m.Groups[1].Value, t = raw.ToLowerInvariant();
                string arg = ""; int dash = t.IndexOf('-');
                if (dash > 0) { arg = raw.Substring(dash + 1); t = t.Substring(0, dash); }
                int a1 = 0, a2 = 0; string[] ap = arg.Split('-');
                if (ap.Length > 0) int.TryParse(ap[0], out a1); if (ap.Length > 1) int.TryParse(ap[1], out a2);
                try
                {
                    switch (t)
                    {
                        case "name": return stem;
                        case "ext": return ext;
                        case "fullname": return f.Name;
                        case "counter": return CounterText(s, c, f, index);
                        case "numfiles": return c.Total.ToString();
                        case "parent":
                            {
                                string p = Path.GetDirectoryName(f.FullPath);
                                for (int i = 1; i < Math.Max(1, a1) && p != null; i++) p = Path.GetDirectoryName(p);
                                return p == null ? "" : PathUtil.NameOf(p).Replace(":", "");
                            }
                        case "date": return SafeDate(f.Modified, arg.Length > 0 ? arg : "yyyy-MM-dd");
                        case "time": return SafeDate(f.Modified, "HH-mm-ss");
                        case "cdate": return SafeDate(f.IsDir ? Directory.GetCreationTime(f.FullPath) : File.GetCreationTime(f.FullPath), arg.Length > 0 ? arg : "yyyy-MM-dd");
                        case "ctime": return SafeDate(f.IsDir ? Directory.GetCreationTime(f.FullPath) : File.GetCreationTime(f.FullPath), "HH-mm-ss");
                        case "nowdate": return SafeDate(c.Now, arg.Length > 0 ? arg : "yyyy-MM-dd");
                        case "nowtime": return SafeDate(c.Now, "HH-mm-ss");
                        case "size": return f.Size < 0 ? "" : Fmt.Size(f.Size).Replace(" ", "");
                        case "sizeb": return f.Size < 0 ? "" : (a1 > 0 ? f.Size.ToString().PadLeft(a1, '0') : f.Size.ToString());
                        case "left": return stem.Substring(0, Math.Min(stem.Length, Math.Max(0, a1)));
                        case "right": return stem.Substring(Math.Max(0, stem.Length - Math.Max(0, a1)));
                        case "mid":
                            {
                                int from = Math.Min(stem.Length, Math.Max(0, a1));
                                int to = ap.Length > 1 ? Math.Min(stem.Length, Math.Max(from, a2)) : stem.Length;
                                return stem.Substring(from, to - from);
                            }
                        case "fletter": return stem.Length > 0 ? stem.Substring(0, 1).ToUpperInvariant() : "";
                        case "clipboard": return c.Clipboard;
                        case "width":
                        case "height":
                            using (FileStream fs = new FileStream(f.FullPath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
                            {
                                BitmapFrame fr = BitmapDecoder.Create(fs, BitmapCreateOptions.DelayCreation, BitmapCacheOption.None).Frames[0];
                                return (t == "width" ? fr.PixelWidth : fr.PixelHeight).ToString();
                            }
                    }
                    if (t.StartsWith("rnd"))
                    {
                        int digits; if (!int.TryParse(t.Substring(3), out digits)) digits = 1;
                        digits = Math.Max(1, Math.Min(9, digits));
                        lock (rnd) return rnd.Next(0, (int)Math.Pow(10, digits)).ToString().PadLeft(digits, '0');
                    }
                }
                catch { return ""; }
                return m.Value;
            });
        }

        /// <summary>Flash Renamer wildcards: * = zero or more, : = one or more, ? = exactly one character.</summary>
        public static bool HasWildcards(string find) { return find.IndexOfAny(new char[] { '*', '?', ':' }) >= 0; }
        static string WildToRegex(string find)
        {
            StringBuilder sb = new StringBuilder();
            foreach (char ch in find)
            {
                if (ch == '*') sb.Append(".*"); else if (ch == ':') sb.Append(".+"); else if (ch == '?') sb.Append('.');
                else sb.Append(Regex.Escape(ch.ToString()));
            }
            return sb.ToString();
        }

        static string DoReplace(RenameSpec s, string work, string repl)
        {
            RegexOptions opt = s.CaseSens ? RegexOptions.None : RegexOptions.IgnoreCase;
            bool wild = !s.UseRegex && HasWildcards(s.Find);
            if (s.Swap && !s.UseRegex && !wild && repl.Length > 0)
            {
                Regex sw = new Regex(Regex.Escape(s.Find) + "|" + Regex.Escape(repl), opt);
                return sw.Replace(work, delegate(Match m) { return string.Equals(m.Value, s.Find, s.CaseSens ? StringComparison.Ordinal : StringComparison.OrdinalIgnoreCase) ? repl : s.Find; });
            }
            Regex re = new Regex(s.UseRegex ? s.Find : wild ? WildToRegex(s.Find) : Regex.Escape(s.Find), opt);
            int seen = 0, done = 0; bool tookAll = false;
            return re.Replace(work, delegate(Match m)
            {
                if (m.Length == 0 && (work.Length > 0 || tookAll)) return m.Value;      // ".*" also matches the empty tail: ignore it
                if (m.Length == work.Length) tookAll = true;
                if (seen++ < s.Skip) return m.Value;
                if (s.Count > 0 && done >= s.Count) return m.Value;
                done++;
                return s.UseRegex ? m.Result(repl) : repl;
            });
        }

        static string ApplyCase(string text, string mode, bool keepUpper)
        {
            if (text.Length == 0) return text;
            switch (mode)
            {
                case "UPPER CASE": return text.ToUpperInvariant();
                case "lower case": return text.ToLowerInvariant();
                case "iNVERT cASE":
                    {
                        char[] a = text.ToCharArray();
                        for (int i = 0; i < a.Length; i++) a[i] = char.IsUpper(a[i]) ? char.ToLowerInvariant(a[i]) : char.ToUpperInvariant(a[i]);
                        return new string(a);
                    }
                case "Sentence case":
                case "Title Case":
                    {
                        bool title = mode == "Title Case"; bool first = true;
                        return Regex.Replace(text, @"[\p{L}\p{N}']+", delegate(Match m)
                        {
                            string w = m.Value; bool isFirst = first; first = false;
                            if (keepUpper && w.Length > 1 && w.ToUpperInvariant() == w && w.Any(delegate(char ch) { return char.IsLetter(ch); })) return w;
                            string low = w.ToLowerInvariant();
                            if (!isFirst && (!title || Array.IndexOf(SmallWords, low) >= 0)) return low;
                            return char.ToUpperInvariant(low[0]) + low.Substring(1);
                        });
                    }
                default: return text;
            }
        }

        /// <summary>Reads the CSV list into "current name -> new name". Quoted fields may contain the separator.</summary>
        static Dictionary<string, string> LoadCsv(RenameSpec s)
        {
            Dictionary<string, string> map = new Dictionary<string, string>(s.CsvCase ? StringComparer.Ordinal : StringComparer.OrdinalIgnoreCase);
            try
            {
                if (string.IsNullOrEmpty(s.CsvFile) || !File.Exists(s.CsvFile)) return map;
                char sep = s.CsvSep == "Semicolon" ? ';' : s.CsvSep == "Tab" ? '\t' : ',';
                int a = Math.Max(1, s.CsvFrom) - 1, b = Math.Max(1, s.CsvTo) - 1;
                foreach (string line in File.ReadAllLines(s.CsvFile))
                {
                    List<string> cells = new List<string>(); StringBuilder cur = new StringBuilder(); bool quoted = false;
                    for (int i = 0; i < line.Length; i++)
                    {
                        char ch = line[i];
                        if (ch == '"') { if (quoted && i + 1 < line.Length && line[i + 1] == '"') { cur.Append('"'); i++; } else quoted = !quoted; }
                        else if (ch == sep && !quoted) { cells.Add(cur.ToString()); cur.Length = 0; }
                        else cur.Append(ch);
                    }
                    cells.Add(cur.ToString());
                    if (a < cells.Count && b < cells.Count && cells[a].Trim().Length > 0 && cells[b].Trim().Length > 0) map[cells[a].Trim()] = cells[b].Trim();
                }
            }
            catch { }
            return map;
        }

        public static string Apply(RenameSpec s, Ctx c, FileItem f, int index)
        {
            string stem = f.IsDir ? f.Name : Path.GetFileNameWithoutExtension(f.Name);
            string ext = f.IsDir ? "" : Path.GetExtension(f.Name);            // includes the dot
            bool both = s.ProcName && s.ProcExt, extOnly = s.ProcExt && !s.ProcName && !f.IsDir;
            string work = both ? stem + ext : extOnly ? ext.TrimStart('.') : stem;

            // The editor and the CSV list give a complete new name, so they win over the other functions.
            if (s.EditOn)
            {
                if (c.EditLines == null) c.EditLines = (s.EditText ?? "").Replace("\r", "").Split('\n');
                if (index < c.EditLines.Length && c.EditLines[index].Trim().Length > 0) return c.EditLines[index].Trim();
            }
            if (s.CsvOn)
            {
                if (c.Csv == null) c.Csv = LoadCsv(s);
                string to;
                if (c.Csv.TryGetValue(f.Name, out to) || (!f.IsDir && c.Csv.TryGetValue(stem, out to)))
                {
                    if (!f.IsDir && Path.GetExtension(to).Length == 0) to += ext;   // new name written without its extension: keep the old one
                    return to.Trim();
                }
            }

            if (s.FormatOn) work = Tags(s.Format, s, c, f, index);
            if (s.ReplaceOn && s.Find.Length > 0) work = DoReplace(s, work, Tags(s.Repl, s, c, f, index));
            if (s.RemoveOn && s.RemCount > 0 && work.Length > 0)
            {
                int pos = Math.Max(0, Math.Min(work.Length, s.RemPos)), n = Math.Min(s.RemCount, work.Length - pos);
                if (n > 0) work = s.RemFromEnd ? work.Remove(work.Length - pos - n, n) : work.Remove(pos, n);
            }
            if (s.AddOn && s.AddText.Length > 0)
            {
                string ins = Tags(s.AddText, s, c, f, index);
                int pos = Math.Max(0, Math.Min(work.Length, s.AddPos));
                int at = s.AddFromEnd ? work.Length - pos : pos;
                if (s.AddOverwrite) { int n = Math.Min(ins.Length, work.Length - at); work = work.Remove(at, n).Insert(at, ins); }
                else work = work.Insert(at, ins);
            }
            if (s.MoveOn && s.MoveCount > 0 && work.Length > 0)
            {
                int from = Math.Max(0, Math.Min(work.Length, s.MoveFrom)), n = Math.Min(s.MoveCount, work.Length - from);
                if (n > 0)
                {
                    int start = s.MoveFromEnd ? work.Length - from - n : from;
                    string cut = work.Substring(start, n); work = work.Remove(start, n);
                    int to = Math.Max(0, Math.Min(work.Length, s.MoveTo));
                    work = work.Insert(s.MoveFromEnd ? work.Length - to : to, cut);
                }
            }
            if (s.SpaceOn)
            {
                if (s.UnderscoreToSpace) work = work.Replace('_', ' ');
                if (s.Shrink) work = Regex.Replace(work, " {2,}", " ");
                if (s.TrimLead) work = work.TrimStart(' ');
                if (s.TrimTrail) work = work.TrimEnd(' ');
                if (s.SpaceToUnderscore) work = work.Replace(' ', '_');
            }
            if (s.CaseOn && !extOnly) work = both ? ApplyCase(Path.GetFileNameWithoutExtension(work), s.CaseName, s.KeepUpper) + Path.GetExtension(work) : ApplyCase(work, s.CaseName, s.KeepUpper);
            if (s.PadOn && s.PadDigits > 0) work = Regex.Replace(work, @"\d+", delegate(Match m) { return m.Value.PadLeft(s.PadDigits, '0'); });
            if (s.CounterOn)
            {
                string cnt = CounterText(s, c, f, index);
                string baseName = s.CounterReplaceName ? Tags(s.CounterNewName, s, c, f, index) : work;
                string sep = baseName.Length == 0 ? "" : s.CounterSep;
                work = s.CounterWhere == "Last" ? baseName + sep + cnt : cnt + sep + baseName;
            }

            string result = both ? work : extOnly ? stem + (work.Length > 0 ? "." + work : "") : work + ext;
            if (s.CaseOn && !f.IsDir && s.CaseExt != "Unchanged")
            {
                string e = Path.GetExtension(result);
                if (e.Length > 1) result = result.Substring(0, result.Length - e.Length) + ApplyCase(e, s.CaseExt, false);
            }
            return result.Trim();
        }
    }

    static class RenameDialog
    {
        sealed class Row : RowBase
        {
            public FileItem Item; public string Before { get; set; } public string After { get; set; } public string Status { get; set; }
        }

        static List<KeyValuePair<string, string>> lastUndo;     // new path -> old path
        static RenameSpec lastSpec;

        static int lastTab;   // the function tab that was open last time
        static Dictionary<string, object> Presets()
        {
            return Json.Obj(Json.Parse(S.Get("rename.presets", ""))) ?? new Dictionary<string, object>();
        }

        public static void Show(MainWindow owner, List<FileItem> items)
        {
            RenameSpec spec = lastSpec ?? new RenameSpec();
            Window d = Ui.Dialog(owner, "Batch Rename — " + items.Count.ToString("N0") + " items", 1180, 760);
            d.MinWidth = 900; d.MinHeight = 520;
            Grid root = new Grid(); root.Margin = new Thickness(14);
            ColumnDefinition c0 = new ColumnDefinition(); c0.Width = new GridLength(500);
            root.ColumnDefinitions.Add(c0); root.ColumnDefinitions.Add(new ColumnDefinition());

            DockPanel left = new DockPanel(); left.Margin = new Thickness(0, 0, 12, 0);
            StackPanel funcs = new StackPanel();
            ScrollViewer sv = new ScrollViewer(); sv.VerticalScrollBarVisibility = ScrollBarVisibility.Auto; sv.Focusable = false; sv.Content = funcs;

            DockPanel right = new DockPanel();
            Grid.SetColumn(right, 1);
            TextBlock info = Ui.Label("", true);
            ListView lv = new ListView(); GridView gv = new GridView();
            foreach (string[] col in new string[][] { new string[] { "Before", "255" }, new string[] { "After", "255" }, new string[] { "Status", "105" } })
            {
                GridViewColumn gc = new GridViewColumn(); gc.Header = col[0]; gc.Width = double.Parse(col[1]); gc.DisplayMemberBinding = new System.Windows.Data.Binding(col[0]);
                gv.Columns.Add(gc);
            }
            lv.View = gv; lv.BorderThickness = new Thickness(1); lv.Margin = new Thickness(0, 0, 0, 10);
            lv.SetResourceReference(Control.BorderBrushProperty, "Border"); lv.SetResourceReference(Control.BackgroundProperty, "Input");

            List<Row> rows = items.Select(delegate(FileItem f) { Row r = new Row(); r.Item = f; r.Before = f.Name; return r; }).ToList();
            TextBox lastBox = null;
            DispatcherTimer timer = new DispatcherTimer(); timer.Interval = TimeSpan.FromMilliseconds(items.Count > 3000 ? 350 : 60);

            Action compute = delegate
            {
                string err = null; int changes = 0, problems = 0;
                Renamer.Ctx ctx = Renamer.NewCtx(spec, rows.Count);
                HashSet<string> taken = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                HashSet<string> sources = new HashSet<string>(items.Select(delegate(FileItem f) { return f.FullPath; }), StringComparer.OrdinalIgnoreCase);
                char[] bad = Path.GetInvalidFileNameChars();
                for (int i = 0; i < rows.Count; i++)
                {
                    Row r = rows[i]; FileItem f = r.Item; string name;
                    try { name = Renamer.Apply(spec, ctx, f, i); }
                    catch (Exception ex) { name = f.Name; err = ex.Message; }
                    r.After = name;
                    string target = PathUtil.Combine(Path.GetDirectoryName(f.FullPath), name);
                    if (name == f.Name) { r.Status = "unchanged"; taken.Add(target); }
                    else if (name.Length == 0 || name.IndexOfAny(bad) >= 0 || name.EndsWith(".")) { r.Status = "invalid name"; problems++; }
                    else if (!taken.Add(target) || ((File.Exists(target) || Directory.Exists(target)) && !sources.Contains(target) && !string.Equals(target, f.FullPath, StringComparison.OrdinalIgnoreCase))) { r.Status = "conflict"; problems++; }
                    else { r.Status = "will rename"; changes++; }
                }
                lv.ItemsSource = null; lv.ItemsSource = rows;
                info.Text = err != null ? "Pattern error: " + err : changes.ToString("N0") + " to rename" + (problems > 0 ? "   •   " + problems + " skipped (conflict / invalid name)" : "");
            };
            timer.Tick += delegate { timer.Stop(); compute(); };
            Action changed = delegate { timer.Stop(); timer.Start(); };

            // ---------------- field builders bound to RenameSpec by name ----------------
            Func<string, FieldInfo> F = delegate(string n) { return typeof(RenameSpec).GetField(n); };
            Action rebuild = null;
            Func<string, string, CheckBox> Chk = delegate(string field, string label)
            {
                CheckBox cb = new CheckBox(); cb.Content = label; cb.IsChecked = (bool)F(field).GetValue(spec); cb.Margin = new Thickness(0, 0, 14, 6);
                cb.Click += delegate { F(field).SetValue(spec, cb.IsChecked == true); changed(); };
                return cb;
            };
            Func<string, string, double, string, string, FrameworkElement> Txt = delegate(string field, string label, double width, string onField, string tip)
            {
                StackPanel sp = new StackPanel(); sp.Margin = new Thickness(0, 0, 10, 6);
                TextBlock t = Ui.Label(label, true); t.FontSize = 11; t.Margin = new Thickness(0, 0, 0, 2); sp.Children.Add(t);
                TextBox tb = new TextBox(); tb.Width = width; tb.Text = Convert.ToString(F(field).GetValue(spec)); if (tip != null) tb.ToolTip = tip;
                bool isInt = F(field).FieldType == typeof(int);
                tb.GotKeyboardFocus += delegate { if (!isInt) lastBox = tb; };
                tb.TextChanged += delegate
                {
                    if (isInt) { int n; if (!int.TryParse(tb.Text.Trim(), out n)) n = 0; F(field).SetValue(spec, n); }
                    else F(field).SetValue(spec, tb.Text);
                    if (onField != null && !(bool)F(onField).GetValue(spec)) { F(onField).SetValue(spec, true); CheckBox h = sp.Tag as CheckBox; if (h != null) h.IsChecked = true; }
                    changed();
                };
                sp.Children.Add(tb);
                return sp;
            };
            Func<string, string, string[], string, FrameworkElement> Cmb = delegate(string field, string label, string[] options, string onField)
            {
                StackPanel sp = new StackPanel(); sp.Margin = new Thickness(0, 0, 10, 6);
                TextBlock t = Ui.Label(label, true); t.FontSize = 11; t.Margin = new Thickness(0, 0, 0, 2); sp.Children.Add(t);
                ComboBox co = new ComboBox(); co.Width = 150; foreach (string o in options) co.Items.Add(o);
                co.SelectedItem = Convert.ToString(F(field).GetValue(spec)); if (co.SelectedIndex < 0) co.SelectedIndex = 0;
                co.SelectionChanged += delegate
                {
                    F(field).SetValue(spec, (string)co.SelectedItem);
                    if (onField != null && !(bool)F(onField).GetValue(spec)) { F(onField).SetValue(spec, true); CheckBox h = sp.Tag as CheckBox; if (h != null) h.IsChecked = true; }
                    changed();
                };
                sp.Children.Add(co);
                return sp;
            };
            StackPanel[] cardTarget = { funcs };   // the tab page new cards go into
            Action refreshTabs = null;
            timer.Tick += delegate { if (refreshTabs != null) refreshTabs(); };
            // a function card: header checkbox turns the function on; editing any field inside turns it on automatically
            Action<string, string, string, FrameworkElement[]> Card = delegate(string onField, string title, string help, FrameworkElement[] fields)
            {
                Border b = new Border(); b.CornerRadius = new CornerRadius(7); b.Padding = new Thickness(12, 9, 8, 5); b.Margin = new Thickness(0, 0, 6, 8); b.BorderThickness = new Thickness(1);
                b.SetResourceReference(Border.BackgroundProperty, "Panel"); b.SetResourceReference(Border.BorderBrushProperty, "Border");
                StackPanel sp = new StackPanel();
                CheckBox head = new CheckBox(); head.FontWeight = FontWeights.SemiBold; head.Content = title; head.IsChecked = (bool)F(onField).GetValue(spec); head.Margin = new Thickness(0, 0, 0, 7);
                head.Click += delegate { F(onField).SetValue(spec, head.IsChecked == true); changed(); };
                if (help != null) head.ToolTip = help;
                sp.Children.Add(head);
                WrapPanel wp = new WrapPanel();
                foreach (FrameworkElement fe in fields)
                {
                    fe.Tag = head; wp.Children.Add(fe);
                    CheckBox inner = fe as CheckBox;
                    if (inner != null) { inner.VerticalAlignment = VerticalAlignment.Bottom; inner.Margin = new Thickness(0, 0, 14, 12); inner.Click += delegate { if (head.IsChecked != true) { head.IsChecked = true; F(onField).SetValue(spec, true); changed(); } }; }
                }
                sp.Children.Add(wp);
                if (help != null) { TextBlock ht = Ui.Label(help, true); ht.FontSize = 11; ht.TextWrapping = TextWrapping.Wrap; ht.Margin = new Thickness(0, 2, 6, 6); sp.Children.Add(ht); }
                b.Child = sp; cardTarget[0].Children.Add(b);
            };

            string posTip = "Position 0 is before the first character. Tick “from end” to count backwards from the end of the name.";
            rebuild = delegate
            {
                funcs.Children.Clear();
                // one tab per kind of change, like Flash Renamer. A dot on a tab means that function is switched on.
                WrapPanel rnStrip = new WrapPanel(); rnStrip.Margin = new Thickness(0, 0, 0, 8);
                Border rnHost = new Border();
                funcs.Children.Add(rnStrip); funcs.Children.Add(rnHost);
                List<Button> rnBtns = new List<Button>(); List<StackPanel> rnPages = new List<StackPanel>(); List<string[]> rnOn = new List<string[]>(); List<string> rnTitles = new List<string>();
                Action<int> rnPick = delegate(int i)
                {
                    if (i < 0 || i >= rnPages.Count) i = 0;
                    lastTab = i;
                    for (int k = 0; k < rnBtns.Count; k++) { if (k == i) rnBtns[k].Style = Ui.St("AccentBtn"); else rnBtns[k].ClearValue(FrameworkElement.StyleProperty); }
                    rnHost.Child = rnPages[i];
                };
                Action<string, string[]> rnTab = delegate(string title, string[] onFields)
                {
                    StackPanel pg = new StackPanel(); int idx = rnPages.Count;
                    rnPages.Add(pg); rnOn.Add(onFields); rnTitles.Add(title);
                    Button tb = new Button(); tb.Content = title; tb.Margin = new Thickness(0, 0, 4, 4); tb.Padding = new Thickness(10, 4, 10, 4);
                    tb.Click += delegate { rnPick(idx); };
                    rnBtns.Add(tb); rnStrip.Children.Add(tb);
                    cardTarget[0] = pg;
                };
                refreshTabs = delegate
                {
                    for (int k = 0; k < rnBtns.Count; k++)
                    {
                        bool active = false;
                        foreach (string fld in rnOn[k]) if ((bool)F(fld).GetValue(spec)) active = true;
                        rnBtns[k].Content = rnTitles[k] + (active ? "  \u25CF" : "");
                        rnBtns[k].ToolTip = active ? "This function is switched on" : "Open this tab and change a field to switch the function on";
                    }
                };
                rnTab("Replace", new string[] { "ReplaceOn" });
                Card("ReplaceOn", "Find & Replace", "Wildcards in Find:  *  = anything (so * alone means the whole name),  :  = one or more characters,  ?  = exactly one. Replace may contain <tags>. Leave Replace empty to delete.", new FrameworkElement[] {
                    Txt("Find", "Find  ( *  :  ?  wildcards )", 190, "ReplaceOn", null), Txt("Repl", "Replace with  (tags allowed)", 190, "ReplaceOn", null),
                    Txt("Skip", "Skip first", 62, "ReplaceOn", "Leave the first N matches in each name alone. 0 = replace from the first match."),
                    Txt("Count", "Max count", 62, "ReplaceOn", "Replace at most N matches per name. 0 = unlimited."),
                    Chk("CaseSens", "Match case"), Chk("UseRegex", "Regular expression ($1…$9)"), Chk("Swap", "Swap mode") });
                rnTab("Add / Remove", new string[] { "AddOn", "RemoveOn" });
                Card("AddOn", "Add text at position", "Inserts text (and <tags> such as <Counter> or <Date>) at a position in the name.", new FrameworkElement[] {
                    Txt("AddText", "Insert  (tags allowed)", 250, "AddOn", null), Txt("AddPos", "At position", 70, "AddOn", posTip),
                    Chk("AddFromEnd", "from end"), Chk("AddOverwrite", "overwrite instead of insert") });
                Card("RemoveOn", "Remove characters", "Deletes a number of characters starting at a position. Use 999 to remove everything after the position.", new FrameworkElement[] {
                    Txt("RemCount", "Delete (chars)", 80, "RemoveOn", null), Txt("RemPos", "At position", 70, "RemoveOn", posTip), Chk("RemFromEnd", "from end") });
                rnTab("Counter", new string[] { "CounterOn" });
                Card("CounterOn", "Add counter", "Adds a running number first or last. The same counter is available anywhere as the <Counter> tag.", new FrameworkElement[] {
                    Cmb("CounterWhere", "Put counter", new string[] { "First", "Last" }, "CounterOn"), Txt("CounterSep", "Separator", 70, "CounterOn", null),
                    Chk("CounterReplaceName", "replace the name with:"), Txt("CounterNewName", "New name  (tags allowed)", 170, null, null) });
                rnTab("Format", new string[] { "FormatOn" });
                Card("FormatOn", "Free format (build the name from tags)", "Creates the whole name from text and <tags>, e.g.  <Counter> - <Name>   or   <Parent>_<Name>   or   Rock_<Counter>. Runs before the other functions.", new FrameworkElement[] {
                    Txt("Format", "Format", 440, "FormatOn", null) });
                rnTab("Move", new string[] { "MoveOn" });
                Card("MoveOn", "Move section", "Cuts characters out of the name and pastes them at another position (calculated after the cut).", new FrameworkElement[] {
                    Txt("MoveCount", "Cut (chars)", 70, "MoveOn", null), Txt("MoveFrom", "From position", 80, "MoveOn", posTip), Txt("MoveTo", "Paste at", 70, "MoveOn", null), Chk("MoveFromEnd", "from end") });
                rnTab("Casing", new string[] { "CaseOn" });
                Card("CaseOn", "Casing", null, new FrameworkElement[] {
                    Cmb("CaseName", "Name", new string[] { "Unchanged", "UPPER CASE", "lower case", "Sentence case", "Title Case", "iNVERT cASE" }, "CaseOn"),
                    Cmb("CaseExt", "Extension", new string[] { "Unchanged", "UPPER CASE", "lower case" }, "CaseOn"), Chk("KeepUpper", "keep ALL-CAPS words (DJ, HD, III)") });
                rnTab("Spaces", new string[] { "SpaceOn" });
                Card("SpaceOn", "Spaces", null, new FrameworkElement[] {
                    Chk("TrimLead", "trim leading"), Chk("TrimTrail", "trim trailing"), Chk("Shrink", "shrink multiple spaces"), Chk("UnderscoreToSpace", "_  →  space"), Chk("SpaceToUnderscore", "space  →  _") });
                rnTab("Zero padding", new string[] { "PadOn" });
                Card("PadOn", "Zero-pad numbers", "Pads every number already in the name, so 1, 2, 10 sort as 01, 02, 10.", new FrameworkElement[] {
                    Txt("PadDigits", "Digits", 70, "PadOn", null) });
                rnTab("CSV list", new string[] { "CsvOn" });
                FrameworkElement csvFile = Txt("CsvFile", "CSV file  (full path)", 350, "CsvOn", null);
                Button csvBrowse = new Button(); csvBrowse.Content = "Browse\u2026"; csvBrowse.VerticalAlignment = VerticalAlignment.Bottom; csvBrowse.Margin = new Thickness(0, 0, 10, 6);
                csvBrowse.Click += delegate
                {
                    Microsoft.Win32.OpenFileDialog ofd = new Microsoft.Win32.OpenFileDialog(); ofd.Filter = "CSV and text files|*.csv;*.txt;*.tsv|All files|*.*";
                    if (ofd.ShowDialog(d) == true) { StackPanel cp = csvFile as StackPanel; TextBox ct = cp != null && cp.Children.Count > 1 ? cp.Children[1] as TextBox : null; if (ct != null) ct.Text = ofd.FileName; }
                };
                Card("CsvOn", "Rename from a CSV list", "A text file with one line per file: the current name in one column and the new name in another. Excel can save a sheet as CSV. Files that are not in the list keep their names. If the new name has no extension, the old extension is kept.", new FrameworkElement[] {
                    csvFile, csvBrowse, Cmb("CsvSep", "Separator", new string[] { "Comma", "Semicolon", "Tab" }, "CsvOn"),
                    Txt("CsvFrom", "Column with current name", 70, "CsvOn", null), Txt("CsvTo", "Column with new name", 70, "CsvOn", null), Chk("CsvCase", "Case sensitive") });

                rnTab("Editor", new string[] { "EditOn" });
                TextBox ed = new TextBox(); ed.AcceptsReturn = true; ed.Width = 440; ed.Height = 300; ed.TextWrapping = TextWrapping.NoWrap; ed.FontFamily = Ui.Mono; ed.Margin = new Thickness(0, 0, 0, 8);
                ed.VerticalContentAlignment = VerticalAlignment.Top; ed.VerticalScrollBarVisibility = ScrollBarVisibility.Auto; ed.HorizontalScrollBarVisibility = ScrollBarVisibility.Auto;
                ed.Text = spec.EditText ?? "";
                ed.TextChanged += delegate
                {
                    spec.EditText = ed.Text;
                    if (!spec.EditOn) { spec.EditOn = true; CheckBox eh = ed.Tag as CheckBox; if (eh != null) eh.IsChecked = true; }
                    changed();
                };
                Button edCopy = new Button(); edCopy.Content = "Copy current names into the editor"; edCopy.Margin = new Thickness(0, 0, 0, 8);
                edCopy.Click += delegate { ed.Text = string.Join("\r\n", rows.Select(delegate(Row er) { return er.Before; }).ToArray()); };
                Card("EditOn", "Filename editor", "One name per line, in the same order as the list on the right. Edit them like ordinary text; line 1 becomes the name of file 1 and so on. An empty line leaves that file alone.", new FrameworkElement[] { ed, edCopy });

                cardTarget[0] = funcs;
                rnPick(lastTab);
                refreshTabs();
            };

            // ---------------- top of the left column: presets, global options, counter setup ----------------
            StackPanel top = new StackPanel();
            DockPanel presetRow = new DockPanel(); presetRow.Margin = new Thickness(0, 0, 6, 8);
            ComboBox presetBox = new ComboBox(); presetBox.Width = 190;
            Action loadPresetList = delegate
            {
                presetBox.Items.Clear(); presetBox.Items.Add("(presets)");
                foreach (string k in Presets().Keys.OrderBy(delegate(string x) { return x; })) presetBox.Items.Add(k);
                presetBox.SelectedIndex = 0;
            };
            StackPanel globals = new StackPanel(); globals.Orientation = Orientation.Horizontal;
            Action buildGlobals = null;
            buildGlobals = delegate
            {
                globals.Children.Clear();
                CheckBox pn = Chk("ProcName", "Process name"); CheckBox pe = Chk("ProcExt", "Process extension");
                pn.Margin = new Thickness(0, 0, 14, 0); pe.Margin = new Thickness(0, 0, 14, 0);
                pn.ToolTip = "The functions work on the file name (everything before the last dot)."; pe.ToolTip = "Include the extension in what the functions change.";
                globals.Children.Add(pn); globals.Children.Add(pe);
            };
            WrapPanel counterSetup = new WrapPanel();
            Action buildCounter = delegate
            {
                counterSetup.Children.Clear();
                counterSetup.Children.Add(Txt("CStart", "Counter start", 70, null, "First number of the sequence."));
                counterSetup.Children.Add(Txt("CStep", "Step", 56, null, "How much the counter grows per file. Use 2 to skip every other number, 10 for 10, 20, 30…, or a negative step to count down."));
                counterSetup.Children.Add(Txt("CPad", "Digits", 56, null, "Zero padding when Auto is off: 3 gives 001, 010, 100. 0 = no padding."));
                CheckBox auto = Chk("CPadAuto", "auto padding"); auto.VerticalAlignment = VerticalAlignment.Bottom; auto.Margin = new Thickness(0, 0, 14, 12); counterSetup.Children.Add(auto);
                CheckBox rf = Chk("CResetFolder", "restart in each folder"); rf.VerticalAlignment = VerticalAlignment.Bottom; rf.Margin = new Thickness(0, 0, 0, 12); counterSetup.Children.Add(rf);
            };
            Action loadAll = delegate { buildGlobals(); buildCounter(); rebuild(); compute(); };

            presetBox.SelectionChanged += delegate
            {
                if (presetBox.SelectedIndex <= 0) return;
                object o; if (Presets().TryGetValue((string)presetBox.SelectedItem, out o)) { spec = RenameSpec.FromDict(Json.Obj(o)); loadAll(); }
            };
            DockPanel.SetDock(presetBox, Dock.Left); presetRow.Children.Add(presetBox);
            StackPanel pbtn = new StackPanel(); pbtn.Orientation = Orientation.Horizontal;
            pbtn.Children.Add(Ui.ToolBtn(G.Save, "Save preset", "Save all current settings under a name", delegate
            {
                string n = Ui.Prompt(d, "Save rename preset", "Preset name", presetBox.SelectedIndex > 0 ? (string)presetBox.SelectedItem : "");
                if (string.IsNullOrWhiteSpace(n)) return;
                Dictionary<string, object> all = Presets(); all[n.Trim()] = spec.ToDict(); S.Set("rename.presets", Json.Write(all));
                loadPresetList(); presetBox.SelectedItem = n.Trim();
            }));
            pbtn.Children.Add(Ui.ToolBtn(G.Delete, null, "Delete the selected preset", delegate
            {
                if (presetBox.SelectedIndex <= 0) return;
                Dictionary<string, object> all = Presets(); all.Remove((string)presetBox.SelectedItem); S.Set("rename.presets", Json.Write(all)); loadPresetList();
            }));
            pbtn.Children.Add(Ui.ToolBtn(G.Refresh, "Reset", "Clear every function", delegate { spec = new RenameSpec(); presetBox.SelectedIndex = 0; loadAll(); }));
            Button tagBtn = Ui.ToolBtn(G.Tag, "Insert tag", "Insert a <tag> into the text box you last clicked", null);
            tagBtn.Click += delegate
            {
                ContextMenu m = new ContextMenu();
                string[][] tags = {
                    new string[] { "<Name>", "current name" }, new string[] { "<Ext>", "extension (no dot)" }, new string[] { "<FullName>", "name.ext" },
                    new string[] { "<Counter>", "running number (counter setup above)" }, new string[] { "<NumFiles>", "number of items" },
                    new string[] { "<Parent>", "parent folder" }, new string[] { "<Parent-2>", "grand-parent folder" },
                    new string[] { "<Date>", "modified date yyyy-MM-dd" }, new string[] { "<Date-yyyyMMdd_HHmm>", "custom date format" }, new string[] { "<Time>", "modified time" },
                    new string[] { "<CDate>", "created date" }, new string[] { "<NowDate>", "today" }, new string[] { "<NowTime>", "time now" },
                    new string[] { "<Size>", "file size" }, new string[] { "<SizeB>", "size in bytes" },
                    new string[] { "<Width>", "image width" }, new string[] { "<Height>", "image height" },
                    new string[] { "<Left-3>", "first 3 characters" }, new string[] { "<Right-3>", "last 3 characters" }, new string[] { "<Mid-2-6>", "characters 2 to 6" },
                    new string[] { "<FLetter>", "first letter" }, new string[] { "<Rnd4>", "random 4-digit number" }, new string[] { "<Clipboard>", "clipboard text" } };
                foreach (string[] t0 in tags)
                {
                    string[] t = t0;
                    m.Items.Add(Ui.MI(t[0].Replace("_", "__") + "      " + t[1], null, delegate
                    {
                        TextBox tb = lastBox; if (tb == null) { owner.Toast("Click a text box first"); return; }
                        int at = tb.CaretIndex; tb.Text = tb.Text.Insert(at, t[0]); tb.CaretIndex = at + t[0].Length; tb.Focus();
                    }));
                }
                Ui.OpenMenu(m, tagBtn, false);
            };
            pbtn.Children.Add(tagBtn);
            presetRow.Children.Add(pbtn);
            top.Children.Add(presetRow);
            Border gbox = new Border(); gbox.CornerRadius = new CornerRadius(7); gbox.Padding = new Thickness(12, 9, 8, 3); gbox.Margin = new Thickness(0, 0, 6, 8); gbox.BorderThickness = new Thickness(1);
            gbox.SetResourceReference(Border.BorderBrushProperty, "Accent");
            StackPanel gsp = new StackPanel(); globals.Margin = new Thickness(0, 0, 0, 8); gsp.Children.Add(globals); gsp.Children.Add(counterSetup);
            gbox.Child = gsp; top.Children.Add(gbox);
            DockPanel.SetDock(top, Dock.Top); left.Children.Add(top);
            left.Children.Add(sv);

            // ---------------- right column ----------------
            StackPanel bp = new StackPanel(); bp.Orientation = Orientation.Horizontal; bp.HorizontalAlignment = HorizontalAlignment.Right;
            DockPanel bottom = new DockPanel();
            DockPanel.SetDock(bp, Dock.Right); bottom.Children.Add(bp); bottom.Children.Add(info);
            DockPanel.SetDock(bottom, Dock.Bottom); right.Children.Add(bottom);
            TextBlock hint = Ui.Label("Functions run top to bottom on each name (Free format first, counter last). Editing a function switches it on. Nothing changes on disk until you press Rename.", true);
            hint.TextWrapping = TextWrapping.Wrap; hint.FontSize = 11.5; hint.Margin = new Thickness(0, 0, 0, 8);
            DockPanel.SetDock(hint, Dock.Top); right.Children.Add(hint);
            right.Children.Add(lv);

            Button undo = new Button(); undo.Content = "Undo last rename"; undo.Margin = new Thickness(8, 0, 0, 0); undo.IsEnabled = lastUndo != null && lastUndo.Count > 0;
            undo.Click += delegate
            {
                int ok = 0, fail = 0;
                foreach (KeyValuePair<string, string> kv in lastUndo)
                {
                    try
                    {
                        if (Directory.Exists(kv.Key)) Directory.Move(kv.Key, kv.Value); else File.Move(kv.Key, kv.Value);
                        Tags.Moved(kv.Key, kv.Value); ok++;
                    }
                    catch { fail++; }
                }
                lastUndo = null; d.Close();
                owner.Toast("Undo: " + ok.ToString("N0") + " restored" + (fail > 0 ? ", " + fail + " failed" : ""));
                FilePane p = owner.ActivePane; if (p != null) p.Refresh();
            };
            bp.Children.Add(undo);
            Button go = new Button(); go.Content = "Rename"; go.Style = Ui.St("AccentBtn"); go.MinWidth = 100; go.Margin = new Thickness(8, 0, 0, 0); go.IsDefault = true;
            go.Click += delegate
            {
                timer.Stop(); compute();
                int ok = 0, fail = 0; List<string> names = new List<string>();
                List<KeyValuePair<string, string>> done = new List<KeyValuePair<string, string>>();
                // two passes through temporary names so swaps and shifted numbering never collide
                List<KeyValuePair<string, Row>> temp = new List<KeyValuePair<string, Row>>();
                foreach (Row r in rows)
                {
                    if (r.Status != "will rename") continue;
                    try
                    {
                        string tmp = PathUtil.Combine(Path.GetDirectoryName(r.Item.FullPath), "~hp" + Guid.NewGuid().ToString("N").Substring(0, 10) + ".tmp");
                        if (r.Item.IsDir) Directory.Move(r.Item.FullPath, tmp); else File.Move(r.Item.FullPath, tmp);
                        temp.Add(new KeyValuePair<string, Row>(tmp, r));
                    }
                    catch { fail++; }
                }
                foreach (KeyValuePair<string, Row> t in temp)
                {
                    Row r = t.Value; string target = PathUtil.Combine(Path.GetDirectoryName(r.Item.FullPath), r.After);
                    try
                    {
                        if (r.Item.IsDir) Directory.Move(t.Key, target); else File.Move(t.Key, target);
                        Tags.Moved(r.Item.FullPath, target); ok++; names.Add(r.After);
                        done.Add(new KeyValuePair<string, string>(target, r.Item.FullPath));
                    }
                    catch
                    {
                        fail++;
                        try { if (r.Item.IsDir) Directory.Move(t.Key, r.Item.FullPath); else File.Move(t.Key, r.Item.FullPath); } catch { }
                    }
                }
                lastUndo = done; lastSpec = spec;
                d.Close();
                owner.Toast(ok.ToString("N0") + " renamed" + (fail > 0 ? ", " + fail + " failed" : "") + "  •  Undo is in the Rename window");
                FilePane p = owner.ActivePane; if (p != null) { p.SelectNames(names); p.Refresh(); }
            };
            bp.Children.Add(go);
            Button cancel = new Button(); cancel.Content = "Close"; cancel.Margin = new Thickness(8, 0, 0, 0);
            cancel.Click += delegate { lastSpec = spec; d.Close(); };
            bp.Children.Add(cancel);

            root.Children.Add(left); root.Children.Add(right);
            d.Content = root;
            loadPresetList(); loadAll();
            d.ShowDialog();
        }
    }
}
