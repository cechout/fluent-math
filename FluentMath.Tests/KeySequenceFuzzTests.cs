using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using FluentMath.Engines;
using FluentMath.Models;
using FluentMath.ViewModels;
using Xunit;

namespace FluentMath.Tests
{
    // random key sequences against what holds for any input:
    // - nothing throws
    // - the input line always holds something
    // - every address written into the LaTeX can be handed back
    // (a fixed seed, so a failure comes back on the next run)
    // (every failure prints the sequence, a throw included)
    public class KeySequenceFuzzTests
    {
        private const int Seed = 20260920;
        private const int Sequences = 2000;
        private const int LongestSequence = 20;

        [Fact]
        public void TheEngineSurvivesAnySequenceOfKeys()
        {
            var random = new Random(Seed);
            int addressesChecked = 0;

            for (int run = 0; run < Sequences; run++)
            {
                string[] keys = NextSequence(random, Keys.All);
                string trail = string.Join(" ", keys);

                MathInputManager manager = Traced(trail, () => Keys.Press(keys));

                string latex = manager.GetLatexString(withCursor: true, withAddresses: true);
                Assert.False(string.IsNullOrEmpty(latex), trail);
                Assert.True(CountOf(latex, '{') == CountOf(latex, '}'), trail);

                // the same formula without a caret and without addresses
                Assert.False(string.IsNullOrEmpty(manager.GetLatexString(withCursor: false)), trail);

                EvaluationResult result = Traced(trail, () => new MathEvaluator().Evaluate(manager.RootTokens));
                if (result.IsSuccess)
                {
                    Assert.False(double.IsNaN(result.Value), trail);
                    Assert.False(double.IsInfinity(result.Value), trail);
                    Assert.False(string.IsNullOrEmpty(ResultFormatter.ToLatex(result.Value)), trail);
                }
                else
                {
                    Assert.True(result.Error != EvaluationError.None, trail);
                }

                addressesChecked += AssertEveryAddressResolves(manager, latex, trail);
            }

            // without a single address the check in the loop would pass unnoticed
            Assert.True(addressesChecked > 1000, "only " + addressesChecked + " addresses were checked");
        }

        // after a delete the caret never stands in front of a power or a mixed fraction, only inside its first slot,
        // so the next digit joins the number on screen
        [Fact]
        public void ADeleteNeverLeavesTheCaretInFrontOfAPower()
        {
            var random = new Random(Seed);
            int checkedDeletes = 0;

            for (int run = 0; run < Sequences; run++)
            {
                string[] keys = NextSequence(random, new[]
                {
                    "1", "2", "+", "(", "pow", "mixed", "frac", "sqrt", "left", "left", "left", "right", "up", "down"
                });
                string trail = string.Join(" ", keys);
                MathInputManager manager = Keys.Press(keys);

                // deletes until nothing is left in front of the caret
                for (int i = 0; i < LongestSequence; i++)
                {
                    manager.Backspace();
                    checkedDeletes++;

                    int index = manager.ActiveCursorIndex;
                    if (index >= manager.ActiveTokens.Count) continue;

                    MathToken next = manager.ActiveTokens[index];
                    Assert.False(next is PowerToken || next is MixedFractionToken, trail + " and " + (i + 1) + " deletes");
                }
            }

            Assert.Equal(Sequences * LongestSequence, checkedDeletes);
        }

        // hands every address in the LaTeX back to SetCursorPosition, which has to accept it, and counts them:
        // htmlData{p=0.1@0} → 0.1@0
        private static int AssertEveryAddressResolves(MathInputManager manager, string latex, string trail)
        {
            int checkedAddresses = 0;

            foreach (Match match in Regex.Matches(latex, @"htmlData\{p=([^}]+)\}"))
            {
                string address = match.Groups[1].Value;
                Assert.True(manager.SetCursorPosition(address), trail + "  |  address " + address);
                checkedAddresses++;
            }

            return checkedAddresses;
        }

        [Fact]
        public void TheKeypadSurvivesAnySequenceOfKeys()
        {
            var random = new Random(Seed);
            var vocabulary = new List<string>(Vocabulary.Everything()) { "=", "AC", "back", "sd" };

            for (int run = 0; run < Sequences; run++)
            {
                string[] keys = NextSequence(random, vocabulary.ToArray());

                string trail = string.Join(" ", keys);

                var viewModel = new CalculatorViewModel();
                Traced(trail, () =>
                {
                    CalculatorViewModelTests.Press(viewModel, keys);
                    return true;
                });

                Assert.False(string.IsNullOrEmpty(viewModel.InputAndResultText), trail);
                Assert.True(viewModel.CalculationText != null, trail);
            }
        }

        // runs a step and puts the key sequence in front of whatever it throws
        private static T Traced<T>(string trail, Func<T> step)
        {
            try
            {
                return step();
            }
            catch (Exception exception)
            {
                throw new InvalidOperationException("threw after: " + trail, exception);
            }
        }

        private static string[] NextSequence(Random random, string[] vocabulary)
        {
            var keys = new string[random.Next(1, LongestSequence + 1)];
            for (int i = 0; i < keys.Length; i++)
            {
                keys[i] = vocabulary[random.Next(vocabulary.Length)];
            }

            return keys;
        }

        private static int CountOf(string text, char character)
        {
            int count = 0;
            foreach (char candidate in text)
            {
                if (candidate == character) count++;
            }

            return count;
        }
    }
}
