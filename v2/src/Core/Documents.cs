using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Windows.Data.Pdf;
using Windows.Foundation;
using Windows.Storage.Streams;

namespace PhotoSorter.Core
{
    /// <summary>Shows text and PDF files as pictures, page by page. The files are only read.</summary>
    public static class Documents
    {
        static readonly HashSet<string> Texts = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { ".txt", ".log", ".md", ".csv" };

        public static bool IsText(string path) { return Texts.Contains(Path.GetExtension(path)); }
        public static bool IsPdf(string path) { return string.Equals(Path.GetExtension(path), ".pdf", StringComparison.OrdinalIgnoreCase); }
        public static bool IsDocument(string path) { return IsText(path) || IsPdf(path); }

        /// <summary>For tiles and the small preview: the first page of a PDF, or the first lines of a text in readable size. Null if it cannot be shown.</summary>
        public static BitmapSource Small(string path, int maxEdge)
        {
            int count;
            try { return IsPdf(path) ? PdfPages.Load(path, 0, maxEdge, out count) : TextPages.Load(path, 0, maxEdge, 44, 18, out count); }
            catch (Exception) { return null; } // damaged or with a password: the icon is shown
        }

        /// <summary>One whole page, counted from 0. A page behind the end becomes the last one. Null if it cannot be shown.</summary>
        public static BitmapSource Page(string path, int page, int maxEdge, out int count)
        {
            count = 0;
            try { return IsPdf(path) ? PdfPages.Load(path, page, maxEdge, out count) : TextPages.Load(path, page, maxEdge, 80, 42, out count); }
            catch (Exception) { return null; }
        }

        static FileStream Open(string path) { return new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete); }

        /// <summary>Uses the PDF reader that is part of Windows. In a class of its own: without it only this fails.</summary>
        static class PdfPages
        {
            /// <summary>Larger files would take too much memory.</summary>
            const long MaxBytes = 250L << 20;

            public static BitmapSource Load(string path, int page, int maxEdge, out int count)
            {
                count = 0;
                using (InMemoryRandomAccessStream source = new InMemoryRandomAccessStream())
                {
                    // In memory, so that the file itself is free again at once and can be moved.
                    using (FileStream file = Open(path))
                    {
                        if (file.Length > MaxBytes) return null;
                        byte[] block = new byte[1 << 20];
                        int n;
                        using (DataWriter w = new DataWriter(source))
                        {
                            while ((n = file.Read(block, 0, block.Length)) > 0)
                            {
                                w.WriteBytes(n == block.Length ? block : block.Take(n).ToArray());
                                DataWriterStoreOperation store = w.StoreAsync();
                                Wait(store);
                                store.GetResults();
                            }
                            w.DetachStream();
                        }
                    }
                    source.Seek(0);
                    IAsyncOperation<PdfDocument> load = PdfDocument.LoadFromStreamAsync(source);
                    Wait(load);
                    PdfDocument doc = load.GetResults();
                    count = (int)doc.PageCount;
                    if (count == 0) return null;
                    using (PdfPage p = doc.GetPage((uint)Math.Max(0, Math.Min(count - 1, page))))
                    using (InMemoryRandomAccessStream picture = new InMemoryRandomAccessStream())
                    {
                        double width = p.Size.Width, height = p.Size.Height, f = maxEdge / Math.Max(width, height);
                        PdfPageRenderOptions o = new PdfPageRenderOptions { DestinationWidth = (uint)Math.Max(1, Math.Round(width * f)), DestinationHeight = (uint)Math.Max(1, Math.Round(height * f)) };
                        IAsyncAction render = p.RenderToStreamAsync(picture, o);
                        Wait(render);
                        render.GetResults();
                        byte[] bytes = new byte[picture.Size];
                        using (DataReader r = new DataReader(picture.GetInputStreamAt(0)))
                        {
                            DataReaderLoadOperation read = r.LoadAsync((uint)bytes.Length);
                            Wait(read);
                            read.GetResults();
                            r.ReadBytes(bytes);
                        }
                        BitmapImage img = new BitmapImage();
                        img.BeginInit();
                        img.CacheOption = BitmapCacheOption.OnLoad;
                        img.StreamSource = new MemoryStream(bytes);
                        img.EndInit();
                        img.Freeze();
                        return img;
                    }
                }
            }

