// HyperPane - Designed by Nadhim Al.riyami
// Non-blocking transfer queue: copy / move / extract with pause, resume, cancel, conflict rules and persistence.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Threading;

namespace HyperPane
{
    enum JobState { Queued, Running, Done, Failed, Cancelled }

    sealed class TransferJob
    {
        public long Id;
        public string Kind = "copy";                 // copy | move | extract | pairs
        public List<string> Sources = new List<string>();
        public string Dest = "";
        public string Conflict = "Ask";              // Ask | Skip | Overwrite if newer | Auto-rename | Overwrite
        public List<KeyValuePair<string, string>> Pairs;   // explicit file -> file list (folder sync)
        public JobState State = JobState.Queued;
        public long Total, Done;
        public int Files, FilesDone, Errors;
        public string Current = "", Error = "";
        public double Speed;                          // bytes / second
        public readonly List<double> SpeedHistory = new List<double>();
        public volatile bool PauseReq, CancelReq;
        public bool Restored;                         // left over from the previous run, waiting paused in the queue
        internal string askAll;
        public volatile bool Scanning;                // still counting the files
        // parallel lanes for the progress window: [0] = the large-file lane, [1..] = small-file threads
        public volatile string[] LaneNames; public volatile int[] LaneFiles; public int LaneGoal = 1; public double BigPct;
        internal readonly System.Text.StringBuilder log = new System.Text.StringBuilder();
        internal long lastBytes; internal long lastTick;

        public bool Active { get { return State == JobState.Queued || State == JobState.Running; } }
        public string Title
        {
            get
            {
                string verb = Kind == "move" ? "Move" : Kind == "extract" ? "Extract" : Kind == "pairs" ? "Sync" : "Copy";
                int n = Kind == "pairs" && Pairs != null ? Pairs.Count : Sources.Count;
                string what = n == 1 && Sources.Count == 1 ? Path.GetFileName(Sources[0].TrimEnd('\\')) : n + " items";
                return verb + " " + what + (Dest.Length > 0 ? "  →  " + Dest : "");
            }
        }
        public string StatusText
        {
            get
            {
                if (State == JobState.Done) return Errors > 0 ? "Finished with " + Errors + (Errors == 1 ? " error" : " errors") + (Error.Length > 0 ? ": " + Error : "") : "Done";
                if (State == JobState.Failed) return "Failed: " + Error;
                if (State == JobState.Cancelled) return "Cancelled";
                if (PauseReq) return "Paused";
                if (State == JobState.Queued) return "Queued";
                string eta = "";
                if (Scanning) eta = "  \u2022  still counting files";
                else if (Speed > 1 && Total > Done) eta = "  •  " + Fmt.Duration(TimeSpan.FromSeconds((Total - Done) / Speed)) + " left";
                return Fmt.Size((long)Speed) + "/s  •  " + Fmt.Size(Done) + " of " + Fmt.Size(Total) + eta;
            }
        }
        public double Percent { get { return Total <= 0 ? (State == JobState.Done ? 100 : 0) : Math.Min(100.0, Done * 100.0 / Total); } }

        public string ToJson()
        {
            Dictionary<string, object> d = new Dictionary<string, object>();
            d["sources"] = Sources; d["dest"] = Dest; d["conflict"] = Conflict;
            if (Pairs != null)
            {
                List<object> l = new List<object>();
                foreach (KeyValuePair<string, string> p in Pairs) { l.Add(p.Key); l.Add(p.Value); }
                d["pairs"] = l;
            }
            return Json.Write(d);
        }
        public static TransferJob FromJson(string kind, string json)
        {
            Dictionary<string, object> d = Json.Obj(Json.Parse(json));
            if (d == null) return null;
            TransferJob j = new TransferJob();
            j.Kind = kind; j.Dest = Json.Str(d, "dest", ""); j.Conflict = Json.Str(d, "conflict", "Ask");
            foreach (object s in Json.List(d, "sources")) j.Sources.Add(Convert.ToString(s));
            List<object> pl = Json.List(d, "pairs");
            if (pl.Count > 0)
            {
                j.Pairs = new List<KeyValuePair<string, string>>();
                for (int i = 0; i + 1 < pl.Count; i += 2) j.Pairs.Add(new KeyValuePair<string, string>(Convert.ToString(pl[i]), Convert.ToString(pl[i + 1])));
            }
            return j;
        }
    }

