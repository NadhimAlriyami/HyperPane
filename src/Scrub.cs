// HyperPane - Designed by Nadhim Al.riyami
// Scrub: finds and removes hidden metadata and AI-generation traces (offline, nothing is re-encoded).
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Windows.Media.Imaging;

namespace HyperPane
{
    /// <summary>One thing found in a file. Mode: 0 = will be removed, 1 = kept on purpose, 2 = found but this version cannot remove it.</summary>
    sealed class Trace { public string Cat, What, Tag; public int Mode; }

    sealed class ScrubInfo
    {
        public string Path, Kind, Note; public bool Supported = true; public long Size;
        public List<Trace> Traces = new List<Trace>();
        public void Add(string cat, string what) { Add(cat, what, null, 0); }
        public void Add(string cat, string what, string tag, int mode) { Trace t = new Trace(); t.Cat = cat; t.What = what; t.Tag = tag; t.Mode = mode; Traces.Add(t); }
        public int Removable { get { return Traces.Count(delegate(Trace t) { return t.Mode == 0; }); } }
        public bool Has(string cat) { return Traces.Any(delegate(Trace t) { return t.Cat == cat && t.Mode == 0; }); }
    }

    sealed class ScrubOpts { public bool KeepIcc = true, KeepOrient = true, Stamp, DatesNow, Replace, Unity = true; public string Author = "", Copyright = "", Title = "", Desc = "", Keywords = "", Software = "", Company = "", Web = "", Suffix = "_clean"; public string Ffmpeg;
        public bool Backup = true, KeepAds; public DateTime? CustomDate; }

    sealed class ScrubResult { public string Path, Out, Msg; public int Removed; public bool Ok, Verified; public long Before, After; }

