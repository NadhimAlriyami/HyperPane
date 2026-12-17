// HyperPane - Designed by Nadhim Al.riyami
// Settings store, theme, tags, shared helpers.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Media;

namespace HyperPane
{
    static class AppInfo
    {
        public const string Name = "HyperPane";
        public const string Version = "1.3.7";
        public const string Designer = "Nadhim Al.riyami";
        public const string Credit = "HyperPane \u2022 Designed by Nadhim Al.riyami";
#if HPTEST
        public const string DefaultFont = "Liberation Sans", MonoFonts = "Liberation Mono";
#else
        public const string DefaultFont = "Segoe UI", MonoFonts = "Cascadia Mono, Consolas, Courier New";
#endif
        public static string ExePath { get { return System.Reflection.Assembly.GetEntryAssembly().Location; } }
    }

    static class Log
    {
        public static void Error(string where, Exception ex)
        {
            try
            {
                string dir = Db.DataDir ?? Path.GetTempPath();
                File.AppendAllText(Path.Combine(dir, "error.log"), DateTime.Now.ToString("s") + " [" + where + "] " + ex + Environment.NewLine);
            }
            catch { }
        }

        static readonly object opLock = new object();
        /// <summary>
        /// History of everything HyperPane moved, copied over, renamed or deleted (operations.log in the data folder),
        /// so a file that "disappeared" can always be traced to where it went.
        /// </summary>
        /// <summary>Appends ready-made lines to operations.log in one write (used by the transfer engine).</summary>
        public static void OpLines(string lines)
        {
            try { string dir = Db.DataDir ?? Path.GetTempPath(); lock (opLock) File.AppendAllText(Path.Combine(dir, "operations.log"), lines); } catch { }
        }
        public static void Op(string kind, string from, string to)
        {
            if (kind != null && kind.StartsWith("RECYCLE")) Undo.Record("RECYCLE", from, null);   // Ctrl+Z can restore it
            try
            {
                string dir = Db.DataDir ?? Path.GetTempPath();
                string file = Path.Combine(dir, "operations.log");
                lock (opLock)
                {
                    try { FileInfo fi = new FileInfo(file); if (fi.Exists && fi.Length > 8 * 1024 * 1024) { string old = file + ".old"; if (File.Exists(old)) File.Delete(old); File.Move(file, old); } } catch { }
                    File.AppendAllText(file, DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + "\t" + kind + "\t" + from + (to == null ? "" : "\t->\t" + to) + Environment.NewLine);
                }
            }
            catch { }
        }
    }

    /// <summary>Key/value settings persisted in the SQLite "settings" table.</summary>
    static class S
    {
        static readonly Dictionary<string, string> cache = new Dictionary<string, string>();
        public static event Action<string> Changed;

        public static void Load()
        {
            cache.Clear();
            foreach (object[] r in Db.Query("SELECT key, value FROM settings"))
                cache[(string)r[0]] = r[1] as string ?? "";
        }

        public static string Get(string key, string def)
        {
            string v; return cache.TryGetValue(key, out v) ? v : def;
        }
        public static bool B(string key, bool def) { string v = Get(key, null); return v == null ? def : v == "1"; }
        public static int I(string key, int def) { int n; return int.TryParse(Get(key, null), out n) ? n : def; }

        public static void Set(string key, string value)
        {
            if (value == null) value = "";
            string old; if (cache.TryGetValue(key, out old) && old == value) return;
            cache[key] = value;
            Db.Exec("INSERT OR REPLACE INTO settings(key, value) VALUES(?, ?)", key, value);
            if (Changed != null) Changed(key);
        }
        public static void Set(string key, bool v) { Set(key, v ? "1" : "0"); }
        public static void Set(string key, int v) { Set(key, v.ToString(CultureInfo.InvariantCulture)); }

