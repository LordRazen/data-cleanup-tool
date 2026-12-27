using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;

namespace PhotoSorter.Core
{
    /// <summary>
    /// Minimal EXIF access for JPEG, TIFF, HEIC and RAW files (those built like a TIFF, RAF and CR3). Only ShiftTaken changes a file, and there only the digits of the capture time.
    /// </summary>
    public static class ExifTools
    {
        const int HeadSize = 256 * 1024;
        const int TagModel = 0x0110;
        const int TagOrientation = 0x0112;
        const int TagExifIfd = 0x8769;
        const int TagGpsIfd = 0x8825;
        const int TagInterop = 0xA005;
        const int TagWidth = 0xA002;
        const int TagHeight = 0xA003;
        const int TagDateTime = 0x0132;
        const int TagDateTimeOriginal = 0x9003;
        const int TagDateTimeDigitized = 0x9004;
        const int TagMakerNote = 0x927C;
        const int TagLensModel = 0xA434;
        const int TagAppleGravity = 8;

        static readonly int[] ClockwiseMap = { 0, 6, 7, 8, 5, 2, 3, 4, 1 };

        /// <summary>Orientation value after turning the displayed image clockwise.</summary>
        public static int Turn(int orientation, int quarterTurns)
        {
            if (orientation < 1 || orientation > 8) orientation = 1;
            int n = ((quarterTurns % 4) + 4) % 4;
            for (int i = 0; i < n; i++) orientation = ClockwiseMap[orientation];
            return orientation;
        }

        public static void Read(string path, out int orientation, out DateTime? taken)
        {
            string camera;
            Read(path, out orientation, out taken, out camera);
        }

        public static void Read(string path, out int orientation, out DateTime? taken, out string camera)
        {
            orientation = 1;
            taken = null;
            camera = null;
            byte[] head;
            try { head = ReadHead(path); }
            catch (IOException) { return; }
            catch (UnauthorizedAccessException) { return; }
            Read(head, out orientation, out taken, out camera);
        }

        /// <summary>
        /// Direction of gravity an iPhone notes in its own part of the EXIF data: x to the right, y up, z towards the user, as seen
        /// on the screen, in units of g. A fourth value of 1 means the front camera, which looks the other way. Null for other cameras.
        /// </summary>
        public static double[] Gravity(string path)
        {
            try
            {
                byte[] head = ReadHead(path);
                int start, length;
                if (!FindTiff(head, out start, out length)) return null;
                Tiff t = new Tiff(head, start, Math.Min(head.Length, start + length));
                if (!t.Valid) return null;
                int sub = t.FindEntry(t.FirstIfd, TagExifIfd);
                if (sub < 0) return null;
                int exif = t.I32(sub + 8), note = t.FindEntry(exif, TagMakerNote);
                if (note < 0) return null;
                int at = start + t.I32(note + 8), size = t.I32(note + 4);
                if (at < 0 || size < 20 || at + size > head.Length || Encoding.ASCII.GetString(head, at, 9) != "Apple iOS") return null;
                // A small TIFF of its own without header: byte order at 12, first folder at 14, all positions count from its start.
                Tiff apple = new Tiff(head, at, at + size, head[at + 12] == 'M');
                int e = apple.FindEntry(14, TagAppleGravity);
                if (e < 0 || apple.I32(e + 4) != 3) return null;
                double[] g = new double[4];
                for (int i = 0; i < 3; i++)
                {
                    int p = apple.I32(e + 8) + i * 8, below = apple.I32(p + 4);
                    if (below == 0) return null;
                    g[i] = apple.I32(p) / (double)below;
                }
                int lens = t.FindEntry(exif, TagLensModel);
                if (lens >= 0)
                {
                    int n = t.I32(lens + 4), l = start + t.I32(lens + 8);
                    if (n > 4 && n < 200 && l >= 0 && l + n <= head.Length && Encoding.ASCII.GetString(head, l, n).IndexOf("front", StringComparison.OrdinalIgnoreCase) >= 0) g[3] = 1;
                }
                return g;
            }
            catch (IOException) { return null; }
            catch (UnauthorizedAccessException) { return null; }
            catch (ArgumentException) { return null; }
            catch (IndexOutOfRangeException) { return null; }
        }

        public static int OrientationOf(byte[] jpeg)
        {
            int orientation;
            DateTime? taken;
            string camera;
            Read(jpeg, out orientation, out taken, out camera);
            return orientation;
        }

