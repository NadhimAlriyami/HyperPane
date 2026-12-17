// HyperPane - Designed by Nadhim Al.riyami
// Optional timed backup (OFF by default). Keeps one mirror of each chosen folder plus a capped history of the versions it replaced.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Windows;

namespace HyperPane
{
    static class AutoBackup
    {
        static System.Threading.Timer timer;
        static volatile bool running;
        static DateTime lastRun = DateTime.MinValue;
        public static string Status = "";

        static readonly HashSet<string> SkipDirs = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        { "Library", "Temp", "obj", "bin", "Logs", "Builds", "Build", "node_modules", ".git", ".vs", "__pycache__", ".idea" };

        public static void Start()
        {
            timer = new System.Threading.Timer(delegate { Tick(); }, null, 90000, 60000);
        }

        static void Tick()
        {
            try
            {
                if (running || !S.B("backup.enabled", false)) return;
                int mins = Math.Max(5, S.I("backup.minutes", 30));
                if ((DateTime.Now - lastRun).TotalMinutes < mins) return;
                lastRun = DateTime.Now;
                Run(false, null);
            }
            catch { }
        }

        sealed class Job { public string Src, Name, Cur, History; }

        /// <summary>The folders to back up with where they go, or null and an explanation.</summary>
        static List<Job> Plan(out string root, out string error)
        {
            root = null; error = null;
            string dest = S.Get("backup.dest", "").Trim();
            List<string> srcs = S.Get("backup.sources", "").Split(';').Select(delegate(string x) { return x.Trim().TrimEnd('\\'); }).Where(delegate(string x) { return x.Length > 0 && Directory.Exists(x); }).ToList();
            if (srcs.Count == 0 || dest.Length == 0) { error = "Choose the folders to back up and a backup folder in Settings first."; return null; }
            if (!Directory.Exists(System.IO.Path.GetPathRoot(dest))) { error = "The backup drive is not connected."; return null; }
            root = System.IO.Path.Combine(dest, "HyperPane Backup");
            List<Job> jobs = new List<Job>(); HashSet<string> names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (string s in srcs)
            {
                if (dest.StartsWith(s, StringComparison.OrdinalIgnoreCase) || s.StartsWith(dest.TrimEnd('\\'), StringComparison.OrdinalIgnoreCase)) { error = "The backup folder must be outside the folders being backed up."; return null; }
                string name = System.IO.Path.GetFileName(s); if (name.Length == 0) name = s.Replace(":", "").Replace("\\", "_");
                string n = name; int k = 2; while (!names.Add(n)) n = name + "_" + k++;
                Job j = new Job(); j.Src = s; j.Name = n; j.Cur = System.IO.Path.Combine(root, n, "Current"); j.History = System.IO.Path.Combine(root, n, "History");
                jobs.Add(j);
            }
            return jobs;
        }

        public static void Run(bool manual, Action<string> report)
        {
            if (running) { if (report != null) report("A backup is already running."); return; }
            running = true;
            Thread t = new Thread(delegate()
            {
                string msg;
                try { msg = Execute(manual); }
                catch (Exception ex) { Log.Error("backup", ex); msg = "Backup failed: " + ex.Message; }
                running = false;
                Status = DateTime.Now.ToString("yyyy-MM-dd HH:mm") + "  " + msg;
                if (report != null) report(msg);
            });
            t.IsBackground = true; t.Priority = ThreadPriority.BelowNormal; t.Start();
        }

        static string Execute(bool manual)
        {
            string root, error;
            List<Job> jobs = Plan(out root, out error);
            if (jobs == null) return manual ? error : "";
            long freeBytes = 0;
            try { freeBytes = new DriveInfo(System.IO.Path.GetPathRoot(root)).AvailableFreeSpace; } catch { }
            if (freeBytes > 0 && freeBytes < 3L * 1024 * 1024 * 1024) return "Backup skipped: less than 3 GB free on the backup drive.";
            long maxFile = (long)Math.Max(1, S.I("backup.maxFileMB", 500)) * 1024 * 1024;
            string stamp = DateTime.Now.ToString("yyyy-MM-dd_HH-mm-ss");
            int added = 0, changed = 0, removed = 0, skippedJobs = 0; long bytes = 0;
            foreach (Job j in jobs)
            {
                if (!Directory.Exists(j.Cur) && !manual) { skippedJobs++; continue; }   // the first copy is always started by hand
                Directory.CreateDirectory(j.Cur);
                string hist = System.IO.Path.Combine(j.History, stamp);
                HashSet<string> seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                Stack<string> st = new Stack<string>(); st.Push(j.Src);
                while (st.Count > 0)
                {
                    string dir = st.Pop(); DirectoryInfo di = new DirectoryInfo(dir);
                    try
                    {
                        foreach (DirectoryInfo sub in di.EnumerateDirectories())
                        {
                            if ((sub.Attributes & FileAttributes.ReparsePoint) != 0) continue;
                            if (SkipDirs.Contains(sub.Name) || sub.Name.EndsWith("~")) continue;
                            st.Push(sub.FullName);
                        }
                    }
                    catch { }
                    try
                    {
                        foreach (FileInfo f in di.EnumerateFiles())
                        {
                            try
                            {
                                if (f.Length > maxFile || f.Name.EndsWith(".tmp", StringComparison.OrdinalIgnoreCase)) continue;
                                string rel = f.FullName.Substring(j.Src.Length).TrimStart('\\');
                                seen.Add(rel);
                                string dst = System.IO.Path.Combine(j.Cur, rel);
                                bool exists = File.Exists(dst);
                                if (exists && f.Length == new FileInfo(dst).Length && Math.Abs((f.LastWriteTimeUtc - File.GetLastWriteTimeUtc(dst)).TotalSeconds) <= 2) continue;
                                if (exists)
                                {
                                    string old = System.IO.Path.Combine(hist, rel);
                                    Directory.CreateDirectory(System.IO.Path.GetDirectoryName(old));
                                    File.Move(dst, old); changed++;
                                }
                                else added++;
                                Directory.CreateDirectory(System.IO.Path.GetDirectoryName(dst));
                                File.Copy(f.FullName, dst, false); bytes += f.Length;
                            }
                            catch { }
                        }
                    }
                    catch { }
                }
                // files that are gone from the source move into the history (never straight deleted); skipped when nothing was read at all
                if (seen.Count > 0 && Directory.Exists(j.Src))
                {
                    Stack<string> cs = new Stack<string>(); cs.Push(j.Cur);
                    while (cs.Count > 0)
                    {
                        string dir = cs.Pop();
                        try { foreach (string sd in Directory.GetDirectories(dir)) cs.Push(sd); } catch { }
                        try
                        {
                            foreach (string f in Directory.GetFiles(dir))
                            {
                                string rel = f.Substring(j.Cur.Length).TrimStart('\\');
                                if (seen.Contains(rel)) continue;
                                try { string old = System.IO.Path.Combine(hist, rel); Directory.CreateDirectory(System.IO.Path.GetDirectoryName(old)); File.Move(f, old); removed++; } catch { }
                            }
                        }
                        catch { }
                    }
                }
                Prune(j.History);
            }
            if (skippedJobs == jobs.Count) return "Waiting for the first manual backup (Settings, Back up now).";
            return "Backup done: " + added + " new, " + changed + " changed, " + removed + " removed (" + Fmt.Size(bytes) + " copied).";
        }