        // typed shortcuts used across the app
        public static bool ShowHidden { get { return B("view.showHidden", false); } }
        public static bool GitStatus { get { return B("view.gitStatus", true); } }
        public static bool FolderSizes { get { return B("perf.folderSizes", false); } }
        public static bool SingleClick { get { return B("general.singleClick", false); } }
        public static bool VimKeys { get { return B("keys.vim", false); } }
        public static string Conflict { get { return Get("ops.conflict", "Ask"); } }
    }

    static class Theme
    {
        public static readonly string[] Presets = { "Dark", "Midnight", "OLED", "Midnight Teal", "Violet Night", "Light", "Slate Mint", "Soft Mint", "Warm Alabaster" };

        // One complete palette per theme, so every surface, line and text colour is tuned to its background:
        // light?, canvas, card / panel, border, input, hover, text, dim text, scrollbar, edge, accent
        static readonly Dictionary<string, string[]> Palettes = new Dictionary<string, string[]>
        {
            { "Dark",           new string[] { "0", "#0F1117", "#161B22", "#21262D", "#0D1117", "#1F2630", "#E6EDF3", "#8B949E", "#30363D", "#4B535D", "#58A6FF" } },
            { "Midnight",       new string[] { "0", "#0A0E1F", "#10162E", "#1D2748", "#080B19", "#18213F", "#E6EAF7", "#8E9AC2", "#2A3660", "#3F4E86", "#7AA2F7" } },
            { "OLED",           new string[] { "0", "#000000", "#0A0A0A", "#1C1C1C", "#000000", "#161616", "#EDEDED", "#8A8A8A", "#2A2A2A", "#4A4A4A", "#58A6FF" } },
            { "Midnight Teal",  new string[] { "0", "#090D16", "#131B2E", "#1E293B", "#0B111D", "#1B2640", "#F8FAFC", "#94A3B8", "#334155", "#475569", "#14B8A6" } },
            { "Violet Night",   new string[] { "0", "#121212", "#1E1E1E", "#2C2C2C", "#161616", "#2A2A2E", "#F3F4F6", "#9CA3AF", "#3A3A3A", "#52525B", "#8B5CF6" } },
            { "Light",          new string[] { "1", "#F6F8FA", "#FFFFFF", "#D0D7DE", "#FFFFFF", "#EAEEF2", "#1F2328", "#59636E", "#AFB8C1", "#8C959F", "#0969DA" } },
            { "Slate Mint",     new string[] { "1", "#F8FAFC", "#FFFFFF", "#E2E8F0", "#FFFFFF", "#EEF2F6", "#0F172A", "#64748B", "#CBD5E1", "#94A3B8", "#0D9488" } },
            { "Soft Mint",      new string[] { "1", "#F4FBF9", "#FFFFFF", "#D7EBE5", "#FFFFFF", "#E6F4F0", "#0F172A", "#5B6B7A", "#B8D4CC", "#8FB3A8", "#0284C7" } },
            { "Warm Alabaster", new string[] { "1", "#FAF8F5", "#FFFFFF", "#E7E0D6", "#FFFFFF", "#F1ECE4", "#1C1917", "#78716C", "#D6CCBE", "#A8A29E", "#D97706" } },
        };
        public static bool IsLight;
        public static readonly string[] Densities = { "Compact", "Standard", "Comfortable" };

        public static Color C(string hex)
        {
            try { return (Color)ColorConverter.ConvertFromString(hex); } catch { return Colors.Gray; }
        }

        static void Put(string key, Color c)
        {
            SolidColorBrush b = new SolidColorBrush(c); b.Freeze();
            Application.Current.Resources[key] = b;
        }

        public static Brush B(string key) { return Application.Current.Resources[key] as Brush ?? Brushes.Gray; }
        public static Color Bg, Edge;

