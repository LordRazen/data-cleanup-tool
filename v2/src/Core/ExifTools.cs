using System;
using System.Globalization;
using System.IO;
using System.Text;

namespace PhotoSorter.Core
{
    /// <summary>
    /// Minimal EXIF access for JPEG, TIFF and HEIC. Only reads, files are never changed.
    /// </summary>
    public static class ExifTools
    {
        const int HeadSize = 256 * 1024;
        const int TagModel = 0x0110;
        const int TagOrientation = 0x0112;
        const int TagExifIfd = 0x8769;
        const int TagDateTimeOriginal = 0x9003;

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
                int sub = t.FindEntry(ifd, TagExifIfd);
                if (sub < 0) return;
                int d = t.FindEntry(t.I32(sub + 8), TagDateTimeOriginal);
                if (d < 0) return;
                string s = Encoding.ASCII.GetString(head, start + t.I32(d + 8), 19);
                DateTime dt;
                if (DateTime.TryParseExact(s, "yyyy:MM:dd HH:mm:ss", CultureInfo.InvariantCulture, DateTimeStyles.None, out dt))
                    taken = dt;
            }
            catch (IOException) { }
            catch (ArgumentException) { }
            catch (IndexOutOfRangeException) { }
        }

        static byte[] ReadHead(string path)
        {
            using (FileStream fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
            {
                byte[] b = new byte[(int)Math.Min(HeadSize, fs.Length)];
                int n = 0, r;
                while (n < b.Length && (r = fs.Read(b, n, b.Length - n)) > 0) n += r;
                return b;
            }
        }

        static bool IsTiff(byte[] b)
        {
            return b.Length > 8 && ((b[0] == 'I' && b[1] == 'I' && b[2] == 42 && b[3] == 0) || (b[0] == 'M' && b[1] == 'M' && b[2] == 0 && b[3] == 42));
        }

        static bool IsHeif(byte[] b) { return b.Length > 32 && b[4] == 'f' && b[5] == 't' && b[6] == 'y' && b[7] == 'p'; }

        static bool IsJpeg(byte[] b) { return b.Length > 4 && b[0] == 0xFF && b[1] == 0xD8; }

        static bool FindTiff(byte[] b, out int start, out int length)
        {
            start = 0; length = b.Length;
            if (IsTiff(b)) return true;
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
                Valid = (b[start] == 'M' || b[start] == 'I') && U16(2) == 42;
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
