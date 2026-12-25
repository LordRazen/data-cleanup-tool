using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.IO;
using System.Linq;

namespace PhotoSorter.Core
{
    /// <summary>Folder in the tree. Children are read when the parent is expanded.</summary>
    public class FolderNode : INotifyPropertyChanged
    {
        public string FullPath { get; private set; }
        public string Name { get; private set; }
        public ObservableCollection<FolderNode> Children { get; private set; }
        bool expanded, selected, loaded, dropTarget;
        string key;

        public FolderNode(string path)
        {
            FullPath = path;
            Name = Path.GetFileName(path.TrimEnd('\\'));
            if (Name.Length == 0) Name = path;
            Children = new ObservableCollection<FolderNode>();
            if (SubFolders(path).Any()) Children.Add(null); // placeholder: shows the arrow
        }

        public bool IsExpanded
        {
            get { return expanded; }
            set { expanded = value; if (value && !loaded) { loaded = true; Children.Clear(); Sync(); } Raise("IsExpanded"); }
        }

        public bool IsSelected
        {
            get { return selected; }
            set { selected = value; Raise("IsSelected"); }
        }

        /// <summary>Key that moves the selection into this folder.</summary>
        public string Key
        {
            get { return key; }
            set { if (key == value) return; key = value; Raise("Key"); }
        }

        string countText;
        /// <summary>Files directly in the folder, e.g. " (12)". Filled in the background.</summary>
        public string CountText
        {
            get { return countText; }
            set { if (countText == value) return; countText = value; Raise("CountText"); }
        }

        /// <summary>Same rule as the file list: hidden files do not count.</summary>
        public static string ReadCount(string path)
        {
            try { return " (" + new DirectoryInfo(path).EnumerateFiles().Count(f => (f.Attributes & (FileAttributes.Hidden | FileAttributes.System)) == 0) + ")"; }
            catch (IOException) { return ""; }
            catch (UnauthorizedAccessException) { return ""; }
        }

        public bool IsDropTarget
        {
            get { return dropTarget; }
            set { dropTarget = value; Raise("IsDropTarget"); }
        }

        /// <summary>This node and all nodes that were read so far.</summary>
        public IEnumerable<FolderNode> Loaded()
        {
            yield return this;
            foreach (FolderNode c in Children.Where(c => c != null))
                foreach (FolderNode n in c.Loaded()) yield return n;
        }

        /// <summary>Adds new and removes vanished folders without collapsing the tree.</summary>
        public void Sync()
        {
            List<string> now = SubFolders(FullPath).ToList();
            now.Sort(ShellInterop.StrCmpLogicalW);
            if (!loaded)
            {
                if (now.Count > 0 && Children.Count == 0) Children.Add(null);
                if (now.Count == 0) Children.Clear();
                return;
            }
            for (int i = Children.Count - 1; i >= 0; i--)
                if (!now.Contains(Children[i].FullPath)) Children.RemoveAt(i);
            for (int i = 0; i < now.Count; i++)
            {
                if (i < Children.Count && Children[i].FullPath == now[i]) Children[i].Sync();
                else Children.Insert(i, new FolderNode(now[i]));
            }
        }

        internal static IEnumerable<string> SubFolders(string path)
        {
            try
            {
                return new DirectoryInfo(path).EnumerateDirectories()
                    .Where(d => (d.Attributes & (FileAttributes.Hidden | FileAttributes.System)) == 0)
                    .Select(d => d.FullName).ToList();
            }
            catch (IOException) { return new string[0]; }
            catch (UnauthorizedAccessException) { return new string[0]; }
        }

        public event PropertyChangedEventHandler PropertyChanged;
        void Raise(string n) { PropertyChangedEventHandler h = PropertyChanged; if (h != null) h(this, new PropertyChangedEventArgs(n)); }
    }
}
