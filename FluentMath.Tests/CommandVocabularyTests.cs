using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using FluentMath.Engines;
using FluentMath.ViewModels;
using Xunit;

namespace FluentMath.Tests
{
    // the command vocabulary against the view model and the pages:
    // presses every key there is, in each of the states of EveryKeySurvivesEveryState
    // (a key missing from ContinuesFromResult clears a shown result to a bare 0 without throwing, which
    // only pressing all of them catches)
    public class CommandVocabularyTests
    {
        // the input line of an empty formula: a 0 and the caret
        private static readonly string BlankDisplay =
            new MathInputManager().GetLatexString(withCursor: true, withAddresses: true);

        public static IEnumerable<object[]> EveryKey() => Vocabulary.EveryKey();

        private static CalculatorViewModel WithAShownResult()
        {
            var viewModel = new CalculatorViewModel();
            CalculatorViewModelTests.Press(viewModel, "1", "+", "1", "=");

            Assert.Equal("2", viewModel.InputAndResultText);
            return viewModel;
        }


        // === the markup and the vocabulary agree ===

        // a sign the vocabulary does not know is a typo and types something else, so both calculator pages are read
        // (only the Scientific page has to carry every command; the Standard page holds a subset)
        [Theory]
        [InlineData("ScientificPage")]
        [InlineData("StandardPage")]
        public void EveryKeyInTheMarkupIsInTheVocabulary(string page)
        {
            foreach (string command in CommandsInMarkup(page))
            {
                Assert.Contains(command, Vocabulary.Commands);
            }
        }

        [Fact]
        public void EveryCommandInTheVocabularyHasAButton()
        {
            List<string> inMarkup = CommandsInMarkup("ScientificPage");

            foreach (string command in Vocabulary.Commands)
            {
                if (Vocabulary.Parked.Contains(command)) continue;

                Assert.True(inMarkup.Contains(command), command + " has no button in ScientificPage.xaml");
            }
        }

        private static List<string> CommandsInMarkup(string page)
        {
            string markup = File.ReadAllText(Vocabulary.PageMarkupPath(page));
            var found = new List<string>();

            foreach (Match match in Regex.Matches(markup, "CommandParameter=\"(cmd_[a-z_0-9]+)\""))
            {
                found.Add(match.Groups[1].Value);
            }

            Assert.NotEmpty(found);
            return found;
        }


        // === no key is dead, except the ones that are declared to be ===

        [Theory]
        [MemberData(nameof(EveryKey))]
        public void EveryKeyThatIsNotAModeOrAnArrowChangesTheFormula(string key)
        {
            if (Vocabulary.ModeOnly.Contains(key)) return;
            if (Vocabulary.Navigation.Contains(key)) return;
            if (Vocabulary.NotImplemented.Contains(key)) return;

            var viewModel = new CalculatorViewModel();
            CalculatorViewModelTests.Press(viewModel, "5");

            string before = viewModel.InputAndResultText;
            CalculatorViewModelTests.Press(viewModel, key);

            Assert.NotEqual(before, viewModel.InputAndResultText);
        }

        // a key that computes nothing yet changes nothing, on a shown result too, where it would leave a bare 0
        // if NotImplementedKeys did not catch it
        // (EveryKeyThatIsNotAModeOrAnArrowChangesTheFormula skips these keys)
        [Theory]
        [MemberData(nameof(NotImplementedKey))]
        public void ANotImplementedKeyLeavesEverythingWhereItIs(string key)
        {
            var viewModel = new CalculatorViewModel();
            CalculatorViewModelTests.Press(viewModel, "5");

            string afterInput = viewModel.InputAndResultText;
            CalculatorViewModelTests.Press(viewModel, key);

            Assert.Equal(afterInput, viewModel.InputAndResultText);

            CalculatorViewModel onAResult = WithAShownResult();
            CalculatorViewModelTests.Press(onAResult, key);

            Assert.Equal("2", onAResult.InputAndResultText);
        }

        // a view key leaves the formula alone, so the left arrow key after it walks back into 1+1:
        // - pressed on a shown result
        // - pressed instead of =, where it evaluates first
        [Theory]
        [MemberData(nameof(ViewKey))]
        public void AViewKeyLeavesTheFormulaBehindTheResultAlone(string key)
        {
            CalculatorViewModel onAResult = WithAShownResult();
            CalculatorViewModelTests.Press(onAResult, key, "cmd_nav_left");

            Assert.Equal(3, onAResult.InputTokens.Count);

            var duringInput = new CalculatorViewModel();
            CalculatorViewModelTests.Press(duringInput, "1", "+", "1", key);
            Assert.Null(duringInput.CaretTokens);

            CalculatorViewModelTests.Press(duringInput, "cmd_nav_left");
            Assert.Equal(3, duringInput.InputTokens.Count);
        }

        public static IEnumerable<object[]> ViewKey()
        {
            foreach (string key in Vocabulary.ViewKeys) yield return new object[] { key };
        }

        public static IEnumerable<object[]> NotImplementedKey()
        {
            foreach (string key in Vocabulary.NotImplemented) yield return new object[] { key };
        }


        // === no key blanks a shown result ===

        [Theory]
        [MemberData(nameof(EveryKey))]
        public void NoKeyLeavesAShownResultAsABareZero(string key)
        {
            CalculatorViewModel viewModel = WithAShownResult();
            CalculatorViewModelTests.Press(viewModel, key);

            Assert.NotEqual(BlankDisplay, viewModel.InputAndResultText);
        }

        [Theory]
        [MemberData(nameof(EveryKey))]
        public void EveryKeyThatContinuesKeepsTheResultOnScreen(string key)
        {
            if (!Vocabulary.ContinuesFromResult.Contains(key)
                && !Vocabulary.Operators.Contains(key)
                && !Vocabulary.OperatorCommands.Contains(key)) return;

            CalculatorViewModel viewModel = WithAShownResult();
            CalculatorViewModelTests.Press(viewModel, key);

            Assert.Contains("2", viewModel.InputAndResultText);
        }


        // === nothing throws, whatever the state ===

        [Theory]
        [MemberData(nameof(EveryKey))]
        public void EveryKeySurvivesEveryState(string key)
        {
            PressOn(key);                                    // empty input
            PressOn(key, "5");                               // a plain number
            PressOn(key, "1", "+", "1", "=");                // a shown result
            PressOn(key, "3", "frac");                       // 3 and the letters f, r, a and c, each typed as a digit
            PressOn(key, "3", "frac", "=");                  // the Syntax ERROR of those letters on screen
            PressOn(key, "cmd_sqrt");                        // inside an empty radicand
            PressOn(key, "2", "cmd_exp", "5");               // inside a scientific exponent
            PressOn(key, "1", "cmd_frac", "2", "cmd_nav_up"); // inside a numerator
        }

        [Theory]
        [MemberData(nameof(EveryKey))]
        public void EveryKeySurvivesBeingPressedTwice(string key)
        {
            PressOn(key, key);
            PressOn(key, "5", key);
        }

        private static void PressOn(string key, params string[] before)
        {
            var viewModel = new CalculatorViewModel();

            CalculatorViewModelTests.Press(viewModel, before);
            CalculatorViewModelTests.Press(viewModel, key);

            Assert.False(string.IsNullOrEmpty(viewModel.InputAndResultText)); // the display always holds something
        }
    }
}
