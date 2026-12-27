using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows;
using PhotoSorter.Core;

namespace PhotoSorter.Dialogs
{
    /// <summary>Asks for day, month or year and shows the folders that come out of it. Also for grouping by camera, see ForCamera.</summary>
    public partial class GroupDateDialog : Window
    {
        /// <summary>The files that get a folder.</summary>
        readonly List<PhotoItem> usable;
        readonly int rest;
        readonly bool byCamera;

        public GroupDateDialog(IEnumerable<PhotoItem> items) : this(items, false) { }

        /// <summary>The same dialog with one folder for each camera model.</summary>
        public static GroupDateDialog ForCamera(IEnumerable<PhotoItem> items) { return new GroupDateDialog(items, true); }

        GroupDateDialog(IEnumerable<PhotoItem> items, bool byCamera)
        {
            this.byCamera = byCamera;
            List<PhotoItem> files = items.ToList();
            usable = files.Where(p => byCamera ? CameraFolder(p.Camera) != null : p.Taken != null).ToList();
            rest = files.Count - usable.Count;
            InitializeComponent();
            if (byCamera)
            {
                Title = Heading.Text = "Nach Aufnahmegerät gruppieren";
                Units.Visibility = Visibility.Collapsed;
            }
            ShellInterop.UseDarkTitleBar(this);
            Loaded += delegate { Ok.Focus(); };
            Fill();
        }

        string Format { get { return Year.IsChecked == true ? "yyyy" : Month.IsChecked == true ? "yyyy-MM" : "yyyy-MM-dd"; } }

        /// <summary>The camera model as a valid folder name, or null if there is none.</summary>
        internal static string CameraFolder(string camera)
        {
            char[] invalid = System.IO.Path.GetInvalidFileNameChars();
            string name = new string((camera ?? "").Where(c => !char.IsControl(c)).Select(c => invalid.Contains(c) ? '-' : c).ToArray()).Trim().TrimEnd('.', ' ');
            if (name.Length == 0) return null;
            // Reserved by Windows or by the program.
            return FileOps.CheckName(name) != null || FolderNode.IsSystemName(name) ? "Kamera " + name : name;
        }

        /// <summary>Folder name and its files, the oldest date or the first name on top.</summary>
        public List<KeyValuePair<string, List<string>>> Groups
        {
            get
            {
                if (byCamera)
                    return usable.GroupBy(p => CameraFolder(p.Camera), StringComparer.OrdinalIgnoreCase).OrderBy(g => g.Key, StringComparer.CurrentCultureIgnoreCase)
                        .Select(g => new KeyValuePair<string, List<string>>(g.Key, g.Select(p => p.FilePath).ToList())).ToList();
                string format = Format;
                return usable.GroupBy(p => p.Taken.Value.ToString(format, CultureInfo.InvariantCulture)).OrderBy(g => g.Key, StringComparer.Ordinal)
                    .Select(g => new KeyValuePair<string, List<string>>(g.Key, g.Select(p => p.FilePath).ToList())).ToList();
            }
        }

        static string Files(int n) { return n == 1 ? "1 Datei" : n + " Dateien"; }

        void Fill()
        {
            List<KeyValuePair<string, List<string>>> groups = Groups;
            Folders.ItemsSource = groups.Select(g => new KeyValuePair<string, string>(g.Key, Files(g.Value.Count))).ToList();
            Note.Text = rest == 0 ? "Alle Dateien haben ein" + (byCamera ? "e Angabe zum Aufnahmegerät." : " Aufnahmedatum.") : Files(rest) + (byCamera ? " ohne Aufnahmegerät (EXIF) " : " ohne Aufnahmedatum (EXIF) ") + (rest == 1 ? "bleibt" : "bleiben") + " im Ordner.";
            Ok.Content = Files(usable.Count) + " in " + groups.Count + " Ordner verschieben";
        }

        void OnUnit(object sender, RoutedEventArgs e) { if (Folders != null && Ok != null) Fill(); }
        void OnOk(object sender, RoutedEventArgs e) { DialogResult = true; }
    }
}
