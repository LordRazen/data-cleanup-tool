using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace PhotoSorter.Core
{
    /// <summary>
    /// Finds the JPEG pictures that cameras put into their RAW files, because Windows has no decoder for most of them.
    /// Reads the TIFF structure (ARW, NEF, CR2, DNG, PEF, SRW, ORF, RW2 ...) and RAF. Only the needed parts of the file are read.
    /// </summary>
    public class RawPreview
    {
        const int MaxFolders = 40;

        class Jpeg { public long Offset; public int Length, Width, Height; }

        readonly FileStream file;
        readonly List<Jpeg> found = new List<Jpeg>();
        readonly HashSet<long> seen = new HashSet<long>();
        bool little;
        int width, height, orientation;

        RawPreview(FileStream f)
        {
            file = f;
            byte[] h = Bytes(0, 92);
            if (h == null) return;
            if (h[0] == 'F' && h[1] == 'U' && h[2] == 'J' && h[3] == 'I')
            {
                Add(U32(h, 84), U32(h, 88));
                return;
            }
            little = h[0] == 'I' && h[1] == 'I';
            if (!little && !(h[0] == 'M' && h[1] == 'M')) return;
            for (long next = U32(h, 4); next > 0;) next = ReadFolder(next);
        }

        /// <summary>The smallest picture that is large enough, otherwise the largest. Null if there is none.</summary>
        public static byte[] Read(string path, int edge)
        {
            using (FileStream f = Open(path))
            {
                RawPreview r = new RawPreview(f);
                Jpeg best = r.found.OrderBy(j => Math.Max(j.Width, j.Height)).FirstOrDefault(j => Math.Max(j.Width, j.Height) >= edge)
                    ?? r.found.OrderByDescending(j => Math.Max(j.Width, j.Height)).FirstOrDefault();
                return best == null ? null : r.Bytes(best.Offset, best.Length);
            }
        }

        /// <summary>Size of the RAW picture itself, 0 if unknown.</summary>
        public static void ReadSize(string path, out int width, out int height)
        {
            using (FileStream f = Open(path))
            {
                RawPreview r = new RawPreview(f);
                width = r.width;
                height = r.height;
            }
        }

        /// <summary>EXIF value 1 to 8. RAF files have it only in the picture inside.</summary>
        public static int ReadOrientation(string path)
        {
            using (FileStream f = Open(path))
            {
                RawPreview r = new RawPreview(f);
                if (r.orientation >= 1 && r.orientation <= 8) return r.orientation;
                byte[] jpeg = r.found.Count == 0 ? null : r.Bytes(r.found[0].Offset, r.found[0].Length);
                return jpeg == null ? 1 : ExifTools.OrientationOf(jpeg);
            }
        }

        static FileStream Open(string path) { return new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete); }

        /// <summary>Returns the position of the next folder.</summary>
        long ReadFolder(long at)
        {
            if (seen.Count >= MaxFolders || !seen.Add(at)) return 0;
            byte[] c = Bytes(at, 2);
            int n = c == null ? 0 : U16(c, 0);
            byte[] b = n == 0 || n > 2000 ? null : Bytes(at + 2, n * 12);
            if (b == null) return 0;
            long start = 0, length = 0, strip = 0, stripLength = 0;
            int w = 0, h = 0;
            for (int p = 0; p < b.Length; p += 12)
            {
                int tag = U16(b, p), type = U16(b, p + 2);
                long count = U32(b, p + 4), value = type == 3 ? U16(b, p + 8) : U32(b, p + 8);
                switch (tag)
                {
                    case 0x100: w = (int)value; break;
                    case 0x101: h = (int)value; break;
                    case 0x112: if (orientation == 0) orientation = (int)value; break; // the first folder describes the picture itself
                    case 0x111: if (count == 1) strip = value; break;
                    case 0x117: if (count == 1) stripLength = value; break;
                    case 0x201: start = value; break;
                    case 0x202: length = value; break;
                    case 0x2E: Add(U32(b, p + 8), count); break; // Panasonic
                    case 0x14A:
                        if (count == 1) { ReadFolder(value); break; }
                        byte[] list = count > 20 ? null : Bytes(value, (int)count * 4);
                        if (list != null) for (int i = 0; i < list.Length; i += 4) ReadFolder(U32(list, i));
                        break;
                }
            }
            if ((long)w * h > (long)width * height) { width = w; height = h; }
            Add(start, length);
            Add(strip, stripLength);
            byte[] next = Bytes(at + 2 + n * 12, 4);
            return next == null ? 0 : U32(next, 0);
        }

        /// <summary>Only pictures Windows can show. The RAW data itself is often a lossless JPEG (C3), which it cannot.</summary>
        void Add(long offset, long length)
        {
            if (offset <= 0 || length < 200 || offset + length > file.Length) return;
            byte[] b = Bytes(offset, 2);
            if (b == null || b[0] != 0xFF || b[1] != 0xD8) return;
            long p = offset + 2, end = offset + length;
            for (int i = 0; i < 100 && p + 9 < end; i++)
            {
                b = Bytes(p, 9);
                if (b == null || b[0] != 0xFF) return;
                if (b[1] == 0xFF) { p++; continue; }
                if (b[1] >= 0xC0 && b[1] <= 0xC2)
                {
                    if (b[4] == 8) found.Add(new Jpeg { Offset = offset, Length = (int)length, Height = (b[5] << 8) | b[6], Width = (b[7] << 8) | b[8] });
                    return;
                }
                if (b[1] == 0xC3 || b[1] == 0xDA || b[1] == 0xD9) return;
                p += 2 + ((b[2] << 8) | b[3]);
            }
        }

        byte[] Bytes(long at, int count)
        {
            if (at < 0 || count < 0 || at + count > file.Length) return null;
            file.Position = at;
            byte[] b = new byte[count];
            int n = 0, r;
            while (n < count && (r = file.Read(b, n, count - n)) > 0) n += r;
            return n == count ? b : null;
        }

        int U16(byte[] b, int p) { return little ? b[p] | (b[p + 1] << 8) : (b[p] << 8) | b[p + 1]; }
        long U32(byte[] b, int p) { return little ? (uint)(b[p] | (b[p + 1] << 8) | (b[p + 2] << 16) | (b[p + 3] << 24)) : (uint)((b[p] << 24) | (b[p + 1] << 16) | (b[p + 2] << 8) | b[p + 3]); }
    }
}