    static class Scrub
    {
        public const string CAI = "AI prompts & provenance", CGPS = "Location / GPS", CPPL = "People & ownership", CDEV = "Device & software", CDATE = "Dates & history", CHID = "Hidden data & previews", CWIN = "Windows / file system";
        public static readonly string[] Cats = { CAI, CGPS, CPPL, CDEV, CDATE, CHID, CWIN };
        static readonly Encoding L1 = Encoding.GetEncoding(28591);

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)] static extern uint GetFileAttributesW(string p);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)] static extern bool DeleteFileW(string p);

        static readonly string[] SkipDirs = { "Library", "Temp", "Logs", "obj", "UserSettings", ".git", ".vs", "node_modules" };

        public static string KindOf(string path)
        {
            string e = System.IO.Path.GetExtension(path).TrimStart('.').ToLowerInvariant();
            switch (e)
            {
                case "jpg": case "jpeg": return "jpeg";
                case "png": return "png";
                case "webp": return "webp";
                case "gif": return "gif";
                case "docx": case "xlsx": case "pptx": case "docm": case "xlsm": case "pptm": case "dotx": case "xltx": case "potx": return "office";
                case "odt": case "ods": case "odp": return "odf";
                case "mp3": return "mp3";
                case "mp4": case "m4v": case "mov": case "m4a": case "mkv": case "webm": case "avi": case "flac": case "ogg": case "wav": return "av";
                case "pdf": return "pdf";
                case "txt": case "md": case "markdown": case "rst": return "text";
            }
            return null;
        }

        /// <summary>True for paths Unity manages itself; these are never touched while Unity-safe mode is on.</summary>
        public static bool UnitySkip(string path)
        {
            if (path.EndsWith(".meta", StringComparison.OrdinalIgnoreCase)) return true;
            string[] parts = path.Split('\\', '/');
            for (int i = 0; i < parts.Length - 1; i++) foreach (string s in SkipDirs) if (string.Equals(parts[i], s, StringComparison.OrdinalIgnoreCase)) return true;
            return false;
        }

        /// <summary>Folder of the Unity project that contains this file (has Assets and ProjectSettings), or null.</summary>
        public static string UnityRoot(string path)
        {
            try
            {
                string d = System.IO.Path.GetDirectoryName(path);
                while (!string.IsNullOrEmpty(d))
                {
                    if (Directory.Exists(System.IO.Path.Combine(d, "Assets")) && Directory.Exists(System.IO.Path.Combine(d, "ProjectSettings"))) return d;
                    d = System.IO.Path.GetDirectoryName(d);
                }
            }
            catch { }
            return null;
        }

        // ------------------------------------------------------------------ small helpers
        static int U16(byte[] d, int p, bool le) { if (p < 0 || p + 2 > d.Length) return 0; return le ? d[p] | (d[p + 1] << 8) : (d[p] << 8) | d[p + 1]; }
        static uint U32(byte[] d, int p, bool le)
        {
            if (p < 0 || p + 4 > d.Length) return 0;
            return le ? (uint)(d[p] | (d[p + 1] << 8) | (d[p + 2] << 16) | (d[p + 3] << 24)) : (uint)((d[p] << 24) | (d[p + 1] << 16) | (d[p + 2] << 8) | d[p + 3]);
        }
        static uint BE32(byte[] d, int p) { return U32(d, p, false); }
        static bool Is(byte[] d, int p, string s) { if (p < 0 || p + s.Length > d.Length) return false; for (int i = 0; i < s.Length; i++) if (d[p + i] != (byte)s[i]) return false; return true; }
        static string Str(byte[] d, int p, int n) { if (p < 0 || n <= 0) return ""; if (p + n > d.Length) n = d.Length - p; if (n <= 0) return ""; return L1.GetString(d, p, n); }
        static void Put32(List<byte> o, uint v) { o.Add((byte)(v >> 24)); o.Add((byte)(v >> 16)); o.Add((byte)(v >> 8)); o.Add((byte)v); }
        static void PutL32(List<byte> o, uint v) { o.Add((byte)v); o.Add((byte)(v >> 8)); o.Add((byte)(v >> 16)); o.Add((byte)(v >> 24)); }
        static void PutBytes(List<byte> o, byte[] b, int s, int e) { for (int i = s; i < e; i++) o.Add(b[i]); }
        static string Xml(string s) { return (s ?? "").Replace("&", "&amp;").Replace("<", "&lt;").Replace(">", "&gt;"); }

        static readonly string[] AiMarks = { "Steps:", "Sampler:", "CFG scale", "Negative prompt", "midjourney", "stable diffusion", "\"prompt\"", "\"workflow\"", "comfyui", "novelai", "dall-e", "dalle", "firefly", "trainedAlgorithmicMedia", "invokeai", "Google AI", "made with google", "gemini", "imagen", "nano banana", "synthid", "openai", "chatgpt", "gpt-image", "sora", "leonardo.ai", "ideogram", "flux", "kling", "runway", "adobe firefly", "algorithmicMedia", "digitalsourcetype", "contentcredentials", "content credentials", "jumbf", "cai:", "c2pa.", "AI generated", "ai-generated", "generated by ai", "generative ", "sd-metadata", "c2pa", "Dream" };
        static bool LooksAi(string t)
        {
            if (string.IsNullOrEmpty(t)) return false;
            foreach (string m in AiMarks) if (t.IndexOf(m, StringComparison.OrdinalIgnoreCase) >= 0) return true;
            return false;
        }

        static void XmpScan(string x, ScrubInfo si)
        {
            if (LooksAi(x)) si.Add(CAI, "XMP holds AI-generation or content-credential data");
            if (x.IndexOf("CreatorTool", StringComparison.OrdinalIgnoreCase) >= 0) si.Add(CDEV, "XMP: creating software", "stamp", 0);
            if (x.IndexOf("dc:creator", StringComparison.OrdinalIgnoreCase) >= 0 || x.IndexOf("rights", StringComparison.OrdinalIgnoreCase) >= 0) si.Add(CPPL, "XMP: creator / rights", "author", 0);
            if (x.IndexOf("History", StringComparison.OrdinalIgnoreCase) >= 0) si.Add(CDATE, "XMP: edit history");
            if (x.IndexOf("gps", StringComparison.OrdinalIgnoreCase) >= 0) si.Add(CGPS, "XMP: GPS position");
            si.Add(CHID, "XMP data block", "stamp", 0);
        }

        // ------------------------------------------------------------------ EXIF
        static string TiffStr(byte[] d, int t, bool le, int ent)
        {
            int type = U16(d, ent + 2, le); long cnt = U32(d, ent + 4, le);
            if (type != 2 || cnt <= 0 || cnt > 4096) return "";
            int p = cnt <= 4 ? ent + 8 : t + (int)U32(d, ent + 8, le);
            return Str(d, p, (int)cnt).Trim('\0', ' ');
        }

        /// <summary>Reads an EXIF block (TIFF structure starting at t) and reports what it contains. Returns the orientation (0 = none).</summary>
        static int ExifScan(byte[] d, int t, ScrubInfo si)
        {
            int orient = 0;
            try
            {
                if (t + 8 > d.Length) return 0;
                bool le;
                if (Is(d, t, "II")) le = true; else if (Is(d, t, "MM")) le = false; else return 0;
                int ifd0 = t + (int)U32(d, t + 4, le);
                int n = U16(d, ifd0, le);
                int exifPtr = 0, gpsPtr = 0;
                for (int i = 0; i < n && i < 200; i++)
                {
                    int e = ifd0 + 2 + i * 12; int tag = U16(d, e, le);
                    switch (tag)
                    {
                        case 0x0112: orient = U16(d, e + 8, le); break;
                        case 0x010F: case 0x0110: { string s = TiffStr(d, t, le, e); if (s.Length > 0) si.Add(CDEV, (tag == 0x010F ? "Camera make: " : "Camera model: ") + s); break; }
                        case 0x0131: { string s = TiffStr(d, t, le, e); if (s.Length > 0) { si.Add(CDEV, "Software: " + s, "stamp", 0); if (LooksAi(s)) si.Add(CAI, "Software tag names an AI tool: " + s); } break; }
                        case 0x0132: { string s = TiffStr(d, t, le, e); if (s.Length > 0) si.Add(CDATE, "Date modified: " + s); break; }
                        case 0x013B: { string s = TiffStr(d, t, le, e); if (s.Length > 0) si.Add(CPPL, "Artist: " + s, "author", 0); break; }
                        case 0x8298: { string s = TiffStr(d, t, le, e); if (s.Length > 0) si.Add(CPPL, "Copyright: " + s, "copyright", 0); break; }
                        case 0x010E: { string s = TiffStr(d, t, le, e); if (s.Length > 0) { si.Add(CHID, "Image description", "stamp", 0); if (LooksAi(s)) si.Add(CAI, "Description holds AI prompt data"); } break; }
                        case 0x8769: exifPtr = t + (int)U32(d, e + 8, le); break;
                        case 0x8825: gpsPtr = t + (int)U32(d, e + 8, le); break;
                        case 0x9C9B: case 0x9C9D: case 0x9C9C: si.Add(CPPL, "Windows author / title / comment fields"); break;
                    }
                }
                if (exifPtr > t)
                {
                    int m = U16(d, exifPtr, le);
                    for (int i = 0; i < m && i < 200; i++)
                    {
                        int e = exifPtr + 2 + i * 12; int tag = U16(d, e, le);
                        switch (tag)
                        {
                            case 0x9003: case 0x9004: { string s = TiffStr(d, t, le, e); if (s.Length > 0) si.Add(CDATE, "Date taken: " + s); break; }
                            case 0xA430: { string s = TiffStr(d, t, le, e); if (s.Length > 0) si.Add(CPPL, "Camera owner: " + s); break; }
                            case 0xA431: case 0xA435: si.Add(CDEV, "Camera or lens serial number"); break;
                            case 0xA434: { string s = TiffStr(d, t, le, e); if (s.Length > 0) si.Add(CDEV, "Lens: " + s); break; }
                            case 0x927C: si.Add(CDEV, "Maker notes (camera-specific data)"); break;
                            case 0xA420: si.Add(CHID, "Unique image ID"); break;
                            case 0x9286: si.Add(CHID, "User comment"); { int cnt = (int)U32(d, e + 4, le); int p = cnt <= 4 ? e + 8 : t + (int)U32(d, e + 8, le); if (LooksAi(Str(d, p, Math.Min(cnt, 20000)))) si.Add(CAI, "User comment holds AI prompt data"); } break;
                        }
                    }
                }
                if (gpsPtr > t)
                {
                    int g = U16(d, gpsPtr, le);
                    if (g > 0) si.Add(CGPS, "GPS coordinates (" + g + " fields)");
                }
                int next = (int)U32(d, ifd0 + 2 + n * 12, le);
                if (next > 0) si.Add(CHID, "Embedded thumbnail picture");
            }
            catch { }
            return orient;
        }

        /// <summary>Smallest valid EXIF TIFF block holding only orientation and, if given, artist and copyright. Null if there is nothing to write.</summary>
        /// <summary>The XMP packet for my metadata (title, description, keywords, creator, rights, tool, company, website). Null when nothing is set.</summary>
        static string BuildXmp(ScrubOpts o)
        {
            if (!o.Stamp) return null;
            StringBuilder x = new StringBuilder();
            if (!string.IsNullOrEmpty(o.Title)) x.Append("<dc:title><rdf:Alt><rdf:li xml:lang=\"x-default\">" + Xml(o.Title) + "</rdf:li></rdf:Alt></dc:title>");
            if (!string.IsNullOrEmpty(o.Desc)) x.Append("<dc:description><rdf:Alt><rdf:li xml:lang=\"x-default\">" + Xml(o.Desc) + "</rdf:li></rdf:Alt></dc:description>");
            if (!string.IsNullOrEmpty(o.Author)) x.Append("<dc:creator><rdf:Seq><rdf:li>" + Xml(o.Author) + "</rdf:li></rdf:Seq></dc:creator>");
            if (!string.IsNullOrEmpty(o.Copyright)) x.Append("<dc:rights><rdf:Alt><rdf:li xml:lang=\"x-default\">" + Xml(o.Copyright) + "</rdf:li></rdf:Alt></dc:rights>");
            if (!string.IsNullOrEmpty(o.Keywords)) { x.Append("<dc:subject><rdf:Bag>"); foreach (string k in o.Keywords.Split(',')) if (k.Trim().Length > 0) x.Append("<rdf:li>" + Xml(k.Trim()) + "</rdf:li>"); x.Append("</rdf:Bag></dc:subject>"); }
            if (!string.IsNullOrEmpty(o.Software)) x.Append("<xmp:CreatorTool>" + Xml(o.Software) + "</xmp:CreatorTool>");
            if (!string.IsNullOrEmpty(o.Company)) x.Append("<photoshop:Credit>" + Xml(o.Company) + "</photoshop:Credit>");
            if (!string.IsNullOrEmpty(o.Web)) x.Append("<Iptc4xmpCore:CreatorContactInfo rdf:parseType=\"Resource\"><Iptc4xmpCore:CiUrlWork>" + Xml(o.Web) + "</Iptc4xmpCore:CiUrlWork></Iptc4xmpCore:CreatorContactInfo>");
            if (x.Length == 0) return null;
            return "<x:xmpmeta xmlns:x=\"adobe:ns:meta/\"><rdf:RDF xmlns:rdf=\"http://www.w3.org/1999/02/22-rdf-syntax-ns#\"><rdf:Description rdf:about=\"\" xmlns:dc=\"http://purl.org/dc/elements/1.1/\" xmlns:xmp=\"http://ns.adobe.com/xap/1.0/\" xmlns:photoshop=\"http://ns.adobe.com/photoshop/1.0/\" xmlns:Iptc4xmpCore=\"http://iptc.org/std/Iptc4xmpCore/1.0/xmlns/\">" + x + "</rdf:Description></rdf:RDF></x:xmpmeta>";
        }

        static byte[] BuildTiff(int orient, string artist, string copyright, string desc, string software)
        {
            List<object[]> ents = new List<object[]>();
            if (orient > 0) ents.Add(new object[] { 0x0112, 3, (object)orient });
            if (!string.IsNullOrEmpty(desc)) ents.Add(new object[] { 0x010E, 2, Encoding.UTF8.GetBytes(desc + "\0") });
            if (!string.IsNullOrEmpty(software)) ents.Add(new object[] { 0x0131, 2, Encoding.UTF8.GetBytes(software + "\0") });
            if (!string.IsNullOrEmpty(artist)) ents.Add(new object[] { 0x013B, 2, Encoding.UTF8.GetBytes(artist + "\0") });
            if (!string.IsNullOrEmpty(copyright)) ents.Add(new object[] { 0x8298, 2, Encoding.UTF8.GetBytes(copyright + "\0") });
            if (ents.Count == 0) return null;
            List<byte> o = new List<byte>(); List<byte> data = new List<byte>();
            o.Add((byte)'I'); o.Add((byte)'I'); o.Add(42); o.Add(0); PutL32(o, 8);
            o.Add((byte)ents.Count); o.Add(0);
            int dataStart = 8 + 2 + ents.Count * 12 + 4;
            foreach (object[] e in ents)
            {
                int tag = (int)e[0], type = (int)e[1];
                o.Add((byte)tag); o.Add((byte)(tag >> 8)); o.Add((byte)type); o.Add((byte)(type >> 8));
                if (type == 3) { PutL32(o, 1); int v = (int)e[2]; o.Add((byte)v); o.Add((byte)(v >> 8)); o.Add(0); o.Add(0); }
                else
                {
                    byte[] s = (byte[])e[2]; PutL32(o, (uint)s.Length);
                    if (s.Length <= 4) { for (int i = 0; i < 4; i++) o.Add(i < s.Length ? s[i] : (byte)0); }
                    else { PutL32(o, (uint)(dataStart + data.Count)); data.AddRange(s); if (data.Count % 2 == 1) data.Add(0); }
                }
            }
            PutL32(o, 0); o.AddRange(data);
            return o.ToArray();
        }

        // ------------------------------------------------------------------ JPEG
        struct Seg { public int M, Start, End; }

        static List<Seg> JpegWalk(byte[] d, out int eoiEnd)
        {
            List<Seg> l = new List<Seg>(); int p = 2; eoiEnd = -1;
            while (p + 2 <= d.Length)
            {
                if (d[p] != 0xFF) break;
                int m = d[p + 1];
                if (m == 0xFF) { p++; continue; }
                Seg s = new Seg(); s.M = m; s.Start = p;
                if (m == 0xD9) { s.End = p + 2; l.Add(s); eoiEnd = p + 2; return l; }
                if (m == 0x00 || m == 0x01 || (m >= 0xD0 && m <= 0xD8)) { s.End = p + 2; l.Add(s); p += 2; continue; }
                if (p + 4 > d.Length) break;
                int len = (d[p + 2] << 8) | d[p + 3]; int e = p + 2 + len; if (e > d.Length) break;
                if (m == 0xDA)
                {
                    int q = e;
                    while (q + 1 < d.Length) { if (d[q] == 0xFF && d[q + 1] != 0x00 && d[q + 1] != 0xFF && !(d[q + 1] >= 0xD0 && d[q + 1] <= 0xD7)) break; q++; }
                    e = (q + 1 >= d.Length) ? d.Length : q;
                }
                s.End = e; l.Add(s); p = e;
            }
            return l;
        }

        static void InspectJpeg(byte[] d, ScrubInfo si)
        {
            if (d.Length < 4 || d[0] != 0xFF || d[1] != 0xD8) { si.Note = "Not a valid JPEG"; si.Supported = false; return; }
            int eoi; List<Seg> segs = JpegWalk(d, out eoi);
            foreach (Seg s in segs)
            {
                int body = s.Start + 4;
                if (s.M == 0xE1)
                {
                    if (Is(d, body, "Exif\0\0")) { int o = ExifScan(d, body + 6, si); if (o > 0) si.Add(CHID, "Orientation (kept so the picture stays upright)", null, 1); }
                    else if (Is(d, body, "http://ns.adobe.com/xap/1.0/")) XmpScan(Str(d, body, Math.Min(s.End - body, 200000)), si);
                    else si.Add(CHID, "Extra data block (APP1)");
                }
                else if (s.M == 0xE2)
                {
                    if (Is(d, body, "ICC_PROFILE")) si.Add(CHID, "Colour profile (ICC)", null, 1);
                    else if (Is(d, body, "MPF")) si.Add(CHID, "Multi-picture data (embedded previews)");
                    else si.Add(CHID, "Extra data block (APP2)");
                }
                else if (s.M == 0xEB || s.M == 0xEC) { if (Is(d, body, "JP") || Is(d, body, "Ducky")) si.Add(CAI, "JUMBF / content credentials (C2PA)"); else si.Add(CDEV, "Vendor data block"); }
                else if (s.M == 0xED) si.Add(CPPL, "Photoshop / IPTC block (caption, credit, keywords)");
                else if (s.M == 0xFE) { string c = Str(d, body, s.End - body); si.Add(CHID, "Comment"); if (LooksAi(c)) si.Add(CAI, "Comment holds AI prompt data"); }
                else if (s.M == 0xE0 && Is(d, body, "JFXX")) si.Add(CHID, "Embedded thumbnail (JFXX)");
                else if (s.M == 0xE0 && Is(d, body, "JFIF") && s.End - s.Start > 18 && (d[body + 12] != 0 || d[body + 13] != 0)) si.Add(CHID, "Embedded thumbnail (JFIF)");
                else if ((s.M == 0xE3 || s.M == 0xE4 || s.M == 0xE5 || s.M == 0xE6 || s.M == 0xE7 || s.M == 0xE8 || s.M == 0xE9 || s.M == 0xEA || s.M == 0xEF)) si.Add(CDEV, "Vendor data block (APP" + (s.M - 0xE0) + ")");
            }
            if (eoi >= 0 && eoi < d.Length) si.Add(CHID, "Hidden data after the end of the picture (" + Fmt.Size(d.Length - eoi) + ")");
        }

        static byte[] CleanJpeg(byte[] d, ScrubOpts o)
        {
            int eoi; List<Seg> segs = JpegWalk(d, out eoi);
            int orient = 0; ScrubInfo tmp = new ScrubInfo();
            foreach (Seg s in segs) if (s.M == 0xE1 && Is(d, s.Start + 4, "Exif\0\0")) { int x = ExifScan(d, s.Start + 10, tmp); if (x > 0) orient = x; }
            byte[] tiff = BuildTiff(o.KeepOrient ? orient : 0, o.Stamp ? o.Author : null, o.Stamp ? o.Copyright : null, o.Stamp ? o.Desc : null, o.Stamp ? o.Software : null);
            List<byte> r = new List<byte>(d.Length); r.Add(0xFF); r.Add(0xD8);
            bool wroteExif = false; string xmp = BuildXmp(o);
            Action writeExif = delegate
            {
                if (wroteExif || (tiff == null && xmp == null)) return; wroteExif = true;
                if (tiff != null)
                {
                    int len = 2 + 6 + tiff.Length; r.Add(0xFF); r.Add(0xE1); r.Add((byte)(len >> 8)); r.Add((byte)len);
                    r.AddRange(new byte[] { (byte)'E', (byte)'x', (byte)'i', (byte)'f', 0, 0 }); r.AddRange(tiff);
                }
                if (xmp != null)
                {
                    byte[] xb = Encoding.UTF8.GetBytes("http://ns.adobe.com/xap/1.0/\0" + xmp); if (xb.Length > 65000) return;
                    int len = 2 + xb.Length; r.Add(0xFF); r.Add(0xE1); r.Add((byte)(len >> 8)); r.Add((byte)len); r.AddRange(xb);
                }
            };
            bool sawEoi = false;
            foreach (Seg s in segs)
            {
                int body = s.Start + 4;
                if (s.M == 0xD9) { sawEoi = true; continue; }
                if (s.M >= 0xE0 && s.M <= 0xEF)
                {
                    if (s.M == 0xE0 && Is(d, body, "JFIF"))
                    {
                        if (s.End - s.Start > 18 && (d[body + 12] != 0 || d[body + 13] != 0))
                        {
                            r.AddRange(new byte[] { 0xFF, 0xE0, 0, 16 }); PutBytes(r, d, body, body + 12); r.Add(0); r.Add(0);
                        }
                        else PutBytes(r, d, s.Start, s.End);
                        writeExif(); continue;
                    }
                    if (s.M == 0xE2 && o.KeepIcc && Is(d, body, "ICC_PROFILE")) { writeExif(); PutBytes(r, d, s.Start, s.End); continue; }
                    if (s.M == 0xEE && Is(d, body, "Adobe")) { PutBytes(r, d, s.Start, s.End); continue; }
                    continue;
                }
                if (s.M == 0xFE) continue;
                writeExif();
                PutBytes(r, d, s.Start, s.End);
            }
            r.Add(0xFF); r.Add(0xD9);
            return r.ToArray();
        }

        // ------------------------------------------------------------------ PNG
        static uint[] crcTab;
        static uint Crc(byte[] b, int s, int e)
        {
            if (crcTab == null) { uint[] t = new uint[256]; for (uint n = 0; n < 256; n++) { uint c = n; for (int k = 0; k < 8; k++) c = (c & 1) != 0 ? 0xEDB88320u ^ (c >> 1) : c >> 1; t[n] = c; } crcTab = t; }
            uint v = 0xFFFFFFFFu; for (int i = s; i < e; i++) v = crcTab[(v ^ b[i]) & 0xFF] ^ (v >> 8); return v ^ 0xFFFFFFFFu;
        }
        static void PngChunk(List<byte> o, string type, byte[] data)
        {
            Put32(o, (uint)data.Length); byte[] t = Encoding.ASCII.GetBytes(type); int s = o.Count; o.AddRange(t); o.AddRange(data);
            byte[] tmp = o.GetRange(s, 4 + data.Length).ToArray(); Put32(o, Crc(tmp, 0, tmp.Length));
        }
        static byte[] TextChunk(string key, string val) { List<byte> b = new List<byte>(); b.AddRange(Encoding.UTF8.GetBytes(key)); b.Add(0); b.AddRange(Encoding.UTF8.GetBytes(val)); return b.ToArray(); }

        static readonly string[] PngKeep = { "IHDR", "PLTE", "IDAT", "IEND", "tRNS", "gAMA", "cHRM", "sRGB", "sBIT", "pHYs", "bKGD", "hIST", "sPLT", "acTL", "fcTL", "fdAT", "cICP", "mDCV", "cLLI" };

        static void InspectPng(byte[] d, ScrubInfo si)
        {
            if (!Is(d, 1, "PNG")) { si.Note = "Not a valid PNG"; si.Supported = false; return; }
            int p = 8;
            while (p + 12 <= d.Length)
            {
                int len = (int)BE32(d, p); string ty = Str(d, p + 4, 4); int b = p + 8;
                if (len < 0 || b + len + 4 > d.Length) break;
                if (ty == "tEXt" || ty == "iTXt" || ty == "zTXt")
                {
                    int z = Array.IndexOf(d, (byte)0, b, len); string key = z > b ? Str(d, b, z - b) : "text";
                    string val = ty == "tEXt" && z > 0 ? Str(d, z + 1, b + len - z - 1) : ty == "iTXt" ? Str(d, b, Math.Min(len, 200000)) : "";
                    string lk = key.ToLowerInvariant();
                    if (key == "XML:com.adobe.xmp") XmpScan(val, si);
                    else if (lk == "parameters" || lk == "prompt" || lk == "workflow" || lk == "dream" || lk == "sd-metadata" || lk == "invokeai_metadata" || lk == "invokeai_graph" || LooksAi(val)) si.Add(CAI, "Text chunk “" + key + "” holds AI prompt, settings or workflow");
                    else if (lk == "author") si.Add(CPPL, "Author: " + val, "author", 0);
                    else if (lk == "copyright") si.Add(CPPL, "Copyright: " + val, "copyright", 0);
                    else if (lk == "software") si.Add(CDEV, key + ": " + val, "stamp", 0); else if (lk == "source") si.Add(CDEV, key + ": " + val);
                    else if (lk == "creation time") si.Add(CDATE, "Creation time: " + val);
                    else if (lk == "title" || lk == "description") si.Add(CHID, "Text chunk “" + key + "”", "stamp", 0); else si.Add(CHID, "Text chunk “" + key + "”");
                }
                else if (ty == "eXIf") { int o = ExifScan(d, b, si); if (o > 0) si.Add(CHID, "Orientation (kept so the picture stays upright)", null, 1); }
                else if (ty == "caBX") si.Add(CAI, "C2PA content credentials");
                else if (ty == "tIME") si.Add(CDATE, "Last-modified time");
                else if (ty == "iCCP") si.Add(CHID, "Colour profile (ICC)", null, 1);
                else if (Array.IndexOf(PngKeep, ty) < 0 && ty.Length == 4 && char.IsLower(ty[0])) si.Add(CHID, "Extra chunk “" + ty + "”");
                p = b + len + 4;
                if (ty == "IEND") { if (p < d.Length) si.Add(CHID, "Hidden data after the end of the picture (" + Fmt.Size(d.Length - p) + ")"); break; }
            }
        }

        static byte[] CleanPng(byte[] d, ScrubOpts o)
        {
            List<byte> r = new List<byte>(d.Length); PutBytes(r, d, 0, 8);
            int p = 8, orient = 0; bool wrote = false;
            Action meta = delegate
            {
                if (wrote) return; wrote = true;
                byte[] tiff = BuildTiff(o.KeepOrient ? orient : 0, null, null, null, null);
                if (tiff != null) PngChunk(r, "eXIf", tiff);
                if (o.Stamp && !string.IsNullOrEmpty(o.Author)) PngChunk(r, "tEXt", TextChunk("Author", o.Author));
                if (o.Stamp && !string.IsNullOrEmpty(o.Copyright)) PngChunk(r, "tEXt", TextChunk("Copyright", o.Copyright));
                if (o.Stamp && !string.IsNullOrEmpty(o.Title)) PngChunk(r, "tEXt", TextChunk("Title", o.Title));
                if (o.Stamp && !string.IsNullOrEmpty(o.Desc)) PngChunk(r, "tEXt", TextChunk("Description", o.Desc));
                if (o.Stamp && !string.IsNullOrEmpty(o.Software)) PngChunk(r, "tEXt", TextChunk("Software", o.Software));
                string xm = BuildXmp(o);
                if (xm != null) { List<byte> ib = new List<byte>(); ib.AddRange(Encoding.ASCII.GetBytes("XML:com.adobe.xmp")); ib.AddRange(new byte[] { 0, 0, 0, 0, 0 }); ib.AddRange(Encoding.UTF8.GetBytes(xm)); PngChunk(r, "iTXt", ib.ToArray()); }
            };
            // first pass: orientation
            { int q = 8; ScrubInfo tmp = new ScrubInfo(); while (q + 12 <= d.Length) { int len = (int)BE32(d, q); string ty = Str(d, q + 4, 4); if (len < 0 || q + 12 + len > d.Length) break; if (ty == "eXIf") { int x = ExifScan(d, q + 8, tmp); if (x > 0) orient = x; } q += 12 + len; if (ty == "IEND") break; } }
            while (p + 12 <= d.Length)
            {
                int len = (int)BE32(d, p); string ty = Str(d, p + 4, 4);
                if (len < 0 || p + 12 + len > d.Length) break;
                bool keep = Array.IndexOf(PngKeep, ty) >= 0 || (ty == "iCCP" && o.KeepIcc);
                if (ty == "IDAT") meta();
                if (keep) PutBytes(r, d, p, p + 12 + len);
                p += 12 + len;
                if (ty == "IEND") break;
            }
            return r.ToArray();
        }

        // ------------------------------------------------------------------ WebP
        static void InspectWebp(byte[] d, ScrubInfo si)
        {
            if (!Is(d, 0, "RIFF") || !Is(d, 8, "WEBP")) { si.Note = "Not a valid WebP"; si.Supported = false; return; }
            int p = 12;
            while (p + 8 <= d.Length)
            {
                string ty = Str(d, p, 4); int len = (int)U32(d, p + 4, true); int b = p + 8;
                if (len < 0 || b + len > d.Length) break;
                if (ty == "EXIF") { int t = Is(d, b, "Exif\0\0") ? b + 6 : b; int o = ExifScan(d, t, si); if (o > 0) si.Add(CHID, "Orientation (kept so the picture stays upright)", null, 1); }
                else if (ty == "XMP ") XmpScan(Str(d, b, Math.Min(len, 200000)), si);
                else if (ty == "ICCP") si.Add(CHID, "Colour profile (ICC)", null, 1);
                p = b + len + (len & 1);
            }
            long riff = U32(d, 4, true) + 8; if (riff < d.Length) si.Add(CHID, "Hidden data after the end of the picture (" + Fmt.Size(d.Length - riff) + ")");
        }

        static byte[] CleanWebp(byte[] d, ScrubOpts o)
        {
            int orient = 0; { ScrubInfo tmp = new ScrubInfo(); int q = 12; while (q + 8 <= d.Length) { string ty = Str(d, q, 4); int len = (int)U32(d, q + 4, true); if (len < 0 || q + 8 + len > d.Length) break; if (ty == "EXIF") { int x = ExifScan(d, Is(d, q + 8, "Exif\0\0") ? q + 14 : q + 8, tmp); if (x > 0) orient = x; } q += 8 + len + (len & 1); } }
            byte[] tiff = BuildTiff(o.KeepOrient ? orient : 0, o.Stamp ? o.Author : null, o.Stamp ? o.Copyright : null, o.Stamp ? o.Desc : null, o.Stamp ? o.Software : null);
            List<byte> body = new List<byte>(); int p = 12; bool hasVp8x = false;
            while (p + 8 <= d.Length)
            {
                string ty = Str(d, p, 4); int len = (int)U32(d, p + 4, true); int b = p + 8;
                if (len < 0 || b + len > d.Length) break;
                int end = b + len + (len & 1); if (end > d.Length) end = d.Length;
                if (ty == "VP8X")
                {
                    hasVp8x = true;
                    byte[] ch = new byte[end - p]; Array.Copy(d, p, ch, 0, ch.Length);
                    byte f = ch[8]; f = (byte)(f & ~0x08 & ~0x04); if (!o.KeepIcc) f = (byte)(f & ~0x20); if (tiff != null) f |= 0x08; ch[8] = f;
                    body.AddRange(ch);
                    if (tiff != null) { body.AddRange(Encoding.ASCII.GetBytes("EXIF")); PutL32(body, (uint)tiff.Length); body.AddRange(tiff); if (tiff.Length % 2 == 1) body.Add(0); }
                }
                else if (ty == "EXIF" || ty == "XMP ") { }
                else if (ty == "ICCP" && !o.KeepIcc) { }
                else PutBytes(body, d, p, end);
                p = end;
            }
            if (!hasVp8x && tiff != null) { /* simple WebP: leave without EXIF (orientation tag is rare here) */ }
            List<byte> r = new List<byte>(); r.AddRange(Encoding.ASCII.GetBytes("RIFF")); PutL32(r, (uint)(body.Count + 4)); r.AddRange(Encoding.ASCII.GetBytes("WEBP")); r.AddRange(body);
            return r.ToArray();
        }

        // ------------------------------------------------------------------ GIF
        static int SubBlocksEnd(byte[] d, int p) { while (p < d.Length) { int n = d[p]; p += 1 + n; if (n == 0) break; } return Math.Min(p, d.Length); }

        static byte[] CleanGif(byte[] d, ScrubInfo report)
        {
            List<byte> r = new List<byte>(); PutBytes(r, d, 0, 6);
            int p = 6; PutBytes(r, d, p, p + 7); int flags = d[p + 4]; p += 7;
            if ((flags & 0x80) != 0) { int n = 3 * (1 << ((flags & 7) + 1)); PutBytes(r, d, p, Math.Min(p + n, d.Length)); p += n; }
            while (p < d.Length)
            {
                int b = d[p];
                if (b == 0x3B) break;
                if (b == 0x21)
                {
                    int lab = p + 1 < d.Length ? d[p + 1] : 0; int end;
                    if (lab == 0xFF && p + 14 <= d.Length)
                    {
                        string id = Str(d, p + 3, 11); end = SubBlocksEnd(d, p + 2);
                        if (id.StartsWith("NETSCAPE") || id.StartsWith("ANIMEXTS")) PutBytes(r, d, p, end);
                    }
                    else if (lab == 0xF9) { end = SubBlocksEnd(d, p + 2); PutBytes(r, d, p, end); }
                    else end = SubBlocksEnd(d, p + 2);
                    p = end; continue;
                }
                if (b == 0x2C)
                {
                    int s = p; int lf = d[p + 9]; p += 10;
                    if ((lf & 0x80) != 0) p += 3 * (1 << ((lf & 7) + 1));
                    p += 1; p = SubBlocksEnd(d, p); PutBytes(r, d, s, Math.Min(p, d.Length)); continue;
                }
                break;
            }
            r.Add(0x3B); return r.ToArray();
        }

        static void InspectGif(byte[] d, ScrubInfo si)
        {
            if (!Is(d, 0, "GIF")) { si.Note = "Not a valid GIF"; si.Supported = false; return; }
            int p = 6 + 7; int flags = d[10]; if ((flags & 0x80) != 0) p += 3 * (1 << ((flags & 7) + 1));
            while (p < d.Length)
            {
                int b = d[p];
                if (b == 0x3B) { if (p + 1 < d.Length) si.Add(CHID, "Hidden data after the end of the picture (" + Fmt.Size(d.Length - p - 1) + ")"); return; }
                if (b == 0x21)
                {
                    int lab = d[p + 1]; int end = SubBlocksEnd(d, p + 2);
                    if (lab == 0xFE) { string c = Str(d, p + 2, end - p - 2); si.Add(CHID, "Comment"); if (LooksAi(c)) si.Add(CAI, "Comment holds AI prompt data"); }
                    else if (lab == 0xFF && p + 14 <= d.Length) { string id = Str(d, p + 3, 11); if (id.StartsWith("XMP")) XmpScan(Str(d, p, Math.Min(end - p, 200000)), si); else if (!id.StartsWith("NETSCAPE") && !id.StartsWith("ANIMEXTS")) si.Add(CHID, "Application data block (" + id.Trim() + ")"); }
                    else if (lab == 0x01) si.Add(CHID, "Plain-text overlay block");
                    p = end; continue;
                }
                if (b == 0x2C) { int lf = d[p + 9]; p += 10; if ((lf & 0x80) != 0) p += 3 * (1 << ((lf & 7) + 1)); p += 1; p = SubBlocksEnd(d, p); continue; }
                break;
            }
        }

        // ------------------------------------------------------------------ MP3
        static void Mp3Bounds(byte[] d, out int start, out int end)
        {
            start = 0; end = d.Length;
            while (Is(d, start, "ID3") && start + 10 <= d.Length)
            {
                int sz = ((d[start + 6] & 0x7F) << 21) | ((d[start + 7] & 0x7F) << 14) | ((d[start + 8] & 0x7F) << 7) | (d[start + 9] & 0x7F);
                int total = 10 + sz + ((d[start + 5] & 0x10) != 0 ? 10 : 0);
                if (start + total > d.Length) break; start += total;
            }
            if (end - start >= 128 && Is(d, end - 128, "TAG")) end -= 128;
            if (end - start >= 32 && Is(d, end - 32, "APETAGEX")) { int sz = (int)U32(d, end - 32 + 12, true); if (sz > 0 && sz + 0 <= end - start) end -= sz; }
        }

        static void InspectMp3(byte[] d, ScrubInfo si)
        {
            int s, e; Mp3Bounds(d, out s, out e);
            if (Is(d, 0, "ID3") && d.Length > 10)
            {
                int ver = d[3]; int p = 10; bool any = false;
                if (ver == 3 || ver == 4)
                {
                    while (p + 10 < s)
                    {
                        string id = Str(d, p, 4); if (id[0] == 0) break;
                        int sz = ver == 4 ? ((d[p + 4] & 0x7F) << 21) | ((d[p + 5] & 0x7F) << 14) | ((d[p + 6] & 0x7F) << 7) | (d[p + 7] & 0x7F) : (int)BE32(d, p + 4);
                        if (sz < 0 || p + 10 + sz > s) break; any = true;
                        if (id == "TPE1" || id == "TPE2" || id == "TCOM" || id == "TEXT") si.Add(CPPL, "Artist / composer tag (" + id + ")", "author", 0);
                        else if (id == "TCOP") si.Add(CPPL, "Copyright tag", "copyright", 0);
                        else if (id == "TENC" || id == "TSSE") si.Add(CDEV, "Encoder / software tag");
                        else if (id == "TDRC" || id == "TYER" || id == "TDAT" || id == "TORY") si.Add(CDATE, "Date tag (" + id + ")");
                        else if (id == "APIC") si.Add(CHID, "Cover picture (" + Fmt.Size(sz) + ")");
                        else if (id == "COMM" || id == "USLT" || id == "PRIV" || id == "GEOB") { si.Add(CHID, "Comment or private data (" + id + ")"); if (LooksAi(Str(d, p + 10, Math.Min(sz, 20000)))) si.Add(CAI, id + " holds AI prompt data"); }
                        else si.Add(CHID, "Tag " + id);
                        p += 10 + sz;
                    }
                }
                if (!any) si.Add(CHID, "ID3 tag (" + Fmt.Size(s) + ")");
            }
            if (e < d.Length && Is(d, e, "TAG")) si.Add(CPPL, "ID3v1 tag (title, artist, album)", "author", 0);
            else if (e < d.Length) si.Add(CHID, "APE tag at the end of the file");
        }

        static byte[] CleanMp3(byte[] d) { int s, e; Mp3Bounds(d, out s, out e); byte[] r = new byte[e - s]; Array.Copy(d, s, r, 0, r.Length); return r; }

        // ------------------------------------------------------------------ Office and OpenDocument (zip)
        static string ReadEntry(ZipArchive za, string name)
        {
            ZipArchiveEntry e = za.GetEntry(name); if (e == null) return null;
            using (StreamReader sr = new StreamReader(e.Open(), Encoding.UTF8)) return sr.ReadToEnd();
        }
        static string Tag(string xml, string tag)
        {
            Match m = Regex.Match(xml, "<" + Regex.Escape(tag) + "(?:\\s[^>]*)?>([^<]*)</" + Regex.Escape(tag) + ">", RegexOptions.Singleline);
            return m.Success ? System.Net.WebUtility.HtmlDecode(m.Groups[1].Value).Trim() : "";
        }

        static void InspectOffice(string path, ScrubInfo si)
        {
            using (ZipArchive za = ZipFile.OpenRead(path))
            {
                string core = ReadEntry(za, "docProps/core.xml");
                if (core != null)
                {
                    string v;
                    if ((v = Tag(core, "dc:creator")).Length > 0) si.Add(CPPL, "Author: " + v, "author", 0);
                    if ((v = Tag(core, "cp:lastModifiedBy")).Length > 0) si.Add(CPPL, "Last modified by: " + v, "author", 0);
                    if ((v = Tag(core, "dc:title")).Length > 0) si.Add(CHID, "Title: " + v, "stamp", 0);
                    if ((v = Tag(core, "dc:subject")).Length > 0 || (v = Tag(core, "cp:keywords")).Length > 0 || (v = Tag(core, "dc:description")).Length > 0) si.Add(CHID, "Subject, keywords or description", "stamp", 0);
                    if ((v = Tag(core, "dcterms:created")).Length > 0) si.Add(CDATE, "Created: " + v);
                    if ((v = Tag(core, "dcterms:modified")).Length > 0) si.Add(CDATE, "Modified: " + v);
                    if ((v = Tag(core, "cp:lastPrinted")).Length > 0) si.Add(CDATE, "Last printed: " + v);
                    if ((v = Tag(core, "cp:revision")).Length > 0) si.Add(CDATE, "Revision count: " + v);
                }
                string app = ReadEntry(za, "docProps/app.xml");
                if (app != null)
                {
                    string v;
                    if ((v = Tag(app, "Company")).Length > 0) si.Add(CPPL, "Company: " + v, "stamp", 0);
                    if ((v = Tag(app, "Manager")).Length > 0) si.Add(CPPL, "Manager: " + v);
                    if ((v = Tag(app, "Application")).Length > 0) si.Add(CDEV, "Application: " + v + (Tag(app, "AppVersion").Length > 0 ? " " + Tag(app, "AppVersion") : ""));
                    if ((v = Tag(app, "Template")).Length > 0) si.Add(CDEV, "Template: " + v);
                    if ((v = Tag(app, "TotalTime")).Length > 0) si.Add(CDATE, "Total editing time: " + v + " min");
                }
                foreach (ZipArchiveEntry e in za.Entries)
                {
                    string n = e.FullName;
                    if (n == "docProps/custom.xml" && e.Length > 200) si.Add(CHID, "Custom properties");
                    else if (n.StartsWith("docProps/thumbnail", StringComparison.OrdinalIgnoreCase)) si.Add(CHID, "Preview thumbnail");
                    else if (n.EndsWith("comments.xml", StringComparison.OrdinalIgnoreCase) || n.EndsWith("commentsExtended.xml", StringComparison.OrdinalIgnoreCase)) si.Add(CPPL, "Comments and reviewer names (not removed by this version)", null, 2);
                    else if (n.StartsWith("customXml/", StringComparison.OrdinalIgnoreCase) && n.EndsWith(".xml", StringComparison.OrdinalIgnoreCase) && !n.Contains("_rels") && !n.StartsWith("customXml/itemProps", StringComparison.OrdinalIgnoreCase)) { }
                }
                ZipArchiveEntry doc = za.Entries.FirstOrDefault(delegate(ZipArchiveEntry x) { return x.FullName == "word/document.xml"; });
                if (doc != null && doc.Length < 30000000)
                {
                    string x; using (StreamReader sr = new StreamReader(doc.Open(), Encoding.UTF8)) x = sr.ReadToEnd();
                    if (x.IndexOf("<w:ins ", StringComparison.Ordinal) >= 0 || x.IndexOf("<w:del ", StringComparison.Ordinal) >= 0) si.Add(CDATE, "Tracked changes (not removed by this version)", null, 2);
                }
            }
        }

        static void InspectOdf(string path, ScrubInfo si)
        {
            using (ZipArchive za = ZipFile.OpenRead(path))
            {
                string m = ReadEntry(za, "meta.xml");
                if (m != null)
                {
                    string v;
                    if ((v = Tag(m, "meta:initial-creator")).Length > 0) si.Add(CPPL, "Author: " + v, "author", 0);
                    if ((v = Tag(m, "dc:creator")).Length > 0) si.Add(CPPL, "Last modified by: " + v, "author", 0);
                    if ((v = Tag(m, "meta:generator")).Length > 0) si.Add(CDEV, "Created with: " + v);
                    if ((v = Tag(m, "meta:creation-date")).Length > 0) si.Add(CDATE, "Created: " + v);
                    if ((v = Tag(m, "dc:date")).Length > 0) si.Add(CDATE, "Modified: " + v);
                    if ((v = Tag(m, "meta:editing-duration")).Length > 0) si.Add(CDATE, "Editing time: " + v);
                    if (m.IndexOf("meta:user-defined", StringComparison.Ordinal) >= 0) si.Add(CHID, "Custom properties");
                    if ((v = Tag(m, "dc:title")).Length > 0 || (v = Tag(m, "dc:description")).Length > 0 || (v = Tag(m, "meta:keyword")).Length > 0) si.Add(CHID, "Title, description or keywords", "stamp", 0);
                }
                if (za.Entries.Any(delegate(ZipArchiveEntry e) { return e.FullName.StartsWith("Thumbnails/", StringComparison.Ordinal) && e.Length > 0; })) si.Add(CHID, "Preview thumbnail");
            }
        }

        static void CleanZip(string src, string dst, string kind, ScrubOpts o)
        {
            string who = o.Stamp ? o.Author : "";
            using (ZipArchive zin = ZipFile.OpenRead(src))
            using (FileStream fs = new FileStream(dst, FileMode.Create))
            using (ZipArchive zout = new ZipArchive(fs, ZipArchiveMode.Create))
            {
                foreach (ZipArchiveEntry e in zin.Entries)
                {
                    string n = e.FullName; byte[] repl = null;
                    if (kind == "office")
                    {
                        if (n.StartsWith("docProps/thumbnail", StringComparison.OrdinalIgnoreCase)) continue;
                        if (n == "docProps/core.xml")
                            repl = Encoding.UTF8.GetBytes("<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?><cp:coreProperties xmlns:cp=\"http://schemas.openxmlformats.org/package/2006/metadata/core-properties\" xmlns:dc=\"http://purl.org/dc/elements/1.1/\" xmlns:dcterms=\"http://purl.org/dc/terms/\" xmlns:xsi=\"http://www.w3.org/2001/XMLSchema-instance\">" + (who.Length > 0 ? "<dc:creator>" + Xml(who) + "</dc:creator><cp:lastModifiedBy>" + Xml(who) + "</cp:lastModifiedBy>" : "") + (o.Stamp && o.Title.Length > 0 ? "<dc:title>" + Xml(o.Title) + "</dc:title>" : "") + (o.Stamp && o.Desc.Length > 0 ? "<dc:description>" + Xml(o.Desc) + "</dc:description>" : "") + (o.Stamp && o.Keywords.Length > 0 ? "<cp:keywords>" + Xml(o.Keywords) + "</cp:keywords>" : "") + "</cp:coreProperties>");
                        else if (n == "docProps/app.xml") repl = Encoding.UTF8.GetBytes("<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?><Properties xmlns=\"http://schemas.openxmlformats.org/officeDocument/2006/extended-properties\">" + (o.Stamp && o.Company.Length > 0 ? "<Company>" + Xml(o.Company) + "</Company>" : "") + "</Properties>");
                        else if (n == "docProps/custom.xml") repl = Encoding.UTF8.GetBytes("<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?><Properties xmlns=\"http://schemas.openxmlformats.org/officeDocument/2006/custom-properties\" xmlns:vt=\"http://schemas.openxmlformats.org/officeDocument/2006/docPropsVTypes\"></Properties>");
                        else if (n == "_rels/.rels")
                        {
                            string x; using (StreamReader sr = new StreamReader(e.Open(), Encoding.UTF8)) x = sr.ReadToEnd();
                            x = Regex.Replace(x, "<Relationship\\s[^>]*thumbnail[^>]*/>", "", RegexOptions.IgnoreCase);
                            repl = Encoding.UTF8.GetBytes(x);
                        }
                    }
                    else
                    {
                        if (n.StartsWith("Thumbnails/", StringComparison.Ordinal)) continue;
                        if (n == "meta.xml")
                            repl = Encoding.UTF8.GetBytes("<?xml version=\"1.0\" encoding=\"UTF-8\"?><office:document-meta xmlns:office=\"urn:oasis:names:tc:opendocument:xmlns:office:1.0\" xmlns:meta=\"urn:oasis:names:tc:opendocument:xmlns:meta:1.0\" xmlns:dc=\"http://purl.org/dc/elements/1.1/\" office:version=\"1.2\"><office:meta>" + (who.Length > 0 ? "<meta:initial-creator>" + Xml(who) + "</meta:initial-creator><dc:creator>" + Xml(who) + "</dc:creator>" : "") + (o.Stamp && o.Title.Length > 0 ? "<dc:title>" + Xml(o.Title) + "</dc:title>" : "") + (o.Stamp && o.Desc.Length > 0 ? "<dc:description>" + Xml(o.Desc) + "</dc:description>" : "") + (o.Stamp && o.Keywords.Length > 0 ? "<meta:keyword>" + Xml(o.Keywords) + "</meta:keyword>" : "") + "</office:meta></office:document-meta>");
                        else if (n == "META-INF/manifest.xml")
                        {
                            string x; using (StreamReader sr = new StreamReader(e.Open(), Encoding.UTF8)) x = sr.ReadToEnd();
                            x = Regex.Replace(x, "<manifest:file-entry\\s[^>]*Thumbnails/[^>]*?(/>|>.*?</manifest:file-entry>)", "", RegexOptions.Singleline);
                            repl = Encoding.UTF8.GetBytes(x);
                        }
                    }
                    ZipArchiveEntry ne = zout.CreateEntry(n, n == "mimetype" ? CompressionLevel.NoCompression : CompressionLevel.Optimal);
                    ne.LastWriteTime = new DateTimeOffset(1980, 1, 1, 0, 0, 0, TimeSpan.Zero);
                    using (Stream os = ne.Open())
                    {
                        if (repl != null) os.Write(repl, 0, repl.Length);
                        else if (!n.EndsWith("/")) using (Stream isx = e.Open()) isx.CopyTo(os);
                    }
                }
            }
        }

        // ------------------------------------------------------------------ audio / video through FFmpeg
        static string RunFf(string ff, string args, int ms, out int code)
        {
            ProcessStartInfo psi = new ProcessStartInfo(ff, args); psi.CreateNoWindow = true; psi.UseShellExecute = false; psi.RedirectStandardOutput = true; psi.RedirectStandardError = true;
            code = -1;
            using (Process p = Process.Start(psi))
            {
                System.Threading.Tasks.Task<string> err = p.StandardError.ReadToEndAsync();
                System.Threading.Tasks.Task<string> so = p.StandardOutput.ReadToEndAsync();
                if (!p.WaitForExit(ms)) { try { p.Kill(); } catch { } return ""; }
                code = p.ExitCode; return so.Result + "\n" + err.Result;
            }
        }

        static void InspectAv(string path, ScrubInfo si, string ff)
        {
            if (string.IsNullOrEmpty(ff)) { si.Supported = false; si.Note = "Needs FFmpeg (set its path in Settings)"; return; }
            int code; string o = RunFf(ff, "-v error -i \"" + path + "\" -f ffmetadata -", 20000, out code);
            foreach (string raw in o.Split('\n'))
            {
                string line = raw.Trim(); int eq = line.IndexOf('='); if (eq <= 0 || line.StartsWith(";") || line.StartsWith("[")) continue;
                string k = line.Substring(0, eq).ToLowerInvariant(), v = line.Substring(eq + 1);
                if (k == "major_brand" || k == "minor_version" || k == "compatible_brands" || k == "duration") continue;
                if (LooksAi(v)) si.Add(CAI, "Tag “" + k + "” holds AI prompt data");
                else if (k.Contains("location") || k.Contains("gps") || k.StartsWith("©xyz") || k == "xyz") si.Add(CGPS, "Location tag (" + k + ")");
                else if (k == "artist" || k == "author" || k == "album_artist" || k == "composer" || k == "performer") si.Add(CPPL, "Artist: " + v, "author", 0);
                else if (k == "copyright") si.Add(CPPL, "Copyright: " + v, "copyright", 0);
                else if (k == "encoder" || k.Contains("software") || k.Contains("make") || k.Contains("model") || k == "handler_name" || k == "encoded_by") si.Add(CDEV, k + ": " + v);
                else if (k == "creation_time" || k == "date" || k == "year") si.Add(CDATE, k + ": " + v);
                else if (k == "title" || k == "comment" || k == "description" || k == "publisher") si.Add(CHID, "Tag “" + k + "”", "stamp", 0);
                else si.Add(CHID, "Tag “" + k + "”");
            }
        }

        static void CleanAv(string src, string dst, ScrubOpts o, Func<bool> cancel)
        {
            if (string.IsNullOrEmpty(o.Ffmpeg)) throw new InvalidOperationException("FFmpeg not found");
            string md = "";
            if (o.Stamp && !string.IsNullOrEmpty(o.Author)) md += " -metadata artist=\"" + o.Author.Replace("\"", "'") + "\"";
            if (o.Stamp && !string.IsNullOrEmpty(o.Copyright)) md += " -metadata copyright=\"" + o.Copyright.Replace("\"", "'") + "\"";
            Func<string, string> q = delegate(string v) { return v.Replace("\"", "'"); };
            if (o.Stamp && !string.IsNullOrEmpty(o.Title)) md += " -metadata title=\"" + q(o.Title) + "\"";
            if (o.Stamp && (!string.IsNullOrEmpty(o.Desc) || !string.IsNullOrEmpty(o.Web))) md += " -metadata comment=\"" + q((o.Desc + " " + o.Web).Trim()) + "\"";
            if (o.Stamp && !string.IsNullOrEmpty(o.Company)) md += " -metadata publisher=\"" + q(o.Company) + "\"";
            string args = "-y -hide_banner -loglevel error -i \"" + src + "\" -map 0 -c copy -map_metadata -1 -map_chapters -1 -fflags +bitexact -flags:v +bitexact -flags:a +bitexact" + md + " \"" + dst + "\"";
            ProcessStartInfo psi = new ProcessStartInfo(o.Ffmpeg, args); psi.CreateNoWindow = true; psi.UseShellExecute = false; psi.RedirectStandardError = true;
            using (Process p = Process.Start(psi))
            {
                System.Threading.Tasks.Task<string> err = p.StandardError.ReadToEndAsync();
                while (!p.WaitForExit(300)) if (cancel()) { try { p.Kill(); } catch { } throw new OperationCanceledException(); }
                if (p.ExitCode != 0) throw new InvalidOperationException("FFmpeg: " + err.Result.Trim().Split('\n').FirstOrDefault());
            }
        }

        // ------------------------------------------------------------------ plain text: hidden characters and hidden instructions
        static readonly System.Text.RegularExpressions.Regex TxComment = new System.Text.RegularExpressions.Regex("<!--(.*?)-->", System.Text.RegularExpressions.RegexOptions.Singleline);
        static readonly System.Text.RegularExpressions.Regex TxInject = new System.Text.RegularExpressions.Regex(
            "ignore (all |any )?(the )?(previous|prior|above|earlier) (instructions|prompts?)|disregard (all |the )?(previous|prior|above)|system prompt|you are (now )?(an?|the) (ai|assistant|language model|chatbot)|as an ai|do not (tell|reveal|mention) (the )?user|new instructions|jailbreak|prompt injection|forget (everything|all)",
            System.Text.RegularExpressions.RegexOptions.IgnoreCase);
        static readonly System.Text.RegularExpressions.Regex TxTell = new System.Text.RegularExpressions.Regex(
            "as an ai language model|i'm sorry, but i can|regenerate response|certainly! here|i hope this helps!|as of my last (knowledge )?update", System.Text.RegularExpressions.RegexOptions.IgnoreCase);

        static readonly System.Text.RegularExpressions.Regex TxTellCut = new System.Text.RegularExpressions.Regex("(?:" + TxTell.ToString() + ")[^.!?\\n:]*[.!?:]?[ \\t]*", System.Text.RegularExpressions.RegexOptions.IgnoreCase);

        static string TxDecode(byte[] d, out string enc)
        {
            if (d.Length >= 3 && d[0] == 0xEF && d[1] == 0xBB && d[2] == 0xBF) { enc = "u8bom"; return System.Text.Encoding.UTF8.GetString(d, 3, d.Length - 3); }
            if (d.Length >= 2 && d[0] == 0xFF && d[1] == 0xFE) { enc = "u16le"; return System.Text.Encoding.Unicode.GetString(d, 2, d.Length - 2); }
            if (d.Length >= 2 && d[0] == 0xFE && d[1] == 0xFF) { enc = "u16be"; return System.Text.Encoding.BigEndianUnicode.GetString(d, 2, d.Length - 2); }
            try { enc = "u8"; return new System.Text.UTF8Encoding(false, true).GetString(d); }
            catch { enc = "l1"; return System.Text.Encoding.GetEncoding(28591).GetString(d); }
        }
        static byte[] TxEncode(string t, string enc)
        {
            switch (enc)
            {
                case "u8bom": return new byte[] { 0xEF, 0xBB, 0xBF }.Concat(System.Text.Encoding.UTF8.GetBytes(t)).ToArray();
                case "u16le": return new byte[] { 0xFF, 0xFE }.Concat(System.Text.Encoding.Unicode.GetBytes(t)).ToArray();
                case "u16be": return new byte[] { 0xFE, 0xFF }.Concat(System.Text.Encoding.BigEndianUnicode.GetBytes(t)).ToArray();
                case "l1": return System.Text.Encoding.GetEncoding(28591).GetBytes(t);
                default: return new System.Text.UTF8Encoding(false).GetBytes(t);
            }
        }
        /// <summary>0 = normal, 1 = tag characters, 2 = variation selectors, 3 = zero-width, 4 = text direction controls, 5 = unusual spaces.</summary>
        static int TxKind(int cp, int prev)
        {
            if (cp < 0x80) return 0;
            if (cp >= 0xE0000 && cp <= 0xE007F) return 1;
            if ((cp >= 0xE0100 && cp <= 0xE01EF) || (cp >= 0xFE00 && cp <= 0xFE0D)) return 2;
            if (cp == 0x200D || cp == 0xFE0F || cp == 0xFE0E) return (prev >= 0x2190 && !(prev >= 0x2000 && prev <= 0x206F)) ? 0 : 3;   // joiners inside a real emoji stay
            if (cp == 0x200B || cp == 0x200C || cp == 0x2060 || cp == 0x180E || cp == 0x00AD || cp == 0xFEFF) return 3;
            if ((cp >= 0x202A && cp <= 0x202E) || (cp >= 0x2066 && cp <= 0x2069) || cp == 0x200E || cp == 0x200F || cp == 0x061C) return 4;
            if ((cp >= 0x2000 && cp <= 0x200A) || cp == 0x202F || cp == 0x205F || cp == 0x3000) return 5;
            return 0;
        }
        static void InspectText(byte[] d, ScrubInfo si)
        {
            string enc; string t = TxDecode(d, out enc);
            int[] n = new int[6]; int prev = 0;
            for (int i = 0; i < t.Length; i++)
            {
                int cp = char.ConvertToUtf32(t, i); if (char.IsHighSurrogate(t[i]) && i + 1 < t.Length) i++;
                int k = TxKind(cp, prev); if (k > 0) n[k]++; prev = cp;
            }
            string[] names = { "", "Invisible tag characters: hidden text a person cannot see but an AI model can read", "Hidden variation selectors (can carry invisible data)", "Zero-width characters (invisible markers)", "Text-direction control characters", "Unusual spaces (e.g. narrow no-break space)" };
            for (int k = 1; k <= 5; k++) if (n[k] > 0) si.Add(CAI, names[k] + ": " + n[k] + " found");
            foreach (System.Text.RegularExpressions.Match m in TxComment.Matches(t))
                if (TxInject.IsMatch(m.Groups[1].Value)) si.Add(CAI, "Hidden comment that reads like an instruction to an AI: \u201C" + m.Groups[1].Value.Trim().Substring(0, Math.Min(80, m.Groups[1].Value.Trim().Length)) + "\u201D");
            System.Text.RegularExpressions.Match tell = TxTell.Match(t);
            if (tell.Success) si.Add(CAI, "Typical chatbot phrase \u201C" + tell.Value + "\u201D (removed with the rest of its sentence)");
        }
        static byte[] CleanText(byte[] d)
        {
            string enc; string t = TxDecode(d, out enc);
            System.Text.StringBuilder sb = new System.Text.StringBuilder(t.Length); int prev = 0;
            for (int i = 0; i < t.Length; i++)
            {
                int cp = char.ConvertToUtf32(t, i); bool pair = char.IsHighSurrogate(t[i]) && i + 1 < t.Length;
                int k = TxKind(cp, prev); prev = cp;
                if (k >= 1 && k <= 4) { if (pair) i++; continue; }
                if (k == 5) { sb.Append(' '); if (pair) i++; continue; }
                sb.Append(t[i]); if (pair) { i++; sb.Append(t[i]); }
            }
            string o = TxComment.Replace(sb.ToString(), delegate(System.Text.RegularExpressions.Match m) { return TxInject.IsMatch(m.Groups[1].Value) ? "" : m.Value; });
            return TxEncode(TxTellCut.Replace(o, ""), enc);
        }

        // ------------------------------------------------------------------ public API
        public static ScrubInfo Inspect(string path, string ffmpeg)
        {
            ScrubInfo si = new ScrubInfo(); si.Path = path; si.Kind = KindOf(path);
            try
            {
                si.Size = new FileInfo(path).Length;
                if (si.Kind == null) { si.Supported = false; si.Note = "Type not supported"; return si; }
                if (si.Kind == "pdf") { si.Supported = false; si.Note = "PDF is not supported yet"; return si; }
                if (si.Kind == "office") InspectOffice(path, si);
                else if (si.Kind == "odf") InspectOdf(path, si);
                else if (si.Kind == "av") InspectAv(path, si, ffmpeg);
                else
                {
                    if (si.Size > 400L * 1024 * 1024) { si.Supported = false; si.Note = "File too large to inspect"; return si; }
                    byte[] d = File.ReadAllBytes(path);
                    if (si.Kind == "jpeg") InspectJpeg(d, si); else if (si.Kind == "png") InspectPng(d, si); else if (si.Kind == "webp") InspectWebp(d, si);
                    else if (si.Kind == "gif") InspectGif(d, si); else if (si.Kind == "text") InspectText(d, si); else if (si.Kind == "mp3") InspectMp3(d, si);
                }
                if (si.Supported && GetFileAttributesW(path + ":Zone.Identifier") != 0xFFFFFFFFu) si.Add(CWIN, "Downloaded-from-internet marker (Zone.Identifier)");
            }
            catch (Exception ex) { si.Supported = false; si.Note = "Could not read: " + ex.Message; }
            return si;
        }

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)] static extern Microsoft.Win32.SafeHandles.SafeFileHandle CreateFileW(string name, uint access, uint share, IntPtr sec, uint disp, uint flags, IntPtr tmpl);
        static byte[] ReadZone(string path)
        {
            try
            {
                using (Microsoft.Win32.SafeHandles.SafeFileHandle h = CreateFileW(path + ":Zone.Identifier", 0x80000000u, 7, IntPtr.Zero, 3, 0, IntPtr.Zero))
                {
                    if (h.IsInvalid) return null;
                    using (FileStream fs = new FileStream(h, FileAccess.Read)) { byte[] b = new byte[(int)Math.Min(fs.Length, 8192)]; int n = fs.Read(b, 0, b.Length); Array.Resize(ref b, n); return b; }
                }
            }
            catch { return null; }
        }
        /// <summary>"Keep the download mark": copies the Zone.Identifier stream onto the cleaned file (it is read from the backup when the original was replaced).</summary>
        static void CopyZone(string src, string dst, string unused)
        {
            byte[] z = ReadZone(src); if (z == null) z = ReadZone(System.IO.Path.Combine(System.IO.Path.GetDirectoryName(src), System.IO.Path.GetFileNameWithoutExtension(src) + "_original" + System.IO.Path.GetExtension(src)));
            if (z == null) return;
            try
            {
                using (Microsoft.Win32.SafeHandles.SafeFileHandle h = CreateFileW(dst + ":Zone.Identifier", 0x40000000u, 0, IntPtr.Zero, 2, 0, IntPtr.Zero))
                {
                    if (h.IsInvalid) return;
                    using (FileStream fs = new FileStream(h, FileAccess.Write)) fs.Write(z, 0, z.Length);
                }
            }
            catch { }
        }

        static string Plan(string src, ScrubOpts o, out string finalPath)
        {
            string dir = System.IO.Path.GetDirectoryName(src), name = System.IO.Path.GetFileNameWithoutExtension(src), ext = System.IO.Path.GetExtension(src);
            string root = o.Unity ? UnityRoot(src) : null;
            if (root != null)
            {
                string rel = src.Substring(root.Length).TrimStart('\\', '/');
                string od = System.IO.Path.Combine(root, "_Scrubbed", System.IO.Path.GetDirectoryName(rel) ?? "");
                Directory.CreateDirectory(od);
                finalPath = PathUtil.Unique(System.IO.Path.Combine(od, name + ext)); return finalPath;
            }
            if (o.Replace) { finalPath = src; return src + ".scrub.tmp" + ext; }
            finalPath = PathUtil.Unique(System.IO.Path.Combine(dir, name + (o.Suffix.Length > 0 ? o.Suffix : "_clean") + ext)); return finalPath;
        }

        public static ScrubResult Clean(ScrubInfo si, ScrubOpts o, Func<bool> cancel)
        {
            ScrubResult r = new ScrubResult(); r.Path = si.Path; r.Before = si.Size;
            string src = si.Path, finalPath, tmp = null;
            try
            {
                tmp = Plan(src, o, out finalPath);
                bool replacing = o.Replace && finalPath == src;
                if (si.Kind == "office" || si.Kind == "odf") CleanZip(src, tmp, si.Kind, o);
                else if (si.Kind == "av") CleanAv(src, tmp, o, cancel);
                else
                {
                    byte[] d = File.ReadAllBytes(src), n;
                    if (si.Kind == "jpeg") n = CleanJpeg(d, o); else if (si.Kind == "png") n = CleanPng(d, o); else if (si.Kind == "webp") n = CleanWebp(d, o);
                    else if (si.Kind == "gif") n = CleanGif(d, si); else if (si.Kind == "text") n = CleanText(d); else n = CleanMp3(d);
                    File.WriteAllBytes(tmp, n);
                }
                // check the result before it is allowed to replace or sit beside anything
                string bad = Verify(src, tmp, si, o);
                if (bad != null) { try { File.Delete(tmp); } catch { } r.Msg = "Not saved: " + bad; return r; }
                FileInfo sfi = new FileInfo(src); DateTime c = sfi.CreationTime, w = sfi.LastWriteTime, a = sfi.LastAccessTime; bool ro = sfi.IsReadOnly;
                if (replacing)
                {
                    string ext = System.IO.Path.GetExtension(src);
                    string back = PathUtil.Unique(System.IO.Path.Combine(System.IO.Path.GetDirectoryName(src), System.IO.Path.GetFileNameWithoutExtension(src) + "_original" + ext));
                    if (ro) sfi.IsReadOnly = false;
                    File.Move(src, back); File.Move(tmp, src); r.Out = src; r.Msg = "Backup: " + System.IO.Path.GetFileName(back);
                    if (!o.Backup) { try { new FileInfo(back).IsReadOnly = false; File.Delete(back); r.Msg = "Replaced (no backup kept)"; } catch { } }
                    if (ro) new FileInfo(src).IsReadOnly = true;
                    if (ro) new FileInfo(back).IsReadOnly = false;
                }
                else r.Out = finalPath;
                if (o.CustomDate.HasValue) { try { File.SetCreationTime(r.Out, o.CustomDate.Value); File.SetLastWriteTime(r.Out, o.CustomDate.Value); File.SetLastAccessTime(r.Out, o.CustomDate.Value); } catch { } }
                else if (!o.DatesNow) { try { File.SetCreationTime(r.Out, c); File.SetLastWriteTime(r.Out, w); File.SetLastAccessTime(r.Out, a); } catch { } }
                if (o.KeepAds) CopyZone(src, r.Out, replacing ? PathUtil.Unique(src) : null);
                r.After = new FileInfo(r.Out).Length; r.Removed = si.Removable; r.Ok = true; r.Verified = true;
                Log.Op("SCRUB", src, r.Out);
            }
            catch (OperationCanceledException) { if (tmp != null) try { File.Delete(tmp); } catch { } r.Msg = "Cancelled"; }
            catch (Exception ex) { if (tmp != null) try { File.Delete(tmp); } catch { } Log.Error("scrub", ex); r.Msg = "Failed: " + ex.Message; }
            return r;
        }

        /// <summary>Re-reads the cleaned copy. Returns null when it is good, otherwise the reason.</summary>
        static string Verify(string src, string tmp, ScrubInfo orig, ScrubOpts o)
        {
            if (!File.Exists(tmp) || new FileInfo(tmp).Length == 0) return "the cleaned file is empty";
            ScrubInfo again = Inspect(tmp, o.Ffmpeg);
            if (!again.Supported && orig.Kind != "av") return "the cleaned file could not be read back";
            foreach (Trace t in again.Traces)
            {
                if (t.Mode != 0) continue;
                if (o.Stamp && (t.Tag == "author" || t.Tag == "copyright")) continue;
                if (t.Cat == CWIN) continue;
                if (o.Stamp && t.Tag == "stamp") continue;
                if (orig.Kind == "av" && (t.Cat == CDEV || t.Cat == CDATE)) continue; // muxer writes its own handler names
                return "traces were still present (" + t.What + ")";
            }
            if (orig.Kind == "jpeg" || orig.Kind == "png" || orig.Kind == "gif")
            {
                string bad = SamePixels(src, tmp); if (bad != null) return bad;
            }
            else if (orig.Kind == "office" || orig.Kind == "odf")
            {
                using (ZipArchive za = ZipFile.OpenRead(tmp))
                {
                    foreach (ZipArchiveEntry e in za.Entries)
                        if (e.FullName.EndsWith(".xml", StringComparison.OrdinalIgnoreCase) && e.Length < 5000000)
                        {
                            try { using (Stream s = e.Open()) { System.Xml.XmlReaderSettings xs = new System.Xml.XmlReaderSettings(); xs.DtdProcessing = System.Xml.DtdProcessing.Ignore; using (System.Xml.XmlReader xr = System.Xml.XmlReader.Create(s, xs)) while (xr.Read()) { } } }
                            catch { return "a document part no longer parses (" + e.FullName + ")"; }
                        }
                }
            }
            return null;
        }

        static string SamePixels(string a, string b)
        {
            try
            {
                BitmapSource x = Load(a), y = Load(b);
                if (x.PixelWidth != y.PixelWidth || x.PixelHeight != y.PixelHeight) return "picture size changed";
                if ((long)x.PixelWidth * x.PixelHeight > 36000000L) return null;
                int n = x.PixelWidth * x.PixelHeight * 4; byte[] p = new byte[n], q = new byte[n];
                x.CopyPixels(p, x.PixelWidth * 4, 0); y.CopyPixels(q, y.PixelWidth * 4, 0);
                for (int i = 0; i < n; i++) if (p[i] != q[i]) return "picture pixels differ";
            }
            catch (Exception ex) { return "cleaned picture could not be decoded (" + ex.Message + ")"; }
            return null;
        }

        static BitmapSource Load(string path)
        {
            BitmapDecoder dec = BitmapDecoder.Create(new Uri(path), BitmapCreateOptions.IgnoreColorProfile | BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad);
            BitmapSource f = dec.Frames[0];
            FormatConvertedBitmap c = new FormatConvertedBitmap(f, System.Windows.Media.PixelFormats.Bgra32, null, 0); c.Freeze(); return c;
        }
    }
}
