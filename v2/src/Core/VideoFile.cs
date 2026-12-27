using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace PhotoSorter.Core
{
    /// <summary>
    /// Rotation of MP4 and MOV files. It is stored as a matrix in the header of the video track (tkhd). Also capture time and format. Only reads.
    /// </summary>
    public static class VideoFile
    {
        class Track { public int Width, Height, Turns; }

        static bool HasHeader(string path)
        {
            switch (Path.GetExtension(path).ToLowerInvariant())
            {
                case ".mp4": case ".mov": case ".m4v": case ".3gp": case ".3g2": return true;
                default: return false;
            }
        }

        /// <summary>Clockwise quarter turns a player has to apply, and the size before turning. False if unknown.</summary>
        public static bool Read(string path, out int turns, out int width, out int height)
        {
            turns = width = height = 0;
            if (!HasHeader(path)) return false;
            try
            {
                using (FileStream fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                    foreach (Track t in Tracks(fs))
                    {
                        turns = Math.Max(0, t.Turns); width = t.Width; height = t.Height;
                        return true;
                    }
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
            return false;
        }

        /// <summary>
        /// When an iPhone recorded the video. An edited version keeps this time, its other times say when it was edited.
        /// Null if the file does not say it.
        /// </summary>
        public static DateTime? Taken(string path)
        {
            if (!HasHeader(path)) return null;
            try
            {
                using (FileStream fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                    foreach (Box moov in Boxes(fs, 0, fs.Length, "moov"))
                        foreach (Box meta in Boxes(fs, moov.Start, moov.End, "meta"))
                        {
                            string text = Encoding.ASCII.GetString(Bytes(fs, meta.Start, (int)Math.Min(meta.End - meta.Start, 1 << 20)));
                            Match m = Regex.Match(text, @"\d{4}-\d\d-\d\dT\d\d:\d\d:\d\d(?=[+-]\d{4}|Z)");
                            DateTime time;
                            if (m.Success && DateTime.TryParse(m.Value, CultureInfo.InvariantCulture, DateTimeStyles.None, out time)) return time;
                        }
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
            return null;
        }

        static readonly Regex TimeInName = new Regex(@"(?<!\d)((?:19|20)\d{6})[_-](\d{6})(?!\d)");

        /// <summary>
        /// Local time of the recording: the note of an iPhone, otherwise the time in the name (VID_20240715_183000.mp4), otherwise the time in
        /// the header. That one is in UTC, a camera that writes its own time there is off by some hours. Null if there is none.
        /// </summary>
        public static DateTime? Recorded(string path)
        {
            DateTime? noted = Taken(path);
            if (noted != null) return noted;
            Match m = TimeInName.Match(Path.GetFileNameWithoutExtension(path));
            DateTime time;
            if (m.Success && DateTime.TryParseExact(m.Groups[1].Value + m.Groups[2].Value, "yyyyMMddHHmmss", CultureInfo.InvariantCulture, DateTimeStyles.None, out time)) return time;
            if (!HasHeader(path)) return null;
            try
            {
                using (FileStream fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                    foreach (Box moov in Boxes(fs, 0, fs.Length, "moov"))
                        foreach (Box mvhd in Boxes(fs, moov.Start, moov.End, "mvhd"))
                        {
                            byte[] b = Bytes(fs, mvhd.Start, 12);
                            long seconds = b[0] == 1 ? ((long)Int(b, 4) << 32) | (uint)Int(b, 8) : (uint)Int(b, 4);
                            // Counted from 1904. Many programs leave it at 0 or write nonsense.
                            if (seconds < 0 || seconds > uint.MaxValue) return null;
                            time = new DateTime(1904, 1, 1, 0, 0, 0, DateTimeKind.Utc).AddSeconds(seconds);
                            return time.Year < 1990 || time > DateTime.UtcNow.AddDays(1) ? (DateTime?)null : time.ToLocalTime();
                        }
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
            return null;
        }

        /// <summary>HEVC (H.265). Windows needs an extension from the Microsoft Store for it.</summary>
        public static bool IsHevc(string path)
        {
            if (!HasHeader(path)) return false;
            try
            {
                using (FileStream fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                {
                    List<Box> level = new List<Box> { new Box { Start = 0, End = fs.Length } };
                    foreach (string type in new[] { "moov", "trak", "mdia", "minf", "stbl", "stsd" })
                        level = level.SelectMany(b => Boxes(fs, b.Start, b.End, type)).ToList();
                    // Version, number of entries, size of the first entry, then its format.
                    return level.Where(b => b.End - b.Start >= 16).Select(b => Encoding.ASCII.GetString(Bytes(fs, b.Start + 12, 4)))
                        .Any(f => f == "hvc1" || f == "hev1" || f == "dvh1" || f == "dvhe");
                }
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
            return false;
        }

        static List<Track> Tracks(FileStream fs)
        {
            List<Track> found = new List<Track>();
            foreach (Box moov in Boxes(fs, 0, fs.Length, "moov"))
                foreach (Box trak in Boxes(fs, moov.Start, moov.End, "trak"))
                {
                    bool video = false;
                    foreach (Box mdia in Boxes(fs, trak.Start, trak.End, "mdia"))
                        foreach (Box hdlr in Boxes(fs, mdia.Start, mdia.End, "hdlr"))
                            video = Encoding.ASCII.GetString(Bytes(fs, hdlr.Start + 8, 4)) == "vide";
                    if (!video) continue;
                    foreach (Box tkhd in Boxes(fs, trak.Start, trak.End, "tkhd"))
                    {
                        long at = tkhd.Start + (Bytes(fs, tkhd.Start, 1)[0] == 1 ? 52 : 40);
                        if (at + 44 > tkhd.End) continue;
                        byte[] b = Bytes(fs, at, 44);
                        found.Add(new Track { Width = Int(b, 36) >> 16, Height = Int(b, 40) >> 16, Turns = TurnsOf(Int(b, 0), Int(b, 4), Int(b, 12), Int(b, 16)) });
                    }
                }
            return found;
        }

        /// <summary>-1: mirrored or skewed.</summary>
        static int TurnsOf(int a, int b, int c, int d)
        {
            if (b == 0 && c == 0) return a > 0 && d > 0 ? 0 : a < 0 && d < 0 ? 2 : -1;
            if (a == 0 && d == 0) return b > 0 && c < 0 ? 1 : b < 0 && c > 0 ? 3 : -1;
            return -1;
        }

        struct Box { public long Start, End; }

        /// <summary>Contents of all boxes of one type directly inside a range.</summary>
        static List<Box> Boxes(FileStream fs, long from, long to, string type)
        {
            List<Box> found = new List<Box>();
            while (from + 8 <= to)
            {
                byte[] b = Bytes(fs, from, 8);
                long size = (uint)Int(b, 0), head = 8;
                if (size == 1)
                {
                    if (from + 16 > to) break;
                    byte[] big = Bytes(fs, from + 8, 8);
                    size = ((long)Int(big, 0) << 32) | (uint)Int(big, 4);
                    head = 16;
                }
                else if (size == 0) size = to - from;
                if (size < head || size > to - from) break; // damaged or cut off
                if (Encoding.ASCII.GetString(b, 4, 4) == type) found.Add(new Box { Start = from + head, End = from + size });
                from += size;
            }
            return found;
        }

        static byte[] Bytes(FileStream fs, long at, int count)
        {
            byte[] b = new byte[count];
            fs.Position = at;
            int n = 0, r;
            while (n < count && (r = fs.Read(b, n, count - n)) > 0) n += r;
            if (n < count) throw new EndOfStreamException();
            return b;
        }

        static int Int(byte[] b, int p) { return (b[p] << 24) | (b[p + 1] << 16) | (b[p + 2] << 8) | b[p + 3]; }
    }
}
