using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using PhotoSorter.Core;

namespace PhotoSorter.Dialogs
{
    /// <summary>Lets the user choose the folder the main folder is compared with: one of the open tree or any other.</summary>
    public partial class ReferenceDialog : Window
    {
        const int MaxFolders = 2000;
        readonly string root;
        readonly List<string> folders;
        string outside;

        /// <summary>top: the open tree. root: the main folder that is searched. last: chosen the last time, may be null.</summary>
        public ReferenceDialog(string top, string root, List<string> folders, string last)
        {
            this.root = root;
            this.folders = folders;
            InitializeComponent();
            ShellInterop.UseDarkTitleBar(this);
            Place.Text = "Hauptordner: " + root;
            Place.ToolTip = root;
            int start = top.TrimEnd('\\').Length + 1;
            foreach (string f in folders) Folders.Items.Add(new ComboBoxItem { Content = f.Substring(start), ToolTip = f });
            int index = last == null ? -1 : folders.FindIndex(f => FileOps.Same(f, last));
            Folders.SelectedIndex = index;
            if (index < 0 && last != null && Directory.Exists(last) && !FileOps.IsInside(last, top)) outside = last;
            Inside.IsEnabled = folders.Count > 0;
            if (outside != null || folders.Count == 0) Outside.IsChecked = true;
            else Inside.IsChecked = true;
        }

        public string Chosen { get { return Outside.IsChecked == true ? outside : Folders.SelectedIndex < 0 ? null : folders[Folders.SelectedIndex]; } }

        /// <summary>Folders of the open tree that can be the reference. Favourites are left out: they are copies on purpose.</summary>
        public static List<string> FoldersFor(string top, string root)
        {
            List<string> result = new List<string>();
            Stack<string> open = new Stack<string>(new[] { top });
            while (open.Count > 0 && result.Count < MaxFolders)
            {
                string d = open.Pop();
                if (!FileOps.IsInside(root, d)) result.Add(d);
                List<string> below = FolderNode.SubFolders(d).Where(s => !FolderNode.IsSortedOutName(Path.GetFileName(s)) && !FileOps.Same(Path.GetFileName(s), "_BestOf") && !IsLink(s)).ToList();
                below.Sort(ShellInterop.StrCmpLogicalW);
                below.Reverse();
                foreach (string s in below) open.Push(s);
            }
            return result;
        }

        static bool IsLink(string path)
        {
            try { return (File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0; }
            catch (IOException) { return true; }
            catch (System.UnauthorizedAccessException) { return true; }
        }

        void OnWhere(object sender, RoutedEventArgs e)
        {
            bool other = Outside.IsChecked == true;
            Folders.Visibility = other ? Visibility.Collapsed : Visibility.Visible;
            OutsidePanel.Visibility = other ? Visibility.Visible : Visibility.Collapsed;
            Check();
        }

        void OnFolder(object sender, SelectionChangedEventArgs e) { Check(); }

        void OnBrowse(object sender, RoutedEventArgs e)
        {
            string p = ShellInterop.PickFolder(this, "Referenzordner auswählen", outside ?? Path.GetDirectoryName(root.TrimEnd('\\')));
            if (p != null) ChooseOutside(p);
        }

        public void ChooseOutside(string path)
        {
            outside = path;
            Outside.IsChecked = true;
            Check();
        }

        void Check()
        {
            OutsidePath.Text = outside ?? "Noch kein Ordner ausgewählt";
            OutsidePath.ToolTip = outside;
            string problem = DuplicateSearch.ReferenceProblem(Chosen, root);
            Ok.IsEnabled = problem == null;
            // Nothing chosen yet is no mistake.
            Problem.Text = Chosen == null ? "" : problem;
        }

        void OnOk(object sender, RoutedEventArgs e) { DialogResult = true; }
    }
}
