using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.IO;
using System.Threading;
using System.Windows;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace PhotoSorter.Core
{
    public class PhotoItem : INotifyPropertyChanged
    {
        public string FilePath { get; private set; }
        public string Name { get { return Path.GetFileName(FilePath); } }
        public MediaKind Kind { get; private set; }
        public long Size { get; private set; }
        public DateTime Modified { get; private set; }
        public DateTime? Taken { get; set; }
        /// <summary>Camera model, null if unknown. Read together with Taken.</summary>
        public string Camera { get; set; }
        public bool TakenRead { get; set; }
        public DateTime BestDate { get { return Taken ?? Modified; } }
        public bool IsVideo { get { return Kind == MediaKind.Video; } }
        public bool IsFavorite { get { return FileOps.Same(Path.GetDirectoryName(FilePath), Favorites.Folder ?? "") || Favorites.CopiesOf(this).Count > 0; } }
        public void FavoriteChanged() { Raise("IsFavorite"); }
        /// <summary>Cut, but not pasted so far.</summary>
        public bool IsCut { get { return Pasted.Waits(FilePath); } }
        public void CutChanged() { Raise("IsCut"); }
        public string Badge { get { return Path.GetExtension(FilePath).TrimStart('.').ToUpperInvariant(); } }

        BitmapSource thumb;
        internal bool Requested;
        internal int Version;

        public PhotoItem(FileInfo f)
        {
            FilePath = f.FullName;
            Kind = ImageTools.KindOf(f.Name);
            Size = f.Length;
            Modified = f.LastWriteTime;
        }

        /// <summary>Loaded on first access, which only happens for visible items (virtualized lists).</summary>
        public BitmapSource Thumb
        {
            get
            {
                if (thumb == null && !Requested) ThumbnailLoader.Request(this);
                return thumb;
            }
        }

        internal void SetThumb(BitmapSource b) { thumb = b; Raise("Thumb"); }
        internal void DropThumb() { thumb = null; Requested = false; }

        public void ReloadThumb()
        {
            Version++;
            if (thumb == null && !Requested) return; // not visible yet
            ThumbnailLoader.Request(this);
        }

        public event PropertyChangedEventHandler PropertyChanged;
        void Raise(string n) { PropertyChangedEventHandler h = PropertyChanged; if (h != null) h(this, new PropertyChangedEventArgs(n)); }
    }

    /// <summary>Loads thumbnails in the background, the most recently requested first.</summary>
    public static class ThumbnailLoader
    {
        const int Edge = 300;
        const int CacheSize = 700;
        static readonly LinkedList<KeyValuePair<PhotoItem, int>> photos = new LinkedList<KeyValuePair<PhotoItem, int>>();
        // One video takes about a second, and a PDF can be large. Photos must not wait for them.
        static readonly LinkedList<KeyValuePair<PhotoItem, int>> videos = new LinkedList<KeyValuePair<PhotoItem, int>>();
        static readonly Queue<PhotoItem> cached = new Queue<PhotoItem>(); // UI thread only
        static bool started;

        public static void Request(PhotoItem item)
        {
            item.Requested = true;
            LinkedList<KeyValuePair<PhotoItem, int>> stack = item.IsVideo || Documents.IsPdf(item.FilePath) ? videos : photos;
            lock (stack)
            {
                stack.AddFirst(new KeyValuePair<PhotoItem, int>(item, item.Version));
                if (!started) // called on the UI thread only
                {
                    started = true;
                    int n = Math.Max(2, Math.Min(6, Environment.ProcessorCount - 1));
                    for (int i = 0; i <= n; i++)
                    {
                        LinkedList<KeyValuePair<PhotoItem, int>> own = i == 0 ? videos : photos;
                        Thread t = new Thread(delegate() { Work(own); }) { IsBackground = true, Priority = ThreadPriority.BelowNormal };
                        t.SetApartmentState(ApartmentState.STA);
                        t.Start();
                    }
                }
                Monitor.Pulse(stack);
            }
        }

        public static void Clear()
        {
            foreach (LinkedList<KeyValuePair<PhotoItem, int>> stack in new[] { photos, videos })
                lock (stack)
                {
                    foreach (KeyValuePair<PhotoItem, int> p in stack) p.Key.Requested = false;
                    stack.Clear();
                }
        }

        static void Work(LinkedList<KeyValuePair<PhotoItem, int>> stack)
        {
            while (true)
            {
                KeyValuePair<PhotoItem, int> job;
                lock (stack)
                {
                    while (stack.Count == 0) Monitor.Wait(stack);
                    job = stack.First.Value;
                    stack.RemoveFirst();
                }
                BitmapSource b = null;
                try { b = ImageTools.Load(job.Key.FilePath, Edge); }
                catch (Exception) { } // unreadable file: the tile keeps its placeholder
                Application app = Application.Current;
                if (app == null) return;
                if (b == null) continue;
                app.Dispatcher.BeginInvoke(DispatcherPriority.Background, new Action(delegate
                {
                    if (job.Value != job.Key.Version) return;
                    job.Key.SetThumb(b);
                    cached.Enqueue(job.Key);
                    if (cached.Count > CacheSize) cached.Dequeue().DropThumb();
                }));
            }
        }
    }
}
