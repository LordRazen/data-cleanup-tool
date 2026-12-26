using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace PhotoSorter.Core
{
    /// <summary>
    /// Takes a picture out of a video with the player of Windows. Explorer has no thumbnails for many
    /// videos, e.g. from an iPhone.
    /// </summary>
    public static class VideoFrames
    {
        const int Edge = 960;
        const int CacheSize = 40;
        static readonly object gate = new object(); // held while a video is open
        static readonly object state = new object();
        static int holds;
        static Dispatcher worker;
        // Pictures before turning. The key survives moving and renaming a file.
        static readonly Dictionary<string, BitmapSource> cache = new Dictionary<string, BitmapSource>();
        static readonly Queue<string> order = new Queue<string>();

        /// <summary>Picture as it has to be displayed, or null. Never call it on the user interface thread.</summary>
        public static BitmapSource Get(string path)
        {
            BitmapSource frame = null;
            while (true)
            {
                lock (state) while (holds > 0) Monitor.Wait(state);
                lock (gate)
                {
                    lock (state) if (holds > 0) continue;
                    FileInfo f = new FileInfo(path);
                    if (!f.Exists) return null;
                    string key = f.Length + "|" + f.LastWriteTimeUtc.Ticks + "|" + f.Extension.ToLowerInvariant();
                    if (cache.TryGetValue(key, out frame)) break;
                    bool aborted;
                    frame = Grab(path, out aborted);
                    if (aborted) continue;
                    if (frame == null) return null;
                    cache[key] = frame;
                    order.Enqueue(key);
                    if (order.Count > CacheSize) cache.Remove(order.Dequeue());
                    break;
                }
            }
            int turns = ImageTools.ShownTurns(path);
            if (turns == 0) return frame;
            BitmapSource r = new CachedBitmap(new TransformedBitmap(frame, new RotateTransform(turns * 90)), BitmapCreateOptions.None, BitmapCacheOption.OnLoad);
            r.Freeze();
            return r;
        }

        /// <summary>Runs a change to files while no video is open here, otherwise the file would be locked.</summary>
        public static T Without<T>(Func<T> work)
        {
            lock (state) holds++;
            try { lock (gate) return work(); }
            finally { lock (state) { holds--; Monitor.PulseAll(state); } }
        }

        static bool Held { get { lock (state) return holds > 0; } }

        static void StartWorker()
        {
            using (ManualResetEvent up = new ManualResetEvent(false))
            {
                Thread t = new Thread(delegate()
                {
                    worker = Dispatcher.CurrentDispatcher;
                    up.Set();
                    Dispatcher.Run();
                }) { IsBackground = true, Priority = ThreadPriority.BelowNormal };
                t.SetApartmentState(ApartmentState.STA);
                t.Start();
                up.WaitOne();
            }
        }

        static BitmapSource Grab(string path, out bool aborted)
        {
            if (worker == null) StartWorker();
            BitmapSource result = null;
            bool stopped = false;
            ManualResetEvent done = new ManualResetEvent(false);
            worker.BeginInvoke(new Action(delegate
            {
                MediaPlayer m = new MediaPlayer { Volume = 0, IsMuted = true, ScrubbingEnabled = true };
                DispatcherTimer timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(60) };
                DateTime start = DateTime.UtcNow, opened = DateTime.MaxValue;
                Action finish = delegate { timer.Stop(); m.Close(); done.Set(); };
                m.MediaFailed += delegate { finish(); };
                m.MediaOpened += delegate
                {
                    if (!m.HasVideo) { finish(); return; }
                    opened = DateTime.UtcNow;
                    // The very first picture is often black.
                    double length = m.NaturalDuration.HasTimeSpan ? m.NaturalDuration.TimeSpan.TotalSeconds : 0;
                    m.Position = TimeSpan.FromSeconds(Math.Min(1, length / 3));
                };
                timer.Tick += delegate
                {
                    try
                    {
                        if (Held) { stopped = true; finish(); return; }
                        double open = (DateTime.UtcNow - opened).TotalMilliseconds;
                        if (open < 0) { if ((DateTime.UtcNow - start).TotalSeconds > 10) finish(); return; }
                        if (open < 250) return;
                        BitmapSource b = Draw(m, 32);
                        bool dark = IsDark(b);
                        if (dark && open < 2500) return;
                        if (!dark || HasPicture(b)) result = Draw(m, Edge);
                        finish();
                    }
                    catch (Exception) { finish(); } // no picture: the tile keeps its symbol
                };
                timer.Start();
                try { m.Open(new Uri(path)); m.Pause(); }
                catch (Exception) { finish(); }
            }));
            done.WaitOne();
            if (result == null && !stopped)
            {
                result = Vlc.Frame(path, Edge, IsDark, () => Held);
                if (result == null) stopped = Held;
                // VLC has already turned it, here all pictures are as they are stored.
                else
                {
                    int turns = ImageTools.ShownTurns(path);
                    if (turns != 0) { result = new CachedBitmap(new TransformedBitmap(result, new RotateTransform(-turns * 90)), BitmapCreateOptions.None, BitmapCacheOption.OnLoad); result.Freeze(); }
                }
            }
            aborted = stopped;
            return result;
        }

        static BitmapSource Draw(MediaPlayer m, int edge)
        {
            double f = Math.Min(1, edge / (double)Math.Max(m.NaturalVideoWidth, m.NaturalVideoHeight));
            int w = Math.Max(1, (int)Math.Round(m.NaturalVideoWidth * f)), h = Math.Max(1, (int)Math.Round(m.NaturalVideoHeight * f));
            DrawingVisual v = new DrawingVisual();
            using (DrawingContext d = v.RenderOpen()) d.DrawVideo(m, new Rect(0, 0, w, h));
            RenderTargetBitmap b = new RenderTargetBitmap(w, h, 96, 96, PixelFormats.Pbgra32);
            b.Render(v);
            b.Freeze();
            return b;
        }

        static byte[] Pixels(BitmapSource b)
        {
            byte[] px = new byte[b.PixelWidth * 4 * b.PixelHeight];
            b.CopyPixels(px, b.PixelWidth * 4, 0);
            return px;
        }

        static bool IsDark(BitmapSource b)
        {
            byte[] px = Pixels(b);
            for (int i = 0; i < px.Length; i++) if (i % 4 != 3 && px[i] > 24) return false;
            return true;
        }

        static bool HasPicture(BitmapSource b) { return Pixels(b)[3] > 0; }
    }
}
