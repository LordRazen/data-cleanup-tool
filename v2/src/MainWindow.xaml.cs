using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using PhotoSorter.Controls;
using PhotoSorter.Core;
using PhotoSorter.Dialogs;

namespace PhotoSorter
{
    public partial class MainWindow : Window
    {
        const string FolderFormat = "PhotoSorterFolder";
        const string DragFormat = "PhotoSorterItems";
        const int PreviewEdge = 2560;
        const int FullEdge = 12000;

        public static readonly DependencyProperty CellWidthProperty = DependencyProperty.Register("CellWidth", typeof(double), typeof(MainWindow), new PropertyMetadata(180.0));
        public static readonly DependencyProperty CellHeightProperty = DependencyProperty.Register("CellHeight", typeof(double), typeof(MainWindow), new PropertyMetadata(180.0));
        public double CellWidth { get { return (double)GetValue(CellWidthProperty); } set { SetValue(CellWidthProperty, value); } }
        public double CellHeight { get { return (double)GetValue(CellHeightProperty); } set { SetValue(CellHeightProperty, value); } }

        readonly Settings settings;
        readonly bool ready;
        List<PhotoItem> all = new List<PhotoItem>();
        List<PhotoItem> view = new List<PhotoItem>();
        PhotoItem current;
        int anchor;
        string folder;
        string mainFolder; // top of the tree
        const string FavoriteName = "_BestOf";
        bool keepScroll;
        const string RejectName = "__ToDelete";
        /// <summary>Folder the user marked as "Hauptordner", or null. A deleted one does not count until undo brings it back.</summary>
        string BaseFolder
        {
            get
            {
                return mainFolder == null ? null : settings.BaseFolders.Find(p => FileOps.IsInside(p, mainFolder) && Directory.Exists(p)
                    && !IsSortedOut(p));
            }
        }

        /// <summary>Folder with a function below the given one. A folder that already has this name is used itself.</summary>
        static string Below(string parent, string name) { return FileOps.Same(Path.GetFileName(parent.TrimEnd('\\')), name) ? parent : Path.Combine(parent, name); }

        /// <summary>All folders with a function are made here: in the marked folder, otherwise at the top of the tree.</summary>
        string FunctionRoot { get { return BaseFolder ?? mainFolder; } }
        string RejectPath { get { return Below(FunctionRoot, RejectName); } }
        // All are below __ToDelete.
        const string DoubletName = "Doublets", OtherName = "Sonstiges", UneditedName = "iPhone-Originale", OldRawName = "RAW";
        string UneditedPath { get { return Path.Combine(RejectPath, UneditedName); } }
        static bool IsUneditedFolder(string path) { return FileOps.Same(Path.GetFileName(path), UneditedName) && FolderNode.IsSortedOutName(Path.GetFileName(Path.GetDirectoryName(path) ?? "")); }
        string DoubletPath { get { return Path.Combine(RejectPath, DoubletName); } }
        /// <summary>Also true for the names of earlier versions, which were beside __ToDelete.</summary>
        static bool IsDoubletFolder(string path)
        {
            string name = Path.GetFileName(path);
            return FileOps.Same(name, "__Doublets") || FileOps.Same(name, "_Doublets")
                || (FileOps.Same(name, DoubletName) && FolderNode.IsSortedOutName(Path.GetFileName(Path.GetDirectoryName(path) ?? "")));
        }
        /// <summary>The folder or one around it, up to the main folder, holds files that were sorted out.</summary>
        bool IsSortedOut(string path) { return path.Substring(Math.Min(path.Length, mainFolder.TrimEnd('\\').Length)).Split('\\').Any(FolderNode.IsSortedOutName); }
        /// <summary>Folders with a function of their own: they never get a number.</summary>
        static bool IsSpecial(string name) { return FolderNode.IsSystemName(name); }
        /// <summary>Owner of the folder list. Stays the same while one of its folders is shown.</summary>
        string home;

        /// <summary>Folders with a key that is valid right now, by number. With a main folder: all below it, at any depth.</summary>
        List<Target> Targets
        {
            get
            {
                List<Target> found = new List<Target>();
                foreach (FolderTargets f in KeyLists)
                    foreach (Target t in f.Targets)
                    {
                        string path = Path.Combine(f.Folder, t.Name);
                        if (t.Number < 1 || t.Number > 9 || !CanHaveKey(path)) continue;
                        t.FullPath = path;
                        t.Key = KeyMap.Current.Label("Digit" + t.Number);
                        found.Add(t);
                    }
                // Keys given before the folder was marked can be there twice: the upper folder has it.
                return found.OrderBy(t => t.FullPath.Count(c => c == '\\')).GroupBy(t => t.Number).Select(g => g.First()).OrderBy(t => t.Number).ToList();
            }
        }

        List<FolderTargets> KeyLists
        {
            get
            {
                string marked = BaseFolder;
                return settings.TargetsByFolder.Where(f => marked != null ? FileOps.IsInside(f.Folder, marked) : home != null && FileOps.Same(f.Folder, home)).ToList();
            }
        }

        /// <summary>Folders with a function and everything inside them get no key. With a main folder only folders below it can have one.</summary>
        bool CanHaveKey(string path)
        {
            string marked = BaseFolder;
            if (marked == null) return !IsSpecial(Path.GetFileName(path));
            return FileOps.IsInside(path, marked) && !FileOps.Same(path, marked) && !path.Substring(marked.TrimEnd('\\').Length).Split('\\').Any(IsSpecial);
        }
        int scanVersion, previewVersion;
        bool syncing;

        // Changes to files run one after another in the background.
        readonly SemaphoreSlim gate = new SemaphoreSlim(1, 1);
        readonly Stack<Operation> history = new Stack<Operation>();
        /// <summary>What was undone, the latest on top. Any new change empties it.</summary>
        readonly Stack<Operation> undone = new Stack<Operation>();
        /// <summary>Undo and redo wait for each other, however fast the keys are pressed.</summary>
        readonly SemaphoreSlim stepping = new SemaphoreSlim(1, 1);
        bool redoing;
        int running;
        bool closeWhenDone;

