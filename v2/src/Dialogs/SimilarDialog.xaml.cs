using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Threading;
using PhotoSorter.Core;

namespace PhotoSorter.Dialogs
{
    /// <summary>
    /// Pictures similar to one picture. The slider decides how similar they have to be. All are read once in the
    /// background, moving the slider only filters. The lower part offers the same as the dialog for a new folder.
    /// </summary>
    public partial class SimilarDialog : Window
    {
        readonly PhotoItem start;
        readonly List<PhotoItem> photos;
        readonly List<string> taken;
        readonly PictureHash[] hashes;
        readonly ObservableCollection<PhotoItem> shown = new ObservableCollection<PhotoItem>();
        readonly HashSet<PhotoItem> excluded = new HashSet<PhotoItem>();
        readonly DispatcherTimer timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(150) };
        volatile bool closed;
        volatile PictureHash startHash;
        int done;
        bool updating, finished;

        public string FolderName { get { return Input.Text.Trim(); } }
        /// <summary>Files to move, empty if only the folder is wanted.</summary>
        public List<PhotoItem> Chosen { get; private set; }

        public SimilarDialog(PhotoItem start, IEnumerable<PhotoItem> photos, string parent, IEnumerable<string> taken)
        {
            this.start = start;
            this.photos = photos.Where(p => p != start).ToList();
            this.taken = taken.ToList();
            hashes = new PictureHash[this.photos.Count];
            Chosen = new List<PhotoItem>();
            InitializeComponent();
            ShellInterop.UseDarkTitleBar(this);
            Heading.Text = "Ähnlich wie „" + start.Name + "“";
            Place.Text = "Neuer Ordner in " + parent;
            Place.ToolTip = parent;
            Found.ItemsSource = shown;
            Bar.Maximum = Math.Max(1, this.photos.Count);
            Input.Text = Suggestion(parent);
            timer.Tick += delegate { Refresh(); };
            Loaded += delegate { Input.Focus(); Input.SelectAll(); Search(); };
            Closed += delegate { closed = true; timer.Stop(); };
            Refresh();
        }

        /// <summary>"Gruppe-01", or the number after the highest one in use.</summary>
        static string Suggestion(string parent)
        {
            const string prefix = "Gruppe-";
            int highest = 0, n;
            foreach (string d in FolderNode.SubFolders(parent).Select(p => Path.GetFileName(p)))
                if (d.StartsWith(prefix, StringComparison.OrdinalIgnoreCase) && int.TryParse(d.Substring(prefix.Length), out n) && n < int.MaxValue) highest = Math.Max(highest, n);
            return prefix + (highest + 1).ToString("00");
        }

        async void Search()
        {
            timer.Start();
            await Task.Run(delegate
            {
                startHash = PictureHash.Cached(start.FilePath);
                if (startHash == null) return;
                Parallel.For(0, photos.Count, new ParallelOptions { MaxDegreeOfParallelism = Math.Max(1, Math.Min(4, Environment.ProcessorCount - 1)) }, delegate(int i)
                {
                    if (closed) return;
                    hashes[i] = PictureHash.Cached(photos[i].FilePath);
                    Interlocked.Increment(ref done);
                });
            });
            timer.Stop();
            if (closed) return;
            finished = true;
            Refresh();
        }

        void OnLevelChanged(object sender, RoutedPropertyChangedEventArgs<double> e) 
        {
            if (!IsInitialized) return;
            Percent.Text = Math.Round(Level.Value) + " %";
            if (shown.Count > 0) Refresh();
        }

        // The handle follows the mouse from any place on the bar, nobody has to hit it exactly.
        void OnLevelDown(object sender, MouseButtonEventArgs e)
        {
            Level.Focus();
            Level.CaptureMouse();
            MoveLevel(e.GetPosition(Level).X);
            e.Handled = true;
        }

        void OnLevelMove(object sender, MouseEventArgs e) { if (Level.IsMouseCaptured) MoveLevel(e.GetPosition(Level).X); }

