using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using FluentMath.Models;
using FluentMath.Models.Converters;
using FluentMath.Persistence.Services;
using FluentMath.ViewModels;
using Xunit;

namespace FluentMath.Tests
{
    // the folder the tests of this collection save to, instead of the one of the installed app
    // (one PersistenceService for the process, so its tests share one folder and never run at the same time)
    [CollectionDefinition(AppDataTestFolder.Collection)]
    public sealed class AppDataCollection : ICollectionFixture<AppDataTestFolder> { }

    public sealed class AppDataTestFolder : IDisposable
    {
        public const string Collection = "app data folder";

        private readonly string _folder = Path.Combine(Path.GetTempPath(), "FluentMathTests", Guid.NewGuid().ToString("N"));

        public AppDataTestFolder()
        {
            PersistenceService.Initialize(_folder);
        }

        public void Dispose()
        {
            PersistenceService.Instance.FlushAll();
            if (Directory.Exists(_folder)) Directory.Delete(_folder, recursive: true);
        }
    }


    // the converter view model:
    // either amount line takes the input, every key converts, and the pair of units is kept per converter
    // (PageStateService is one for the process, so every test brings a converter key of its own)
    [Collection(AppDataTestFolder.Collection)]
    public class ConverterViewModelTests
    {
        // === helpers ===

        // three units, a on the top line and b on the bottom line:
        // 1 b = 10 a
        // 1 c = 100 a
        private static LinearUnitSource Source(string key) => new LinearUnitSource(key, "a", "b", new[]
        {
            ("a", "a", "A", 1.0),
            ("b", "b", "B", 10.0),
            ("c", "c", "C", 100.0)
        });

        private static string NewKey() => Guid.NewGuid().ToString("N");

        private static ConverterViewModel ViewModel(IUnitSource? source = null, CalculatorSettings? numbers = null,
            ConverterSettings? precision = null)
        {
            return new ConverterViewModel(source ?? Source(NewKey()),
                numbers ?? new CalculatorSettings { DecimalMark = DecimalMark.Dot },
                precision ?? new ConverterSettings());
        }

        // presses one key per character; < is the delete key
        private static void Type(ConverterViewModel viewModel, string keys)
        {
            foreach (char key in keys)
            {
                if (key == '<') viewModel.BackspaceCommand.Execute(null);
                else viewModel.InputCommand.Execute(key.ToString());
            }
        }

        private static UnitInfo Unit(ConverterViewModel viewModel, string id)
        {
            foreach (UnitInfo unit in viewModel.Units)
                if (unit.Id == id) return unit;

            throw new ArgumentException(id);
        }


        // === input ===

        [Fact]
        public void EveryKeyConvertsAtOnce()
        {
            ConverterViewModel viewModel = ViewModel();

            Type(viewModel, "5");
            Assert.Equal("5", viewModel.TopText);
            Assert.Equal("0.5", viewModel.BottomText);

            Type(viewModel, "0");
            Assert.Equal("5", viewModel.BottomText);
        }

        [Fact]
        public void ASecondDecimalPointIsIgnored()
        {
            ConverterViewModel viewModel = ViewModel();

            Type(viewModel, "1.2.3");

            Assert.Equal("1.23", viewModel.TopText);
        }

        [Fact]
        public void BackspaceAndClearConvertToo()
        {
            ConverterViewModel viewModel = ViewModel();

            Type(viewModel, "25<");
            Assert.Equal("0.2", viewModel.BottomText);

            viewModel.ClearCommand.Execute(null);
            Assert.Equal("0", viewModel.TopText);
            Assert.Equal("0", viewModel.BottomText);
        }


        // === active line ===

        [Fact]
        public void TheOtherLineTakesOverWithTheValueItShows()
        {
            ConverterViewModel viewModel = ViewModel();
            Type(viewModel, "30");

            viewModel.ActivateLine(top: false);

            Assert.True(viewModel.IsBottomActive);
            Assert.Equal("3", viewModel.BottomText);
            Assert.Equal("30", viewModel.TopText);
        }

