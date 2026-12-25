using System.Windows;
using System.Windows.Threading;
using PhotoSorter.Core;

namespace PhotoSorter
{
    public partial class App : Application
    {
        protected override void OnStartup(StartupEventArgs e)
        {
            base.OnStartup(e);
            // build.cmd starts the new exe once, see there.
            if (e.Args.Length > 0 && e.Args[0] == "--check") { Shutdown(); return; }
            DispatcherUnhandledException += OnError;
            if (!IsFirst(e.Args.Length > 0 ? e.Args[0] : null)) { Shutdown(); return; }
            MainWindow w = new MainWindow(e.Args.Length > 0 ? e.Args[0] : null);
            MainWindow = w;
            w.ContentRendered += delegate { ShellInterop.BringToFront(w); };
            w.Show();
        }

        System.Threading.Mutex running;

        /// <summary>
        /// Two windows would overwrite each other's settings. A second start brings the open window to the
        /// front instead. A folder given on the command line is passed on in a small file.
        /// </summary>
        bool IsFirst(string path)
        {
            string id = "PhotoSorter-" + System.IO.Path.GetFullPath(Settings.DataFolder).ToLowerInvariant().Replace('\\', '/');
            string request = System.IO.Path.Combine(Settings.DataFolder, "open.txt");
            bool first;
            running = new System.Threading.Mutex(true, "Local\\" + id, out first);
            System.Threading.EventWaitHandle show = new System.Threading.EventWaitHandle(false, System.Threading.EventResetMode.AutoReset, "Local\\" + id + "-show");
            System.Threading.EventWaitHandle seen = new System.Threading.EventWaitHandle(false, System.Threading.EventResetMode.AutoReset, "Local\\" + id + "-seen");
            if (!first)
            {
                if (path != null) System.IO.File.WriteAllText(request, System.IO.Path.GetFullPath(path));
                show.Set();
                if (seen.WaitOne(3000)) return false;
                // No answer: the other window is just closing. Take its place.
                try { if (!running.WaitOne(5000)) return false; }
                catch (System.Threading.AbandonedMutexException) { }
                if (path == null) show.Reset();
            }
            if (System.IO.File.Exists(request)) System.IO.File.Delete(request);
            System.Threading.ThreadPool.RegisterWaitForSingleObject(show, delegate
            {
                Dispatcher.BeginInvoke(new System.Action(delegate
                {
                    MainWindow w = MainWindow as MainWindow;
                    if (w == null) return;
                    seen.Set();
                    if (w.WindowState == WindowState.Minimized) SystemCommands.RestoreWindow(w);
                    ShellInterop.BringToFront(w);
                    if (!System.IO.File.Exists(request)) return;
                    string folder = System.IO.File.ReadAllText(request);
                    System.IO.File.Delete(request);
                    if (System.IO.Directory.Exists(folder)) w.OpenRoot(folder);
                }));
            }, null, -1, false);
            return true;
        }

        void OnError(object sender, DispatcherUnhandledExceptionEventArgs e)
        {
            MessageBox.Show("Unerwarteter Fehler:\n\n" + e.Exception.Message + "\n\n" + e.Exception.StackTrace, "Foto-Sortierer", MessageBoxButton.OK, MessageBoxImage.Error);
            e.Handled = true;
        }
    }
}
