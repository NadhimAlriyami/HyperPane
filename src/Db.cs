// HyperPane - Designed by Nadhim Al.riyami
// SQLite persistence through winsqlite3.dll, which ships with Windows 10/11 (no extra DLLs needed).
using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;

namespace HyperPane
{
    static class Db
    {
        const string Lib = "winsqlite3.dll";
        [DllImport(Lib, CharSet = CharSet.Unicode)] static extern int sqlite3_open16(string file, out IntPtr db);
        [DllImport(Lib)] static extern int sqlite3_close(IntPtr db);
        [DllImport(Lib, CharSet = CharSet.Unicode)] static extern int sqlite3_prepare16_v2(IntPtr db, string sql, int nBytes, out IntPtr stmt, out IntPtr tail);
        [DllImport(Lib)] static extern int sqlite3_step(IntPtr stmt);
        [DllImport(Lib)] static extern int sqlite3_finalize(IntPtr stmt);
        [DllImport(Lib, CharSet = CharSet.Unicode)] static extern int sqlite3_bind_text16(IntPtr stmt, int idx, string val, int nBytes, IntPtr destructor);
        [DllImport(Lib)] static extern int sqlite3_bind_int64(IntPtr stmt, int idx, long val);
        [DllImport(Lib)] static extern int sqlite3_bind_double(IntPtr stmt, int idx, double val);
        [DllImport(Lib)] static extern int sqlite3_bind_null(IntPtr stmt, int idx);
        [DllImport(Lib)] static extern int sqlite3_column_count(IntPtr stmt);
        [DllImport(Lib)] static extern int sqlite3_column_type(IntPtr stmt, int col);
        [DllImport(Lib)] static extern long sqlite3_column_int64(IntPtr stmt, int col);
        [DllImport(Lib)] static extern double sqlite3_column_double(IntPtr stmt, int col);
        [DllImport(Lib)] static extern IntPtr sqlite3_column_text16(IntPtr stmt, int col);
        [DllImport(Lib)] static extern IntPtr sqlite3_errmsg16(IntPtr db);
        [DllImport(Lib)] static extern long sqlite3_last_insert_rowid(IntPtr db);

        static IntPtr h = IntPtr.Zero;
        static readonly object gate = new object();
        public static bool Ok;
        public static string DataDir;
        public static string LastError = "";

        public const string Schema = @"
CREATE TABLE IF NOT EXISTS settings      (key TEXT PRIMARY KEY, value TEXT);
CREATE TABLE IF NOT EXISTS keymap        (command TEXT PRIMARY KEY, gesture TEXT);
CREATE TABLE IF NOT EXISTS workspaces    (id INTEGER PRIMARY KEY AUTOINCREMENT, name TEXT UNIQUE NOT NULL, json TEXT NOT NULL, is_default INTEGER NOT NULL DEFAULT 0, updated_at INTEGER NOT NULL);
CREATE TABLE IF NOT EXISTS tags          (name TEXT PRIMARY KEY, color TEXT NOT NULL, sort INTEGER NOT NULL DEFAULT 0);
CREATE TABLE IF NOT EXISTS file_tags     (path TEXT NOT NULL COLLATE NOCASE, tag TEXT NOT NULL, PRIMARY KEY (path, tag));
CREATE INDEX IF NOT EXISTS ix_file_tags_tag ON file_tags(tag);
CREATE TABLE IF NOT EXISTS folder_notes  (path TEXT PRIMARY KEY COLLATE NOCASE, notes TEXT NOT NULL, updated_at INTEGER NOT NULL);
CREATE TABLE IF NOT EXISTS folder_todos  (id INTEGER PRIMARY KEY AUTOINCREMENT, path TEXT NOT NULL COLLATE NOCASE, text TEXT NOT NULL, done INTEGER NOT NULL DEFAULT 0, sort INTEGER NOT NULL DEFAULT 0);
CREATE INDEX IF NOT EXISTS ix_folder_todos_path ON folder_todos(path);
CREATE TABLE IF NOT EXISTS favorites     (path TEXT PRIMARY KEY COLLATE NOCASE, label TEXT NOT NULL, sort INTEGER NOT NULL DEFAULT 0);
CREATE TABLE IF NOT EXISTS history       (path TEXT PRIMARY KEY COLLATE NOCASE, visited_at INTEGER NOT NULL);
CREATE TABLE IF NOT EXISTS transfer_jobs (id INTEGER PRIMARY KEY AUTOINCREMENT, kind TEXT NOT NULL, json TEXT NOT NULL, state TEXT NOT NULL, created_at INTEGER NOT NULL);
";