        /// <summary>History folders older than the chosen days go, then the oldest ones until the history fits the size limit.</summary>
        static void Prune(string historyRoot)
        {
            try
            {
                if (!Directory.Exists(historyRoot)) return;
                DateTime cut = DateTime.Now.AddDays(-Math.Max(1, S.I("backup.keepDays", 14)));
                long cap = (long)Math.Max(1, S.I("backup.maxGB", 5)) * 1024L * 1024 * 1024;
                List<DirectoryInfo> dirs = new DirectoryInfo(historyRoot).GetDirectories().OrderBy(delegate(DirectoryInfo x) { return x.Name; }).ToList();
                Dictionary<string, long> sizes = new Dictionary<string, long>();
                foreach (DirectoryInfo d in dirs)
                {
                    if (d.CreationTime < cut) { try { d.Delete(true); } catch { } continue; }
                    long sz = 0; try { foreach (FileInfo f in d.EnumerateFiles("*", SearchOption.AllDirectories)) sz += f.Length; } catch { }
                    sizes[d.FullName] = sz;
                }
                long total = sizes.Values.Sum();
                foreach (DirectoryInfo d in dirs)
                {
                    if (total <= cap) break;
                    if (!sizes.ContainsKey(d.FullName)) continue;
                    try { d.Delete(true); total -= sizes[d.FullName]; } catch { }
                }
            }
            catch { }
        }

        /// <summary>"Back up now": the very first copy of a folder shows how big it will be and asks before it starts.</summary>
        public static void BackupNow(MainWindow h)
        {
            string root, error;
            List<Job> jobs = Plan(out root, out error);
            if (jobs == null) { Ui.Info(h, "Backup", error); return; }
            Action<string> report = delegate(string msg) { h.Dispatcher.BeginInvoke(new Action(delegate { h.Toast(msg); })); };
            bool first = jobs.Any(delegate(Job j) { return !Directory.Exists(j.Cur); });
            if (!first) { h.Toast("Backup started…"); Run(true, report); return; }
            long maxFile = (long)Math.Max(1, S.I("backup.maxFileMB", 500)) * 1024 * 1024;
            Lifesavers.RunScan(h, "Measuring the first backup", "Counting what would be copied…", delegate(ScanState sc)
            {
                long total = 0, files = 0;
                foreach (Job j in jobs)
                    Lifesavers.Walk(j.Src, sc, delegate(string n) { return SkipDirs.Contains(n) || n.EndsWith("~"); }, null, delegate(FileInfo f) { try { if (f.Length <= maxFile) { total += f.Length; files++; } } catch { } });
                return new long[] { total, files };
            }, delegate(object res)
            {
                long[] r = (long[])res;
                string free = "";
                try { free = "\nFree space on the backup drive: " + Fmt.Size(new DriveInfo(System.IO.Path.GetPathRoot(root)).AvailableFreeSpace) + "."; } catch { }
                if (Ui.Confirm(h, "First backup", "The first backup copies about " + Fmt.Size(r[0]) + " (" + r[1].ToString("N0") + " files) to\n" + root + free + "\n\nAfter that only changed files are copied, and old versions are cleaned up automatically.", "Start backup"))
                { h.Toast("Backup started…"); Run(true, report); }
            });
        }

        public static void OpenFolder(MainWindow h)
        {
            string dest = S.Get("backup.dest", "").Trim();
            string root = System.IO.Path.Combine(dest, "HyperPane Backup");
            if (dest.Length > 0 && Directory.Exists(root)) h.OpenTab(root, false); else h.Toast("No backup has been made yet");
        }
    }
}
