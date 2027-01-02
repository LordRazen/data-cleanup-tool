using System;
using System.Collections.Concurrent;

namespace PhotoSorter.Core
{
    /// <summary>
    /// Capture time and camera of files read before, until the program is closed. A folder opened again has the right order at once.
    /// </summary>
    public static class KnownDates
    {
        const int Most = 200000;
        static readonly ConcurrentDictionary<string, Tuple<DateTime?, string>> known = new ConcurrentDictionary<string, Tuple<DateTime?, string>>(StringComparer.OrdinalIgnoreCase);
        static volatile int round;

        /// <summary>For tests: reading a file takes this many milliseconds longer.</summary>
        public static int Delay;

        /// <summary>Changes with Forget. What was read before must not be stored after it.</summary>
        public static int Round { get { return round; } }

        static string KeyOf(PhotoItem p) { return p.FilePath + "|" + p.Size + "|" + p.Modified.Ticks; }

        /// <summary>Fills in what is known about the file.</summary>
        public static void Fill(PhotoItem p)
        {
            Tuple<DateTime?, string> t;
            if (!known.TryGetValue(KeyOf(p), out t)) return;
            p.Taken = t.Item1;
            p.Camera = t.Item2;
            p.TakenRead = true;
        }

        public static void Store(PhotoItem p, int readIn)
        {
            if (readIn != round) return;
            if (known.Count > Most) known.Clear();
            known[KeyOf(p)] = Tuple.Create(p.Taken, p.Camera);
        }

        /// <summary>Needed after the capture time in a file was changed: its size and date stay the same.</summary>
        public static void Forget() { round++; known.Clear(); }
    }
}
