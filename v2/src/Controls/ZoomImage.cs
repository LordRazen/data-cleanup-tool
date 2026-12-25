using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace PhotoSorter.Controls
{
    /// <summary>Image with wheel zoom around the cursor, panning and double click zoom.</summary>
    public class ZoomImage : Border
    {
        readonly Image image = new Image { Stretch = Stretch.Uniform, StretchDirection = StretchDirection.DownOnly };
        readonly ScaleTransform scale = new ScaleTransform(1, 1);
        readonly TranslateTransform move = new TranslateTransform();
        Point last;

        /// <summary>Raised when the picture is enlarged, so that the full resolution can be loaded.</summary>
        public event EventHandler Zoomed;

        public ZoomImage()
        {
            Background = Brushes.Transparent;
            ClipToBounds = true;
            TransformGroup g = new TransformGroup();
            g.Children.Add(scale);
            g.Children.Add(move);
            image.RenderTransform = g;
            RenderOptions.SetBitmapScalingMode(image, BitmapScalingMode.HighQuality);
            Child = image;
        }

        public bool IsZoomed { get { return scale.ScaleX > 1; } }
        public ImageSource Source { get { return image.Source; } }

        public void Show(ImageSource source)
        {
            image.Width = image.Height = double.NaN;
            image.Source = source;
            Reset();
        }

        /// <summary>Swaps in a sharper version without changing the visible size.</summary>
        public void Sharpen(ImageSource source)
        {
            image.Width = image.ActualWidth;
            image.Height = image.ActualHeight;
            image.Source = source;
        }

        public void Reset() { scale.ScaleX = scale.ScaleY = 1; move.X = move.Y = 0; Cursor = null; }

        public void ZoomBy(double factor, Point center)
        {
            double old = scale.ScaleX, now = Math.Max(1, Math.Min(12, old * factor));
            if (now == 1) { Reset(); return; }
            // center is relative to the top left corner of the image before the transform
            Point c = TranslatePoint(center, image);
            move.X += c.X * (old - now);
            move.Y += c.Y * (old - now);
            scale.ScaleX = scale.ScaleY = now;
            Cursor = Cursors.SizeAll;
            if (Zoomed != null) Zoomed(this, EventArgs.Empty);
        }

        protected override void OnMouseWheel(MouseWheelEventArgs e)
        {
            ZoomBy(e.Delta > 0 ? 1.25 : 0.8, e.GetPosition(this));
            e.Handled = true;
        }

        protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
        {
            if (e.ClickCount == 2)
            {
                if (scale.ScaleX > 1) Reset(); else ZoomBy(2.5, e.GetPosition(this));
            }
            else if (scale.ScaleX > 1)
            {
                last = e.GetPosition(this);
                CaptureMouse();
            }
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            if (!IsMouseCaptured) return;
            Point p = e.GetPosition(this);
            move.X += p.X - last.X;
            move.Y += p.Y - last.Y;
            last = p;
        }

        protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e) { ReleaseMouseCapture(); }
    }
}
