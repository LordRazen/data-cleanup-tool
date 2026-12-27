using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

namespace PhotoSorter.Core
{
    /// <summary>
    /// Finds out from the log where files in __ToDelete came from. Goes back in time from the present path, through renamed files and moved
    /// folders, until the file was outside. Files the program did not bring there itself have no known origin.
    /// </summary>
    public class DeletedFiles
    {
        class Entry { public string Kind, From, To; }

        readonly List<Entry> entries = new List<Entry>();
        /// <summary>Entries about folders, and for each file the entries that name it. Both in the order of the log.</summary>
        readonly List<int> folders = new List<int>();
        readonly Dictionary<string, List<int>> files = new Dictionary<string, List<int>>(StringComparer.OrdinalIgnoreCase);

        public DeletedFiles()
        {
            string dir = Path.Combine(Settings.DataFolder, "Logs");
            if (!Directory.Exists(dir)) return;
            // One file per month, the names are in the order of time.
            foreach (string file in Directory.GetFiles(dir, "*.log").OrderBy(f => f, StringComparer.Ordinal))
                using (StreamReader r = new StreamReader(new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete), Encoding.UTF8))
                    for (string line = r.ReadLine(); line != null; line = r.ReadLine()) Add(line.Split('\t'));
        }

        void Add(string[] p)
        {
            if (p.Length < 4) return;
            Entry e = new Entry { Kind = p[1], From = p[2], To = p[3] };
            if (e.Kind == "FOLDER_MOVED") folders.Add(entries.Count);
            else if (e.Kind == "MOVED") { Remember(e.From); if (!FileOps.Same(e.From, e.To)) Remember(e.To); }
            else if (e.Kind == "COPIED" || e.Kind == "STRAIGHTENED") Remember(e.To);
            else if (e.Kind == "DELETED_FOREVER" || e.Kind == "COPY_REMOVED") Remember(e.From);
            else return;
            entries.Add(e);
        }

        void Remember(string path)
        {
            List<int> list;
            if (!files.TryGetValue(path, out list)) files[path] = list = new List<int>();
            list.Add(entries.Count);
        }

        static bool IsSortedOut(string path) { return path.Split('\\').Any(FolderNode.IsSortedOutName); }

        /// <summary>The path before the file was sorted out, or null if the log does not tell.</summary>
        public string OriginOf(string path)
        {
            int at = entries.Count;
            while (true)
            {
                List<int> own;
                int file = files.TryGetValue(path, out own) ? own.FindLastIndex(i => i < at) : -1;
                if (file >= 0) file = own[file];
                int folder = folders.FindLastIndex(i => i < at && (FileOps.IsInside(path, entries[i].To) || FileOps.IsInside(path, entries[i].From)));
                if (folder >= 0) folder = folders[folder];
                at = Math.Max(file, folder);
                if (at < 0) return null;
                Entry e = entries[at];
                if (at == folder && FileOps.IsInside(path, e.To)) path = e.From + path.Substring(e.To.Length);
                else if (at == file && e.Kind == "MOVED" && FileOps.Same(path, e.To)) path = e.From;
                // Something else had this path before. How the present file came here is not in the log.
                else return null;
                if (!IsSortedOut(path)) return Today(path, at);
            }
        }

        /// <summary>Follows the folder of the file if it was moved or renamed since, but not if it was deleted.</summary>
        string Today(string path, int since)
        {
            foreach (int i in folders.Where(i => i > since))
            {
                Entry e = entries[i];
                if (FileOps.IsInside(path, e.From) && !IsSortedOut(e.To)) path = e.To + path.Substring(e.From.Length);
            }
            return path;
        }
    }
}
