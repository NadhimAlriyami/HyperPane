// HyperPane - Designed by Nadhim Al.riyami
// Undo for file operations (Ctrl+Z), secure wipe, and symbolic link / junction creation.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Threading;
using System.Threading.Tasks;

namespace HyperPane
{
    /// <summary>
    /// Remembers the renames, moves and Recycle Bin deletes HyperPane performs in this session and takes the last
    /// one back. Everything done by one action (for example moving 20 files) is undone together.
    /// Copies and permanent deletes are not undoable and are not recorded.
    /// </summary>
    static class Undo
    {
        sealed class Op { public string Kind, From, To; public DateTime At; public int Group; }
        static readonly List<Op> ops = new List<Op>();
        static int group;
        static volatile bool undoing;

        /// <summary>When the last undoable action happened (the menus offer Undo first for a short while after it).</summary>
        public static DateTime LastAt = DateTime.MinValue;
        public static void Record(string kind, string from, string to)
        {
            LastAt = DateTime.UtcNow;
            if (undoing || string.IsNullOrEmpty(from)) return;
            lock (ops)
            {
                Op last = ops.Count > 0 ? ops[ops.Count - 1] : null;
                if (last != null && last.Kind == kind && last.From == from && last.To == to) return;   // reported twice
                if (last == null || last.Kind != kind || (DateTime.Now - last.At).TotalSeconds > 2) group++;
                Op o = new Op(); o.Kind = kind; o.From = from; o.To = to; o.At = DateTime.Now; o.Group = group;
                ops.Add(o);
                if (ops.Count > 5000) ops.RemoveRange(0, 1000);
            }
        }

        /// <summary>Undoes the most recent action. Returns a short message for the status bar.</summary>
        public static string Run()
        {
            List<Op> batch = new List<Op>();
            lock (ops)
            {
                if (ops.Count == 0) return "Nothing to undo";
                int g = ops[ops.Count - 1].Group;
                while (ops.Count > 0 && ops[ops.Count - 1].Group == g) { batch.Add(ops[ops.Count - 1]); ops.RemoveAt(ops.Count - 1); }
            }
            int ok = 0, fail = 0; string kind = batch[0].Kind;
            undoing = true;
            try
            {
                foreach (Op o in batch)   // newest first
                {
                    try
                    {
                        if (o.Kind == "MOVE")
                        {
                            bool isDir = Directory.Exists(o.To);
                            if ((!isDir && !File.Exists(o.To)) || File.Exists(o.From) || Directory.Exists(o.From)) { fail++; continue; }
                            string parent = Path.GetDirectoryName(o.From.TrimEnd('\\'));
                            if (!string.IsNullOrEmpty(parent)) Directory.CreateDirectory(parent);
                            bool sameDrive = string.Equals(Path.GetPathRoot(o.To), Path.GetPathRoot(o.From), StringComparison.OrdinalIgnoreCase);
                            if (isDir && !sameDrive) { Transfers.Copy(new string[] { o.To }, parent, true); ok++; continue; }   // a folder cannot be renamed across drives: queue a move back
                            if (isDir) Directory.Move(o.To, o.From); else File.Move(o.To, o.From);
                            Tags.Moved(o.To, o.From);
                            Log.Op("UNDO-MOVE", o.To, o.From);
                            ok++;
                        }
                        else if (o.Kind == "RECYCLE")
                        {
                            if (RestoreFromBin(o.From)) { Log.Op("UNDO-RECYCLE", o.From, null); ok++; } else fail++;
                        }
                    }
                    catch (Exception ex) { Log.Error("undo", ex); fail++; }
                }
            }
            finally { undoing = false; }
            string what = kind == "RECYCLE" ? (ok == 1 ? "item restored from the Recycle Bin" : "items restored from the Recycle Bin") : (ok == 1 ? "item put back" : "items put back");
            return "Undo: " + ok.ToString("N0") + " " + what + (fail > 0 ? ", " + fail + " could not be undone" : "");
        }

