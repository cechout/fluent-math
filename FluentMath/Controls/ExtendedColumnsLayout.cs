using System;
using System.Collections.Generic;
using FluentMath.Models.Converters;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Windows.Foundation;

namespace FluentMath.Controls
{
    // the extended list of a converter:
    // as many columns as the widest item of each lets fit (ColumnFit), filled row by row and set against the
    // right edge, so the block grows to the left; every row is as high as its tallest item
    public sealed class ExtendedColumnsLayout : NonVirtualizingLayout
    {
        // in px, between two items; (the row buttons bring their own padding on top)
        public double ColumnSpacing { get; set; }

        // in px, added to the widest item of a column; the items stand right, so it shows on the left
        public double ColumnExtra { get; set; }

        private double[] _columns = Array.Empty<double>();
        private readonly List<double> _rows = new List<double>();

        protected override Size MeasureOverride(NonVirtualizingLayoutContext context, Size availableSize)
        {
            IReadOnlyList<UIElement> children = context.Children;

            var widths = new double[children.Count];
            for (int i = 0; i < children.Count; i++)
            {
                children[i].Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
                widths[i] = children[i].DesiredSize.Width + ColumnExtra;
            }

            _columns = ColumnFit.Choose(widths, availableSize.Width, ColumnSpacing);

            _rows.Clear();
            for (int i = 0; i < children.Count; i++)
            {
                int row = i / _columns.Length;
                if (row == _rows.Count) _rows.Add(0);
                _rows[row] = Math.Max(_rows[row], children[i].DesiredSize.Height);
            }

            double height = 0;
            foreach (double row in _rows) height += row;

            return new Size(double.IsInfinity(availableSize.Width) ? BlockWidth() : availableSize.Width, height);
        }

        protected override Size ArrangeOverride(NonVirtualizingLayoutContext context, Size finalSize)
        {
            IReadOnlyList<UIElement> children = context.Children;
            double left = Math.Max(0, finalSize.Width - BlockWidth());

            double y = 0;
            for (int i = 0; i < children.Count; i++)
            {
                int column = i % _columns.Length;
                int row = i / _columns.Length;

                double x = left;
                for (int c = 0; c < column; c++) x += _columns[c] + ColumnSpacing;

                children[i].Arrange(new Rect(x, y, _columns[column], _rows[row]));
                if (column == _columns.Length - 1) y += _rows[row];
            }

            return finalSize;
        }

        private double BlockWidth()
        {
            double width = ColumnSpacing * Math.Max(0, _columns.Length - 1);
            foreach (double column in _columns) width += column;
            return width;
        }
    }
}
