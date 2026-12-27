using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using PhotoSorter.Core;

namespace PhotoSorter.Dialogs
{
    public partial class RenameDialog : Window
    {
        readonly List<PhotoItem> items;
        public List<string> NewNames { get; private set; }

        public RenameDialog(List<PhotoItem> items)
        {
            this.items = items;
            InitializeComponent();
            ShellInterop.UseDarkTitleBar(this);
            bool batch = items.Count > 1;
            Heading.Text = batch ? items.Count + " Dateien umbenennen" : "Datei umbenennen";
            BatchPanel.Visibility = batch ? Visibility.Visible : Visibility.Collapsed;
            Ext.Text = batch ? "" : Path.GetExtension(items[0].Name);
            Input.Text = batch ? "{datum}_{nr}" : Path.GetFileNameWithoutExtension(items[0].Name);
            Loaded += delegate { Input.Focus(); Input.SelectAll(); };
        }

        public static List<string> BuildNames(IList<PhotoItem> items, string pattern)
        {
            string digits = new string('0', Math.Max(3, items.Count.ToString().Length));
            List<string> names = new List<string>();
            for (int i = 0; i < items.Count; i++)
            {
                PhotoItem p = items[i];
                string n = pattern;
                if (items.Count > 1)
                {
                    n = n.Replace("{nr}", (i + 1).ToString(digits))
                         .Replace("{datum}", p.BestDate.ToString("yyyy-MM-dd"))
                         .Replace("{zeit}", p.BestDate.ToString("HH-mm-ss"))
                         .Replace("{name}", Path.GetFileNameWithoutExtension(p.Name));
                }
                names.Add(n.TrimEnd(' ') + Path.GetExtension(p.Name));
            }
            return names;
        }

        static string CheckFile(string name, string extension) { return FileOps.CheckName(name.Substring(0, name.Length - extension.Length), extension.Length > 1); }

        void OnTextChanged(object sender, TextChangedEventArgs e)
        {
            NewNames = BuildNames(items, Input.Text);
            string problem = NewNames.Select((n, i) => CheckFile(n, Path.GetExtension(items[i].Name))).FirstOrDefault(m => m != null);
            if (problem == null && string.IsNullOrWhiteSpace(Input.Text)) problem = "Bitte einen Namen eingeben.";
            if (problem == null && items.Count == 1)
            {
                string target = Path.Combine(Path.GetDirectoryName(items[0].FilePath), NewNames[0]);
                if (File.Exists(target) && !FileOps.Same(target, items[0].FilePath)) problem = "In diesem Ordner gibt es schon eine Datei mit diesem Namen.";
            }
            Problem.Text = problem ?? "";
            Ok.IsEnabled = problem == null;
            Sample.Text = string.Join("\n", NewNames.Take(3)) + (NewNames.Count > 3 ? "\n…" : "");
        }

        void OnToken(object sender, RoutedEventArgs e)
        {
            string token = (string)((Button)sender).Tag;
            int at = Input.SelectionStart;
            Input.SelectedText = token;
            Input.Focus();
            Input.Select(at + token.Length, 0);
        }

        void OnOk(object sender, RoutedEventArgs e) { DialogResult = true; }
    }
}