        public static void Open()
        {
            try
            {
                DataDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "HyperPane");
                Directory.CreateDirectory(DataDir);
                int rc = sqlite3_open16(Path.Combine(DataDir, "hyperpane.db"), out h);
                if (rc != 0) { LastError = "sqlite open failed: " + rc; Ok = false; return; }
                Ok = true;
                foreach (string stmt in Schema.Split(new string[] { ";\r\n", ";\n" }, StringSplitOptions.RemoveEmptyEntries))
                    if (stmt.Trim().Length > 0) Exec(stmt);
                Exec("PRAGMA journal_mode=WAL");
            }
            catch (Exception ex) { Ok = false; LastError = ex.Message; }
        }

        public static void Close()
        {
            lock (gate) { if (h != IntPtr.Zero) { try { sqlite3_close(h); } catch { } h = IntPtr.Zero; Ok = false; } }
        }

        public static long Now() { return (long)(DateTime.UtcNow - new DateTime(1970, 1, 1)).TotalSeconds; }

        public static void Exec(string sql, params object[] args) { Run(sql, args, false); }
        public static List<object[]> Query(string sql, params object[] args) { return Run(sql, args, true); }
        public static long LastId() { lock (gate) { return Ok ? sqlite3_last_insert_rowid(h) : 0; } }

        public static string Scalar(string sql, params object[] args)
        {
            List<object[]> r = Query(sql, args);
            if (r.Count == 0 || r[0][0] == null) return null;
            return Convert.ToString(r[0][0], System.Globalization.CultureInfo.InvariantCulture);
        }

        static List<object[]> Run(string sql, object[] args, bool read)
        {
            List<object[]> rows = new List<object[]>();
            if (!Ok) return rows;
            lock (gate)
            {
                IntPtr st = IntPtr.Zero, tail;
                try
                {
                    if (sqlite3_prepare16_v2(h, sql, -1, out st, out tail) != 0)
                    {
                        LastError = Marshal.PtrToStringUni(sqlite3_errmsg16(h));
                        return rows;
                    }
                    for (int i = 0; args != null && i < args.Length; i++)
                    {
                        object a = args[i];
                        if (a == null) sqlite3_bind_null(st, i + 1);
                        else if (a is string) sqlite3_bind_text16(st, i + 1, (string)a, -1, new IntPtr(-1));
                        else if (a is bool) sqlite3_bind_int64(st, i + 1, (bool)a ? 1 : 0);
                        else if (a is double || a is float) sqlite3_bind_double(st, i + 1, Convert.ToDouble(a));
                        else sqlite3_bind_int64(st, i + 1, Convert.ToInt64(a));
                    }
                    while (true)
                    {
                        int rc = sqlite3_step(st);
                        if (rc != 100) break; // SQLITE_ROW
                        if (!read) continue;
                        int n = sqlite3_column_count(st);
                        object[] row = new object[n];
                        for (int c = 0; c < n; c++)
                        {
                            switch (sqlite3_column_type(st, c))
                            {
                                case 1: row[c] = sqlite3_column_int64(st, c); break;
                                case 2: row[c] = sqlite3_column_double(st, c); break;
                                case 5: row[c] = null; break;
                                default: row[c] = Marshal.PtrToStringUni(sqlite3_column_text16(st, c)); break;
                            }
                        }
                        rows.Add(row);
                    }
                }
                catch (Exception ex) { LastError = ex.Message; }
                finally { if (st != IntPtr.Zero) sqlite3_finalize(st); }
            }
            return rows;
        }
    }
}
