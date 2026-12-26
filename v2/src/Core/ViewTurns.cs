using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace PhotoSorter.Core
{
    /// <summary>
    /// Quarter turns the user added to the display of a picture. The picture file itself is never changed.
    /// The key (size and date) survives moving, renaming, copying and restarts.
    /// </summary>
    public static class ViewTurns
    {
        static readonly object gate = new object();
        static Dictionary<string, int> turns;

        static string ListPath { get { return Path.Combine(Settings.DataFolder, "views.txt"); } }

        static string KeyOf(string path)
        {
            FileInfo f = new FileInfo(path);
            return f.Length + "|" + f.LastWriteTimeUtc.Ticks;
        }

        static void Load()
        {
            if (turns != null) return;
            Dictionary<string, int> read = new Dictionary<string, int>();
            if (File.Exists(ListPath))
                foreach (string line in File.ReadAllLines(ListPath))
                {
                    int at = line.LastIndexOf('|'), n;
                    if (at > 0 && int.TryParse(line.Substring(at + 1).Split(';')[0], out n) && n >= 1 && n <= 3) read[line.Substring(0, at)] = n;
                }
            turns = read;
        }

        /// <summary>0 to 3, clockwise.</summary>
        public static int Get(string path)
        {
            lock (gate)
            {
                try
                {
                    Load();
                    int n;
                    return turns.Count > 0 && turns.TryGetValue(KeyOf(path), out n) ? n : 0;
                }
                catch (IOException) { return 0; }
                catch (UnauthorizedAccessException) { return 0; }
            }
        }

        public static void Add(string path, int quarterTurns)
        {
            lock (gate)
            {
                Load();
                string key = KeyOf(path);
                int n;
                turns.TryGetValue(key, out n);
                n = (((n + quarterTurns) % 4) + 4) % 4;
                if (n == 0) turns.Remove(key); else turns[key] = n;
                Directory.CreateDirectory(Settings.DataFolder);
                File.WriteAllLines(ListPath, turns.Select(t => t.Key + "|" + t.Value));
            }
        }
    }
}
