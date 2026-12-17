// HyperPane - Designed by Nadhim Al.riyami
// File model, fast enumeration, filter chips, git status, folder sizes.
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Windows.Media;

namespace HyperPane
{
    sealed class FileItem : INotifyPropertyChanged
    {
        public string Name { get; set; }
        public string FullPath;
        public bool IsDir;
        public bool IsDrive;
        public long Size = -1;          // -1 = unknown (folders)
        public long Mtime;              // FILETIME (UTC)
        public uint Attr;
        string git = "";

        public event PropertyChangedEventHandler PropertyChanged;
        void Raise(string p) { PropertyChangedEventHandler h = PropertyChanged; if (h != null) h(this, new PropertyChangedEventArgs(p)); }

        public string Path { get { return FullPath; } }
        public string Ext
        {
            get
            {
                if (IsDir) return "";
                int i = Name.LastIndexOf('.');
                return i <= 0 ? "" : Name.Substring(i + 1).ToLowerInvariant();
            }
        }
        public DateTime Modified { get { try { return Mtime > 0 ? DateTime.FromFileTime(Mtime) : DateTime.MinValue; } catch { return DateTime.MinValue; } } }
        public string SizeText { get { return Size < 0 ? "" : Fmt.Size(Size); } }
        public string AgeText { get { return Mtime > 0 ? Fmt.Age(Modified) : ""; } }
        public string ModifiedText { get { return Mtime > 0 ? Modified.ToString("yyyy-MM-dd HH:mm") : ""; } }
        public ImageSource Icon { get { return Icons.For(this); } }
        public bool IsHidden { get { return (Attr & 2) != 0; } }

        // ---- thumbnail (grid view): loaded in the background the first time a visible cell asks for it ----
        ImageSource thumb; int thumbState;       // 0 = not requested, 1 = queued, 2 = loaded
        public ImageSource Thumb
        {
            get
            {
                if (thumb != null) return thumb;
                if (thumbState == 0) { thumbState = 1; ThumbLoader.Request(this); }
                return Icon;
            }
        }
        internal void SetThumb(ImageSource img) { thumb = img; thumbState = img == null ? 2 : 2; if (img != null) Raise("Thumb"); }
        internal void ThumbDropped() { thumb = null; thumbState = 0; }

        // ---- dimensions / duration columns ----
        int metaW, metaH, metaState; double metaDur;
        public bool MetaDone { get { return metaState == 2; } }
        public long Pixels { get { return (long)metaW * metaH; } }
        public double DurationSeconds { get { return metaDur; } }
        void WantMeta() { if (metaState == 0) { if (Meta.Applies(this)) { metaState = 1; Meta.Request(this); } else metaState = 2; } }
        public string DimText { get { WantMeta(); return metaW > 0 ? metaW + " \u00D7 " + metaH : ""; } }
        public string DurText { get { WantMeta(); return metaDur > 0 ? Fmt.Duration(TimeSpan.FromSeconds(metaDur)) : ""; } }
        /// <summary>Play badge on grid thumbnails so videos stand apart from images.</summary>
        public System.Windows.Visibility VideoBadge { get { return !IsDir && ThumbLoader.IsVideo(Ext) ? System.Windows.Visibility.Visible : System.Windows.Visibility.Collapsed; } }
        /// <summary>Small coloured file-type icon in front of the name in the thumbnail grid (Settings: view.extIcons).</summary>
        public ImageSource TypeIcon { get { return IsDir || IsDrive ? null : ExtIcons.For(Ext); } }
        public System.Windows.Visibility TypeIconVis { get { return !IsDir && !IsDrive && ExtIcons.Enabled ? System.Windows.Visibility.Visible : System.Windows.Visibility.Collapsed; } }
        internal void SetMeta(int w, int h, double dur)
        {
            metaW = w; metaH = h; metaDur = dur; metaState = 2;
            if (w > 0) Raise("DimText");
            if (dur > 0) Raise("DurText");
        }
        /// <summary>Folder the flat / search listing started from; FolderText is shown relative to it.</summary>
        public string BaseDir;
        public string FolderText
        {
            get
            {
                try
                {
                    string dir = System.IO.Path.GetDirectoryName(FullPath) ?? "";
                    if (BaseDir != null && dir.Length >= BaseDir.TrimEnd('\\').Length) { string rel = dir.Substring(BaseDir.TrimEnd('\\').Length).Trim('\\'); return rel.Length == 0 ? "." : rel; }
                    return dir;
                }
                catch { return ""; }
            }
        }
        public double RowOpacity { get { return IsHidden ? 0.55 : 1.0; } }
        public string Chevron { get { return IsDir ? "›" : ""; } }

