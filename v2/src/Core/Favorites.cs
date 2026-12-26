using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace PhotoSorter.Core
{
    /// <summary>
    /// Favourites are copies in _BestOf. A copy keeps the modification time of its original, which
    /// links the two without a database, even after the original was moved or renamed.
    /// </summary>
    public static class Favorites
    {
        /// <summary>_BestOf folder of the folder that is shown.</summary>
        public static string Folder;
        static ILookup<long, FileInfo> copies = new FileInfo[0].ToLookup(f => 0L);

        public static void Refresh()
        {
            List<FileInfo> files = new List<FileInfo>();
            try
            {
                if (Folder != null && Directory.Exists(Folder))
                    files = new DirectoryInfo(Folder).EnumerateFiles("*", SearchOption.TopDirectoryOnly).ToList();
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
            copies = files.ToLookup(f => f.LastWriteTimeUtc.Ticks);
        }

        public static List<string> CopiesOf(PhotoItem p) { return CopiesOf(p.Name, p.Size, p.Modified); }

        public static List<string> CopiesOf(string name, long size, DateTime modified)
        {
            return copies[modified.ToUniversalTime().Ticks].Where(c => Matches(name, size, c)).Select(c => c.FullName).ToList();
        }

        static bool Matches(string name, long size, FileInfo copy)
        {
            if (!FileOps.Same(Path.GetExtension(name), copy.Extension)) return false;
            if (copy.Length == size) return true;
            // Editing with another program can change the size. The name may have got a number because of a conflict.
            string stem = Path.GetFileNameWithoutExtension(name), other = Path.GetFileNameWithoutExtension(copy.Name);
            if (FileOps.Same(stem, other)) return true;
            int number;
            return other.StartsWith(stem + "_", StringComparison.OrdinalIgnoreCase) && int.TryParse(other.Substring(stem.Length + 1), out number);
        }
    }
}