        static void Read(byte[] head, out int orientation, out DateTime? taken, out string camera)
        {
            orientation = 1;
            taken = null;
            camera = null;
            try
            {
                int start, length;
                if (!FindTiff(head, out start, out length)) return;
                Tiff t = new Tiff(head, start, Math.Min(head.Length, start + length));
                if (!t.Valid) return;
                int ifd = t.FirstIfd;
                int e = t.FindEntry(ifd, TagOrientation);
                if (e >= 0)
                {
                    int o = t.U16(e + 8);
                    if (o >= 1 && o <= 8) orientation = o;
                }
                int m = t.FindEntry(ifd, TagModel);
                if (m >= 0)
                {
                    int n = t.I32(m + 4), at = n <= 4 ? m + 8 : t.I32(m + 8);
                    // A damaged entry must not hide the date.
                    if (n > 0 && n < 256 && at >= 0 && start + at + n <= head.Length)
                        camera = Encoding.UTF8.GetString(head, start + at, n).Split('\0')[0].Trim();
                    if (camera == "") camera = null;
                }
                Tiff x;
                int from, exif;
                if (!FindExif(head, start, t, out x, out from, out exif)) return;
                int d = x.FindEntry(exif, TagDateTimeOriginal);
                if (d < 0) return;
                string s = Encoding.ASCII.GetString(head, from + x.I32(d + 8), 19);
                DateTime dt;
                if (DateTime.TryParseExact(s, "yyyy:MM:dd HH:mm:ss", CultureInfo.InvariantCulture, DateTimeStyles.None, out dt))
                    taken = dt;
            }
            catch (IOException) { }
            catch (ArgumentException) { }
            catch (IndexOutOfRangeException) { }
        }

        /// <summary>
        /// The EXIF block of a JPEG or HEIC for a new picture made from it with the given size: upright, without the small preview and
        /// without the direction of gravity, both would be wrong. Null if there is none or if it is damaged.
        /// </summary>
        public static byte[] BlockFor(byte[] head, int width, int height)
        {
            try
            {
                int start, length;
                if (IsTiff(head) || !FindTiff(head, out start, out length)) return null;
                byte[] b = new byte[Math.Min(head.Length - start, length)];
                Array.Copy(head, start, b, 0, b.Length);
                Tiff t = new Tiff(b, 0, b.Length);
                if (!t.Valid) return null;
                int ifd = t.FirstIfd, end = t.EndOf(ifd), e = t.FindEntry(ifd, TagOrientation);
                if (e >= 0) t.Write(e + 8, 1, 2);
                // The next folder holds the small preview.
                t.Write(ifd + 2 + t.U16(ifd) * 12, 0, 4);
                int gps = t.FindEntry(ifd, TagGpsIfd), sub = t.FindEntry(ifd, TagExifIfd);
                if (gps >= 0) end = Math.Max(end, t.EndOf(t.I32(gps + 8)));
                if (sub >= 0)
                {
                    int exif = t.I32(sub + 8);
                    end = Math.Max(end, t.EndOf(exif));
                    e = t.FindEntry(exif, TagInterop);
                    if (e >= 0) end = Math.Max(end, t.EndOf(t.I32(e + 8)));
                    e = t.FindEntry(exif, TagWidth);
                    if (e >= 0) t.Write(e + 8, width, t.U16(e + 2) == 3 ? 2 : 4);
                    e = t.FindEntry(exif, TagHeight);
                    if (e >= 0) t.Write(e + 8, height, t.U16(e + 2) == 3 ? 2 : 4);
                    e = t.FindEntry(exif, TagMakerNote);
                    int at = e < 0 ? 0 : t.I32(e + 8), size = e < 0 ? 0 : t.I32(e + 4);
                    if (size > 20 && at > 0 && at + size <= b.Length && Encoding.ASCII.GetString(b, at, 9) == "Apple iOS")
                    {
                        Tiff apple = new Tiff(b, at, at + size, b[at + 12] == 'M');
                        int g = apple.FindEntry(14, TagAppleGravity);
                        if (g >= 0) apple.Write(g + 4, 0, 4);
                    }
                }
                // A segment of a JPEG cannot be longer.
                if (end > b.Length || end > 65500) return null;
                Array.Resize(ref b, end);
                return b;
            }
            catch (IOException) { return null; }
            catch (ArgumentException) { return null; }
            catch (IndexOutOfRangeException) { return null; }
        }