        [Fact]
        public void TheFirstKeyAfterTheSwitchReplacesTheValue()
        {
            ConverterViewModel viewModel = ViewModel();
            Type(viewModel, "30");
            viewModel.ActivateLine(top: false);

            Type(viewModel, "7");

            Assert.Equal("7", viewModel.BottomText);
            Assert.Equal("70", viewModel.TopText);
        }

        // 125 a = 12.5 b, and the delete key edits the 12.5:
        // 12.5 → 12. → 12
        [Fact]
        public void BackspaceAfterTheSwitchEditsTheValue()
        {
            ConverterViewModel viewModel = ViewModel();
            Type(viewModel, "125");
            viewModel.ActivateLine(top: false);

            Type(viewModel, "<");
            Assert.Equal("12.", viewModel.BottomText);

            Type(viewModel, "<");
            Assert.Equal("12", viewModel.BottomText);
            Assert.Equal("120", viewModel.TopText);
        }

        [Fact]
        public void TappingTheActiveLineChangesNothing()
        {
            ConverterViewModel viewModel = ViewModel();
            Type(viewModel, "4");

            viewModel.ActivateLine(top: true);
            Type(viewModel, "2");

            Assert.Equal("42", viewModel.TopText);
        }


        // === pickers ===

        [Fact]
        public void APickerChangeKeepsTheActiveNumberAndRecomputesTheOther()
        {
            ConverterViewModel viewModel = ViewModel();
            viewModel.ActivateLine(top: false);
            Type(viewModel, "2");

            viewModel.BottomUnit = Unit(viewModel, "c");
            Assert.Equal("2", viewModel.BottomText);
            Assert.Equal("200", viewModel.TopText);

            viewModel.TopUnit = Unit(viewModel, "b");
            Assert.Equal("2", viewModel.BottomText);
            Assert.Equal("20", viewModel.TopText);
        }

        [Fact]
        public void TheRateLineFollowsThePickers()
        {
            ConverterViewModel viewModel = ViewModel();
            Assert.Equal("1 a = 0.1 b", viewModel.RateText);

            viewModel.TopUnit = Unit(viewModel, "c");
            Assert.Equal("1 c = 10 b", viewModel.RateText);
        }

        [Fact]
        public void AConverterWithoutARefreshSaysSo()
        {
            ConverterViewModel viewModel = ViewModel();

            Assert.False(viewModel.CanRefresh);
            Assert.Equal("", viewModel.DateText);
        }


        // === saved pair ===

        [Fact]
        public void ThePairIsKeptPerConverter()
        {
            string key = NewKey();
            ConverterViewModel first = ViewModel(Source(key));
            first.TopUnit = Unit(first, "c");
            first.BottomUnit = Unit(first, "a");

            ConverterViewModel again = ViewModel(Source(key));
            ConverterViewModel other = ViewModel(Source(NewKey()));

            Assert.Equal("c", again.TopUnit!.Id);
            Assert.Equal("a", again.BottomUnit!.Id);
            Assert.Equal("a", other.TopUnit!.Id);
            Assert.Equal("b", other.BottomUnit!.Id);
        }

        [Fact]
        public void ASavedIdTheUnitsLackFallsBackToTheDefault()
        {
            string key = NewKey();
            PageStateService.Instance.SetConverterPair(key, "gone", "c");

            ConverterViewModel viewModel = ViewModel(Source(key));

            Assert.Equal("a", viewModel.TopUnit!.Id);
            Assert.Equal("c", viewModel.BottomUnit!.Id);
        }


        // === settings ===