            /// <summary>The usual way to wait needs the Windows SDK to build. GetResults throws afterwards if something failed.</summary>
            static void Wait(IAsyncInfo work) { while (work.Status == AsyncStatus.Started) Thread.Sleep(2); }
        }

        static class TextPages
        {
            /// <summary>Longer files are cut off here.</summary>
            const int MaxBytes = 1 << 20;
            const double FontSize = 14, LineHeight = 19, Margin = 16;

            public static BitmapSource Load(string path, int page, int maxEdge, int columns, int rows, out int count)
            {
                List<string> lines = Wrap(Read(path), columns);
                count = Math.Max(1, (lines.Count + rows - 1) / rows);
                page = Math.Max(0, Math.Min(count - 1, page));
                Typeface font = new Typeface("Consolas");
                double width = Format("M", font, Brushes.Black).WidthIncludingTrailingWhitespace * columns + 2 * Margin, height = LineHeight * rows + 2 * Margin;
                double f = maxEdge / Math.Max(width, height);
                DrawingVisual v = new DrawingVisual();
                using (DrawingContext dc = v.RenderOpen())
                {
                    dc.PushTransform(new ScaleTransform(f, f));
                    dc.DrawRectangle(Brushes.White, null, new System.Windows.Rect(0, 0, width, height));
                    dc.PushClip(new RectangleGeometry(new System.Windows.Rect(0, 0, width - Margin / 2, height)));
                    if (lines.All(l => l.Trim().Length == 0)) dc.DrawText(Format("(leer)", font, Brushes.Gray), new System.Windows.Point(Margin, Margin));
                    else
                        for (int i = 0; i < rows && page * rows + i < lines.Count; i++)
                            dc.DrawText(Format(lines[page * rows + i], font, Brushes.Black), new System.Windows.Point(Margin, Margin + i * LineHeight));
                }
                RenderTargetBitmap b = new RenderTargetBitmap(Math.Max(1, (int)(width * f)), Math.Max(1, (int)(height * f)), 96, 96, PixelFormats.Pbgra32);
                b.Render(v);
                b.Freeze();
                return b;
            }

            static FormattedText Format(string s, Typeface font, Brush color)
            {
                return new FormattedText(s, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, font, FontSize, color, 1);
            }

            static string Read(string path)
            {
                byte[] bytes;
                bool cut;
                using (FileStream fs = Open(path))
                {
                    cut = fs.Length > MaxBytes;
                    bytes = new byte[Math.Min(fs.Length, MaxBytes)];
                    int n, at = 0;
                    while (at < bytes.Length && (n = fs.Read(bytes, at, bytes.Length - at)) > 0) at += n;
                }
                return Decode(bytes, cut) + (cut ? "\n\n… Die Vorschau endet hier, die Datei ist länger." : "");
            }

            /// <summary>By the mark at the start, otherwise UTF-8 if it is valid, otherwise the old Windows encoding.</summary>
            static string Decode(byte[] bytes, bool cut)
            {
                // The cut may have gone through a character.
                int length = bytes.Length;
                if (cut) while (length > bytes.Length - 4 && length > 0 && bytes[length - 1] >= 0x80) length--;
                using (StreamReader r = new StreamReader(new MemoryStream(bytes, 0, length), new UTF8Encoding(false, true), true))
                {
                    try { return r.ReadToEnd(); }
                    catch (DecoderFallbackException) { return Encoding.Default.GetString(bytes); }
                }
            }

            static List<string> Wrap(string text, int columns)
            {
                List<string> lines = new List<string>();
                foreach (string raw in text.Replace("\r\n", "\n").Replace('\r', '\n').TrimEnd('\n').Split('\n'))
                {
                    StringBuilder sb = new StringBuilder();
                    foreach (char c in raw)
                        if (c == '\t') sb.Append(' ', 4 - sb.Length % 4);
                        else sb.Append(char.IsControl(c) ? ' ' : c);
                    string rest = sb.ToString();
                    if (rest.Length > columns) rest = rest.TrimEnd(' ');
                    while (rest.Length > columns)
                    {
                        int at = rest.LastIndexOf(' ', columns);
                        if (at < columns / 2) at = char.IsHighSurrogate(rest[columns - 1]) ? columns - 1 : columns;
                        lines.Add(rest.Substring(0, at));
                        rest = rest.Substring(at).TrimStart(' ');
                    }
                    lines.Add(rest);
                }
                return lines;
            }
        }
    }
}
