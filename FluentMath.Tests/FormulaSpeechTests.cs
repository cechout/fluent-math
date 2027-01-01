using System.Collections.Generic;
using FluentMath.Models;
using FluentMath.ViewModels;
using Xunit;

namespace FluentMath.Tests
{
    // the spoken formula:
    // the words for a formula, and what is said when the caret moves into or out of a slot
    public class FormulaSpeechTests
    {
        private static CalculatorViewModel Empty()
        {
            return new CalculatorViewModel(new CalculatorSettings { DecimalMark = DecimalMark.Dot });
        }

        private static CalculatorViewModel Typed(string text)
        {
            CalculatorViewModel viewModel = Empty();
            Assert.True(viewModel.Paste(text, PadKind.Scientific), text + " was refused");
            return viewModel;
        }

        private static string Spoken(CalculatorViewModel viewModel)
        {
            return FormulaSpeech.Speak(viewModel.InputTokens, ".");
        }


        // === the words ===

        [Theory]
        [InlineData("2*(3+4)", "2 times open bracket 3 plus 4 close bracket")]
        [InlineData("1.5-2/3", "1.5 minus 2 divided by 3")]
        [InlineData("√9+1", "square root of 9, plus 1")]            // one piece: spoken bare
        [InlineData("√(7+9)", "square root of 7 plus 9, end root")] // several pieces: closed with "end root"
        [InlineData("2^10", "2 to the power of 10")]
        [InlineData("2^(3+1)", "2 to the power of 3 plus 1, end power")]
        [InlineData("5²", "5 squared")]
        [InlineData("4!+π", "4 factorial plus pi")]
        public void AFormulaIsSpokenInWords(string typed, string spoken)
        {
            Assert.Equal(spoken, Spoken(Typed(typed)));
        }

        [Fact]
        public void AFractionIsSpokenOverItsHalves()
        {
            CalculatorViewModel viewModel = Empty();
            foreach (string sign in new[] { "1", "cmd_frac", "2", KeyMap.Right, "+", "3" }) viewModel.Press(sign);

            Assert.Equal("1 over 2, plus 3", Spoken(viewModel));
        }

        [Fact]
        public void AFunctionIsSpokenByItsName()
        {
            CalculatorViewModel viewModel = Empty();
            foreach (string sign in new[] { "cmd_sin", "3", "0" }) viewModel.Press(sign);

            Assert.Equal("sine of 30", Spoken(viewModel));
        }

        [Theory]
        [InlineData("7/3", "2.3 recurring")]
        [InlineData("1/6", "0.1, 6 recurring")] // the 1 does not repeat
        public void ARecurringDecimalIsSpokenAsOneNumber(string typed, string spoken)
        {
            CalculatorViewModel viewModel = Typed(typed);
            viewModel.Press(KeyMap.Calculate);
            viewModel.ToggleAnswerFormCommand.Execute(null); // from the fraction to the recurring decimal

            Assert.Equal(spoken, Spoken(viewModel));
        }

        [Fact]
        public void AnEmptyDisplayIsZero()
        {
            Assert.Equal("0", FormulaSpeech.Speak(new List<MathToken>(), "."));
        }


        // === caret ===

        [Fact]
        public void TheCaretIsAnnouncedOnlyWhenItChangesSlot()
        {
            CalculatorViewModel viewModel = Empty();
            List<string?> notices = new List<string?>();
            IReadOnlyList<MathToken>? caret = null;

            // Down puts the caret at the start of the denominator, so the first Right stays in it and says nothing:
            // 1/|2 → 1/2| → behind the fraction
            foreach (string sign in new[] { "1", "cmd_frac", "2", KeyMap.Up, KeyMap.Down, KeyMap.Right, KeyMap.Right })
            {
                viewModel.Press(sign);
                notices.Add(FormulaSpeech.CaretMove(viewModel.InputTokens, caret, viewModel.CaretTokens, viewModel.CaretIndex));
                caret = viewModel.CaretTokens;
            }

            Assert.Equal(new string?[] { null, "in the denominator", null, "in the numerator", "in the denominator", null, "after the fraction" }, notices);
        }

        [Fact]
        public void NothingIsAnnouncedOnTheMainLine()
        {
            CalculatorViewModel viewModel = Empty();
            viewModel.Press("7");

            Assert.Null(FormulaSpeech.CaretMove(viewModel.InputTokens, null, viewModel.CaretTokens, viewModel.CaretIndex));
        }
    }
}
