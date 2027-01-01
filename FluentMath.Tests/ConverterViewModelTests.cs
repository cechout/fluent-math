using System;
using System.IO;
using System.Linq;
using FluentMath.Models;
using FluentMath.Models.Converters;
using FluentMath.Persistence.Services;
using FluentMath.ViewModels;
using Xunit;

namespace FluentMath.Tests
{
    // the folder the page state of these tests is saved to, instead of the one of the installed app
    public sealed class ConverterStateFolder : IDisposable
    {
        private readonly string _folder = Path.Combine(Path.GetTempPath(), "FluentMathTests", Guid.NewGuid().ToString("N"));

        public ConverterStateFolder()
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
    public class ConverterViewModelTests : IClassFixture<ConverterStateFolder>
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
    }
}
