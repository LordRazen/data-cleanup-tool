using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using PhotoSorter.Core;

namespace PhotoSorter.Dialogs
{
    public partial class NewFolderDialog : Window
    {
        readonly List<string> taken;
        /// <summary>With several selected files, Enter also moves them. One file is always selected, so it only moves on request.</summary>
        readonly bool moveByDefault;
        /// <summary>Null when renaming.</summary>
        string suggested;
        public string FolderName { get { return Input.Text.Trim(); } }
        public bool MoveSelection { get; private set; }

        public NewFolderDialog(IEnumerable<string> taken, int selected, bool folders = false)
        {
            this.taken = taken.ToList();
            moveByDefault = folders || selected > 1;
            InitializeComponent();
            ShellInterop.UseDarkTitleBar(this);
            if (moveByDefault) Ok.Content = folders ? "Erstellen und " + selected + " Ordner verschieben" : MoveText(selected);
            MoveButton.Content = moveByDefault ? "Nur erstellen" : MoveText(1);
            MoveButton.Visibility = selected > 0 ? Visibility.Visible : Visibility.Collapsed;
            Ok.IsEnabled = MoveButton.IsEnabled = false;
            // Enter or a second N is enough, typing replaces the name.
            Input.Text = suggested = Suggestion(this.taken);
            Ok.ToolTip = "Enter" + (KeyMap.Current.Label("NewFolder").Length > 0 ? ", oder nochmal " + KeyMap.Current.Label("NewFolder") : "");
            Loaded += delegate { Input.Focus(); Input.SelectAll(); };
        }

        internal static string MoveText(int files) { return files == 1 ? "Erstellen und Datei verschieben" : "Erstellen und " + files + " Dateien verschieben"; }

        /// <summary>"Gruppe-01", or the number after the highest one in use.</summary>
        internal static string Suggestion(List<string> taken)
        {
            const string prefix = "Gruppe-";
            int highest = 0, n;
            foreach (string name in taken)
                if (name.StartsWith(prefix, StringComparison.OrdinalIgnoreCase) && int.TryParse(name.Substring(prefix.Length), out n) && n < int.MaxValue) highest = Math.Max(highest, n);
            return prefix + (highest + 1).ToString("00");
        }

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
            NewFolderDialog d = new NewFolderDialog(others, 0);
            d.Title = d.Heading.Text = "Ordner umbenennen";
            d.Ok.Content = "Umbenennen";
            d.suggested = null;
            d.Ok.ToolTip = null;
            d.Input.Text = name;
            return d;
        }

        /// <summary>N (or the key of the user) opens the dialog and confirms it as long as the suggested name is untouched. A capital N starts a name.</summary>
        void OnInputKey(object sender, KeyEventArgs e)
        {
            ModifierKeys mod = Keyboard.Modifiers;
            KeyCommand c = KeyMap.Current.Find(e.Key, ref mod);
            if (c == null || c.Id != "NewFolder" || suggested == null || Input.Text != suggested || Input.SelectedText != suggested) return;
            e.Handled = true;
            // The key that opened the dialog may still be held down.
            if (!e.IsRepeat) OnOk(null, null);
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