        [Fact]
        public void ASettingsChangeRedrawsWithoutTouchingTheInput()
        {
            var numbers = new CalculatorSettings { DecimalMark = DecimalMark.Dot };
            var precision = new ConverterSettings { UnitDecimals = 4 };
            ConverterViewModel viewModel = ViewModel(numbers: numbers, precision: precision);
            viewModel.BottomUnit = Unit(viewModel, "c");
            Type(viewModel, "1234.5");

            numbers.DecimalMark = DecimalMark.Comma;
            numbers.GroupDigits = true;

            Assert.Equal(",", viewModel.DecimalMarkLabel);
            Assert.Equal("1 234,5", viewModel.TopText);
            Assert.Equal("12,345", viewModel.BottomText);

            precision.UnitDecimals = 2;
            Type(viewModel, "67");

            Assert.Equal("12,35", viewModel.BottomText);
        }

        [Fact]
        public void ARefreshDoesNotRedrawASettingsChangeTwice()
        {
            var rates = new RateTable { Rates = { ["EUR"] = 1, ["USD"] = 1.08427 } };
            var numbers = new CalculatorSettings { DecimalMark = DecimalMark.Dot };
            ConverterViewModel viewModel = ViewModel(new CurrencyUnitSource(() => rates), numbers);

            viewModel.RefreshCommand.Execute(null);
            viewModel.RefreshCommand.Execute(null);

            int redraws = 0;
            viewModel.PropertyChanged += (_, e) => { if (e.PropertyName == nameof(viewModel.DecimalMarkLabel)) redraws++; };
            numbers.DecimalMark = DecimalMark.Comma;

            Assert.Equal(1, redraws);
        }

        // 10 EUR = 10.8427 USD:
        // 2 decimals → 10.84
        // 0 decimals → 11
        [Fact]
        public void MoneyRoundsToTheCurrencyDecimals()
        {
            var rates = new RateTable { Rates = { ["EUR"] = 1, ["USD"] = 1.08427 } };
            var precision = new ConverterSettings();
            ConverterViewModel viewModel = ViewModel(new CurrencyUnitSource(() => rates), precision: precision);

            Type(viewModel, "10");

            Assert.Equal("10.84", viewModel.BottomText);
            Assert.Equal("1 EUR = 1.0843 USD", viewModel.RateText);

            precision.CurrencyDecimals = 0;
            Assert.Equal("11", viewModel.BottomText);
        }

        [Fact]
        public void WithoutRatesTheRateLineSaysSo()
        {
            ConverterViewModel viewModel = ViewModel(new CurrencyUnitSource(() => null));

            Type(viewModel, "5");

            Assert.Equal("No rates available", viewModel.RateText);
            Assert.Equal("0", viewModel.BottomText);
        }


        // === extended mode ===

        private static string Row(ConverterViewModel viewModel, string id)
        {
            foreach (UnitValue row in viewModel.ExtendedValues)
                if (row.Unit.Id == id) return $"{row.Value} {row.Unit.Symbol}";

            throw new ArgumentException(id);
        }

        [Fact]
        public void ExtendedListsEveryUnitButTheTopOne()
        {
            ConverterViewModel viewModel = ViewModel();
            Assert.Empty(viewModel.ExtendedValues);

            viewModel.WantsExtended = true;
            Type(viewModel, "5");

            Assert.Equal(new[] { "b", "c" }, viewModel.ExtendedValues.Select(v => v.Unit.Id));
            Assert.Equal("0.5 b", Row(viewModel, "b"));
            Assert.Equal("0.05 c", Row(viewModel, "c"));

            viewModel.WantsExtended = false;
            Assert.Empty(viewModel.ExtendedValues);
        }

        [Fact]
        public void ExtendedHandsTheInputToTheTopLine()
        {
            ConverterViewModel viewModel = ViewModel();
            viewModel.ActivateLine(top: false);
            Type(viewModel, "3");

            viewModel.WantsExtended = true;

            Assert.True(viewModel.IsTopActive);
            Assert.Equal("30", viewModel.TopText);
            Assert.Equal("0.3 c", Row(viewModel, "c"));

            Type(viewModel, "4");
            Assert.Equal("4", viewModel.TopText);
        }