        /// <summary>The JPEG with this EXIF block as its first segment.</summary>
        public static byte[] WithBlock(byte[] jpeg, byte[] block)
        {
            byte[] r = new byte[jpeg.Length + block.Length + 10];
            int n = block.Length + 8;
            new byte[] { 0xFF, 0xD8, 0xFF, 0xE1, (byte)(n >> 8), (byte)n, (byte)'E', (byte)'x', (byte)'i', (byte)'f', 0, 0 }.CopyTo(r, 0);
            block.CopyTo(r, 12);
            Array.Copy(jpeg, 2, r, 12 + block.Length, jpeg.Length - 2);
            return r;
        }

        const string TimeFormat = "yyyy:MM:dd HH:mm:ss";

        public static bool CanShift(DateTime taken, int minutes)
        {
            double days = (taken - DateTime.MinValue).TotalDays + minutes / 1440.0;
            return days > 366 && days < (DateTime.MaxValue - DateTime.MinValue).TotalDays - 366;
        }

        /// <summary>
        /// Moves the capture time in the file by this many minutes, together with the two other times the camera wrote at the same moment.
        /// Overwrites only their digits, so the size and everything else stay the same. The date of the file stays as well: it links
        /// favourites and turned pictures to their file.
        /// </summary>
        public static void ShiftTaken(string path, int minutes)
        {
            long offset;
            byte[] head = ReadHead(path, out offset);
            // Position in head, and the new digits.
            Dictionary<int, byte[]> times = new Dictionary<int, byte[]>();
            bool found = false;
            int start, length;
            if (FindTiff(head, out start, out length))
            {
                Tiff t = new Tiff(head, start, Math.Min(head.Length, start + length));
                try
                {
                    Tiff x;
                    int from, exif;
                    if (t.Valid && FindExif(head, start, t, out x, out from, out exif))
                    {
                        found = AddTime(times, head, from, x, x.FindEntry(exif, TagDateTimeOriginal), minutes);
                        AddTime(times, head, from, x, x.FindEntry(exif, TagDateTimeDigitized), minutes);
                        AddTime(times, head, start, t, t.FindEntry(t.FirstIfd, TagDateTime), minutes);
                    }
                }
                catch (IOException) { }
            }
            if (!found) throw new IOException("Die Aufnahmezeit lässt sich in dieser Datei nicht ändern.");

            FileInfo info = new FileInfo(path);
            DateTime modified = info.LastWriteTimeUtc;
            bool locked = info.IsReadOnly;
            if (locked) info.IsReadOnly = false;
            try
            {
                using (FileStream fs = OpenToWrite(path))
                {
                    try
                    {
                        foreach (KeyValuePair<int, byte[]> p in times) Overwrite(fs, offset + p.Key, p.Value);
                        fs.Flush(true);
                    }
                    catch (IOException)
                    {
                        // All or nothing.
                        foreach (int at in times.Keys) { byte[] old = new byte[19]; Array.Copy(head, at, old, 0, 19); Overwrite(fs, offset + at, old); }
                        throw;
                    }
                }
            }
            finally
            {
                File.SetLastWriteTimeUtc(path, modified);
                if (locked) info.IsReadOnly = true;
            }
        }

        static void Overwrite(FileStream fs, long at, byte[] bytes)
        {
            fs.Position = at;
            fs.Write(bytes, 0, bytes.Length);
        }

        /// <summary>False if the entry is missing or holds no valid time, e.g. only zeros. Then it stays as it is.</summary>
        static bool AddTime(Dictionary<int, byte[]> times, byte[] head, int start, Tiff t, int entry, int minutes)
        {
            if (entry < 0 || t.U16(entry + 2) != 2 || t.I32(entry + 4) < 19) return false;
            long at = (long)start + t.I32(entry + 8);
            DateTime time;
            if (at < start || at + 19 > head.Length || !DateTime.TryParseExact(Encoding.ASCII.GetString(head, (int)at, 19), TimeFormat, CultureInfo.InvariantCulture, DateTimeStyles.None, out time)) return false;
            if (!CanShift(time, minutes)) return false;
            times[(int)at] = Encoding.ASCII.GetBytes(time.AddMinutes(minutes).ToString(TimeFormat, CultureInfo.InvariantCulture));
            return true;
        }

