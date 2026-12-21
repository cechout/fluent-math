using FluentMath.Models.Converters;
using Xunit;

namespace FluentMath.Tests
{
    // the columns of the extended converter list: the widest item per column, the most columns that fit
    public class ColumnFitTests
    {
        [Fact]
        public void TheMostColumnsThatFitWin()
        {
            double[] widths = { 50, 60, 40, 70 };

            Assert.Equal(new double[] { 50, 60, 40, 70 }, ColumnFit.Choose(widths, 300, 10));
            Assert.Equal(new double[] { 70, 60, 40 }, ColumnFit.Choose(widths, 190, 10));
            Assert.Equal(new double[] { 50, 70 }, ColumnFit.Choose(widths, 189, 10));
        }

        [Fact]
        public void AColumnIsAsWideAsItsWidestItem()
        {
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
            // five columns give the second wide item a column of its own; four put it under the first one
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
