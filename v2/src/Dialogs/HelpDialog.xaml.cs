using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using PhotoSorter.Core;

namespace PhotoSorter.Dialogs
{
    /// <summary>
    /// The help: all chapters on one page, on the left a list of them. The text is in Help.txt: "# " group, "## " chapter,
    /// "- " point, **bold**, `name of a folder`, |key|. A line that starts with a key is a row with the key on the left.
    /// </summary>
    public partial class HelpDialog : Window
    {
        readonly List<KeyValuePair<RadioButton, FrameworkElement>> chapters = new List<KeyValuePair<RadioButton, FrameworkElement>>();
        RadioButton chosen;
        bool newGroup;

        public HelpDialog()
        {
            InitializeComponent();
            ShellInterop.UseDarkTitleBar(this);
            Height = Math.Min(Height, SystemParameters.WorkArea.Height);
            using (StreamReader r = new StreamReader(typeof(HelpDialog).Assembly.GetManifestResourceStream("Help.txt"), Encoding.UTF8))
                for (string line = r.ReadLine(); line != null; line = r.ReadLine()) if (line.Trim().Length > 0) Add(line.TrimEnd());
            // The last chapters can stand at the top as well.
            Page.SizeChanged += delegate { Text.Margin = new Thickness(30, 14, 30, Math.Max(24, Page.ActualHeight - 120)); };
            chapters[0].Key.IsChecked = true;
            Loaded += delegate { Page.Focus(); };
        }

        void Add(string line)
        {
            if (line.StartsWith("# ", StringComparison.Ordinal))
            {
                Map.Children.Add(new TextBlock { Text = line.Substring(2), FontWeight = FontWeights.SemiBold, Foreground = (Brush)FindResource("Accent"), Margin = new Thickness(6, 9, 0, 2) });
                Text.Children.Add(new TextBlock { Text = line.Substring(2), FontWeight = FontWeights.SemiBold, Foreground = (Brush)FindResource("Accent"), Margin = new Thickness(0, chapters.Count == 0 ? 0 : 34, 0, 0) });
                newGroup = true;
                return;
            }
            if (line.StartsWith("## ", StringComparison.Ordinal))
            {
                TextBlock head = new TextBlock { Text = line.Substring(3), FontSize = 17, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, newGroup ? 4 : 24, 0, 6) };
                newGroup = false;
                Text.Children.Add(head);
                RadioButton item = new RadioButton { Content = head.Text, Style = (Style)FindResource("MapItem"), GroupName = "Map" };
                item.Click += delegate { chosen = item; Page.ScrollToVerticalOffset(TopOf(head)); Page.Focus(); };
                Map.Children.Add(item);
                chapters.Add(new KeyValuePair<RadioButton, FrameworkElement>(item, head));
                return;
            }
            TextBlock t = new TextBlock { TextWrapping = TextWrapping.Wrap, LineHeight = 20, VerticalAlignment = VerticalAlignment.Center };
            Match row = Regex.Match(line, @"^\|([^|]+)\| (?!bis |oder )");
            Match point = Regex.Match(line, @"^(-|\d\.) ");
            if (!row.Success && !point.Success) { Fill(t, line); t.Margin = new Thickness(0, 4, 0, 4); Text.Children.Add(t); return; }
            DockPanel p = new DockPanel { Margin = new Thickness(0, 3, 0, 3) };
            FrameworkElement left = row.Success ? (FrameworkElement)Key(row.Groups[1].Value) : new TextBlock { Text = point.Groups[1].Value == "-" ? "•" : point.Groups[1].Value, Foreground = (Brush)FindResource("Accent"), LineHeight = 20 };
            Border cell = new Border { Child = left, Width = row.Success ? 140 : 20, VerticalAlignment = VerticalAlignment.Top };
            left.HorizontalAlignment = HorizontalAlignment.Left;
            DockPanel.SetDock(cell, Dock.Left);
            p.Children.Add(cell);
            Fill(t, line.Substring(row.Success ? row.Length : point.Length));
            p.Children.Add(t);
            Text.Children.Add(p);
        }

        ContentControl Key(string name) { return new ContentControl { Content = KeyMap.Current.Now(name), Style = (Style)FindResource("KeyCap") }; }

        /// <summary>A key in a sentence, in line with the letters.</summary>
        FrameworkElement Inline(string name) { ContentControl k = Key(name); k.Margin = new Thickness(0, 3, 0, -3); return k; }

        void Fill(TextBlock t, string text)
        {
            foreach (string part in Regex.Split(text, @"(\*\*[^*]+\*\*|`[^`]+`|\|[^|]+\|)"))
            {
                if (part.Length == 0) continue;
                if (part[0] == '|') t.Inlines.Add(new InlineUIContainer(Inline(part.Trim('|'))) { BaselineAlignment = BaselineAlignment.Center });
                else if (part[0] == '`') t.Inlines.Add(new Run(part.Trim('`')) { Foreground = (Brush)FindResource("System") });
                else if (part.StartsWith("**", StringComparison.Ordinal)) t.Inlines.Add(new Run(part.Trim('*')) { FontWeight = FontWeights.SemiBold });
                else t.Inlines.Add(new Run(KeyMap.Current.InText(part)));
            }
        }

        double TopOf(FrameworkElement head) { return Math.Max(0, head.TranslatePoint(new Point(0, 0), Text).Y + Text.Margin.Top - 34); }

        /// <summary>Marks the chapter that is being read.</summary>
        void OnScroll(object sender, ScrollChangedEventArgs e)
        {
            RadioButton now = chapters[0].Key;
            foreach (KeyValuePair<RadioButton, FrameworkElement> c in chapters) if (TopOf(c.Value) <= Page.VerticalOffset + 40) now = c.Key;
            // A clicked chapter stays marked, also if the page cannot scroll that far.
            if (chosen != null) { now = chosen; chosen = null; }
            now.IsChecked = true;
            now.BringIntoView();
        }

        void OnKey(object sender, KeyEventArgs e)
        {
            ModifierKeys mod = Keyboard.Modifiers;
            KeyCommand c = KeyMap.Current.Find(e.Key, ref mod);
            if (e.Key != Key_Escape && (c == null || c.Id != "Help")) return;
            e.Handled = true;
            Close();
        }
        const System.Windows.Input.Key Key_Escape = System.Windows.Input.Key.Escape;
    }
}