        public static void Apply()
        {
            string preset = S.Get("ui.theme", "Dark");
            Color bg, panel, border, input, hover, text, dim, scroll, edge;
            string[] pal;
            if (!Palettes.TryGetValue(preset, out pal)) pal = Palettes["Dark"];
            IsLight = pal[0] == "1";
            bg = C(pal[1]); panel = C(pal[2]); border = C(pal[3]); input = C(pal[4]); hover = C(pal[5]);
            text = C(pal[6]); dim = C(pal[7]); scroll = C(pal[8]); edge = C(pal[9]);
            // each theme brings its own accent; a colour you picked yourself in Settings still wins
            string userAccent = S.Get("ui.accent", "#58A6FF");
            Color accent = userAccent.Trim().ToUpperInvariant() == "#58A6FF" ? C(pal[10]) : C(userAccent);
            Bg = bg; Edge = edge;
            Put("Bg", bg); Put("Panel", panel); Put("Border", border); Put("Input", input); Put("Hover", hover);
            Put("Accent", accent);
            // text colour that stays readable on a solid accent fill (primary buttons)
            Put("OnAccent", (0.299 * accent.R + 0.587 * accent.G + 0.114 * accent.B) > 150 ? C("#0B1220") : C("#FFFFFF"));
            Put("Sel", Color.FromArgb((byte)(IsLight ? 50 : 70), accent.R, accent.G, accent.B));
            Put("SelStrong", Color.FromArgb((byte)(IsLight ? 90 : 120), accent.R, accent.G, accent.B));
            Put("Text", text); Put("TextDim", dim); Put("Scroll", scroll); Put("Edge", edge);
            Put("Good", C(IsLight ? "#1A7F37" : "#3FB950")); Put("Warn", C(IsLight ? "#9A6700" : "#D29922")); Put("Bad", C(IsLight ? "#CF222E" : "#F85149"));

            ResourceDictionary r = Application.Current.Resources;
            r[SystemColors.ControlBrushKey] = B("Panel");
            r[SystemColors.WindowBrushKey] = B("Bg");
            r[SystemColors.ControlTextBrushKey] = B("Text");
            r[SystemColors.WindowTextBrushKey] = B("Text");
            r[SystemColors.HighlightBrushKey] = B("SelStrong");
            r[SystemColors.HighlightTextBrushKey] = B("Text");
            r[SystemColors.GrayTextBrushKey] = B("TextDim");
            r[SystemColors.InactiveSelectionHighlightBrushKey] = B("Sel");
            r[SystemColors.InactiveSelectionHighlightTextBrushKey] = B("Text");
            r[SystemColors.MenuBrushKey] = B("Panel");
            r[SystemColors.MenuTextBrushKey] = B("Text");

            string density = S.Get("ui.density", "Compact");
            int custom = S.I("ui.rowHeight", 0);
            double row = density == "Comfortable" ? 32 : density == "Standard" ? 27 : 23;
            if (custom >= 18 && custom <= 48) row = custom;
            // size control in the status bar (- 0 +): icons and rows grow or shrink together with the text
            int zoom = Math.Max(-2, Math.Min(4, S.I("ui.zoom", 0)));
            double iconPx = Math.Max(12, Math.Min(32, 16 + zoom * 4));
            r["IconPx"] = iconPx;
            row = Math.Max(18, Math.Max(row + zoom * 4, iconPx + 6));
            bool large = iconPx > 20;   // above 20 px ask Windows for its 32 px icons so they stay sharp
            if (Native.LargeIcons != large) { Native.LargeIcons = large; Icons.Clear(); }
            r["RowH"] = row;
            r["FontSz"] = (double)Math.Max(10, Math.Min(20, S.I("ui.fontSize", 13)));
            FontFamily ff;
            try { ff = new FontFamily(S.Get("ui.font", AppInfo.DefaultFont)); } catch { ff = new FontFamily(AppInfo.DefaultFont); }
            r["FontFam"] = ff;
            r["ThumbPx"] = (double)Math.Max(64, Math.Min(256, S.I("view.thumbPx", 128)));
        }
    }

