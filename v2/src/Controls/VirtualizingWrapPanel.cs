using System;
using System.Collections.Specialized;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;

namespace PhotoSorter.Controls
{
    /// <summary>Grid of equally sized tiles that only creates the visible ones (WPF has no such panel).</summary>
    public class VirtualizingWrapPanel : VirtualizingPanel, IScrollInfo
    {
        public static readonly DependencyProperty ItemWidthProperty = DependencyProperty.Register("ItemWidth", typeof(double), typeof(VirtualizingWrapPanel),
            new FrameworkPropertyMetadata(180.0, FrameworkPropertyMetadataOptions.AffectsMeasure));
        public static readonly DependencyProperty ItemHeightProperty = DependencyProperty.Register("ItemHeight", typeof(double), typeof(VirtualizingWrapPanel),
            new FrameworkPropertyMetadata(200.0, FrameworkPropertyMetadataOptions.AffectsMeasure));

        public double ItemWidth { get { return (double)GetValue(ItemWidthProperty); } set { SetValue(ItemWidthProperty, value); } }
        public double ItemHeight { get { return (double)GetValue(ItemHeightProperty); } set { SetValue(ItemHeightProperty, value); } }

        Size extent, viewport;
        double offset;
        int pendingIndex = -1;
        public int Columns { get; private set; }

        public VirtualizingWrapPanel() { Columns = 1; CanVerticallyScroll = true; }

        double CellWidth { get { return viewport.Width / Columns; } }

        protected override Size MeasureOverride(Size available)
        {
            UIElementCollection children = InternalChildren; // access first: creates the generator
            ItemsControl owner = ItemsControl.GetItemsOwner(this);
            int count = owner == null ? 0 : owner.Items.Count;
            double w = double.IsInfinity(available.Width) ? ItemWidth * 4 : available.Width;
            double h = double.IsInfinity(available.Height) ? ItemHeight * 4 : available.Height;

            Columns = Math.Max(1, (int)(w / ItemWidth));
            viewport = new Size(w, h);
            extent = new Size(w, Math.Ceiling(count / (double)Columns) * ItemHeight);
            if (pendingIndex >= 0)
            {
                double top = pendingIndex / Columns * ItemHeight;
                if (top < offset) offset = top;
                else if (top + ItemHeight > offset + h) offset = top + ItemHeight - h;
                pendingIndex = -1;
            }
            offset = Math.Max(0, Math.Min(offset, extent.Height - h));
            if (ScrollOwner != null) ScrollOwner.InvalidateScrollInfo();

            int first = Math.Min(count, (int)(offset / ItemHeight) * Columns);
            int last = Math.Min(count - 1, (int)Math.Ceiling((offset + h) / ItemHeight) * Columns - 1);

            IItemContainerGenerator gen = ItemContainerGenerator;
            for (int i = children.Count - 1; i >= 0; i--)
            {
                GeneratorPosition p = new GeneratorPosition(i, 0);
                int index = gen.IndexFromGeneratorPosition(p);
                if (index >= first && index <= last) continue;
                gen.Remove(p, 1);
                RemoveInternalChildRange(i, 1);
            }

            if (last >= first)
            {
                GeneratorPosition start = gen.GeneratorPositionFromIndex(first);
                int child = start.Offset == 0 ? start.Index : start.Index + 1;
                using (gen.StartAt(start, GeneratorDirection.Forward, true))
                {
                    for (int i = first; i <= last; i++, child++)
                    {
                        bool isNew;
                        UIElement e = (UIElement)gen.GenerateNext(out isNew);
                        if (isNew)
                        {
                            if (child >= children.Count) AddInternalChild(e); else InsertInternalChild(child, e);
                            gen.PrepareItemContainer(e);
                        }
                        e.Measure(new Size(CellWidth, ItemHeight));
                    }
                }
            }
            return new Size(w, h);
        }

