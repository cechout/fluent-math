using System;
using System.Collections.Generic;
using FluentMath.Models.Converters;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Windows.Foundation;

namespace FluentMath.Controls
{
    // the layout of the unit list:
    // as many columns as fit (see ColumnFit), filled row by row and set against the right edge
    // (each column is as wide as its widest item, each row as high as its tallest one)
    public sealed class ExtendedColumnsLayout : NonVirtualizingLayout
    {
        // in px, between two columns
        public double ColumnSpacing { get; set; }

        // in px, added to the widest item of a column
        // (it shows on the left, since the unit values are aligned to the right)
        public double ColumnExtra { get; set; }

        // the widths of the columns and the heights of the rows, from the last measure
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

        // the width of all columns with the gaps between them
        private double BlockWidth()
        {
            double width = ColumnSpacing * Math.Max(0, _columns.Length - 1);
            foreach (double column in _columns) width += column;
            return width;
        }
    }
}