        void OnLevelUp(object sender, MouseButtonEventArgs e)
        {
            if (!Level.IsMouseCaptured) return;
            Level.ReleaseMouseCapture();
            e.Handled = true;
        }

        void OnLevelWheel(object sender, MouseWheelEventArgs e)
        {
            Level.Value += Math.Sign(e.Delta) * 2;
            e.Handled = true;
        }

        void MoveLevel(double x)
        {
            double knob = ((Track)Level.Template.FindName("PART_Track", Level)).Thumb.ActualWidth;
            Level.Value = Math.Round(Math.Max(0, Math.Min(1, (x - knob / 2) / Math.Max(1, Level.ActualWidth - knob))) * 100);
        }

        /// <summary>Largest difference allowed. 50 % is the value measured as usual, 100 % lets nearly everything in.</summary>
        double Limit
        {
            get
            {
                const double least = 2, most = 80;
                double v = Level.Value / 50;
                return v <= 1 ? least + (PictureHash.UsualDifference - least) * v : PictureHash.UsualDifference + (most - PictureHash.UsualDifference) * (v - 1);
            }
        }

        /// <summary>Shows what fits the slider now, the most similar first.</summary>
        void Refresh()
        {
            List<PhotoItem> wanted = new List<PhotoItem> { start };
            PictureHash s = startHash;
            double limit = Limit;
            if (s != null)
                wanted.AddRange(Enumerable.Range(0, photos.Count).Where(i => hashes[i] != null)
                    .Select(i => new { Item = photos[i], Difference = s.Difference(hashes[i]), Index = i })
                    .Where(x => x.Difference <= limit).OrderBy(x => x.Difference).ThenBy(x => x.Index).Select(x => x.Item));
            updating = true;
            HashSet<PhotoItem> keep = new HashSet<PhotoItem>(wanted);
            for (int i = shown.Count - 1; i >= 0; i--) if (!keep.Contains(shown[i])) shown.RemoveAt(i);
            // The order never changes, so new pictures only have to be put in between.
            for (int i = 0; i < wanted.Count; i++)
            {
                if (i < shown.Count && shown[i] == wanted[i]) continue;
                shown.Insert(i, wanted[i]);
                if (!excluded.Contains(wanted[i])) Found.SelectedItems.Add(wanted[i]);
            }
            updating = false;
            UpdateState();
        }

        void OnSelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (updating) return;
            foreach (PhotoItem p in e.RemovedItems) excluded.Add(p);
            foreach (PhotoItem p in e.AddedItems) excluded.Remove(p);
            UpdateState();
        }

        void OnTextChanged(object sender, TextChangedEventArgs e) { UpdateState(); }

        void UpdateState()
        {
            int n = Found.SelectedItems.Count, similar = shown.Count - 1, unread = finished ? hashes.Count(h => h == null) : 0;
            Bar.Value = done;
            Bar.Visibility = finished ? Visibility.Collapsed : Visibility.Visible;
            string count = similar == 0 ? "Keine ähnlichen Bilder" : similar == 1 ? "1 ähnliches Bild" : similar + " ähnliche Bilder";
            State.Text = finished && startHash == null ? "Dieses Bild hat keine Vorschau und kann nicht verglichen werden."
                : !finished ? count + " bisher, " + done + " von " + photos.Count + " verglichen"
                : count + (unread > 0 ? ". " + unread + " ohne Vorschau nicht verglichen" : "");
            string problem = NewFolderDialog.Check(FolderName, taken);
            Problem.Text = FolderName.Length == 0 ? "" : problem ?? "";
            Ok.Content = NewFolderDialog.MoveText(n);
            Ok.IsEnabled = problem == null && n > 0;
            CreateOnly.IsEnabled = problem == null;
        }

        void OnOk(object sender, RoutedEventArgs e)
        {
            Chosen = shown.Where(Found.SelectedItems.Contains).ToList();
            DialogResult = true;
        }

        void OnCreateOnly(object sender, RoutedEventArgs e) { DialogResult = true; }
    }
}
