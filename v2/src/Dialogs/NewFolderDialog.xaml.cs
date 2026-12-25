using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using PhotoSorter.Core;

namespace PhotoSorter.Dialogs
{
    public partial class NewFolderDialog : Window
    {
        readonly List<string> taken;
        /// <summary>With several selected files, Enter also moves them. One file is always selected, so it only moves on request.</summary>
        readonly bool moveByDefault;
        public string FolderName { get { return Input.Text.Trim(); } }
        public bool MoveSelection { get; private set; }

        public NewFolderDialog(string parent, IEnumerable<string> taken, int selected)
        {
            this.taken = taken.ToList();
            moveByDefault = selected > 1;
            InitializeComponent();
            ShellInterop.UseDarkTitleBar(this);
            Place.Text = "in " + parent;
            Place.ToolTip = parent;
            if (moveByDefault) Ok.Content = MoveText(selected);
            MoveButton.Content = moveByDefault ? "Nur erstellen" : MoveText(1);
            MoveButton.Visibility = selected > 0 ? Visibility.Visible : Visibility.Collapsed;
            Ok.IsEnabled = MoveButton.IsEnabled = false;
            Loaded += delegate { Input.Focus(); };
        }

        internal static string MoveText(int files) { return files == 1 ? "Erstellen und Datei verschieben" : "Erstellen und " + files + " Dateien verschieben"; }

        /// <summary>Null if a folder with this name can be created.</summary>
        internal static string Check(string name, List<string> taken)
        {
            return FileOps.CheckName(name) ?? (taken.Any(t => FileOps.Same(t, name)) ? "In diesem Ordner gibt es den Namen schon." : null);
        }

        /// <summary>The same dialog for renaming.</summary>
        public static NewFolderDialog ForRename(string path)
        {
            string parent = System.IO.Path.GetDirectoryName(path), name = System.IO.Path.GetFileName(path);
            List<string> others = System.IO.Directory.GetFileSystemEntries(parent).Select(p => System.IO.Path.GetFileName(p)).Where(n => !FileOps.Same(n, name)).ToList();
            NewFolderDialog d = new NewFolderDialog(parent, others, 0);
            d.Title = d.Heading.Text = "Ordner umbenennen";
            d.Ok.Content = "Umbenennen";
            d.Input.Text = name;
            d.Loaded += delegate { d.Input.SelectAll(); };
            return d;
        }

        void OnTextChanged(object sender, TextChangedEventArgs e)
        {
            string problem = Check(FolderName, taken);
            // An empty field is only a disabled button, not an error.
            Problem.Text = FolderName.Length == 0 ? "" : problem ?? "";
            Ok.IsEnabled = MoveButton.IsEnabled = problem == null;
        }

        void OnOk(object sender, RoutedEventArgs e) { MoveSelection = moveByDefault; DialogResult = true; }
        void OnMove(object sender, RoutedEventArgs e) { MoveSelection = !moveByDefault; DialogResult = true; }
    }
}
