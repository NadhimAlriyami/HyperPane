// HyperPane - Designed by Nadhim Al.riyami
// Browse inside archives. Opening a .zip / .7z / .rar / .tar shows it like a folder. Only the folder you are
// looking at is unpacked (into HyperPane's own cache), so thumbnails, Quick Look and dragging files out all work
// on real files, and a huge archive is never extracted as a whole. The view is read-only: nothing is written
// back into the archive.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using System.Threading;

namespace HyperPane
{
    static class ArchiveFs
    {
        static readonly HashSet<string> Exts = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "zip", "7z", "rar", "tar", "tgz", "gz", "bz2", "tbz2", "xz", "txz" };

        sealed class Mount
        {
            public string Archive, Root;
            public List<string> Entries;                       // names with '/' separators; folders end with '/'
            public readonly HashSet<string> Done = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        }
        static readonly Dictionary<string, Mount> mounts = new Dictionary<string, Mount>(StringComparer.OrdinalIgnoreCase);   // by holder folder
        static bool trimmed;

        public static bool Enabled { get { return S.B("ops.browseArchives", true); } }
        public static bool IsArchive(FileItem f) { return f != null && !f.IsDir && !f.IsDrive && Enabled && Exts.Contains(f.Ext); }

        static string CacheRoot { get { return Path.Combine(Db.DataDir ?? Path.GetTempPath(), "archives"); } }
        public static bool IsInside(string dir) { return !string.IsNullOrEmpty(dir) && dir.StartsWith(CacheRoot + "\\", StringComparison.OrdinalIgnoreCase); }

        /// <summary>Returns the folder that stands for the archive (created if needed), or null if it cannot be opened.</summary>
        public static string MountArchive(string archive)
        {
            try
            {
                FileInfo fi = new FileInfo(archive);
                if (!fi.Exists) return null;
                string key;
                using (MD5 md5 = MD5.Create())
                    key = BitConverter.ToString(md5.ComputeHash(Encoding.UTF8.GetBytes(archive.ToLowerInvariant() + "|" + fi.Length + "|" + fi.LastWriteTimeUtc.Ticks))).Replace("-", "").Substring(0, 16);
                if (!trimmed) { trimmed = true; Trim(key); }
                string holder = Path.Combine(CacheRoot, key);
                string root = Path.Combine(holder, fi.Name);
                Directory.CreateDirectory(root);
                File.WriteAllText(Path.Combine(holder, "source.txt"), archive, Encoding.UTF8);
                Directory.SetLastWriteTime(holder, DateTime.Now);
                return root;
            }
            catch (Exception ex) { Log.Error("archive-mount", ex); return null; }
        }

        /// <summary>Removes unpacked copies that have not been opened for three days.</summary>
        static void Trim(string keep)
        {
            try
            {
                if (!Directory.Exists(CacheRoot)) return;
                foreach (string d in Directory.GetDirectories(CacheRoot))
                {
                    try
                    {
                        if (string.Equals(Path.GetFileName(d), keep, StringComparison.OrdinalIgnoreCase)) continue;
                        if ((DateTime.Now - Directory.GetLastWriteTime(d)).TotalDays > 3) Directory.Delete(d, true);
                    }
                    catch { }
                }
            }
            catch { }
        }

        /// <summary>Splits a cache path into its mount and the path inside the archive ("" = top level).</summary>
        static Mount Find(string dir, out string rel)
        {
            rel = "";
            if (!IsInside(dir)) return null;
            string rest = dir.Substring(CacheRoot.Length + 1).TrimEnd('\\');
            string[] parts = rest.Split('\\');
            if (parts.Length < 2) return null;                 // the holder folder itself
            string holder = Path.Combine(CacheRoot, parts[0]);
            Mount m;
            lock (mounts)
            {
                if (!mounts.TryGetValue(holder, out m))
                {
                    string src = Path.Combine(holder, "source.txt");
                    if (!File.Exists(src)) return null;
                    m = new Mount(); m.Archive = File.ReadAllText(src, Encoding.UTF8).Trim(); m.Root = Path.Combine(holder, parts[1]);
                    mounts[holder] = m;
                }
            }
            rel = parts.Length > 2 ? string.Join("\\", parts, 2, parts.Length - 2) : "";
            return m;
        }

        /// <summary>The archive file a cache folder belongs to, or null for a normal folder.</summary>
        public static string ArchiveOf(string dir) { string rel; Mount m = Find(dir, out rel); return m == null ? null : m.Archive; }
        /// <summary>The archive file, but only when dir is the top level of that archive (used for "go up").</summary>
        public static string ArchiveAtRoot(string dir) { string rel; Mount m = Find(dir, out rel); return m != null && rel.Length == 0 ? m.Archive : null; }

