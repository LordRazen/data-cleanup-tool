using System.Windows;
using System.Windows.Controls;

namespace PhotoSorter.Controls
{
    /// <summary>Content of the tooltips of all functions: heading and wrapped paragraphs, always with the same width limit.</summary>
    public class Tip : StackPanel
    {
        string title, text;

        public Tip() { MaxWidth = 320; Margin = new Thickness(4, 3, 4, 3); }

        public string Title { get { return title; } set { title = value; Build(); } }

        /// <summary>Every line is a paragraph.</summary>
        public string Text { get { return text; } set { text = value; Build(); } }

        /// <summary>Again after the user changed keys: the text names them.</summary>
        public void Build()
        {
            Children.Clear();
            if (!string.IsNullOrEmpty(title)) Add(title, "TipTitle");
            foreach (string line in (Core.KeyMap.Current.InText(text) ?? "").Split('\n')) if (line.Trim().Length > 0) Add(line.Trim(), "TipText");
        }

        void Add(string line, string style)
        {
            TextBlock t = new TextBlock { Text = line };
            t.SetResourceReference(StyleProperty, style);
            Children.Add(t);
        }
    }
}