        [Fact]
        public void APickMovesItsUnitAndValueUp()
        {
            ConverterViewModel viewModel = ViewModel();
            viewModel.WantsExtended = true;
            Type(viewModel, "500");

            viewModel.PickExtended(viewModel.ExtendedValues.First(v => v.Unit.Id == "c"));

            Assert.Equal("c", viewModel.TopUnit!.Id);
            Assert.Equal("b", viewModel.BottomUnit!.Id);
            Assert.Equal("5", viewModel.TopText);
            Assert.Equal("500 a", Row(viewModel, "a"));
            Assert.Equal("50 b", Row(viewModel, "b"));

            Type(viewModel, "2");
            Assert.Equal("2", viewModel.TopText);
            Assert.Equal("200 a", Row(viewModel, "a"));
        }

        [Fact]
        public void APickOfTheBottomUnitSwapsThePair()
        {
            ConverterViewModel viewModel = ViewModel();
            viewModel.WantsExtended = true;
            Type(viewModel, "20");

            viewModel.PickExtended(viewModel.ExtendedValues.First(v => v.Unit.Id == "b"));

            Assert.Equal("b", viewModel.TopUnit!.Id);
            Assert.Equal("a", viewModel.BottomUnit!.Id);
            Assert.Equal("2", viewModel.TopText);

            viewModel.WantsExtended = false;
            Assert.Equal("20", viewModel.BottomText);
        }

        [Fact]
        public void ExtendedIsSavedPerConverter()
        {
            string key = NewKey();
            ConverterViewModel viewModel = ViewModel(Source(key));

            viewModel.WantsExtended = true;

            ConverterViewModel again = ViewModel(Source(key));
            Assert.True(again.WantsExtended);
            Assert.True(again.IsExtended);
            Assert.False(ViewModel().IsExtended);
        }

        [Fact]
        public void HeldBackExtendedShowsTheTwoLinesAndComesBack()
        {
            ConverterViewModel viewModel = ViewModel();
            viewModel.WantsExtended = true;
            Type(viewModel, "5");

            viewModel.HoldBackExtended(true);
            Assert.False(viewModel.IsExtended);
            Assert.True(viewModel.WantsExtended);
            Assert.Empty(viewModel.ExtendedValues);
            Assert.Equal("0.5", viewModel.BottomText);

            viewModel.HoldBackExtended(false);
            Assert.True(viewModel.IsExtended);
            Assert.Equal("0.05 c", Row(viewModel, "c"));
        }

        [Fact]
        public void APickCommandPicksItsRow()
        {
            ConverterViewModel viewModel = ViewModel();
            viewModel.WantsExtended = true;
            Type(viewModel, "500");

            viewModel.ExtendedValues.First(v => v.Unit.Id == "c").PickCommand.Execute(null);

            Assert.Equal("c", viewModel.TopUnit!.Id);
            Assert.Equal("5", viewModel.TopText);
        }

        [Fact]
        public void ExtendedFooterSaysWhenThereAreNoRates()
        {
            var rates = new RateTable { Rates = { ["EUR"] = 1, ["USD"] = 1.08427 } };

            Assert.Equal("No rates available", ViewModel(new CurrencyUnitSource(() => null)).ExtendedEmptyText);
            Assert.Equal("", ViewModel(new CurrencyUnitSource(() => rates)).ExtendedEmptyText);
        }


        // === keyboard and clipboard ===

        [Fact]
        public void APastedNumberReplacesTheActiveLine()
        {
            ConverterViewModel viewModel = ViewModel();
            Type(viewModel, "7");

            Assert.True(viewModel.Paste("12,5"));
            Assert.Equal("12.5", viewModel.TopText);
            Assert.False(viewModel.Paste("1+2"));
            Assert.Equal("12.5", viewModel.TopText);
        }