        /// <summary>Short descriptions of the latest actions, newest first (for the undo history menu).</summary>
        public static List<string> History(int max)
        {
            List<string> res = new List<string>();
            lock (ops)
            {
                int i = ops.Count - 1;
                while (i >= 0 && res.Count < max)
                {
                    int g = ops[i].Group, n = 0; Op first = ops[i];
                    while (i >= 0 && ops[i].Group == g) { first = ops[i]; n++; i--; }
                    res.Add(Describe(first, n));
                }
            }
            return res;
        }
        static string Describe(Op o, int n)
        {
            string name = Path.GetFileName(o.From.TrimEnd('\\'));
            if (o.Kind == "RECYCLE") return n == 1 ? "Delete to Recycle Bin:  " + name : "Delete " + n + " items to Recycle Bin";
            string fromDir = Path.GetDirectoryName(o.From.TrimEnd('\\')) ?? "", toDir = Path.GetDirectoryName((o.To ?? "").TrimEnd('\\')) ?? "";
            bool rename = string.Equals(fromDir, toDir, StringComparison.OrdinalIgnoreCase);
            if (n == 1) return rename ? "Rename:  " + name + "  \u2192  " + Path.GetFileName((o.To ?? "").TrimEnd('\\')) : "Move:  " + name + "  \u2192  " + PathUtil.NameOf(toDir);
            return rename ? "Rename " + n + " items" : "Move " + n + " items  \u2192  " + PathUtil.NameOf(toDir);
        }

        static object Call(object o, string name, params object[] args) { return o.GetType().InvokeMember(name, BindingFlags.InvokeMethod, null, o, args); }
        static object Get(object o, string name) { return o.GetType().InvokeMember(name, BindingFlags.GetProperty, null, o, null); }

        /// <summary>Finds the newest Recycle Bin entry that came from this path and asks Windows to restore it.</summary>
        static bool RestoreFromBin(string path)
        {
            object shell = null;
            try
            {
                shell = Activator.CreateInstance(Type.GetTypeFromProgID("Shell.Application"));
                object bin = Call(shell, "NameSpace", 10);
                object items = Call(bin, "Items");
                int count = (int)Get(items, "Count");
                string dir = Path.GetDirectoryName(path.TrimEnd('\\')), name = Path.GetFileName(path.TrimEnd('\\'));
                object match = null; DateTime best = DateTime.MinValue;
                for (int i = 0; i < count; i++)
                {
                    object it = Call(items, "Item", i);
                    if (it == null) continue;
                    string from = Call(it, "ExtendedProperty", "System.Recycle.DeletedFrom") as string;
                    if (!string.Equals(from, dir, StringComparison.OrdinalIgnoreCase)) continue;
                    string n = Get(it, "Name") as string ?? "";
                    string ext = "";
                    try { ext = Path.GetExtension(Get(it, "Path") as string ?? ""); } catch { }
                    // the Bin shows the name without its extension when Windows hides extensions
                    if (!string.Equals(n, name, StringComparison.OrdinalIgnoreCase) && !string.Equals(n + ext, name, StringComparison.OrdinalIgnoreCase)) continue;
                    DateTime when = DateTime.MinValue;
                    try { object d = Call(it, "ExtendedProperty", "System.Recycle.DateDeleted"); if (d is DateTime) when = (DateTime)d; } catch { }
                    if (match == null || when >= best) { match = it; best = when; }
                }
                if (match == null) return false;
                Call(match, "InvokeVerb", "undelete");
                for (int w = 0; w < 30; w++) { if (File.Exists(path) || Directory.Exists(path)) return true; Thread.Sleep(100); }
                return File.Exists(path) || Directory.Exists(path);
            }
            catch (Exception ex) { Log.Error("undo-restore", ex); return false; }
            finally { try { if (shell != null) Marshal.FinalReleaseComObject(shell); } catch { } }
        }
    }

    /// <summary>
    /// Secure wipe: overwrites a file's contents before deleting it, so ordinary recovery tools find nothing.
    /// On SSDs and some file systems the drive may keep old copies of the data elsewhere, so this is not a
    /// guarantee there; full-drive encryption is the dependable answer for those.
    /// </summary>
    static class Shredder
    {
        public static void Run(MainWindow host, List<string> paths, int passes)
        {
            passes = Math.Max(1, Math.Min(35, passes));
            Task.Factory.StartNew(delegate
            {
                int ok = 0, fail = 0;
                foreach (string p in paths)
                {
                    try
                    {
                        if (Directory.Exists(p)) WipeDir(p, passes, ref ok, ref fail);
                        else if (File.Exists(p)) { WipeFile(p, passes); ok++; }
                        Log.Op("SECURE-WIPE", p, null);
                    }
                    catch (Exception ex) { Log.Error("wipe", ex); fail++; }
                }
                int o = ok, f = fail;
                host.Dispatcher.BeginInvoke(new Action(delegate
                {
                    host.Toast("Secure wipe: " + o.ToString("N0") + (o == 1 ? " file destroyed" : " files destroyed") + (f > 0 ? ", " + f + " could not be wiped" : ""));
                    host.ForEachPane(delegate(FilePane pane) { pane.Refresh(); });
                }));
            });
        }