    static class Transfers
    {
        public static readonly List<TransferJob> Jobs = new List<TransferJob>();
        public static volatile int Version;
        /// <summary>Counts every job that reached an end state; the UI uses it to notice completions between polls.</summary>
        public static volatile int FinishedCount;
        /// <summary>UI hook: asks the app to close its own preview of a file that is about to be overwritten.</summary>
        public static Action<string> ReleaseFile;
        /// <summary>UI hook: (source, destination) -> Skip | Overwrite | Rename (+ "All") | Cancel.</summary>
        public static Func<string, string, string> AskConflict;
        public static event Action<TransferJob> Finished;

        static readonly AutoResetEvent wake = new AutoResetEvent(false);
        static Thread worker;
        static Native.CopyProgressRoutine progressCb;
        static TransferJob cur; static long curSeen;
        static readonly object askLock = new object();

        public static bool AnyActive { get { lock (Jobs) return Jobs.Any(delegate(TransferJob j) { return j.Active; }); } }
        public static bool AnyRunning { get { lock (Jobs) return Jobs.Any(delegate(TransferJob j) { return j.Active && !j.PauseReq; }); } }
        public static List<TransferJob> Snapshot() { lock (Jobs) return new List<TransferJob>(Jobs); }

        public static void Start()
        {
            if (worker != null) return;
            progressCb = OnProgress;
            worker = new Thread(Loop); worker.IsBackground = true; worker.Name = "HyperPane.Transfers";
            worker.Start();
        }

        /// <summary>Jobs left over from a previous run come back paused so nothing starts without the user.</summary>
        public static void LoadPersisted()
        {
            foreach (object[] r in Db.Query("SELECT id, kind, json FROM transfer_jobs ORDER BY id"))
            {
                TransferJob j = TransferJob.FromJson((string)r[1], (string)r[2]);
                if (j == null) continue;
                j.Id = (long)r[0]; j.PauseReq = true; j.Restored = true;
                lock (Jobs) Jobs.Add(j);
            }
            Version++;
        }

        public static void Enqueue(TransferJob j)
        {
            Db.Exec("INSERT INTO transfer_jobs(kind, json, state, created_at) VALUES(?, ?, 'queued', ?)", j.Kind, j.ToJson(), Db.Now());
            j.Id = Db.LastId();
            lock (Jobs) Jobs.Add(j);
            Version++;
            Start();
            wake.Set();
        }

        /// <summary>Copy / move with a conflict rule for this one job (null = the rule from Settings). Used by folder merge.</summary>
        public static void Copy(IEnumerable<string> sources, string dest, bool move, string conflict)
        {
            TransferJob j = new TransferJob();
            j.Kind = move ? "move" : "copy"; j.Sources.AddRange(sources); j.Dest = dest; j.Conflict = conflict ?? S.Conflict;
            if (j.Sources.Count > 0) Enqueue(j);
        }
        public static void Copy(IEnumerable<string> sources, string dest, bool move)
        {
            TransferJob j = new TransferJob();
            j.Kind = move ? "move" : "copy"; j.Sources.AddRange(sources); j.Dest = dest; j.Conflict = S.Conflict;
            if (j.Sources.Count > 0) Enqueue(j);
        }
        public static void Extract(IEnumerable<string> zips, string dest)
        {
            TransferJob j = new TransferJob();
            j.Kind = "extract"; j.Sources.AddRange(zips); j.Dest = dest; j.Conflict = S.Conflict;
            if (j.Sources.Count > 0) Enqueue(j);
        }