        [Fact]
        public void ACopyTakesTheConvertedLineInTheDecimalMark()
        {
            ConverterViewModel viewModel = ViewModel(numbers: new CalculatorSettings { DecimalMark = DecimalMark.Comma });
            Type(viewModel, "5");

            Assert.Equal("0,5", viewModel.CopyText());
        }

        [Fact]
        public void UpAndDownChooseTheLine()
        {
            ConverterViewModel viewModel = ViewModel();
            viewModel.Press(KeyMap.Down);
            Assert.True(viewModel.IsBottomActive);

            viewModel.Press("3");
            viewModel.Press(KeyMap.Up);
            Assert.True(viewModel.IsTopActive);
            Assert.Equal("30", viewModel.TopText);
        }

        [Fact]
        public void TheConverterIgnoresCalculatorSigns()
        {
            ConverterViewModel viewModel = ViewModel();
            viewModel.Press("4");
            viewModel.Press("cmd_sin");
            viewModel.Press(KeyMap.Backspace);
            viewModel.Press("2");

            Assert.Equal("2", viewModel.TopText);
        }


        // === numbers over a power of ten ===

        // a top line and a bottom line far apart, so a small amount needs a power of ten:
        // 1 a = 1e-9 b
        private static ConverterViewModel FarApart() => ViewModel(new LinearUnitSource(NewKey(), "a", "b", new[]
        {
            ("a", "a", "A", 1.0),
            ("b", "b", "B", 1e9)
        }));

        // a number over a power of ten goes as a whole, since its digits alone would be another value:
        // 3e-9, delete → 0, not 3
        [Theory]
        [InlineData("3", false)]             // 3 a = 3e-9 b
        [InlineData("12345", false)]         // 1.2345e-5 b
        [InlineData("9000000000", true)]     // 9e18 a on the top line
        public void BackspaceTakesANumberOverAPowerOfTenAsAWhole(string typed, bool top)
        {
            ConverterViewModel viewModel = FarApart();
            viewModel.ActivateLine(!top);
            Type(viewModel, typed);
            viewModel.ActivateLine(top);
            Assert.Contains("e", top ? viewModel.TopText : viewModel.BottomText);

            Type(viewModel, "<");
            Assert.Equal("0", viewModel.TopText);
            Assert.Equal("0", viewModel.BottomText);

            Type(viewModel, "<");
            Assert.Equal("0", top ? viewModel.TopText : viewModel.BottomText);

            Type(viewModel, "12");
            Assert.Equal("12", top ? viewModel.TopText : viewModel.BottomText);
        }

        // 3e-9 copied from a converter goes back into a converter and into the Scientific page
        [Fact]
        public void ACopyOverAPowerOfTenPastesBack()
        {
            ConverterViewModel viewModel = FarApart();
            Type(viewModel, "3");
            Assert.Equal("3e-9", viewModel.CopyText());

            ConverterViewModel target = FarApart();
            target.ActivateLine(top: false);
            Assert.True(target.Paste(viewModel.CopyText()));
            Assert.Equal("3e-9", target.BottomText);
            Assert.Equal("3", target.TopText);

            List<string>? signs = KeyMap.ForPaste(viewModel.CopyText(), PadKind.Scientific);
            Assert.Equal(new[] { "3", "cmd_exp", "-", "9", "cmd_nav_right" }, signs);
        }

