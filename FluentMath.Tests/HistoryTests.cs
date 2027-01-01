using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using FluentMath.Models;
using FluentMath.Persistence.Models;
using FluentMath.Persistence.Services;
using FluentMath.ViewModels;
using Xunit;

namespace FluentMath.Tests
{
    // the history:
    // what goes in on =, what comes back on a click, and what survives on disk
    public class HistoryTests : IDisposable
    {
        private readonly string _folder = Path.Combine(Path.GetTempPath(), "FluentMathTests", Guid.NewGuid().ToString("N"));

        public void Dispose()
        {
            if (Directory.Exists(_folder)) Directory.Delete(_folder, recursive: true);
        }

        // the tokens as the plain text a copy writes, which tells every structure apart, e.g. "√9+1"
        private static string Text(IReadOnlyList<MathToken> tokens) => FormulaText.Write(tokens, ".");

        private static CalculatorViewModel Typed(params string[] keys)
        {
            var viewModel = new CalculatorViewModel();
            CalculatorViewModelTests.Press(viewModel, keys);
            return viewModel;
        }


        // === what goes in ===

        [Fact]
        public void ASuccessfulCalculationGoesInWithItsFormulaAndResult()
        {
            CalculatorViewModel viewModel = Typed("1", "+", "2", "=");

            HistoryEntry entry = Assert.Single(viewModel.History.Entries);
            Assert.Equal("1+2", Text(entry.Formula));
            Assert.Equal("3", Text(entry.Result));
        }

        [Fact]
        public void TheNewestCalculationIsFirst()
        {
            CalculatorViewModel viewModel = Typed("1", "+", "2", "=", "5", "*", "3", "=");

            Assert.Equal(2, viewModel.History.Entries.Count);
            Assert.Equal("15", Text(viewModel.History.Entries[0].Result));
            Assert.Equal("3", Text(viewModel.History.Entries[1].Result));
        }

        [Fact]
        public void AnErrorAddsNothing()
        {
            Assert.Empty(Typed("1", "/", "0", "=").History.Entries);
        }

        [Fact]
        public void EqualsOnTheEmptyDisplayAddsNothing()
        {
            Assert.Empty(Typed("=").History.Entries);
        }

        [Fact]
        public void EqualsPressedAgainOnItsResultIsKeptOnce()
        {
            Assert.Single(Typed("1", "+", "2", "=", "=").History.Entries);
        }

        [Fact]
        public void TheSameCalculationLaterStillGoesInAgain()
        {
            Assert.Equal(3, Typed("1", "+", "2", "=", "4", "=", "1", "+", "2", "=").History.Entries.Count);
        }

        // the history entry holds a copy, since the next calculation clears the tree of the formula in place
        [Fact]
        public void TheNextCalculationLeavesTheEntryAsItWas()
        {
            CalculatorViewModel viewModel = Typed("1", "+", "2", "=", "7", "-", "4");

            Assert.Equal("1+2", Text(viewModel.History.Entries[0].Formula));
        }

        [Fact]
        public void ClearingEmptiesTheList()
        {
            CalculatorViewModel viewModel = Typed("1", "+", "2", "=");
            int changes = 0;
            viewModel.History.Changed += (s, e) => changes++;

            viewModel.History.Clear();

            Assert.Empty(viewModel.History.Entries);
            Assert.Equal(1, changes);
        }

        [Fact]
        public void DeletingOneEntryLeavesTheOthers()
        {
            CalculatorViewModel viewModel = Typed("1", "+", "2", "=", "5", "*", "3", "=", "9", "-", "1", "=");
            int changes = 0;
            viewModel.History.Changed += (s, e) => changes++;

            viewModel.History.Remove(viewModel.History.Entries[1]);

            Assert.Equal(new[] { "8", "3" }, viewModel.History.Entries.Select(entry => Text(entry.Result)));
            Assert.Equal(1, changes);
        }


        // === what a click types ===

        [Fact]
        public void AClickTypesTheResultInAtTheCaret()
        {
            CalculatorViewModel viewModel = Typed("1", "+", "2", "=", "5", "*");

            viewModel.InsertFromHistory(viewModel.History.Entries[0]);

            Assert.NotNull(viewModel.CaretTokens);
            Assert.Equal("5×3", Text(viewModel.InputTokens));

            CalculatorViewModelTests.Press(viewModel, "=");
            Assert.Equal("15", Text(viewModel.InputTokens));
        }

        // |+1, a click on the result 3 → 3+1
        [Fact]
        public void TheValueGoesInBetweenWhatIsTypedLeftAndRight()
        {
            CalculatorViewModel viewModel = Typed("1", "+", "2", "=", "AC", "+", "1", "cmd_nav_left", "cmd_nav_left");

            viewModel.InsertFromHistory(viewModel.History.Entries[0]);

            Assert.Equal("3+1", Text(viewModel.InputTokens));
        }

        [Fact]
        public void OnAShownResultTheValueStartsOver()
        {
            CalculatorViewModel viewModel = Typed("1", "+", "2", "=", "4", "=");

            viewModel.InsertFromHistory(viewModel.History.Entries[1]);

            Assert.Equal("3", Text(viewModel.InputTokens));
        }

        // a negative value goes in with brackets, so the square takes the minus along:
        // 5×(−3)² = 45, not 5×−3² = −45
        [Fact]
        public void ANegativeValueBindsAsOneOperand()
        {
            CalculatorViewModel viewModel = Typed("0", "-", "3", "=", "5", "*");

            viewModel.InsertFromHistory(viewModel.History.Entries[0]);
            CalculatorViewModelTests.Press(viewModel, "cmd_pow_2", "=");

            Assert.Equal("45", Text(viewModel.InputTokens));
        }

