using System.Windows;

namespace PhotoSorter.Dialogs
{
    /// <summary>
    /// Shown when a function needs a main folder and none is marked: offers the top folder of the tree and the open one.
    /// Also shown as a warning when the open folder is outside the main folder, see AskToChange.
    /// </summary>
    public partial class BaseDialog : Window
    {
        /// <summary>Folder to be marked, once the dialog was confirmed. Null to keep the present one.</summary>
        public string Chosen { get; private set; }
        readonly string top, open;
        string parent;

        /// <param name="top">Top folder of the tree, or null if it cannot be the main folder.</param>
        /// <param name="open">Open folder, or null if it cannot be the main folder or is the top one.</param>
        public BaseDialog(string function, string top, string open)
        {
            InitializeComponent();
            Core.ShellInterop.UseDarkTitleBar(this);
            this.top = top;
            this.open = open;
            Explanation.Text = "„" + function + "“ braucht einen Hauptordner. Das ist der Ordner, den du sortierst: In ihm arbeiten die Funktionen, und in ihm entstehen Ordner wie „_BestOf“ und „__ToDelete“.\nNach der Auswahl geht es gleich mit der Funktion weiter.";
            Other.Text = Core.KeyMap.Current.InText("Für einen anderen Ordner: abbrechen, ihn links anklicken und H drücken.");
            TopPath.Text = top;
            OpenPath.Text = open;
            Top.ToolTip = top;
            Open.ToolTip = open;
            Top.Visibility = top == null ? Visibility.Collapsed : Visibility.Visible;
            Open.Visibility = open == null ? Visibility.Collapsed : Visibility.Visible;
            Top.IsDefault = top != null;
            Open.IsDefault = top == null;
            Loaded += delegate { (top != null ? Top : Open).Focus(); };
        }

        /// <summary>Turns the question into the warning that the open folder is outside the main folder.</summary>
        /// <param name="present">The main folder until now.</param>
        /// <param name="shown">The open folder.</param>
        /// <param name="above">Folder around the open one, or null if it cannot be the main folder or is the top one.</param>
        public void AskToChange(string function, string present, string shown, string above)
        {
            parent = above;
            Title = "Hauptordner wechseln";
            Heading.Text = "Hauptordner wechseln?";
            Explanation.Text = "Der gewählte Ordner „" + NameOf(shown) + "“ liegt nicht im Hauptordner „" + NameOf(present) + "“. „" + function + "“ arbeitet aber mit dem Hauptordner: Aussortierte und gesammelte Dateien kommen dorthin.\nNach der Auswahl geht es gleich mit der Funktion weiter.";
            // A long path is cut off at its end, where the folders differ.
            if (top != null) TopTitle.Text = "Wechseln zum obersten Ordner „" + NameOf(top) + "“";
            if (above != null) AboveTitle.Text = "Wechseln zum übergeordneten Ordner „" + NameOf(above) + "“";
            if (open != null) OpenTitle.Text = "Wechseln zum gewählten Ordner „" + NameOf(open) + "“";
            KeepTitle.Text = "Nicht wechseln, bei „" + NameOf(present) + "“ bleiben";
            AbovePath.Text = above;
            Above.ToolTip = above;
            Above.Visibility = above == null ? Visibility.Collapsed : Visibility.Visible;
            KeepPath.Text = present;
            Keep.ToolTip = present;
            Keep.Visibility = Visibility.Visible;
            System.Windows.Controls.Button first = open != null ? Open : top != null ? Top : Keep;
            Top.IsDefault = first == Top;
            Open.IsDefault = first == Open;
            Keep.IsDefault = first == Keep;
            Loaded += delegate { first.Focus(); };
        }

        static string NameOf(string path)
        {
            string name = System.IO.Path.GetFileName(path.TrimEnd('\\'));
            return name.Length == 0 ? path : name;
        }

        void OnAbove(object sender, RoutedEventArgs e) { Chosen = parent; DialogResult = true; }
        void OnKeep(object sender, RoutedEventArgs e) { Chosen = null; DialogResult = true; }
        void OnTop(object sender, RoutedEventArgs e) { Chosen = top; DialogResult = true; }
        void OnOpen(object sender, RoutedEventArgs e) { Chosen = open; DialogResult = true; }
    }
}
