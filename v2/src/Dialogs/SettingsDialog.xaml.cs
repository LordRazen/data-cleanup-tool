using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using PhotoSorter.Core;

namespace PhotoSorter.Dialogs
{
    /// <summary>The settings, so far all keys with a first and a second one. Works on a copy: only "Speichern" makes it valid.</summary>
    public partial class SettingsDialog : Window
    {
        class Row { public KeyCommand Command; public TextBlock Name; public Button[] Keys, Removes; }

        readonly List<Row> rows = new List<Row>();
        /// <summary>What the user has set up here.</summary>
        public KeyMap Map { get; private set; }
        Row waiting;
        int waitingSlot;

        public SettingsDialog()
        {
            Map = KeyMap.Current.Copy();
            InitializeComponent();
            ShellInterop.UseDarkTitleBar(this);
            Height = Math.Min(Height, SystemParameters.WorkArea.Height);
            string group = null;
            foreach (KeyCommand c in KeyMap.Commands)
            {
                if (c.Group != group) Rows.Children.Add(new TextBlock { Text = group = c.Group, FontWeight = FontWeights.SemiBold, Foreground = (Brush)FindResource("Accent"), Margin = new Thickness(0, 14, 0, 4) });
                Rows.Children.Add(NewRow(c));
            }
            ShowKeys();
        }

        FrameworkElement NewRow(KeyCommand c)
        {
            Row row = new Row { Command = c, Keys = new Button[KeyMap.Slots], Removes = new Button[KeyMap.Slots], Name = new TextBlock { Text = c.Name, VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis } };
            rows.Add(row);
            DockPanel p = new DockPanel { Margin = new Thickness(0, 2, 0, 2) };
            StackPanel cells = new StackPanel { Orientation = Orientation.Horizontal };
            for (int i = 0; i < KeyMap.Slots; i++)
            {
                int slot = i;
                row.Keys[i] = new Button { Style = (Style)FindResource("Slot") };
                row.Keys[i].Click += delegate { Wait(c.Id, slot); };
                row.Removes[i] = new Button { Style = (Style)FindResource("Remove") };
                row.Removes[i].Click += delegate { Remove(c.Id, slot); };
                cells.Children.Add(row.Keys[i]);
                cells.Children.Add(row.Removes[i]);
            }
            DockPanel.SetDock(cells, Dock.Right);
            p.Children.Add(cells);
            p.Children.Add(row.Name);
            return p;
        }

        void ShowKeys()
        {
            foreach (Row r in rows)
            {
                r.Name.Foreground = (Brush)FindResource(Map.IsChanged(r.Command) ? "Accent" : "Text");
                for (int i = 0; i < KeyMap.Slots; i++)
                {
                    KeyCombo k = Map.KeyAt(r.Command.Id, i);
                    bool wait = r == waiting && i == waitingSlot, locked = r.Command.IsFixed && i == 0;
                    r.Keys[i].Content = wait ? "Taste drücken …" : k.IsEmpty ? "–" : k.Label;
                    r.Keys[i].Tag = wait ? "wait" : k.IsEmpty ? "free" : null;
                    r.Keys[i].IsEnabled = !locked;
                    r.Removes[i].Visibility = k.IsEmpty || locked ? Visibility.Hidden : Visibility.Visible;
                }
            }
            ResetButton.IsEnabled = Map.HasChanges;
        }

        /// <summary>The next key goes to this place.</summary>
        public void Wait(string id, int slot)
        {
            waiting = rows.Find(r => r.Command.Id == id);
            waitingSlot = slot;
            Message.Text = "";
            ShowKeys();
        }

        void StopWaiting() { waiting = null; ShowKeys(); }

        public void Remove(string id, int slot)
        {
            Map.Clear(KeyMap.Commands.Find(c => c.Id == id), slot);
            Message.Text = "";
            StopWaiting();
        }

        /// <summary>A key while one is awaited. Ctrl and Shift alone are only the beginning.</summary>
        public void Press(Key key, ModifierKeys mod)
        {
            if (waiting == null || KeyMap.IsModifier(key)) return;
            if (key == Key.Escape && mod == ModifierKeys.None) { StopWaiting(); return; }
            KeyCommand loser;
            KeyCombo k = new KeyCombo(key, mod);
            string problem = Map.Assign(waiting.Command, waitingSlot, k, out loser);
            // After a key that is not possible the user can try another one right away.
            if (problem != null) { Message.Text = problem; return; }
            Message.Text = loser == null ? "" : "„" + k.Label + "“ gehörte zu „" + loser.Name + "“ und ist dort jetzt entfernt.";
            StopWaiting();
        }

        void OnKey(object sender, KeyEventArgs e)
        {
            if (waiting == null) return;
            e.Handled = true;
            if (!e.IsRepeat) Press(e.Key == Key.System ? e.SystemKey : e.Key, Keyboard.Modifiers);
        }

        void OnMouse(object sender, MouseButtonEventArgs e) { if (waiting != null) StopWaiting(); }

        void OnReset(object sender, RoutedEventArgs e)
        {

            Map = new KeyMap(null);
            StopWaiting();
            Message.Text = "Alle Tasten sind wieder auf Standard. „Speichern“ übernimmt das.";
        }

        void OnOk(object sender, RoutedEventArgs e) { DialogResult = true; }
    }
}