        // the value of a history entry keeps the full value behind its digits, as a result that is carried on does:
        // 1÷3, then ×3 → 1, not 0.999999999999
        [Fact]
        public void TheValueKeepsItsFullPrecision()
        {
            var viewModel = new CalculatorViewModel(new CalculatorSettings { ExactFirst = false });
            CalculatorViewModelTests.Press(viewModel, "1", "/", "3", "=", "AC");

            viewModel.InsertFromHistory(viewModel.History.Entries[0]);
            CalculatorViewModelTests.Press(viewModel, "*", "3", "=");

            Assert.Equal("1", Text(viewModel.InputTokens));
        }

        [Fact]
        public void TheEntryStaysAsItWasAfterItsValueIsEdited()
        {
            CalculatorViewModel viewModel = Typed("1", "2", "+", "1", "=", "AC");

            viewModel.InsertFromHistory(viewModel.History.Entries[0]);
            CalculatorViewModelTests.Press(viewModel, "back");

            Assert.Equal("13", Text(viewModel.History.Entries[0].Value));
        }


        // === tokens as data ===

        [Fact]
        public void EveryStructureComesBackFromItsData()
        {
            CalculatorViewModel viewModel = Typed(
                "cmd_sqrt", "2", "cmd_nav_right", "+",
                "cmd_sin", "3", "0", "cmd_nav_right", "+",
                "cmd_log_b", "2", "cmd_nav_right", "8", "cmd_nav_right", "+",
                "cmd_pi", "cmd_pow_n", "2", "cmd_nav_right", "+",
                "cmd_frac_mixed", "1", "cmd_nav_right", "1", "cmd_nav_down", "2", "cmd_nav_right", "+",
                "5", "cmd_fact", "+", "cmd_ans", "+", "3", "cmd_prefix_kilo");

            List<MathToken> formula = MathTokenCloner.CloneList(viewModel.InputTokens);
            List<MathToken>? back = TokenCodec.FromData(TokenCodec.ToData(formula));

            Assert.NotNull(back);
            Assert.Equal(Text(formula), Text(back!));
        }

        [Fact]
        public void TheCalculusStructuresComeBackFromTheirData()
        {
            CalculatorViewModel viewModel = Typed("cmd_integral", "0", "cmd_nav_right", "1", "cmd_nav_right", "cmd_x");

            List<MathToken> formula = MathTokenCloner.CloneList(viewModel.InputTokens);
            List<MathToken>? back = TokenCodec.FromData(TokenCodec.ToData(formula));

            Assert.NotNull(back);
            Assert.Equal(Text(formula), Text(back!));
        }

        [Fact]
        public void DataThatNamesNoTokenReadsAsNothing()
        {
            var bad = new List<TokenData> { new TokenData { Type = TokenType.LargeOperator, Value = "Nonsense" } };
            Assert.Null(TokenCodec.FromData(bad));

            // a fraction with one slot instead of two
            var wrongSlots = new List<TokenData> { new TokenData { Type = TokenType.Fraction, Slots = new() { new() } } };
            Assert.Null(TokenCodec.FromData(wrongSlots));
        }


        // === on disk ===

        private HistoryData SavedHistory()
        {
            CalculatorViewModel viewModel = Typed("cmd_sqrt", "9", "cmd_nav_right", "+", "1", "=");
            HistoryEntry entry = viewModel.History.Entries[0];

            return new HistoryData
            {
                Calculators =
                {
                    ["ScientificPage"] = new List<HistoryEntryData>
                    {
                        new HistoryEntryData
                        {
                            Formula = TokenCodec.ToData(entry.Formula),
                            Result = TokenCodec.ToData(entry.Result),
                            Value = TokenCodec.ToData(entry.Value)
                        }
                    }
                }
            };
        }

        [Fact]
        public void TheHistoryComesBackAsItWasSaved()
        {
            var writer = new PersistenceService(_folder);
            writer.SaveHistoryDebounced(SavedHistory());
            writer.FlushAll();

            HistoryEntryData loaded = Assert.Single(new PersistenceService(_folder).LoadHistory().Calculators["ScientificPage"]);

            Assert.Equal("√9+1", Text(TokenCodec.FromData(loaded.Formula)!));
            Assert.Equal("4", Text(TokenCodec.FromData(loaded.Result)!));
        }

        [Fact]
        public void ResettingTheHistoryLeavesEverythingElseAlone()
        {
            var service = new PersistenceService(_folder);
            service.SaveSettingsDebounced(new AppSettingsData { AppTheme = "Dark" });
            service.SaveHistoryDebounced(SavedHistory());
            service.FlushAll();

            service.ResetHistory();

            Assert.True(File.Exists(Path.Combine(_folder, PersistenceService.SettingsFileName)));
            Assert.False(File.Exists(Path.Combine(_folder, PersistenceService.HistoryFileName)));
        }

        [Fact]
        public void ResettingEverythingTakesTheHistoryAlong()
        {
            var service = new PersistenceService(_folder);
            service.SaveHistoryDebounced(SavedHistory());
            service.FlushAll();

            service.ResetAll();

            Assert.False(File.Exists(Path.Combine(_folder, PersistenceService.HistoryFileName)));
        }

        [Fact]
        public void TheBackupCarriesTheHistory()
        {
            string zip = Path.Combine(_folder, "backup.zip");
            var service = new PersistenceService(_folder);
            service.SaveHistoryDebounced(SavedHistory());
            service.ExportBackup(zip);

            var changed = new PersistenceService(_folder);
            changed.SaveHistoryDebounced(new HistoryData());
            changed.FlushAll();

            Assert.True(new PersistenceService(_folder).ImportBackup(zip));
            Assert.Single(new PersistenceService(_folder).LoadHistory().Calculators["ScientificPage"]);
        }
    }
}
