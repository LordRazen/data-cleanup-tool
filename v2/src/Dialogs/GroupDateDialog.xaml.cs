using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;
using System.Windows;
using PhotoSorter.Core;

namespace PhotoSorter.Dialogs
{
    /// <summary>A device, or the pictures without one. Name is also the name of the folder.</summary>
    public class DeviceChoice
    {
        public const string NoDevice = "Ohne Gerät";
        public string Name { get; set; }
        public bool Chosen { get; set; }
        public List<string> Files;
        public string Count { get { return Files.Count == 1 ? "1 Datei" : Files.Count + " Dateien"; } }
    }

    /// <summary>Asks for day, month or year and shows the folders that come out of it. Also for grouping by camera, see ForCamera.</summary>
    public partial class GroupDateDialog : Window
    {
        /// <summary>The files that get a folder.</summary>
        readonly List<PhotoItem> usable;
        readonly int rest;
        readonly bool byCamera;
        /// <summary>Only for grouping by camera.</summary>
        public List<DeviceChoice> Choices { get; private set; }
        /// <summary>Files that are in a folder named after a date already, and the names of all folders beside it.</summary>
        readonly List<PhotoItem> sorted = new List<PhotoItem>();
        readonly List<string> existing = new List<string>();

        /// <summary>
        /// items: loose files. sorted: files in folders that are named exactly after a date, they are moved if their date is another one.
        /// dayOnly: a single day folder is being corrected.
        /// </summary>
        public GroupDateDialog(IEnumerable<PhotoItem> items, IEnumerable<PhotoItem> sorted, IEnumerable<string> existing, bool dayOnly) : this(items, false)
        {
            this.sorted.AddRange(sorted.Where(p => p.Taken != null));
            this.existing.AddRange(existing);
            if (dayOnly) Units.Visibility = Visibility.Collapsed;
            Fill();
        }

        /// <summary>2024-07-15, 2024-07 or 2024 without anything else. A folder with more in its name was named by the user, who decides what is in it.</summary>
        public static bool IsDateFolder(string name) { return Regex.IsMatch(name, @"^\d{4}(-\d\d(-\d\d)?)?$"); }
        public static bool IsDayFolder(string name) { return name.Length == 10 && IsDateFolder(name); }

        /// <summary>Not offered where it makes no sense, e.g. in _Videos.</summary>
        public void NoInit() { Init.IsChecked = false; Init.Visibility = Visibility.Collapsed; }
        public bool Initializes { get { return Init.IsChecked == true; } }

        /// <summary>_Videos or _RAW if a date folder was initialized and the file is in there, otherwise null.</summary>
        public static string CollectionOf(string file)
        {
            string name = System.IO.Path.GetFileName(System.IO.Path.GetDirectoryName(file));
            return FileOps.Same(name, "_Videos") || FileOps.Same(name, "_RAW") ? name : null;
        }

        /// <summary>The date folder of a file that is directly in it or in its collection.</summary>
        public static string FolderOf(PhotoItem p)
        {
            string dir = System.IO.Path.GetDirectoryName(p.FilePath);
            return System.IO.Path.GetFileName(CollectionOf(p.FilePath) == null ? dir : System.IO.Path.GetDirectoryName(dir));
        }

        string KeyOf(PhotoItem p) { return p.Taken.Value.ToString(Format, CultureInfo.InvariantCulture); }

        /// <summary>Files in the wrong folder. Only folders of the chosen unit count.</summary>
        List<PhotoItem> Misplaced { get { return sorted.Where(p => FolderOf(p).Length == Format.Length && FolderOf(p) != KeyOf(p)).ToList(); } }

        /// <summary>An existing folder like "2024-07-15 Geburtstag" is used as well, if it is the only one of that day.</summary>
        string TargetFor(string key)
        {
            if (key.Length < 10 || existing.Contains(key)) return key;
            List<string> named = existing.Where(n => n.StartsWith(key, StringComparison.Ordinal) && !char.IsDigit(n[key.Length])).ToList();
            return named.Count == 1 ? named[0] : key;
        }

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
                Units.Visibility = Folders.Visibility = Visibility.Collapsed;
                DevicesHint.Visibility = Devices.Visibility = Visibility.Visible;
                NoInit();
                Choices = usable.GroupBy(p => CameraFolder(p.Camera), StringComparer.OrdinalIgnoreCase).OrderBy(g => g.Key, StringComparer.CurrentCultureIgnoreCase)
                    .Select(g => new DeviceChoice { Name = g.Key, Chosen = true, Files = g.Select(p => p.FilePath).ToList() }).ToList();
                // Only pictures: of videos and other files the device is not known. Off at first, so that they stay unless the user wants it.
                List<string> without = files.Where(p => p.Kind == MediaKind.Photo && CameraFolder(p.Camera) == null).Select(p => p.FilePath).ToList();
                if (without.Count > 0) Choices.Add(new DeviceChoice { Name = DeviceChoice.NoDevice, Files = without });
                Devices.ItemsSource = Choices;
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
                    return Choices.Where(c => c.Chosen).Select(c => new KeyValuePair<string, List<string>>(c.Name, c.Files)).ToList();
                return usable.Concat(Again.IsChecked == true ? Misplaced : new List<PhotoItem>()).GroupBy(p => TargetFor(KeyOf(p))).OrderBy(g => g.Key, StringComparer.Ordinal)
                    .Select(g => new KeyValuePair<string, List<string>>(g.Key, g.Select(p => p.FilePath).ToList())).ToList();
            }
        }

        static string Files(int n) { return n == 1 ? "1 Datei" : n + " Dateien"; }

        void Fill()
        {
            List<KeyValuePair<string, List<string>>> groups = Groups;
            Folders.ItemsSource = groups.Select(g => new KeyValuePair<string, string>(g.Key, Files(g.Value.Count) + (existing.Contains(g.Key) ? ", Ordner vorhanden" : ""))).ToList();
            int wrong = byCamera ? 0 : Misplaced.Count, moved = groups.Sum(g => g.Value.Count);
            Again.Visibility = wrong > 0 ? Visibility.Visible : Visibility.Collapsed;
            AgainText.Text = (wrong == 1 ? "1 Datei liegt" : wrong + " Dateien liegen") + " in einem vorhandenen Ordner mit falschem Datum: auch umsortieren";
            int stay = byCamera ? usable.Count + rest - moved : rest;
            Note.Text = usable.Count + rest == 0 ? "" : stay == 0 ? (byCamera ? "Alle Dateien werden verschoben." : "Alle Dateien haben ein Aufnahmedatum.") : Files(stay) + (byCamera ? " " : " ohne Aufnahmedatum ") + (stay == 1 ? "bleibt" : "bleiben") + " im Ordner.";
            Ok.IsEnabled = moved > 0;
            Ok.Content = byCamera && moved == 0 ? "Nichts ausgewählt" : Files(moved) + " in " + groups.Count + " Ordner verschieben";
        }

        void OnUnit(object sender, RoutedEventArgs e) { if (Folders != null && Ok != null) Fill(); }
        void OnOk(object sender, RoutedEventArgs e) { DialogResult = true; }
    }
}
