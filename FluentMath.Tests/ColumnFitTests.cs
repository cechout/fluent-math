using FluentMath.Models.Converters;
using Xunit;

namespace FluentMath.Tests
{
    // the columns of the unit list:
    // each column as wide as its widest item, and the most columns that fit
    public class ColumnFitTests
    {
        [Fact]
        public void TheMostColumnsThatFitWin()
        {
            double[] widths = { 50, 60, 40, 70 };

            // the columns and the gaps of 10 between them:
            // 4 columns → 50 + 60 + 40 + 70 + 3 × 10 = 250
            // 3 columns → 70 + 60 + 40 + 2 × 10      = 190
            // 2 columns → 50 + 70 + 10               = 130
            Assert.Equal(new double[] { 50, 60, 40, 70 }, ColumnFit.Choose(widths, 300, 10));
            Assert.Equal(new double[] { 70, 60, 40 }, ColumnFit.Choose(widths, 190, 10));
            Assert.Equal(new double[] { 50, 70 }, ColumnFit.Choose(widths, 189, 10));
        }

        [Fact]
        public void AColumnIsAsWideAsItsWidestItem()
        {
            // two columns: 30 over 80, and 90 over 20
            double[] widths = { 30, 90, 80, 20 };

            Assert.Equal(new double[] { 80, 90 }, ColumnFit.Choose(widths, 180, 10));
        }

        [Fact]
        public void TooNarrowStillGivesOneColumn()
        {
            Assert.Equal(new double[] { 70 }, ColumnFit.Choose(new double[] { 50, 70 }, 20, 10));
        }

        [Fact]
        public void MoreColumnsCanBeWiderThanFewer()
        {
            // the second wide item stands under the first one at four columns, and in a column of its own at three:
            // 4 columns → 100 + 10 + 10 + 10 + 3 × 10 = 160
            // 3 columns → 100 + 100 + 10 + 2 × 10     = 230
            double[] widths = { 100, 10, 10, 10, 100, 10 };

            Assert.Equal(new double[] { 100, 10, 10, 10 }, ColumnFit.Choose(widths, 210, 10));
        }

        [Fact]
        public void NoItemsNoColumns()
        {
            Assert.Empty(ColumnFit.Choose(new double[0], 100, 10));
        }
    }
}