        /// <summary>Waits briefly if the file is still being read, e.g. for its thumbnail.</summary>
        static FileStream OpenToWrite(string path)
        {
            for (int attempt = 0; ; attempt++)
            {
                try { return new FileStream(path, FileMode.Open, FileAccess.ReadWrite, FileShare.Read | FileShare.Delete); }
                catch (IOException ex)
                {
                    int code = ex.HResult & 0xFFFF;
                    if ((code != 32 && code != 33) || attempt >= 10) throw;
                    System.Threading.Thread.Sleep(100);
                }
            }
        }

        static byte[] ReadHead(string path)
        {
            long offset;
            return ReadHead(path, out offset);
        }

        /// <summary>offset = where these bytes start in the file. Only in a RAF of Fujifilm not 0: there the EXIF data is in the JPEG inside.</summary>
        static byte[] ReadHead(string path, out long offset)
        {
            using (FileStream fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
            {
                offset = 0;
                byte[] b = ReadPart(fs);
                if (b.Length < 92 || Encoding.ASCII.GetString(b, 0, 8) != "FUJIFILM") return b;
                long jpeg = ((long)b[84] << 24) | (long)(b[85] << 16) | (long)(b[86] << 8) | b[87];
                if (jpeg < 92 || jpeg >= fs.Length) return b;
                offset = fs.Position = jpeg;
                return ReadPart(fs);
            }
        }

        static byte[] ReadPart(FileStream fs)
        {
            byte[] b = new byte[(int)Math.Min(HeadSize, fs.Length - fs.Position)];
            int n = 0, r;
            while (n < b.Length && (r = fs.Read(b, n, b.Length - n)) > 0) n += r;
            return b;
        }

        /// <summary>The folder with the capture time. CR3 of Canon keeps it in a second block with its own header, all others below the first folder.</summary>
        static bool FindExif(byte[] head, int start, Tiff t, out Tiff exif, out int from, out int ifd)
        {
            exif = t;
            from = start;
            ifd = 0;
            if (IsCr3(head))
            {
                if (!FindBlock(head, 2, out from)) return false;
                exif = new Tiff(head, from, head.Length);
                if (!exif.Valid) return false;
                ifd = exif.FirstIfd;
                return true;
            }
            int sub = t.FindEntry(t.FirstIfd, TagExifIfd);
            if (sub < 0) return false;
            ifd = t.I32(sub + 8);
            return true;
        }

        static bool IsCr3(byte[] b) { return IsHeif(b) && b[8] == 'c' && b[9] == 'r' && b[10] == 'x'; }

        /// <summary>Block CMT1 or CMT2 of a CR3.</summary>
        static bool FindBlock(byte[] b, int number, out int start)
        {
            for (start = 16; start + 18 < b.Length; start++)
                if (b[start - 4] == 'C' && b[start - 3] == 'M' && b[start - 2] == 'T' && b[start - 1] == '0' + number && (b[start] == 'I' || b[start] == 'M') && b[start + 1] == b[start]) return true;
            return false;
        }

        /// <summary>42, or the number Olympus (RO, RS) and Panasonic (U) use in their RAW files. Otherwise these are built the same way.</summary>
        static bool IsMagic(int n) { return n == 42 || n == 0x4F52 || n == 0x5352 || n == 0x55; }

        static bool IsTiff(byte[] b)
        {
            return b.Length > 8 && ((b[0] == 'I' && b[1] == 'I' && IsMagic(b[2] | b[3] << 8)) || (b[0] == 'M' && b[1] == 'M' && IsMagic(b[2] << 8 | b[3])));
        }

        static bool IsHeif(byte[] b) { return b.Length > 32 && b[4] == 'f' && b[5] == 't' && b[6] == 'y' && b[7] == 'p'; }

        static bool IsJpeg(byte[] b) { return b.Length > 4 && b[0] == 0xFF && b[1] == 0xD8; }

        static bool FindTiff(byte[] b, out int start, out int length)
        {
            start = 0; length = b.Length;
            if (IsTiff(b)) return true;
            if (IsCr3(b))
            {
                if (!FindBlock(b, 1, out start)) return false;
                length = b.Length - start;
                return true;
            }
            if (IsHeif(b))
            {
                // The block starts with "Exif\0\0", followed by TIFF data. Cameras store it before the picture.
                for (int i = 12; i + 14 < b.Length; i++)
                {
                    if (b[i] != 'E' || b[i + 1] != 'x' || b[i + 2] != 'i' || b[i + 3] != 'f' || b[i + 4] != 0 || b[i + 5] != 0) continue;
                    int at = i + 6;
                    if ((b[at] == 'I' && b[at + 1] == 'I' && b[at + 2] == 42 && b[at + 3] == 0) || (b[at] == 'M' && b[at + 1] == 'M' && b[at + 2] == 0 && b[at + 3] == 42))
                    {
                        start = at;
                        length = b.Length - at;
                        return true;
                    }
                }
                return false;
            }
            if (!IsJpeg(b)) return false;
            int seg, segLen;
            if (!FindExifSegment(b, out seg, out segLen)) return false;
            start = seg + 10;
            length = segLen - 8;
            return true;
        }

        /// <summary>seg = position of the FF E1 marker, segLen = length field of the segment.</summary>
        static bool FindExifSegment(byte[] b, out int seg, out int segLen)
        {
            seg = 0; segLen = 0;
            int p = 2;
            while (p + 4 <= b.Length && b[p] == 0xFF)
            {
                int marker = b[p + 1];
                if (marker == 0xFF) { p++; continue; }
                if (marker == 0xDA || marker == 0xD9) return false;
                int len = (b[p + 2] << 8) | b[p + 3];
                if (len < 2) return false;
                if (marker == 0xE1 && len >= 16 && p + 10 <= b.Length &&
                    b[p + 4] == 'E' && b[p + 5] == 'x' && b[p + 6] == 'i' && b[p + 7] == 'f' && b[p + 8] == 0)
                {
                    seg = p; segLen = len;
                    return true;
                }
                p += 2 + len;
            }
            return false;
        }

        class Tiff
        {
            readonly byte[] b; readonly int start; readonly int end; readonly bool big;
            public readonly bool Valid;

            public Tiff(byte[] data, int start, int end)
            {
                b = data; this.start = start; this.end = end;
                if (end - start < 14) return;
                big = b[start] == 'M';
                Valid = (b[start] == 'M' || b[start] == 'I') && IsMagic(U16(2));
            }

            /// <summary>Part without the usual header.</summary>
            public Tiff(byte[] data, int start, int end, bool big)
            {
                b = data; this.start = start; this.end = end; this.big = big;
                Valid = true;
            }

            public int FirstIfd { get { return I32(4); } }

            void Check(int p, int n)
            {
                if (p < 0 || p > end - start - n) throw new InvalidDataException("Die EXIF-Daten sind beschädigt.");
            }

            public int U16(int p)
            {
                Check(p, 2);
                int q = start + p;
                return big ? (b[q] << 8) | b[q + 1] : (b[q + 1] << 8) | b[q];
            }

            public int I32(int p)
            {
                return big ? (U16(p) << 16) | U16(p + 2) : (U16(p + 2) << 16) | U16(p);
            }

            public void Write(int p, int value, int bytes)
            {
                Check(p, bytes);
                for (int i = 0; i < bytes; i++) b[start + p + i] = (byte)(value >> 8 * (big ? bytes - 1 - i : i));
            }

            static readonly int[] SizeOfType = { 0, 1, 1, 2, 4, 8, 1, 1, 2, 4, 8, 4, 8, 4 };

            /// <summary>Where the folder and all its values end.</summary>
            public int EndOf(int ifd)
            {
                int n = U16(ifd), last = ifd + 2 + n * 12 + 4;
                for (int i = 0; i < n; i++)
                {
                    int p = ifd + 2 + i * 12, type = U16(p + 2);
                    long size = type >= SizeOfType.Length ? 0 : (long)SizeOfType[type] * I32(p + 4);
                    if (size > 4) last = (int)Math.Max(last, Math.Min(int.MaxValue, I32(p + 8) + size));
                }
                return last;
            }

            /// <summary>Position of the 12 byte entry relative to the TIFF start, or -1.</summary>
            public int FindEntry(int ifd, int tag)
            {
                int n = U16(ifd);
                for (int i = 0; i < n; i++)
                {
                    int p = ifd + 2 + i * 12;
                    Check(p, 12);
                    if (U16(p) == tag) return p;
                }
                return -1;
            }
        }
    }
}
