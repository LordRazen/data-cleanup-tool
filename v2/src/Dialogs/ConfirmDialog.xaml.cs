using System.Windows;

namespace PhotoSorter.Dialogs
{
    /// <summary>Asks before a function that undoes a lot of work. Everything else is reverted with undo and does not ask.</summary>
    public partial class ConfirmDialog : Window
    {
        public ConfirmDialog(string heading, string place, string explanation, string yes)
        {
            InitializeComponent();
            Core.ShellInterop.UseDarkTitleBar(this);
            Title = Heading.Text = heading;
            Place.Text = place;
            Place.ToolTip = place;
            Explanation.Text = explanation;
            Yes.Content = yes;
            Loaded += delegate { No.Focus(); };
        }

        void OnYes(object sender, RoutedEventArgs e) { DialogResult = true; }
    }
}