        public string Git
        {
            get { return git; }
            set { if (git != value) { git = value; Raise("Git"); Raise("GitBrush"); } }
        }
        public Brush GitBrush
        {
            get
            {
                switch (git)
                {
                    case "M": return Theme.B("Warn");
                    case "S": return Theme.B("Good");
                    case "U": return Theme.B("TextDim");
                    case "!": return Theme.B("Bad");
                    default: return Theme.B("Good");
                }
            }
        }
        public string GitTip
        {
            get
            {
                switch (git)
                {
                    case "M": return "Modified"; case "S": return "Staged"; case "U": return "Untracked";
                    case "!": return "Conflict"; case "✓": return "Clean"; default: return null;
                }
            }
        }

        public List<Brush> TagDots
        {
            get
            {
                List<string> t = Tags.Of(FullPath);
                if (t == null) return null;
                List<Brush> l = new List<Brush>();
                foreach (string name in t)
                {
                    if (string.Equals(name, Tags.Star, StringComparison.OrdinalIgnoreCase)) continue;   // shown as a star instead of a dot
                    if (name.StartsWith(Tags.ColorPrefix)) continue;                                     // shown as a colour behind the name
                    string c; if (!Tags.Colors.TryGetValue(name, out c)) c = "#8B949E";
                    SolidColorBrush b = new SolidColorBrush(Theme.C(c)); b.Freeze(); l.Add(b);
                }
                return l;
            }
        }

        public void SetSize(long s) { Size = s; Raise("SizeText"); }
        // Size column bar: this item's size as a share of the largest item in the list (0..1)
        // Inline folder expand (details table): how deep this row sits and whether it can be opened in place
        public int Depth; public bool CanExpand, Expanded; public double TwistyW;
        public System.Windows.Thickness Indent { get { return new System.Windows.Thickness(Depth * 16, 0, 0, 0); } }
        public string Twisty { get { return CanExpand ? (Expanded ? "\u25BC" : "\u25B6") : ""; } }
        public double TwistyWidth { get { return TwistyW; } }
        double sizeFrac;
        public double SizeFrac { get { return sizeFrac; } }
        internal void SetSizeFrac(double v) { if (Math.Abs(v - sizeFrac) < 0.002) return; sizeFrac = v; Raise("SizeFrac"); }
        public void RefreshTags() { Raise("TagDots"); Raise("StarVis"); Raise("ColorBack"); }
        /// <summary>Soft colour behind the name for items given a colour label (right-click, Colour).</summary>
        public Brush ColorBack
        {
            get
            {
                string hex = Tags.ColorOf(FullPath);
                if (hex == null) return null;
                try { Color k = Theme.C(hex); SolidColorBrush cb = new SolidColorBrush(Color.FromArgb(120, k.R, k.G, k.B)); cb.Freeze(); return cb; }
                catch { return null; }
            }
        }
        /// <summary>Gold star on files marked from the right-click menu.</summary>
        public System.Windows.Visibility StarVis { get { return Tags.Has(FullPath, Tags.Star) ? System.Windows.Visibility.Visible : System.Windows.Visibility.Collapsed; } }

