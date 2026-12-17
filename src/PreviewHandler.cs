// HyperPane - Designed by Nadhim Al.riyami
// Quick Look for documents. Uses the same "preview handlers" Windows Explorer's preview pane uses, so PDF, Word,
// Excel, PowerPoint and any other type with a handler installed on this PC is shown properly. When a type has no
// handler, DocText pulls the plain text out of .docx / .odt so there is still something to read.
using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.ComTypes;
using System.Text;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Interop;

namespace HyperPane
{
    [StructLayout(LayoutKind.Sequential)]
    struct PvRect { public int Left, Top, Right, Bottom; }

    [ComImport, Guid("8895b1c6-b41f-4c1c-a562-0d564250836f"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IPreviewHandler
    {
        [PreserveSig] int SetWindow(IntPtr hwnd, ref PvRect rect);
        [PreserveSig] int SetRect(ref PvRect rect);
        [PreserveSig] int DoPreview();
        [PreserveSig] int Unload();
        [PreserveSig] int SetFocus();
        [PreserveSig] int QueryFocus(out IntPtr hwnd);
        [PreserveSig] int TranslateAccelerator(IntPtr msg);
    }

    [ComImport, Guid("b7d14566-0509-4cce-a71f-0a554233bd9b"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IInitializeWithFile
    {
        [PreserveSig] int Initialize([MarshalAs(UnmanagedType.LPWStr)] string path, uint mode);
    }

    [ComImport, Guid("b824b49d-22ac-4161-ac8a-9916e8fa3f7f"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IInitializeWithStream
    {
        [PreserveSig] int Initialize(IStream stream, uint mode);
    }

    [ComImport, Guid("7f73be3f-fb79-493c-a6c7-7ee14e245841"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IInitializeWithItem
    {
        [PreserveSig] int Initialize([MarshalAs(UnmanagedType.IUnknown)] object item, uint mode);
    }

    /// <summary>A plain child window inside the WPF window for the preview handler to draw into.</summary>
    sealed class PreviewHost : HwndHost
    {
        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        static extern IntPtr CreateWindowExW(int exStyle, string cls, string name, int style, int x, int y, int w, int h, IntPtr parent, IntPtr menu, IntPtr inst, IntPtr param);
        [DllImport("user32.dll")]
        static extern bool DestroyWindow(IntPtr hwnd);

        public IntPtr Hwnd = IntPtr.Zero;
        public event Action Resized;

        protected override HandleRef BuildWindowCore(HandleRef parent)
        {
            // WS_CHILD | WS_VISIBLE | WS_CLIPCHILDREN
            Hwnd = CreateWindowExW(0, "static", "", 0x40000000 | 0x10000000 | 0x02000000, 0, 0, 16, 16, parent.Handle, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero);
            return new HandleRef(this, Hwnd);
        }
        protected override void DestroyWindowCore(HandleRef hwnd) { try { DestroyWindow(hwnd.Handle); } catch { } Hwnd = IntPtr.Zero; }
        protected override void OnWindowPositionChanged(Rect rc)
        {
            base.OnWindowPositionChanged(rc);
            Action a = Resized; if (a != null) a();
        }
    }

    static class PreviewHandlers
    {
        [DllImport("shlwapi.dll", CharSet = CharSet.Unicode)]
        static extern int AssocQueryStringW(int flags, int str, string assoc, string extra, StringBuilder buf, ref int len);
        [DllImport("ole32.dll")]
        static extern int CoCreateInstance(ref Guid clsid, IntPtr outer, int context, ref Guid iid, [MarshalAs(UnmanagedType.IUnknown)] out object obj);
        [DllImport("shlwapi.dll", CharSet = CharSet.Unicode)]
        static extern int SHCreateStreamOnFileEx(string file, uint mode, uint attributes, bool create, IntPtr template, out IStream stream);
        [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
        static extern int SHCreateItemFromParsingName(string path, IntPtr bindCtx, ref Guid iid, [MarshalAs(UnmanagedType.IUnknown)] out object item);
        [DllImport("user32.dll")]
        static extern bool GetClientRect(IntPtr hwnd, out PvRect rect);

        static readonly Dictionary<string, Guid> found = new Dictionary<string, Guid>(StringComparer.OrdinalIgnoreCase);

        /// <summary>The preview handler Windows has registered for this extension, or null.</summary>
        public static Guid? Find(string ext)
        {
            if (string.IsNullOrEmpty(ext)) return null;
            Guid g;
            if (found.TryGetValue(ext, out g)) return g == Guid.Empty ? (Guid?)null : g;
            g = Guid.Empty;
            try
            {
                StringBuilder sb = new StringBuilder(128); int len = sb.Capacity;
                // 0x4 = fall back to the "*" entry, 16 = shell extension for the given interface (IPreviewHandler)
                if (AssocQueryStringW(0x4, 16, "." + ext, "{8895b1c6-b41f-4c1c-a562-0d564250836f}", sb, ref len) == 0) Guid.TryParse(sb.ToString(), out g);
            }
            catch { g = Guid.Empty; }
            found[ext] = g;
            return g == Guid.Empty ? (Guid?)null : g;
        }

        /// <summary>Starts the handler for a file inside the given child window. Returns the handler, or null if it could not show the file.</summary>
        public static object Open(Guid clsid, string file, IntPtr hwnd)
        {
            object o = null;
            try
            {
                Guid unk = new Guid("00000000-0000-0000-C000-000000000046");
                // 4 = run it in its own helper process, as Explorer does, so a faulty handler cannot take HyperPane down
                if (CoCreateInstance(ref clsid, IntPtr.Zero, 4, ref unk, out o) != 0 || o == null)
                    o = Activator.CreateInstance(Type.GetTypeFromCLSID(clsid, true));
                bool init = false;
                IInitializeWithStream ws = o as IInitializeWithStream;
                if (ws != null)
                {
                    IStream st;
                    if (SHCreateStreamOnFileEx(file, 0x40, 0, false, IntPtr.Zero, out st) == 0 && st != null) init = ws.Initialize(st, 0) == 0;   // read, share with everyone
                }
                if (!init)
                {
                    IInitializeWithFile wf = o as IInitializeWithFile;
                    if (wf != null) init = wf.Initialize(file, 0) == 0;
                }
                if (!init)
                {
                    IInitializeWithItem wi = o as IInitializeWithItem;
                    if (wi != null)
                    {
                        Guid shellItem = new Guid("43826d1e-e718-42ee-bc55-a1e261c37bfe"); object item;
                        if (SHCreateItemFromParsingName(file, IntPtr.Zero, ref shellItem, out item) == 0 && item != null) init = wi.Initialize(item, 0) == 0;
                    }
                }
                IPreviewHandler ph = o as IPreviewHandler;
                if (!init || ph == null) { Close(o); return null; }
                PvRect r; GetClientRect(hwnd, out r);
                if (ph.SetWindow(hwnd, ref r) != 0) { Close(o); return null; }
                ph.SetRect(ref r);
                if (ph.DoPreview() != 0) { Close(o); return null; }
                return o;
            }
            catch (Exception ex) { Log.Error("preview-handler", ex); Close(o); return null; }
        }

        public static void Resize(object handler, IntPtr hwnd)
        {
            try
            {
                IPreviewHandler ph = handler as IPreviewHandler;
                if (ph == null || hwnd == IntPtr.Zero) return;
                PvRect r; GetClientRect(hwnd, out r);
                ph.SetRect(ref r);
            }
            catch { }
        }

        public static void Close(object handler)
        {
            if (handler == null) return;
            try { IPreviewHandler ph = handler as IPreviewHandler; if (ph != null) ph.Unload(); } catch { }
            try { Marshal.FinalReleaseComObject(handler); } catch { }
        }
    }

    /// <summary>Plain text out of word-processor files, for PCs without a preview handler for them.</summary>
    static class DocText
    {
        public static bool Handles(string ext) { return ext == "docx" || ext == "docm" || ext == "dotx" || ext == "odt"; }

        /// <summary>Returns the document's text, or null if it cannot be read.</summary>
        public static string Read(string path, string ext)
        {
            try
            {
                string entry = ext == "odt" ? "content.xml" : "word/document.xml";
                string xml;
                using (FileStream fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                using (ZipArchive zip = new ZipArchive(fs, ZipArchiveMode.Read))
                {
                    ZipArchiveEntry e = zip.GetEntry(entry);
                    if (e == null) return null;
                    using (StreamReader sr = new StreamReader(e.Open(), Encoding.UTF8)) xml = sr.ReadToEnd();
                }
                StringBuilder sb = new StringBuilder();
                if (ext == "odt")
                {
                    foreach (Match p in Regex.Matches(xml, @"<text:(p|h)[ >].*?</text:\1>|<text:(p|h)\s*/>", RegexOptions.Singleline))
                    {
                        string t = Regex.Replace(p.Value, @"<text:tab\s*/>", "\t");
                        t = Regex.Replace(t, @"<text:line-break\s*/>", "\n");
                        sb.AppendLine(System.Net.WebUtility.HtmlDecode(Regex.Replace(t, "<[^>]+>", "")));
                    }
                }
                else
                {
                    foreach (Match p in Regex.Matches(xml, @"<w:p[ >].*?</w:p>|<w:p/>", RegexOptions.Singleline))
                    {
                        foreach (Match t in Regex.Matches(p.Value, @"<w:t(?:\s[^>]*)?>(.*?)</w:t>|<w:tab\s*/>|<w:br\s*/>|<w:cr\s*/>", RegexOptions.Singleline))
                        {
                            if (t.Value.StartsWith("<w:tab")) sb.Append('\t');
                            else if (t.Value.StartsWith("<w:br") || t.Value.StartsWith("<w:cr")) sb.AppendLine();
                            else sb.Append(System.Net.WebUtility.HtmlDecode(t.Groups[1].Value));
                        }
                        sb.AppendLine();
                    }
                }
                return sb.ToString();
            }
            catch { return null; }
        }
    }
}
