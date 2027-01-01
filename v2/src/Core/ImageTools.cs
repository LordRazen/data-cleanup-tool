using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace PhotoSorter.Core
{
    public enum MediaKind { Other, Photo, Video }

    public class ImageDetails
    {
        public int Width;
        public int Height;
        /// <summary>Of a PDF or text, 0 if unknown.</summary>
        public int Pages;
        public string Camera;
        public DateTime? Taken;
    }

    public static class ImageTools
    {
        static readonly HashSet<string> Photos = new HashSet<string>(StringComparer.OrdinalIgnoreCase) {
            ".jpg", ".jpeg", ".jfif", ".png", ".gif", ".bmp", ".tif", ".tiff", ".webp", ".heic", ".heif", ".avif" };
        static readonly HashSet<string> Raws = new HashSet<string>(StringComparer.OrdinalIgnoreCase) {
            ".cr2", ".cr3", ".crw", ".nef", ".nrw", ".arw", ".sr2", ".srf", ".orf", ".rw2", ".raf", ".pef", ".srw", ".dng", ".raw",
            ".rwl", ".3fr", ".iiq", ".x3f", ".kdc", ".dcr", ".erf", ".mrw", ".mos" };
        static readonly HashSet<string> Videos = new HashSet<string>(StringComparer.OrdinalIgnoreCase) {
            ".mp4", ".mov", ".m4v", ".avi", ".mkv", ".3gp", ".mts", ".m2ts", ".wmv", ".webm",
            ".mpg", ".mpeg", ".m2v", ".vob", ".flv", ".ogv", ".3g2", ".asf", ".divx", ".mxf" };

        public static bool IsRaw(string path) { return Raws.Contains(Path.GetExtension(path)); }

        public static MediaKind KindOf(string path)
        {
            string e = Path.GetExtension(path);
            return Photos.Contains(e) || Raws.Contains(e) ? MediaKind.Photo : Videos.Contains(e) ? MediaKind.Video : MediaKind.Other;
        }

        static bool UsesOrientationTag(string path)
        {
            switch (Path.GetExtension(path).ToLowerInvariant())
            {
                case ".jpg": case ".jpeg": case ".jfif": case ".tif": case ".tiff": return true;
                default: return false;
            }
        }

        /// <summary>Only the display is turned, so every picture format works. Videos are shown as their header says.</summary>
        public static bool CanRotate(string path) { return KindOf(path) == MediaKind.Photo; }

        static FileStream OpenShared(string path)
        {
            // Delete sharing: a file that is still being decoded can already be moved.
            return new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        }

        /// <summary>Loads the picture as it is displayed: upright, frozen. The longer edge is at most maxEdge.</summary>
        public static BitmapSource Load(string path, int maxEdge)
        {
            BitmapSource document = Documents.IsDocument(path) ? Documents.Small(path, maxEdge) : null;
            if (document != null) return document;
            if (KindOf(path) == MediaKind.Other) return ShellInterop.GetThumbnailOrIcon(path, Math.Min(maxEdge, 1024));
            if (KindOf(path) == MediaKind.Video)
            {
                // Explorer is only asked for formats the player does not know.
                BitmapSource frame = VideoFrames.Get(path);
                if (frame == null) return ShellInterop.GetThumbnail(path, maxEdge);
                double f = maxEdge / (double)Math.Max(frame.PixelWidth, frame.PixelHeight);
                if (f >= 1) return frame;
                BitmapSource small = new CachedBitmap(new TransformedBitmap(frame, new ScaleTransform(f, f)), BitmapCreateOptions.None, BitmapCacheOption.OnLoad);
                small.Freeze();
                return small;
            }
            if (IsRaw(path))
            {
                BitmapSource inside = LoadEmbedded(path, maxEdge);
                if (inside != null) return Orient(inside, ShownOrientation(path));
            }
            try
            {
                return LoadWic(path, maxEdge, BitmapCreateOptions.None);
            }
            catch (Exception)
            {
                try { return LoadWic(path, maxEdge, BitmapCreateOptions.IgnoreColorProfile); }
                catch (Exception)
                {
                    // Explorer has already applied the rotation the camera noted.
                    BitmapSource known = ShellInterop.GetThumbnail(path, Math.Min(maxEdge, 1024));
                    return known == null ? null : Orient(known, ExifTools.Turn(1, ViewTurns.Get(path)));
                }
            }
        }

        /// <summary>Preview the camera stored in the RAW file, null if there is none.</summary>
        static BitmapSource LoadEmbedded(string path, int maxEdge)
        {
            try
            {
                byte[] jpeg = RawPreview.Read(path, maxEdge);
                if (jpeg == null) return null;
                try { return Decode(new MemoryStream(jpeg), maxEdge, BitmapCreateOptions.None); }
                catch (Exception) { return Decode(new MemoryStream(jpeg), maxEdge, BitmapCreateOptions.IgnoreColorProfile); }
            }
            catch (Exception) { return null; } // damaged: the other ways are tried
        }

        static BitmapSource LoadWic(string path, int maxEdge, BitmapCreateOptions options)
        {
            using (FileStream fs = OpenShared(path)) return Orient(Decode(fs, maxEdge, options), ShownOrientation(path));
        }

        static BitmapSource Decode(Stream fs, int maxEdge, BitmapCreateOptions options)
        {
            {
                BitmapFrame frame = BitmapDecoder.Create(fs, BitmapCreateOptions.DelayCreation | BitmapCreateOptions.IgnoreColorProfile, BitmapCacheOption.None).Frames[0];
                int w = frame.PixelWidth, h = frame.PixelHeight;
                fs.Position = 0;
                BitmapImage img = new BitmapImage();
                img.BeginInit();
                img.CacheOption = BitmapCacheOption.OnLoad;
                img.CreateOptions = options;
                if (Math.Max(w, h) > maxEdge)
                {
                    if (w >= h) img.DecodePixelWidth = maxEdge; else img.DecodePixelHeight = maxEdge;
                }
                img.StreamSource = fs;
                img.EndInit();
                img.Freeze();
                return img;
            }
        }

        /// <summary>
        /// Writes a new file with the picture straightened: turned as it is displayed, levelled by the angle, corners cut off.
        /// Full size, EXIF data, colour profile and dates are kept. The source is only read, an existing target is an error.
        /// </summary>
        public static void SaveStraightened(string path, string target, double angle)
        {
            byte[] head;
            IList<ColorContext> colors = null;
            BitmapSource full;
            using (Stream fs = OpenPicture(path))
            {
                head = new byte[(int)Math.Min(256 * 1024, fs.Length)];
                int n = 0, r;
                while (n < head.Length && (r = fs.Read(head, n, head.Length - n)) > 0) n += r;
                fs.Position = 0;
                BitmapFrame frame = BitmapDecoder.Create(fs, BitmapCreateOptions.PreservePixelFormat | BitmapCreateOptions.IgnoreColorProfile, BitmapCacheOption.OnLoad).Frames[0];
                PixelFormat f = frame.Format;
                if (f == PixelFormats.Bgr24 || f == PixelFormats.Bgr32 || f == PixelFormats.Bgra32 || f == PixelFormats.Rgb24)
                {
                    // The colours stay as they are in the file, together with their profile.
                    full = frame;
                    // The first profile is the one in the file. A second one only repeats the EXIF entry, which is often wrong.
                    try { if (frame.ColorContexts != null) colors = frame.ColorContexts.Take(1).ToList(); } catch (Exception) { }
                }
                else { fs.Position = 0; full = Decode(fs, int.MaxValue, BitmapCreateOptions.None); }
            }
            BitmapSource level = Horizon.Straighten(Orient(full, ShownOrientation(path)), angle);
            bool jpeg = !FileOps.Same(Path.GetExtension(target), ".png");
            BitmapEncoder encoder = jpeg ? (BitmapEncoder)new JpegBitmapEncoder { QualityLevel = 95 } : new PngBitmapEncoder();
            byte[] block = jpeg ? ExifTools.BlockFor(head, level.PixelWidth, level.PixelHeight) : null;
            BitmapMetadata note = null;
            if (jpeg && block == null)
            {
                ImageDetails d = ReadDetails(path);
                note = new BitmapMetadata("jpg");
                if (!string.IsNullOrWhiteSpace(d.Camera)) note.CameraModel = d.Camera;
                if (d.Taken != null) note.SetQuery("/app1/ifd/exif/{ushort=36867}", d.Taken.Value.ToString("yyyy:MM:dd HH:mm:ss", System.Globalization.CultureInfo.InvariantCulture));
            }
            encoder.Frames.Add(BitmapFrame.Create(level, null, note, colors == null ? null : new System.Collections.ObjectModel.ReadOnlyCollection<ColorContext>(colors)));
            MemoryStream made = new MemoryStream();
            encoder.Save(made);
            byte[] bytes = made.ToArray();
            if (block != null) bytes = ExifTools.WithBlock(bytes, block);
            using (FileStream to = new FileStream(target, FileMode.CreateNew, FileAccess.Write))
            {
                try { to.Write(bytes, 0, bytes.Length); }
                catch (IOException) { to.Close(); File.Delete(target); throw; }
            }
            // It belongs beside the original, also when sorted by date.
            File.SetCreationTimeUtc(target, File.GetCreationTimeUtc(path));
            File.SetLastWriteTimeUtc(target, File.GetLastWriteTimeUtc(path));
        }

        /// <summary>The file itself, or the picture the camera put into a RAW file.</summary>
        static Stream OpenPicture(string path)
        {
            byte[] inside = IsRaw(path) ? RawPreview.Read(path, int.MaxValue) : null;
            return inside != null ? (Stream)new MemoryStream(inside) : OpenShared(path);
        }

        static BitmapSource Orient(BitmapSource src, int orientation)
        {
            if (orientation <= 1) return src;
            bool flip = orientation == 2 || orientation == 4 || orientation == 5 || orientation == 7;
            int angle = 0;
            if (orientation == 6 || orientation == 7) angle = 90;
            else if (orientation == 3 || orientation == 4) angle = 180;
            else if (orientation == 8 || orientation == 5) angle = 270;
            TransformGroup g = new TransformGroup();
            if (flip) g.Children.Add(new ScaleTransform(-1, 1));
            if (angle != 0) g.Children.Add(new RotateTransform(angle));
            // CachedBitmap: do the work here in the background, not while rendering.
            BitmapSource r = new CachedBitmap(new TransformedBitmap(src, g), BitmapCreateOptions.None, BitmapCacheOption.OnLoad);
            r.Freeze();
            return r;
        }

        public static ImageDetails ReadDetails(string path)
        {
            ImageDetails d = new ImageDetails();
            int turns, w, h;
            if (VideoFile.Read(path, out turns, out w, out h))
            {
                bool turned = ShownOrientation(path) >= 5;
                d.Width = turned ? h : w;
                d.Height = turned ? w : h;
            }
            if (KindOf(path) == MediaKind.Video) d.Taken = VideoFile.Recorded(path);
            if (KindOf(path) != MediaKind.Photo) return d;
            int orientation;
            ExifTools.Read(path, out orientation, out d.Taken, out d.Camera);
            if (IsRaw(path))
            {
                // Windows often knows no decoder, or only sees the small preview.
                try { RawPreview.ReadSize(path, out d.Width, out d.Height); }
                catch (IOException) { }
                catch (UnauthorizedAccessException) { }
                if (d.Width > 0)
                {
                    if (ShownOrientation(path) >= 5) { int x = d.Width; d.Width = d.Height; d.Height = x; }
                    return d;
                }
            }
            try
            {
                using (FileStream fs = OpenShared(path))
                {
                    BitmapFrame f = BitmapDecoder.Create(fs, BitmapCreateOptions.DelayCreation | BitmapCreateOptions.IgnoreColorProfile, BitmapCacheOption.None).Frames[0];
                    bool swap = ShownOrientation(path) >= 5;
                    d.Width = swap ? f.PixelHeight : f.PixelWidth;
                    d.Height = swap ? f.PixelWidth : f.PixelHeight;
                    BitmapMetadata m = f.Metadata as BitmapMetadata;
                    if (m != null) d.Camera = m.CameraModel ?? d.Camera;
                    if (m != null && d.Taken == null)
                    {
                        object t = m.GetQuery("System.Photo.DateTaken");
                        if (t is System.Runtime.InteropServices.ComTypes.FILETIME)
                        {
                            System.Runtime.InteropServices.ComTypes.FILETIME f2 = (System.Runtime.InteropServices.ComTypes.FILETIME)t;
                            d.Taken = DateTime.FromFileTime(((long)f2.dwHighDateTime << 32) | (uint)f2.dwLowDateTime);
                        }
                    }
                }
            }
            catch (Exception) { } // metadata is optional, damaged files still have to be sortable
            return d;
        }

        static readonly int[] OrientationOfTurns = { 1, 6, 3, 8 };

        /// <summary>EXIF value 1 to 8 stored in the file, also for videos. 1 = nothing to turn.</summary>
        public static int StoredOrientation(string path)
        {
            int orientation = 1, turns, w, h;
            DateTime? taken;
            if (UsesOrientationTag(path)) ExifTools.Read(path, out orientation, out taken);
            else if (VideoFile.Read(path, out turns, out w, out h)) orientation = OrientationOfTurns[turns];
            else if (IsRaw(path))
            {
                try { orientation = RawPreview.ReadOrientation(path); }
                catch (IOException) { }
                catch (UnauthorizedAccessException) { }
            }
            return orientation;
        }

        /// <summary>What the camera noted plus the turns of the user. The file stays as it is.</summary>
        public static int ShownOrientation(string path)
        {
            int stored = StoredOrientation(path);
            return CanRotate(path) ? ExifTools.Turn(stored, ViewTurns.Get(path)) : stored;
        }

        /// <summary>Quarter turns of a displayed video.</summary>
        public static int ShownTurns(string path) { return Math.Max(0, Array.IndexOf(OrientationOfTurns, ShownOrientation(path))); }
    }
}
