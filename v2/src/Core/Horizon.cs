using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace PhotoSorter.Core
{
    /// <summary>
    /// Finds out how much a picture is tilted. An iPhone notes the direction of gravity in the file. For all others, and to
    /// be more exact, straight lines in the picture are used: horizon, walls, windows. All angles are in degrees, positive
    /// means that the displayed picture has to be turned clockwise.
    /// </summary>
    public static class Horizon
    {
        /// <summary>More than this is no accident but intended.</summary>
        public const double MaxAngle = 12;
        /// <summary>Less cannot be seen.</summary>
        public const double MinAngle = 0.2;
        const int Edge = 1000;

        public class Result
        {
            /// <summary>Null if nothing in the picture tells it.</summary>
            public double? Angle;
            public double? Sensor, Lines;
            public bool HasLines;
            /// <summary>0 to 1: how much of the lines agree.</summary>
            public double Agreement;
        }

        class Segment { public double Tilt, Length, X, Y; public bool Upright; }

        public static Result Find(string path)
        {
            return Find(ImageTools.Load(path, Edge), SensorTilt(path));
        }

        /// <summary>picture: not larger than about 1000, null if it cannot be read.</summary>
        public static Result Find(BitmapSource picture, double? sensor)
        {
            Result r = new Result { Sensor = sensor };
            if (picture != null) Measure(picture, r);
            r.Angle = r.Lines ?? (r.HasLines || sensor == null || Math.Abs(sensor.Value) > 3 ? null : sensor);
            if (r.Angle != null && Math.Abs(r.Angle.Value) > MaxAngle) r.Angle = null;
            return r;
        }

        /// <summary>From the direction of gravity, for the displayed picture. Null if unknown or if the camera looked up or down.</summary>
        static double? SensorTilt(string path)
        {
            double[] g = ExifTools.Gravity(path);
            if (g == null) return null;
            double inPlane = Math.Sqrt(g[0] * g[0] + g[1] * g[1]);
            if (inPlane < 0.4 || inPlane > 1.5) return null;
            // The four ways to hold the phone differ by quarter turns, these are already done.
            double a = Math.Atan2(g[1], g[0]) * 180 / Math.PI;
            a -= 90 * Math.Round(a / 90);
            return g[3] > 0 ? -a : a;
        }

        static void Measure(BitmapSource source, Result r)
        {
            BitmapSource gray = new FormatConvertedBitmap(source, PixelFormats.Gray8, null, 0);
            int w = gray.PixelWidth, h = gray.PixelHeight;
            byte[] px = new byte[w * h];
            gray.CopyPixels(px, w, 0);
            List<Segment> lines = FindLines(px, w, h);
            if (lines.Count == 0) return;

            // Parallel walls seen from below lean towards each other. The tilt of the picture is their lean in the middle,
            // so uprights may change evenly from left to right.
            double best = 0, bestAt = 0, second = 0;
            const double step = 0.05, sigma = 0.5;
            int n = (int)Math.Round(2 * (MaxAngle + 2) / step) + 1;
            double[] score = new double[n];
            Parallel.For(0, n, delegate(int i)
            {
                double t = -(MaxAngle + 2) + i * step, flat = 0, up = 0;
                foreach (Segment s in lines) if (!s.Upright) flat += s.Length * s.Length * Near(s.Tilt - t, sigma);
                for (double lean = -14; lean <= 14; lean += 1)
                {
                    double u = 0;
                    foreach (Segment s in lines) if (s.Upright) u += s.Length * s.Length * Near(s.Tilt - t - lean * s.X, sigma);
                    up = Math.Max(up, u * (1 - Math.Abs(lean) * 0.015));
                }
                // Walls seen from the side have sloping edges, uprights never do.
                double expected = Near(t, 6);
                score[i] = (flat * 0.7 + up) * expected;
            });
            for (int i = 0; i < n; i++) if (score[i] > best) { best = score[i]; bestAt = -(MaxAngle + 2) + i * step; }
            for (int i = 0; i < n; i++) if (Math.Abs(-(MaxAngle + 2) + i * step - bestAt) > 1.2) second = Math.Max(second, score[i]);
            r.Agreement = best <= 0 ? 0 : 1 - second / best;
            // best is about the sum of the squared lengths, measured in picture widths.
            r.HasLines = best > 0.02;
            if (best > 0.06 && r.Agreement > 0.3 + 0.02 * Math.Abs(bestAt)) { r.Lines = Math.Round(bestAt, 2); return; }
            if (r.Sensor == null) return;
            // The lines alone do not decide it. Some that agree with the sensor do. The sensor comes second because it is wrong by
            // several degrees if the phone was moving, e.g. on a boat.
            double near = 0, nearAt = 0;
            for (int i = 1; i < n - 1; i++)
            {
                double t = -(MaxAngle + 2) + i * step;
                if (Math.Abs(t - r.Sensor.Value) <= 1.5 && score[i] > near && score[i] >= score[i - 1] && score[i] >= score[i + 1]) { near = score[i]; nearAt = t; }
            }
            if (near > 0.02 && near >= best * 0.5) r.Lines = Math.Round(nearAt, 2);
        }

        static double Near(double difference, double sigma) { return Math.Exp(-difference * difference / (2 * sigma * sigma)); }

        /// <summary>
        /// Straight edges that are nearly level or upright. Neighbouring pixels whose brightness changes in the same direction form
        /// a region, a long and thin one is a line.
        /// </summary>
        static List<Segment> FindLines(byte[] px, int w, int h)
        {
            float[] angle = new float[w * h], size = new float[w * h];
            int[] smooth = Blur(px, w, h);
            Parallel.For(1, h - 1, delegate(int y)
            {
                for (int x = 1; x < w - 1; x++)
                {
                    int p = y * w + x;
                    float gx = (smooth[p - w + 1] + 2 * smooth[p + 1] + smooth[p + w + 1] - smooth[p - w - 1] - 2 * smooth[p - 1] - smooth[p + w - 1]) / 128f;
                    float gy = (smooth[p + w - 1] + 2 * smooth[p + w] + smooth[p + w + 1] - smooth[p - w - 1] - 2 * smooth[p - w] - smooth[p - w + 1]) / 128f;
                    float m = (float)Math.Sqrt(gx * gx + gy * gy);
                    if (m < 3) continue;
                    double a = Math.Atan2(gy, gx) * 180 / Math.PI;
                    // Only what is near one of the four directions can belong to such a line.
                    double off = a - 90 * Math.Round(a / 90);
                    if (Math.Abs(off) > MaxAngle + 14) continue;
                    size[p] = m;
                    angle[p] = (float)a;
                }
            });
            List<Segment> found = new List<Segment>();
            bool[] used = new bool[w * h];
            // The strongest edges first: they have the most exact direction.
            int[] seeds = Enumerable.Range(0, w * h).Where(p => size[p] >= 5).OrderByDescending(p => size[p]).ToArray();
            List<int> region = new List<int>();
            double shortest = Math.Min(w, h) * 0.045;
            foreach (int seed in seeds)
            {
                if (used[seed]) continue;
                region.Clear();
                region.Add(seed);
                used[seed] = true;
                double sx = Math.Cos(angle[seed] * Math.PI / 180), sy = Math.Sin(angle[seed] * Math.PI / 180), mean = angle[seed];
                for (int i = 0; i < region.Count; i++)
                {
                    int p = region[i], x0 = p % w, y0 = p / w;
                    for (int y = Math.Max(1, y0 - 1); y <= Math.Min(h - 2, y0 + 1); y++)
                        for (int x = Math.Max(1, x0 - 1); x <= Math.Min(w - 2, x0 + 1); x++)
                        {
                            int q = y * w + x;
                            if (used[q] || size[q] == 0) continue;
                            double d = angle[q] - mean;
                            if (d > 180) d -= 360; else if (d < -180) d += 360;
                            if (Math.Abs(d) > 15) continue;
                            used[q] = true;
                            region.Add(q);
                            sx += Math.Cos(angle[q] * Math.PI / 180);
                            sy += Math.Sin(angle[q] * Math.PI / 180);
                            mean = Math.Atan2(sy, sx) * 180 / Math.PI;
                        }
                }
                if (region.Count < shortest) continue;
                Segment s = Fit(region, size, w, h, shortest);
                if (s != null) found.Add(s);
            }
            return found;
        }

        /// <summary>Main axis of the region. Null if it is short, wide or too far from level and upright.</summary>
        static Segment Fit(List<int> region, float[] size, int w, int h, double shortest)
        {
            double sum = 0, mx = 0, my = 0, xx = 0, yy = 0, xy = 0;
            foreach (int p in region) { double m = size[p]; sum += m; mx += m * (p % w); my += m * (p / w); }
            mx /= sum; my /= sum;
            foreach (int p in region)
            {
                double m = size[p], x = p % w - mx, y = p / w - my;
                xx += m * x * x; yy += m * y * y; xy += m * x * y;
            }
            double axis = 0.5 * Math.Atan2(2 * xy, xx - yy), dx = Math.Cos(axis), dy = Math.Sin(axis), low = 0, high = 0, wide = 0;
            foreach (int p in region)
            {
                double x = p % w - mx, y = p / w - my, along = x * dx + y * dy, across = -x * dy + y * dx;
                low = Math.Min(low, along); high = Math.Max(high, along);
                wide += size[p] * across * across;
            }
            double length = high - low;
            wide = Math.Sqrt(wide / sum);
            if (length < shortest || wide > 1.2 + length * 0.006) return null;
            double a = axis * 180 / Math.PI, quarter = 90 * Math.Round(a / 90), off = a - quarter;
            if (Math.Abs(off) > MaxAngle + 10) return null;
            // The frame of the picture is no line in it, e.g. scanned pictures with a border.
            bool upright = Math.Abs(quarter) == 90;
            double at = upright ? mx / w : my / h;
            if (at < 0.012 || at > 0.988) return null;
            // The y axis points down: a line falling to the right has a positive angle and needs a turn to the left.
            return new Segment { Tilt = -off, Length = length / Math.Max(w, h), X = mx / w - 0.5, Y = my / h - 0.5, Upright = upright };
        }

        /// <summary>Weights 1 2 1 in both directions, 16 times the brightness.</summary>
        static int[] Blur(byte[] px, int w, int h)
        {
            int[] r = new int[w * h];
            Parallel.For(0, h, delegate(int y)
            {
                int up = Math.Max(0, y - 1) * w, at = y * w, down = Math.Min(h - 1, y + 1) * w;
                for (int x = 0; x < w; x++)
                {
                    int a = Math.Max(0, x - 1), b = Math.Min(w - 1, x + 1);
                    r[at + x] = px[up + a] + 2 * px[up + x] + px[up + b] + 2 * px[at + a] + 4 * px[at + x] + 2 * px[at + b] + px[down + a] + 2 * px[down + x] + px[down + b];
                }
            });
            return r;
        }

        /// <summary>How much of width and height is left after turning, with the same shape and without empty corners.</summary>
        public static double Remaining(double w, double h, double angle)
        {
            double a = Math.Abs(angle) * Math.PI / 180;
            return 1 / (Math.Cos(a) + Math.Max(w / h, h / w) * Math.Sin(a));
        }

        /// <summary>Turns the picture and cuts off the empty corners. The shape stays the same.</summary>
        public static BitmapSource Straighten(BitmapSource source, double angle)
        {
            BitmapSource src = source.Format == PixelFormats.Bgra32 ? source : new FormatConvertedBitmap(source, PixelFormats.Bgra32, null, 0);
            int w = src.PixelWidth, h = src.PixelHeight;
            byte[] px = new byte[w * h * 4];
            src.CopyPixels(px, w * 4, 0);
            double f = Remaining(w, h, angle), a = angle * Math.PI / 180, cos = Math.Cos(a), sin = Math.Sin(a);
            int nw = Math.Max(1, (int)(w * f)), nh = Math.Max(1, (int)(h * f));
            byte[] to = new byte[nw * nh * 4];
            Parallel.For(0, nh, delegate(int y)
            {
                double[] kx = new double[4], ky = new double[4];
                for (int x = 0; x < nw; x++)
                {
                    // Where this point was before the turn.
                    double ox = x - (nw - 1) / 2.0, oy = y - (nh - 1) / 2.0;
                    double sx = ox * cos + oy * sin + (w - 1) / 2.0, sy = -ox * sin + oy * cos + (h - 1) / 2.0;
                    int ix = (int)Math.Floor(sx), iy = (int)Math.Floor(sy), at = (y * nw + x) * 4;
                    Weights(sx - ix, kx); Weights(sy - iy, ky);
                    for (int c = 0; c < 4; c++)
                    {
                        double v = 0;
                        for (int j = 0; j < 4; j++)
                        {
                            int row = Math.Min(h - 1, Math.Max(0, iy - 1 + j)) * w;
                            double line = 0;
                            for (int i = 0; i < 4; i++) line += kx[i] * px[(row + Math.Min(w - 1, Math.Max(0, ix - 1 + i))) * 4 + c];
                            v += ky[j] * line;
                        }
                        to[at + c] = (byte)(v < 0 ? 0 : v > 255 ? 255 : v + 0.5);
                    }
                }
            });
            BitmapSource r = BitmapSource.Create(nw, nh, 96, 96, PixelFormats.Bgra32, null, to, nw * 4);
            r.Freeze();
            return r;
        }

        /// <summary>Cubic interpolation, keeps the picture sharp.</summary>
        static void Weights(double t, double[] k)
        {
            k[0] = t * (-0.5 + t * (1 - 0.5 * t));
            k[1] = 1 + t * t * (-2.5 + 1.5 * t);
            k[2] = t * (0.5 + t * (2 - 1.5 * t));
            k[3] = t * t * (-0.5 + 0.5 * t);
        }
    }
}