        public static FileItem FromPath(string path)
        {
            try
            {
                FileItem f = new FileItem();
                f.FullPath = path;
                if (Directory.Exists(path))
                {
                    DirectoryInfo d = new DirectoryInfo(path);
                    f.Name = d.Name; f.IsDir = true; f.Mtime = d.LastWriteTime.ToFileTime(); f.Attr = (uint)d.Attributes;
                    return f;
                }
                FileInfo fi = new FileInfo(path);
                if (!fi.Exists) return null;
                f.Name = fi.Name; f.Size = fi.Length; f.Mtime = fi.LastWriteTime.ToFileTime(); f.Attr = (uint)fi.Attributes;
                return f;
            }
            catch { return null; }
        }
    }

    static class Icons
    {
        static readonly Dictionary<string, ImageSource> cache = new Dictionary<string, ImageSource>(StringComparer.OrdinalIgnoreCase);
        static readonly HashSet<string> perFile = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "exe", "lnk", "ico", "url", "cur" };

        // Must be called on the UI thread (it is: WPF bindings pull it for visible rows only).
        public static ImageSource For(FileItem f)
        {
            string key;
            bool useAttr = true;
            if (f.IsDrive) { key = f.FullPath; useAttr = false; }
            else if (f.IsDir) key = "<dir>";
            else
            {
                string ext = f.Ext;
                if (perFile.Contains(ext)) { key = f.FullPath; useAttr = false; }
                else key = "." + ext;
            }
            ImageSource img;
            if (cache.TryGetValue(key, out img)) return img;
            img = Native.GetIcon(useAttr ? (f.IsDir ? "folder" : "x" + key) : f.FullPath, f.IsDir, useAttr);
            if (cache.Count > 4000) cache.Clear();
            cache[key] = img;
            return img;
        }
        public static void Clear() { cache.Clear(); }
        public static int Count { get { return cache.Count; } }
    }

    static class Lister
    {
        public const int FlatCap = 400000;

        public static List<FileItem> List(string dir, bool showHidden, CancellationToken ct)
        {
            List<FileItem> res = new List<FileItem>(256);
            if (string.IsNullOrEmpty(dir) || dir == PathUtil.ThisPC) return Drives();
            ArchiveFs.EnsureLevel(dir, ct);   // inside an archive: unpack just this folder's files first
            if (dir.StartsWith(PathUtil.TagPrefix))
            {
                foreach (string p in Tags.PathsOf(dir.Substring(PathUtil.TagPrefix.Length)))
                {
                    FileItem f = FileItem.FromPath(p);
                    if (f != null) res.Add(f);
                }
                return res;
            }
            Enumerate(dir, showHidden, ct, res, null);
            return res;
        }

        /// <summary>Recursive "flatten folder" listing. progress receives the running count.</summary>
        public static List<FileItem> ListFlat(string dir, bool showHidden, CancellationToken ct, Action<int> progress)
        {
            List<FileItem> res = new List<FileItem>(4096);
            Stack<string> todo = new Stack<string>();
            todo.Push(dir);
            List<string> sub = new List<string>();
            int lastReport = 0;
            while (todo.Count > 0 && !ct.IsCancellationRequested && res.Count < FlatCap)
            {
                sub.Clear();
                int before = res.Count;
                Enumerate(todo.Pop(), showHidden, ct, res, sub);
                for (int i = before; i < res.Count; i++) res[i].BaseDir = dir;
                for (int i = sub.Count - 1; i >= 0; i--) todo.Push(sub[i]);
                if (progress != null && res.Count - lastReport > 5000) { lastReport = res.Count; progress(res.Count); }
            }
            return res;
        }

        // When subDirs != null we are flattening: folders are queued, only files are added.
        static void Enumerate(string dir, bool showHidden, CancellationToken ct, List<FileItem> res, List<string> subDirs)
        {
            string baseDir = dir.EndsWith("\\") ? dir : dir + "\\";
            string pattern = baseDir + "*";
            if (pattern.Length >= 248 && !pattern.StartsWith("\\\\?\\"))
                pattern = pattern.StartsWith("\\\\") ? "\\\\?\\UNC\\" + pattern.Substring(2) : "\\\\?\\" + pattern;
            Native.WIN32_FIND_DATA fd;
            IntPtr h = Native.FindFirstFileExW(pattern, Native.FindExInfoBasic, out fd, 0, IntPtr.Zero, Native.FIND_FIRST_EX_LARGE_FETCH);
            if (h == Native.INVALID_HANDLE) return;
            try
            {
                int n = 0;
                do
                {
                    if ((++n & 0xFFF) == 0 && ct.IsCancellationRequested) return;
                    string name = fd.cFileName;
                    if (name == "." || name == "..") continue;
                    uint a = fd.dwFileAttributes;
                    if (!showHidden && (a & 2) != 0) continue;
                    bool isDir = (a & 0x10) != 0;
                    if (subDirs != null && isDir)
                    {
                        if ((a & 0x400) == 0) subDirs.Add(baseDir + name);   // do not follow reparse points
                        continue;
                    }
                    FileItem f = new FileItem();
                    f.Name = name;
                    f.FullPath = baseDir + name;
                    f.IsDir = isDir;
                    f.Attr = a;
                    f.Mtime = fd.ftLastWriteTime;
                    if (!isDir) f.Size = ((long)fd.nFileSizeHigh << 32) | fd.nFileSizeLow;
                    res.Add(f);
                }
                while (Native.FindNextFileW(h, out fd));
            }
            finally { Native.FindClose(h); }
        }

        public static List<FileItem> Drives()
        {
            List<FileItem> res = new List<FileItem>();
            foreach (DriveInfo d in DriveInfo.GetDrives())
            {
                try
                {
                    FileItem f = new FileItem();
                    f.FullPath = d.Name; f.IsDir = true; f.IsDrive = true;
                    string label = "";
                    if (d.IsReady) { label = d.VolumeLabel; f.Size = d.TotalSize; }
                    if (string.IsNullOrEmpty(label)) label = d.DriveType == DriveType.Fixed ? "Local Disk" : d.DriveType.ToString();
                    f.Name = label + " (" + d.Name.TrimEnd('\\') + ")";
                    res.Add(f);
                }
                catch { }
            }
            return res;
        }

        public static void Sort(List<FileItem> items, string col, bool desc)
        {
            Comparison<FileItem> cmp;
            switch (col)
            {
                case "Size": cmp = delegate(FileItem a, FileItem b) { int c = a.Size.CompareTo(b.Size); return c != 0 ? c : Native.StrCmpLogicalW(a.Name, b.Name); }; break;
                case "Age":
                case "Modified": cmp = delegate(FileItem a, FileItem b) { int c = a.Mtime.CompareTo(b.Mtime); return c != 0 ? c : Native.StrCmpLogicalW(a.Name, b.Name); }; break;
                case "Folder": cmp = delegate(FileItem a, FileItem b) { int c = Native.StrCmpLogicalW(a.FolderText, b.FolderText); return c != 0 ? c : Native.StrCmpLogicalW(a.Name, b.Name); }; break;
                case "Dimensions": cmp = delegate(FileItem a, FileItem b) { int c = a.Pixels.CompareTo(b.Pixels); return c != 0 ? c : Native.StrCmpLogicalW(a.Name, b.Name); }; break;
                case "Duration": cmp = delegate(FileItem a, FileItem b) { int c = a.DurationSeconds.CompareTo(b.DurationSeconds); return c != 0 ? c : Native.StrCmpLogicalW(a.Name, b.Name); }; break;
                case "Ext": cmp = delegate(FileItem a, FileItem b) { int c = string.CompareOrdinal(a.Ext, b.Ext); return c != 0 ? c : Native.StrCmpLogicalW(a.Name, b.Name); }; break;
                case "Git": cmp = delegate(FileItem a, FileItem b) { int c = string.CompareOrdinal(a.Git, b.Git); return c != 0 ? c : Native.StrCmpLogicalW(a.Name, b.Name); }; break;
                default: cmp = delegate(FileItem a, FileItem b) { return Native.StrCmpLogicalW(a.Name, b.Name); }; break;
            }
            int sign = desc ? -1 : 1;
            bool foldersFirst = S.B("view.foldersFirst", true);    // off = folders and files mixed, like Finder
            items.Sort(delegate(FileItem a, FileItem b)
            {
                if (foldersFirst && a.IsDir != b.IsDir) return a.IsDir ? -1 : 1;
                return sign * cmp(a, b);
            });
        }
    }

    /// <summary>Parsed filter chips: ext:png,fbx  size:>100MB  modified:today  tag:urgent  type:dir  plus free text / regex.</summary>
    sealed class FilterSpec
    {
        public List<string> Chips = new List<string>();
        public string Text = "";
        public bool UseRegex;

        HashSet<string> exts; List<string> tags; List<string> names = new List<string>();
        long sizeMin = -1, sizeMax = -1; DateTime dateMin = DateTime.MinValue, dateMax = DateTime.MaxValue;
        bool dateSet; int typeMode; Regex regex; bool compiled;

        public bool IsEmpty { get { return Chips.Count == 0 && string.IsNullOrEmpty(Text); } }
        public bool NeedsTags { get { Compile(); return tags != null; } }

        public FilterSpec Clone()
        {
            FilterSpec f = new FilterSpec(); f.Chips = new List<string>(Chips); f.Text = Text; f.UseRegex = UseRegex; return f;
        }

        /// <summary>".mp3", "*.png" or ".mp3,.png" typed directly count as extension filters.</summary>
        public static bool IsExtToken(string token)
        {
            string t = token.Trim().TrimStart('*');
            if (t.Length < 2 || t[0] != '.') return false;
            foreach (string part in t.Split(',', ';', '|'))
            {
                string e = part.Trim().TrimStart('*').TrimStart('.');
                if (e.Length == 0 || e.Length > 12) return false;
                foreach (char c in e) if (!char.IsLetterOrDigit(c) && c != '_' && c != '-') return false;
            }
            return true;
        }

        void AddExts(string v)
        {
            if (exts == null) exts = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (string e in v.Split(',', ';', '|')) { string x = e.Trim().TrimStart('*').TrimStart('.'); if (x.Length > 0) exts.Add(x); }
        }

        public static bool IsChip(string token)
        {
            if (IsExtToken(token)) return true;
            int i = token.IndexOf(':');
            if (i <= 0 || i == token.Length - 1) return false;
            string k = token.Substring(0, i).ToLowerInvariant();
            return k == "ext" || k == "size" || k == "modified" || k == "tag" || k == "type" || k == "name" || k == "regex";
        }

        void Compile()
        {
            if (compiled) return;
            compiled = true;
            foreach (string chip in Chips) AddChip(chip);
            if (!string.IsNullOrEmpty(Text))
            {
                if (UseRegex) { try { regex = new Regex(Text, RegexOptions.IgnoreCase | RegexOptions.CultureInvariant); } catch { } }
                else
                {
                    foreach (string tok in Text.Split(new char[] { ' ' }, StringSplitOptions.RemoveEmptyEntries))
                    {
                        if (IsChip(tok)) AddChip(tok); else names.Add(tok);
                    }
                }
            }
        }

        void AddChip(string chip)
        {
                if (IsExtToken(chip)) { AddExts(chip); return; }
                int i = chip.IndexOf(':');
                string k = i > 0 ? chip.Substring(0, i).ToLowerInvariant() : "name";
                string v = i > 0 ? chip.Substring(i + 1).Trim() : chip;
                try
                {
                    if (k == "ext") AddExts(v);
                    else if (k == "tag") { if (tags == null) tags = new List<string>(); tags.Add(v); }
                    else if (k == "type") typeMode = v.StartsWith("d", StringComparison.OrdinalIgnoreCase) || v.StartsWith("fo", StringComparison.OrdinalIgnoreCase) ? 1 : 2;
                    else if (k == "size") ParseSize(v);
                    else if (k == "modified") ParseDate(v);
                    else if (k == "regex") regex = new Regex(v, RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
                    else names.Add(v);
                }
                catch { }
        }

        void ParseSize(string v)
        {
            long b;
            if (v.Contains(".."))
            {
                string[] p = v.Split(new string[] { ".." }, StringSplitOptions.None);
                if (Fmt.TryParseSize(p[0], out b)) sizeMin = b;
                if (Fmt.TryParseSize(p[1], out b)) sizeMax = b;
                return;
            }
            string op = v.StartsWith(">=") || v.StartsWith("<=") ? v.Substring(0, 2) : (v.StartsWith(">") || v.StartsWith("<") || v.StartsWith("=")) ? v.Substring(0, 1) : "";
            if (!Fmt.TryParseSize(v.Substring(op.Length), out b)) return;
            if (op == ">") sizeMin = b + 1; else if (op == ">=") sizeMin = b;
            else if (op == "<") sizeMax = b - 1; else if (op == "<=") sizeMax = b;
            else { sizeMin = (long)(b * 0.95); sizeMax = (long)(b * 1.05); }
        }

        void ParseDate(string v)
        {
            DateTime today = DateTime.Today; string l = v.ToLowerInvariant();
            dateSet = true;
            if (l == "today") dateMin = today;
            else if (l == "yesterday") { dateMin = today.AddDays(-1); dateMax = today; }
            else if (l == "week" || l == "thisweek") dateMin = today.AddDays(-7);
            else if (l == "month" || l == "thismonth") dateMin = today.AddDays(-31);
            else if (l == "year" || l == "thisyear") dateMin = today.AddDays(-365);
            else
            {
                string op = l.StartsWith(">") || l.StartsWith("<") ? l.Substring(0, 1) : "";
                string rest = l.Substring(op.Length);
                DateTime d; int days;
                if (rest.EndsWith("d") && int.TryParse(rest.TrimEnd('d'), out days))
                {
                    // modified:<7d = within the last 7 days, modified:>30d = older than 30 days
                    if (op == ">") dateMax = DateTime.Now.AddDays(-days); else dateMin = DateTime.Now.AddDays(-days);
                }
                else if (DateTime.TryParse(rest, out d))
                {
                    if (op == ">") dateMin = d; else if (op == "<") dateMax = d; else { dateMin = d.Date; dateMax = d.Date.AddDays(1); }
                }
                else dateSet = false;
            }
        }

        public bool Match(FileItem f)
        {
            Compile();
            if (typeMode == 1 && !f.IsDir) return false;
            if (typeMode == 2 && f.IsDir) return false;
            if (exts != null && (f.IsDir || !exts.Contains(f.Ext))) return false;
            if (sizeMin >= 0 && (f.IsDir || f.Size < sizeMin)) return false;
            if (sizeMax >= 0 && (f.IsDir || f.Size > sizeMax)) return false;
            if (dateSet) { DateTime m = f.Modified; if (m < dateMin || m > dateMax) return false; }
            for (int i = 0; i < names.Count; i++)
                if (f.Name.IndexOf(names[i], StringComparison.OrdinalIgnoreCase) < 0) return false;
            if (regex != null && !regex.IsMatch(f.Name)) return false;
            if (tags != null)
            {
                foreach (string t in tags) if (!Tags.Has(f.FullPath, t)) return false;
            }
            return true;
        }
    }

    static class GitInfo
    {
        static bool? available;

        public static string FindRoot(string dir)
        {
            try
            {
                if (PathUtil.IsVirtual(dir)) return null;
                DirectoryInfo d = new DirectoryInfo(dir);
                for (int depth = 0; d != null && depth < 40; depth++, d = d.Parent)
                {
                    string g = Path.Combine(d.FullName, ".git");
                    if (Directory.Exists(g) || File.Exists(g)) return d.FullName;
                }
            }
            catch { }
            return null;
        }

        /// <summary>Returns status per top-level entry name of "dir" (M/S/U/!), or null when not a repo / git missing.</summary>
        public static Dictionary<string, string> StatusFor(string dir)
        {
            if (available == false) return null;
            string root = FindRoot(dir);
            if (root == null) return null;
            try
            {
                ProcessStartInfo psi = new ProcessStartInfo("git", "-c core.quotepath=false status --porcelain=v1 -z -unormal");
                psi.WorkingDirectory = root; psi.UseShellExecute = false; psi.CreateNoWindow = true;
                psi.RedirectStandardOutput = true; psi.StandardOutputEncoding = Encoding.UTF8;
                using (Process p = Process.Start(psi))
                {
                    string outp = p.StandardOutput.ReadToEnd();
                    if (!p.WaitForExit(8000)) { try { p.Kill(); } catch { } return null; }
                    available = true;
                    Dictionary<string, string> res = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                    string rel = dir.Length > root.Length ? dir.Substring(root.Length).Trim('\\').Replace('\\', '/') + "/" : "";
                    string[] parts = outp.Split('\0');
                    for (int i = 0; i < parts.Length; i++)
                    {
                        string e = parts[i];
                        if (e.Length < 4) continue;
                        char x = e[0], y = e[1];
                        string path = e.Substring(3);
                        if (x == 'R' || x == 'C') i++;   // rename/copy carries the original path as an extra field
                        string code = (x == '?' && y == '?') ? "U" : (x == 'U' || y == 'U' || (x == 'A' && y == 'A') || (x == 'D' && y == 'D')) ? "!" : (y != ' ') ? "M" : "S";
                        if (rel.Length > 0 && !path.StartsWith(rel, StringComparison.OrdinalIgnoreCase)) continue;
                        string tail = path.Substring(rel.Length).TrimEnd('/');
                        int slash = tail.IndexOf('/');
                        string top = slash >= 0 ? tail.Substring(0, slash) : tail;
                        if (top.Length == 0) continue;
                        string old;
                        if (!res.TryGetValue(top, out old) || Rank(code) > Rank(old)) res[top] = code;
                    }
                    return res;
                }
            }
            catch { available = false; return null; }
        }

        static int Rank(string c) { return c == "!" ? 4 : c == "M" ? 3 : c == "S" ? 2 : 1; }
    }

    /// <summary>Background folder-size calculator with a small cache.</summary>
    static class FolderSizer
    {
        static readonly Dictionary<string, long> cache = new Dictionary<string, long>(StringComparer.OrdinalIgnoreCase);

        public static long Measure(string dir, CancellationToken ct)
        {
            long total = 0;
            Stack<string> todo = new Stack<string>(); todo.Push(dir);
            while (todo.Count > 0 && !ct.IsCancellationRequested)
            {
                string d = todo.Pop();
                string pattern = (d.EndsWith("\\") ? d : d + "\\") + "*";
                Native.WIN32_FIND_DATA fd;
                IntPtr h = Native.FindFirstFileExW(pattern, Native.FindExInfoBasic, out fd, 0, IntPtr.Zero, Native.FIND_FIRST_EX_LARGE_FETCH);
                if (h == Native.INVALID_HANDLE) continue;
                try
                {
                    do
                    {
                        string n = fd.cFileName;
                        if (n == "." || n == "..") continue;
                        if ((fd.dwFileAttributes & 0x10) != 0)
                        {
                            if ((fd.dwFileAttributes & 0x400) == 0) todo.Push((d.EndsWith("\\") ? d : d + "\\") + n);
                        }
                        else total += ((long)fd.nFileSizeHigh << 32) | fd.nFileSizeLow;
                    }
                    while (Native.FindNextFileW(h, out fd));
                }
                finally { Native.FindClose(h); }
            }
            return total;
        }

        public static bool TryGet(string dir, out long size) { lock (cache) return cache.TryGetValue(dir, out size); }
        public static void Put(string dir, long size) { lock (cache) { if (cache.Count > 20000) cache.Clear(); cache[dir] = size; } }
        public static void Clear() { lock (cache) cache.Clear(); }
    }
}
