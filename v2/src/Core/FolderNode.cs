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
            set { expanded = value; if (value) ClosedByMark = false; if (value && !loaded) { loaded = true; Children.Clear(); Sync(); } Raise("IsExpanded"); }
        }

        /// <summary>Has subfolders and was never open. A folder closed by the user does not count.</summary>
        public bool WaitsForOpening { get { return !loaded && Children.Count > 0; } }

        public bool IsLink
        {
            get
            {
                try { return (File.GetAttributes(FullPath) & FileAttributes.ReparsePoint) != 0; }
                catch (IOException) { return true; }
                catch (UnauthorizedAccessException) { return true; }
            }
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

        // _Sonstiges: only from earlier versions, now it is below __ToDelete.
        static readonly HashSet<string> SystemNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "_Videos", "_RAW", "_Internet", "_Sonstiges", "_BestOf" };

        // All but __ToDelete are names of earlier versions, such folders may still exist.
        static readonly HashSet<string> SortedOutNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "__ToDelete", "_ToDelete", "__Doublets", "_Doublets" };

        /// <summary>Folders for files that were sorted out. They are grey in the tree, with everything inside.</summary>
        public static bool IsSortedOutName(string name) { return SortedOutNames.Contains(name); }
        public bool IsSortedOut { get { return insideSortedOut || IsSortedOutName(Name); } }
        bool insideSortedOut;

        /// <summary>Folders the program creates for its functions. They get no number key and are blue in the tree, unless they are grey.</summary>
        public static bool IsSystemName(string name) { return SystemNames.Contains(name) || IsSortedOutName(name); }
        public bool IsSystem { get { return insideSystem || IsSystemName(Name); } }
        /// <summary>Folders the user makes inside such a folder have its colour.</summary>
        bool insideSystem;

        bool isPicked;
        /// <summary>One of several folders the user chose with Ctrl or Shift.</summary>
        public bool IsPicked
        {
            get { return isPicked; }
            set { if (isPicked == value) return; isPicked = value; Raise("IsPicked"); }
        }

        /// <summary>Cut, but not pasted so far.</summary>
        public bool IsCut { get { return Pasted.Waits(FullPath); } }
        public void CutChanged() { Raise("IsCut"); }

        bool isBase;
        /// <summary>Marked by the user as the folder all functions work with.</summary>
        public bool IsBase
        {
            get { return isBase; }
            set { if (isBase == value) return; isBase = value; Raise("IsBase"); }
        }

        bool isDone;
        /// <summary>Marked by the user as finished: a small tick on the folder symbol.</summary>
        public bool IsDone
        {
            get { return isDone; }
            set { if (isDone == value) return; isDone = value; Raise("IsDone"); }
        }

        bool isReference;
        /// <summary>Marked by the user as the folder the marked one is compared with.</summary>
        public bool IsReference
        {
            get { return isReference; }
            set { if (isReference == value) return; isReference = value; Raise("IsReference"); }
        }

        bool isOutside;
        /// <summary>Another folder is the marked one, and this one is above or beside it. Shown in grey.</summary>
        public bool IsOutside
        {
            get { return isOutside; }
            set { if (isOutside == value) return; isOutside = value; Raise("IsOutside"); }
        }

        /// <summary>Closed because it is beside the marked folder, not by the user.</summary>
        public bool ClosedByMark { get; private set; }
        public void CloseByMark() { IsExpanded = false; ClosedByMark = true; }

        string countText;
        /// <summary>Files directly in the folder, e.g. " (12)". Filled in the background.</summary>
        public string CountText
        {
            get { return countText; }
            set { if (countText == value) return; countText = value; Raise("CountText"); }
        }

        bool hasHits;
        /// <summary>A search is active and found something here or below.</summary>
        public bool HasHits
        {
            get { return hasHits; }
            set { if (hasHits == value) return; hasHits = value; Raise("HasHits"); }
        }

        /// <summary>
        /// Files that fit the search or the favourites filter, e.g. " (3)". A closed folder also tells what is hidden below it:
        /// " (0, darunter 5)". stop ends a search that is out of date.
        /// </summary>
        public static string ReadHits(string path, bool open, Func<FileInfo, bool> fits, Func<bool> stop)
        {
            int own = Hits(path, fits), below = open ? 0 : HitsBelow(path, fits, stop);
            return " (" + own + (below > 0 ? ", darunter " + below : "") + ")";
        }

        static int HitsBelow(string path, Func<FileInfo, bool> fits, Func<bool> stop)
        {
            int n = 0;
            foreach (string d in SubFolders(path))
            {
                if (stop()) return n;
                n += Hits(d, fits);
                // Links between folders could lead in circles.
                if ((File.GetAttributes(d) & FileAttributes.ReparsePoint) == 0) n += HitsBelow(d, fits, stop);
            }
            return n;
        }

        static int Hits(string path, Func<FileInfo, bool> fits)
        {
            try { return new DirectoryInfo(path).EnumerateFiles().Count(f => (f.Attributes & (FileAttributes.Hidden | FileAttributes.System)) == 0 && fits(f)); }
            catch (IOException) { return 0; }
            catch (UnauthorizedAccessException) { return 0; }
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

        /// <summary>This node and everything below that is not hidden in a closed folder, from top to bottom.</summary>
        public IEnumerable<FolderNode> Visible()
        {
            yield return this;
            if (!IsExpanded) yield break;
            foreach (FolderNode c in Children.Where(c => c != null))
                foreach (FolderNode n in c.Visible()) yield return n;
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
                else Children.Insert(i, new FolderNode(now[i]) { IsOutside = isOutside, insideSortedOut = IsSortedOut, insideSystem = IsSystem });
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