        public static void SetPaused(TransferJob j, bool paused) { j.PauseReq = paused; if (!paused) j.Restored = false; Version++; wake.Set(); }
        public static void PauseAll(bool paused) { foreach (TransferJob j in Snapshot()) if (j.Active) j.PauseReq = paused; Version++; wake.Set(); }
        public static void Cancel(TransferJob j)
        {
            j.CancelReq = true;
            if (j.State == JobState.Queued) Finish(j, JobState.Cancelled);
            Version++; wake.Set();
        }
        public static void ClearFinished() { lock (Jobs) Jobs.RemoveAll(delegate(TransferJob j) { return !j.Active; }); Version++; }

        static void Finish(TransferJob j, JobState st)
        {
            j.State = st; j.Speed = 0; FinishedCount++;
            Db.Exec("DELETE FROM transfer_jobs WHERE id=?", j.Id);
            Version++;
            Action<TransferJob> f = Finished; if (f != null) { try { f(j); } catch { } }
        }

        static void Loop()
        {
            while (true)
            {
                TransferJob j = null;
                lock (Jobs) j = Jobs.FirstOrDefault(delegate(TransferJob x) { return x.State == JobState.Queued && !x.PauseReq && !x.CancelReq; });
                if (j == null) { wake.WaitOne(1000); continue; }
                j.State = JobState.Running; j.lastTick = Stopwatch.GetTimestamp(); j.lastBytes = 0; Version++;
                try
                {
                    if (j.Kind == "extract") RunExtract(j);
                    else { try { RunCopy(j); } finally { j.Scanning = false; j.LaneNames = null; FlushLog(j); } }
                    Finish(j, j.CancelReq ? JobState.Cancelled : JobState.Done);
                }
                catch (Exception ex) { j.Error = ex.Message; Log.Error("transfer", ex); Finish(j, JobState.Failed); }
            }
        }

        static bool WaitIfPaused(TransferJob j)
        {
            while (j.PauseReq && !j.CancelReq) { j.Speed = 0; Thread.Sleep(120); }
            return !j.CancelReq;
        }

        static void Tick(TransferJob j)
        {
            long now = Stopwatch.GetTimestamp();
            double dt = (now - j.lastTick) / (double)Stopwatch.Frequency;
            if (dt < 0.5) return;
            lock (j.SpeedHistory)
            {
                if (now == j.lastTick) return;
                j.Speed = (j.Done - j.lastBytes) / dt;
                j.lastBytes = j.Done; j.lastTick = now;
            }
            lock (j.SpeedHistory) { j.SpeedHistory.Add(j.Speed); if (j.SpeedHistory.Count > 60) j.SpeedHistory.RemoveAt(0); }
            Version++;
        }

        static uint OnProgress(long total, long transferred, long ss, long st, uint sn, uint reason, IntPtr a, IntPtr b, IntPtr c)
        {
            TransferJob j = cur;
            if (j == null) return 0;
            long delta = transferred - curSeen; curSeen = transferred;
            Interlocked.Add(ref j.Done, delta);
            j.BigPct = total > 0 ? transferred * 100.0 / total : 0;
            Tick(j);
            if (!WaitIfPaused(j)) return 1;   // PROGRESS_CANCEL
            return 0;
        }

        static string Resolve(TransferJob j, string src, ref string dst)
        {
            // returns "copy" or "skip"; may rewrite dst
            if (!File.Exists(dst)) return "copy";
            string mode = j.Conflict;
            if (mode == "Ask")
            {
                string ans = j.askAll;
                if (ans == null)
                {
                    Func<string, string, string> ask = AskConflict;
                    ans = ask != null ? ask(src, dst) : "Rename";
                    if (ans == "Cancel") { j.CancelReq = true; return "skip"; }
                    if (ans.EndsWith("All")) { ans = ans.Substring(0, ans.Length - 3); j.askAll = ans; }
                }
                mode = ans == "Skip" ? "Skip" : ans == "Overwrite" ? "Overwrite" : "Auto-rename";
            }
            if (mode == "Skip") return "skip";
            if (mode == "Overwrite if newer")
                return File.GetLastWriteTimeUtc(src) > File.GetLastWriteTimeUtc(dst) ? "copy" : "skip";
            if (mode == "Auto-rename") { dst = PathUtil.Unique(dst); return "copy"; }
            return "copy";
        }