        /// <summary>Called before a folder is listed: unpacks the files that sit directly in this archive folder and creates its subfolders.</summary>
        public static void EnsureLevel(string dir, CancellationToken ct)
        {
            string rel; Mount m = Find(dir, out rel);
            if (m == null) return;
            lock (m)
            {
                if (m.Done.Contains(rel)) return;
                try
                {
                    if (!File.Exists(m.Archive)) return;
                    bool zip = m.Archive.EndsWith(".zip", StringComparison.OrdinalIgnoreCase);
                    if (zip) LevelZip(m, rel, ct); else LevelTar(m, rel, ct);
                    if (!ct.IsCancellationRequested) m.Done.Add(rel);
                }
                catch (Exception ex) { Log.Error("archive-level", ex); }
            }
        }

        /// <summary>Entry name -> what it is at this level. Returns null when the entry is not directly in "prefix".</summary>
        static string Child(string name, string prefix, out bool isDir)
        {
            isDir = false;
            string n = name.Replace('\\', '/');
            while (n.StartsWith("./")) n = n.Substring(2);
            if (n.Length == 0 || n.StartsWith("/") || n.Contains("../") || n == ".." || n.EndsWith("/..") || n.Contains(":")) return null;   // never leave the cache folder
            if (!n.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)) return null;
            string rest = n.Substring(prefix.Length);
            if (rest.Length == 0) return null;
            int i = rest.IndexOf('/');
            if (i >= 0) { isDir = true; return rest.Substring(0, i); }
            return rest;
        }

        static void LevelZip(Mount m, string rel, CancellationToken ct)
        {
            string prefix = rel.Length == 0 ? "" : rel.Replace('\\', '/') + "/";
            string target = rel.Length == 0 ? m.Root : Path.Combine(m.Root, rel);
            Directory.CreateDirectory(target);
            using (FileStream fs = new FileStream(m.Archive, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
            using (ZipArchive z = new ZipArchive(fs, ZipArchiveMode.Read))
            {
                foreach (ZipArchiveEntry e in z.Entries)
                {
                    if (ct.IsCancellationRequested) return;
                    bool isDir; string child = Child(e.FullName, prefix, out isDir);
                    if (child == null || child.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0) continue;
                    string to = Path.Combine(target, child);
                    try
                    {
                        if (isDir) { if (!Directory.Exists(to)) Directory.CreateDirectory(to); continue; }
                        if (File.Exists(to) && new FileInfo(to).Length == e.Length) continue;
                        e.ExtractToFile(to, true);
                    }
                    catch (Exception ex) { Log.Error("archive-zip", ex); }
                }
            }
        }

        // .7z / .rar / .tar and friends go through tar.exe, which is part of Windows 10 and 11
        static string TarExe { get { return Path.Combine(Environment.SystemDirectory, "tar.exe"); } }

        static string RunTar(string args, bool capture)
        {
            ProcessStartInfo psi = new ProcessStartInfo(TarExe, args);
            psi.UseShellExecute = false; psi.CreateNoWindow = true; psi.RedirectStandardOutput = capture;
            if (capture) psi.StandardOutputEncoding = Encoding.Default;
            using (Process p = Process.Start(psi))
            {
                string o = capture ? p.StandardOutput.ReadToEnd() : "";
                p.WaitForExit();
                return o;
            }
        }

        static void LevelTar(Mount m, string rel, CancellationToken ct)
        {
            if (!File.Exists(TarExe)) return;
            if (m.Entries == null)
            {
                List<string> names = new List<string>();
                foreach (string line in RunTar("-tf \"" + m.Archive + "\"", true).Split(new char[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries)) names.Add(line);
                m.Entries = names;
            }
            string prefix = rel.Length == 0 ? "" : rel.Replace('\\', '/') + "/";
            string target = rel.Length == 0 ? m.Root : Path.Combine(m.Root, rel);
            Directory.CreateDirectory(target);
            List<string> want = new List<string>();
            foreach (string name in m.Entries)
            {
                if (ct.IsCancellationRequested) return;
                bool isDir; string child = Child(name, prefix, out isDir);
                if (child == null || child.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0) continue;
                string to = Path.Combine(target, child);
                if (isDir || name.EndsWith("/")) { try { if (!Directory.Exists(to)) Directory.CreateDirectory(to); } catch { } continue; }
                if (!File.Exists(to)) want.Add(name);
            }
            // extract in small batches so the command line never gets too long
            StringBuilder sb = new StringBuilder(); int count = 0;
            for (int i = 0; i <= want.Count; i++)
            {
                if (ct.IsCancellationRequested) return;
                if (i < want.Count) { sb.Append(" \"").Append(want[i].Replace("\"", "")).Append('"'); count++; }
                if (count > 0 && (i == want.Count || count >= 40 || sb.Length > 6000))
                {
                    try { RunTar("-xf \"" + m.Archive + "\" -C \"" + m.Root + "\"" + sb, false); } catch (Exception ex) { Log.Error("archive-tar", ex); }
                    sb.Clear(); count = 0;
                }
            }
        }
    }
}
