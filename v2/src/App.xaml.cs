using System.Windows;
using System.Windows.Threading;

namespace PhotoSorter
{
    public partial class App : Application
    {
        protected override void OnStartup(StartupEventArgs e)
        {
            base.OnStartup(e);
            DispatcherUnhandledException += OnError;
            MainWindow w = new MainWindow(e.Args.Length > 0 ? e.Args[0] : null);
            MainWindow = w;
            w.Show();
        }

        void OnError(object sender, DispatcherUnhandledExceptionEventArgs e)
        {
            MessageBox.Show("Unerwarteter Fehler:\n\n" + e.Exception.Message + "\n\n" + e.Exception.StackTrace, "Foto-Sortierer", MessageBoxButton.OK, MessageBoxImage.Error);
            e.Handled = true;
        }
    }
}
