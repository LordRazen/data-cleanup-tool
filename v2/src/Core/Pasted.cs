using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace PhotoSorter.Core
{
    /// <summary>Reads files and pictures from the clipboard.</summary>
    public static class Pasted
    {
        /// <summary>A picture without a file is stored here first and then copied like any other file, so that undo and redo work. Only for this session.</summary>
        static string Folder { get { return Path.Combine(Settings.DataFolder, "Pasted"); } }

        static HashSet<string> waiting = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        /// <summary>Files and folders that were cut here and not pasted so far. They are shown half transparent.</summary>
        public static bool Waits(string path) { return waiting.Contains(path); }
        public static void SetWaiting(IEnumerable<string> paths) { waiting = new HashSet<string>(paths, StringComparer.OrdinalIgnoreCase); }

        public static void Clean()
        {
            try { if (Directory.Exists(Folder)) Directory.Delete(Folder, true); }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }

        /// <summary>Files and folders copied or cut in the Windows Explorer.</summary>
        public static List<string> Paths(IDataObject data)
        {
            return ((data.GetDataPresent(DataFormats.FileDrop) ? data.GetData(DataFormats.FileDrop) as string[] : null) ?? new string[0]).ToList();
        }

        /// <summary>The same the other way round, as the Windows Explorer understands it.</summary>
        public static DataObject Pack(List<string> paths, bool cut)
        {
            DataObject data = new DataObject();
            data.SetData(DataFormats.FileDrop, paths.ToArray());
            data.SetData("Preferred DropEffect", new MemoryStream(BitConverter.GetBytes((int)(cut ? DragDropEffects.Move : DragDropEffects.Copy | DragDropEffects.Link))));
            return data;
        }

        /// <summary>The files were cut, not copied.</summary>
        public static bool IsCut(IDataObject data)
        {
            MemoryStream s = data.GetDataPresent("Preferred DropEffect") ? data.GetData("Preferred DropEffect") as MemoryStream : null;
            if (s == null || s.Length == 0) return false;
            int effect = s.ToArray()[0];
            return (effect & (int)DragDropEffects.Move) != 0 && (effect & (int)DragDropEffects.Copy) == 0;
        }

        /// <summary>A picture from a browser, a screenshot and the like, as the function that writes it. Null if there is none.</summary>
        public static Action<string> Picture(IDataObject data)
        {
            // Only this format keeps transparency reliably.
            MemoryStream png = data.GetDataPresent("PNG") ? data.GetData("PNG") as MemoryStream : null;
            if (png != null && png.Length > 8)
            {
                byte[] bytes = png.ToArray();
                if (bytes[0] == 0x89 && bytes[1] == 'P') return path => File.WriteAllBytes(path, bytes);
            }
            BitmapSource b = data.GetDataPresent(DataFormats.Bitmap, true) ? data.GetData(DataFormats.Bitmap, true) as BitmapSource : null;
            if (b == null) return null;
            // The fourth byte is often empty there, the picture would be invisible.
            BitmapSource solid = new FormatConvertedBitmap(b, PixelFormats.Bgr24, null, 0);
            solid = new WriteableBitmap(solid);
            solid.Freeze();
            return delegate(string path)
            {
                PngBitmapEncoder enc = new PngBitmapEncoder();
                enc.Frames.Add(BitmapFrame.Create(solid));
                using (FileStream fs = File.Create(path)) enc.Save(fs);
            };
        }

        /// <summary>Stores the picture with the present time as its name.</summary>
        public static string Store(Action<string> picture)
        {
            Directory.CreateDirectory(Folder);
            string path = FileOps.UniquePath(Path.Combine(Folder, "Eingefügt " + DateTime.Now.ToString("yyyy-MM-dd HH-mm-ss") + ".png"));
            picture(path);
            return path;
        }
    }
}
