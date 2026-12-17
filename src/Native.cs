// HyperPane - Designed by Nadhim Al.riyami
// Win32 / shell interop.
using System;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace HyperPane
{
    static class Native
    {
        // ---------- fast directory enumeration ----------
        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode, Pack = 4)]
        public struct WIN32_FIND_DATA
        {
            public uint dwFileAttributes;
            public long ftCreationTime;
            public long ftLastAccessTime;
            public long ftLastWriteTime;
            public uint nFileSizeHigh;
            public uint nFileSizeLow;
            public uint dwReserved0;
            public uint dwReserved1;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)]
            public string cFileName;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 14)]
            public string cAlternateFileName;
        }

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        public static extern IntPtr FindFirstFileExW(string lpFileName, int fInfoLevelId, out WIN32_FIND_DATA lpFindFileData, int fSearchOp, IntPtr lpSearchFilter, int dwAdditionalFlags);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        public static extern bool FindNextFileW(IntPtr hFindFile, out WIN32_FIND_DATA lpFindFileData);
        [DllImport("kernel32.dll")]
        public static extern bool FindClose(IntPtr hFindFile);

        public const int FindExInfoBasic = 1;
        public const int FIND_FIRST_EX_LARGE_FETCH = 2;
        public static readonly IntPtr INVALID_HANDLE = new IntPtr(-1);

        [DllImport("shlwapi.dll", CharSet = CharSet.Unicode)]
        public static extern int StrCmpLogicalW(string a, string b);

        // ---------- icons ----------
        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        struct SHFILEINFO
        {
            public IntPtr hIcon;
            public int iIcon;
            public uint dwAttributes;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)]
            public string szDisplayName;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 80)]
            public string szTypeName;
        }
        [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
        static extern IntPtr SHGetFileInfo(string pszPath, uint dwFileAttributes, ref SHFILEINFO psfi, uint cbFileInfo, uint uFlags);
        [DllImport("user32.dll")]
        static extern bool DestroyIcon(IntPtr hIcon);
        [DllImport("gdi32.dll")]
        static extern bool DeleteObject(IntPtr h);

        const uint SHGFI_ICON = 0x100, SHGFI_SMALLICON = 0x1, SHGFI_USEFILEATTRIBUTES = 0x10, SHGFI_TYPENAME = 0x400;

        /// <summary>True while the size control is turned up: file lists then use the 32 px Windows icons.</summary>
        public static bool LargeIcons;
        public static ImageSource GetIcon(string path, bool isDir, bool useAttributes)
        {
            try
            {
                SHFILEINFO fi = new SHFILEINFO();
                uint flags = SHGFI_ICON | (LargeIcons ? 0u : SHGFI_SMALLICON);
                if (useAttributes) flags |= SHGFI_USEFILEATTRIBUTES;
                IntPtr r = SHGetFileInfo(path, isDir ? 0x10u : 0x80u, ref fi, (uint)Marshal.SizeOf(typeof(SHFILEINFO)), flags);
                if (r == IntPtr.Zero || fi.hIcon == IntPtr.Zero) return null;
                try
                {
                    BitmapSource bs = Imaging.CreateBitmapSourceFromHIcon(fi.hIcon, Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions());
                    bs.Freeze();
                    return bs;
                }
                finally { DestroyIcon(fi.hIcon); }
            }
            catch { return null; }
        }

        public static string GetTypeName(string path, bool isDir)
        {
            try
            {
                SHFILEINFO fi = new SHFILEINFO();
                SHGetFileInfo(path, isDir ? 0x10u : 0x80u, ref fi, (uint)Marshal.SizeOf(typeof(SHFILEINFO)), SHGFI_TYPENAME | SHGFI_USEFILEATTRIBUTES);
                return fi.szTypeName ?? "";
            }
            catch { return ""; }
        }

        // ---------- shell thumbnails ----------
        [StructLayout(LayoutKind.Sequential)]
        struct SIZE { public int cx; public int cy; }

        [ComImport, Guid("bcc18b79-ba16-442f-80c4-8a59c30c463b"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IShellItemImageFactory
        {
            [PreserveSig]
            int GetImage(SIZE size, int flags, out IntPtr phbm);
        }
        [DllImport("shell32.dll", CharSet = CharSet.Unicode, PreserveSig = true)]
        static extern int SHCreateItemFromParsingName(string path, IntPtr pbc, ref Guid riid, [MarshalAs(UnmanagedType.Interface)] out IShellItemImageFactory ppv);

        public static BitmapSource GetShellThumbnail(string path, int size) { return GetShellThumbnail(path, size, 0); }

        /// <summary>flags: 0 = thumbnail or icon, 0x8 = thumbnail only (null if none), 0x4 = icon only.</summary>
        public static BitmapSource GetShellThumbnail(string path, int size, int flags)
        {
            IShellItemImageFactory f = null;
            try
            {
                Guid iid = new Guid("bcc18b79-ba16-442f-80c4-8a59c30c463b");
                int hr = SHCreateItemFromParsingName(path, IntPtr.Zero, ref iid, out f);
                if (hr != 0 || f == null) return null;
                SIZE s; s.cx = size; s.cy = size;
                IntPtr hbm;
                hr = f.GetImage(s, flags, out hbm);
                if (hr != 0 || hbm == IntPtr.Zero) return null;
                try
                {
                    BitmapSource bs = Imaging.CreateBitmapSourceFromHBitmap(hbm, IntPtr.Zero, Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions());
                    bs.Freeze();
                    return bs;
                }
                finally { DeleteObject(hbm); }
            }
            catch { return null; }
            finally { if (f != null) Marshal.ReleaseComObject(f); }
        }

        // ---------- shell property store (dimensions / duration without decoding) ----------
        [StructLayout(LayoutKind.Sequential, Pack = 4)]
        struct PROPERTYKEY { public Guid fmtid; public uint pid; }
        [StructLayout(LayoutKind.Explicit, Size = 24)]
        struct PROPVARIANT { [FieldOffset(0)] public ushort vt; [FieldOffset(8)] public uint ui4; [FieldOffset(8)] public ulong ui8; }
        [ComImport, Guid("886D8EEB-8CF2-4446-8D02-CDBA1DBDCF99"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IPropertyStore
        {
            [PreserveSig] int GetCount(out uint count);
            [PreserveSig] int GetAt(uint index, out PROPERTYKEY key);
            [PreserveSig] int GetValue(ref PROPERTYKEY key, out PROPVARIANT value);
            [PreserveSig] int SetValue(ref PROPERTYKEY key, ref PROPVARIANT value);
            [PreserveSig] int Commit();
        }
        [DllImport("shell32.dll", CharSet = CharSet.Unicode, PreserveSig = true)]
        static extern int SHGetPropertyStoreFromParsingName(string path, IntPtr bindCtx, int flags, ref Guid riid, [MarshalAs(UnmanagedType.Interface)] out IPropertyStore store);
        [DllImport("ole32.dll")]
        static extern int PropVariantClear(ref PROPVARIANT pv);

        static ulong PropNumber(IPropertyStore st, string fmtid, uint pid)
        {
            PROPERTYKEY k; k.fmtid = new Guid(fmtid); k.pid = pid;
            PROPVARIANT v;
            if (st.GetValue(ref k, out v) != 0) return 0;
            ulong r = v.vt == 19 || v.vt == 3 ? v.ui4 : v.vt == 21 || v.vt == 20 ? v.ui8 : 0;      // VT_UI4 / VT_I4 / VT_UI8 / VT_I8
            try { PropVariantClear(ref v); } catch { }
            return r;
        }

        /// <summary>Width / height / duration from the Windows property system. Returns false when nothing could be read.</summary>
        public static bool ReadMediaProps(string path, bool video, out int w, out int h, out double seconds)
        {
            w = 0; h = 0; seconds = 0;
            IPropertyStore st = null;
            try
            {
                Guid iid = new Guid("886D8EEB-8CF2-4446-8D02-CDBA1DBDCF99");
                if (SHGetPropertyStoreFromParsingName(path, IntPtr.Zero, 0, ref iid, out st) != 0 || st == null) return false;
                if (video)
                {
                    w = (int)PropNumber(st, "64440491-4C8B-11D1-8B70-080036B11A03", 3);      // System.Video.FrameWidth
                    h = (int)PropNumber(st, "64440491-4C8B-11D1-8B70-080036B11A03", 4);      // System.Video.FrameHeight
                }
                else
                {
                    w = (int)PropNumber(st, "6444048F-4C8B-11D1-8B70-080036B11A03", 3);      // System.Image.HorizontalSize
                    h = (int)PropNumber(st, "6444048F-4C8B-11D1-8B70-080036B11A03", 4);      // System.Image.VerticalSize
                }
                seconds = PropNumber(st, "64440490-4C8B-11D1-8B70-080036B11A03", 3) / 10000000.0;   // System.Media.Duration (100 ns)
                if (w < 0 || w > 100000 || h < 0 || h > 100000) { w = 0; h = 0; }
                if (seconds < 0 || seconds > 1000000) seconds = 0;
                return w > 0 || seconds > 0;
            }
            catch { return false; }
            finally { if (st != null) { try { Marshal.ReleaseComObject(st); } catch { } } }
        }

        // ---------- recycle bin / shell verbs ----------
        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        struct SHFILEOPSTRUCT
        {
            public IntPtr hwnd;
            public uint wFunc;
            public string pFrom;
            public string pTo;
            public ushort fFlags;
            public bool fAnyOperationsAborted;
            public IntPtr hNameMappings;
            public string lpszProgressTitle;
        }
        [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
        static extern int SHFileOperation(ref SHFILEOPSTRUCT op);

        public static bool Recycle(string[] paths)
        {
            StringBuilder sb = new StringBuilder();
            foreach (string p in paths) { sb.Append(p); sb.Append('\0'); }
            sb.Append('\0');
            SHFILEOPSTRUCT op = new SHFILEOPSTRUCT();
            op.wFunc = 3; // FO_DELETE
            op.pFrom = sb.ToString();
            op.fFlags = 0x40 | 0x10 | 0x4 | 0x400; // ALLOWUNDO | NOCONFIRMATION | SILENT | NOERRORUI
            return SHFileOperation(ref op) == 0;
        }

        /// <summary>Recycle Bin only, no window. If Windows could not recycle an item (too big for the bin) it asks before deleting it for good, instead of doing that silently.</summary>
        public static bool RecycleOnly(string[] paths)
        {
            StringBuilder sb = new StringBuilder();
            foreach (string p in paths) { sb.Append(p); sb.Append('\0'); }
            sb.Append('\0');
            SHFILEOPSTRUCT op = new SHFILEOPSTRUCT();
            op.wFunc = 3; op.pFrom = sb.ToString();
            op.fFlags = 0x40 | 0x10 | 0x4 | 0x400 | 0x4000; // ALLOWUNDO | NOCONFIRMATION | SILENT | NOERRORUI | WANTNUKEWARNING
            return SHFileOperation(ref op) == 0;
        }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        struct SHELLEXECUTEINFO
        {
            public int cbSize;
            public uint fMask;
            public IntPtr hwnd;
            public string lpVerb;
            public string lpFile;
            public string lpParameters;
            public string lpDirectory;
            public int nShow;
            public IntPtr hInstApp;
            public IntPtr lpIDList;
            public string lpClass;
            public IntPtr hkeyClass;
            public uint dwHotKey;
            public IntPtr hIcon;
            public IntPtr hProcess;
        }
        [DllImport("shell32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        static extern bool ShellExecuteEx(ref SHELLEXECUTEINFO info);

        public static bool ShellVerb(string path, string verb)
        {
            SHELLEXECUTEINFO i = new SHELLEXECUTEINFO();
            i.cbSize = Marshal.SizeOf(typeof(SHELLEXECUTEINFO));
            i.lpVerb = verb;
            i.lpFile = path;
            i.nShow = 1;
            i.fMask = 0x0000000C | 0x400; // INVOKEIDLIST | FLAG_NO_UI
            return ShellExecuteEx(ref i);
        }

        [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
        static extern int SHParseDisplayName(string name, IntPtr bindCtx, out IntPtr pidl, uint sfgaoIn, out uint sfgaoOut);
        [DllImport("shell32.dll")]
        static extern int SHOpenFolderAndSelectItems(IntPtr pidlFolder, uint cidl, IntPtr apidl, uint flags);

        /// <summary>Opens a real Windows Explorer window with the item selected (does not go through the folder "open" verb).</summary>
        public static bool RevealInExplorer(string path)
        {
            IntPtr pidl = IntPtr.Zero;
            try
            {
                uint attrs;
                if (SHParseDisplayName(path, IntPtr.Zero, out pidl, 0, out attrs) != 0 || pidl == IntPtr.Zero) return false;
                return SHOpenFolderAndSelectItems(pidl, 0, IntPtr.Zero, 0) == 0;
            }
            catch { return false; }
            finally { if (pidl != IntPtr.Zero) Marshal.FreeCoTaskMem(pidl); }
        }

        // ---------- window chrome ----------
        [DllImport("dwmapi.dll")]
        static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int value, int size);

        /// <summary>Colours the title bar to match the theme and gives the window a visible 1px edge (Windows 11).</summary>
        public static void DarkTitleBar(Window w, Color caption)
        {
            try
            {
                IntPtr h = new WindowInteropHelper(w).Handle;
                if (h == IntPtr.Zero) return;
                int on = Theme.IsLight ? 0 : 1;
                DwmSetWindowAttribute(h, 20, ref on, 4);          // DWMWA_USE_IMMERSIVE_DARK_MODE
                int c = caption.R | (caption.G << 8) | (caption.B << 16);
                DwmSetWindowAttribute(h, 35, ref c, 4);           // DWMWA_CAPTION_COLOR
                Color e = Theme.Edge;
                int ec = e.R | (e.G << 8) | (e.B << 16);
                DwmSetWindowAttribute(h, 34, ref ec, 4);          // DWMWA_BORDER_COLOR
                Color t = Theme.IsLight ? Color.FromRgb(31, 35, 40) : Color.FromRgb(230, 237, 243);
                int tc = t.R | (t.G << 8) | (t.B << 16);
                DwmSetWindowAttribute(h, 36, ref tc, 4);          // DWMWA_TEXT_COLOR
            }
            catch { }
        }

        // ---------- global hotkey ----------
        [DllImport("user32.dll", SetLastError = true)]
        public static extern bool RegisterHotKey(IntPtr hWnd, int id, uint fsModifiers, uint vk);
        [DllImport("user32.dll")]
        public static extern bool UnregisterHotKey(IntPtr hWnd, int id);
        [DllImport("user32.dll")]
        public static extern bool SetForegroundWindow(IntPtr hWnd);

        // ---------- copy engine ----------
        public delegate uint CopyProgressRoutine(long total, long transferred, long streamSize, long streamTransferred, uint streamNo, uint reason, IntPtr hSrc, IntPtr hDst, IntPtr data);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        public static extern bool CopyFileEx(string src, string dst, CopyProgressRoutine cb, IntPtr data, ref int cancel, uint flags);

        // ---------- memory trim when hidden in the tray ----------
        [DllImport("kernel32.dll")]
        static extern bool SetProcessWorkingSetSize(IntPtr proc, IntPtr min, IntPtr max);
        public static void TrimMemory()
        {
            try
            {
                GC.Collect(); GC.WaitForPendingFinalizers(); GC.Collect();
                SetProcessWorkingSetSize(System.Diagnostics.Process.GetCurrentProcess().Handle, new IntPtr(-1), new IntPtr(-1));
            }
            catch { }
        }
    }
}
