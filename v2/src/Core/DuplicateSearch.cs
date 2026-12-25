using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Threading;
using System.Threading.Tasks;

namespace PhotoSorter.Core
{
    /// <summary>
    /// Finds files with exactly the same content, byte for byte. Names and dates do not matter.
    /// Only files of the same size are read, completely, and compared by SHA-256.
    /// </summary>
    public class DuplicateSearch
    {
        class Entry
        {
            public string Path, Hash;
            public long Size;
            public DateTime Created, Changed;
        }

        readonly List<Entry> candidates;
        readonly Func<bool> stop;
        List<List<Entry>> groups = new List<List<Entry>>();
        long read;
        int done, unreadable;

        public int Count { get { return candidates.Count; } }
        public int Done { get { return done; } }
        public int Unreadable { get { return unreadable; } }
        public int Groups { get { return groups.Count; } }
        /// <summary>0 to 1, by bytes: a large video counts more than a picture.</summary>
        public double Progress { get { return (double)Interlocked.Read(ref read) / Math.Max(1, candidates.Sum(e => e.Size)); } }

        public DuplicateSearch(IEnumerable<string> files, Func<bool> stop)
        {
            this.stop = stop;
            // Empty files have no content that could be the same.
            candidates = files.Select(Look).Where(e => e != null && e.Size > 0).GroupBy(e => e.Size).Where(g => g.Count() > 1).SelectMany(g => g).ToList();
        }

        // Favourites are copies on purpose. Files that were sorted out already must never be the ones that stay.
        static bool IsSkipped(string name) { return FileOps.Same(name, "_BestOf") || FolderNode.IsSortedOutName(name); }

        /// <summary>Files in a folder and all folders below. Links are left out: they would show the same file twice.</summary>
        public static List<string> FilesBelow(string root, Func<bool> stop, bool favourites = false)
        {
            List<string> files = new List<string>();
            Queue<string> folders = new Queue<string>(new[] { root });
            while (folders.Count > 0 && !stop())
            {
                string d = folders.Dequeue();
                try
                {
                    files.AddRange(new DirectoryInfo(d).EnumerateFiles().Where(f => (f.Attributes & (FileAttributes.Hidden | FileAttributes.System)) == 0).Select(f => f.FullName));
                    foreach (DirectoryInfo s in new DirectoryInfo(d).EnumerateDirectories())
                        if ((s.Attributes & (FileAttributes.Hidden | FileAttributes.System | FileAttributes.ReparsePoint)) == 0 && (!IsSkipped(s.Name) || (favourites && !FolderNode.IsSortedOutName(s.Name)))) folders.Enqueue(s.FullName);
                }
                catch (IOException) { }
                catch (UnauthorizedAccessException) { }
            }
            return files;
        }

        static Entry Look(string path)
        {
            try
            {
                FileInfo f = new FileInfo(path);
                return f.Exists ? new Entry { Path = path, Size = f.Length, Created = f.CreationTimeUtc, Changed = f.LastWriteTimeUtc } : null;
            }
            catch (IOException) { return null; }
            catch (UnauthorizedAccessException) { return null; }
        }

        public void Run()
        {
            // Two at a time: more would only make a hard disk jump back and forth.
            Parallel.ForEach(candidates, new ParallelOptions { MaxDegreeOfParallelism = 2 }, delegate(Entry e)
            {
                if (stop()) return;
                try { e.Hash = HashOf(e.Path); }
                catch (IOException) { Interlocked.Increment(ref unreadable); }
                catch (UnauthorizedAccessException) { Interlocked.Increment(ref unreadable); }
                Interlocked.Increment(ref done);
            });
            if (stop()) return;
            groups = candidates.Where(e => e.Hash != null).GroupBy(e => e.Size + "|" + e.Hash).Where(g => g.Count() > 1).Select(g => g.ToList()).ToList();
        }

        string HashOf(string path)
        {
            using (SHA256 sha = new SHA256CryptoServiceProvider())
            using (FileStream s = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, 4096, FileOptions.SequentialScan))
            {
                byte[] block = new byte[1 << 20];
                int n;
                while ((n = s.Read(block, 0, block.Length)) > 0)
                {
                    if (stop()) return null;
                    sha.TransformBlock(block, 0, n, null, 0);
                    Interlocked.Add(ref read, n);
                }
                sha.TransformFinalBlock(block, 0, 0);
                return Convert.ToBase64String(sha.Hash);
            }
        }

        /// <summary>
        /// All files except the one with the oldest creation date of each group, each with the file that stays. Looks at the disk again:
        /// files that were moved or changed since the search do not count, so one always remains.
        /// </summary>
        public Dictionary<string, string> Superfluous()
        {
            Dictionary<string, string> result = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (List<Entry> g in groups)
            {
                List<Entry> still = g.Where(Unchanged).ToList();
                still.Sort(OldestFirst);
                foreach (Entry e in still.Skip(1)) result[e.Path] = still[0].Path;
            }
            return result;
        }

        static bool Unchanged(Entry e)
        {
            Entry now = Look(e.Path);
            return now != null && now.Size == e.Size && now.Changed == e.Changed;
        }

        /// <summary>Same creation date: older change, then the shorter name ("a.jpg" before "a - Kopie.jpg").</summary>
        static int OldestFirst(Entry a, Entry b)
        {
            int c = a.Created.CompareTo(b.Created);
            if (c == 0) c = a.Changed.CompareTo(b.Changed);
            if (c == 0) c = a.Path.Length.CompareTo(b.Path.Length);
            return c != 0 ? c : ShellInterop.StrCmpLogicalW(a.Path, b.Path);
        }
    }
}
