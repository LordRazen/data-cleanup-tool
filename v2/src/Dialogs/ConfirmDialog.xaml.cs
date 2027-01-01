using System.Windows;

namespace PhotoSorter.Dialogs
{
    /// <summary>Asks before a function that undoes a lot of work, deletes files for good or deletes favourites, and before the duplicate cleanup. Everything else is reverted with undo and does not ask.</summary>
    public partial class ConfirmDialog : Window
    {
        public ConfirmDialog(string heading, string explanation, string yes, string no = "Abbrechen", bool yesIsDefault = false)
        {
            InitializeComponent();
            Core.ShellInterop.UseDarkTitleBar(this);
            Title = Heading.Text = heading;
            Explanation.Text = Core.KeyMap.Current.InText(explanation);
            Yes.Content = yes;
            No.Content = no;
            Yes.IsDefault = yesIsDefault;
            No.IsDefault = !yesIsDefault;
            Loaded += delegate { (yesIsDefault ? Yes : No).Focus(); };
        }

        void OnYes(object sender, RoutedEventArgs e) { DialogResult = true; }
    }
}
