using System.Windows;

namespace PhotoSorter.Dialogs
{
    /// <summary>Asks before a function that undoes a lot of work or deletes files for good. Everything else is reverted with undo and does not ask.</summary>
    public partial class ConfirmDialog : Window
    {
        public ConfirmDialog(string heading, string place, string explanation, string yes, string no = "Abbrechen")
        {
            InitializeComponent();
            Core.ShellInterop.UseDarkTitleBar(this);
            Title = Heading.Text = heading;
            Place.Text = place;
            Place.ToolTip = place;
            Explanation.Text = explanation;
            Yes.Content = yes;
            No.Content = no;
            Loaded += delegate { No.Focus(); };
        }

        void OnYes(object sender, RoutedEventArgs e) { DialogResult = true; }
    }
}
