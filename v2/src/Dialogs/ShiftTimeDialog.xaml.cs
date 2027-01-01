using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using PhotoSorter.Core;

namespace PhotoSorter.Dialogs
{
    /// <summary>Asks which pictures get another capture time and by how much, and shows old and new time.</summary>
    public partial class ShiftTimeDialog : Window
    {
        /// <summary>All pictures of the folder, the selected ones, or those of one camera. Label and pictures.</summary>
        readonly List<KeyValuePair<string, List<PhotoItem>>> scopes = new List<KeyValuePair<string, List<PhotoItem>>>();

        /// <summary>hours: suggested at first, negative to go back.</summary>
        public ShiftTimeDialog(IEnumerable<PhotoItem> photos, ICollection<PhotoItem> selected, int hours)
        {
            List<PhotoItem> all = photos.ToList(), marked = all.Where(selected.Contains).ToList();
            // One picture is always selected, so only several are a choice of the user.
            if (marked.Count > 0) AddScope(marked.Count == 1 ? "Nur das ausgewählte Bild" : "Ausgewählte Bilder", marked);
            AddScope("Alle Bilder im Ordner", all);
            foreach (IGrouping<string, PhotoItem> g in all.Where(p => p.Camera != null).GroupBy(p => p.Camera, StringComparer.OrdinalIgnoreCase).OrderBy(g => g.Key, StringComparer.CurrentCultureIgnoreCase))
                AddScope("Nur " + g.Key, g.ToList());
            InitializeComponent();
            ShellInterop.UseDarkTitleBar(this);
            foreach (KeyValuePair<string, List<PhotoItem>> s in scopes) Scope.Items.Add(new ComboBoxItem { Content = s.Key });
            Hours.Text = Math.Abs(hours).ToString(CultureInfo.InvariantCulture);
            if (hours < 0) Back.IsChecked = true;
            Scope.SelectedIndex = marked.Count == 1 ? 1 : 0;
            Loaded += delegate { Hours.Focus(); Hours.SelectAll(); };
            Fill();
        }

        void AddScope(string name, List<PhotoItem> items) { scopes.Add(new KeyValuePair<string, List<PhotoItem>>(name + " (" + items.Count + ")", items)); }

        List<PhotoItem> Dated { get { return scopes[Scope.SelectedIndex].Value.Where(p => p.Taken != null).ToList(); } }

        public List<string> Files { get { return Dated.Select(p => p.FilePath).ToList(); } }

        /// <summary>Minutes to add, negative to go back. 0 if the input is no valid number.</summary>
        public int Shift
        {
            get
            {
                int h;
                return Number(Hours, out h) ? h * 60 * (Back.IsChecked == true ? -1 : 1) : 0;
            }
        }

        static bool Number(TextBox box, out int n)
        {
            n = 0;
            return box.Text.Trim().Length == 0 || int.TryParse(box.Text.Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out n);
        }

        /// <summary>One hour more or less. The direction is chosen separately, so it ends at 1.</summary>
        void Spin(int by)
        {
            int h;
            Number(Hours, out h);
            Hours.Text = Math.Max(1, Math.Min(999999, h + by)).ToString(CultureInfo.InvariantCulture);
            Hours.SelectAll();
        }

        void OnMore(object sender, RoutedEventArgs e) { Spin(1); }
        void OnLess(object sender, RoutedEventArgs e) { Spin(-1); }

        void OnHoursKey(object sender, KeyEventArgs e)
        {
            if (e.Key != Key.Up && e.Key != Key.Down) return;
            e.Handled = true;
            Spin(e.Key == Key.Up ? 1 : -1);
        }

        static string Pictures(int n) { return n == 1 ? "1 Bild" : n + " Bilder"; }

        void Fill()
        {
            const string format = "dd.MM.yyyy HH:mm";
            List<PhotoItem> dated = Dated;
            int shift = Shift, rest = scopes[Scope.SelectedIndex].Value.Count - dated.Count;
            // Before the year 1 or after 9999.
            bool possible = dated.All(p => ExifTools.CanShift(p.Taken.Value, shift));
            Sample.ItemsSource = dated.Take(100).Select(p => new KeyValuePair<string, string>(p.Name,
                p.Taken.Value.ToString(format) + (shift == 0 || !possible ? "" : "  →  " + p.Taken.Value.AddMinutes(shift).ToString(format)))).ToList();
            Note.Text = !possible ? "So weit lässt sich die Zeit nicht verschieben."
                : shift == 0 ? "Gib ganze Stunden ein."
                : rest > 0 ? Pictures(rest) + " ohne Aufnahmezeit (EXIF) " + (rest == 1 ? "bleibt" : "bleiben") + " unverändert." : "";
            Ok.Content = Pictures(dated.Count) + " ändern";
            Ok.IsEnabled = possible && shift != 0 && dated.Count > 0;
        }

        void OnChange(object sender, RoutedEventArgs e) { if (Ok != null && Scope.SelectedIndex >= 0) Fill(); }
        void OnOk(object sender, RoutedEventArgs e) { DialogResult = true; }
    }
}
