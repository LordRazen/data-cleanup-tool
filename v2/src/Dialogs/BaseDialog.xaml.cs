using System.Windows;

namespace PhotoSorter.Dialogs
{
    /// <summary>Shown when a function needs a main folder and none is marked: offers the top folder of the tree and the open one.</summary>
    public partial class BaseDialog : Window
    {
        /// <summary>Folder to be marked, once the dialog was confirmed.</summary>
        public string Chosen { get; private set; }
        readonly string top, open;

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

        void OnTop(object sender, RoutedEventArgs e) { Chosen = top; DialogResult = true; }
        void OnOpen(object sender, RoutedEventArgs e) { Chosen = open; DialogResult = true; }
    }
}