    /// <summary>File tags stored in SQLite (never touches the files, so hashes stay intact).</summary>
    static class Tags
    {
        public static readonly Dictionary<string, string> Colors = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        static readonly Dictionary<string, List<string>> byPath = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);
        public static event Action Changed;
        public static readonly string[] Palette = { "#F85149", "#D29922", "#3FB950", "#58A6FF", "#A371F7", "#F778BA", "#39C5CF", "#8B949E",
                                                    "#FF8C42", "#E3B341", "#7EE787", "#00E5FF", "#7C5CFF", "#FF5FA2", "#B5E853", "#2DD4BF", "#F4A261", "#C9D1D9" };

        public static void Load()
        {
            Colors.Clear(); byPath.Clear();
            if (Db.Scalar("SELECT COUNT(*) FROM tags") == "0" && S.Get("tags.seeded", "") == "")
            {
                Db.Exec("INSERT OR IGNORE INTO tags(name,color,sort) VALUES('Urgent','#F85149',0)");
                Db.Exec("INSERT OR IGNORE INTO tags(name,color,sort) VALUES('Assets','#D29922',1)");
                Db.Exec("INSERT OR IGNORE INTO tags(name,color,sort) VALUES('Code','#58A6FF',2)");
                Db.Exec("INSERT OR IGNORE INTO tags(name,color,sort) VALUES('Review','#A371F7',3)");
                S.Set("tags.seeded", "1");
            }
            foreach (object[] r in Db.Query("SELECT name, color FROM tags ORDER BY sort, name")) Colors[(string)r[0]] = (string)r[1];
            if (Colors.Count == 0 && !Db.Ok) { Colors["Urgent"] = "#F85149"; Colors["Assets"] = "#D29922"; Colors["Code"] = "#58A6FF"; Colors["Review"] = "#A371F7"; }
            foreach (object[] r in Db.Query("SELECT path, tag FROM file_tags"))
            {
                List<string> l; string p = (string)r[0];
                if (!byPath.TryGetValue(p, out l)) { l = new List<string>(); byPath[p] = l; }
                l.Add((string)r[1]);
            }
        }

        static void Fire() { if (Changed != null) Changed(); }