        readonly DispatcherTimer toastTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(6) };
        readonly DispatcherTimer playTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(250) };
        bool playing, seeking;

        /// <summary>What the user set up in the settings dialog. "settings" is what the program remembers by itself.</summary>
        readonly Preferences preferences;

        public MainWindow() : this(null) { }

        public MainWindow(string startFolder)
        {
            settings = Settings.Load();
            Pasted.Clean();
            preferences = Preferences.Load();
            KeyMap.Current = new KeyMap(preferences.Keys);
            InitializeComponent();
            CollectKeyHints(this);
            ShowKeyHints();
            ShellInterop.UseDarkTitleBar(this);
            Width = Math.Min(settings.WindowWidth, SystemParameters.WorkArea.Width);
            Height = Math.Min(settings.WindowHeight, SystemParameters.WorkArea.Height);
            if (settings.Maximized) WindowState = WindowState.Maximized;
            SizeSlider.Value = settings.ThumbSize;
            SortBox.SelectedIndex = Math.Max(0, Math.Min(3, settings.SortBy.Value));
            StripToggle.IsChecked = settings.ShowStrip;
            if (settings.HideDetails) { DetailsToggle.IsChecked = false; ShowRightPanel(); }
            ready = true;
            ApplyCellSize();
            ShowDirection();
            RefreshTargets();
            UpdateEmptyState();
            UpdateInfo();

            toastTimer.Tick += delegate { toastTimer.Stop(); Toast.Visibility = Visibility.Collapsed; ShowStatusBar(); };
            // Not over another text, e.g. while a folder is being read.
            SourceInitialized += delegate { WatchClipboard(); };
            runningTimer.Tick += delegate { if (running > 0 && Status.Text == statusShown) ShowRunning(); };
            foreach (Border bar in new[] { LeftBar, CentreBar, RightBar }) bar.RenderTransform = barShift;
            PreviewMouseMove += (s, a) => MouseAt(a.GetPosition((IInputElement)Content).Y, a.LeftButton == MouseButtonState.Pressed);
            MouseLeave += delegate { MouseAt(double.MaxValue, false); };
            Search.GotKeyboardFocus += delegate { if (fullscreen) ShowBars(true); };
            Search.LostKeyboardFocus += delegate { if (!IsMouseOver || Mouse.GetPosition((IInputElement)Content).Y > CentreBar.ActualHeight) ShowBars(false); };
            playTimer.Tick += delegate { ShowPlayTime(); };
            foreach (System.Windows.Controls.Primitives.ToggleButton s in Sections) s.IsChecked = !settings.ClosedSections.Contains(s.Name);
            MainSection.Visibility = MainHead.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
            ReferenceSection.Visibility = ReferenceHead.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
            ArrangeSections();
            // The space is shared by what the sections need. Their folding has its own steps, see ShowTreeHeight.
            Tree.AddHandler(ScrollViewer.ScrollChangedEvent, new ScrollChangedEventHandler(delegate(object s, ScrollChangedEventArgs e)
            {
                ScrollViewer v = e.OriginalSource as ScrollViewer;
                if (v == null || e.ExtentHeightChange == 0) return;
                treeContent = v.ExtentHeight;
                if (foldingTree == null) ArrangeSections();
            }));
            ReferenceSection.SizeChanged += delegate { if (foldingTree == null) ArrangeSections(); };
            UpdateSearchButtons();
            Big.Zoomed += OnZoomed;
            // The large picture can be dragged, too. While zoomed in, dragging pans.
            Big.PreviewMouseLeftButtonDown += delegate(object s, MouseButtonEventArgs e) { pressed = Big.IsZoomed || e.ClickCount > 1 ? null : current; dragStart = e.GetPosition(this); selectOnUp = false; };
            Big.PreviewMouseMove += OnGridMouseMove;
            Big.PreviewMouseLeftButtonUp += delegate { pressed = null; };
            PreviewKeyDown += OnKey;
            // A click outside the folder area is about files again.
            PreviewMouseDown += delegate { if (!LeftPanel.IsMouseOver) SetClickedFolder(null); };
            Tree.AddHandler(TreeViewItem.ExpandedEvent, new RoutedEventHandler(delegate { ShowKeysSoon(); }));
            Tree.AddHandler(TreeViewItem.CollapsedEvent, new RoutedEventHandler(delegate { if (CountsHits) UpdateCounts(); }));
            searchTimer.Tick += delegate { searchTimer.Stop(); UpdateCounts(); };
            DragOver += OnWindowDragOver;
            Drop += OnWindowDrop;
            Closing += OnClosing;

            string first = startFolder ?? settings.LastFolder;
            if (!string.IsNullOrEmpty(first) && Directory.Exists(first)) OpenRoot(first);
        }

        // ---------------------------------------------------------------- folders

        public void OpenRoot(string path)
        {
            path = Path.GetFullPath(path);
            if (!FileOps.Same(mainFolder ?? "", path)) CancelSearch();
            settings.LastFolder = path;
            mainFolder = path;
            WatchFolders();
            settings.RecentFolders.RemoveAll(p => FileOps.Same(p, path));
            settings.RecentFolders.Insert(0, path);
            if (settings.RecentFolders.Count > 10) settings.RecentFolders.RemoveRange(10, settings.RecentFolders.Count - 10);
            SaveSettings();
            FolderNode root = new FolderNode(path) { IsExpanded = true, IsSelected = true };
            Tree.ItemsSource = new[] { root };
            ShowKeys();
            openAll = true;
            OpenTree();
            if (!FileOps.Same(folder ?? "", path)) LoadFolder(path);
        }

        /// <summary>The latest reading of a folder.</summary>
        Task loading;

        async void LoadFolder(string path) { await (loading = ReadFolder(path)); }

        async Task ReadFolder(string path)
        {
            if (!FileOps.Same(folder ?? "", path)) { if (!searchesMain) CancelSearch(); }
            folder = path;
            Favorites.Folder = Below(FunctionRoot, FavoriteName);
            home = HomeOf(path);
            RefreshTargets();
            int version = ++scanVersion;
            ThumbnailLoader.Clear();
            Status.Text = "Ordner wird gelesen …";
            List<PhotoItem> found = new List<PhotoItem>();
            string error = null;
            await Task.Run(delegate
            {
                Favorites.Refresh();
                try { found = Scan(path); }
                catch (Exception ex) { error = ex.Message; }
            });
            if (version != scanVersion) return;
            all = found;
            listVersion = version;
            datesReady = false;
            if (StarFilter != null) UpdateCounts(); // The copies in _BestOf are known only now.
            openedEmpty = found.Count == 0 && error == null;
            current = null;
            if (error != null) ShowToast("Der Ordner kann nicht gelesen werden: " + error, false);
            if (NeedsDates)
            {
                // The files must be there at once. Small folders are read by then and need no second look.
                ReadCameras();
                Stopwatch clock = Stopwatch.StartNew();
                while (version == scanVersion && clock.ElapsedMilliseconds < 150 && all.Any(p => !p.TakenRead)) await Task.Delay(15);
            }
            if (version != scanVersion) return;
            string wanted = selectAfterLoad;
            selectAfterLoad = null;
            datesReady = all.All(p => p.TakenRead);
            shownVersion = version;
            ApplyView(wanted == null ? null : new[] { wanted }, 0);
            firstShown = wanted == null ? current : null;
        }

        /// <summary>Folder versions (scanVersion) whose files are in "all" and in the view.</summary>
        int listVersion, shownVersion;
        /// <summary>All capture times are read and count for the order. Until then the date of the file does, so that the order changes only once.</summary>
        bool datesReady;
        /// <summary>Selected by opening the folder, not by the user.</summary>
        PhotoItem firstShown;

        bool NeedsDates { get { return SortBox.SelectedIndex == 1 || cameraFilter != null; } }

        /// <summary>The user or a function is at work with the list.</summary>
        bool IsListBusy { get { return running > 0 || banding || Mouse.LeftButton == MouseButtonState.Pressed || System.Windows.Interop.ComponentDispatcher.IsThreadModal; } }

        /// <summary>
        /// Shows what was read in the background. The selection stays, and so does a playing video. Only a list nobody has touched starts
        /// with its first file again.
        /// </summary>
        void ShowRead()
        {
            List<PhotoItem> list = Arranged();
            if (list.SequenceEqual(view)) { UpdateEmptyState(); return; }
            List<PhotoItem> chosen = Selected();
            VirtualizingWrapPanel panel = FindChild<VirtualizingWrapPanel>(PhotoGrid);
            bool focused = PhotoGrid.IsKeyboardFocusWithin;
            bool untouched = !IsSingle && chosen.Count == 1 && chosen[0] == firstShown && (panel == null || panel.VerticalOffset == 0);
            HashSet<PhotoItem> there = new HashSet<PhotoItem>(list);
            if (view.Count == 0 || untouched || !chosen.All(there.Contains))
            {
                bool first = view.Count == 0 || untouched;
                ApplyView(first ? null : chosen.Select(p => p.FilePath).ToList(), 0);
                if (first) firstShown = current;
            }
            else
            {
                int at = current == null ? -1 : view.IndexOf(current);
                double top = panel == null || at < 0 ? 0 : at / panel.Columns * panel.ItemHeight;
                bool visible = panel != null && at >= 0 && top + panel.ItemHeight > panel.VerticalOffset && top < panel.VerticalOffset + panel.ViewportHeight;
                view = list;
                syncing = true;
                PhotoGrid.ItemsSource = view;
                Strip.ItemsSource = view;
                PhotoGrid.SelectedItems.Clear();
                foreach (PhotoItem p in chosen) PhotoGrid.SelectedItems.Add(p);
                syncing = false;
                at = current == null ? -1 : view.IndexOf(current);
                if (at >= 0)
                {
                    anchor = at;
                    keepScroll = !visible;
                    ScrollTo(at);
                    keepScroll = false;
                }
                SyncStrip();
                UpdateInfo();
                UpdateEmptyState();
            }
            if (focused) PhotoGrid.Focus();
        }

        string selectAfterLoad;

        /// <summary>
        /// The delete key takes the open folder if the user clicked it last, or if it had no files when it was opened.
        /// Deleting the last picture and pressing the key once more must not remove the folder.
        /// </summary>
        bool CanDeleteOpenFolder
        {
            get { return folder != null && !FileOps.Same(folder, mainFolder) && (FileOps.Same(folder, clickedFolder ?? "") || openedEmpty && all.Count == 0); }
        }
        bool openedEmpty;
        /// <summary>Folder the user clicked in the tree, until the next key or click that is about files.</summary>
        string clickedFolder;

        void SetClickedFolder(string path)
        {
            ClearPicks();
            if (clickedFolder == path) return;
            clickedFolder = path;
            UpdateInfo();
        }

        void DeleteSelection()
        {
            bool openFolder = CanDeleteOpenFolder;
            SetClickedFolder(null);
            if (openFolder) DeleteFolder(folder); else MoveToTarget(folder == null ? null : new Target { Name = RejectName, FullPath = RejectPath });
        }

        /// <summary>Files directly in this folder. Subfolders are never read.</summary>
        static List<PhotoItem> Scan(string path)
        {
            return new DirectoryInfo(path).EnumerateFiles()
                .Where(f => (f.Attributes & (FileAttributes.Hidden | FileAttributes.System)) == 0)
                .Select(delegate(FileInfo f) { PhotoItem p = new PhotoItem(f); KnownDates.Fill(p); return p; }).ToList();
        }

        Task ReadTakenDates()
        {
            List<PhotoItem> open = all.Where(p => !p.TakenRead).ToList();
            if (open.Count == 0) return Task.FromResult(0);
            Status.Text = "Aufnahmedaten werden gelesen …";
            return Task.Run(delegate
            {
                Parallel.ForEach(open, new ParallelOptions { MaxDegreeOfParallelism = 4 }, ReadTaken);
            });
        }

        static void ReadTaken(PhotoItem p)
        {
            if (p.TakenRead) return;
            int o, round = KnownDates.Round; DateTime? taken; string camera;
            if (KnownDates.Delay > 0) Thread.Sleep(KnownDates.Delay);
            if (p.Kind == MediaKind.Photo)
            {
                ExifTools.Read(p.FilePath, out o, out taken, out camera);
                // HEIC and some RAW formats need the decoder of Windows.
                if ((camera == null || taken == null) && (ImageTools.IsRaw(p.FilePath) || p.Badge == "HEIC" || p.Badge == "HEIF")) { ImageDetails d = ImageTools.ReadDetails(p.FilePath); camera = d.Camera; taken = taken ?? d.Taken; }
                p.Taken = taken;
                p.Camera = string.IsNullOrWhiteSpace(camera) ? null : camera.Trim();
            }
            else if (p.Kind == MediaKind.Video) p.Taken = VideoFile.Recorded(p.FilePath);
            p.TakenRead = true;
            KnownDates.Store(p, round);
        }

        // ---------------------------------------------------------------- camera filter

        /// <summary>null = all, "" = files without a camera name.</summary>
        /// <summary>Null for all, "" for files without a camera. Stays when another folder is opened, until the program is closed.</summary>
        string cameraFilter;
        string camerasShown;
        bool readingCameras, fillingCameras;

        /// <summary>Reads capture times and camera names in the background, so that opening a folder does not wait for it. Then sorts once.</summary>
        async void ReadCameras()
        {
            if (readingCameras) return;
            readingCameras = true;
            try
            {
                while (true)
                {
                    int version = scanVersion;
                    // Another folder is being opened: wait for its list instead of reading the old one.
                    if (listVersion != version) { await Task.Delay(15); continue; }
                    List<PhotoItem> open = all.Where(p => !p.TakenRead).ToList();
                    if (open.Count == 0)
                    {
                        // Not shown so far: ReadFolder does it with these dates.
                        if (datesReady || shownVersion != version) break;
                        if (IsListBusy) { await Task.Delay(100); continue; }
                        datesReady = true;
                        ShowRead();
                        break;
                    }
                    // Two threads only if nobody waits for it: the thumbnails need the disk at the same time.
                    int threads = NeedsDates ? 4 : 2;
                    Task reading = Task.Run(() => Parallel.ForEach(open, new ParallelOptions { MaxDegreeOfParallelism = threads }, p =>
                    {
                        if (version != scanVersion) return;
                        ReadTaken(p);
                    }));
                    while (!reading.IsCompleted)
                    {
                        await Task.WhenAny(reading, Task.Delay(300));
                        // With a camera chosen its pictures appear as they are found.
                        if (cameraFilter != null && version == scanVersion && shownVersion == version && !IsListBusy) ShowRead();
                    }
                    await reading;
                }
            }
            finally { readingCameras = false; }
            FillCameras();
        }

        void FillCameras()
        {
            if (all.Any(p => !p.TakenRead)) { ReadCameras(); return; }
            List<KeyValuePair<string, int>> list = all.GroupBy(p => p.Camera ?? "").Select(g => new KeyValuePair<string, int>(g.Key, g.Count())).ToList();
            // The chosen camera stays in the list after its last picture was moved away.
            if (cameraFilter != null && !list.Any(c => c.Key == cameraFilter)) list.Add(new KeyValuePair<string, int>(cameraFilter, 0));
            list = list.OrderBy(c => c.Key == "").ThenBy(c => c.Key, StringComparer.CurrentCultureIgnoreCase).ToList();
            CameraBox.IsEnabled = cameraFilter != null || list.Any(c => c.Key != "");
            string now = cameraFilter + "|" + string.Join("|", list.Select(c => c.Key + c.Value));
            if (now == camerasShown || CameraBox.IsDropDownOpen) return;
            camerasShown = now;
            fillingCameras = true;
            CameraBox.Items.Clear();
            CameraBox.Items.Add(new ComboBoxItem { Content = "Alle Kameras" });
            foreach (KeyValuePair<string, int> c in list)
                CameraBox.Items.Add(new ComboBoxItem { Content = (c.Key == "" ? "Ohne Kameraangabe" : c.Key) + " (" + c.Value + ")", Tag = c.Key });
            CameraBox.SelectedItem = CameraBox.Items.Cast<ComboBoxItem>().First(i => (string)i.Tag == cameraFilter);
            fillingCameras = false;
        }

        void OnCamera(object sender, SelectionChangedEventArgs e)
        {
            if (fillingCameras || !ready || CameraBox.SelectedItem == null) return;
            cameraFilter = (string)((ComboBoxItem)CameraBox.SelectedItem).Tag;
            ReapplyView();
        }

        void OnCameraClosed(object sender, EventArgs e) { FillCameras(); PhotoGrid.Focus(); }

        MediaKind? FilterKind
        {
            get { return FilterPhotos.IsChecked == true ? MediaKind.Photo : FilterVideos.IsChecked == true ? MediaKind.Video : FilterOther.IsChecked == true ? MediaKind.Other : (MediaKind?)null; }
        }

        static bool Fits(string name, string search) { return name.IndexOf(search, StringComparison.CurrentCultureIgnoreCase) >= 0; }

        /// <summary>true: only favourites, false: only the others, null: no filter.</summary>
        bool? StarFilter { get { return FavoritesToggle.IsChecked == true ? true : OthersToggle.IsChecked == true ? false : (bool?)null; } }
        bool switchingStars;

        /// <summary>The numbers in the tree are hits of the search or favourites, not all files.</summary>
        bool CountsHits { get { return StarFilter != null || Search.Text.Trim().Length > 0; } }

        void OnFavoritesFilter(object sender, RoutedEventArgs e)
        {
            if (switchingStars) return;
            // Only one of the two can be on.
            switchingStars = true;
            if (sender == FavoritesToggle) OthersToggle.IsChecked = false; else FavoritesToggle.IsChecked = false;
            switchingStars = false;
            ReapplyView();
            UpdateCounts();
            // Otherwise the space bar would switch the filter instead of opening the picture.
            PhotoGrid.Focus();
        }

        /// <summary>Files of the open folder that pass all filters and the search.</summary>
        IEnumerable<PhotoItem> Filtered()
        {
            string search = Search.Text.Trim();
            IEnumerable<PhotoItem> q = all;
            MediaKind? kind = FilterKind;
            if (kind != null) q = q.Where(p => p.Kind == kind);
            bool? star = StarFilter;
            if (star != null) q = q.Where(p => p.IsFavorite == star);
            if (cameraFilter != null) q = q.Where(p => p.TakenRead && (p.Camera ?? "") == cameraFilter);
            if (search.Length > 0) q = q.Where(p => Fits(p.Name, search));
            return q;
        }

        /// <summary>With one of the star filters on, pictures come and go with their star. The next one gets selected.</summary>
        void UpdateFavoritesView()
        {
            if (StarFilter == null || new HashSet<PhotoItem>(view).SetEquals(Filtered())) return;
            List<PhotoItem> chosen = Selected();
            int index = chosen.Count == 0 ? 0 : view.IndexOf(chosen[0]);
            keepScroll = chosen.Any(p => p.IsFavorite == StarFilter);
            ApplyView(chosen.Select(p => p.FilePath).ToList(), index);
            keepScroll = false;
        }

        /// <summary>The files to show, in their order.</summary>
        List<PhotoItem> Arranged()
        {
            List<PhotoItem> list = Filtered().ToList();
            int sign = settings.SortDescending ? -1 : 1;
            Comparison<PhotoItem> byName = delegate(PhotoItem a, PhotoItem b)
            {
                int r = ShellInterop.StrCmpLogicalW(a.Name, b.Name);
                return r != 0 ? r : string.CompareOrdinal(a.FilePath, b.FilePath);
            };
            int sort = SortBox.SelectedIndex;
            list.Sort(delegate(PhotoItem a, PhotoItem b)
            {
                int r = sort == 1 && datesReady ? a.BestDate.CompareTo(b.BestDate) : sort == 1 || sort == 2 ? a.Modified.CompareTo(b.Modified) : sort == 3 ? a.Size.CompareTo(b.Size) : 0;
                return sign * (r != 0 ? r : byName(a, b));
            });
            return list;
        }

        /// <summary>Filters and sorts. Selects the given files, otherwise the item at fallbackIndex.</summary>
        void ApplyView(ICollection<string> select, int fallbackIndex)
        {
            view = Arranged();
            FillCameras();
            UpdateTidy();
            syncing = true;
            PhotoGrid.ItemsSource = view;
            Strip.ItemsSource = view;
            syncing = false;

            int first = -1;
            if (select != null && select.Count > 0)
            {
                HashSet<string> set = new HashSet<string>(select, StringComparer.OrdinalIgnoreCase);
                List<PhotoItem> hits = view.Where(p => set.Contains(p.FilePath)).ToList();
                if (hits.Count > 0)
                {
                    first = view.IndexOf(hits[0]);
                    if (hits.Count > 1)
                    {
                        SelectItems(hits);
                        ScrollTo(first);
                        UpdateEmptyState();
                        return;
                    }
                }
            }
            if (first < 0 && view.Count > 0) first = Math.Max(0, Math.Min(fallbackIndex, view.Count - 1));
            if (first >= 0) SelectIndex(first);
            else { current = null; UpdatePreview(); }
            UpdateEmptyState();
            UpdateInfo();
        }

        void ReapplyView()
        {
            if (ready) ApplyView(Selected().Select(p => p.FilePath).ToList(), 0);
        }

        void UpdateEmptyState()
        {
            Empty.Visibility = view.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
            if (view.Count > 0) return;
            EmptyButton.Visibility = folder == null ? Visibility.Visible : Visibility.Collapsed;
            if (folder == null)
            {
                EmptyTitle.Text = "Welche Fotos willst du sortieren?";
                EmptyText.Text = "Öffne einen Ordner oder ziehe ihn hierher. Danach fügst du links eigene Ordner hinzu und verschiebst Dateien durch Ziehen oder mit einer Zifferntaste, die du per Rechtsklick auf den Ordner vergibst.";
            }
            else if (all.Count > 0)
            {
                EmptyTitle.Text = "Keine Treffer";
                if (StarFilter == false && all.All(p => p.IsFavorite)) EmptyText.Text = "In diesem Ordner sind alle Dateien Favoriten. Der durchgestrichene Stern oben zeigt sie wieder.";
                else if (StarFilter == true && !all.Any(p => p.IsFavorite)) EmptyText.Text = "In diesem Ordner gibt es keine Favoriten. Links im Ordnerbaum siehst du, wo es welche gibt. Der Stern oben zeigt wieder alle Dateien.";
                else if (cameraFilter != null && all.Any(p => !p.TakenRead)) { EmptyTitle.Text = "Kamera wird gesucht …"; EmptyText.Text = "Bilder von der gewählten Kamera erscheinen, sobald sie gefunden sind."; }
                else if (cameraFilter != null && !all.Any(p => (p.Camera ?? "") == cameraFilter)) EmptyText.Text = (cameraFilter == "" ? "In diesem Ordner haben alle Dateien eine Kameraangabe." : "In diesem Ordner gibt es keine Bilder von „" + cameraFilter + "“.") + " „Alle Kameras“ oben in der Liste zeigt wieder alle Dateien.";
                else EmptyText.Text = "Suche oder Filter blenden alle " + all.Count + " Dateien aus." + (Search.Text.Trim().Length > 0 ? " Links im Ordnerbaum siehst du, wo es Treffer gibt." : "");
            }
            else
            {
                EmptyTitle.Text = "Hier gibt es nichts zu sortieren";
                EmptyText.Text = "Direkt in diesem Ordner liegen keine Dateien. Wähle links einen anderen Ordner.";
            }
        }

        // ---------------------------------------------------------------- selection and preview

        bool IsSingle { get { return ViewSingle.IsChecked == true; } }

        /// <summary>Selected items in display order.</summary>
        List<PhotoItem> Selected()
        {
            if (PhotoGrid.SelectedItems.Count <= 1) return PhotoGrid.SelectedItems.Cast<PhotoItem>().ToList();
            HashSet<PhotoItem> set = new HashSet<PhotoItem>(PhotoGrid.SelectedItems.Cast<PhotoItem>());
            return view.Where(set.Contains).ToList();
        }

        public void SelectIndex(int index)
        {
            if (index < 0 || index >= view.Count) return;
            anchor = index;
            PhotoGrid.SelectedItem = view[index];
            if (PhotoGrid.SelectedItems.Count > 1) SelectItems(new List<PhotoItem> { view[index] });
            ScrollTo(index);
        }

        void SelectItems(List<PhotoItem> items)
        {
            syncing = true;
            PhotoGrid.SelectedItems.Clear();
            foreach (PhotoItem p in items) PhotoGrid.SelectedItems.Add(p);
            syncing = false;
            current = items.Count > 0 ? items[0] : null;
            AfterSelection();
        }

        void ScrollTo(int index)
        {
            VirtualizingWrapPanel panel = FindChild<VirtualizingWrapPanel>(PhotoGrid);
            if (panel != null && !keepScroll) panel.ShowIndex(index);
            if (IsSingle) Strip.ScrollIntoView(view[index]);
        }

        static T FindChild<T>(DependencyObject o) where T : DependencyObject
        {
            for (int i = 0; i < VisualTreeHelper.GetChildrenCount(o); i++)
            {
                DependencyObject c = VisualTreeHelper.GetChild(o, i);
                T hit = c as T ?? FindChild<T>(c);
                if (hit != null) return hit;
            }
            return null;
        }

        void OnSelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (syncing) return;
            if (e.AddedItems.Count > 0) current = (PhotoItem)e.AddedItems[e.AddedItems.Count - 1];
            else if (!PhotoGrid.SelectedItems.Contains(current)) current = (PhotoItem)PhotoGrid.SelectedItem;
            AfterSelection();
        }

        void AfterSelection()
        {
            SyncStrip();
            UpdatePreview();
            UpdateInfo();
        }

        /// <summary>Shows the selection of the grid in the film strip.</summary>
        void SyncStrip()
        {
            if (!IsSingle) return;
            int n = PhotoGrid.SelectedItems.Count;
            syncing = true;
            if (n == view.Count && n > 1) Strip.SelectAll();
            else if (n > 1)
            {
                HashSet<PhotoItem> want = new HashSet<PhotoItem>(PhotoGrid.SelectedItems.Cast<PhotoItem>());
                if (!want.SetEquals(Strip.SelectedItems.Cast<PhotoItem>()))
                {
                    Strip.SelectedItems.Clear();
                    foreach (PhotoItem p in want) Strip.SelectedItems.Add(p);
                }
            }
            else
            {
                if (Strip.SelectedItems.Count > 1) Strip.SelectedItems.Clear();
                Strip.SelectedItem = current;
            }
            syncing = false;
        }

        void OnStripSelection(object sender, SelectionChangedEventArgs e)
        {
            if (syncing || Strip.SelectedItems.Count == 0) return;
            PhotoItem last = e.AddedItems.Count > 0 ? (PhotoItem)e.AddedItems[e.AddedItems.Count - 1]
                : Strip.SelectedItems.Contains(current) ? current : (PhotoItem)Strip.SelectedItem;
            SelectItems(Strip.SelectedItems.Cast<PhotoItem>().ToList());
            current = last;
            AfterSelection();
        }

        void OnStripWheel(object sender, MouseWheelEventArgs e)
        {
            Navigate(e.Delta > 0 ? -1 : 1, false);
            e.Handled = true;
        }

        void Navigate(int delta, bool extend)
        {
            if (view.Count == 0) return;
            int from = current == null ? -1 : view.IndexOf(current);
            int to = Math.Max(0, Math.Min(view.Count - 1, from + delta));
            if (!extend || from < 0) { SelectIndex(to); return; }
            int a = Math.Min(anchor, to), b = Math.Max(anchor, to);
            SelectItems(view.GetRange(a, b - a + 1));
            current = view[to];
            AfterSelection();
            ScrollTo(to);
        }

        /// <summary>The page of the PDF or text that is open in the single view, counted from 0, and how many there are. 0 pages: not loaded or no document.</summary>
        int page, pages;
        string pagedFile;

        void ShowPages()
        {
            PageBar.Visibility = IsSingle && pages > 1 ? Visibility.Visible : Visibility.Collapsed;
            // The bar must not cover the last lines.
            Big.Margin = new Thickness(0, 0, 0, PageBar.Visibility == Visibility.Visible ? 60 : 0);
            PageText.Text = "Seite " + (page + 1) + " von " + pages;
            PageBack.IsEnabled = page > 0;
            PageNext.IsEnabled = page < pages - 1;
        }

        /// <summary>False if there is nothing to turn, the key then is about the files.</summary>
        bool TurnPage(int by)
        {
            if (!IsSingle || pages < 2) return false;
            int to = Math.Max(0, Math.Min(pages - 1, page + by));
            if (to != page) { page = to; ShowPages(); UpdatePreview(); }
            return true;
        }

        void OnPageBack(object sender, RoutedEventArgs e) { TurnPage(-1); PhotoGrid.Focus(); }
        void OnPageNext(object sender, RoutedEventArgs e) { TurnPage(1); PhotoGrid.Focus(); }

        async void UpdatePreview()
        {
            FadeBig();
            int version = ++previewVersion;
            if (current == null || !FileOps.Same(pagedFile ?? "", current.FilePath)) { page = pages = 0; pagedFile = current == null ? null : current.FilePath; }
            ShowPages();
            StopVideo();
            int stops = videoStops;
            PhotoItem item = current;
            BigStar.DataContext = item;
            BigStar.Visibility = item == null ? Visibility.Collapsed : Visibility.Visible;
            PreviewHint.Visibility = item == null ? Visibility.Visible : Visibility.Collapsed;
            FixPanel.Visibility = VideoFailed.Visibility = OriginalPanel.Visibility = Visibility.Collapsed;
            if (item == null)
            {
                PreviewPlay.Visibility = Visibility.Collapsed;
                PreviewHint.Text = "Kein Bild ausgewählt";
                Preview.Source = null;
                Big.Show(null);
                InfoName.Text = "";
                InfoList.ItemsSource = null;
                return;
            }
            // Show the small picture at once, the sharp one follows.
            Preview.Source = item.Thumb;
            PreviewPlay.Visibility = item.IsVideo ? Visibility.Visible : Visibility.Collapsed;
            if (IsSingle && item.IsVideo) StartVideo(item);
            else if (IsSingle && item.Thumb == null) Big.Show(null);
            InfoName.Text = item.Name;
            InfoName.ToolTip = item.FilePath;
            ShowDetails(item, null);

            // Skip loading while somebody holds down an arrow key.
            await Task.Delay(40);
            if (version != previewVersion) return;
            if (IsDoubletFolder(Path.GetDirectoryName(item.FilePath))) ShowOriginal(item, version, false);
            else if (IsUneditedFolder(Path.GetDirectoryName(item.FilePath))) ShowOriginal(item, version, true);
            BitmapSource image = null;
            ImageDetails details = null;
            string better = null;
            bool playing = IsSingle && item.IsVideo; // the preview is hidden then
            bool whole = IsSingle && Documents.IsDocument(item.FilePath);
            int wantedPage = page, count = 0;
            await Task.Run(delegate
            {
                try
                {
                    if (whole) image = Documents.Page(item.FilePath, wantedPage, PreviewEdge, out count);
                    if (!playing && image == null) image = ImageTools.Load(item.FilePath, PreviewEdge);
                }
                catch (Exception) { }
                details = ImageTools.ReadDetails(item.FilePath);
                if (image == null && item.Kind == MediaKind.Photo) better = FileType.BetterExtension(item.FilePath);
            });
            if (version != previewVersion) return;
            if (whole)
            {
                pages = count;
                page = Math.Max(0, Math.Min(page, count - 1)); // the file may be shorter by now
                if (details != null) details.Pages = count;
                ShowPages();
            }
            Preview.Source = image;
            if (image == null && !playing)
            {
                PreviewHint.Text = item.IsVideo ? "Keine Videovorschau verfügbar" : "Keine Vorschau verfügbar";
                PreviewHint.Visibility = Visibility.Visible;
            }
            else PreviewHint.Text = "Kein Bild ausgewählt";
            if (better != null)
            {
                string real = better.TrimStart('.').ToUpperInvariant();
                FixText.Text = ImageTools.KindOf("x" + better) == MediaKind.Video
                    ? "Diese Datei ist kein Bild, sondern ein Video (" + real + ") mit falscher Endung."
                    : "Dieses Bild hat die falsche Endung. Der Inhalt ist " + real + ".";
                FixButton.Content = "In „" + better + "“ ändern";
                FixButton.Tag = better;
                FixPanel.Visibility = Visibility.Visible;
            }
            if (IsSingle && !item.IsVideo) Big.Show(image);
            // Not if something stopped all videos meanwhile: it is about to move the file.
            if (!IsSingle && RightPanel.Visibility == Visibility.Visible && item.IsVideo && stops == videoStops) StartPreviewVideo(item);

            ShowDetails(item, details);
        }

        async void OnFixExtension(object sender, RoutedEventArgs e)
        {
            if (current == null) return;
            string path = current.FilePath, name = Path.GetFileNameWithoutExtension(path) + (string)FixButton.Tag;
            FixPanel.Visibility = Visibility.Collapsed; // no second click while the file is being renamed
            Operation op = await Run(() => FileOps.Rename(new[] { path }, new[] { name }));
            Finish(op, true);
            ApplySteps(op);
            if (op.Steps.Count == 0) UpdatePreview();
            PhotoGrid.Focus();
        }

        void ShowDetails(PhotoItem item, ImageDetails d)
        {
            List<KeyValuePair<string, string>> rows = new List<KeyValuePair<string, string>>();
            Action<string, string> add = delegate(string k, string v) { rows.Add(new KeyValuePair<string, string>(k, v)); };
            const string format = "dd.MM.yyyy, HH:mm";
            string kind = item.Kind == MediaKind.Video ? "Video" : item.Kind == MediaKind.Other ? "Datei" : ImageTools.IsRaw(item.FilePath) ? "RAW-Foto" : "Foto";
            add("Typ", item.Badge.Length == 0 ? kind : kind + " (" + item.Badge + ")");
            add("Größe", FormatSize(item.Size));
            if (d != null && d.Width > 0) add("Abmessungen", d.Width + " × " + d.Height);
            if (d != null && d.Pages > 0) add("Seiten", d.Pages.ToString());
            if (d != null && d.Taken != null) add("Aufgenommen", d.Taken.Value.ToString(format));
            add("Geändert", item.Modified.ToString(format));
            if (d != null && !string.IsNullOrWhiteSpace(d.Camera)) add("Kamera", d.Camera.Trim());
            add("Ordner", Path.GetFileName(Path.GetDirectoryName(item.FilePath)));
            InfoList.ItemsSource = rows;
        }

        /// <summary>For a file in Doublets: link to the file that was kept. For an iPhone original: link to the edited version.</summary>
        async void ShowOriginal(PhotoItem item, int version, bool edited)
        {
            string root = mainFolder;
            OriginalLabel.Text = edited ? "Bearbeitet" : "Original";
            OriginalLink.ToolTip = (edited ? "Bearbeitete Version" : "Original") + " im Programm anzeigen";
            OriginalLink.Visibility = Visibility.Collapsed;
            OriginalText.Text = "Wird gesucht …";
            OriginalPanel.Visibility = Visibility.Visible;
            string path = await Task.Run(() => edited ? EditedPairs.Find(item.FilePath, root, () => version != previewVersion) : Originals.Find(item.FilePath, root, () => version != previewVersion));
            if (version != previewVersion) return;
            OriginalText.Text = path == null ? "Nicht gefunden" : "";
            OriginalLink.Content = OriginalLink.Tag = path;
            if (path != null && !FileOps.IsInside(path, root)) OriginalLink.ToolTip = "Original im Windows-Explorer zeigen";
            OriginalLink.Visibility = path == null ? Visibility.Collapsed : Visibility.Visible;
        }

        void OnShowOriginal(object sender, RoutedEventArgs e)
        {
            string path = (string)OriginalLink.Tag;
            if (!File.Exists(path)) { ShowToast("Die Datei liegt nicht mehr dort.", false); return; }
            // The reference folder of a duplicate search may be anywhere.
            if (!FileOps.IsInside(path, mainFolder)) { Process.Start("explorer.exe", "/select,\"" + path + "\""); return; }
            // Nothing may hide the file.
            Search.Text = "";
            FilterAll.IsChecked = true;
            FavoritesToggle.IsChecked = OthersToggle.IsChecked = false;
            CameraBox.SelectedIndex = 0;
            ViewGrid.IsChecked = true;
            selectAfterLoad = path;
            OpenFolder(Path.GetDirectoryName(path));
            PhotoGrid.Focus();
        }

        async void OnZoomed(object sender, EventArgs e)
        {
            BitmapSource shown = Big.Source as BitmapSource;
            PhotoItem item = current;
            if (item == null || shown == null || Math.Max(shown.PixelWidth, shown.PixelHeight) < PreviewEdge) return;
            int version = previewVersion, shownPage = page, count;
            if (sharpened == version) return;
            sharpened = version;
            BitmapSource full = null;
            await Task.Run(delegate { try { full = Documents.IsDocument(item.FilePath) ? Documents.Page(item.FilePath, shownPage, 6000, out count) : ImageTools.Load(item.FilePath, FullEdge); } catch (Exception) { } });
            if (full != null && version == previewVersion && Big.Source == shown) Big.Sharpen(full);
        }
        int sharpened;

        static string FormatSize(long bytes)
        {
            if (bytes >= 1L << 30) return (bytes / (double)(1L << 30)).ToString("0.0") + " GB";
            if (bytes >= 1L << 20) return (bytes / (double)(1L << 20)).ToString("0.0") + " MB";
            return Math.Max(1, bytes / 1024) + " KB";
        }

        void UpdateInfo()
        {
            List<PhotoItem> s = Selected();
            bool any = s.Count > 0;
            RotateLeft.IsEnabled = RotateRight.IsEnabled = StraightenButton.IsEnabled = s.Any(p => ImageTools.CanRotate(p.FilePath));
            RenameButton.IsEnabled = ExternalButton.IsEnabled = any;
            GroupSimilar.IsEnabled = current != null && current.Kind == MediaKind.Photo;
            GroupCamera.IsEnabled = ShiftTime.IsEnabled = CanGroupByDate && all.Any(p => p.Kind == MediaKind.Photo);
            GroupDate.IsEnabled = CanGroupByDate && (all.Any(p => p.Kind != MediaKind.Other) || FoldersIn(folder).Any(GroupDateDialog.IsDateFolder));
            UndoButton.IsEnabled = history.Count > 0;
            int at = current == null ? -1 : view.IndexOf(current);
            PreviousButton.IsEnabled = at > 0;
            NextButton.IsEnabled = at >= 0 && at < view.Count - 1;
            if (folder == null) { Status.Text = "Kein Ordner geöffnet"; return; }
            string t = view.Count == 1 ? "1 Datei" : view.Count + " Dateien";
            if (view.Count != all.Count) t += " von " + all.Count;
            if (s.Count > 1) t += "  ·  " + s.Count + " ausgewählt (" + FormatSize(s.Sum(p => p.Size)) + ")";
            else if (s.Count == 1 && IsSingle) t = "Bild " + (view.IndexOf(s[0]) + 1) + " von " + view.Count;
            statusText = t;
            ShowRunning();
        }

        string statusText, statusShown;
        /// <summary>Of the change that runs now, or null while the next one waits.</summary>
        WorkProgress progress;
        readonly DispatcherTimer runningTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(150) };

        /// <summary>The number of files and, during a change, how far it is.</summary>
        void ShowRunning()
        {
            // First, because a long text is cut off at its end beside a message.
            statusShown = (running > 0 ? "Wird ausgeführt … (" + (progress == null ? 0 : progress.Percent) + " %)  ·  " : "") + statusText;
            Status.Text = statusShown;
        }

        // ---------------------------------------------------------------- video

        void StartVideo(PhotoItem item)
        {
            // The first frame can take a moment. Until then the thumbnail is visible behind the player.
            Big.Show(item.Thumb);
            Player.Visibility = PlayerBar.Visibility = Visibility.Visible;
            Player.Open(item.FilePath);
            SetPlaying(true);
        }

        /// <summary>Counts the calls of StopVideo, so that a start prepared before one of them is dropped.</summary>
        int videoStops;

        /// <summary>Stops both players and frees their files.</summary>
        void StopVideo()
        {
            videoStops++;
            StopPreviewVideo();
            if (Player.Source == null) return;
            Player.Close();
            Player.Visibility = PlayerBar.Visibility = Visibility.Collapsed;
            SetPlaying(false);
        }

        /// <summary>In the grid a selected video plays once in the preview, without sound.</summary>
        void StartPreviewVideo(PhotoItem item)
        {
            PreviewPlayer.Opacity = 0;
            PreviewPlayer.Visibility = Visibility.Visible;
            PreviewPlayer.Open(item.FilePath);
        }

        void StopPreviewVideo()
        {
            if (PreviewPlayer.Source == null) return;
            PreviewPlayer.Close();
            PreviewPlayer.Visibility = Visibility.Collapsed;
            PreviewPlay.Visibility = current != null && current.IsVideo ? Visibility.Visible : Visibility.Collapsed;
        }

        void OnPreviewOpened(object sender, EventArgs e)
        {
            if (PreviewPlayer.Source == null) return;
            PreviewPlayer.Opacity = 1;
            PreviewPlay.Visibility = PreviewHint.Visibility = Visibility.Collapsed;
        }
        void OnPreviewEnded(object sender, EventArgs e) { StopPreviewVideo(); }
        void OnPreviewFailed(object sender, EventArgs e) { StopPreviewVideo(); }

        void SetPlaying(bool on)
        {
            playing = on;
            PlayButton.Content = on ? "\uE769" : "\uE768";
            if (on) playTimer.Start(); else playTimer.Stop();
        }

        void ShowPlayTime()
        {
            if (Player.Length == TimeSpan.Zero) return;
            seeking = true;
            Seek.Maximum = Player.Length.TotalSeconds; // VLC knows it only after the first picture
            Seek.Value = Player.Position.TotalSeconds;
            seeking = false;
            PlayTime.Text = Player.Position.ToString(@"m\:ss") + " / " + Player.Length.ToString(@"m\:ss");
        }

        void OnMediaOpened(object sender, EventArgs e)
        {
            if (Player.Source == null) return;
            Big.Show(null);
            ShowPlayTime();
        }
        void OnMediaEnded(object sender, EventArgs e) { Player.Position = TimeSpan.Zero; Player.Pause(); SetPlaying(false); ShowPlayTime(); }
        void OnMediaFailed(object sender, EventArgs e) { if (Player.Source != null) ShowVideoFailed(); }

        void ShowVideoFailed()
        {
            StopVideo();
            if (current != null) Big.Show(current.Thumb);
            bool hevc = current != null && VideoFile.IsHevc(current.FilePath);
            VideoFailedText.Text = hevc
                ? "Dieses Video ist im Format HEVC (H.265) aufgenommen. Dafür fehlt Windows die „HEVC-Videoerweiterung“ aus dem Microsoft Store. Mit einem installierten VLC (64 Bit) geht es auch ohne. Die Datei ist in Ordnung."
                : "Windows kann dieses Videoformat hier nicht abspielen.";
            StoreButton.Visibility = hevc ? Visibility.Visible : Visibility.Collapsed;
            VideoFailed.Visibility = Visibility.Visible;
        }
        void OnStore(object sender, RoutedEventArgs e)
        {
            try { Process.Start("ms-windows-store://pdp/?ProductId=9NMZLZ57R3T7"); }
            catch (System.ComponentModel.Win32Exception ex) { ShowToast("Öffnen nicht möglich: " + ex.Message, false); }
        }
        void OnPlayPause(object sender, RoutedEventArgs e) { if (playing) Player.Pause(); else Player.Play(); SetPlaying(!playing); }
        /// <summary>A click anywhere on the video works like the play button. On pictures the click belongs to the zoom.</summary>
        void OnVideoClick(object sender, MouseButtonEventArgs e)
        {
            if (Player.Source == null) return;
            OnPlayPause(null, null);
            e.Handled = true;
        }
        void OnMute(object sender, RoutedEventArgs e) { Player.IsMuted = !Player.IsMuted; MuteButton.Content = Player.IsMuted ? "\uE74F" : "\uE767"; }

        static readonly double[] speeds = { 0.25, 0.5, 1, 1.5, 2, 3, 4 };
        static string SpeedText(double speed) { return speed.ToString("0.##", System.Globalization.CultureInfo.GetCultureInfo("de-DE")) + "×"; }

        /// <summary>For this video and all that follow, until the program is closed. The preview beside the grid always runs at normal speed.</summary>
        void SetSpeed(double speed)
        {
            Player.Speed = speed;
            SpeedButton.Content = SpeedText(speed);
            SpeedButton.Foreground = (Brush)FindResource(speed == 1 ? "Text" : "Accent");
        }

        void StepSpeed(int step) { SetSpeed(speeds[Math.Max(0, Math.Min(speeds.Length - 1, Array.IndexOf(speeds, Player.Speed) + step))]); }

        void OnSpeed(object sender, RoutedEventArgs e)
        {
            ContextMenu m = new ContextMenu { PlacementTarget = SpeedButton, Placement = System.Windows.Controls.Primitives.PlacementMode.Top };
            foreach (double s in speeds.Reverse())
            {
                double speed = s;
                AddMenu(m, SpeedText(s) + (s == 1 ? " (normal)" : ""), s == Player.Speed ? "✓" : "", true, delegate { SetSpeed(speed); });
            }
            // Otherwise the space key would press the button again.
            m.Closed += delegate { PhotoGrid.Focus(); };
            m.IsOpen = true;
        }

        void OnSeek(object sender, RoutedPropertyChangedEventArgs<double> e) { if (!seeking) Player.Position = TimeSpan.FromSeconds(Seek.Value); }

        // ---------------------------------------------------------------- file operations

        /// <summary>Runs one change after another. Returns null only if the work itself failed unexpectedly.</summary>
        async Task<Operation> Run(Func<Operation> work)
        {
            running++;
            UpdateInfo();
            runningTimer.Start();
            await gate.WaitAsync();
            WorkProgress mine = progress = new WorkProgress();
            try { return await Task.Run(() => VideoFrames.Without(() => mine.Run(work))); }
            finally
            {
                progress = null;
                gate.Release();
                running--;
                if (running == 0) runningTimer.Stop();
                if (closeWhenDone && running == 0) { DispatcherOperation ignored = Dispatcher.BeginInvoke(new Action(Close)); }
            }
        }

        /// <summary>A finished folder that gets new files is not finished any more. Only files directly in it count, not renamed ones.</summary>
        void ReopenFolders(Operation op)
        {
            if (settings.DoneFolders.Count == 0) return;
            HashSet<string> done = new HashSet<string>(settings.DoneFolders, StringComparer.OrdinalIgnoreCase);
            // A dissolved folder: the one above stays finished only if both were, whatever was inside.
            HashSet<string> above = new HashSet<string>(op.Dissolved.Select(p => Path.GetDirectoryName(p)), StringComparer.OrdinalIgnoreCase);
            foreach (string p in op.Dissolved) if (!done.Contains(p) && done.Remove(Path.GetDirectoryName(p))) op.Reopened.Add(Path.GetDirectoryName(p));
            foreach (Step s in op.Steps.Where(s => !s.IsFolder && !s.StaysThere))
            {
                string to = Path.GetDirectoryName(s.To);
                if (above.Contains(to)) continue;
                // With several functions in one go a file may already be somewhere else again.
                if (!done.Contains(to) || FileOps.Same(to, Path.GetDirectoryName(s.From)) || !File.Exists(s.To)) continue;
                done.Remove(to);
                op.Reopened.Add(to);
            }
            if (op.Reopened.Count == 0) return;
            settings.DoneFolders.RemoveAll(p => !done.Contains(p));
            SaveSettings();
        }

        void Finish(Operation op, bool undoable)
        {
            if (undoable && op.Steps.Count > 0) { ReopenFolders(op); history.Push(op); if (!redoing) undone.Clear(); }
            Favorites.Refresh();
            foreach (PhotoItem p in all) p.FavoriteChanged();
            UpdateFavoritesView();
            SyncTree();
            UpdateSearchButtons();
            string text = op.Label;
            if (op.Errors.Count > 0)
                text = (op.Steps.Count > 0 ? op.Label + "\n" : "") + "Nicht möglich:\n" + string.Join("\n", op.Errors.Take(3)) + (op.Errors.Count > 3 ? "\n… und " + (op.Errors.Count - 3) + " weitere" : "");
            if (op.Steps.Count > 0 || op.Errors.Count > 0) ShowToast(text, undoable && op.Steps.Count > 0);
            UpdateInfo();
        }

        public Task MoveSelected(string targetFolder, string targetName) { return MoveItems(Selected(), targetFolder, targetName); }

        readonly HashSet<string> starring = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        /// <summary>Copies to _BestOf. If all are favourites already, their copies go to __ToDelete.</summary>
        async Task ToggleFavorite(List<PhotoItem> items)
        {
            // A second key press while the copy is still being made must not create another one.
            items = items.Where(p => !starring.Contains(p.FilePath)).ToList();
            if (items.Count == 0) return;
            // A mixed selection only adds the missing ones.
            List<PhotoItem> add = items.Where(p => !p.IsFavorite).ToList();
            if (add.Count == 0 && FileOps.Same(folder, Favorites.Folder))
            {
                await MoveItems(items, RejectPath, RejectName, false);
                return;
            }
            List<string> paths = (add.Count > 0 ? add : items).Select(p => p.FilePath).ToList();
            string what = paths.Count == 1 ? "„" + Path.GetFileName(paths[0]) + "“" : paths.Count + " Dateien";
            foreach (string p in paths) starring.Add(p);
            try
            {
                Operation op;
                if (add.Count > 0) op = await Run(() => FileOps.CopyTo(paths, Favorites.Folder, what + " nach „" + FavoriteName + "“ kopiert"));
                else
                {
                    List<string> copies = items.SelectMany(p => Favorites.CopiesOf(p)).Distinct().ToList();
                    string target = RejectPath;
                    op = await Run(() => FileOps.MoveTo(copies, target, what + " ist kein Favorit mehr, Kopie nach „" + RejectName + "“ verschoben"));
                    if (paths.Count > 1) op.Label = op.Label.Replace(" ist kein Favorit mehr, Kopie", " sind keine Favoriten mehr, Kopien");
                }
                Finish(op, true);
            }
            finally { foreach (string p in paths) starring.Remove(p); }
        }

        async void OnStar(object sender, RoutedEventArgs e)
        {
            e.Handled = true;
            PhotoItem p = ((FrameworkElement)sender).DataContext as PhotoItem;
            if (p != null && view.Contains(p)) await ToggleFavorite(new List<PhotoItem> { p });
        }

        /// <summary>True if there is no favourite among the files or the user wants to delete them anyway.</summary>
        bool ConfirmFavorites(List<PhotoItem> items)
        {
            int n = items.Count(p => p.IsFavorite);
            if (n == 0) return true;
            bool one = items.Count == 1;
            string who = one ? "„" + items[0].Name + "“ ist ein Favorit." : n == items.Count ? "Alle " + n + " ausgewählten Dateien sind Favoriten." : "Unter den " + items.Count + " ausgewählten Dateien " + (n == 1 ? "ist 1 Favorit." : "sind " + n + " Favoriten.");
            string what = FileOps.Same(folder, Favorites.Folder)
                ? (one ? "Die Kopie kommt" : "Die Kopien kommen") + " aus „" + FavoriteName + "“ nach „" + RejectName + "“. " + (one ? "Das Original bleibt, wo es ist." : "Die Originale bleiben, wo sie sind.")
                : (one ? "Die Datei kommt" : "Alle ausgewählten Dateien kommen") + " nach „" + RejectName + "“, und Favoriten verschwinden auch aus „" + FavoriteName + "“.";
            return AskFavorites(n, who + "\n\n" + what);
        }

        /// <summary>The same for whole folders.</summary>
        bool ConfirmFavoritesIn(List<string> folders)
        {
            folders = folders.Where(p => !FileOps.IsInside(p, RejectPath)).ToList();
            int n = Favorites.CountBelow(folders);
            if (n == 0) return true;
            string where = folders.Count == 1 ? "Im Ordner „" + Path.GetFileName(folders[0]) + "“ " : "In den ausgewählten Ordnern ";
            return AskFavorites(n, where + (n == 1 ? "liegt 1 Favorit." : "liegen " + n + " Favoriten.") + "\n\n" + (folders.Count == 1 ? "Der Ordner kommt" : "Die Ordner kommen") + " mit allem darin nach „" + RejectName + "“.");
        }

        bool AskFavorites(int count, string text)
        {
            bool sure = new ConfirmDialog(count == 1 ? "Favorit löschen?" : count + " Favoriten löschen?", text + " Strg+Z holt alles zurück.", "Löschen", yesIsDefault: true) { Owner = this }.ShowDialog() == true;
            PhotoGrid.Focus();
            return sure;
        }

        /// <summary>ask: deleting favourites needs a confirmation. Not for the star itself.</summary>
        async Task MoveItems(List<PhotoItem> items, string targetFolder, string targetName, bool ask = true)
        {
            if (items.Count == 0) { ShowToast("Keine Datei ausgewählt.", false); return; }
            items = items.Where(p => !FileOps.Same(Path.GetDirectoryName(p.FilePath), targetFolder.TrimEnd('\\'))).ToList();
            // Files in a deleted folder stay with it.
            if (FileOps.Same(targetFolder, RejectPath)) items = items.Where(p => !FileOps.IsInside(p.FilePath, RejectPath)).ToList();
            if (items.Count == 0) { ShowToast("Liegt schon in „" + targetName + "“.", false); return; }
            if (ask && FileOps.Same(targetFolder, RejectPath) && !ConfirmFavorites(items)) return;
            string started = folder;
            StopVideo();
            // Remove the pictures at once so that sorting never has to wait for the disk.
            int index = view.IndexOf(items[0]);
            HashSet<PhotoItem> gone = new HashSet<PhotoItem>(items);
            List<string> rest = Selected().Where(p => !gone.Contains(p)).Select(p => p.FilePath).ToList();
            all.RemoveAll(gone.Contains);
            // Starring an unselected picture must not jump back to the selection.
            keepScroll = rest.Count > 0;
            ApplyView(rest, index);
            keepScroll = false;

            string label = (items.Count == 1 ? "„" + items[0].Name + "“" : items.Count + " Dateien") + " nach „" + targetName + "“ verschoben";
            List<string> paths = items.Select(p => p.FilePath).ToList();
            // A deleted favourite is none any more. If the same picture is here twice, the other one keeps the star.
            bool deleted = FileOps.Same(targetFolder, RejectPath) && !FileOps.Same(started, Favorites.Folder);
            HashSet<string> keep = new HashSet<string>(deleted ? all.SelectMany(p => Favorites.CopiesOf(p)) : new string[0], StringComparer.OrdinalIgnoreCase);
            Operation op = await Run(delegate
            {
                // The favourites are compared byte by byte, that takes longer than moving.
                Operation done = WorkProgress.Part(0, deleted ? 0.3 : 1, () => FileOps.MoveTo(paths, targetFolder, label));
                if (deleted) { Favorites.Refresh(); WorkProgress.Part(0.3, 1, delegate { FileOps.RemoveFavorites(done, targetFolder, keep); return 0; }); }
                return done;
            });
            Finish(op, true);
            if (FileOps.Same(started, folder))
            {
                // Bring back what is still in scope: failed files and moves within the shown folders.
                HashSet<string> moved = new HashSet<string>(op.Steps.Select(s => s.From), StringComparer.OrdinalIgnoreCase);
                List<string> back = paths.Where(p => !moved.Contains(p)).Concat(op.Steps.Select(s => s.To)).ToList();
                if (AddFiles(back)) ReapplyView();
            }
        }

        async void OnRestore(object sender, RoutedEventArgs e) { await RestoreSelected(); }

        /// <summary>From __ToDelete back to where the files were before.</summary>
        async Task RestoreSelected()
        {
            List<PhotoItem> items = Selected();
            if (items.Count == 0) return;
            string started = folder;
            StopVideo();
            int index = view.IndexOf(items[0]);
            all.RemoveAll(new HashSet<PhotoItem>(items).Contains);
            ApplyView(null, index);
            List<string> paths = items.Select(p => p.FilePath).ToList();
            Operation op = await Run(() => FileOps.Restore(paths));
            Finish(op, true);
            // Files that could not be restored are still here.
            if (FileOps.Same(started, folder) && AddFiles(paths)) ReapplyView();
        }

        /// <summary>Adds existing files that belong into the current list.</summary>
        bool AddFiles(IEnumerable<string> paths)
        {
            bool added = false;
            HashSet<string> known = new HashSet<string>(all.Select(p => p.FilePath), StringComparer.OrdinalIgnoreCase);
            foreach (string p in paths)
            {
                if (known.Contains(p) || !File.Exists(p)) continue;
                if (!InScope(p)) continue;
                PhotoItem item = new PhotoItem(new FileInfo(p));
                if (NeedsDates) ReadTaken(item);
                all.Add(item);
                added = true;
            }
            return added;
        }

        bool InScope(string p) { return folder != null && FileOps.Same(Path.GetDirectoryName(p), folder.TrimEnd('\\')); }

        // ---------------------------------------------------------------- tidy up the open folder

        /// <summary>A folder that already has this name is used itself.</summary>
        string TidyFolder(string name)
        {
            return name == OtherName ? Path.Combine(RejectPath, name) : Below(FunctionRoot, name);
        }

        static bool BelongsTo(string name, string path)
        {
            if (name == "_Videos") return ImageTools.KindOf(path) == MediaKind.Video;
            if (name == "_RAW") return ImageTools.IsRaw(path);
            return ImageTools.KindOf(path) == MediaKind.Other;
        }

        /// <summary>Files that still have to be moved. Files below the destination stay where they are.</summary>
        static List<string> TidyFiles(string name, string target, bool targetIsRoot, IEnumerable<string> paths)
        {
            return paths.Where(p => BelongsTo(name, p) &&
                !(targetIsRoot ? FileOps.Same(Path.GetDirectoryName(p), target.TrimEnd('\\')) : FileOps.IsInside(p, target))).ToList();
        }

        void UpdateTidy()
        {
            List<string> paths = all.Select(p => p.FilePath).ToList();
            UpdateSearchButtons();
            UpdateFlatten();
            FixVideos.IsEnabled = folder != null && paths.Any(p => ImageTools.KindOf(p) == MediaKind.Photo);
            SortUnedited.IsEnabled = folder != null && !IsSortedOut(folder) && EditedPairs.In(paths).Count > 0;
            SplitForeign.IsEnabled = CanSplitForeign && paths.Any(p => ImageTools.KindOf(p) == MediaKind.Photo);
            ShowTidy(TidyVideos, "_Videos", paths);
            ShowTidy(TidyRaw, "_RAW", paths);
            ShowTidy(TidyOther, OtherName, paths);
        }

        void ShowTidy(Button button, string name, List<string> paths)
        {
            string target = folder == null ? null : TidyFolder(name);
            int n = folder == null ? 0 : TidyFiles(name, target, FileOps.Same(target, folder), paths).Count;
            button.Tag = name;
            button.IsEnabled = n > 0;
            string what = name == "_Videos" ? "Videos" : name == "_RAW" ? "RAW-Dateien" : "Dateien, die weder Bild noch Video sind,";
            button.ToolTip = new Controls.Tip { Title = name == "_Videos" ? "Videos" : name == "_RAW" ? "RAW" : "Sonstige Dateien",
                Text = "Verschiebt alle " + what + " aus dem gewählten Ordner nach „" + (name == OtherName ? RejectName + "\\" + name : name) + "“ im Hauptordner. Unterordner bleiben, wie sie sind."
                    + (folder == null || BaseFolder == null ? "" : "\nZurzeit: " + (n == 1 ? "1 Datei" : n + " Dateien")) + "\nStrg+Z macht es rückgängig." };
        }

        // ---------------------------------------------------------------- similar pictures

        CancellationTokenSource searching;
        /// <summary>The search is about the main folder, so it goes on when another folder is opened.</summary>
        bool searchesMain;

        void CancelSearch() { if (searching != null) searching.Cancel(); }
        void OnCancelWork(object sender, RoutedEventArgs e)
        {
            CancelSearch();
            if (initializing != null) initializing.Cancel();
            PhotoGrid.Focus();
        }

        System.Windows.Controls.Primitives.ToggleButton[] Sections { get { return new[] { FolderHead, MainHead, ReferenceHead }; } }

        void OnLeftSize(object sender, SizeChangedEventArgs e)
        {
            // Rounding can change the size by a pixel during the animation, that must not end it.
            if (foldingTree != null && Math.Abs(e.NewSize.Height - e.PreviousSize.Height) < 2) return;
            ArrangeSections();
        }

        /// <summary>Height of all lines of the folder tree together.</summary>
        double treeContent;

        /// <summary>Height for the contents of the tree and the main functions together: without the headings and the reference functions.</summary>
        double SharedHeight
        {
            get
            {
                double reference = ReferenceSection.Visibility == Visibility.Visible ? ReferenceSection.ActualHeight : 0;
                // 1 is the line above the functions.
                return LeftPanel.ActualHeight - FolderHead.Height - MainHead.Height - ReferenceHead.Height - reference - 1;
            }
        }

        /// <summary>
        /// The most the list of the main functions may take. With a closed tree that is everything. Otherwise both take what they need, and if
        /// that is too much, each may have at least half. The one that needs less leaves the rest to the other.
        /// </summary>
        double MainLimit(bool treeOpen)
        {
            double shared = SharedHeight;
            // 20 is the padding of the tree.
            return Math.Max(SectionMinimum, Math.Floor(treeOpen ? Math.Max(shared / 2, shared - Math.Max(SectionMinimum, treeContent + 20)) : shared));
        }

        /// <summary>Every open section is as high as its content. If the side is too low for all of them, their contents scroll.</summary>
        void ArrangeSections()
        {
            // Ends a running animation, this is its final state.
            foldingTree = null;
            BeginAnimation(TreeHeightProperty, null);
            bool open = FolderHead.IsChecked == true;
            FolderRow.Height = open ? new GridLength(1, GridUnitType.Star) : new GridLength(0);
            // Something has to take the space left over: without it the rounding of WPF makes every row one pixel higher.
            RestRow.Height = open ? new GridLength(0) : new GridLength(1, GridUnitType.Star);
            // Closed headings follow each other without a gap, like those of the functions.
            FunctionsBorder.BorderThickness = new Thickness(0, open ? 1 : 0, 0, 0);
            // Nothing in the closed section may get the keyboard focus.
            Tree.IsTabStop = open;
            KeyboardNavigation.SetTabNavigation(Tree, open ? KeyboardNavigationMode.Once : KeyboardNavigationMode.None);
            MainScroll.MaxHeight = MainLimit(open);
            Functions.MaxHeight = Math.Max(120, LeftPanel.ActualHeight - FolderHead.Height - (open ? SectionMinimum : 0));
        }

        /// <summary>At its end the list hands the wheel on, for a window so low that the functions as a whole have to scroll.</summary>
        void OnMainWheel(object sender, MouseWheelEventArgs e)
        {
            if (e.Delta > 0 ? MainScroll.VerticalOffset > 0 : MainScroll.VerticalOffset < MainScroll.ScrollableHeight) return;
            Functions.ScrollToVerticalOffset(Functions.VerticalOffset - e.Delta / 2.0);
            e.Handled = true;
        }

        /// <summary>An open folder tree and the list of the main functions never get lower than this.</summary>
        const double SectionMinimum = 80;

        static DoubleAnimation FoldTo(double from, double to)
        {
            return new DoubleAnimation(from, to, TimeSpan.FromMilliseconds(200)) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseInOut } };
        }

        /// <summary>Opens or closes a section of functions. A click during the animation turns it around from where it is.</summary>
        void Fold(Border section, bool open)
        {
            double from = section.IsVisible ? section.ActualHeight : 0, to = 0;
            section.BeginAnimation(HeightProperty, null);
            section.Visibility = Visibility.Visible;
            // While it folds everything is too high, that is no reason for a scroll bar.
            if (section == MainSection && MainScroll.ScrollableHeight == 0) MainScroll.VerticalScrollBarVisibility = ScrollBarVisibility.Hidden;
            if (open)
            {
                section.Measure(new Size(LeftPanel.ActualWidth, double.PositiveInfinity));
                to = section.DesiredSize.Height;
            }
            DoubleAnimation a = FoldTo(from, to);
            section.Tag = a;
            a.Completed += delegate
            {
                if (section.Tag != a) return;
                section.Visibility = open ? Visibility.Visible : Visibility.Collapsed;
                section.BeginAnimation(HeightProperty, null); // back to the height of the content
                if (section == MainSection) MainScroll.VerticalScrollBarVisibility = ScrollBarVisibility.Auto;
            };
            section.BeginAnimation(HeightProperty, a);
        }

        /// <summary>The height of a grid row cannot be animated directly, so this number is and the row follows it.</summary>
        static readonly DependencyProperty TreeHeightProperty = DependencyProperty.Register("TreeHeight", typeof(double), typeof(MainWindow),
            new PropertyMetadata(0.0, delegate(DependencyObject d, DependencyPropertyChangedEventArgs e) { ((MainWindow)d).ShowTreeHeight((double)e.NewValue); }));

        /// <summary>The running animation of the folder section, or null.</summary>
        DoubleAnimation foldingTree;

        void ShowTreeHeight(double height)
        {
            if (foldingTree == null) return;
            FolderRow.Height = new GridLength(height);
            // 1 is the line above the functions. Without it the side would be too high.
            Functions.MaxHeight = Math.Max(120, LeftPanel.ActualHeight - FolderHead.Height - height - 1);
            MainScroll.MaxHeight = Math.Max(SectionMinimum, SharedHeight - height);
        }

        void FoldTree()
        {
            bool open = FolderHead.IsChecked == true;
            double from = FolderRow.ActualHeight, main = MainHead.IsChecked == true ? Math.Min(MainLimit(true), MainScroll.ExtentHeight) : 0;
            double to = open ? Math.Max(SectionMinimum, SharedHeight - main) : 0;
            DoubleAnimation a = FoldTo(from, to);
            a.Completed += delegate { if (foldingTree == a) ArrangeSections(); };
            foldingTree = a;
            RestRow.Height = new GridLength(1, GridUnitType.Star);
            if (open) FunctionsBorder.BorderThickness = new Thickness(0, 1, 0, 0);
            BeginAnimation(TreeHeightProperty, a);
        }

        void OnSection(object sender, RoutedEventArgs e)
        {
            settings.ClosedSections = Sections.Where(s => s.IsChecked != true).Select(s => s.Name).ToList();
            if (sender == FolderHead) FoldTree();
            else Fold(sender == MainHead ? MainSection : ReferenceSection, ((System.Windows.Controls.Primitives.ToggleButton)sender).IsChecked == true);
            SaveSettings();
            PhotoGrid.Focus();
        }

        /// <summary>
        /// No function works without a marked main folder. If there is none, this asks for one, marks it and waits until the folder is read again.
        /// If the open folder is outside the main folder, this asks whether another one should be the main folder.
        /// </summary>
        /// <returns>False if the user cancelled or if the function has nothing to do there.</returns>
        async Task<bool> EnsureBase(Button function)
        {
            string present = BaseFolder;
            if (present != null && (folder == null || FileOps.IsInside(folder, present))) return true;
            if (folder == null || searching != null || initializing != null) return false;
            // The folder to compare with must stay outside.
            string reference = function == FindInReference ? settings.ReferenceFolder : null;
            Func<string, bool> fits = p => !IsSpecial(Path.GetFileName(p)) && !IsSortedOut(p) && (reference == null || !FileOps.IsInside(p, reference));
            string top = fits(mainFolder) ? mainFolder : null, open = !FileOps.Same(folder, mainFolder) && fits(folder) ? folder : null;
            if (present == null && top == null && open == null) { ShowToast("Dieser Ordner kann kein Hauptordner sein. Wähle einen anderen und drücke H.", false); return false; }
            BaseDialog dlg = new BaseDialog(((Controls.Tip)function.ToolTip).Title, top, open) { Owner = this };
            if (present != null)
            {
                string above = FileOps.Same(folder, mainFolder) ? null : Path.GetDirectoryName(folder);
                if (above != null && (FileOps.Same(above, mainFolder) || !fits(above))) above = null;
                dlg.AskToChange(((Controls.Tip)function.ToolTip).Title, present, folder, above);
            }
            bool ok = dlg.ShowDialog() == true;
            PhotoGrid.Focus();
            if (!ok) return false;
            if (dlg.Chosen == null) return true;
            selectAfterLoad = current == null ? null : current.FilePath;
            MarkBase(dlg.Chosen);
            string name = Path.GetFileName(dlg.Chosen.TrimEnd('\\'));
            if (name.Length == 0) name = dlg.Chosen;
            Task seen;
            do { seen = loading; await seen; } while (seen != loading);
            if (BaseFolder == null) return false;
            ShowToast("Hauptordner: " + name + (function.IsEnabled ? "" : ". Diese Funktion hat hier nichts zu tun."), false);
            return function.IsEnabled;
        }

        void UpdateSearchButtons()
        {
            // Without a main folder they ask for one. Whether there is something to do depends on the answer.
            string root = BaseFolder;
            BaseHint.Visibility = mainFolder != null && root == null ? Visibility.Visible : Visibility.Collapsed;
            Initializer.IsEnabled = searching == null && initializing == null && folder != null;
            string reference = settings.ReferenceFolder;
            ShowReference();
            // Whether it exists is checked when the search starts: a drive that is off would hold up the window here.
            FindInReference.IsEnabled = Initializer.IsEnabled && reference != null && (root == null || !FileOps.IsInside(root, reference));
            string raw = root == null ? null : TidyFolder("_RAW");
            // With _RAW as the main folder no picture could be found.
            CleanRaw.IsEnabled = Initializer.IsEnabled && (root == null || !FileOps.Same(raw, root) && Directory.Exists(raw));
            Finalizer.IsEnabled = CleanRaw.IsEnabled || (Initializer.IsEnabled && Directory.Exists(RejectPath));
            FindDuplicates.IsEnabled = Initializer.IsEnabled && folder != null && (all.Count > 1 || FolderNode.SubFolders(folder).Any()) && !IsSortedOut(folder);
        }

        /// <summary>Searches the open folder and everything below. Keeps the oldest of all files with exactly the same content, the others go to Doublets.</summary>
        async void OnFindDuplicates(object sender, RoutedEventArgs e)
        {
            PhotoGrid.Focus();
            if (!await EnsureBase(FindDuplicates)) return;
            if (folder == null || searching != null || initializing != null) return;
            string root = folder;
            bool sure = new Dialogs.ConfirmDialog("Doubletten-Cleanup starten?",
                "Das Programm sucht im gewählten Ordner und in allen Unterordnern nach Dateien mit exakt gleichem Inhalt. Eine bleibt jeweils, die anderen kommen nach „" + Path.Combine(RejectName, DoubletName) + "“.\n\nStrg+Z macht es rückgängig.",
                "Ja", "Nein", true) { Owner = this }.ShowDialog() == true;
            PhotoGrid.Focus();
            if (!sure) return;
            await SearchDuplicates(stop => new DuplicateSearch(DuplicateSearch.FilesBelow(root, stop), stop), () => FileOps.Same(folder, root), "Keine Doubletten gefunden.");
        }



        async void OnFindInReference(object sender, RoutedEventArgs e)
        {
            PhotoGrid.Focus();
            if (settings.ReferenceFolder == null || !await EnsureBase(FindInReference)) return;
            StopVideo();
            await SearchReference(settings.ReferenceFolder);
        }

        /// <summary>Only one folder is the reference, in the open tree or anywhere else. null removes the mark.</summary>
        public void MarkReference(string path)
        {
            string problem = path == null ? null : DuplicateSearch.ReferenceProblem(path, BaseFolder);
            if (problem != null) { ShowToast(problem, false); return; }
            settings.ReferenceFolder = path;
            SaveSettings();
            ShowToast(path == null ? "Referenzordner-Markierung entfernt." : "Referenzordner: " + path, false);
            UpdateSearchButtons();
            ShowKeys();
        }

        bool IsReference(string path) { return settings.ReferenceFolder != null && FileOps.Same(path.TrimEnd('\\'), settings.ReferenceFolder.TrimEnd('\\')); }

        /// <summary>Folder names with a function and sorted out files are no reference.</summary>
        bool CanBeReference(string path) { return !IsSpecial(Path.GetFileName(path)) && !IsSortedOut(path); }

        /// <summary>The reference folder can be outside the open tree. Then only this tells which one it is.</summary>
        void ShowReference()
        {
            string path = settings.ReferenceFolder;
            FindInReference.ToolTip = new Controls.Tip { Title = "Doubletten im Referenzordner", Text = "Dateien im Hauptordner, die es im Referenzordner schon gibt, kommen nach „__ToDelete\\Doublets“.\nDer Referenzordner bleibt unverändert. Strg+Z macht es rückgängig.\nReferenzordner: " + (path ?? "noch keiner bestimmt (Ordner anklicken und R drücken)") };
        }


        /// <summary>Moves all files of the main folder to Doublets that also exist in the reference folder. The reference folder is only read.</summary>
        public async Task SearchReference(string reference)
        {
            string root = BaseFolder;
            if (root == null || searching != null || initializing != null) return;
            string problem = DuplicateSearch.ReferenceProblem(reference, root);
            if (problem != null) { ShowToast(problem, false); return; }
            searchesMain = true;
            try
            {
                await SearchDuplicates(
                    stop => new DuplicateSearch(DuplicateSearch.FilesBelow(root, stop).Where(f => !FileOps.IsInside(f, reference)), DuplicateSearch.FilesBelow(reference, stop, true), stop),
                    () => FileOps.Same(BaseFolder, root), "Keine Datei im Hauptordner kommt im Referenzordner vor.");
            }
            finally { searchesMain = false; }
        }

        /// <summary>Shows the progress and moves what was found, unless the search was cancelled or is no longer wanted.</summary>
        async Task SearchDuplicates(Func<Func<bool>, DuplicateSearch> prepare, Func<bool> stillWanted, string nothing)
        {
            string target = DoubletPath;
            CancellationTokenSource cancel = searching = new CancellationTokenSource();
            UpdateSearchButtons();
            DuplicateSearch search = null;
            WorkText.Text = "Doubletten werden gesucht …";
            WorkBar.Maximum = 1;
            WorkBar.Value = 0;
            WorkPanel.Visibility = Visibility.Visible;
            DispatcherTimer timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(150) };
            timer.Tick += delegate
            {
                DuplicateSearch s = search;
                if (s == null) return;
                WorkBar.Value = s.Progress;
                WorkText.Text = "Doubletten werden gesucht: " + s.Done + " von " + s.Count + " Dateien mit gleicher Größe verglichen";
            };
            timer.Start();
            try
            {
                await Task.Run(delegate
                {
                    DuplicateSearch s = prepare(() => cancel.IsCancellationRequested);
                    search = s;
                    s.Run();
                });
            }
            finally
            {
                timer.Stop();
                searching = null;
                WorkPanel.Visibility = Visibility.Collapsed;
                UpdateSearchButtons();
            }
            if (cancel.IsCancellationRequested || !stillWanted()) return;
            string unread = search.Unreadable > 0 ? "\n" + search.Unreadable + (search.Unreadable == 1 ? " Datei konnte" : " Dateien konnten") + " nicht gelesen werden." : "";
            if (search.Groups == 0)
            {
                ShowToast(nothing + unread, false);
                return;
            }
            int version = scanVersion;
            StopVideo();
            Operation op = await Run(delegate
            {
                Operation done = MoveDuplicates(search, target);
                done.Label += unread;
                return done;
            });
            Finish(op, true);
            AfterTidy(op, version);
        }

        static Operation MoveDuplicates(DuplicateSearch search, string target)
        {
            return MoveDuplicates(search.Superfluous(), target);
        }

        /// <summary>kept: each superfluous file with the file that stays.</summary>
        static Operation MoveDuplicates(Dictionary<string, string> kept, string target)
        {
            Operation done = FileOps.MoveTo(kept.Keys.ToList(), target, "");
            done.Label = (done.Steps.Count == 1 ? "1 Doublette" : done.Steps.Count + " Doubletten") + " nach „" + Path.Combine(RejectName, DoubletName) + "“ verschoben";
            // Without the list the original is found by its content.
            try { Originals.Add(done.Steps.Select(s => new KeyValuePair<string, string>(s.To, kept[s.From]))); }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
            return done;
        }

        /// <summary>Videos that are named like pictures get their real extension.</summary>
        async void OnFixVideos(object sender, RoutedEventArgs e)
        {
            PhotoGrid.Focus();
            if (!await EnsureBase(FixVideos) || folder == null) return;
            string root = folder;
            int version = scanVersion;
            StopVideo();
            Operation op = await Run(() => FixVideosIn(root, () => false));
            Finish(op, true);
            if (op.Steps.Count == 0 && op.Errors.Count == 0) ShowToast(op.Label, false);
            AfterTidy(op, version);
        }

        static Operation FixVideosIn(string root, Func<bool> stop)
        {
            List<string> files = new List<string>(), names = new List<string>();
            Operation failed = new Operation { Label = "JPG-Videos" };
            try
            {
                List<string> all = Scan(root).Select(p => p.FilePath).ToList();
                int seen = 0;
                foreach (string path in all)
                {
                    WorkProgress.At(seen++, all.Count + all.Count / 10);
                    if (stop()) return failed;
                    string ext = FileType.VideoExtension(path);
                    if (ext == null) continue;
                    files.Add(path);
                    names.Add(Path.GetFileNameWithoutExtension(path) + ext);
                }
            }
            catch (Exception ex) { failed.Errors.Add(ex.Message); return failed; }
            Operation done = WorkProgress.Part(0.9, 1, () => FileOps.Rename(files, names));
            int n = done.Steps.Count;
            done.Label = n == 0 ? "Keine Videos mit Bild-Endung gefunden." : n == 1 ? "1 Video hat jetzt die richtige Endung: " + Path.GetFileName(done.Steps[0].To) : n + " Videos haben jetzt die richtige Endung";
            return done;
        }

        /// <summary>Moves IMG_1234 away if the edited IMG_E1234 is in the same folder.</summary>
        async void OnSortUnedited(object sender, RoutedEventArgs e)
        {
            PhotoGrid.Focus();
            if (!await EnsureBase(SortUnedited) || folder == null) return;
            string root = folder, target = UneditedPath;
            int version = scanVersion;
            StopVideo();
            Operation op = await Run(() => SortUneditedIn(root, target));
            Finish(op, true);
            if (op.Steps.Count == 0 && op.Errors.Count == 0) ShowToast(op.Label, false);
            AfterTidy(op, version);
        }

        static Operation SortUneditedIn(string root, string target)
        {
            // Read the folder again: files may have been added or moved since it was opened.
            List<KeyValuePair<string, string>> pairs;
            Operation failed = new Operation { Label = UneditedName };
            try { pairs = EditedPairs.In(Scan(root).Select(p => p.FilePath)); }
            catch (Exception ex) { failed.Errors.Add(ex.Message); return failed; }
            Dictionary<string, string> edited = WorkProgress.Part(0, 0.8, () => WorkProgress.Each(pairs).Where(p => EditedPairs.Fits(p.Key, p.Value)).ToDictionary(p => p.Key, p => p.Value, StringComparer.OrdinalIgnoreCase));
            Operation done = WorkProgress.Part(0.8, 1, () => FileOps.MoveTo(edited.Keys.ToList(), target, ""));
            int skipped = pairs.Count - edited.Count;
            done.Label = (done.Steps.Count == 0 ? "Kein Original verschoben." : (done.Steps.Count == 1 ? "1 Original" : done.Steps.Count + " Originale") + " nach „" + Path.Combine(RejectName, UneditedName) + "“ verschoben")
                + (skipped == 0 ? "" : "\n" + skipped + (skipped == 1 ? " Original bleibt" : " Originale bleiben") + ": Die bearbeitete Datei passt nicht dazu (andere Aufnahmezeit oder leer).");
            // Without the list the edited version is found by its name.
            try { Originals.Add(done.Steps.Select(s => new KeyValuePair<string, string>(s.To, edited[s.From]))); }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
            return done;
        }

        async void OnCleanRaw(object sender, RoutedEventArgs e) { PhotoGrid.Focus(); if (await EnsureBase(CleanRaw)) await CleanUpRaw(); }

        /// <summary>Moves the RAW files in _RAW away whose picture is nowhere in the main folder any more, whatever folder is open.</summary>
        /// <returns>False if it was cancelled or something went wrong.</returns>
        public async Task<bool> CleanUpRaw()
        {
            if (BaseFolder == null || searching != null || initializing != null) return false;
            string raw = TidyFolder("_RAW"), top = BaseFolder, target = Path.Combine(RejectPath, OldRawName);
            if (FileOps.Same(raw, top) || !Directory.Exists(raw)) return false;
            CancellationTokenSource cancel = searching = new CancellationTokenSource();
            Func<bool> stop = () => cancel.IsCancellationRequested;
            searchesMain = true;
            UpdateSearchButtons();
            StopVideo();
            int version = scanVersion;
            RawCleanup search = new RawCleanup(stop);
            WorkText.Text = "RAW-Dateien werden geprüft …";
            WorkBar.Maximum = 1;
            WorkBar.Value = 0;
            WorkPanel.Visibility = Visibility.Visible;
            DispatcherTimer timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(150) };
            timer.Tick += delegate
            {
                if (search.Count == 0) return;
                WorkBar.Value = (double)search.Done / search.Count;
                WorkText.Text = "Umbenannte Bilder werden gesucht: " + search.Done + " von " + search.Count;
            };
            timer.Start();
            Operation op;
            try
            {
                // Search and move in one step, so that no other move comes in between.
                op = await Run(delegate
                {
                    List<string> orphans = null;
                    Operation failed = new Operation { Label = "" };
                    try { WorkProgress.Part(0, 0.9, delegate { WorkProgress.Follow(() => search.Count == 0 ? 0 : (double)search.Done / search.Count, () => orphans = search.Orphans(raw, top)); return 0; }); }
                    catch (IOException ex) { failed.Errors.Add(ex.Message); return failed; }
                    catch (UnauthorizedAccessException ex) { failed.Errors.Add(ex.Message); return failed; }
                    if (stop()) return failed;
                    Operation done = WorkProgress.Part(0.9, 1, () => FileOps.MoveTo(orphans, target, ""));
                    int n = done.Steps.Count;
                    done.Label = search.Checked == 0 ? "Keine RAW-Dateien in „_RAW“." : orphans.Count == 0 ? "Zu jeder RAW-Datei in „_RAW“ gibt es noch ein Bild."
                        : n + " von " + search.Checked + " RAW-Dateien ohne Bild nach „" + Path.Combine(RejectName, OldRawName) + "“ verschoben";
                    return done;
                });
            }
            finally
            {
                timer.Stop();
                searching = null;
                searchesMain = false;
                WorkPanel.Visibility = Visibility.Collapsed;
                UpdateSearchButtons();
            }
            if (op.Steps.Count == 0 && op.Errors.Count == 0)
            {
                if (op.Label.Length > 0) ShowToast(op.Label, false);
                return !cancel.IsCancellationRequested;
            }
            Finish(op, true);
            AfterTidy(op, version);
            return !cancel.IsCancellationRequested && op.Errors.Count == 0;
        }

        // ---------------------------------------------------------------- several functions in one go

        CancellationTokenSource initializing;

        async void OnInitialize(object sender, RoutedEventArgs e)
        {
            PhotoGrid.Focus();
            if (!await EnsureBase(Initializer)) return;
            string root = BaseFolder;
            if (root == null || searching != null || initializing != null) return;
            StopVideo();
            InitializeDialog dlg = new InitializeDialog() { Owner = this };
            bool ok = dlg.ShowDialog() == true;
            PhotoGrid.Focus();
            if (ok) await Initialize(dlg.Chosen);
        }

        /// <summary>Last step after sorting: RAW cleanup, then __ToDelete goes for good. The dialog says so, there is no second question.</summary>
        async void OnFinalize(object sender, RoutedEventArgs e)
        {
            PhotoGrid.Focus();
            if (!await EnsureBase(Finalizer)) return;
            string root = BaseFolder;
            if (root == null || searching != null || initializing != null) return;
            FinalizeDialog dlg = new FinalizeDialog(CleanRaw.IsEnabled) { Owner = this };
            bool ok = dlg.ShowDialog() == true;
            PhotoGrid.Focus();
            if (!ok) return;
            bool raw = dlg.CleansRaw, delete = dlg.Deletes;
            string rejected = RejectPath;
            // After a cancelled or failed cleanup nothing is deleted.
            if (raw && !await CleanUpRaw()) return;
            if (!delete) return;
            if (Directory.Exists(rejected)) await DeleteForever(rejected);
            else if (!raw) ShowToast("„" + RejectName + "“ gibt es nicht, nichts zu löschen.", false);
        }

        /// <summary>Runs work in the background, with progress and a button that cancels. It gets: is it cancelled, tell the step, tell the search.</summary>
        async Task<Operation> RunInit(Func<Func<bool>, Action<string>, Action<DuplicateSearch>, Operation> work, string doing = "Initialisierung …")
        {
            CancellationTokenSource cancel = initializing = new CancellationTokenSource();
            Func<bool> stop = () => cancel.IsCancellationRequested;
            UpdateSearchButtons();
            StopVideo();
            ThumbnailLoader.Clear();
            DuplicateSearch search = null;
            WorkText.Text = doing;
            WorkBar.Maximum = 1;
            WorkBar.Value = 0;
            WorkPanel.Visibility = Visibility.Visible;
            DispatcherTimer timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(150) };
            timer.Tick += delegate
            {
                DuplicateSearch s = Volatile.Read(ref search);
                WorkText.Text = Volatile.Read(ref doing) + (s == null ? "" : ": " + s.Done + " von " + s.Count + " Dateien mit gleicher Größe verglichen");
                WorkBar.Value = progress == null ? 0 : progress.Value;
            };
            timer.Start();
            try { return await Run(() => work(stop, text => Volatile.Write(ref doing, text + " …"), s => Volatile.Write(ref search, s))); }
            finally
            {
                timer.Stop();
                initializing = null;
                WorkPanel.Visibility = Visibility.Collapsed;
                UpdateSearchButtons();
            }
        }

        /// <summary>The chosen functions one after another in this folder. lines gets what they did.</summary>
        static Operation RunSteps(InitSteps steps, string root, string videos, string raw, string other, string doublets, string unedited, List<KeyValuePair<string, int>> numbered,
            Func<bool> stop, Action<string> say, Action<DuplicateSearch> searches, List<string> lines)
        {
            Operation total = new Operation();
            // Roughly how long the steps take: the search for doublets reads whole files.
            Func<InitSteps, int> weight = s => (steps & s) == 0 ? 0 : s == InitSteps.Duplicates ? 10 : s == InitSteps.Flatten || s == InitSteps.JpgVideos ? 2 : 1;
            double whole = Math.Max(1, Enum.GetValues(typeof(InitSteps)).Cast<InitSteps>().Where(s => s != InitSteps.All && s != InitSteps.None).Sum(weight)), at = 0;
            Action<InitSteps, string, Func<Operation>> step = delegate(InitSteps which, string text, Func<Operation> work)
            {
                if ((steps & which) == 0 || stop()) return;
                say(text);
                double start = at / whole;
                at += weight(which);
                Operation done = WorkProgress.Part(start, at / whole, work);
                FileOps.Append(total, done);
                if (done.Steps.Count > 0) lines.Add(done.Label);
            };
            step(InitSteps.Flatten, "Alles kommt in den Hauptordner", delegate { Operation done = FileOps.Flatten(root); done.Numbered = numbered; return done; });
            // Cleanup before the collections: renamed videos are collected with the others.
            step(InitSteps.JpgVideos, "Videos mit Bild-Endung werden gesucht", () => FixVideosIn(root, stop));
            step(InitSteps.Duplicates, "Doubletten werden gesucht", delegate
            {
                DuplicateSearch s = new DuplicateSearch(DuplicateSearch.FilesBelow(root, stop), stop);
                searches(s);
                WorkProgress.Part(0, 0.9, delegate { WorkProgress.Follow(() => s.Progress, s.Run); return 0; });
                searches(null);
                if (s.Unreadable > 0) lines.Add(s.Unreadable + (s.Unreadable == 1 ? " Datei konnte" : " Dateien konnten") + " nicht gelesen werden.");
                return stop() ? new Operation() : WorkProgress.Part(0.9, 1, () => MoveDuplicates(s, doublets));
            });
            step(InitSteps.Unedited, "iPhone-Originale werden aussortiert", () => SortUneditedIn(root, unedited));
            step(InitSteps.Videos, "Videos werden verschoben", () => TidyIn("_Videos", root, videos));
            step(InitSteps.Raw, "RAW-Dateien werden verschoben", () => TidyIn("_RAW", root, raw));
            step(InitSteps.Other, "Sonstiges wird verschoben", () => TidyIn(OtherName, root, other));
            return total;
        }

        /// <summary>
        /// Runs the same functions in each date folder as if it were the main folder. Without "Alles in den Hauptordner": in a folder that was
        /// there before, it would undo the sorting of the user and bring back what was deleted.
        /// Doublets are searched only once, for all folders together, but only count within the same folder.
        /// </summary>
        static Operation InitDateFolders(List<string> dirs, Func<bool> stop, Action<string> say, Action<DuplicateSearch> searches)
        {
            Operation total = new Operation();
            WorkProgress.Part(0, 0.15, delegate { foreach (string dir in WorkProgress.Each(dirs)) FileOps.Append(total, InitDateFolder(InitSteps.JpgVideos, dir, stop, say)); return 0; });
            if (stop()) return total;
            say("Doubletten werden gesucht");
            DuplicateSearch search = new DuplicateSearch(dirs.Select(d => new KeyValuePair<string, List<string>>(d, DuplicateSearch.FilesBelow(d, stop))), stop);
            searches(search);
            WorkProgress.Part(0.15, 0.8, delegate { WorkProgress.Follow(() => search.Progress, search.Run); return 0; });
            searches(null);
            if (stop()) return total;
            Dictionary<string, string> kept = search.Superfluous();
            WorkProgress.Part(0.8, 0.85, delegate
            {
                foreach (string dir in WorkProgress.Each(dirs))
                {
                    Dictionary<string, string> here = kept.Where(p => FileOps.IsInside(p.Key, dir)).ToDictionary(p => p.Key, p => p.Value);
                    if (here.Count > 0) FileOps.Append(total, MoveDuplicates(here, Path.Combine(dir, RejectName, DoubletName)));
                }
                return 0;
            });
            WorkProgress.Part(0.85, 1, delegate
            {
                foreach (string dir in WorkProgress.Each(dirs)) FileOps.Append(total, InitDateFolder(InitSteps.All & ~(InitSteps.Flatten | InitSteps.JpgVideos | InitSteps.Duplicates), dir, stop, say));
                return 0;
            });
            return total;
        }

        static Operation InitDateFolder(InitSteps steps, string root, Func<bool> stop, Action<string> say)
        {
            string rejected = Path.Combine(root, RejectName), name = Path.GetFileName(root);
            return RunSteps(steps, root, Path.Combine(root, "_Videos"), Path.Combine(root, "_RAW"), Path.Combine(rejected, OtherName), Path.Combine(rejected, DoubletName),
                Path.Combine(rejected, UneditedName), null, stop, text => say(name + ": " + text), null, new List<string>());
        }

        /// <summary>Runs the chosen functions on the main folder, whatever folder is open. One undo reverts all of them.</summary>
        public async Task Initialize(InitSteps steps)
        {
            string root = BaseFolder;
            if (root == null || searching != null || initializing != null) return;
            if ((steps & InitSteps.Flatten) != 0 && IsAroundWindows(root)) return;
            string videos = TidyFolder("_Videos"), raw = TidyFolder("_RAW"), other = TidyFolder(OtherName), doublets = DoubletPath, unedited = UneditedPath;
            List<KeyValuePair<string, int>> numbered = settings.NumberedInside(root).Where(p => !FileOps.Same(p.Key, root)).ToList();
            Operation op = await RunInit(delegate(Func<bool> stop, Action<string> say, Action<DuplicateSearch> searches)
            {
                List<string> lines = new List<string>();
                Operation total = RunSteps(steps, root, videos, raw, other, doublets, unedited, numbered, stop, say, searches, lines);
                if (total.Steps.Count == 0) lines.Insert(0, "Nichts zu tun, alles liegt schon richtig.");
                if (stop()) { if (total.Steps.Count == 0) lines.Clear(); lines.Add("Abgebrochen." + (total.Steps.Count == 0 ? "" : " Was schon verschoben ist, macht Strg+Z rückgängig.")); }
                total.Label = string.Join("\n", lines);
                return total;
            });
            Finish(op, true);
            if (op.Steps.Count == 0 && op.Errors.Count == 0) ShowToast(op.Label, false);
            // Another folder may have been opened meanwhile.
            if (!FileOps.IsInside(root, mainFolder)) { LoadFolder(folder); return; }
            OpenFolder(root);
            LoadFolder(root);
        }

        void UpdateFlatten()
        {
            string root = BaseFolder;
            FlattenAll.IsEnabled = root == null ? folder != null : FolderNode.SubFolders(root).Any();
            FlattenAll.ToolTip = new Controls.Tip { Title = "Alles in den Hauptordner", Text = "Verschiebt alle Dateien aus allen Unterordnern direkt in den Hauptordner und löst die Ordner auf, auch „" + RejectName + "“ und „" + FavoriteName + "“. Deine ganze Sortierung geht damit verloren. Vorher kommt eine Rückfrage.\nStrg+Z macht es rückgängig." };
        }

        bool IsAroundWindows(List<string> dirs) { return dirs.Any(d => IsAroundWindows(d)); }

        /// <summary>Moving everything out of the folders there would tear apart all installed programs.</summary>
        bool IsAroundWindows(string root)
        {
            if (!FileOps.IsInside(Environment.GetFolderPath(Environment.SpecialFolder.Windows), root)) return false;
            ShowToast("Das geht nicht mit dem ganzen Windows-Laufwerk. Markiere zuerst einen Hauptordner (H).", false);
            return true;
        }

        /// <summary>Moves everything below the main folder directly into it, whatever folder is open.</summary>
        async void OnFlatten(object sender, RoutedEventArgs e)
        {
            PhotoGrid.Focus();
            if (!await EnsureBase(FlattenAll)) return;
            string root = BaseFolder;
            if (root == null) return;
            if (IsAroundWindows(root)) return;
            bool sure = new ConfirmDialog("Alles in den Hauptordner?",
                "Alle Dateien aus allen Unterordnern kommen direkt in den Hauptordner, und die Ordner werden aufgelöst. Deine ganze Sortierung geht damit verloren, auch „" + RejectName + "“ und „" + FavoriteName + "“.\n\nStrg+Z macht es rückgängig, aber nur bis du das Programm schließt.",
                "Alles zurücksetzen") { Owner = this }.ShowDialog() == true;
            PhotoGrid.Focus();
            if (!sure) return;
            CancelSearch();
            StopVideo();
            ThumbnailLoader.Clear();
            List<KeyValuePair<string, int>> numbered = settings.NumberedInside(root).Where(p => !FileOps.Same(p.Key, root)).ToList();
            Operation op = await Run(delegate
            {
                Operation done = FileOps.Flatten(root);
                done.Numbered = numbered;
                return done;
            });
            Finish(op, true);
            if (op.Steps.Count == 0 && op.Errors.Count == 0) ShowToast(op.Label, false);
            // The open folder is probably gone, and all files are here now.
            OpenFolder(root);
            LoadFolder(root);
        }

        /// <summary>Shows pictures similar to the current one and moves them into a new folder.</summary>
        async void OnGroupSimilar(object sender, RoutedEventArgs e)
        {
            if (folder == null || current == null || current.Kind != MediaKind.Photo) { ShowToast("Wähle zuerst ein Bild aus.", false); return; }
            if (!await EnsureBase(GroupSimilar)) return;
            PhotoItem start = current;
            string parent = folder;
            StopVideo();
            SimilarDialog dlg = new SimilarDialog(start, all.Where(p => p.Kind == MediaKind.Photo), NamesIn(parent)) { Owner = this };
            bool ok = dlg.ShowDialog() == true;
            PhotoGrid.Focus();
            if (!ok || !AddTarget(parent, dlg.FolderName) || dlg.Chosen.Count == 0) return;
            await MoveItems(dlg.Chosen, Path.Combine(parent, dlg.FolderName), dlg.FolderName);
        }

        /// <summary>Not where the program itself keeps order: copies in _BestOf must stay there to count as favourites.</summary>
        bool CanGroupByDate { get { return folder != null && !IsSortedOut(folder) && !FileOps.IsInside(folder, Below(FunctionRoot, FavoriteName)); } }

        /// <summary>Names of the subfolders, without hidden ones.</summary>
        static List<string> FoldersIn(string path)
        {
            try { return new DirectoryInfo(path).EnumerateDirectories().Where(d => (d.Attributes & (FileAttributes.Hidden | FileAttributes.System | FileAttributes.ReparsePoint)) == 0).Select(d => d.Name).ToList(); }
            catch (IOException) { return new List<string>(); }
            catch (UnauthorizedAccessException) { return new List<string>(); }
        }

        /// <summary>Files in the subfolders that are named after a date, with their capture time.</summary>
        static List<PhotoItem> ReadSorted(string root, IEnumerable<string> names)
        {
            List<PhotoItem> files = new List<PhotoItem>();
            // An initialized folder keeps its videos and RAW files one level deeper.
            foreach (string path in names.SelectMany(n => new[] { n, Path.Combine(n, "_Videos"), Path.Combine(n, "_RAW") }).Select(n => Path.Combine(root, n)).Where(Directory.Exists))
                try { files.AddRange(Scan(path)); }
                catch (IOException) { }
                catch (UnauthorizedAccessException) { }
            Parallel.ForEach(files, new ParallelOptions { MaxDegreeOfParallelism = 4 }, ReadTaken);
            return files;
        }

        /// <summary>
        /// Moves the pictures and videos of the open folder into subfolders named after the capture date. The date of the file is never used.
        /// Files in existing date folders move if their date does not fit. If a day folder itself is open, its files move to the folders beside it.
        /// </summary>
        async void OnGroupDate(object sender, RoutedEventArgs e) { await GroupPhotos(false); }

        /// <summary>The same with one subfolder for each camera model.</summary>
        async void OnGroupCamera(object sender, RoutedEventArgs e) { await GroupPhotos(true); }

        async Task GroupPhotos(bool byCamera)
        {
            PhotoGrid.Focus();
            if (!await EnsureBase(byCamera ? GroupCamera : GroupDate) || !CanGroupByDate) return;
            string root = folder;
            StopVideo();
            await ReadTakenDates();
            UpdateInfo();
            if (!FileOps.Same(folder, root)) return;
            if (byCamera && all.All(p => GroupDateDialog.CameraFolder(p.Camera) == null)) { ShowToast("Kein Bild in diesem Ordner nennt sein Aufnahmegerät (EXIF).", false); return; }
            GroupDateDialog dlg;
            // A single day is only corrected, the user stays there.
            bool oneDay = !byCamera && GroupDateDialog.IsDayFolder(Path.GetFileName(folder)) && !FileOps.Same(folder, FunctionRoot);
            if (byCamera) dlg = GroupDateDialog.ForCamera(all);
            else
            {
                List<PhotoItem> loose = oneDay ? new List<PhotoItem>() : all.ToList();
                string opened = folder;
                if (oneDay) root = Path.GetDirectoryName(folder);
                Status.Text = "Vorhandene Datumsordner werden gelesen …";
                List<PhotoItem> sorted = await Task.Run(() => ReadSorted(root, oneDay ? new List<string> { Path.GetFileName(opened) } : FoldersIn(root).Where(GroupDateDialog.IsDateFolder).ToList()));
                UpdateInfo();
                if (!FileOps.Same(folder, opened)) return;
                if (loose.Concat(sorted).All(p => p.Taken == null)) { ShowToast("Keine Datei in diesem Ordner hat ein Aufnahmedatum.", false); return; }
                if (loose.All(p => p.Taken == null) && sorted.All(p => p.Taken == null || p.Taken.Value.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture).StartsWith(GroupDateDialog.FolderOf(p), StringComparison.Ordinal)))
                {
                    ShowToast("Alle Dateien mit Aufnahmedatum liegen schon im richtigen Ordner.", false);
                    return;
                }
                dlg = new GroupDateDialog(loose, sorted, FoldersIn(root), oneDay);
                if (FolderNode.IsSystemName(Path.GetFileName(root))) dlg.NoInit();
            }
            dlg.Owner = this;
            bool ok = dlg.ShowDialog() == true;
            PhotoGrid.Focus();
            if (!ok) return;
            List<KeyValuePair<string, List<string>>> groups = dlg.Groups;
            bool init = dlg.Initializes;
            if (init && (searching != null || initializing != null)) { ShowToast("Warte, bis die laufende Suche fertig ist.", false); return; }
            int version = scanVersion;
            Func<Operation> move = delegate
            {
                Operation total = new Operation();
                int folders = 0;
                foreach (KeyValuePair<string, List<string>> g in WorkProgress.Each(groups))
                {
                    int before = total.Steps.Count;
                    // A video from _Videos of one day goes to _Videos of the other.
                    foreach (IGrouping<string, string> c in WorkProgress.Each(g.Value.GroupBy(f => FileOps.Same(Path.GetDirectoryName(f), root.TrimEnd('\\')) ? "" : GroupDateDialog.CollectionOf(f) ?? "").ToList()))
                        FileOps.Append(total, FileOps.MoveTo(c.ToList(), Path.Combine(root, g.Key, c.Key).TrimEnd('\\'), ""));
                    if (total.Steps.Count > before) folders++;
                }
                total.Label = (total.Steps.Count == 1 ? "1 Datei" : total.Steps.Count + " Dateien") + " nach " + (byCamera ? "Aufnahmegerät" : "Datum") + " in " + folders + " Ordner verschoben";
                return total;
            };
            Operation op = !init ? await Run(move) : await RunInit(delegate(Func<bool> stop, Action<string> say, Action<DuplicateSearch> searches)
            {
                say("Dateien werden nach Datum verschoben");
                Operation total = WorkProgress.Part(0, 0.2, move);
                string label = total.Label;
                HashSet<string> moved = new HashSet<string>(total.Steps.Select(s => s.To), StringComparer.OrdinalIgnoreCase);
                Operation done = WorkProgress.Part(0.2, 1, () => InitDateFolders(groups.Select(g => Path.Combine(root, g.Key)).Where(d => moved.Any(m => FileOps.IsInside(m, d))).ToList(), stop, say, searches));
                int sortedIn = done.Steps.Count;
                FileOps.Append(total, done);
                total.Label = label + (stop() ? "\nInitialisierung abgebrochen. Strg+Z macht alles rückgängig." : "\nOrdner initialisiert: " + (sortedIn == 0 ? "nichts zu tun" : sortedIn == 1 ? "1 Schritt" : sortedIn + " Schritte"));
                return total;
            });
            string first = byCamera || oneDay ? null : FirstDay(op, root, groups.Select(g => g.Key));
            // Undo and redo name the move only.
            string text = op.Label;
            if (first != null) op.Label += "\nHauptordner: " + Path.GetFileName(first);
            Finish(op, true);
            op.Label = text;
            if (first == null) { AfterTidy(op, version); return; }
            op.Marked = first;
            op.MarkedBefore = BaseFolder;
            op.OpenBefore = root;
            // Who went to another folder meanwhile stays there.
            ChangeBase(first, version == scanVersion ? first : folder);
        }

        /// <summary>The earliest date folder that got files. Null if there is none, or if it cannot be the main folder.</summary>
        string FirstDay(Operation op, string root, IEnumerable<string> names)
        {
            string first = names.OrderBy(n => n, StringComparer.Ordinal).Select(n => Path.Combine(root, n)).FirstOrDefault(d => op.Steps.Any(s => FileOps.IsInside(s.To, d)));
            // In _Videos and the like the folders are no days of their own. The reference folder must not lose its mark.
            return first == null || FolderNode.IsSystemName(Path.GetFileName(root.TrimEnd('\\'))) || FileOps.IsInside(first, settings.ReferenceFolder) ? null : first;
        }

        /// <summary>Marks the main folder and opens a folder.</summary>
        void ChangeBase(string marked, string open)
        {
            SetBase(marked);
            int version = scanVersion;
            OpenFolder(open);
            if (version == scanVersion) LoadFolder(folder);
            OpenTree();
        }

        /// <summary>Corrects the capture time in the files, for a camera whose clock was wrong.</summary>
        async void OnShiftTime(object sender, RoutedEventArgs e)
        {
            PhotoGrid.Focus();
            if (!await EnsureBase(ShiftTime) || !CanGroupByDate) return;
            string root = folder;
            await ReadTakenDates();
            UpdateInfo();
            if (!FileOps.Same(folder, root)) return;
            List<PhotoItem> photos = view.Concat(all.Except(view)).Where(p => p.Kind == MediaKind.Photo).ToList();
            if (photos.All(p => p.Taken == null)) { ShowToast("Kein Bild in diesem Ordner hat eine Aufnahmezeit (EXIF).", false); return; }
            ShiftTimeDialog dlg = new ShiftTimeDialog(photos, Selected(), settings.ShiftHours) { Owner = this };
            bool ok = dlg.ShowDialog() == true;
            PhotoGrid.Focus();
            if (!ok) return;
            List<string> files = dlg.Files;
            int minutes = dlg.Shift;
            settings.ShiftHours = minutes / 60;
            SaveSettings();
            string top = FunctionRoot;
            Operation op = await Run(() => FileOps.ShiftTime(files, minutes, top));
            Finish(op, true);
            await ReloadTimes(op);
        }

        /// <summary>Reads the capture time again after it was changed in the files.</summary>
        async Task ReloadTimes(Operation op)
        {
            HashSet<string> set = new HashSet<string>(op.Steps.Where(s => s.IsTime).Select(s => s.To), StringComparer.OrdinalIgnoreCase);
            List<PhotoItem> changed = all.Where(p => set.Contains(p.FilePath)).ToList();
            if (changed.Count == 0) return;
            foreach (PhotoItem p in changed) p.TakenRead = false;
            await ReadTakenDates();
            // The order can depend on it.
            datesReady = all.All(p => p.TakenRead);
            ReapplyView();
            UpdateInfo();
            UpdatePreview();
        }

        const string ForeignName = "_Internet";
        bool CanSplitForeign { get { return CanGroupByDate && !FileOps.IsInside(folder, TidyFolder(ForeignName)); } }

        /// <summary>Moves the pictures of the open folder that were not taken with a device of the user to _Internet.</summary>
        async void OnSplitForeign(object sender, RoutedEventArgs e)
        {
            PhotoGrid.Focus();
            if (!await EnsureBase(SplitForeign) || !CanSplitForeign) return;
            string root = folder, target = TidyFolder(ForeignName);
            StopVideo();
            await ReadTakenDates();
            UpdateInfo();
            if (!FileOps.Same(folder, root)) return;
            List<PhotoItem> photos = all.Where(p => p.Kind == MediaKind.Photo).ToList();
            if (photos.Count == 0) return;
            OwnPhotosDialog dlg = new OwnPhotosDialog(photos, settings) { Owner = this };
            bool ok = dlg.ShowDialog() == true;
            PhotoGrid.Focus();
            if (!ok) return;
            dlg.Remember(settings);
            settings.Save();
            List<string> files = dlg.Foreign;
            if (files.Count == 0) { ShowToast("Deine Geräte sind gemerkt. Alle Bilder bleiben.", false); return; }
            int version = scanVersion;
            Operation op = await Run(delegate
            {
                Operation done = FileOps.MoveTo(files, target, "");
                done.Label = (done.Steps.Count == 1 ? "1 Bild" : done.Steps.Count + " Bilder") + " nach „" + ForeignName + "“ verschoben";
                return done;
            });
            Finish(op, true);
            AfterTidy(op, version);
        }

        List<string> NamesIn(string parent) { return FolderNode.SubFolders(parent).Select(p => Path.GetFileName(p)).Where(n => !IsSpecial(n)).ToList(); }

        async void OnTidy(object sender, RoutedEventArgs e)
        {
            string name = (string)((Button)sender).Tag;
            PhotoGrid.Focus();
            if (!await EnsureBase((Button)sender) || folder == null) return;
            string root = folder;
            string target = TidyFolder(name);
            int version = scanVersion;
            StopVideo();
            Operation op = await Run(() => TidyIn(name, root, target));
            Finish(op, true);
            AfterTidy(op, version);
        }

        static Operation TidyIn(string name, string root, string target)
        {
            // Read the folder again: files may have been added or moved since it was opened.
            List<PhotoItem> media;
            Operation failed = new Operation { Label = name };
            try { media = Scan(root); }
            catch (Exception ex) { failed.Errors.Add(ex.Message); return failed; }
            List<string> files = TidyFiles(name, target, FileOps.Same(target, root), media.Select(p => p.FilePath));
            Operation done = FileOps.MoveTo(files, target, "");
            done.Label = (done.Steps.Count == 1 ? "1 Datei" : done.Steps.Count + " Dateien") + " nach „" + (name == OtherName ? Path.Combine(RejectName, name) : name) + "“ verschoben";
            return done;
        }

        void AfterTidy(Operation op, int version)
        {
            if (version != scanVersion) { LoadFolder(folder); return; }
            int index = current == null ? 0 : Math.Max(0, view.IndexOf(current));
            List<string> selected = Selected().Select(p => p.FilePath).ToList();
            HashSet<string> from = new HashSet<string>(op.Steps.Select(s => s.From), StringComparer.OrdinalIgnoreCase);
            all.RemoveAll(p => from.Contains(p.FilePath));
            AddFiles(op.Steps.Select(s => s.To));
            ApplyView(selected, index);
        }

        public async Task RotateSelected(int turns)
        {
            List<PhotoItem> items = Selected().Where(p => ImageTools.CanRotate(p.FilePath)).ToList();
            if (items.Count == 0)
            {
                if (current != null) ShowToast(current.IsVideo ? "Videos lassen sich nicht drehen." : "Nur Bilder lassen sich drehen.", false);
                return;
            }
            List<string> paths = items.Select(p => p.FilePath).ToList();
            Operation op = await Run(() => FileOps.Rotate(paths, turns));
            Finish(op, true);
            ReloadPictures(op);
        }

        async Task StraightenSelected()
        {
            List<string> files = Selected().Where(p => ImageTools.CanRotate(p.FilePath)).Select(p => p.FilePath).ToList();
            if (files.Count == 0) { ShowToast("Nur Bilder lassen sich ausrichten.", false); return; }
            PhotoGrid.Focus();
            string from = folder;
            ShowToast(files.Count == 1 ? "Bild wird ausgerichtet …" : files.Count + " Bilder werden ausgerichtet …", false);
            Operation op = await Run(() => FileOps.Straighten(files));
            Finish(op, true);
            if (op.Steps.Count == 0 && op.Errors.Count == 0) ShowToast(op.Label, false);
            if (op.Steps.Count == 0 || !FileOps.Same(folder, from)) return;
            // The new pictures are chosen, so the result is on the screen.
            List<string> made = op.Steps.Select(s => s.To).ToList();
            AddFiles(made);
            FavoritesToggle.IsChecked = false; // The copy has no star yet.
            ApplyView(made, current == null ? 0 : Math.Max(0, view.IndexOf(current)));
        }

        /// <summary>State of the clipboard after cutting, or 0. With another one the cut files cannot be pasted any more.</summary>
        uint cutNumber;

        /// <summary>Shows these files and folders half transparent, and all others as usual.</summary>
        void ShowCut(IEnumerable<string> paths)
        {
            cutNumber = 0;
            Pasted.SetWaiting(paths);
            foreach (PhotoItem p in all) p.CutChanged();
            foreach (FolderNode n in Tree.Items.Cast<FolderNode>().SelectMany(r => r.Loaded())) n.CutChanged();
            FadeBig();
        }

        void FadeBig() { Big.Opacity = Player.Opacity = current != null && current.IsCut ? 0.5 : 1; }

        void WatchClipboard()
        {
            IntPtr window = new System.Windows.Interop.WindowInteropHelper(this).Handle;
            System.Windows.Interop.HwndSource.FromHwnd(window).AddHook(delegate(IntPtr h, int message, IntPtr w, IntPtr l, ref bool handled)
            {
                if (message == ShellInterop.ClipboardChanged && cutNumber != 0 && cutNumber != ShellInterop.GetClipboardSequenceNumber()) ShowCut(new string[0]);
                return IntPtr.Zero;
            });
            ShellInterop.AddClipboardFormatListener(window);
            Closed += delegate { ShellInterop.RemoveClipboardFormatListener(window); };
        }

        void OnCopy(bool cut)
        {
            DataObject data = PackSelection(cut);
            if (data == null) return;
            try { Clipboard.SetDataObject(data, true); cutNumber = ShellInterop.GetClipboardSequenceNumber(); }
            catch (System.Runtime.InteropServices.ExternalException) { ShowCut(new string[0]); ShowToast("Die Zwischenablage ist gerade belegt. Versuche es nochmal.", false); }
        }

        /// <summary>The chosen folders, the folder clicked last or the chosen files for the clipboard. Null if there is nothing. Cut files move only when they are pasted.</summary>
        public DataObject PackSelection(bool cut)
        {
            List<string> dirs = picked.Count > 0 ? OuterPicks() : folder != null && FileOps.Same(folder, clickedFolder ?? "") ? new List<string> { folder } : new List<string>();
            List<string> paths = dirs.Count > 0 ? dirs : Selected().Select(p => p.FilePath).ToList();
            if (paths.Count == 0) { ShowToast("Keine Datei ausgewählt.", false); return null; }
            if (cut && dirs.Exists(d => FileOps.Same(d, mainFolder))) { ShowToast("Der oberste Ordner lässt sich nicht ausschneiden.", false); return null; }
            string what = dirs.Count == 0 ? (paths.Count == 1 ? "1 Datei" : paths.Count + " Dateien") : dirs.Count == 1 ? "Ordner „" + Path.GetFileName(dirs[0].TrimEnd('\\')) + "“" : FoldersText(dirs.Count);
            ShowToast(what + (cut ? " ausgeschnitten" : " kopiert") + ". Zielordner anklicken und " + KeyMap.Current.Label("Paste") + " drücken.", false);
            ShowCut(cut ? paths : new List<string>());
            return Pasted.Pack(paths, cut);
        }

        async void OnPaste()
        {
            Task done;
            try
            {
                IDataObject data = Clipboard.GetDataObject();
                // Everything is read before the first wait. Cut files can be pasted only once.
                done = Paste(data, Clipboard.Clear);
            }
            catch (System.Runtime.InteropServices.ExternalException) { ShowToast("Die Zwischenablage ist gerade belegt. Versuche es nochmal.", false); return; }
            await done;
        }

        /// <summary>
        /// Puts files and folders from the clipboard into the open folder: copied ones are copied, cut ones are moved. A picture without a file
        /// becomes a PNG. used: called as soon as cut files are on their way.
        /// </summary>
        public async Task Paste(IDataObject data, Action used = null)
        {
            if (folder == null) { ShowToast("Öffne zuerst einen Ordner.", false); return; }
            string into = folder;
            List<string> paths = data == null ? new List<string>() : Pasted.Paths(data), files = paths.Where(File.Exists).ToList(), dirs = paths.Where(Directory.Exists).ToList();
            bool cut = data != null && Pasted.IsCut(data);
            Action<string> picture = data == null || paths.Count > 0 ? null : Pasted.Picture(data);
            if (files.Count + dirs.Count == 0 && picture == null) { ShowToast("In der Zwischenablage sind keine Bilder, Dateien oder Ordner.", false); return; }
            if (dirs.Count > 0 && (searching != null || initializing != null)) { ShowToast("Warte, bis die laufende Suche fertig ist.", false); return; }
            if (cut && IsAroundWindows(dirs)) return;
            PhotoGrid.Focus();
            StopVideo();
            string filesText = files.Count == 1 ? "1 Datei" : files.Count + " Dateien";
            string what = picture != null ? "Bild" : dirs.Count == 0 ? filesText : (dirs.Count == 1 ? "Ordner „" + Path.GetFileName(dirs[0].TrimEnd('\\')) + "“" : dirs.Count + " Ordner") + (files.Count == 0 ? "" : " und " + filesText);
            ShowToast(what + (picture != null || files.Count + dirs.Count == 1 ? " wird" : " werden") + " eingefügt …", false);
            string label = what + " eingefügt";
            List<KeyValuePair<string, int>> numbered = cut ? dirs.SelectMany(d => settings.NumberedInside(d)).ToList() : new List<KeyValuePair<string, int>>();
            if (cut && used != null) used();
            if (cut) ShowCut(new string[0]);
            Operation op = dirs.Count > 0 ? await RunInit(delegate(Func<bool> stop, Action<string> say, Action<DuplicateSearch> searches)
            {
                Operation total = FileOps.Paste(dirs.Concat(files).ToList(), into, cut, label, stop, n => say("Wird eingefügt: " + (n == 1 ? "1 Datei" : n + " Dateien")));
                total.Numbered.AddRange(numbered);
                if (stop()) total.Label = "Einfügen abgebrochen." + (total.Steps.Count == 0 ? "" : " Was schon da ist, macht Strg+Z rückgängig.");
                return total;
            }, "Wird eingefügt …") : await Run(delegate
            {
                if (picture != null)
                {
                    try { files.Add(Pasted.Store(picture)); }
                    catch (Exception ex) { Operation failed = new Operation { Label = label }; failed.Errors.Add("Bild: " + ex.Message); return failed; }
                }
                return FileOps.Paste(files, into, cut && picture == null, label, () => false, n => { });
            });
            bool sameFolder = FileOps.Same(folder, into);
            // Cut folders may come from the same tree, with keys and marks.
            string show = FollowFolders(op);
            Finish(op, true);
            if (op.Steps.Count == 0 && op.Errors.Count == 0) ShowToast(op.CreatedFolders.Count > 0 || op.Label != label ? op.Label : "Liegt schon in diesem Ordner.", false);
            if (!FileOps.Same(show, folder) || !Directory.Exists(folder)) { while (!Directory.Exists(show) && !FileOps.Same(show, mainFolder)) show = Path.GetDirectoryName(show); OpenFolder(show); LoadFolder(show); return; }
            if (op.Steps.Count == 0 || !sameFolder) return;
            // Files inside the new folders are not in this list.
            List<string> added = op.Steps.Where(s => !s.IsFolder && InScope(s.To)).Select(s => s.To).ToList();
            if (added.Count == 0) return;
            AddFiles(added);
            int index = current == null ? 0 : Math.Max(0, view.IndexOf(current));
            ApplyView(added, index);
            if (view.Count(p => added.Contains(p.FilePath, StringComparer.OrdinalIgnoreCase)) == added.Count) return;
            // Nothing may hide the new files.
            Search.Text = "";
            FilterAll.IsChecked = true;
            FavoritesToggle.IsChecked = OthersToggle.IsChecked = false;
            CameraBox.SelectedIndex = 0;
            ApplyView(added, index);
        }

        void ReloadPictures(Operation op)
        {
            HashSet<string> set = new HashSet<string>(op.Steps.Where(s => s.IsView).Select(s => s.From), StringComparer.OrdinalIgnoreCase);
            foreach (PhotoItem p in all.Where(p => set.Contains(p.FilePath))) p.ReloadThumb();
            if (current != null && set.Contains(current.FilePath)) UpdatePreview();
        }

        async Task RenameSelected()
        {
            List<PhotoItem> items = Selected();
            if (items.Count == 0) return;
            await Task.Run(delegate { foreach (PhotoItem p in items) ReadTaken(p); });
            RenameDialog dlg = new RenameDialog(items) { Owner = this };
            if (dlg.ShowDialog() != true) return;
            StopVideo();
            List<string> paths = items.Select(p => p.FilePath).ToList(), names = dlg.NewNames;
            Operation op = await Run(() => FileOps.Rename(paths, names));
            Finish(op, true);
            ApplySteps(op);
        }

        /// <summary>Updates the list after files got new paths and selects them.</summary>
        void ApplySteps(Operation op)
        {
            List<Step> moves = op.Steps.Where(s => !s.StaysThere && !s.IsCopy).ToList();
            // An undone copy disappears from the list if _BestOf is open.
            if (op.Steps.Any(s => s.IsCopy) && all.RemoveAll(p => op.Steps.Any(s => s.IsCopy && FileOps.Same(s.To, p.FilePath))) > 0)
                ApplyView(null, current == null ? 0 : Math.Max(0, view.IndexOf(current)));
            if (moves.Count == 0 || folder == null) return;
            HashSet<string> from = new HashSet<string>(moves.Select(s => s.From), StringComparer.OrdinalIgnoreCase);
            int index = current == null ? 0 : Math.Max(0, view.IndexOf(current));
            all.RemoveAll(p => from.Contains(p.FilePath));
            List<string> to = moves.Select(s => s.To).ToList();
            AddFiles(to);
            ApplyView(to, index);
        }

        public async Task UndoLast()
        {
            await stepping.WaitAsync();
            try { await UndoStep(); }
            finally { stepping.Release(); }
        }

        /// <summary>Does again what was undone last. Only possible until something else is changed.</summary>
        public async Task RedoLast()
        {
            await stepping.WaitAsync();
            try { await RedoStep(); }
            finally { stepping.Release(); }
        }

        async Task RedoStep()
        {
            // A change that is still running comes first and may leave nothing to redo.
            await Run(delegate { return null; });
            if (undone.Count == 0) { UpdateInfo(); ShowToast("Nichts zu wiederholen.", false); return; }
            StopVideo();
            Operation last = undone.Pop();
            Operation op = await Run(() => FileOps.Redo(last));
            string show = FollowFolders(op);
            op.Label = "Wiederholt: " + last.Label;
            redoing = true;
            try { Finish(op, true); }
            finally { redoing = false; }
            op.Label = last.Label;
            if (folder == null) return;
            if (last.Marked != null && op.Steps.Count > 0 && Directory.Exists(last.Marked))
            {
                op.Marked = last.Marked;
                op.MarkedBefore = BaseFolder;
                op.OpenBefore = last.OpenBefore;
                ChangeBase(last.Marked, last.Marked);
                return;
            }
            if (op.Steps.Any(s => s.IsFolder) || !Directory.Exists(show))
            {
                while (!Directory.Exists(show) && !FileOps.Same(show, mainFolder)) show = Path.GetDirectoryName(show);
                OpenFolder(show);
                LoadFolder(show);
                return;
            }
            List<Step> files = op.Steps.Where(s => !s.StaysThere).ToList();
            HashSet<string> gone = new HashSet<string>(files.Where(s => !s.IsCopy).Select(s => s.IsCopyRemoved ? s.To : s.From), StringComparer.OrdinalIgnoreCase);
            List<string> added = files.Where(s => !s.IsCopyRemoved).Select(s => s.To).ToList();
            int index = current == null ? 0 : Math.Max(0, view.IndexOf(current));
            bool changed = all.RemoveAll(p => gone.Contains(p.FilePath)) > 0;
            if (AddFiles(added) || changed) ApplyView(added, index);
            ReloadPictures(op);
            await ReloadTimes(op);
        }

        async Task UndoStep()
        {
            StopVideo();
            // The operation is taken inside the queue: a move that is still running can be undone, too.
            Operation op = await Run(delegate { return null; });
            if (history.Count == 0) { UpdateInfo(); return; }
            Operation last = history.Pop();
            op = await Run(() => FileOps.Undo(last));
            if (op.Steps.Count > 0) undone.Push(last);
            foreach (KeyValuePair<string, int> p in last.Numbered.Where(p => Directory.Exists(p.Key)))
            {
                // The number may belong to another folder by now.
                bool taken = BaseFolder != null && Targets.Any(t => t.Number == p.Value && !FileOps.Same(t.FullPath, p.Key));
                settings.AddNumber(p.Key, taken ? 0 : p.Value);
            }
            string show = FollowFolders(op);
            List<string> finished = last.Reopened.Where(p => Directory.Exists(p) && !settings.DoneFolders.Any(d => FileOps.Same(d, p))).ToList();
            if (finished.Count > 0) { settings.DoneFolders.AddRange(finished); SaveSettings(); }
            Finish(op, false);
            string marked = settings.BaseFolders.Find(p => FileOps.IsInside(p, mainFolder));
            // Not if the user chose another main folder since then.
            if (last.Marked != null && op.Steps.Count > 0 && marked != null && (FileOps.Same(marked, last.Marked) || !Directory.Exists(marked)) && Directory.Exists(last.OpenBefore))
            {
                ChangeBase(last.MarkedBefore, folder == null || FileOps.IsInside(folder, last.OpenBefore) ? last.OpenBefore : folder);
                return;
            }
            if (op.Steps.Any(s => s.IsFolder)) { OpenFolder(show); LoadFolder(show); return; }
            if (folder != null && !Directory.Exists(folder)) { OpenFolder(home); return; }
            ApplySteps(op);
            // Back to the pictures the removed ones were made from.
            List<string> sources = last.Steps.Where(s => s.Made != null).Select(s => s.From).ToList();
            if (all.Any(p => sources.Any(f => FileOps.Same(f, p.FilePath)))) ApplyView(sources, 0);
            ReloadPictures(op);
            await ReloadTimes(op);
        }

        // ---------------------------------------------------------------- targets

        void RefreshTargets()
        {
            // Folders that vanished outside the app must not keep a number or block their name.
            if (home != null && Directory.Exists(home))
                foreach (FolderTargets f in KeyLists)
                    f.Targets.RemoveAll(t => t.Number < 1 || t.Number > 9 || IsSpecial(t.Name) || !Directory.Exists(Path.Combine(f.Folder, t.Name)));
            ShowKeys();
        }

        bool counting;
        volatile bool countAgain;

        /// <summary>Counts the files of all folders in the tree in the background, one run at a time.</summary>
        async void UpdateCounts()
        {
            countAgain = true;
            if (counting) return;
            counting = true;
            try
            {
                while (countAgain)
                {
                    countAgain = false;
                    List<FolderNode> nodes = Tree.Items.Cast<FolderNode>().SelectMany(n => n.Loaded()).ToList();
                    string search = Search.Text.Trim();
                    MediaKind? kind = FilterKind;
                    bool? star = StarFilter;
                    bool hits = CountsHits;
                    List<string> counts;
                    if (!hits) counts = await Task.Run(() => nodes.Select(n => FolderNode.ReadCount(n.FullPath)).ToList());
                    else
                    {
                        // During a search or with a star filter the numbers are the hits, so that the tree shows where a file is.
                        List<bool> open = nodes.Select(n => n.IsExpanded).ToList();
                        Func<FileInfo, bool> fits = f => Fits(f.Name, search) && (kind == null || ImageTools.KindOf(f.Name) == kind) && (star == null || Favorites.Contains(f) == star);
                        counts = await Task.Run(() => nodes.Select((n, i) => countAgain ? "" : FolderNode.ReadHits(n.FullPath, open[i], fits, () => countAgain)).ToList());
                        if (countAgain) continue;
                    }
                    for (int i = 0; i < nodes.Count; i++)
                    {
                        nodes[i].CountText = counts[i];
                        nodes[i].HasHits = hits && counts[i] != " (0)";
                    }
                }
            }
            finally { counting = false; }
        }

        FolderWatch watch;
        DispatcherTimer watchTimer;

        /// <summary>Folders added or deleted outside the program, e.g. in Explorer, appear in the tree by themselves.</summary>
        void WatchFolders()
        {
            if (watch != null) watch.Dispose();
            if (watchTimer == null)
            {
                // Waits a moment: such changes rarely come alone.
                watchTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(400) };
                watchTimer.Tick += delegate { FoldersChanged(); };
            }
            watchTimer.Stop();
            watch = new FolderWatch(mainFolder, delegate { Dispatcher.BeginInvoke(new Action(delegate { watchTimer.Start(); })); });
        }

        void FoldersChanged()
        {
            // Own changes and open dialogs first. The timer goes on and asks again.
            if (running > 0 || banding || System.Windows.Interop.ComponentDispatcher.IsThreadModal) return;
            watchTimer.Stop();
            watch.Again();
            if (!Directory.Exists(mainFolder)) { ShowToast("Diesen Ordner gibt es nicht mehr: " + mainFolder, false); return; }
            if (folder != null && !Directory.Exists(folder))
            {
                string gone = Path.GetFileName(folder), parent = Path.GetDirectoryName(folder);
                while (!Directory.Exists(parent)) parent = Path.GetDirectoryName(parent);
                StopVideo();
                ShowFolder(parent);
                ShowToast("Den Ordner „" + gone + "“ gibt es nicht mehr.", false);
            }
            SyncTree();
            UpdateSearchButtons();
        }

        void SyncTree()
        {
            foreach (FolderNode n in Tree.Items) n.Sync();
            UpdateFlatten();
            ShowKeys();
            OpenTree();
        }

        const int MaxOpenFolders = 500;
        int openRun;
        string closedFor;
        /// <summary>No folder was marked since the tree was opened.</summary>
        bool openAll;

        /// <summary>
        /// Opens all folders that were never open, upper levels first and one at a time, so that the window stays usable.
        /// With a marked folder only the way to it and its first level. After that only what the mark had closed opens again.
        /// Limited, because the main folder could be a whole drive. Links could lead in circles.
        /// Folders beside the marked folder stay closed. The ones above it have to be open, otherwise it would be hidden.
        /// </summary>
        async void OpenTree()
        {
            int run = ++openRun, seen = 0;
            string marked = BaseFolder;
            if (marked != null) openAll = false;
            // Only when the mark changes: what the user opens afterwards stays open.
            if (!FileOps.Same(marked ?? "", closedFor ?? ""))
            {
                closedFor = marked;
                // Closing a folder around the open one would select another folder.
                foreach (FolderNode n in Tree.Items.Cast<FolderNode>().SelectMany(r => r.Loaded()).ToList())
                    if (n.IsExpanded && IsBeside(n.FullPath, marked) && (FileOps.Same(n.FullPath, folder ?? "") || !FileOps.IsInside(folder, n.FullPath))) n.CloseByMark();
                FolderNode main = marked == null ? null : NodeOf(marked);
                if (main != null && main.Children.Count > 0) main.IsExpanded = true;
            }
            // A folder without subfolders just got its first one: the user wants to see it.
            FolderNode shown = openAll || folder == null ? null : NodeOf(folder);
            if (shown != null && shown.WaitsForOpening && !shown.IsLink) shown.IsExpanded = true;
            Queue<FolderNode> queue = new Queue<FolderNode>(Tree.Items.Cast<FolderNode>());
            while (queue.Count > 0 && seen++ < MaxOpenFolders)
            {
                FolderNode n = queue.Dequeue();
                // Beside the marked folder or below it.
                if (marked != null && !FileOps.IsInside(marked, n.FullPath)) continue;
                if (((n.WaitsForOpening && (openAll || marked != null)) || n.ClosedByMark) && !n.IsLink)
                {
                    n.IsExpanded = true;
                    ShowKeysSoon();
                    await Dispatcher.Yield(DispatcherPriority.Background);
                    if (run != openRun) return;
                }
                foreach (FolderNode c in n.Children) if (c != null) queue.Enqueue(c);
            }
        }

        /// <summary>Null if it was not read into the tree so far.</summary>
        FolderNode NodeOf(string path) { return Tree.Items.Cast<FolderNode>().SelectMany(r => r.Loaded()).FirstOrDefault(n => FileOps.Same(n.FullPath, path)); }

        int belowRun;

        /// <summary>Opens this folder and all below it in the tree. Links stay closed, they could lead in circles.</summary>
        async void OpenBelow(FolderNode top)
        {
            int run = ++belowRun, seen = 0;
            Queue<FolderNode> queue = new Queue<FolderNode>();
            queue.Enqueue(top);
            while (queue.Count > 0)
            {
                FolderNode n = queue.Dequeue();
                if (n.Children.Count == 0 || n.IsLink) continue;
                if (seen++ == MaxOpenFolders) { ShowToast("Es sind sehr viele Ordner, nur die ersten " + MaxOpenFolders + " sind jetzt offen.", false); return; }
                if (!n.IsExpanded)
                {
                    n.IsExpanded = true;
                    await Dispatcher.Yield(DispatcherPriority.Background);
                    if (run != belowRun) return;
                }
                foreach (FolderNode c in n.Children) if (c != null) queue.Enqueue(c);
            }
        }

        /// <summary>Closes all folders below this one, which stays as it is. From the outside in: then the open folder changes only once.</summary>
        void CloseBelow(FolderNode top)
        {
            belowRun++;
            foreach (FolderNode n in top.Loaded().Skip(1).Where(n => n.IsExpanded).ToList()) n.IsExpanded = false;
        }

        /// <summary>Neither inside the marked folder nor around it.</summary>
        static bool IsBeside(string path, string marked) { return marked != null && !FileOps.IsInside(path, marked) && !FileOps.IsInside(marked, path); }

        bool keysPending;

        /// <summary>Many folders open at once: one update is enough.</summary>
        void ShowKeysSoon()
        {
            if (keysPending) return;
            keysPending = true;
            Dispatcher.BeginInvoke(DispatcherPriority.Background, new Action(delegate { keysPending = false; ShowKeys(); }));
        }

        /// <summary>Writes the keys that are valid right now next to the folders in the tree.</summary>
        void ShowKeys()
        {
            UpdateCounts();
            if (home == null) return;
            Dictionary<string, string> keys = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (Target t in Targets) keys[t.FullPath] = t.Key;
            keys[RejectPath] = KeyMap.Current.Label("Delete");
            keys[Favorites.Folder] = KeyMap.Current.Label("Favorite");
            string marked = BaseFolder;
            foreach (FolderNode root in Tree.Items)
                foreach (FolderNode n in root.Loaded())
                {
                    string k;
                    n.IsPicked = picked.Exists(p => FileOps.Same(p, n.FullPath));
                    n.IsBase = marked != null && FileOps.Same(n.FullPath, marked);
                    n.IsReference = !n.IsBase && IsReference(n.FullPath);
                    n.IsDone = settings.DoneFolders.Any(p => FileOps.Same(p, n.FullPath));
                    n.IsOutside = marked != null && !FileOps.IsInside(n.FullPath, marked);
                    n.Key = n.IsBase ? KeyMap.Current.Label("MarkBase") : n != root && keys.TryGetValue(n.FullPath, out k) ? k : n.IsReference ? KeyMap.Current.Label("Reference") : null;
                }
        }

        /// <summary>
        /// The keys belong to all folders below the marked folder. Without one: of the open folder. A folder whose subfolders have no keys keeps the
        /// keys of its parent, so that sorting can go on there. The same applies inside __ToDelete.
        /// </summary>
        string HomeOf(string path)
        {
            if (BaseFolder != null) return BaseFolder;
            if (FileOps.IsInside(path, RejectPath) || IsSortedOut(path)) return mainFolder;
            string parent = Path.GetDirectoryName(path.TrimEnd('\\'));
            if (parent == null || !FileOps.IsInside(parent, mainFolder)) return path;
            return settings.TargetsOf(path).Any(t => t.Number >= 1 && t.Number <= 9 && Directory.Exists(Path.Combine(path, t.Name))) ? path : parent;
        }

        /// <summary>Shows a folder and selects it in the tree as well.</summary>
        void OpenFolder(string path)
        {
            if (!Directory.Exists(path)) { ShowToast("Diesen Ordner gibt es nicht mehr. Er entsteht neu, sobald du etwas dorthin verschiebst.", false); return; }
            FolderNode node = Tree.Items.Count > 0 ? (FolderNode)Tree.Items[0] : null;
            while (node != null && !FileOps.Same(node.FullPath, path))
            {
                node.IsExpanded = true;
                node = node.Children.FirstOrDefault(c => c != null && FileOps.IsInside(path, c.FullPath));
            }
            if (node != null) node.IsSelected = true;
            if (!FileOps.Same(folder ?? "", path)) LoadFolder(path);
        }

        /// <summary>Creates the folder and adds it to the list. An existing folder is simply added.</summary>
        public bool AddTarget(string parent, string name)
        {
            string path = Path.Combine(parent, name);
            // A deleted folder with this name may have been finished, the new one is not.
            if (!Directory.Exists(path)) settings.DoneFolders.RemoveAll(p => FileOps.IsInside(p, path));
            try { Directory.CreateDirectory(path); }
            catch (Exception ex)
            {
                if (!(ex is IOException) && !(ex is UnauthorizedAccessException)) throw;
                ShowToast("Der Ordner konnte nicht erstellt werden: " + ex.Message, false);
                return false;
            }
            TargetsChanged();
            return true;
        }

        void TargetsChanged()
        {
            if (folder != null) home = HomeOf(folder);
            RefreshTargets();
            SaveSettings();
            SyncTree();
        }

        /// <summary>Like N, N without the dialog: moves the selected files, also a single one, into a new folder with the suggested name.</summary>
        async void GroupSelected()
        {
            List<PhotoItem> items = Selected();
            if (folder == null) return;
            if (items.Count == 0) { ShowToast("Keine Datei ausgewählt.", false); return; }
            string parent = folder, name = NewFolderDialog.Suggestion(NamesIn(parent));
            if (AddTarget(parent, name)) await MoveItems(items, Path.Combine(parent, name), name);
        }

        /// <summary>Always inside the open folder, whatever the main folder is.</summary>
        async void NewFolderIn(string parent, bool offerMove)
        {
            List<PhotoItem> items = offerMove ? Selected() : new List<PhotoItem>();
            NewFolderDialog dlg = new NewFolderDialog(NamesIn(parent), items.Count) { Owner = this };
            bool ok = dlg.ShowDialog() == true;
            PhotoGrid.Focus();
            string name = dlg.FolderName;
            if (ok && AddTarget(parent, name) && dlg.MoveSelection)
                await MoveItems(items, Path.Combine(parent, name), name);
        }

        // ---------------------------------------------------------------- folders in the tree

        /// <summary>F2 takes the folder if it was clicked last or no file is selected, otherwise the files. Same idea as the delete key.</summary>
        void RenameByKey()
        {
            if (folder == null) return;
            if (!FileOps.Same(folder, clickedFolder ?? "") && Selected().Count > 0) { OnRename(null, null); return; }
            if (FileOps.Same(folder, mainFolder)) ShowToast("Der oberste Ordner lässt sich hier nicht umbenennen. Für eine Datei klicke sie zuerst an.", false);
            else RenameFolder(folder);
        }

        void RenameFolder(string path)
        {
            NewFolderDialog dlg = NewFolderDialog.ForRename(path);
            dlg.Owner = this;
            if (dlg.ShowDialog() != true) return;
            // Read the text box here: the work itself runs on another thread.
            string name = dlg.FolderName;
            ChangeFolder(() => FileOps.RenameFolder(path, name));
        }

        /// <summary>Moves or renames a folder and lets the view follow it.</summary>
        public async void ChangeFolder(Func<Operation> work)
        {
            StopVideo();
            ThumbnailLoader.Clear();
            Operation op = await Run(work);
            string show = FollowFolders(op);
            Finish(op, true);
            OpenFolder(show);
            LoadFolder(show);
        }

        /// <summary>Applies folder moves to the settings. Returns the new path of the open folder.</summary>
        string FollowFolders(Operation op)
        {
            string show = folder;
            List<Target> before = Targets;
            foreach (Step s in op.Steps.Where(s => s.IsFolder))
            {
                settings.FolderMoved(s.From, s.To);
                if (FileOps.IsInside(show, s.From)) show = s.To + show.Substring(s.From.Length);
                if (FileOps.IsInside(clickedFolder, s.From)) clickedFolder = s.To + clickedFolder.Substring(s.From.Length);
                if (FileOps.IsInside(home, s.From)) home = s.To + home.Substring(s.From.Length);
            }
            // A folder that comes in never takes a key away from one that already had it.
            if (BaseFolder != null)
                foreach (FolderTargets f in KeyLists)
                    f.Targets.RemoveAll(t => !before.Contains(t) && before.Any(b => b.Number == t.Number && KeyLists.Any(l => l.Targets.Contains(b)))
                        && op.Steps.Any(s => s.IsFolder && FileOps.IsInside(Path.Combine(f.Folder, t.Name), s.To)));
            RefreshTargets();
            return show;
        }

        /// <summary>Only for __ToDelete itself: asks, then deletes it with everything in it. There is no undo.</summary>
        async void AskAndDeleteForever(string path)
        {
            if (BaseFolder != null && FileOps.IsInside(BaseFolder, path)) { ShowToast("Darin liegt der Hauptordner. Hebe zuerst die Markierung auf (H).", false); return; }
            if (ConfirmForever()) await DeleteForever(path);
        }

        bool ConfirmForever()
        {
            bool sure = new ConfirmDialog("Ordner endgültig löschen?",
                "Soll „" + RejectName + "“ mit allen Dateien und Ordnern darin endgültig gelöscht werden?\n\nDie Dateien kommen nicht in den Papierkorb, und Strg+Z holt sie nicht zurück.",
                "Ja", "Nein") { Owner = this }.ShowDialog() == true;
            PhotoGrid.Focus();
            return sure;
        }

        async Task DeleteForever(string path)
        {
            if (FileOps.IsInside(folder, path)) OpenFolder(Path.GetDirectoryName(path));
            StopVideo();
            ThumbnailLoader.Clear();
            Operation op = await Run(() => FileOps.DeleteForever(path));
            List<Operation> newestFirst = history.ToList();
            FileOps.Forget(newestFirst, path);
            history.Clear();
            undone.Clear();
            foreach (Operation o in Enumerable.Reverse(newestFirst).Where(o => o.Steps.Count > 0)) history.Push(o);
            Finish(op, false);
            if (op.Errors.Count == 0) ShowToast(op.Label, false);
            string show = folder;
            OpenFolder(show);
            LoadFolder(show);
        }

        /// <summary>Empty folders are removed, others move to __ToDelete. The view goes to the parent folder.</summary>
        public void DeleteFolder(string path)
        {
            if (FileOps.Same(path, mainFolder)) return;
            if (FileOps.Same(Path.GetFileName(path), RejectName)) { AskAndDeleteForever(path); return; }
            if (!ConfirmFavoritesIn(new List<string> { path }))
            {
                // The folder is still the one that is meant.
                if (FileOps.Same(path, folder)) SetClickedFolder(path);
                return;
            }
            if (FileOps.IsInside(folder, path)) OpenFolder(Path.GetDirectoryName(path));
            string target = RejectTarget(path);
            List<KeyValuePair<string, int>> numbered = settings.NumberedInside(path);
            ChangeFolder(delegate
            {
                Operation op = FileOps.DeleteFolder(path, target);
                FileOps.RemoveFavorites(op, target, new string[0]);
                op.Numbered = numbered;
                return op;
            });
        }

        /// <summary>The marked folder and the folders around it cannot go into the __ToDelete inside them.</summary>
        string RejectTarget(string path) { return !FileOps.Same(path, RejectPath) && FileOps.IsInside(RejectPath, path) ? Below(mainFolder, RejectName) : RejectPath; }

        /// <summary>Null if the folder can be dissolved.</summary>
        string DissolveProblem(string path)
        {
            return FileOps.Same(path, mainFolder) ? "Der oberste Ordner lässt sich nicht auflösen."
                : BaseFolder != null && FileOps.Same(path, BaseFolder) ? "Der Hauptordner lässt sich nicht auflösen. Hebe zuerst die Markierung auf (H)."
                : IsReference(path) ? "Der Referenzordner lässt sich nicht auflösen. Hebe zuerst die Markierung auf (R)."
                : IsSpecial(Path.GetFileName(path)) ? "Dieser Ordner gehört zu einer Funktion und lässt sich nicht auflösen." : null;
        }

        /// <summary>Moves everything in the folder one level up and removes the folder. The view goes to the parent folder.</summary>
        public void DissolveFolder(string path)
        {
            string problem = DissolveProblem(path);
            if (problem != null) { ShowToast(problem, false); return; }
            if (FileOps.IsInside(folder, path))
            {
                // Like a click on the parent folder: the keys are about folders from here on.
                ShowFolder(Path.GetDirectoryName(path));
                ScrollToFolder(Path.GetDirectoryName(path));
            }
            List<KeyValuePair<string, int>> numbered = settings.NumberedInside(path);
            ChangeFolder(delegate
            {
                Operation op = FileOps.DissolveFolder(path);
                op.Numbered = numbered;
                return op;
            });
        }

        // ---------------------------------------------------------------- several folders

        /// <summary>Folders chosen with Ctrl or Shift. Not empty: the keys, dragging and the menu are about all of them.</summary>
        readonly List<string> picked = new List<string>();
        string pickFrom, pickTo;

        void ClearPicks()
        {
            pickFrom = pickTo = null;
            if (picked.Count == 0) return;
            picked.Clear();
            ShowPicks();
        }

        void ShowPicks()
        {
            foreach (FolderNode root in Tree.Items)
                foreach (FolderNode n in root.Loaded()) n.IsPicked = picked.Exists(p => FileOps.Same(p, n.FullPath));
        }

        /// <summary>Ctrl: adds the folder or takes it out. The open folder is chosen already, unless the other one is inside it.</summary>
        public void PickFolder(string path)
        {
            if (FileOps.Same(path, mainFolder)) { ShowToast("Der oberste Ordner lässt sich nicht mit auswählen.", false); return; }
            if (picked.Count == 0 && folder != null && !FileOps.IsInside(path, folder) && !FileOps.Same(folder, mainFolder)) picked.Add(folder);
            if (picked.RemoveAll(p => FileOps.Same(p, path)) == 0) picked.Add(path);
            pickFrom = pickTo = path;
            AfterPick();
        }

        /// <summary>Shift: all visible folders from the last clicked one to this one.</summary>
        public void PickRange(string path)
        {
            List<FolderNode> nodes = Tree.Items.Cast<FolderNode>().SelectMany(n => n.Visible()).ToList();
            string from = pickFrom ?? folder;
            int a = nodes.FindIndex(n => FileOps.Same(n.FullPath, from)), b = nodes.FindIndex(n => FileOps.Same(n.FullPath, path));
            if (b < 0) return;
            if (a < 0) a = b;
            pickFrom = nodes[a].FullPath;
            pickTo = path;
            picked.Clear();
            picked.AddRange(nodes.Skip(Math.Min(a, b)).Take(Math.Abs(a - b) + 1).Select(n => n.FullPath).Where(p => !FileOps.Same(p, mainFolder)));
            AfterPick();
            ScrollToFolder(path);
        }

        void StepPick(int step)
        {
            List<FolderNode> nodes = Tree.Items.Cast<FolderNode>().SelectMany(n => n.Visible()).ToList();
            int i = nodes.FindIndex(n => FileOps.Same(n.FullPath, pickTo ?? folder)) + step;
            if (i >= 0 && i < nodes.Count) PickRange(nodes[i].FullPath);
        }

        void AfterPick()
        {
            ViewGrid.IsChecked = true;
            PhotoGrid.UnselectAll();
            PhotoGrid.Focus();
            clickedFolder = folder;
            ShowPicks();
            UpdateInfo();
            ShowToast(picked.Count == 0 ? "Kein Ordner ausgewählt." : FoldersText(picked.Count) + " ausgewählt", false);
        }

        static string FoldersText(int n) { return n == 1 ? "1 Ordner" : n + " Ordner"; }

        /// <summary>The chosen folders that still exist. A folder inside another chosen one moves with it.</summary>
        List<string> OuterPicks() { return picked.Where(p => Directory.Exists(p) && !picked.Exists(o => !FileOps.Same(o, p) && FileOps.IsInside(p, o))).ToList(); }

        /// <summary>Keys while folders are chosen. False: the key is about something else.</summary>
        bool PickedKey(Key key)
        {
            int number = DigitOf(key);
            if (number > 0)
            {
                Target t = Targets.Find(x => x.Number == number);
                if (t == null) ShowToast("Die Taste " + DigitText(number) + " gehört zu keinem Ordner.", false);
                else MovePicked(OuterPicks(), t.FullPath);
                return true;
            }
            switch (key)
            {
                case Key.X: DissolvePicked(); return true;
                case Key.Delete: DeletePicked(); return true;
                case Key.E: FinishPicked(); return true;
                case Key.N: GroupPicked(false); return true;
                case Key.Space: GroupPicked(true); return true;
                case Key.H:
                case Key.R:
                case Key.F2: ShowToast("Das geht nur mit einem einzelnen Ordner. Esc hebt die Auswahl auf.", false); return true;
                case Key.Escape: LeaveFiles(); return true;
            }
            return false;
        }

        /// <summary>Does the same with several folders, as one step for undo. leaves: the folders are gone afterwards.</summary>
        void ChangePicked(List<string> paths, bool leaves, Func<string, Operation> one, Func<int, string> label)
        {
            if (paths.Count == 0) { ClearPicks(); return; }
            string show = folder;
            while (leaves && show != null && paths.Exists(p => FileOps.IsInside(show, p))) show = Path.GetDirectoryName(show);
            ClearPicks();
            if (!FileOps.Same(show, folder)) ShowFolder(show); else SetClickedFolder(folder);
            Dictionary<string, KeyValuePair<string, int>> numbered = new Dictionary<string, KeyValuePair<string, int>>(StringComparer.OrdinalIgnoreCase);
            foreach (string p in paths) foreach (KeyValuePair<string, int> n in settings.NumberedInside(p)) numbered[n.Key] = n;
            ChangeFolder(delegate
            {
                Operation total = new Operation();
                int done = 0;
                foreach (string p in WorkProgress.Each(paths))
                {
                    Operation op = one(p);
                    if (op.Steps.Count > 0) done++;
                    FileOps.Append(total, op);
                }
                total.Numbered = numbered.Values.ToList();
                total.Label = label(done);
                return total;
            });
        }

        void MovePicked(List<string> paths, string target)
        {
            if (paths.Exists(p => FileOps.IsInside(target, p) && !FileOps.Same(target, p))) { ShowToast("Der Zielordner liegt in einem der ausgewählten Ordner.", false); return; }
            paths = paths.Where(p => !FileOps.Same(p, target) && !FileOps.Same(Path.GetDirectoryName(p), target.TrimEnd('\\'))).ToList();
            string name = Path.GetFileName(target.TrimEnd('\\'));
            if (paths.Count == 0) { ShowToast("Liegt schon in „" + name + "“.", false); return; }
            if (FileOps.Same(target, RejectPath) && !ConfirmFavoritesIn(paths)) return;
            ChangePicked(paths, false, p => FileOps.MoveFolder(p, target), n => FoldersText(n) + " nach „" + name + "“ verschoben");
        }

        void DeletePicked()
        {
            List<string> paths = OuterPicks();
            if (paths.Exists(p => FileOps.Same(Path.GetFileName(p), RejectName))) { ShowToast("„" + RejectName + "“ lässt sich nur einzeln löschen.", false); return; }
            if (!ConfirmFavoritesIn(paths)) return;
            Dictionary<string, string> targets = paths.ToDictionary(p => p, p => RejectTarget(p));
            ChangePicked(paths, true, delegate(string p)
            {
                Operation op = FileOps.DeleteFolder(p, targets[p]);
                FileOps.RemoveFavorites(op, targets[p], new string[0]);
                return op;
            }, n => FoldersText(n) + " gelöscht");
        }

        void DissolvePicked()
        {
            // The innermost first: its files then go up with the folder around it.
            List<string> paths = picked.Where(p => Directory.Exists(p)).OrderByDescending(p => p.Length).ToList();
            foreach (string p in paths)
            {
                string problem = DissolveProblem(p);
                if (problem != null) { ShowToast("„" + Path.GetFileName(p) + "“: " + problem, false); return; }
            }
            ChangePicked(paths, true, p => FileOps.DissolveFolder(p), n => FoldersText(n) + " aufgelöst");
        }

        /// <summary>Marks all as finished, or removes the marks if all have one.</summary>
        void FinishPicked()
        {
            bool remove = picked.TrueForAll(p => settings.DoneFolders.Exists(d => FileOps.Same(d, p)));
            settings.DoneFolders.RemoveAll(d => picked.Exists(p => FileOps.Same(d, p)));
            if (!remove) settings.DoneFolders.AddRange(picked);
            SaveSettings();
            ShowKeys();
            ShowToast(FoldersText(picked.Count) + (remove ? ": Erledigt-Markierung entfernt." : " als erledigt markiert."), false);
        }

        /// <summary>A new folder beside the first one that takes all of them.</summary>
        /// <param name="atOnce">Without the dialog, with the suggested name.</param>
        void GroupPicked(bool atOnce)
        {
            List<string> paths = OuterPicks();
            if (paths.Count == 0) return;
            string parent = Path.GetDirectoryName(paths[0]);
            if (atOnce) { MovePicked(paths, Path.Combine(parent, NewFolderDialog.Suggestion(NamesIn(parent)))); return; }
            NewFolderDialog dlg = new NewFolderDialog(NamesIn(parent), paths.Count, true) { Owner = this };
            bool ok = dlg.ShowDialog() == true;
            PhotoGrid.Focus();
            if (!ok) return;
            if (dlg.MoveSelection) MovePicked(paths, Path.Combine(parent, dlg.FolderName)); else AddTarget(parent, dlg.FolderName);
        }

        void PickedMenu(ContextMenu m)
        {
            string n = FoldersText(picked.Count);
            bool done = picked.TrueForAll(p => settings.DoneFolders.Exists(d => FileOps.Same(d, p)));
            AddMenu(m, done ? n + ": Erledigt-Markierung entfernen" : n + " als erledigt markieren", KeyMap.Current.Label("Done"), true, delegate { FinishPicked(); });
            m.Items.Add(new Separator());
            AddMenu(m, n + " in neuen Ordner …", KeyMap.Current.Label("NewFolder"), true, delegate { GroupPicked(false); });
            AddMenu(m, n + " auflösen", KeyMap.Current.Label("Dissolve"), true, delegate { DissolvePicked(); });
            AddMenu(m, n + " löschen", KeyMap.Current.Label("Delete"), true, delegate { DeletePicked(); });
        }

        FolderNode pressedNode;
        bool pressedTwice;
        /// <summary>The last click opened it, so the second one of a double click must not close it again.</summary>
        FolderNode openedByClick;

        static bool OnArrow(object source)
        {
            DependencyObject o = source as DependencyObject;
            while (o is Visual && !(o is TreeViewItem))
            {
                if (o is System.Windows.Controls.Primitives.ToggleButton) return true;
                o = VisualTreeHelper.GetParent(o);
            }
            return false;
        }

        // The folder opens when the button is released, so that dragging it does not open it.
        void OnTreeMouseDown(object sender, MouseButtonEventArgs e)
        {
            pressedNode = OnArrow(e.OriginalSource) ? null : NodeAt(e.OriginalSource);
            dragStart = e.GetPosition(this);
            pressedTwice = e.ClickCount % 2 == 0;
            if (pressedNode != null) e.Handled = true;
        }

        void OnTreeMouseMove(object sender, MouseEventArgs e)
        {
            if (pressedNode == null || e.LeftButton != MouseButtonState.Pressed) return;
            Vector d = e.GetPosition(this) - dragStart;
            if (Math.Abs(d.X) < SystemParameters.MinimumHorizontalDragDistance && Math.Abs(d.Y) < SystemParameters.MinimumVerticalDragDistance) return;
            string path = pressedNode.FullPath;
            pressedNode = null;
            if (FileOps.Same(path, mainFolder)) return;
            // All chosen folders, unless another one is dragged.
            string moving = picked.Exists(p => FileOps.Same(p, path)) ? string.Join("|", OuterPicks()) : path;
            DragDrop.DoDragDrop(Tree, new DataObject(FolderFormat, moving), DragDropEffects.Move);
            MarkDrop(null);
        }

        void OnTreeMouseUp(object sender, MouseButtonEventArgs e)
        {
            FolderNode n = pressedNode;
            pressedNode = null;
            if (n == null) return;
            if (Keyboard.Modifiers == ModifierKeys.Control) PickFolder(n.FullPath);
            else if (Keyboard.Modifiers == ModifierKeys.Shift) PickRange(n.FullPath);
            else
            {
                GoToFolder(n.FullPath);
                // A click opens a closed folder and never closes one. Only a double click on an open folder does.
                bool opens = !n.IsExpanded && n.Children.Count > 0;
                if (opens) n.IsExpanded = true;
                else if (pressedTwice && n != openedByClick) n.IsExpanded = false;
                openedByClick = opens ? n : null;
            }
        }

        /// <summary>Opens the folder above or below in the visible tree, as if it was clicked. Stops at both ends.</summary>
        void StepFolder(int step)
        {
            List<FolderNode> nodes = Tree.Items.Cast<FolderNode>().SelectMany(n => n.Visible()).ToList();
            int i = nodes.FindIndex(n => FileOps.Same(n.FullPath, folder)) + step;
            if (i < 0 || i >= nodes.Count) return;
            GoToFolder(nodes[i].FullPath);
            ScrollToFolder(nodes[i].FullPath);
        }

        void ShowFolder(string path)
        {
            ViewGrid.IsChecked = true; // a folder always opens in the grid, also the open one
            OpenFolder(path);
            SetClickedFolder(path);
            PhotoGrid.Focus();
        }

        void ScrollToFolder(string path)
        {
            ItemsControl parent = Tree;
            while (parent != null)
            {
                FolderNode next = parent.Items.Cast<FolderNode>().FirstOrDefault(n => n != null && FileOps.IsInside(path, n.FullPath));
                TreeViewItem item = next == null ? null : parent.ItemContainerGenerator.ContainerFromItem(next) as TreeViewItem;
                // Only its own row: the item itself includes all folders below.
                if (item != null && FileOps.Same(next.FullPath, path)) { item.BringIntoView(new Rect(0, 0, 1, 30)); return; }
                parent = item;
            }
        }

        static bool CanDropFolder(string path, FolderNode target)
        {
            if (path == null || target == null) return false;
            string[] paths = path.Split('|');
            return !paths.Any(p => FileOps.IsInside(target.FullPath, p)) && paths.Any(p => !FileOps.Same(Path.GetDirectoryName(p), target.FullPath.TrimEnd('\\')));
        }

        void OnTreeMenu(object sender, ContextMenuEventArgs e)
        {
            FolderNode n = NodeAt(e.OriginalSource);
            if (n == null) { e.Handled = true; return; }
            if (picked.Count > 1 && picked.Exists(p => FileOps.Same(p, n.FullPath))) { Tree.ContextMenu.Items.Clear(); PickedMenu(Tree.ContextMenu); return; }
            ClearPicks();
            // The keys in the menu are about this folder from now on, also the delete key.
            if (FileOps.Same(n.FullPath, folder ?? "")) SetClickedFolder(n.FullPath);
            ContextMenu m = Tree.ContextMenu;
            m.Items.Clear();
            bool marked = BaseFolder != null && FileOps.Same(n.FullPath, BaseFolder);
            if (marked || !(IsSpecial(n.Name) || n.IsSortedOut))
                AddMenu(m, marked ? "Hauptordner-Markierung entfernen" : "Als Hauptordner markieren", FileOps.Same(n.FullPath, folder ?? "") ? KeyMap.Current.Label("MarkBase") : "", true, delegate { MarkBase(marked ? null : n.FullPath); });
            bool reference = IsReference(n.FullPath);
            if (reference || (CanBeReference(n.FullPath) && !marked))
                AddMenu(m, reference ? "Referenzordner-Markierung entfernen" : "Als Referenzordner markieren", FileOps.Same(n.FullPath, folder ?? "") ? KeyMap.Current.Label("Reference") : "", true, delegate { MarkReference(reference ? null : n.FullPath); });
            AddMenu(m, n.IsDone ? "Erledigt-Markierung entfernen" : "Als erledigt markieren", FileOps.Same(n.FullPath, folder ?? "") ? KeyMap.Current.Label("Done") : "", true, delegate { ToggleDone(n.FullPath); });
            if (n.Children.Count > 0)
            {
                AddMenu(m, "Alle untergeordneten Ordner öffnen", "", true, delegate { OpenBelow(n); });
                AddMenu(m, "Alle untergeordneten Ordner schließen", "", n.Loaded().Skip(1).Any(c => c.IsExpanded), delegate { CloseBelow(n); });
            }
            if (!FileOps.Same(n.FullPath, mainFolder) && !marked)
            {
                if (CanHaveKey(n.FullPath)) AddKeyMenu(m, n.FullPath);
                else if (!n.IsSystem && !n.IsSortedOut) AddMenu(m, "Zifferntaste (nur für Ordner im Hauptordner)", "", false, null);
            }
            m.Items.Add(new Separator());
            AddMenu(m, "Neuer Unterordner …", FileOps.Same(n.FullPath, folder ?? "") ? KeyMap.Current.Label("NewFolder") : "", true, delegate { NewFolderIn(n.FullPath, false); });
            if (!FileOps.Same(n.FullPath, mainFolder))
            {
                AddMenu(m, "Umbenennen …", FileOps.Same(n.FullPath, folder ?? "") ? KeyMap.Current.Label("Rename") : "", true, delegate { RenameFolder(n.FullPath); });
                AddMenu(m, "Ordner auflösen", FileOps.Same(n.FullPath, folder ?? "") ? KeyMap.Current.Label("Dissolve") : "", true, delegate { DissolveFolder(n.FullPath); });
                AddMenu(m, "Ordner löschen", FileOps.Same(n.FullPath, folder ?? "") ? KeyMap.Current.Label("Delete") : "", true, delegate { DeleteFolder(n.FullPath); });
            }
            m.Items.Add(new Separator());
            AddMenu(m, "Im Windows-Explorer öffnen", "", true, delegate { Process.Start("explorer.exe", "\"" + n.FullPath + "\""); });
        }

        /// <summary>All folders that share the keys 1 to 9 with this one.</summary>
        List<Target> KeysBeside(string path)
        {
            if (BaseFolder != null) return Targets;
            string parent = Path.GetDirectoryName(path);
            List<Target> list = settings.TargetsOf(parent).Where(t => t.Number >= 1 && t.Number <= 9).ToList();
            foreach (Target t in list) t.FullPath = Path.Combine(parent, t.Name);
            return list;
        }

        /// <summary>With a main folder the way from there, because names can be there several times.</summary>
        string KeyName(Target t) { return BaseFolder == null ? t.Name : t.FullPath.Substring(BaseFolder.TrimEnd('\\').Length + 1); }

        void AddKeyMenu(ContextMenu m, string path)
        {
            List<Target> list = KeysBeside(path);
            Target own = list.Find(t => FileOps.Same(t.FullPath, path));
            MenuItem keys = new MenuItem { Header = new TextBlock { Text = "Zifferntaste" }, InputGestureText = own == null ? "" : DigitText(own.Number) };
            for (int i = 1; i <= 9; i++)
            {
                int number = i;
                Target other = list.Find(t => t.Number == number);
                MenuItem item = new MenuItem { Header = new TextBlock { Text = DigitText(number) }, InputGestureText = other == null ? "frei" : other == own ? "✓" : KeyName(other), IsEnabled = other == null || other != own };
                item.Click += delegate { AssignKey(path, number); };
                keys.Items.Add(item);
            }
            if (own != null)
            {
                MenuItem none = new MenuItem { Header = new TextBlock { Text = "Entfernen" } };
                none.Click += delegate { AssignKey(path, 0); };
                keys.Items.Add(none);
            }
            m.Items.Add(keys);
        }

        /// <summary>Keys are only given by the user. A key that another folder has moves to this one. 0 removes the key.</summary>
        public void AssignKey(string path, int number)
        {
            if (BaseFolder != null && !CanHaveKey(path)) return;
            string parent = Path.GetDirectoryName(path), name = Path.GetFileName(path);
            Target before = number == 0 ? null : KeysBeside(path).Find(t => t.Number == number && !FileOps.Same(t.FullPath, path));
            string beforeName = before == null ? null : KeyName(before);
            List<Target> list = settings.TargetsOf(parent);
            list.RemoveAll(t => FileOps.Same(t.Name, name) || t == before);
            // With a main folder the number is unique below it.
            if (BaseFolder != null && number > 0)
                foreach (FolderTargets f in KeyLists) f.Targets.RemoveAll(t => t.Number == number);
            Settings.Place(list, name, number);
            if (folder != null) home = HomeOf(folder);
            RefreshTargets();
            SaveSettings();
            ShowToast(number == 0 ? "„" + name + "“ hat keine Zifferntaste mehr." : "Taste " + DigitText(number) + ": „" + name + "“" + (before == null ? "" : " (bisher „" + beforeName + "“)"), false);
        }

        /// <summary>Marks a folder as finished or removes the mark. It is only a note for the user and changes nothing else.</summary>
        public void ToggleDone(string path)
        {
            bool removed = settings.DoneFolders.RemoveAll(p => FileOps.Same(p, path)) > 0;
            if (!removed) settings.DoneFolders.Add(path);
            string name = Path.GetFileName(path.TrimEnd('\\'));
            ShowToast((name.Length == 0 ? path : name) + (removed ? ": Erledigt-Markierung entfernt." : " ist als erledigt markiert."), false);
            SaveSettings();
            ShowKeys();
        }

        /// <summary>Only one folder of the open tree is marked. null removes the mark.</summary>
        public void MarkBase(string path)
        {
            SetBase(path);
            if (folder != null) LoadFolder(folder);
            OpenTree();
        }

        void SetBase(string path)
        {
            settings.BaseFolders.RemoveAll(p => FileOps.IsInside(p, mainFolder));
            if (path != null) settings.BaseFolders.Insert(0, path);
            // A folder cannot be compared with itself or with one around it.
            if (path != null && FileOps.IsInside(path, settings.ReferenceFolder)) settings.ReferenceFolder = null;
            SaveSettings();
        }

        /// <summary>The name contains a date like 2024-07-15, also with text around it.</summary>
        static bool HasDate(string path)
        {
            DateTime day;
            return System.Text.RegularExpressions.Regex.Matches(Path.GetFileName(path.TrimEnd('\\')), @"(?<!\d)[0-9]{4}-[0-9]{2}-[0-9]{2}(?!\d)").Cast<System.Text.RegularExpressions.Match>()
                .Any(m => DateTime.TryParseExact(m.Value, "yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.None, out day));
        }

        static int Level(string path) { return path.TrimEnd('\\').Count(c => c == '\\'); }

        /// <summary>The folder itself or the one around it that is as deep in the tree as the given level. Null if the folder is higher up.</summary>
        static string AtLevel(string path, int level)
        {
            while (path != null && Level(path) > level) path = Path.GetDirectoryName(path);
            return path != null && Level(path) == level ? path : null;
        }

        /// <summary>
        /// The user goes to this folder in the tree. From one day to another on the same level the mark of the main folder comes along.
        /// A folder inside the other day counts as well, then the day around it is marked.
        /// The tree stays as it is: if rows moved now, the second click of a double click would hit another folder.
        /// </summary>
        void GoToFolder(string path)
        {
            string marked = BaseFolder, day = marked == null ? null : AtLevel(path, Level(marked));
            bool follows = day != null && !FileOps.Same(marked, day) && HasDate(marked) && HasDate(day) && Directory.Exists(path) && !IsSpecial(Path.GetFileName(day)) && !IsSortedOut(day)
                // Something that works in the main folder is running, or the reference folder would lose its mark.
                && initializing == null && !(searching != null && searchesMain) && !FileOps.IsInside(day, settings.ReferenceFolder);
            if (follows)
            {
                SetBase(day);
                closedFor = day;
                if (FileOps.Same(path, folder ?? "")) LoadFolder(path);
            }
            ShowFolder(path);
            if (follows) ShowToast("Hauptordner: " + Path.GetFileName(day.TrimEnd('\\')), false);
        }

        async void MoveToTarget(Target t) { if (folder != null && t != null) await MoveSelected(t.FullPath, t.Name); }

        void OnReject(object sender, RoutedEventArgs e) { DeleteSelection(); PhotoGrid.Focus(); }

        // ---------------------------------------------------------------- drag and drop

        Point dragStart;
        PhotoItem pressed;
        bool selectOnUp;

        static PhotoItem ItemAt(object source)
        {
            DependencyObject o = source as DependencyObject;
            while (o != null && !(o is ListBoxItem)) o = o is Visual ? VisualTreeHelper.GetParent(o) : LogicalTreeHelper.GetParent(o);
            return o == null ? null : ((ListBoxItem)o).DataContext as PhotoItem;
        }

        static bool OnStarButton(object source)
        {
            DependencyObject o = source as DependencyObject;
            while (o is Visual && !(o is ListBoxItem))
            {
                if (o is Button) return true;
                o = VisualTreeHelper.GetParent(o);
            }
            return false;
        }

        void OnGridMouseDown(object sender, MouseButtonEventArgs e)
        {
            bandFrom = null;
            if (OnStarButton(e.OriginalSource))
            {
                pressed = null;
                selectOnUp = false;
                // The next picture moves under the cursor: a double click must not take it along.
                if (e.ClickCount > 1) e.Handled = true;
                return;
            }
            ListBox list = (ListBox)sender;
            pressed = ItemAt(e.OriginalSource);
            dragStart = e.GetPosition(this);
            selectOnUp = false;
            // Between the pictures a rectangle starts. On a picture, a name or anything selected the files are dragged.
            if (list == PhotoGrid && e.ClickCount == 1 && StartsBand(e.OriginalSource, pressed))
            {
                VirtualizingWrapPanel panel = FindChild<VirtualizingWrapPanel>(PhotoGrid);
                if (panel != null) bandFrom = InContent(e.GetPosition(panel), panel);
                bandBefore = Selected();
            }
            if (pressed == null || Keyboard.Modifiers != ModifierKeys.None) return;
            anchor = view.IndexOf(pressed);
            // Keep a multiple selection while it may still become a drag.
            if (list.SelectedItems.Count > 1 && list.SelectedItems.Contains(pressed) && e.ClickCount == 1)
            {
                selectOnUp = true;
                e.Handled = true;
            }
        }

        void OnGridMouseMove(object sender, MouseEventArgs e)
        {
            if ((pressed == null && bandFrom == null) || e.LeftButton != MouseButtonState.Pressed) return;
            Vector d = e.GetPosition(this) - dragStart;
            if (Math.Abs(d.X) < SystemParameters.MinimumHorizontalDragDistance && Math.Abs(d.Y) < SystemParameters.MinimumVerticalDragDistance) return;
            if (bandFrom != null)
            {
                pressed = null;
                e.Handled = true;
                StartBand(bandFrom.Value, (Keyboard.Modifiers & (ModifierKeys.Control | ModifierKeys.Shift)) != 0);
                // The layer takes the mouse, not the list: that would select and scroll by itself.
                if (!BandLayer.CaptureMouse()) EndBand(false);
                return;
            }
            bool drag = PhotoGrid.SelectedItems.Contains(pressed);
            pressed = null;
            selectOnUp = false;
            // Own format only: other programs must not move files past the log.
            if (drag) DragDrop.DoDragDrop((DependencyObject)sender, new DataObject(DragFormat, "x"), DragDropEffects.Move);
        }

        void OnGridMouseUp(object sender, MouseButtonEventArgs e)
        {
            if (selectOnUp && pressed != null) SelectIndex(view.IndexOf(pressed));
            pressed = null;
            bandFrom = null;
            selectOnUp = false;
        }

        // ---------------------------------------------------------------- rectangle that selects files

        Point? bandFrom; // from the top of the first row, so it stays in place while scrolling
        bool banding, bandAdds;
        List<PhotoItem> bandBefore = new List<PhotoItem>();
        DispatcherTimer bandTimer;

        bool StartsBand(object source, PhotoItem item)
        {
            for (DependencyObject o = source as DependencyObject; o is Visual; o = VisualTreeHelper.GetParent(o))
                if (o is System.Windows.Controls.Primitives.ScrollBar) return false;
            return item == null || !(source is Image || source is TextBlock || PhotoGrid.SelectedItems.Contains(item));
        }

        static Point InContent(Point p, VirtualizingWrapPanel panel) { return new Point(p.X, p.Y + panel.VerticalOffset); }

        /// <summary>add: what was selected before stays selected.</summary>
        public void StartBand(Point from, bool add)
        {
            bandFrom = from;
            bandAdds = add;
            banding = true;
            if (bandTimer == null)
            {
                bandTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(30) };
                bandTimer.Tick += delegate { ScrollBand(); };
            }
            bandTimer.Start();
        }

        /// <summary>Selects all files the rectangle touches. The preview follows at the end.</summary>
        public void MoveBand(Point to)
        {
            VirtualizingWrapPanel panel = FindChild<VirtualizingWrapPanel>(PhotoGrid);
            if (!banding || panel == null) return;
            Rect area = new Rect(bandFrom.Value, to);
            Point corner = panel.TranslatePoint(new Point(area.X, area.Y - panel.VerticalOffset), BandLayer);
            Canvas.SetLeft(Band, corner.X);
            Canvas.SetTop(Band, corner.Y);
            Band.Width = area.Width;
            Band.Height = area.Height;
            Band.Visibility = Visibility.Visible;
            HashSet<PhotoItem> want = new HashSet<PhotoItem>(panel.IndexesIn(area, view.Count).Select(i => view[i]));
            if (bandAdds) want.UnionWith(bandBefore.Where(p => PhotoGrid.Items.Contains(p)));
            ChangeSelection(want);
        }

        void ChangeSelection(HashSet<PhotoItem> want)
        {
            List<PhotoItem> now = PhotoGrid.SelectedItems.Cast<PhotoItem>().ToList();
            if (want.SetEquals(now)) return;
            syncing = true;
            foreach (PhotoItem p in now.Where(p => !want.Contains(p))) PhotoGrid.SelectedItems.Remove(p);
            want.ExceptWith(now);
            foreach (PhotoItem p in want) PhotoGrid.SelectedItems.Add(p);
            syncing = false;
            UpdateInfo();
        }

        /// <summary>keep: false brings back what was selected before.</summary>
        public void EndBand(bool keep)
        {
            if (!banding) return;
            banding = false;
            bandFrom = null;
            bandTimer.Stop();
            Band.Visibility = Visibility.Collapsed;
            BandLayer.ReleaseMouseCapture();
            if (!keep) ChangeSelection(new HashSet<PhotoItem>(bandBefore.Where(p => PhotoGrid.Items.Contains(p))));
            HashSet<PhotoItem> selected = new HashSet<PhotoItem>(PhotoGrid.SelectedItems.Cast<PhotoItem>());
            if (current == null || !selected.Contains(current)) current = view.FirstOrDefault(selected.Contains);
            if (current != null) anchor = view.IndexOf(current);
            AfterSelection();
            PhotoGrid.Focus();
        }

        /// <summary>Goes on scrolling while the mouse is above or below the grid, faster with more distance.</summary>
        void ScrollBand()
        {
            VirtualizingWrapPanel panel = FindChild<VirtualizingWrapPanel>(PhotoGrid);
            if (!banding || panel == null || !BandLayer.IsMouseCaptured) return;
            double y = Mouse.GetPosition(panel).Y, beyond = y < 0 ? y : Math.Max(0, y - panel.ViewportHeight);
            if (beyond == 0) return;
            panel.SetVerticalOffset(panel.VerticalOffset + Math.Max(-60, Math.Min(60, beyond / 2)));
            FollowMouse(panel);
        }

        void FollowMouse(VirtualizingWrapPanel panel)
        {
            Point p = Mouse.GetPosition(panel);
            MoveBand(InContent(new Point(p.X, Math.Max(0, Math.Min(panel.ViewportHeight, p.Y))), panel));
        }

        void OnBandMove(object sender, MouseEventArgs e)
        {
            VirtualizingWrapPanel panel = FindChild<VirtualizingWrapPanel>(PhotoGrid);
            if (banding && panel != null) FollowMouse(panel);
        }

        void OnBandWheel(object sender, MouseWheelEventArgs e)
        {
            VirtualizingWrapPanel panel = FindChild<VirtualizingWrapPanel>(PhotoGrid);
            if (!banding || panel == null) return;
            if (e.Delta > 0) panel.MouseWheelUp(); else panel.MouseWheelDown();
            FollowMouse(panel);
            e.Handled = true;
        }

        void OnBandUp(object sender, MouseButtonEventArgs e) { EndBand(true); }
        void OnBandLost(object sender, MouseEventArgs e) { EndBand(true); }

        static FolderNode NodeAt(object source)
        {
            // Name and count are Run elements, which are content elements and no FrameworkElement.
            FrameworkContentElement text = source as FrameworkContentElement;
            if (text != null) return text.DataContext as FolderNode;
            FrameworkElement f = source as FrameworkElement;
            return f == null ? null : f.DataContext as FolderNode;
        }

        void OnTreeDragOver(object sender, DragEventArgs e)
        {
            string moving = e.Data.GetData(FolderFormat) as string;
            if (moving == null && !e.Data.GetDataPresent(DragFormat)) return;
            FolderNode n = NodeAt(e.OriginalSource);
            if (moving != null && !CanDropFolder(moving, n)) n = null;
            MarkDrop(n);
            e.Effects = n != null ? DragDropEffects.Move : DragDropEffects.None;
            e.Handled = true;
        }

        FolderNode marked;
        void MarkDrop(FolderNode n)
        {
            if (n == marked) return;
            if (marked != null) marked.IsDropTarget = false;
            marked = n;
            if (n != null) n.IsDropTarget = true;
        }

        void OnTreeDragLeave(object sender, DragEventArgs e) { MarkDrop(null); }

        async void OnTreeDrop(object sender, DragEventArgs e)
        {
            FolderNode n = NodeAt(e.OriginalSource);
            MarkDrop(null);
            string moving = e.Data.GetData(FolderFormat) as string;
            if (moving != null)
            {
                e.Handled = true;
                // A question must not open before the drag is over.
                if (n != null && FileOps.Same(n.FullPath, RejectPath)) await Dispatcher.Yield(DispatcherPriority.Background);
                if (CanDropFolder(moving, n) && moving.Contains("|")) MovePicked(moving.Split('|').ToList(), n.FullPath);
                else if (CanDropFolder(moving, n))
                {
                    if (FileOps.Same(n.FullPath, RejectPath) && !ConfirmFavoritesIn(new List<string> { moving })) return;
                    List<KeyValuePair<string, int>> numbered = settings.NumberedInside(moving);
                    ChangeFolder(delegate
                    {
                        Operation op = FileOps.MoveFolder(moving, n.FullPath);
                        op.Numbered = numbered;
                        return op;
                    });
                }
                return;
            }
            if (n == null || !e.Data.GetDataPresent(DragFormat)) return;
            e.Handled = true;
            if (FileOps.Same(n.FullPath, RejectPath)) await Dispatcher.Yield(DispatcherPriority.Background);
            await MoveSelected(n.FullPath, n.Name);
        }

        void OnWindowDragOver(object sender, DragEventArgs e)
        {
            e.Effects = e.Data.GetDataPresent(DataFormats.FileDrop) ? DragDropEffects.Link : DragDropEffects.None;
            e.Handled = true;
        }

        void OnWindowDrop(object sender, DragEventArgs e)
        {
            string[] files = e.Data.GetData(DataFormats.FileDrop) as string[];
            if (files == null || files.Length == 0) return;
            OpenRoot(Directory.Exists(files[0]) ? files[0] : Path.GetDirectoryName(files[0]));
        }

        // ---------------------------------------------------------------- toolbar, menus, keys

        void OnOpenFolder(object sender, RoutedEventArgs e)
        {
            string p = ShellInterop.PickFolder(this, "Ordner mit Fotos öffnen", settings.LastFolder);
            if (p != null) OpenRoot(p);
        }

        void OnRecent(object sender, RoutedEventArgs e)
        {
            ContextMenu m = new ContextMenu { PlacementTarget = RecentButton, Placement = System.Windows.Controls.Primitives.PlacementMode.Bottom };
            foreach (string p in settings.RecentFolders.Where(Directory.Exists))
            {
                string path = p;
                AddMenu(m, path, "", true, delegate { OpenRoot(path); });
            }
            if (m.Items.Count == 0) AddMenu(m, "Noch keine Ordner", "", false, null);
            m.IsOpen = true;
        }

        static void AddMenu(ContextMenu m, string text, string keys, bool enabled, RoutedEventHandler action)
        {
            MenuItem i = new MenuItem { Header = new TextBlock { Text = text }, InputGestureText = keys, IsEnabled = enabled };
            if (action != null) i.Click += action;
            m.Items.Add(i);
        }

        void OnGridMenu(object sender, ContextMenuEventArgs e)
        {
            List<PhotoItem> s = Selected();
            if (s.Count == 0) { e.Handled = true; return; }
            ContextMenu m = PhotoGrid.ContextMenu;
            m.Items.Clear();
            bool rotate = s.Any(p => ImageTools.CanRotate(p.FilePath));
            if (folder != null && IsSortedOut(folder))
            {
                AddMenu(m, "Wiederherstellen", "", true, OnRestore);
                m.Items.Add(new Separator());
            }
            AddMenu(m, "Einzelbildanzeige", KeyMap.Current.Labels("View", " / "), true, delegate { ViewSingle.IsChecked = true; });
            AddMenu(m, s.All(p => p.IsFavorite) ? "Kein Favorit mehr" : "Favorit", KeyMap.Current.Labels("Favorite", " / "), true, delegate { FavoriteSelected(); });
            m.Items.Add(new Separator());
            AddMenu(m, "Umbenennen", KeyMap.Current.Labels("Rename", " / "), true, OnRename);
            AddMenu(m, "Ähnliche Bilder", KeyMap.Current.Labels("Similar", " / "), current != null && current.Kind == MediaKind.Photo, OnGroupSimilar);
            AddMenu(m, "Löschen", KeyMap.Current.Labels("Delete", " / "), true, OnReject);
            m.Items.Add(new Separator());
            AddMenu(m, "Nach links drehen", KeyMap.Current.Labels("RotateLeft", " / "), rotate, OnRotateLeft);
            AddMenu(m, "Nach rechts drehen", KeyMap.Current.Labels("RotateRight", " / "), rotate, OnRotateRight);
            AddMenu(m, "Gerade ausrichten", KeyMap.Current.Labels("Straighten", " / "), rotate, OnStraighten);
            m.Items.Add(new Separator());
            AddMenu(m, "Mit Standardprogramm öffnen", "", true, OnOpenExternal);
            AddMenu(m, "Im Windows-Explorer öffnen", "", true, delegate { Process.Start("explorer.exe", "/select,\"" + s[0].FilePath + "\""); });
        }

        async void FavoriteSelected() { await ToggleFavorite(Selected()); }
        async void OnRotateLeft(object sender, RoutedEventArgs e) { await RotateSelected(3); }
        async void OnStraighten(object sender, RoutedEventArgs e) { await StraightenSelected(); }
        async void OnRotateRight(object sender, RoutedEventArgs e) { await RotateSelected(1); }
        async void OnRename(object sender, RoutedEventArgs e) { await RenameSelected(); }
        async void OnUndo(object sender, RoutedEventArgs e) { await UndoLast(); }
        async void Redo() { await RedoLast(); }
        void OnPrevious(object sender, RoutedEventArgs e) { Navigate(-1, false); PhotoGrid.Focus(); }
        void OnNext(object sender, RoutedEventArgs e) { Navigate(1, false); PhotoGrid.Focus(); }
        void OnPreviewClick(object sender, MouseButtonEventArgs e) { if (current != null) ViewSingle.IsChecked = true; }
        void OnPreviewPlay(object sender, RoutedEventArgs e) { if (current != null) ViewSingle.IsChecked = true; }
        void OnGridDoubleClick(object sender, MouseButtonEventArgs e) { if (ItemAt(e.OriginalSource) != null && !OnStarButton(e.OriginalSource)) ViewSingle.IsChecked = true; }

        void OnOpenExternal(object sender, RoutedEventArgs e)
        {
            if (current == null) return;
            try { Process.Start(current.FilePath); }
            catch (System.ComponentModel.Win32Exception ex) { ShowToast("Öffnen nicht möglich: " + ex.Message, false); }
        }

        void OnTreeSelected(object sender, RoutedPropertyChangedEventArgs<object> e)
        {
            FolderNode n = e.NewValue as FolderNode;
            if (n != null && !FileOps.Same(n.FullPath, folder ?? "")) LoadFolder(n.FullPath);
        }

        void OnFilter(object sender, RoutedEventArgs e)
        {
            ReapplyView();
            if (ready && CountsHits) UpdateCounts();
        }
        void OnClearSearch(object sender, RoutedEventArgs e) { Search.Text = ""; PhotoGrid.Focus(); }

        void OnSearch(object sender, TextChangedEventArgs e)
        {
            ClearSearchButton.Visibility = Search.Text.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
            ReapplyView();
            // The folders follow after a short break in typing.
            searchTimer.Stop();
            searchTimer.Start();
        }
        readonly DispatcherTimer searchTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(250) };

        void OnSortChanged(object sender, SelectionChangedEventArgs e)
        {
            if (!ready) return;
            settings.SortBy = SortBox.SelectedIndex;
            datesReady = all.All(p => p.TakenRead);
            ReapplyView();
        }

        void OnDirection(object sender, RoutedEventArgs e)
        {
            settings.SortDescending = !settings.SortDescending;
            ShowDirection();
            ReapplyView();
        }

        void ShowDirection()
        {
            DirectionButton.Content = settings.SortDescending ? "\uE74B" : "\uE74A";
            DirectionButton.ToolTip = settings.SortDescending ? "Absteigend sortiert. Klicken für aufsteigend." : "Aufsteigend sortiert. Klicken für absteigend.";
        }

        void OnGridWheel(object sender, MouseWheelEventArgs e)
        {
            if ((Keyboard.Modifiers & ModifierKeys.Control) == 0) return;
            ZoomGrid(e.Delta > 0 ? 1 : -1);
            e.Handled = true;
        }

        /// <summary>Larger or smaller tiles, the slider follows.</summary>
        public void ZoomGrid(int steps) { SizeSlider.Value = Math.Max(SizeSlider.Minimum, Math.Min(SizeSlider.Maximum, SizeSlider.Value + steps * 16)); }

        void OnSizeChanged(object sender, RoutedPropertyChangedEventArgs<double> e) { if (ready) ApplyCellSize(); }

        void ApplyCellSize()
        {
            settings.ThumbSize = SizeSlider.Value;
            CellWidth = SizeSlider.Value + 20;
            CellHeight = SizeSlider.Value * 0.8 + 42;
        }

        void OnView(object sender, RoutedEventArgs e)
        {
            if (!ready) return;
            bool single = IsSingle;
            if (single && PhotoGrid.SelectedItems.Count != 1) SelectIndex(current == null ? 0 : view.IndexOf(current));
            // Before the pane appears: otherwise the picture shown there last is visible until the new one is loaded.
            Big.Show(single && current != null ? current.Thumb : null);
            PhotoGrid.Visibility = single ? Visibility.Hidden : Visibility.Visible;
            SinglePane.Visibility = single ? Visibility.Visible : Visibility.Collapsed;
            StripToggle.IsEnabled = single;
            ShowStrip();
            PreviewBox.Visibility = single ? Visibility.Collapsed : Visibility.Visible;
            ShowStatusBar();
            SyncStrip();
            UpdatePreview();
            UpdateInfo();
            // The film strip has no items before its first layout pass.
            Dispatcher.BeginInvoke(DispatcherPriority.Loaded, new Action(delegate
            {
                int i = current == null ? -1 : view.IndexOf(current);
                if (i >= 0) ScrollTo(i);
                PhotoGrid.Focus();
            }));
        }

        void ShowStrip() { Strip.Visibility = IsSingle && StripToggle.IsChecked == true ? Visibility.Visible : Visibility.Collapsed; }

        void OnStripToggle(object sender, RoutedEventArgs e)
        {
            settings.ShowStrip = StripToggle.IsChecked == true;
            ShowStrip();
            Dispatcher.BeginInvoke(DispatcherPriority.Loaded, new Action(delegate
            {
                int i = current == null ? -1 : view.IndexOf(current);
                if (IsSingle && i >= 0) Strip.ScrollIntoView(view[i]);
                PhotoGrid.Focus();
            }));
        }

        GridLength rightWidth;
        double rightMin;

        /// <summary>Without the panel the centre reaches the right edge. Only the buttons above keep their place.</summary>
        void ShowRightPanel()
        {
            bool on = DetailsToggle.IsChecked == true;
            if (on == (RightPanel.Visibility == Visibility.Visible)) return;
            if (!on) { rightWidth = RightColumn.Width; rightMin = RightColumn.MinWidth; }
            RightColumn.MinWidth = on ? rightMin : 0;
            RightColumn.Width = on ? rightWidth : GridLength.Auto;
            RightPanel.Visibility = RightSplitter.Visibility = on ? Visibility.Visible : Visibility.Collapsed;
            Grid.SetColumnSpan(CentrePanel, on ? 1 : 3);
        }

        void OnDetailsToggle(object sender, RoutedEventArgs e)
        {
            // Full screen starts without the panel every time. What the user does there does not count for the window.
            if (!fullscreen) settings.HideDetails = DetailsToggle.IsChecked != true;
            ShowRightPanel();
            // A video in the small preview must not run unseen. The single view goes on as it is.
            if (DetailsToggle.IsChecked != true) StopPreviewVideo();
            else if (!IsSingle) UpdatePreview();
            Dispatcher.BeginInvoke(DispatcherPriority.Loaded, new Action(delegate
            {
                int i = current == null ? -1 : view.IndexOf(current);
                if (i >= 0) ScrollTo(i);
                PhotoGrid.Focus();
            }));
        }

        // ---------------------------------------------------------------- full screen

        bool fullscreen;
        WindowState stateBefore;

        void OnFullscreen(object sender, RoutedEventArgs e) { SetFullscreen(!fullscreen); }

        bool barsShown;
        readonly TranslateTransform barShift = new TranslateTransform();

        /// <summary>In full screen the toolbar lies above the content, which reaches the top edge. It comes when the mouse touches that edge.</summary>
        void ArrangeFullscreen()
        {
            foreach (FrameworkElement part in new FrameworkElement[] { LeftPanel, CentrePanel, RightPanel })
            {
                Grid.SetRow(part, fullscreen ? 0 : 1);
                Grid.SetRowSpan(part, fullscreen ? 2 : 1);
            }
            barsShown = !fullscreen;
            barShift.BeginAnimation(TranslateTransform.YProperty, null);
            barShift.Y = 0;
            foreach (Border bar in new[] { LeftBar, CentreBar, RightBar })
            {
                Panel.SetZIndex(bar, fullscreen ? 10 : 0);
                bar.BeginAnimation(OpacityProperty, null);
                // Not collapsed: the search box must be able to get the focus.
                bar.Opacity = fullscreen ? 0 : 1;
                bar.IsHitTestVisible = !fullscreen;
            }
            DetailsToggle.IsChecked = !fullscreen && !settings.HideDetails;
            ShowRightPanel();
            if (fullscreen) StopPreviewVideo();
            ShowStatusBar();
        }

        /// <summary>y: position of the mouse below the top edge.</summary>
        public void MouseAt(double y, bool pressed)
        {
            if (!fullscreen) return;
            if (!barsShown && y < 6 && !pressed) ShowBars(true);
            // Stays while a list or menu of the toolbar is open and while the user types a search.
            else if (barsShown && y > CentreBar.ActualHeight + 10 && Mouse.Captured == null && !Search.IsKeyboardFocused) ShowBars(false);
        }

        void ShowBars(bool on)
        {
            if (!fullscreen || on == barsShown) return;
            barsShown = on;
            Duration time = TimeSpan.FromMilliseconds(200);
            if (on && barShift.Y == 0) barShift.Y = -CentreBar.ActualHeight;
            barShift.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(on ? 0 : -CentreBar.ActualHeight, time) { EasingFunction = new CubicEase() });
            foreach (Border bar in new[] { LeftBar, CentreBar, RightBar })
            {
                bar.BeginAnimation(OpacityProperty, new DoubleAnimation(on ? 1 : 0, time));
                bar.IsHitTestVisible = on;
            }
        }

        /// <summary>In full screen there is no status bar. Only its messages appear, above the picture, without changing its size.</summary>
        void ShowStatusBar()
        {
            StatusBar.Visibility = !fullscreen || Toast.Visibility == Visibility.Visible ? Visibility.Visible : Visibility.Collapsed;
            Status.Visibility = fullscreen ? Visibility.Collapsed : Visibility.Visible;
            SizePanel.Visibility = fullscreen || IsSingle ? Visibility.Collapsed : Visibility.Visible;
            Grid.SetRow(StatusBar, fullscreen ? 0 : 3);
            StatusBar.VerticalAlignment = fullscreen ? VerticalAlignment.Top : VerticalAlignment.Stretch;
            StatusBar.HorizontalAlignment = fullscreen ? HorizontalAlignment.Center : HorizontalAlignment.Stretch;
            StatusBar.MaxWidth = fullscreen ? 700 : double.PositiveInfinity;
            StatusBar.Margin = new Thickness(0, fullscreen ? 10 : 0, 0, 0);
            StatusBar.CornerRadius = new CornerRadius(fullscreen ? 8 : 0);
            StatusBar.Background = fullscreen ? (Brush)FindResource("Panel") : null;
        }

        /// <summary>The whole program without title bar and taskbar. Toolbar, status bar and details are hidden, see ArrangeFullscreen.</summary>
        public void SetFullscreen(bool on)
        {
            if (on == fullscreen) return;
            fullscreen = on;
            if (on) stateBefore = WindowState;
            // Maximized without a frame covers the taskbar, but only if the window was not maximized before.
            if (on) WindowState = WindowState.Normal;
            WindowStyle = on ? WindowStyle.None : WindowStyle.SingleBorderWindow;
            ResizeMode = on ? ResizeMode.NoResize : ResizeMode.CanResize;
            WindowState = on ? WindowState.Maximized : stateBefore;
            ArrangeFullscreen();
            PhotoGrid.Focus();
        }

        HelpDialog help;

        /// <summary>Beside the main window, so that both can be used at the same time.</summary>
        public void ShowHelp()
        {
            if (help != null) { help.Activate(); return; }
            help = new HelpDialog { Owner = this };
            help.Closed += delegate { help = null; Activate(); };
            help.Show();
        }

        void OnHelp(object sender, RoutedEventArgs e) { ShowHelp(); }

        void OnSettings(object sender, RoutedEventArgs e)
        {
            SettingsDialog dlg = new SettingsDialog { Owner = this };
            if (dlg.ShowDialog() == true)
            {
                KeyMap.Current = dlg.Map;
                preferences.Keys = dlg.Map.Changes();
                Save(preferences.Save);
                ShowKeyHints();
                ShowKeys();
            }
            PhotoGrid.Focus();
        }

        /// <summary>The key of a number, or the number itself if it has none.</summary>
        static string DigitText(int number)
        {
            string key = KeyMap.Current.Label("Digit" + number);
            return key.Length > 0 ? key : number.ToString();
        }

        readonly List<Action> keyHints = new List<Action>();

        /// <summary>Finds all tooltips once. They are written with the default keys.</summary>
        void CollectKeyHints(DependencyObject parent)
        {
            foreach (object child in LogicalTreeHelper.GetChildren(parent))
            {
                FrameworkElement f = child as FrameworkElement;
                if (f == null) continue;
                string text = f.ToolTip as string;
                Controls.Tip tip = f.ToolTip as Controls.Tip;
                if (tip != null) keyHints.Add(tip.Build);
                else if (KeyMap.NamesKey(text)) keyHints.Add(delegate { f.ToolTip = KeyMap.Current.InText(text); });
                CollectKeyHints(f);
            }
        }

        /// <summary>Puts the current keys into tooltips and labels.</summary>
        void ShowKeyHints()
        {
            foreach (Action a in keyHints) a();
            foreach (object tip in new[] { TidyVideos.ToolTip, FindInReference.ToolTip, FlattenAll.ToolTip, TidyRaw.ToolTip, TidyOther.ToolTip }) if (tip is Controls.Tip) ((Controls.Tip)tip).Build();
            BaseHint.Text = KeyMap.Current.InText("Noch kein Hauptordner: Ordner anklicken und H drücken. Sonst fragt die erste Funktion danach.");
            string faster = KeyMap.Current.Label("Faster"), slower = KeyMap.Current.Label("Slower");
            SpeedButton.ToolTip = "Geschwindigkeit" + (faster.Length > 0 && slower.Length > 0 ? " (schneller: " + faster + ", langsamer: " + slower + ")" : "");
            InitializeKey.Content = KeyMap.Current.Label("Initialize");
            FinalizeKey.Content = KeyMap.Current.Label("Finalize");
            SimilarKey.Content = KeyMap.Current.Label("Similar");
            string star = KeyMap.Current.Labels("Favorite", " oder ");
            if (star.Length > 0) star = " (" + star + ")";
            Resources["StarTip"] = "Favorit: Kopie in " + FavoriteName + " ablegen" + star;
            Resources["UnstarTip"] = "Kein Favorit mehr: Kopie aus " + FavoriteName + " nach " + RejectName + " verschieben" + star;
        }

        void OnKey(object sender, KeyEventArgs e)
        {
            ModifierKeys mod = Keyboard.Modifiers, expected = mod;
            KeyCommand c = KeyMap.Current.Find(e.Key, ref expected);
            bool typing = Keyboard.FocusedElement is TextBox;
            // In a text field only keys that write nothing.
            if (c != null && (c.Id == "Help" || c.Id == "Fullscreen") && (!typing || (mod & ModifierKeys.Control) != 0 || e.Key >= Key.F1 && e.Key <= Key.F24))
            {
                if (!e.IsRepeat) { if (c.Id == "Help") ShowHelp(); else SetFullscreen(!fullscreen); }
                e.Handled = true;
                return;
            }
            if (typing)
            {
                // Enter keeps the search, Esc ends it.
                if (e.Key == Key.Escape) { OnClearSearch(null, null); e.Handled = true; }
                else if (e.Key == Key.Enter) { PhotoGrid.Focus(); e.Handled = true; }
                return;
            }
            // Holding the key must not go on deleting in the next folder, make one folder after another or paste again and again.
            if (c != null && (c.Id == "Delete" || c.Id == "Group" || c.Id == "Paste") && e.IsRepeat) { e.Handled = true; return; }
            e.Handled = HandleKey(e.Key, mod);
        }

        /// <summary>1 to 9, otherwise 0.</summary>
        static int DigitOf(Key key) { return key >= Key.D1 && key <= Key.D9 ? key - Key.D0 : key >= Key.NumPad1 && key <= Key.NumPad9 ? key - Key.NumPad0 : 0; }

        /// <summary>The user is at the folders and the open one can have a key. Elsewhere, also at the main folder, a digit moves the files.</summary>
        bool CanAssignByKey { get { return folder != null && FileOps.Same(folder, clickedFolder ?? "") && !FileOps.Same(folder, mainFolder) && CanHaveKey(folder) && !IsSortedOut(folder); } }

        /// <summary>From the files to the open folder: up, down, delete, F2 and the digits are about folders now.</summary>
        void LeaveFiles()
        {
            PhotoGrid.UnselectAll();
            PhotoGrid.Focus();
            SetClickedFolder(folder);
            ScrollToFolder(folder);
        }

        /// <summary>A pressed key: finds out what it stands for. Returns true if it was used.</summary>
        public bool HandleKey(Key pressedKey, ModifierKeys mod)
        {
            ModifierKeys expected = mod;
            KeyCommand c = KeyMap.Current.Find(pressedKey, ref expected);
            if (c != null) return Do(c.Key, expected, pressedKey);
            if (banding) return true;
            if (KeyMap.IsModifier(pressedKey) || pressedKey == Key.System) return false;
            SetClickedFolder(null);
            // Without this Windows would still move the selection with an arrow key that was given away.
            bool other = Tree.IsKeyboardFocusWithin || SortBox.IsKeyboardFocusWithin || CameraBox.IsKeyboardFocusWithin || Keyboard.FocusedElement is System.Windows.Controls.Primitives.ButtonBase;
            return !other && KeyMap.IsStandard(pressedKey, mod);
        }

        /// <summary>Runs a command. key and mod are its default key, whatever the user has set up (see KeyMap). Returns true if the key was used.</summary>
        bool Do(Key key, ModifierKeys mod, Key pressedKey)
        {
            // While the rectangle is drawn the selection is not final. Only Esc works, it cancels.
            if (banding) { if (key == Key.Escape) EndBand(false); return true; }
            bool shift = mod == ModifierKeys.Shift;
            if (shift && (key == Key.Up || key == Key.Down) && folder != null && (picked.Count > 0 || FileOps.Same(folder, clickedFolder ?? ""))) { StepPick(key == Key.Down ? 1 : -1); return true; }
            if (mod == ModifierKeys.None && picked.Count > 0 && PickedKey(key)) return true;
            if (mod == ModifierKeys.None && (key == Key.Up || key == Key.Down) && folder != null && (Tree.IsKeyboardFocusWithin || FileOps.Same(folder, clickedFolder ?? "")))
            {
                StepFolder(key == Key.Down ? 1 : -1);
                return true;
            }
            if (mod == ModifierKeys.None && DigitOf(key) > 0 && CanAssignByKey)
            {
                // The same key again takes it away, like H, R and E.
                Target own = KeysBeside(folder).Find(t => FileOps.Same(t.FullPath, folder));
                AssignKey(folder, own != null && own.Number == DigitOf(key) ? 0 : DigitOf(key));
                return true;
            }
            // Before the line below: after a click on a folder they are about the folder.
            if (mod == ModifierKeys.Control && (key == Key.X || key == Key.C)) { OnCopy(key == Key.X); return true; }
            // Any other key than these is about files, so the delete key is as well from then on.
            if (key != Key.Delete && key != Key.H && key != Key.E && key != Key.F2 && key != Key.R && key != Key.F5 && (key < Key.LeftShift || key > Key.RightAlt) && key != Key.System) SetClickedFolder(null);
            if (mod == ModifierKeys.Control)
            {
                switch (key)
                {
                    case Key.R: OnRotateRight(null, null); return true;
                    case Key.L: OnRotateLeft(null, null); return true;
                    case Key.G: OnStraighten(null, null); return true;
                    case Key.Z: OnUndo(null, null); return true;
                    case Key.Y: Redo(); return true;
                    case Key.V: OnPaste(); return true;
                    case Key.O: OnOpenFolder(null, null); return true;
                    case Key.F: Search.Focus(); Search.SelectAll(); return true;
                    case Key.A: if (view.Count > 0) PhotoGrid.SelectAll(); return true;
                }
                return false;
            }
            if (key == Key.OemPlus || key == Key.OemMinus) { if (IsSingle && Player.Source != null) StepSpeed(key == Key.OemPlus ? 1 : -1); return true; }
            if (key == Key.F5) { KnownDates.Forget(); SyncTree(); if (folder != null) LoadFolder(folder); return true; }
            if (key == Key.F2) { RenameByKey(); return true; }
            if (key == Key.Escape && fullscreen && !IsSingle) { SetFullscreen(false); return true; }
            if (key == Key.Escape && !IsSingle && folder != null)
            {
                LeaveFiles();
                return true;
            }
            if (key == Key.Escape) { ViewGrid.IsChecked = true; return true; }

            // Tree, combo box and buttons keep their own arrow, space and enter keys.
            DependencyObject focus = Keyboard.FocusedElement as DependencyObject;
            bool inTree = Tree.IsKeyboardFocusWithin, inCombo = SortBox.IsKeyboardFocusWithin || CameraBox.IsKeyboardFocusWithin;
            bool onButton = focus is System.Windows.Controls.Primitives.ButtonBase;
            if (!inTree && !inCombo && (mod == ModifierKeys.None || shift))
            {
                VirtualizingWrapPanel panel = FindChild<VirtualizingWrapPanel>(PhotoGrid);
                int row = panel == null || IsSingle ? 1 : panel.Columns;
                int page = panel == null || IsSingle ? 10 : Math.Max(1, (int)(panel.ViewportHeight / panel.ItemHeight)) * row;
                switch (key)
                {
                    case Key.Left: Navigate(-1, shift); return true;
                    case Key.Right: Navigate(1, shift); return true;
                    case Key.Up: Navigate(-row, shift); return true;
                    case Key.Down: Navigate(row, shift); return true;
                    case Key.PageUp: if (!shift && TurnPage(-1)) return true; Navigate(-page, shift); return true;
                    case Key.PageDown: if (!shift && TurnPage(1)) return true; Navigate(page, shift); return true;
                    case Key.Home: Navigate(-view.Count, shift); return true;
                    case Key.End: Navigate(view.Count, shift); return true;
                    case Key.Enter:
                        if (onButton && (pressedKey == Key.Space || pressedKey == Key.Enter)) return false;
                        if (IsSingle) ViewGrid.IsChecked = true; else if (current != null) ViewSingle.IsChecked = true;
                        return true;
                }
            }
            if (key == Key.Space && mod == ModifierKeys.None)
            {
                if ((onButton || inCombo) && (pressedKey == Key.Space || pressedKey == Key.Enter)) return false;
                if (IsSingle && Player.Source != null) OnPlayPause(null, null); else GroupSelected();
                return true;
            }
            if (key == Key.H && folder != null && (mod == ModifierKeys.None || shift))
            {
                string marked = BaseFolder;
                if (!shift)
                {
                    bool remove = marked != null && FileOps.Same(marked, folder);
                    if (!remove && (IsSpecial(Path.GetFileName(folder)) || IsSortedOut(folder))) { ShowToast("Dieser Ordner kann kein Hauptordner sein.", false); return true; }
                    MarkBase(remove ? null : folder);
                    ShowToast(remove ? "Hauptordner-Markierung entfernt." : "Hauptordner: " + Path.GetFileName(folder), false);
                }
                else if (marked == null) ShowToast("Kein Hauptordner markiert. H markiert den gewählten Ordner.", false);
                else { ViewGrid.IsChecked = true; OpenFolder(marked); PhotoGrid.Focus(); }
                return true;
            }
            if (mod != ModifierKeys.None) return false;
            if (key == Key.R && folder != null)
            {
                if (IsReference(folder)) MarkReference(null);
                else if (!CanBeReference(folder)) ShowToast("Dieser Ordner kann kein Referenzordner sein.", false);
                else MarkReference(folder);
                return true;
            }
            if (key == Key.E && folder != null)
            {
                ToggleDone(folder);
                // Finished: on to the next folder.
                if (settings.DoneFolders.Exists(p => FileOps.Same(p, folder))) { ViewGrid.IsChecked = true; LeaveFiles(); }
                return true;
            }
            if (key == Key.B || key == Key.Insert) { FavoriteSelected(); return true; }
            if (key == Key.S) { OnGroupSimilar(null, null); return true; }
            if (key == Key.N) { if (folder != null) NewFolderIn(folder, true); return true; }
            if (key == Key.X) { if (folder != null) DissolveFolder(folder); return true; }
            if (key == Key.I)
            {
                if (Initializer.IsEnabled) OnInitialize(null, null);
                return true;
            }
            if (key == Key.F)
            {
                if (Finalizer.IsEnabled) OnFinalize(null, null);
                else if (Initializer.IsEnabled) ShowToast("Nichts zu finalisieren: Im Hauptordner gibt es weder „_RAW“ noch „" + RejectName + "“.", false);
                return true;
            }
            if (key == Key.Delete) { DeleteSelection(); return true; }
            int number = DigitOf(key);
            Target numbered = number == 0 ? null : Targets.Find(t => t.Number == number);
            if (numbered != null) { MoveToTarget(numbered); return true; }
            return false;
        }

        void ShowToast(string text, bool undo)
        {
            text = KeyMap.Current.InText(text);
            ToastText.Text = text.Replace("\n", " · ");
            Toast.ToolTip = text;
            ToastUndo.Visibility = undo ? Visibility.Visible : Visibility.Collapsed;
            Toast.Visibility = Visibility.Visible;
            ShowStatusBar();
            toastTimer.Stop();
            toastTimer.Start();
        }

        void SaveSettings() { Save(settings.Save); }

        void Save(Action write)
        {
            try { write(); }
            catch (IOException ex) { ShowToast("Einstellungen konnten nicht gespeichert werden: " + ex.Message, false); }
            catch (UnauthorizedAccessException ex) { ShowToast("Einstellungen konnten nicht gespeichert werden: " + ex.Message, false); }
        }

        void OnClosing(object sender, System.ComponentModel.CancelEventArgs e)
        {
            if (running > 0)
            {
                e.Cancel = true;
                closeWhenDone = true;
                if (initializing != null) initializing.Cancel();
                CancelSearch();
                ShowToast("Das Programm schließt, sobald alle Dateien verschoben sind.", false);
                return;
            }
            CancelSearch();
            if (watch != null) { watchTimer.Stop(); watch.Dispose(); }
            SetFullscreen(false);
            settings.Maximized = WindowState == WindowState.Maximized;
            if (WindowState == WindowState.Normal) { settings.WindowWidth = ActualWidth; settings.WindowHeight = ActualHeight; }
            SaveSettings();
        }
    }
}
