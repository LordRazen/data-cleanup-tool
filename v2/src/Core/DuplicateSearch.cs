using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text.RegularExpressions;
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
            /// <summary>Lies in the reference folder: only compared, never moved.</summary>
            public bool IsReference;
            /// <summary>Only files of the same scope are compared. Null if all are.</summary>
            public string Scope;
        }

        readonly List<Entry> candidates;
        readonly Func<bool> stop;
        readonly bool withReference;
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

        /// <summary>Several folders in one go. Each key is a folder with its files, doublets only count within the same folder.</summary>
        public DuplicateSearch(IEnumerable<KeyValuePair<string, List<string>>> filesByFolder, Func<bool> stop)
        {
            this.stop = stop;
            candidates = filesByFolder.SelectMany(d => d.Value.Select(Look).Where(e => e != null && e.Size > 0).Select(e => { e.Scope = d.Key; return e; }).GroupBy(e => e.Size).Where(g => g.Count() > 1).SelectMany(g => g)).ToList();
        }

        /// <summary>Finds files that also exist in a reference folder. Doublets only among the files or only among the references do not count.</summary>
        public DuplicateSearch(IEnumerable<string> files, IEnumerable<string> references, Func<bool> stop)
        {
            this.stop = stop;
            withReference = true;
            List<Entry> both = files.Select(Look).Concat(references.Select(Look).Select(e => { if (e != null) e.IsReference = true; return e; })).Where(e => e != null && e.Size > 0).ToList();
            candidates = both.GroupBy(e => e.Size).Where(IsMixed).SelectMany(g => g).ToList();
        }

        static bool IsMixed(IEnumerable<Entry> g) { return g.Any(e => e.IsReference) && g.Any(e => !e.IsReference); }

        /// <summary>Why a folder cannot be the reference for the files below root. Null if it can.</summary>
        public static string ReferenceProblem(string reference, string root)
        {
            if (string.IsNullOrEmpty(reference)) return "Wähle einen Referenzordner aus.";
            if (!Directory.Exists(reference)) return "Diesen Ordner gibt es nicht oder er ist nicht erreichbar.";
            if (FileOps.IsInside(root, reference)) return "Der Referenzordner darf nicht der Hauptordner sein und ihn nicht enthalten.";
            if (reference.Split('\\').Any(FolderNode.IsSortedOutName)) return "Aussortierte Dateien können keine Referenz sein.";
            return null;
        }

        // Favourites are copies on purpose. Files that were sorted out already must never be the ones that stay.
        static bool IsSkipped(string name) { return FileOps.Same(name, "_BestOf") || FolderNode.IsSortedOutName(name); }

        /// <summary>Files in a folder and all folders below. Links are left out: they would show the same file twice.</summary>
        public static List<string> FilesBelow(string root, Func<bool> stop, bool favourites = false, Action<string> unreadable = null)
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
                catch (IOException) { if (unreadable != null) unreadable(d); }
                catch (UnauthorizedAccessException) { if (unreadable != null) unreadable(d); }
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
            groups = candidates.Where(e => e.Hash != null).GroupBy(e => e.Size + "|" + e.Hash + "|" + e.Scope).Where(g => withReference ? IsMixed(g) : g.Count() > 1).Select(g => g.ToList()).ToList();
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
        /// All files except one of each group (see BestFirst), each with the file that stays. Looks at the disk again:
        /// files that were moved or changed since the search do not count, so one always remains.
        /// With a reference folder all files outside it are superfluous, as long as the file in the reference is still there.
        /// </summary>
        public Dictionary<string, string> Superfluous()
        {
            Dictionary<string, string> result = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (List<Entry> g in groups)
            {
                List<Entry> still = g.Where(Unchanged).ToList();
                still.Sort(BestFirst);
                if (withReference)
                {
                    List<Entry> kept = still.Where(e => e.IsReference).ToList();
                    if (kept.Count == 0) continue;
                    // A link or a network path can show a file of the reference under a second path. It would be the only copy.
                    HashSet<string> same = new HashSet<string>(kept.Select(e => ShellInterop.FileIdentity(e.Path)));
                    foreach (Entry e in still.Where(e => !e.IsReference))
                    {
                        string id = ShellInterop.FileIdentity(e.Path);
                        if (id != null && !same.Contains(id)) result[e.Path] = kept[0].Path;
                    }
                    continue;
                }
                foreach (Entry e in still.Skip(1)) result[e.Path] = still[0].Path;
            }
            return result;
        }

        static bool Unchanged(Entry e)
        {
            Entry now = Look(e.Path);
            return now != null && now.Size == e.Size && now.Changed == e.Changed;
        }

        // Only one digit: "IMG_1234", "Urlaub_12" and "20240715_103000" are names, not copies.
        static readonly Regex CopyNumber = new Regex("_[1-9]$");

        static bool IsNumbered(string path) { return CopyNumber.IsMatch(System.IO.Path.GetFileNameWithoutExtension(path)); }

        /// <summary>The first one stays: names without a copy number before numbered ones, whatever their age, then the oldest.</summary>
        static int BestFirst(Entry a, Entry b)
        {
            int c = IsNumbered(a.Path).CompareTo(IsNumbered(b.Path));
            return c != 0 ? c : OldestFirst(a, b);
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
