using System.Windows;

namespace PhotoSorter.Dialogs
{
    /// <summary>Lets the user choose what the finalization does. Same layout as InitializeDialog.</summary>
    public partial class FinalizeDialog : Window
    {
        public FinalizeDialog(bool hasRaw)
        {
            InitializeComponent();
            UndoHint.Text = Core.KeyMap.Current.InText(UndoHint.Text);
            Core.ShellInterop.UseDarkTitleBar(this);
            Raw.IsChecked = Raw.IsEnabled = hasRaw;
        }

        public bool CleansRaw { get { return Raw.IsChecked == true; } }
        public bool Deletes { get { return Delete.IsChecked == true; } }

        void OnTick(object sender, RoutedEventArgs e) { Ok.IsEnabled = CleansRaw || Deletes; }
        void OnOk(object sender, RoutedEventArgs e) { DialogResult = true; }
    }
}