        // every size of number, in both decimal marks and with every number of decimals
        [Fact]
        public void EveryCopyPastesBackUnchanged()
        {
            foreach (DecimalMark mark in new[] { DecimalMark.Dot, DecimalMark.Comma })
            {
                for (int decimals = 0; decimals <= 10; decimals++)
                {
                    for (int power = -12; power <= 20; power++)
                    {
                        double amount = 1.23456789 * Math.Pow(10, power);
                        var numbers = new CalculatorSettings { DecimalMark = mark };
                        var precision = new ConverterSettings { UnitDecimals = decimals };
                        var source = new LinearUnitSource(NewKey(), "a", "b", new[] { ("a", "a", "A", amount), ("b", "b", "B", 1.0) });

                        ConverterViewModel viewModel = ViewModel(source, numbers, precision);
                        Type(viewModel, "1");
                        string copy = viewModel.CopyText();

                        ConverterViewModel target = ViewModel(source, numbers, precision);
                        target.ActivateLine(top: false);
                        Assert.True(target.Paste(copy), copy);
                        Assert.Equal(viewModel.BottomText, target.BottomText);
                    }
                }
            }
        }

        [Theory]
        [InlineData("1,5e3", "1.5e3", "0.0000015")]
        [InlineData("1.5E+3", "1.5e3", "0.0000015")]
        [InlineData("2e\u22123", "2e-3", "2e-12")] // the real minus
        public void AnExponentIsPasted(string text, string top, string bottom)
        {
            ConverterViewModel viewModel = ViewModel(new LinearUnitSource(NewKey(), "a", "b", new[]
            {
                ("a", "a", "A", 1.0),
                ("b", "b", "B", 1e9)
            }), precision: new ConverterSettings { UnitDecimals = 10 });

            Assert.True(viewModel.Paste(text));
            Assert.Equal(top, viewModel.TopText);
            Assert.Equal(bottom, viewModel.BottomText);

            Type(viewModel, "7"); // the next digit starts over, as after a switch of the line
            Assert.Equal("7", viewModel.TopText);
        }

        [Theory]
        [InlineData("e5")]
        [InlineData(".e5")]
        [InlineData("1e")]
        [InlineData("1e-")]
        [InlineData("1e5e5")]
        [InlineData("1e5.5")]
        [InlineData("1e5 km")]
        [InlineData("1e999")] // past the range of a double
        public void ABrokenExponentIsRefusedAndChangesNothing(string text)
        {
            ConverterViewModel viewModel = ViewModel();
            Type(viewModel, "42");

            Assert.False(viewModel.Paste(text));
            Assert.Equal("42", viewModel.TopText);
        }

        // random keys against what holds for any input:
        // the active line is a number, and the other line is its conversion
        // (a fixed seed, so a failure comes back on the next run)
        [Fact]
        public void TheOtherLineAlwaysFollowsTheActiveOne()
        {
            var random = new Random(20270101);
            var source = new LinearUnitSource(NewKey(), "a", "b", new[] { ("a", "a", "A", 1.0), ("b", "b", "B", 1e9) });
            var precision = new ConverterSettings();
            const string keys = "0123456789.<<<udp";

            for (int run = 0; run < 2000; run++)
            {
                ConverterViewModel viewModel = ViewModel(source, precision: precision);
                string trail = "";

                for (int step = 0; step < 20; step++)
                {
                    char key = keys[random.Next(keys.Length)];
                    trail += key;

                    if (key == 'u') viewModel.ActivateLine(top: true);
                    else if (key == 'd') viewModel.ActivateLine(top: false);
                    else if (key == 'p') Assert.True(viewModel.Paste(viewModel.CopyText()), trail);
                    else Type(viewModel, key.ToString());

                    string active = viewModel.IsTopActive ? viewModel.TopText : viewModel.BottomText;
                    string other = viewModel.IsTopActive ? viewModel.BottomText : viewModel.TopText;

                    Assert.True(double.TryParse(active, NumberStyles.Float,
                        CultureInfo.InvariantCulture, out double amount), trail + ": " + active);

                    double converted = viewModel.IsTopActive
                        ? source.Convert("a", "b", amount)!.Value
                        : source.Convert("b", "a", amount)!.Value;
                    Assert.True(UnitFormat.Amount(converted, false, precision) == other, trail + ": " + active + " and " + other);
                }
            }
        }
    }
}