        protected override Size ArrangeOverride(Size final)
        {
            for (int i = 0; i < InternalChildren.Count; i++)
            {
                int index = ItemContainerGenerator.IndexFromGeneratorPosition(new GeneratorPosition(i, 0));
                if (index < 0) continue;
                InternalChildren[i].Arrange(new Rect(index % Columns * CellWidth, index / Columns * ItemHeight - offset, CellWidth, ItemHeight));
            }
            return final;
        }

        /// <summary>Items whose tile touches the area. It is measured from the top of the first row, so scrolling does not matter.</summary>
        public System.Collections.Generic.List<int> IndexesIn(Rect area, int count)
        {
            const double gap = 3; // margin of a tile
            System.Collections.Generic.List<int> result = new System.Collections.Generic.List<int>();
            if (area.Bottom < 0) return result;
            for (int row = (int)(Math.Max(0, area.Top) / ItemHeight); row * Columns < count && row * ItemHeight + gap <= area.Bottom; row++)
            {
                if ((row + 1) * ItemHeight - gap < area.Top) continue;
                for (int column = 0; column < Columns && row * Columns + column < count; column++)
                    if (column * CellWidth + gap <= area.Right && (column + 1) * CellWidth - gap >= area.Left) result.Add(row * Columns + column);
            }
            return result;
        }

        protected override void OnItemsChanged(object sender, ItemsChangedEventArgs args)
        {
            if (args.Action == NotifyCollectionChangedAction.Remove || args.Action == NotifyCollectionChangedAction.Replace || args.Action == NotifyCollectionChangedAction.Move)
            {
                if (args.ItemUICount > 0) RemoveInternalChildRange(args.Position.Index, args.ItemUICount);
            }
            base.OnItemsChanged(sender, args);
            InvalidateMeasure();
        }

        protected override void BringIndexIntoView(int index) { ShowIndex(index); }

        public void ShowIndex(int index)
        {
            pendingIndex = index;
            InvalidateMeasure();
        }

        public bool CanHorizontallyScroll { get; set; }
        public bool CanVerticallyScroll { get; set; }
        public double ExtentHeight { get { return extent.Height; } }
        public double ExtentWidth { get { return extent.Width; } }
        public double ViewportHeight { get { return viewport.Height; } }
        public double ViewportWidth { get { return viewport.Width; } }
        public double HorizontalOffset { get { return 0; } }
        public double VerticalOffset { get { return offset; } }
        public ScrollViewer ScrollOwner { get; set; }

        public void SetVerticalOffset(double v)
        {
            v = Math.Max(0, Math.Min(v, extent.Height - viewport.Height));
            if (v == offset) return;
            offset = v;
            InvalidateMeasure();
        }
        public void SetHorizontalOffset(double v) { }
        public void LineUp() { SetVerticalOffset(offset - 40); }
        public void LineDown() { SetVerticalOffset(offset + 40); }
        public void PageUp() { SetVerticalOffset(offset - viewport.Height); }
        public void PageDown() { SetVerticalOffset(offset + viewport.Height); }
        public void MouseWheelUp() { SetVerticalOffset(offset - 120); }
        public void MouseWheelDown() { SetVerticalOffset(offset + 120); }
        public void LineLeft() { }
        public void LineRight() { }
        public void PageLeft() { }
        public void PageRight() { }
        public void MouseWheelLeft() { }
        public void MouseWheelRight() { }

        public Rect MakeVisible(Visual visual, Rect rectangle)
        {
            for (int i = 0; i < InternalChildren.Count; i++)
            {
                if (InternalChildren[i] != visual && !InternalChildren[i].IsAncestorOf(visual)) continue;
                double top = ItemContainerGenerator.IndexFromGeneratorPosition(new GeneratorPosition(i, 0)) / Columns * ItemHeight;
                if (top < offset) SetVerticalOffset(top);
                else if (top + ItemHeight > offset + viewport.Height) SetVerticalOffset(top + ItemHeight - viewport.Height);
                break;
            }
            return rectangle;
        }
    }
}