        const long BigFile = 8L * 1024 * 1024;

        /// <summary>How many files to copy at once. Setting ops.copyThreads; Auto picks by the kind of destination drive.</summary>
        static int CopyThreads(string sampleDst)
        {
            int n = S.I("ops.copyThreads", 0);
            if (n > 0) return Math.Min(n, 32);
            try
            {
                string root = Path.GetPathRoot(sampleDst);
                if (root.StartsWith("\\\\")) return 4;
                DriveType dt = new DriveInfo(root).DriveType;
                if (dt == DriveType.Removable || dt == DriveType.CDRom) return 1;
                if (dt == DriveType.Network) return 4;
            }
            catch { }
            return Math.Max(2, Math.Min(8, Environment.ProcessorCount));
        }

        // one write to operations.log per job instead of one per file
        static void LogOp(TransferJob j, string kind, string from, string to)
        {
            string text = null;
            lock (j.log)
            {
                j.log.Append(DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss")).Append('\t').Append(kind).Append('\t').Append(from).Append("\t->\t").Append(to).Append(Environment.NewLine);
                if (j.log.Length > 200000) { text = j.log.ToString(); j.log.Length = 0; }
            }
            if (text != null) Log.OpLines(text);
        }
        static void FlushLog(TransferJob j)
        {
            string text;
            lock (j.log) { text = j.log.ToString(); j.log.Length = 0; }
            if (text.Length > 0) Log.OpLines(text);
        }

        /// <summary>Copies one file (and removes the source for a move). big = on the job thread with live progress.</summary>
        static void CopyOne(TransferJob j, string src, string dst0, long len, bool move, bool big, HashSet<string> dirs)
        {
            string dst = dst0;
            try
            {
                bool existed = File.Exists(dst);
                if (existed)
                {
                    string act;
                    lock (askLock) { if (j.CancelReq) return; act = Resolve(j, src, ref dst); }   // one question at a time
                    if (j.CancelReq) return;
                    if (act == "skip") { Interlocked.Add(ref j.Done, len); Interlocked.Increment(ref j.FilesDone); return; }
                    existed = File.Exists(dst);
                }
                string dir = Path.GetDirectoryName(dst);
                lock (dirs) { if (dirs.Add(dir)) Directory.CreateDirectory(dir); }
                if (existed)
                {
                    if (Overwritten.On) Overwritten.Stash(dst);   // optional: keep the old version for a few days
                    // Windows refuses to overwrite a read-only, hidden or system file: clear those flags first
                    try
                    {
                        FileAttributes fa = File.GetAttributes(dst);
                        if ((fa & (FileAttributes.ReadOnly | FileAttributes.Hidden | FileAttributes.System)) != 0) File.SetAttributes(dst, FileAttributes.Normal);
                    }
                    catch { }
                }
                bool ok = false; int err = 0; long seen = 0;
                for (int attempt = 0; attempt < 5; attempt++)
                {
                    int cancel = 0;
                    if (big) { curSeen = 0; cur = j; }
                    ok = Native.CopyFileEx(src, dst, big ? progressCb : null, IntPtr.Zero, ref cancel, 0);
                    err = ok ? 0 : System.Runtime.InteropServices.Marshal.GetLastWin32Error();
                    if (big)
                    {
                        cur = null; seen = curSeen;
                        if (!ok) { Interlocked.Add(ref j.Done, -seen); seen = 0; }
                    }
                    if (ok || j.CancelReq) break;
                    // access denied / file in use: let go of our own preview of that file, wait a moment and try again
                    if (err != 5 && err != 32 && err != 33 && err != 1224) break;
                    if (attempt == 0) { Action<string> rel = ReleaseFile; if (rel != null) { try { rel(dst); } catch { } } }
                    Thread.Sleep(350);
                }
                if (!ok)
                {
                    if (j.CancelReq) { if (!existed) { try { File.Delete(dst); } catch { } } return; }
                    string why = err == 0 ? "unknown error" : new System.ComponentModel.Win32Exception(err).Message;
                    if (err == 32 || err == 33 || err == 1224) why = "the file is open in another program";
                    Interlocked.Increment(ref j.Errors);
                    j.Error = (existed ? "Could not overwrite " : "Could not copy ") + Path.GetFileName(src) + " \u2014 " + why;
                    Log.Error("transfer", new Exception(j.Error + " (error " + err + ") " + src + " -> " + dst));
                    Interlocked.Add(ref j.Done, len);
                }
                else
                {
                    Interlocked.Add(ref j.Done, len - seen);
                    LogOp(j, move ? "MOVE" : (existed ? "COPY-OVERWRITE" : "COPY"), src, dst);
                    if (move) { try { File.SetAttributes(src, FileAttributes.Normal); File.Delete(src); } catch { Interlocked.Increment(ref j.Errors); } }
                }
            }
            catch (Exception ex) { if (big) cur = null; Interlocked.Increment(ref j.Errors); j.Error = ex.Message; }
            Interlocked.Increment(ref j.FilesDone);
        }

        sealed class Item { public string Src, Dst; public long Len; }

        // Streaming engine: this thread walks the folders and feeds two queues while the copy threads are already working,
        // so nothing waits for the count to finish. Small files -> several threads; files of 8 MB and more -> one thread
        // with live progress.
        static void RunCopy(TransferJob j)
        {
            bool move = j.Kind == "move";
            j.Scanning = true; Version++;
            List<string> moveDirs = new List<string>();
            List<KeyValuePair<string, string>> movedTops = new List<KeyValuePair<string, string>>();
            HashSet<string> dirs = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            object q = new object();
            Queue<Item> smallQ = new Queue<Item>(), bigQ = new Queue<Item>();
            bool scanDone = false;
            int threads = CopyThreads(j.Pairs != null && j.Pairs.Count > 0 ? j.Pairs[0].Value : j.Dest);
            bool split = threads > 1;
            string[] laneNames = new string[threads + 1]; int[] laneFiles = new int[threads + 1];
            int laneSeq = 0, smallFound = 0;
            j.LaneGoal = 1; j.LaneFiles = laneFiles; j.LaneNames = split ? laneNames : null;

            ThreadStart body = delegate
            {
                int lane = Interlocked.Increment(ref laneSeq);
                try
                {
                    laneNames[lane] = "";
                    while (!j.CancelReq)
                    {
                        Item it = null;
                        lock (q)
                        {
                            while (smallQ.Count == 0 && !scanDone && !j.CancelReq) Monitor.Wait(q, 200);
                            if (smallQ.Count > 0) it = smallQ.Dequeue();
                        }
                        if (it == null) break;
                        if (!WaitIfPaused(j)) break;
                        j.Current = it.Src; laneNames[lane] = Path.GetFileName(it.Src);
                        CopyOne(j, it.Src, it.Dst, it.Len, move, !split, dirs);
                        laneFiles[lane]++;
                    }
                }
                catch (Exception ex) { Log.Error("transfer", ex); }
                laneNames[lane] = "";
            };
            ThreadStart bigBody = delegate
            {
                try
                {
                    while (!j.CancelReq)
                    {
                        Item bt = null;
                        lock (q)
                        {
                            while (bigQ.Count == 0 && !scanDone && !j.CancelReq) Monitor.Wait(q, 200);
                            if (bigQ.Count > 0) bt = bigQ.Dequeue();
                        }
                        if (bt == null) break;
                        if (!WaitIfPaused(j)) break;
                        j.Current = bt.Src; j.BigPct = 0; laneNames[0] = Path.GetFileName(bt.Src);
                        CopyOne(j, bt.Src, bt.Dst, bt.Len, move, true, dirs);
                        laneFiles[0]++;
                    }
                }
                catch (Exception bx) { Log.Error("transfer", bx); }
                if (laneNames[0] != null) { laneNames[0] = ""; j.BigPct = 100; }
            };
            Action<string, string, long> add = delegate(string qs, string qd, long ql)
            {
                Item ni = new Item(); ni.Src = qs; ni.Dst = qd; ni.Len = ql;
                j.Total += ql; j.Files++;
                lock (q)
                {
                    if (split && ql >= BigFile) { bigQ.Enqueue(ni); if (laneNames[0] == null) laneNames[0] = ""; }
                    else { smallQ.Enqueue(ni); smallFound++; }
                    Monitor.PulseAll(q);
                }
            };
            List<Thread> ws = new List<Thread>();
            for (int n = 0; n < threads; n++) ws.Add(new Thread(body));
            if (split) ws.Add(new Thread(bigBody));
            foreach (Thread st in ws) { st.IsBackground = true; st.Name = "HyperPane.Copy"; st.Start(); }

            try
            {
                if (j.Pairs != null)
                {
                    foreach (KeyValuePair<string, string> p in j.Pairs)
                    {
                        long pl = 0; try { pl = new FileInfo(p.Key).Length; } catch { }
                        add(p.Key, p.Value, pl);
                    }
                }
                else
                {
                    Directory.CreateDirectory(j.Dest);
                    foreach (string src0 in j.Sources)
                    {
                        if (j.CancelReq) return;
                        string src = src0.TrimEnd('\\');
                        string name = Path.GetFileName(src);
                        string target = PathUtil.Combine(j.Dest, name);
                        bool isDir = Directory.Exists(src);
                        if (!isDir && !File.Exists(src)) { Interlocked.Increment(ref j.Errors); continue; }
                        if (string.Equals(src, target, StringComparison.OrdinalIgnoreCase))
                        {
                            if (move) continue;                         // moving onto itself: nothing to do
                            target = PathUtil.Unique(target);           // copy in place: "name (2)"
                        }
                        if (isDir && (target + "\\").StartsWith(src + "\\", StringComparison.OrdinalIgnoreCase)) { Interlocked.Increment(ref j.Errors); j.Error = "Cannot copy a folder into itself"; continue; }

                        // same-volume move of something that does not exist at the target: instant rename
                        if (move && !File.Exists(target) && !Directory.Exists(target) &&
                            string.Equals(Path.GetPathRoot(src), Path.GetPathRoot(target), StringComparison.OrdinalIgnoreCase))
                        {
                            try
                            {
                                if (isDir) Directory.Move(src, target); else File.Move(src, target);
                                Tags.Moved(src, target);
                                Log.Op("MOVE", src, target);
                                j.Files++; Interlocked.Increment(ref j.FilesDone);
                                continue;
                            }
                            catch { /* fall through to copy + delete */ }
                        }
                        if (isDir)
                        {
                            if (move) { moveDirs.Add(src); movedTops.Add(new KeyValuePair<string, string>(src, target)); }
                            Stack<KeyValuePair<string, string>> todo = new Stack<KeyValuePair<string, string>>();
                            todo.Push(new KeyValuePair<string, string>(src, target));
                            while (todo.Count > 0)
                            {
                                if (!WaitIfPaused(j)) return;
                                KeyValuePair<string, string> d = todo.Pop();
                                try
                                {
                                    lock (dirs) { if (dirs.Add(d.Value)) Directory.CreateDirectory(d.Value); }
                                    foreach (FileInfo f in new DirectoryInfo(d.Key).GetFiles())
                                    {
                                        long fl = 0; try { fl = f.Length; } catch { }   // size comes with the listing: no second disk visit
                                        add(PathUtil.Combine(d.Key, f.Name), PathUtil.Combine(d.Value, f.Name), fl);
                                    }
                                    foreach (string sd in Directory.GetDirectories(d.Key))
                                        todo.Push(new KeyValuePair<string, string>(sd, PathUtil.Combine(d.Value, Path.GetFileName(sd))));
                                }
                                catch { Interlocked.Increment(ref j.Errors); }
                                j.LaneGoal = Math.Max(1, smallFound / threads);
                            }
                        }
                        else
                        {
                            long sl = 0; try { sl = new FileInfo(src).Length; } catch { }
                            add(src, target, sl);
                            if (move) movedTops.Add(new KeyValuePair<string, string>(src, target));
                        }
                    }
                }
            }
            finally
            {
                j.LaneGoal = Math.Max(1, smallFound / threads); j.Scanning = false; Version++;
                lock (q) { scanDone = true; Monitor.PulseAll(q); }
                foreach (Thread wt in ws) { while (!wt.Join(150)) Tick(j); }
            }
            if (j.CancelReq) return;
            if (move && j.Errors == 0)
            {
                foreach (string md in moveDirs) { try { Directory.Delete(md, true); } catch { j.Errors++; } }
                foreach (KeyValuePair<string, string> t in movedTops) Tags.Moved(t.Key, t.Value);
            }
        }

        static void RunExtract(TransferJob j)
        {
            foreach (string zip in j.Sources)
            {
                try { using (ZipArchive za = ZipFile.OpenRead(zip)) { foreach (ZipArchiveEntry e in za.Entries) { j.Total += e.Length; j.Files++; } } }
                catch { }
            }
            Version++;
            byte[] buf = new byte[1 << 20];
            foreach (string zip in j.Sources)
            {
                if (!WaitIfPaused(j)) return;
                string root = PathUtil.Unique(PathUtil.Combine(j.Dest, Path.GetFileNameWithoutExtension(zip)));
                try
                {
                    Directory.CreateDirectory(root);
                    string rootFull = Path.GetFullPath(root) + "\\";
                    using (ZipArchive za = ZipFile.OpenRead(zip))
                    {
                        foreach (ZipArchiveEntry e in za.Entries)
                        {
                            if (!WaitIfPaused(j)) return;
                            string dst = Path.GetFullPath(Path.Combine(root, e.FullName.Replace('/', '\\')));
                            if (!dst.StartsWith(rootFull, StringComparison.OrdinalIgnoreCase)) { j.Errors++; continue; }   // zip-slip guard
                            if (e.FullName.EndsWith("/") || e.FullName.EndsWith("\\")) { Directory.CreateDirectory(dst); j.FilesDone++; continue; }
                            j.Current = e.FullName;
                            Directory.CreateDirectory(Path.GetDirectoryName(dst));
                            using (Stream inp = e.Open())
                            using (FileStream outp = new FileStream(dst, FileMode.Create, FileAccess.Write, FileShare.None, 1 << 16))
                            {
                                int n;
                                while ((n = inp.Read(buf, 0, buf.Length)) > 0)
                                {
                                    outp.Write(buf, 0, n);
                                    j.Done += n; Tick(j);
                                    if (!WaitIfPaused(j)) break;
                                }
                            }
                            if (j.CancelReq) { try { File.Delete(dst); } catch { } return; }
                            try { File.SetLastWriteTime(dst, e.LastWriteTime.LocalDateTime); } catch { }
                            j.FilesDone++;
                        }
                    }
                }
                catch (Exception ex) { j.Errors++; j.Error = Path.GetFileName(zip) + ": " + ex.Message; }
            }
        }
    }
}
