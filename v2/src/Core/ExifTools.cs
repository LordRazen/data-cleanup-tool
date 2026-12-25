using System;
using System.Globalization;
using System.IO;
using System.Text;

namespace PhotoSorter.Core
{
    /// <summary>
    /// Minimal EXIF access for JPEG and TIFF. Rotation only changes the orientation tag,
    /// so the image data itself is never recompressed.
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
            try
            {
                byte[] head = ReadHead(path);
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
            catch (UnauthorizedAccessException) { }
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

        static bool IsJpeg(byte[] b) { return b.Length > 4 && b[0] == 0xFF && b[1] == 0xD8; }

        static bool FindTiff(byte[] b, out int start, out int length)
        {
            start = 0; length = b.Length;
            if (IsTiff(b)) return true;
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

        /// <summary>Returns a copy of the file content with a new orientation tag.</summary>
        public static byte[] SetOrientation(byte[] data, int orientation)
        {
            if (IsTiff(data)) return PatchTiff(data, orientation);
            if (!IsJpeg(data)) throw new InvalidDataException("Die Datei ist kein gültiges JPEG.");

            int seg, segLen;
            if (FindExifSegment(data, out seg, out segLen))
            {
                if (seg + 2 + segLen > data.Length) throw new InvalidDataException("Die EXIF-Daten sind beschädigt.");
                byte[] tiff = new byte[segLen - 8];
                Buffer.BlockCopy(data, seg + 10, tiff, 0, tiff.Length);
                byte[] patched = PatchTiff(tiff, orientation);
                return Splice(data, seg, 2 + segLen, BuildSegment(patched));
            }

            int insert = 2;
            if (data[2] == 0xFF && data[3] == 0xE0) insert = 4 + ((data[4] << 8) | data[5]);
            byte[] fresh = { (byte)'M', (byte)'M', 0, 42, 0, 0, 0, 8, 0, 1, 0x01, 0x12, 0, 3, 0, 0, 0, 1, 0, (byte)orientation, 0, 0, 0, 0, 0, 0 };
            return Splice(data, insert, 0, BuildSegment(fresh));
        }

        static byte[] BuildSegment(byte[] tiff)
        {
            int len = tiff.Length + 8;
            if (len > 65535) throw new InvalidDataException("Der EXIF-Block ist voll, das Bild lässt sich nicht verlustfrei drehen.");
            byte[] s = new byte[len + 2];
            s[0] = 0xFF; s[1] = 0xE1; s[2] = (byte)(len >> 8); s[3] = (byte)len;
            s[4] = (byte)'E'; s[5] = (byte)'x'; s[6] = (byte)'i'; s[7] = (byte)'f';
            Buffer.BlockCopy(tiff, 0, s, 10, tiff.Length);
            return s;
        }

        static byte[] Splice(byte[] data, int at, int remove, byte[] insert)
        {
            byte[] r = new byte[data.Length - remove + insert.Length];
            Buffer.BlockCopy(data, 0, r, 0, at);
            Buffer.BlockCopy(insert, 0, r, at, insert.Length);
            Buffer.BlockCopy(data, at + remove, r, at + insert.Length, data.Length - at - remove);
            return r;
        }

        static byte[] PatchTiff(byte[] tiff, int orientation)
        {
            Tiff t = new Tiff(tiff, 0, tiff.Length);
            if (!t.Valid) throw new InvalidDataException("Die EXIF-Daten sind beschädigt.");
            int ifd = t.FirstIfd;
            int entry = t.FindEntry(ifd, TagOrientation);
            if (entry >= 0)
            {
                byte[] copy = (byte[])tiff.Clone();
                Tiff c = new Tiff(copy, 0, copy.Length);
                c.PutU16(entry + 2, 3);
                c.PutI32(entry + 4, 1);
                c.PutI32(entry + 8, 0);
                c.PutU16(entry + 8, orientation);
                return copy;
            }

            // No tag yet: write an extended copy of the first directory at the end. All other
            // offsets (sub directories, maker notes, thumbnail) stay valid.
            int count = t.U16(ifd);
            int newIfd = (tiff.Length + 1) & ~1;
            byte[] r = new byte[newIfd + 2 + (count + 1) * 12 + 4];
            Buffer.BlockCopy(tiff, 0, r, 0, tiff.Length);
            Tiff n = new Tiff(r, 0, r.Length);
            n.PutI32(4, newIfd);
            n.PutU16(newIfd, count + 1);
            int dst = newIfd + 2;
            bool placed = false;
            for (int i = 0; i <= count; i++)
            {
                int src = ifd + 2 + i * 12;
                if (!placed && (i == count || t.U16(src) > TagOrientation))
                {
                    n.PutU16(dst, TagOrientation);
                    n.PutU16(dst + 2, 3);
                    n.PutI32(dst + 4, 1);
                    n.PutU16(dst + 8, orientation);
                    dst += 12;
                    placed = true;
                }
                if (i == count) break;
                Buffer.BlockCopy(tiff, src, r, dst, 12);
                dst += 12;
            }
            Buffer.BlockCopy(tiff, ifd + 2 + count * 12, r, dst, 4);
            return r;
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

            public void PutU16(int p, int v)
            {
                Check(p, 2);
                int q = start + p;
                b[q + (big ? 0 : 1)] = (byte)(v >> 8);
                b[q + (big ? 1 : 0)] = (byte)v;
            }

            public void PutI32(int p, int v)
            {
                PutU16(p + (big ? 0 : 2), (v >> 16) & 0xFFFF);
                PutU16(p + (big ? 2 : 0), v & 0xFFFF);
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
