using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows;
using PhotoSorter.Core;

namespace PhotoSorter.Dialogs
{
    /// <summary>Asks for day, month or year and shows the folders that come out of it.</summary>
    public partial class GroupDateDialog : Window
    {
        readonly List<PhotoItem> dated;
        readonly int rest;

        public GroupDateDialog(string parent, IEnumerable<PhotoItem> items)
        {
            List<PhotoItem> files = items.ToList();
            dated = files.Where(p => p.Taken != null).ToList();
            rest = files.Count - dated.Count;
            InitializeComponent();
            ShellInterop.UseDarkTitleBar(this);
            Place.Text = "in " + parent;
            Place.ToolTip = parent;
            Loaded += delegate { Ok.Focus(); };
            Fill();
        }

        string Format { get { return Year.IsChecked == true ? "yyyy" : Month.IsChecked == true ? "yyyy-MM" : "yyyy-MM-dd"; } }

        /// <summary>Folder name and its files, the oldest first.</summary>
        public List<KeyValuePair<string, List<string>>> Groups
        {
            get
            {
                string format = Format;
                return dated.GroupBy(p => p.Taken.Value.ToString(format, CultureInfo.InvariantCulture)).OrderBy(g => g.Key, StringComparer.Ordinal)
                    .Select(g => new KeyValuePair<string, List<string>>(g.Key, g.Select(p => p.FilePath).ToList())).ToList();
            }
        }

        static string Files(int n) { return n == 1 ? "1 Datei" : n + " Dateien"; }

        void Fill()
        {
            List<KeyValuePair<string, List<string>>> groups = Groups;
            Folders.ItemsSource = groups.Select(g => new KeyValuePair<string, string>(g.Key, Files(g.Value.Count))).ToList();
            Note.Text = rest == 0 ? "Alle Dateien haben ein Aufnahmedatum." : Files(rest) + " ohne Aufnahmedatum (EXIF) " + (rest == 1 ? "bleibt" : "bleiben") + " im Ordner.";
            Ok.Content = Files(dated.Count) + " in " + groups.Count + " Ordner verschieben";
        }

        void OnUnit(object sender, RoutedEventArgs e) { if (Folders != null && Ok != null) Fill(); }
        void OnOk(object sender, RoutedEventArgs e) { DialogResult = true; }
    }
}
