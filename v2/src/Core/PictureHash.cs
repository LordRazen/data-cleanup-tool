using System;
using System.Collections.Concurrent;
using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace PhotoSorter.Core
{
    /// <summary>
    /// Finds similar pictures. The hash stores for 128 places whether the picture gets brighter to the
    /// right and downwards, so it does not depend on size, compression or exposure. Similar pictures
    /// differ in few places. The average colour is compared as well.
    /// </summary>
    public class PictureHash
    {
        public const int UsualDifference = 29; // measured: same moment about 20, unrelated pictures 45 and more
        const double ColourWeight = 29 / 45.0;
        const int Side = 9;

        public string Path;
        public ulong Right, Down;
        public int R, G, B;
        /// <summary>When the camera took it, null if the file does not say. File dates do not count, copying changes them.</summary>
        public DateTime? Taken;

        // Seconds between two pictures and what that adds to their difference. In between: logarithmic.
        static readonly double[] Gaps = { 5, 60, 600, 3600, 86400 };
        static readonly double[] Effects = { -12, -6, 0, 8, 16 };

        static readonly ConcurrentDictionary<string, PictureHash> known = new ConcurrentDictionary<string, PictureHash>();

        /// <summary>Like Of, but every version of a file is only read once until the program ends.</summary>
        public static PictureHash Cached(string path)
        {
            string key;
            try { FileInfo f = new FileInfo(path); key = path + "|" + f.Length + "|" + f.LastWriteTimeUtc.Ticks; }
            catch (IOException) { return null; }
            catch (UnauthorizedAccessException) { return null; }
            return known.GetOrAdd(key, k => Of(path));
        }

        /// <summary>Null if the picture cannot be read.</summary>
        public static PictureHash Of(string path)
        {
            BitmapSource b;
            try { b = ImageTools.Load(path, 96); }
            catch (Exception) { return null; }
            if (b == null) return null;
            b = new FormatConvertedBitmap(b, PixelFormats.Bgr24, null, 0);
            int w = b.PixelWidth, h = b.PixelHeight, stride = (w * 3 + 3) / 4 * 4;
            if (w < Side || h < Side) return null;
            byte[] px = new byte[stride * h];
            b.CopyPixels(px, stride, 0);

            // Average of each cell of a 9 x 9 grid.
            double[,] light = new double[Side, Side];
            long red = 0, green = 0, blue = 0;
            for (int cy = 0; cy < Side; cy++)
                for (int cx = 0; cx < Side; cx++)
                {
                    int x0 = cx * w / Side, x1 = (cx + 1) * w / Side, y0 = cy * h / Side, y1 = (cy + 1) * h / Side;
                    double sum = 0;
                    for (int y = y0; y < y1; y++)
                        for (int x = x0; x < x1; x++)
                        {
                            int p = y * stride + x * 3;
                            blue += px[p]; green += px[p + 1]; red += px[p + 2];
                            sum += px[p] * 0.114 + px[p + 1] * 0.587 + px[p + 2] * 0.299;
                        }
                    light[cy, cx] = sum / ((x1 - x0) * (y1 - y0));
                }
            int orientation;
            DateTime? taken;
            ExifTools.Read(path, out orientation, out taken);
            PictureHash r = new PictureHash { Path = path, Taken = taken, R = (int)(red / (w * h)), G = (int)(green / (w * h)), B = (int)(blue / (w * h)) };
            for (int y = 0; y < 8; y++)
                for (int x = 0; x < 8; x++)
                {
                    ulong bit = 1UL << (y * 8 + x);
                    if (light[y, x + 1] > light[y, x]) r.Right |= bit;
                    if (light[y + 1, x] > light[y, x]) r.Down |= bit;
                }
            return r;
        }

        static int Bits(ulong v)
        {
            v -= (v >> 1) & 0x5555555555555555UL;
            v = (v & 0x3333333333333333UL) + ((v >> 2) & 0x3333333333333333UL);
            return (int)((((v + (v >> 4)) & 0x0F0F0F0F0F0F0F0FUL) * 0x0101010101010101UL) >> 56);
        }

        /// <summary>0 = same picture, about 64 = nothing in common.</summary>
        public int Distance(PictureHash o) { return Bits(Right ^ o.Right) + Bits(Down ^ o.Down); }

        /// <summary>
        /// Pictures taken right after each other are probably the same scene, pictures from another day only look alike.
        /// 0 if one of the dates is unknown.
        /// </summary>
        public double TimeEffect(PictureHash o)
        {
            if (Taken == null || o.Taken == null) return 0;
            double gap = Math.Abs((Taken.Value - o.Taken.Value).TotalSeconds);
            if (gap <= Gaps[0]) return Effects[0];
            for (int i = 1; i < Gaps.Length; i++)
                if (gap <= Gaps[i]) return Effects[i - 1] + (Effects[i] - Effects[i - 1]) * Math.Log(gap / Gaps[i - 1]) / Math.Log(Gaps[i] / Gaps[i - 1]);
            return Effects[Effects.Length - 1];
        }

        /// <summary>Distance, or more if the average colours differ clearly, corrected by the time between the pictures.</summary>
        public int Difference(PictureHash o)
        {
            int colour = Math.Max(Math.Abs(R - o.R), Math.Max(Math.Abs(G - o.G), Math.Abs(B - o.B)));
            return Math.Max(0, (int)Math.Round(Math.Max(Distance(o), colour * ColourWeight) + TimeEffect(o)));
        }
    }
}