        public static List<string> Of(string path)
        {
            List<string> l; return byPath.TryGetValue(path, out l) ? l : null;
        }
        public static bool Has(string path, string tag)
        {
            List<string> l = Of(path);
            return l != null && l.Any(delegate(string t) { return string.Equals(t, tag, StringComparison.OrdinalIgnoreCase); });
        }
        public static List<string> PathsOf(string tag)
        {
            List<string> res = new List<string>();
            foreach (KeyValuePair<string, List<string>> kv in byPath)
                if (kv.Value.Any(delegate(string t) { return string.Equals(t, tag, StringComparison.OrdinalIgnoreCase); })) res.Add(kv.Key);
            return res;
        }
        public static void Toggle(IEnumerable<string> paths, string tag)
        {
            List<string> ps = paths.ToList();
            bool all = ps.All(delegate(string p) { return Has(p, tag); });
            foreach (string p in ps)
            {
                List<string> l;
                if (!byPath.TryGetValue(p, out l)) { l = new List<string>(); byPath[p] = l; }
                l.RemoveAll(delegate(string t) { return string.Equals(t, tag, StringComparison.OrdinalIgnoreCase); });
                Db.Exec("DELETE FROM file_tags WHERE path=? AND tag=?", p, tag);
                if (!all) { l.Add(tag); Db.Exec("INSERT OR IGNORE INTO file_tags(path, tag) VALUES(?, ?)", p, tag); }
                if (l.Count == 0) byPath.Remove(p);
            }
            Fire();
        }
        /// <summary>Reserved marker for right-click "Mark with star". It is stored beside the tags so it follows renames and moves,
        /// but it is never registered as a tag: it does not appear in the Tags menu, the sidebar or the inspector.</summary>
        public const string Star = "\u2605star";
        public static void ToggleStar(IEnumerable<string> paths) { Toggle(paths, Star); }
        /// <summary>Colour label of a file or folder, kept like the star: beside the tags, never shown as a tag.</summary>
        public const string ColorPrefix = "\u25CFcolor=";
        public static string ColorOf(string path)
        {
            List<string> l = Of(path);
            if (l == null) return null;
            foreach (string t in l) if (t.StartsWith(ColorPrefix)) return t.Substring(ColorPrefix.Length);
            return null;
        }
        public static void SetColor(IEnumerable<string> paths, string hex)
        {
            foreach (string p in paths.ToList())
            {
                List<string> l;
                if (byPath.TryGetValue(p, out l)) { l.RemoveAll(delegate(string t) { return t.StartsWith(ColorPrefix); }); if (l.Count == 0) byPath.Remove(p); }
                Db.Exec("DELETE FROM file_tags WHERE path=? AND tag LIKE ?", p, ColorPrefix + "%");
                if (!string.IsNullOrEmpty(hex))
                {
                    if (!byPath.TryGetValue(p, out l)) { l = new List<string>(); byPath[p] = l; }
                    l.Add(ColorPrefix + hex);
                    Db.Exec("INSERT OR IGNORE INTO file_tags(path, tag) VALUES(?, ?)", p, ColorPrefix + hex);
                }
            }
            Fire();
        }
        public static void AddTag(string name, string color)
        {
            Colors[name] = color;
            Db.Exec("INSERT OR REPLACE INTO tags(name, color, sort) VALUES(?, ?, ?)", name, color, Colors.Count);
            Fire();
        }
        public static void RemoveTag(string name)
        {
            Colors.Remove(name);
            Db.Exec("DELETE FROM tags WHERE name=?", name);
            Db.Exec("DELETE FROM file_tags WHERE tag=?", name);
            foreach (string k in byPath.Keys.ToList())
            {
                byPath[k].RemoveAll(delegate(string t) { return string.Equals(t, name, StringComparison.OrdinalIgnoreCase); });
                if (byPath[k].Count == 0) byPath.Remove(k);
            }
            Fire();
        }
        /// <summary>Keeps tags attached when HyperPane itself renames or moves an item.</summary>
        public static void Moved(string oldPath, string newPath)
        {
            Undo.Record("MOVE", oldPath, newPath);   // every rename and move HyperPane does passes here, so Ctrl+Z can take it back
            List<string> l;
            if (!byPath.TryGetValue(oldPath, out l)) return;
            byPath.Remove(oldPath); byPath[newPath] = l;
            Db.Exec("UPDATE OR REPLACE file_tags SET path=? WHERE path=?", newPath, oldPath);
        }
    }

    static class Fmt
    {
        static readonly string[] units = { "B", "KB", "MB", "GB", "TB", "PB" };

        public static string Size(long b)
        {
            if (b < 0) return "";
            if (b < 1024) return b + " B";
            double v = b; int u = 0;
            while (v >= 1024 && u < units.Length - 1) { v /= 1024; u++; }
            return v.ToString(v >= 100 ? "0" : v >= 10 ? "0.0" : "0.00", CultureInfo.InvariantCulture) + " " + units[u];
        }

        public static string Age(DateTime t)
        {
            TimeSpan d = DateTime.Now - t;
            if (d.TotalSeconds < 0) return "in the future";
            if (d.TotalSeconds < 60) return "just now";
            if (d.TotalMinutes < 60) return Plural((int)d.TotalMinutes, "min");
            if (d.TotalHours < 24) return Plural((int)d.TotalHours, "hour");
            if (d.TotalDays < 7) return Plural((int)d.TotalDays, "day");
            if (d.TotalDays < 31) return Plural((int)(d.TotalDays / 7), "week");
            if (d.TotalDays < 365) return Plural((int)(d.TotalDays / 30.44), "month");
            return Plural((int)(d.TotalDays / 365.25), "year");
        }

        static string Plural(int n, string unit)
        {
            if (n < 1) n = 1;
            return n + " " + unit + (n == 1 || unit == "min" ? "" : "s") + " ago";
        }

        public static string Duration(TimeSpan t)
        {
            return t.TotalHours >= 1 ? ((int)t.TotalHours) + ":" + t.Minutes.ToString("00") + ":" + t.Seconds.ToString("00")
                                     : t.Minutes + ":" + t.Seconds.ToString("00");
        }

        /// <summary>Parses "100MB", "1.5 gb", "2048" into bytes.</summary>
        public static bool TryParseSize(string s, out long bytes)
        {
            bytes = 0; s = s.Trim().ToUpperInvariant();
            long mul = 1;
            string[] suf = { "PB", "TB", "GB", "MB", "KB", "B", "P", "T", "G", "M", "K" };
            long[] mults = { 1L << 50, 1L << 40, 1L << 30, 1L << 20, 1L << 10, 1, 1L << 50, 1L << 40, 1L << 30, 1L << 20, 1L << 10 };
            for (int i = 0; i < suf.Length; i++)
                if (s.EndsWith(suf[i])) { mul = mults[i]; s = s.Substring(0, s.Length - suf[i].Length).Trim(); break; }
            double v;
            if (!double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out v)) return false;
            bytes = (long)(v * mul); return true;
        }
    }

    static class PathUtil
    {
        public const string ThisPC = "This PC";
        public const string TagPrefix = "tag:";

        public static bool IsVirtual(string p) { return string.IsNullOrEmpty(p) || p == ThisPC || p.StartsWith(TagPrefix); }

        public static string Parent(string p)
        {
            if (IsVirtual(p)) return p == ThisPC || string.IsNullOrEmpty(p) ? null : ThisPC;
            try
            {
                string t = p.TrimEnd('\\');
                if (t.Length <= 2) return ThisPC;                       // "C:"
                if (t.StartsWith("\\\\"))
                {
                    string[] parts = t.Substring(2).Split('\\');
                    if (parts.Length <= 2) return ThisPC;               // \\server\share
                }
                int i = t.LastIndexOf('\\');
                if (i < 0) return ThisPC;
                string par = t.Substring(0, i);
                if (par.Length == 2 && par[1] == ':') par += "\\";
                return par;
            }
            catch { return ThisPC; }
        }

        public static string NameOf(string p)
        {
            if (string.IsNullOrEmpty(p) || p == ThisPC) return ThisPC;
            if (p.StartsWith(TagPrefix)) return "Tag: " + p.Substring(TagPrefix.Length);
            string t = p.TrimEnd('\\');
            if (t.Length <= 2) return t;
            int i = t.LastIndexOf('\\');
            return i < 0 ? t : t.Substring(i + 1);
        }

        public static string Norm(string p)
        {
            if (IsVirtual(p)) return string.IsNullOrEmpty(p) ? ThisPC : p;
            p = Environment.ExpandEnvironmentVariables(p.Trim().Trim('"')).Replace('/', '\\');
            if (p.Length == 2 && p[1] == ':') p += "\\";
            if (p.Length > 3 && !p.StartsWith("\\\\")) p = p.TrimEnd('\\');
            return p;
        }

        public static string Combine(string dir, string name)
        {
            return dir.EndsWith("\\") ? dir + name : dir + "\\" + name;
        }

        /// <summary>Returns a non-existing sibling name such as "file (2).txt".</summary>
        public static string Unique(string path)
        {
            if (!File.Exists(path) && !Directory.Exists(path)) return path;
            string dir = Path.GetDirectoryName(path), name = Path.GetFileNameWithoutExtension(path), ext = Path.GetExtension(path);
            if (Directory.Exists(path)) { name = Path.GetFileName(path); ext = ""; }
            for (int i = 2; i < 100000; i++)
            {
                string c = Path.Combine(dir, name + " (" + i + ")" + ext);
                if (!File.Exists(c) && !Directory.Exists(c)) return c;
            }
            return path;
        }
    }
}
