// HyperPane - Designed by Nadhim Al.riyami
// Thumbnail grid: virtualizing wrap panel, background thumbnail loader with disk + memory cache,
// and the lazy metadata reader behind the Dimensions / Duration columns.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace HyperPane
{
    /// <summary>Uniform-cell wrap panel that only creates the cells on screen (plus one row either side).</summary>
    sealed class ThumbPanel : VirtualizingPanel, IScrollInfo
    {
        Size extent = new Size(0, 0), viewport = new Size(0, 0);
        double offsetY; int cols = 1; ScrollViewer owner;

        public static double CellPx { get { object o = Application.Current.Resources["ThumbPx"]; return o is double ? (double)o : 128; } }
        static double IW { get { return CellPx + 20; } }
        static double IH { get { return CellPx + 52; } }

        protected override Size MeasureOverride(Size avail)
        {
            ItemsControl ic = ItemsControl.GetItemsOwner(this);
            int count = ic != null ? ic.Items.Count : 0;
            UIElementCollection children = InternalChildren;            // must be touched before the generator is used
            IItemContainerGenerator gen = ItemContainerGenerator;
            double w = double.IsInfinity(avail.Width) ? 800 : avail.Width, h = double.IsInfinity(avail.Height) ? 600 : avail.Height;
            cols = Math.Max(1, (int)(w / IW));
            int rows = (count + cols - 1) / cols;
            Size newExtent = new Size(w, rows * IH), newViewport = new Size(w, h);
            double newOffset = Math.Max(0, Math.Min(offsetY, Math.Max(0, newExtent.Height - newViewport.Height)));
            // only tell the ScrollViewer when something really changed, otherwise layout never settles
            bool changed = newExtent != extent || newViewport != viewport || Math.Abs(newOffset - offsetY) > 0.01;
            extent = newExtent; viewport = newViewport; offsetY = newOffset;
            if (changed && owner != null) owner.InvalidateScrollInfo();

            int firstRow = (int)(offsetY / IH), lastRow = (int)((offsetY + h) / IH);
            int first = Math.Max(0, (firstRow - 1) * cols), last = Math.Min(count - 1, (lastRow + 2) * cols - 1);

            for (int i = children.Count - 1; i >= 0; i--)
            {
                GeneratorPosition gp = new GeneratorPosition(i, 0);
                int idx = gen.IndexFromGeneratorPosition(gp);
                if (idx < first || idx > last)
                {
                    try { gen.Remove(gp, 1); } catch { }
                    RemoveInternalChildRange(i, 1);
                }
            }
            if (gen != null && count > 0 && first <= last)
            {
                GeneratorPosition start = gen.GeneratorPositionFromIndex(first);
                int childIndex = start.Offset == 0 ? start.Index : start.Index + 1;
                using (gen.StartAt(start, GeneratorDirection.Forward, true))
                {
                    for (int idx = first; idx <= last; idx++, childIndex++)
                    {
                        bool isNew;
                        UIElement child = gen.GenerateNext(out isNew) as UIElement;
                        if (child == null) break;
                        if (isNew)
                        {
                            if (childIndex >= children.Count) AddInternalChild(child); else InsertInternalChild(childIndex, child);
                            gen.PrepareItemContainer(child);
                        }
                        child.Measure(new Size(IW, IH));
                    }
                }
            }
            return new Size(w, h);
        }

        protected override Size ArrangeOverride(Size final)
        {
            IItemContainerGenerator gen = ItemContainerGenerator;
            UIElementCollection children = InternalChildren;
            for (int i = 0; i < children.Count; i++)
            {
                int idx = gen.IndexFromGeneratorPosition(new GeneratorPosition(i, 0));
                if (idx < 0) continue;
                children[i].Arrange(new Rect((idx % cols) * IW, (idx / cols) * IH - offsetY, IW, IH));
            }
            return final;
        }

        protected override void OnItemsChanged(object sender, ItemsChangedEventArgs args)
        {
            switch (args.Action)
            {
                case System.Collections.Specialized.NotifyCollectionChangedAction.Remove:
                case System.Collections.Specialized.NotifyCollectionChangedAction.Replace:
                case System.Collections.Specialized.NotifyCollectionChangedAction.Move:
                    if (args.Position.Index >= 0 && args.ItemUICount > 0) RemoveInternalChildRange(args.Position.Index, args.ItemUICount);
                    break;
                case System.Collections.Specialized.NotifyCollectionChangedAction.Reset:
                    if (InternalChildren.Count > 0) RemoveInternalChildRange(0, InternalChildren.Count);
                    offsetY = 0;
                    break;
            }
            InvalidateMeasure();
        }

        protected override void BringIndexIntoView(int index)
        {
            double top = (index / Math.Max(1, cols)) * IH;
            if (top < offsetY) SetVerticalOffset(top);
            else if (top + IH > offsetY + viewport.Height) SetVerticalOffset(top + IH - viewport.Height);
        }

        // ---- IScrollInfo ----
        public bool CanVerticallyScroll { get; set; }
        public bool CanHorizontallyScroll { get; set; }
        public double ExtentWidth { get { return extent.Width; } }
        public double ExtentHeight { get { return extent.Height; } }
        public double ViewportWidth { get { return viewport.Width; } }
        public double ViewportHeight { get { return viewport.Height; } }
        public double HorizontalOffset { get { return 0; } }
        public double VerticalOffset { get { return offsetY; } }
        public ScrollViewer ScrollOwner { get { return owner; } set { owner = value; } }
        public void LineUp() { SetVerticalOffset(offsetY - 40); }
        public void LineDown() { SetVerticalOffset(offsetY + 40); }
        public void PageUp() { SetVerticalOffset(offsetY - viewport.Height); }
        public void PageDown() { SetVerticalOffset(offsetY + viewport.Height); }
        public void MouseWheelUp() { SetVerticalOffset(offsetY - IH * 0.75); }
        public void MouseWheelDown() { SetVerticalOffset(offsetY + IH * 0.75); }
        public void LineLeft() { } public void LineRight() { } public void PageLeft() { } public void PageRight() { }
        public void MouseWheelLeft() { } public void MouseWheelRight() { }
        public void SetHorizontalOffset(double o) { }
        public void SetVerticalOffset(double o)
        {
            o = Math.Max(0, Math.Min(o, Math.Max(0, extent.Height - viewport.Height)));
            if (Math.Abs(o - offsetY) < 0.5) return;
            offsetY = o;
            if (owner != null) owner.InvalidateScrollInfo();
            InvalidateMeasure();
        }
        public Rect MakeVisible(Visual visual, Rect rectangle)
        {
            UIElementCollection children = InternalChildren;
            for (int i = 0; i < children.Count; i++)
            {
                if (children[i] != visual && !(visual is DependencyObject && children[i].IsAncestorOf((DependencyObject)visual))) continue;
                int idx = ItemContainerGenerator.IndexFromGeneratorPosition(new GeneratorPosition(i, 0));
                if (idx >= 0) BringIndexIntoView(idx);
                break;
            }
            return rectangle;
        }
    }

    /// <summary>Loads thumbnails off the UI thread, newest request first, with a disk cache for the expensive ones.</summary>
    static class ThumbLoader
    {
        static readonly Stack<FileItem> queue = new Stack<FileItem>();
        static readonly LinkedList<FileItem> lru = new LinkedList<FileItem>();
        static readonly Dictionary<string, ImageSource> extIcons = new Dictionary<string, ImageSource>(StringComparer.OrdinalIgnoreCase);
        static bool started;
        const int MemoryCap = 900;

        static readonly HashSet<string> Decodable = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "png", "jpg", "jpeg", "jfif", "bmp", "gif", "tif", "tiff", "ico", "webp" };
        static readonly HashSet<string> Video = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "mp4", "m4v", "mov", "wmv", "avi", "mkv", "webm", "mpg", "mpeg" };
        public static bool IsVideo(string ext) { return Video.Contains(ext); }

        public static string CacheDir
        {
            get { string d = Path.Combine(Db.DataDir ?? Path.GetTempPath(), "thumbs"); try { Directory.CreateDirectory(d); } catch { } return d; }
        }

        public static void Request(FileItem f)
        {
            lock (queue)
            {
                queue.Push(f);
                if (!started)
                {
                    started = true;
                    for (int i = 0; i < 3; i++)
                    {
                        Thread t = new Thread(Work); t.IsBackground = true; t.SetApartmentState(ApartmentState.STA); t.Name = "HyperPane.Thumbs"; t.Start();
                    }
                }
                Monitor.Pulse(queue);
            }
        }

        static void Work()
        {
            while (true)
            {
                FileItem f;
                lock (queue)
                {
                    while (queue.Count == 0) Monitor.Wait(queue);
                    f = queue.Pop();
                    if (queue.Count > 1500) { FileItem[] keep = queue.Take(600).Reverse().ToArray(); foreach (FileItem d in queue.Skip(600)) d.ThumbDropped(); queue.Clear(); foreach (FileItem k in keep) queue.Push(k); }
                }
                ImageSource img = null;
                try { img = Load(f); } catch (Exception ex) { Log.Error("thumb", ex); }
                f.SetThumb(img);
                if (img == null) continue;
                lock (lru)
                {
                    lru.AddLast(f);
                    while (lru.Count > MemoryCap) { FileItem old = lru.First.Value; lru.RemoveFirst(); if (old != f) old.ThumbDropped(); }
                }
            }
        }

        static string KeyFor(FileItem f)
        {
            using (MD5 md5 = MD5.Create())
                return BitConverter.ToString(md5.ComputeHash(Encoding.UTF8.GetBytes(f.FullPath.ToLowerInvariant() + "|" + f.Size + "|" + f.Mtime))).Replace("-", "").Substring(0, 24);
        }

        static BitmapSource FromFile(string path, int maxPx)
        {
            using (FileStream fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
            {
                BitmapDecoder dec = BitmapDecoder.Create(fs, BitmapCreateOptions.DelayCreation | BitmapCreateOptions.IgnoreColorProfile, BitmapCacheOption.None);
                int w = dec.Frames[0].PixelWidth, h = dec.Frames[0].PixelHeight;
                fs.Position = 0;
                BitmapImage bi = new BitmapImage();
                bi.BeginInit(); bi.CacheOption = BitmapCacheOption.OnLoad; bi.CreateOptions = BitmapCreateOptions.IgnoreColorProfile;
                if (w > maxPx || h > maxPx) { if (w >= h) bi.DecodePixelWidth = maxPx; else bi.DecodePixelHeight = maxPx; }
                bi.StreamSource = fs; bi.EndInit(); bi.Freeze();
                return bi;
            }
        }

        static void Save(BitmapSource bs, string file)
        {
            try
            {
                PngBitmapEncoder enc = new PngBitmapEncoder(); enc.Frames.Add(BitmapFrame.Create(bs));
                using (FileStream fs = new FileStream(file, FileMode.Create)) enc.Save(fs);
            }
            catch { }
        }

        static ImageSource Load(FileItem f)
        {
            if (f.IsDrive) return Native.GetShellThumbnail(f.FullPath, 256, 0);
            string ext = f.Ext;
            if (!f.IsDir && (Decodable.Contains(ext) || Video.Contains(ext)))
            {
                string cached = Path.Combine(CacheDir, KeyFor(f) + ".png");
                if (File.Exists(cached)) { try { return FromFile(cached, 256); } catch { } }
                BitmapSource bs = null;
                if (Decodable.Contains(ext)) { try { bs = FromFile(f.FullPath, 256); } catch { } if (bs != null && f.Size > 300 * 1024) Save(bs, cached); }
                else
                {
                    bs = Native.GetShellThumbnail(f.FullPath, 256, 0x8);                 // real thumbnail only
                    if (bs == null && FF.Find() != null)
                    {
                        string jpg = FF.Poster(f.FullPath);
                        if (jpg != null) { try { bs = FromFile(jpg, 256); } catch { } }
                    }
                    if (bs != null) Save(bs, cached);
                }
                if (bs != null) return bs;
            }
            if (f.IsDir) return Native.GetShellThumbnail(f.FullPath, 256, 0);
            // everything else: a real shell thumbnail if a handler provides one (PSD, PDF, Office...), else one large icon per extension
            BitmapSource thumb = Native.GetShellThumbnail(f.FullPath, 256, 0x8);
            if (thumb != null) return thumb;
            bool perFile = ext == "exe" || ext == "lnk" || ext == "ico" || ext == "url";
            ImageSource icon;
            lock (extIcons) if (!perFile && extIcons.TryGetValue(ext, out icon)) return icon;
            icon = Native.GetShellThumbnail(f.FullPath, 96, 0x4);                        // icon only
            if (icon != null && !perFile) lock (extIcons) extIcons[ext] = icon;
            return icon;
        }

        public static void Clear(bool disk)
        {
            lock (lru) { foreach (FileItem f in lru) f.ThumbDropped(); lru.Clear(); }
            lock (extIcons) extIcons.Clear();
            if (disk) TrimDisk(0);
        }

        /// <summary>Deletes the oldest cached thumbnails until the folder is under the limit (MB).</summary>
        public static void TrimDisk(long limitMb)
        {
            try
            {
                long total = 0, limit = limitMb * 1024 * 1024;
                foreach (FileInfo fi in new DirectoryInfo(CacheDir).GetFiles().OrderByDescending(delegate(FileInfo x) { return x.LastWriteTimeUtc; }))
                {
                    total += fi.Length;
                    if (total > limit) { try { fi.Delete(); } catch { } }
                }
            }
            catch { }
        }
        public static long DiskBytes()
        {
            try { return new DirectoryInfo(CacheDir).GetFiles().Sum(delegate(FileInfo x) { return x.Length; }); } catch { return 0; }
        }
    }

    /// <summary>Reads image / video dimensions and media duration for the details columns, lazily and off the UI thread.</summary>
    static class Meta
    {
        static readonly Stack<FileItem> queue = new Stack<FileItem>();
        static bool started;
        sealed class Entry { public int W, H; public double Dur; }
        static readonly Dictionary<string, Entry> cache = new Dictionary<string, Entry>(StringComparer.OrdinalIgnoreCase);

        static readonly HashSet<string> Img = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "png", "jpg", "jpeg", "jfif", "bmp", "gif", "tif", "tiff", "ico", "webp", "tga", "psd", "dds", "exr", "hdr", "heic" };
        static readonly HashSet<string> Vid = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "mp4", "m4v", "mov", "wmv", "avi", "mkv", "webm", "mpg", "mpeg" };
        static readonly HashSet<string> Aud = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "mp3", "wav", "wma", "m4a", "aac", "flac", "ogg" };
        static readonly HashSet<string> WpfImg = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "png", "jpg", "jpeg", "jfif", "bmp", "gif", "tif", "tiff", "ico", "webp" };

        public static bool Applies(FileItem f) { if (f.IsDir) return false; string e = f.Ext; return Img.Contains(e) || Vid.Contains(e) || Aud.Contains(e); }

        public static void Request(FileItem f)
        {
            lock (queue)
            {
                queue.Push(f);
                if (!started)
                {
                    started = true;
                    for (int i = 0; i < 2; i++) { Thread t = new Thread(Work); t.IsBackground = true; t.SetApartmentState(ApartmentState.STA); t.Name = "HyperPane.Meta"; t.Start(); }
                }
                Monitor.Pulse(queue);
            }
        }

        static void Work()
        {
            while (true)
            {
                FileItem f;
                lock (queue) { while (queue.Count == 0) Monitor.Wait(queue); f = queue.Pop(); }
                try { Ensure(f); } catch { f.SetMeta(0, 0, 0); }
            }
        }

        /// <summary>Synchronous read (used by the worker, and by sorting so every row has a value).</summary>
        public static void Ensure(FileItem f)
        {
            if (f.MetaDone) return;
            if (!Applies(f)) { f.SetMeta(0, 0, 0); return; }
            string key = f.FullPath + "|" + f.Mtime + "|" + f.Size;
            Entry e;
            lock (cache) cache.TryGetValue(key, out e);
            if (e == null)
            {
                e = new Entry(); string ext = f.Ext;
                if (WpfImg.Contains(ext))
                {
                    try
                    {
                        using (FileStream fs = new FileStream(f.FullPath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                        {
                            BitmapFrame fr = BitmapDecoder.Create(fs, BitmapCreateOptions.DelayCreation | BitmapCreateOptions.IgnoreColorProfile, BitmapCacheOption.None).Frames[0];
                            e.W = fr.PixelWidth; e.H = fr.PixelHeight;
                        }
                    }
                    catch { }
                }
                if (e.W == 0)
                {
                    // Windows property handlers read container headers without needing a codec
                    int w, h; double dur;
                    if (Native.ReadMediaProps(f.FullPath, Vid.Contains(ext), out w, out h, out dur)) { e.W = w; e.H = h; e.Dur = dur; }
                }
                if ((Vid.Contains(ext) && e.W == 0) || ((Vid.Contains(ext) || Aud.Contains(ext)) && e.Dur <= 0))
                {
                    MediaInfo mi = FF.Probe(f.FullPath);
                    if (mi != null) { if (e.W == 0) { e.W = mi.W; e.H = mi.H; } if (e.Dur <= 0) e.Dur = mi.Seconds; }
                }
                lock (cache) { if (cache.Count > 60000) cache.Clear(); cache[key] = e; }
            }
            f.SetMeta(e.W, e.H, e.Dur);
        }
    }
}
