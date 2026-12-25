using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace PhotoSorter.Core
{
    public enum MediaKind { Other, Photo, Video }

    public class ImageDetails
    {
        public int Width;
        public int Height;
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

        static bool UsesPixelRotation(string path)
        {
            string e = Path.GetExtension(path).ToLowerInvariant();
            return e == ".png" || e == ".bmp";
        }

        public static bool CanRotate(string path) { return UsesOrientationTag(path) || UsesPixelRotation(path) || VideoFile.CanRotate(path); }

        static FileStream OpenShared(string path)
        {
            // Delete sharing: a file that is still being decoded can already be moved.
            return new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        }

        /// <summary>Loads an upright, frozen bitmap whose longer edge is at most maxEdge.</summary>
        public static BitmapSource Load(string path, int maxEdge)
        {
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
            try
            {
                return LoadWic(path, maxEdge, BitmapCreateOptions.None);
            }
            catch (Exception)
            {
                try { return LoadWic(path, maxEdge, BitmapCreateOptions.IgnoreColorProfile); }
                catch (Exception) { return ShellInterop.GetThumbnail(path, Math.Min(maxEdge, 1024)); }
            }
        }

        static BitmapSource LoadWic(string path, int maxEdge, BitmapCreateOptions options)
        {
            using (FileStream fs = OpenShared(path))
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

                int orientation = 1;
                DateTime? taken;
                if (UsesOrientationTag(path)) ExifTools.Read(path, out orientation, out taken);
                return Orient(img, orientation);
            }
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
            if (VideoFile.Read(path, out turns, out w, out h)) { d.Width = turns % 2 == 0 ? w : h; d.Height = turns % 2 == 0 ? h : w; }
            if (KindOf(path) != MediaKind.Photo) return d;
            int orientation;
            ExifTools.Read(path, out orientation, out d.Taken);
            try
            {
                using (FileStream fs = OpenShared(path))
                {
                    BitmapFrame f = BitmapDecoder.Create(fs, BitmapCreateOptions.DelayCreation | BitmapCreateOptions.IgnoreColorProfile, BitmapCacheOption.None).Frames[0];
                    bool swap = UsesOrientationTag(path) && orientation >= 5;
                    d.Width = swap ? f.PixelHeight : f.PixelWidth;
                    d.Height = swap ? f.PixelWidth : f.PixelHeight;
                    BitmapMetadata m = f.Metadata as BitmapMetadata;
                    if (m != null) d.Camera = m.CameraModel;
                }
            }
            catch (Exception) { } // metadata is optional, damaged files still have to be sortable
            return d;
        }

        /// <summary>Turns a file clockwise. JPEG/TIFF via orientation tag, PNG/BMP by rewriting the pixels losslessly.</summary>
        public static void Rotate(string path, int quarterTurns)
        {
            int turns = ((quarterTurns % 4) + 4) % 4;
            if (turns == 0) return;
            if (!CanRotate(path)) throw new NotSupportedException("Dieses Format kann nicht verlustfrei gedreht werden.");

            if (VideoFile.CanRotate(path)) { VideoFile.Rotate(path, turns); return; }
            byte[] source = File.ReadAllBytes(path);
            byte[] result;
            if (UsesOrientationTag(path))
            {
                int orientation; DateTime? taken;
                ExifTools.Read(path, out orientation, out taken);
                result = ExifTools.SetOrientation(source, ExifTools.Turn(orientation, turns));
            }
            else result = RotatePixels(path, source, turns);
            ReplaceContent(path, result);
        }

        static byte[] RotatePixels(string path, byte[] source, int turns)
        {
            bool png = Path.GetExtension(path).Equals(".png", StringComparison.OrdinalIgnoreCase);
            if (png && Encoding.ASCII.GetString(source, 0, Math.Min(source.Length, 4096)).Contains("acTL"))
                throw new NotSupportedException("Animierte PNG-Dateien können nicht gedreht werden.");
            using (MemoryStream input = new MemoryStream(source))
            using (MemoryStream output = new MemoryStream())
            {
                BitmapFrame f = BitmapDecoder.Create(input, BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad).Frames[0];
                BitmapEncoder enc;
                if (png) enc = new PngBitmapEncoder(); else enc = new BmpBitmapEncoder();
                BitmapMetadata meta = null;
                if (png && f.Metadata != null) meta = (BitmapMetadata)f.Metadata.Clone();
                enc.Frames.Add(BitmapFrame.Create(new TransformedBitmap(f, new RotateTransform(turns * 90)), null, meta, png ? f.ColorContexts : null));
                enc.Save(output);
                return output.ToArray();
            }
        }

        /// <summary>Writes a complete new file first and only then swaps it in. Keeps the file dates.</summary>
        static void ReplaceContent(string path, byte[] content)
        {
            if ((File.GetAttributes(path) & FileAttributes.ReadOnly) != 0)
                throw new UnauthorizedAccessException("Die Datei ist schreibgeschützt.");
            DateTime created = File.GetCreationTimeUtc(path), modified = File.GetLastWriteTimeUtc(path);
            string id = Guid.NewGuid().ToString("N").Substring(0, 8);
            string temp = path + "." + id + ".new", backup = path + "." + id + ".bak";
            try
            {
                using (FileStream fs = new FileStream(temp, FileMode.CreateNew, FileAccess.Write))
                {
                    fs.Write(content, 0, content.Length);
                    fs.Flush(true);
                }
                File.SetCreationTimeUtc(temp, created);
                File.SetLastWriteTimeUtc(temp, modified);
                FileOps.MoveWithRetry(path, backup);
                try { File.Move(temp, path); }
                catch { File.Move(backup, path); throw; }
                // NTFS may carry over the creation time of the replaced name, so set it again.
                File.SetCreationTimeUtc(path, created);
                File.Delete(backup);
            }
            finally
            {
                if (File.Exists(temp)) File.Delete(temp);
            }
        }
    }
}
