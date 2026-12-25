using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace PhotoSorter.Core
{
    /// <summary>Remembers for each file in Doublets which file with the same content was kept, and for each iPhone original its edited version.</summary>
    public static class Originals
    {
        static readonly object gate = new object();
        static Dictionary<string, string> known;

        static string ListPath { get { return Path.Combine(Settings.DataFolder, "doublets.txt"); } }

        /// <summary>Size and date belong to the key, so another file with the same name later is not mistaken for this one.</summary>
        static string KeyOf(string path)
        {
            FileInfo f = new FileInfo(path);
            return f.FullName.ToLowerInvariant() + "|" + f.Length + "|" + f.LastWriteTimeUtc.Ticks;
        }

        static void Load()
        {
            if (known != null) return;
            Dictionary<string, string> d = new Dictionary<string, string>();
            if (File.Exists(ListPath))
                foreach (string[] parts in File.ReadAllLines(ListPath).Select(l => l.Split('\t')).Where(p => p.Length == 2)) d[parts[0]] = parts[1];
            known = d;
        }

        public static void Add(IEnumerable<KeyValuePair<string, string>> doubletAndOriginal)
        {
            lock (gate)
            {
                Load();
                List<string> lines = new List<string>();
                foreach (KeyValuePair<string, string> p in doubletAndOriginal)
                {
                    string key = KeyOf(p.Key);
                    known[key] = p.Value;
                    lines.Add(key + "\t" + p.Value);
                }
                Directory.CreateDirectory(Settings.DataFolder);
                File.AppendAllLines(ListPath, lines);
            }
        }

        /// <summary>The remembered file, even if it does not exist any longer. Null if there is none.</summary>
        public static string Known(string path)
        {
            try
            {
                string kept;
                lock (gate)
                {
                    Load();
                    return known.TryGetValue(KeyOf(path), out kept) ? kept : null;
                }
            }
            catch (IOException) { return null; }
            catch (UnauthorizedAccessException) { return null; }
        }

        /// <summary>The kept file. If it was moved or renamed since, it is looked for by its content below root. Null if there is none.</summary>
        public static string Find(string doublet, string root, Func<bool> stop)
        {
            try
            {
                string path = Known(doublet);
                if (path != null && File.Exists(path)) return path;
                return Search(doublet, new FileInfo(doublet).Length, root, stop);
            }
            catch (IOException) { return null; }
            catch (UnauthorizedAccessException) { return null; }
        }

        static string Search(string doublet, long size, string folder, Func<bool> stop)
        {
            string copy = null;
            Queue<string> folders = new Queue<string>(new[] { folder });
            while (folders.Count > 0 && !stop())
            {
                string d = folders.Dequeue(), name = Path.GetFileName(d);
                if (FolderNode.IsSortedOutName(name)) continue;
                try
                {
                    foreach (FileInfo f in new DirectoryInfo(d).EnumerateFiles().Where(f => f.Length == size))
                    {
                        if (stop()) return null;
                        if (!SameContent(doublet, f.FullName)) continue;
                        // A favourite is only a copy, the original is probably somewhere else.
                        if (!FileOps.Same(name, "_BestOf")) return f.FullName;
                        copy = f.FullName;
                    }
                }
                catch (IOException) { }
                catch (UnauthorizedAccessException) { }
                foreach (string s in FolderNode.SubFolders(d))
                    if ((File.GetAttributes(s) & FileAttributes.ReparsePoint) == 0) folders.Enqueue(s);
            }
            return copy;
        }

        static bool SameContent(string a, string b)
        {
            const FileShare share = FileShare.ReadWrite | FileShare.Delete;
            using (BufferedStream x = new BufferedStream(new FileStream(a, FileMode.Open, FileAccess.Read, share), 1 << 18))
            using (BufferedStream y = new BufferedStream(new FileStream(b, FileMode.Open, FileAccess.Read, share), 1 << 18))
            {
                int v;
                while ((v = x.ReadByte()) == y.ReadByte()) if (v < 0) return true;
                return false;
            }
        }
    }
}
