using System;
using System.Collections.Generic;

namespace FluentMath.Models.Converters
{
    // the columns of the unit list:
    // picks how many columns the items get and how wide each column is
    //
    // - order: the items fill row by row
    // - width: each column is as wide as its widest item
    // - count: the most columns that fit
    // (UI-free; ExtendedColumnsLayout hands in the widths as numbers)
    public static class ColumnFit
    {
        // the width of each column, left to right;
        // one column at least, however narrow the space;
        // empty without items
        public static double[] Choose(IReadOnlyList<double> widths, double available, double gap)
        {
            if (widths.Count == 0) return Array.Empty<double>();

            // tries every count from the most columns down, since more columns can take less width than fewer:
            // a wide item can stand in a column of its own at n and share one at n + 1
            for (int count = widths.Count; count > 1; count--)
            {
                double[] columns = Widths(widths, count);

                double total = gap * (count - 1);
                foreach (double column in columns) total += column;

                if (total <= available) return columns;
            }

            return Widths(widths, 1);
        }

        private static double[] Widths(IReadOnlyList<double> widths, int count)
        {
            var columns = new double[count];
            for (int i = 0; i < widths.Count; i++)
                columns[i % count] = Math.Max(columns[i % count], widths[i]);

            return columns;
        }
    }
}
