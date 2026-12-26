using System;
using System.IO;
using System.Threading;

namespace PhotoSorter.Core
{
    /// <summary>Tells when folders or files appear, vanish or get another name below a folder, whoever does it.</summary>
    public sealed class FolderWatch : IDisposable
    {
        readonly FileSystemWatcher watcher;
        readonly Action changed;
        int pending;

        /// <summary>changed is called on another thread, and not again before Again().</summary>
        public FolderWatch(string path, Action changed)
        {
            this.changed = changed;
            try
            {
                watcher = new FileSystemWatcher(path) { IncludeSubdirectories = true, NotifyFilter = NotifyFilters.DirectoryName | NotifyFilters.FileName, InternalBufferSize = 65536 };
                watcher.Created += delegate { Tell(); };
                watcher.Deleted += delegate { Tell(); };
                watcher.Renamed += delegate { Tell(); };
                // Too many changes at once, or the folder itself is gone. Reading everything again is right for both.
                watcher.Error += delegate { Tell(); Restart(); };
                watcher.EnableRaisingEvents = true;
            }
            // Some network drives cannot be watched. F5 still works there.
            catch (ArgumentException) { }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }

        void Tell() { if (Interlocked.Exchange(ref pending, 1) == 0) changed(); }

        /// <summary>From now on the next change is told again. Call it before reading the folders, so that nothing is missed.</summary>
        public void Again() { Interlocked.Exchange(ref pending, 0); }

        void Restart()
        {
            try { watcher.EnableRaisingEvents = false; watcher.EnableRaisingEvents = true; }
            catch (ArgumentException) { }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
            catch (ObjectDisposedException) { }
        }

        public void Dispose() { if (watcher != null) watcher.Dispose(); }
    }
}
