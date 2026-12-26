using System;
using System.Windows;

namespace PhotoSorter.Dialogs
{
    /// <summary>What "Initialisieren" does, each a function of its own. The order is in MainWindow.Initialize.</summary>
    [Flags]
    public enum InitSteps { None = 0, Flatten = 1, Videos = 2, Raw = 4, Other = 8, Duplicates = 16, Unedited = 32, JpgVideos = 64, All = 127 }

    /// <summary>Lets the user choose which functions run one after another. All are ticked at first.</summary>
    public partial class InitializeDialog : Window
    {
        public InitializeDialog(string root)
        {
            InitializeComponent();
            Core.ShellInterop.UseDarkTitleBar(this);
            Place.Text = "Hauptordner: " + root;
            Place.ToolTip = root;
        }

        public InitSteps Chosen
        {
            get
            {
                return (Flatten.IsChecked == true ? InitSteps.Flatten : 0) | (Videos.IsChecked == true ? InitSteps.Videos : 0) | (Raw.IsChecked == true ? InitSteps.Raw : 0)
                    | (Other.IsChecked == true ? InitSteps.Other : 0) | (Duplicates.IsChecked == true ? InitSteps.Duplicates : 0) | (Unedited.IsChecked == true ? InitSteps.Unedited : 0)
                    | (JpgVideos.IsChecked == true ? InitSteps.JpgVideos : 0);
            }
        }

        void OnTick(object sender, RoutedEventArgs e) { Ok.IsEnabled = Chosen != InitSteps.None; }
        void OnOk(object sender, RoutedEventArgs e) { DialogResult = true; }
    }
}
