using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using PhotoSorter.Core;

namespace PhotoSorter.Dialogs
{
    /// <summary>One device, or one of the two groups of pictures without a device.</summary>
    public class CameraChoice
    {
        /// <summary>Not a possible name of a camera.</summary>
        public const string DateOnly = "?date", Nothing = "?";

        public string Key { get; set; }
        public bool Own { get; set; }
        /// <summary>Not decided by the user so far.</summary>
        public bool IsNew;
        public List<string> Files;

        public string Name { get { return Key == Nothing ? "Ohne Angaben (Internet, Messenger, Screenshots)" : Key == DateOnly ? "Ohne Gerät, aber mit Aufnahmedatum" : Key; } }
        public string Note { get { return IsNew && Key[0] != '?' ? "neu" : ""; } }
        public string Count { get { return Files.Count == 1 ? "1 Bild" : Files.Count + " Bilder"; } }

        public static string KeyOf(PhotoItem p) { return !string.IsNullOrWhiteSpace(p.Camera) ? p.Camera : p.Taken != null ? DateOnly : Nothing; }
    }

    /// <summary>Asks which devices belong to the user. Pictures of all others are taken for pictures from the internet.</summary>
    public partial class OwnPhotosDialog : Window
    {
        public List<CameraChoice> Choices { get; private set; }

        public OwnPhotosDialog(IEnumerable<PhotoItem> photos, Settings settings)
        {
            Choices = photos.GroupBy(p => CameraChoice.KeyOf(p), StringComparer.OrdinalIgnoreCase).Select(delegate(IGrouping<string, PhotoItem> g)
            {
                bool own = settings.OwnCameras.Contains(g.Key, StringComparer.OrdinalIgnoreCase), other = settings.OtherCameras.Contains(g.Key, StringComparer.OrdinalIgnoreCase);
                return new CameraChoice { Key = g.Key, Files = g.Select(p => p.FilePath).ToList(), IsNew = !own && !other, Own = own || (!other && g.Key != CameraChoice.Nothing) };
            }).OrderBy(c => c.Key == CameraChoice.Nothing ? 2 : c.Key == CameraChoice.DateOnly ? 1 : 0).ThenByDescending(c => c.Files.Count).ToList();
            InitializeComponent();
            ShellInterop.UseDarkTitleBar(this);
            Cameras.ItemsSource = Choices;
            Loaded += delegate { Ok.Focus(); };
            Fill();
        }

        public List<string> Foreign { get { return Choices.Where(c => !c.Own).SelectMany(c => c.Files).ToList(); } }

        /// <summary>Remembers the decisions. Devices that are not in this folder keep theirs.</summary>
        public void Remember(Settings settings)
        {
            foreach (CameraChoice c in Choices)
            {
                settings.OwnCameras.RemoveAll(k => FileOps.Same(k, c.Key));
                settings.OtherCameras.RemoveAll(k => FileOps.Same(k, c.Key));
                (c.Own ? settings.OwnCameras : settings.OtherCameras).Add(c.Key);
            }
        }

        void Fill()
        {
            int n = Foreign.Count;
            Ok.Content = n == 0 ? "Auswahl merken" : n == 1 ? "1 Bild verschieben" : n + " Bilder verschieben";
        }

        void OnChoice(object sender, RoutedEventArgs e) { Fill(); }
        void OnOk(object sender, RoutedEventArgs e) { DialogResult = true; }
    }
}
