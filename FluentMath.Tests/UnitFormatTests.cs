using FluentMath.Models;
using FluentMath.Models.Converters;
using Xunit;

namespace FluentMath.Tests
{
    // the numbers a converter shows:
    // the rounding to plain text, then the decimal mark and the digit grouping
    public class UnitFormatTests
    {
        private static readonly ConverterSettings Defaults = new ConverterSettings();

        private static ConverterSettings Precision(int currencyDecimals = 2, int unitDecimals = 4)
        {
            return new ConverterSettings { CurrencyDecimals = currencyDecimals, UnitDecimals = unitDecimals };
        }


        // === money ===

        [Theory]
        [InlineData(1.5, "1.5")]
        [InlineData(2.0, "2")]
        [InlineData(1.23456, "1.23")]
        [InlineData(0.004, "0")]
        [InlineData(123456789.126, "123456789.13")]
        public void MoneyKeepsItsDecimalsAndDropsTrailingZeros(double value, string expected)
        {
            Assert.Equal(expected, UnitFormat.Amount(value, isMoney: true, Defaults));
        }

        [Fact]
        public void AHalfRoundsAwayFromZero()
        {
            Assert.Equal("3", UnitFormat.Amount(2.5, isMoney: true, Precision(currencyDecimals: 0)));
        }

        [Fact]
        public void TheCurrencyRateKeepsTwoDecimalsMoreThanAnAmount()
        {
            Assert.Equal("1.0843", UnitFormat.Rate(1.084271, isMoney: true, Defaults));
            Assert.Equal("1.084271", UnitFormat.Rate(1.084271, isMoney: true, Precision(currencyDecimals: 4)));
        }


        // === measures ===

        [Theory]
        [InlineData(1 / 0.3048, "3.2808")]
        [InlineData(12.000000000000002, "12")]
        [InlineData(1234567890123.0, "1234567890123")]
        [InlineData(0.00012, "0.0001")]
        [InlineData(0.0, "0")]
        public void AMeasureKeepsItsDecimalsAndDropsTrailingZeros(double value, string expected)
        {
            Assert.Equal(expected, UnitFormat.Amount(value, isMoney: false, Defaults));
        }

        [Theory]
        [InlineData(6.21371192e-7, "6.2137e-7")]
        [InlineData(1.5e-12, "1.5e-12")]
        [InlineData(0.00004, "4e-5")]
        [InlineData(2e15, "2e15")]
        [InlineData(1.23456789e20, "1.2346e20")]
        public void AMeasureThatRoundsToNothingOrIsTooLongGetsAPowerOfTen(double value, string expected)
        {
            Assert.Equal(expected, UnitFormat.Amount(value, isMoney: false, Defaults));
        }

        [Fact]
        public void TheEdgesOfThePlainRange()
        {
            Assert.Equal("0.0001", UnitFormat.Amount(0.00005, isMoney: false, Defaults));
            Assert.Equal("999999999999999", UnitFormat.Amount(999999999999999, isMoney: false, Defaults));
        }

        [Fact]
        public void TheUnitDecimalsAreTheSetOnes()
        {
            Assert.Equal("3.280839895", UnitFormat.Amount(1 / 0.3048, isMoney: false, Precision(unitDecimals: 10)));
            Assert.Equal("3", UnitFormat.Amount(1 / 0.3048, isMoney: false, Precision(unitDecimals: 0)));
            Assert.Equal("3.2808", UnitFormat.Rate(1 / 0.3048, isMoney: false, Defaults));
        }


        // === display ===

        [Theory]
        [InlineData("1234567.5", "1 234 567,5")]
        [InlineData("123", "123")]
        [InlineData("1234", "1 234")]
        [InlineData("0.", "0,")]
        [InlineData("1.5e-12", "1,5e-12")]
        [InlineData("12345e20", "12 345e20")]
        public void DisplayPutsInTheMarkAndTheGaps(string plain, string expected)
        {
            var numbers = new CalculatorSettings { DecimalMark = DecimalMark.Comma, GroupDigits = true };

            Assert.Equal(expected, UnitFormat.Display(plain, numbers));
        }

        [Fact]
        public void WithoutGroupingOnlyTheMarkChanges()
        {
            var numbers = new CalculatorSettings { DecimalMark = DecimalMark.Comma, GroupDigits = false };

            Assert.Equal("1234567,5", UnitFormat.Display("1234567.5", numbers));
        }

        [Fact]
        public void ADotSetupLeavesThePlainTextAsItIs()
        {
            var numbers = new CalculatorSettings { DecimalMark = DecimalMark.Dot, GroupDigits = false };

            Assert.Equal("1234567.5", UnitFormat.Display("1234567.5", numbers));
        }
    }
}