        static void WipeDir(string dir, int passes, ref int ok, ref int fail)
        {
            DirectoryInfo di = new DirectoryInfo(dir);
            if ((di.Attributes & FileAttributes.ReparsePoint) != 0) { Directory.Delete(dir); return; }   // a link: remove the link only, never what it points to
            foreach (string f in Directory.GetFiles(dir)) { try { WipeFile(f, passes); ok++; } catch (Exception ex) { Log.Error("wipe", ex); fail++; } }
            foreach (string d in Directory.GetDirectories(dir)) WipeDir(d, passes, ref ok, ref fail);
            try { Directory.Delete(dir); } catch { }
        }

        static void WipeFile(string file, int passes)
        {
            File.SetAttributes(file, FileAttributes.Normal);
            long len = new FileInfo(file).Length;
            using (FileStream fs = new FileStream(file, FileMode.Open, FileAccess.Write, FileShare.None, 1 << 20, FileOptions.WriteThrough))
            using (RNGCryptoServiceProvider rng = new RNGCryptoServiceProvider())
            {
                byte[] buf = new byte[1 << 20];
                for (int pass = 0; pass < passes; pass++)
                {
                    bool zeros = passes > 1 && pass == passes - 1;   // random data, then a final pass of zeros
                    if (zeros) Array.Clear(buf, 0, buf.Length);
                    fs.Position = 0;
                    long left = len;
                    while (left > 0)
                    {
                        int n = (int)Math.Min(buf.Length, left);
                        if (!zeros) rng.GetBytes(buf);
                        fs.Write(buf, 0, n);
                        left -= n;
                    }
                    fs.Flush(true);
                }
            }
            // rename before deleting so the original name does not stay behind in the folder records
            string anon = Path.Combine(Path.GetDirectoryName(file), Guid.NewGuid().ToString("N"));
            try { File.Move(file, anon); } catch { anon = file; }
            File.Delete(anon);
        }
    }

    /// <summary>Symbolic links and junctions: a folder or file that lives in one place and appears in another.</summary>
    static class Links
    {
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        [return: MarshalAs(UnmanagedType.I1)]
        static extern bool CreateSymbolicLinkW(string link, string target, int flags);

        /// <summary>kind: "symlink" or "junction". Returns a message for the status bar.</summary>
        public static string Create(IEnumerable<string> sources, string intoDir, string kind)
        {
            int ok = 0, fail = 0; string lastError = "";
            foreach (string src0 in sources)
            {
                string src = src0.TrimEnd('\\');
                try
                {
                    bool isDir = Directory.Exists(src);
                    if (!isDir && !File.Exists(src)) { fail++; continue; }
                    string link = PathUtil.Unique(PathUtil.Combine(intoDir, Path.GetFileName(src)));
                    if (kind == "junction")
                    {
                        if (!isDir) { fail++; lastError = "a junction can only point to a folder"; continue; }
                        ProcessStartInfo psi = new ProcessStartInfo("cmd.exe", "/c mklink /J \"" + link + "\" \"" + src + "\"");
                        psi.UseShellExecute = false; psi.CreateNoWindow = true;
                        using (Process p = Process.Start(psi)) { p.WaitForExit(15000); }
                        if (Directory.Exists(link)) ok++; else { fail++; lastError = "Windows could not create the junction (it needs a local NTFS drive)"; }
                    }
                    else
                    {
                        // 1 = folder link, 2 = allowed without administrator when Developer Mode is on
                        if (CreateSymbolicLinkW(link, src, (isDir ? 1 : 0) | 2) || CreateSymbolicLinkW(link, src, isDir ? 1 : 0)) ok++;
                        else { fail++; lastError = "symbolic links need Windows Developer Mode switched on, or HyperPane run as administrator. A junction works without either."; }
                    }
                }
                catch (Exception ex) { Log.Error("link", ex); fail++; lastError = ex.Message; }
            }
            string word = kind == "junction" ? "junction" : "symbolic link";
            return ok.ToString("N0") + " " + word + (ok == 1 ? "" : "s") + " created" + (fail > 0 ? ", " + fail + " failed: " + lastError : "");
        }
    }
}
