using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using FluentMath.Models;
using FluentMath.ViewModels;
using Xunit;

namespace FluentMath.Tests
{
    // the keyboard and the clipboard:
    // which key types which sign, what a paste reads and what a copy writes
    public class KeyMapTests
    {
        // === helpers ===

        // every printable ASCII character, and the math signs KeyMap knows beyond them
        private static IEnumerable<char> EveryCharacter()
        {
            for (char c = ' '; c <= '~'; c++) yield return c;
            foreach (char c in "−×÷√²π") yield return c;
        }

        // the result after a paste and =, as LaTeX
        private static string Pasted(string text, PadKind pad = PadKind.Scientific, CalculatorSettings? settings = null)
        {
            CalculatorViewModel viewModel = new CalculatorViewModel(settings ?? new CalculatorSettings { ExactFirst = false });
            Assert.True(viewModel.Paste(text, pad), text + " was refused");
            viewModel.Press(KeyMap.Calculate);

            return viewModel.InputAndResultText;
        }

        private static HashSet<string> SignsInMarkup(string page)
        {
            string markup = File.ReadAllText(Vocabulary.PageMarkupPath(page));
            HashSet<string> signs = Regex.Matches(markup, "CommandParameter=\"([^\"]+)\"")
                .Select(m => m.Groups[1].Value).ToHashSet();

            signs.Add(KeyMap.Calculate);
            signs.Add(KeyMap.Backspace);
            signs.Add(KeyMap.Clear);
            return signs;
        }


        // === typed keys ===

        // a page only types the signs of its own keys, so a letter can never reach a key that is not there
        [Theory]
        [InlineData(PadKind.Standard, "StandardPage")]
        [InlineData(PadKind.Scientific, "ScientificPage")]
        public void EveryTypedSignIsAKeyOfThePage(PadKind pad, string page)
        {
            HashSet<string> onPad = SignsInMarkup(page);

            foreach (char c in EveryCharacter())
            {
                if (KeyMap.ForCharacter(c, pad) is string sign) Assert.True(onPad.Contains(sign), $"{c} types {sign}");
            }
            for (char letter = 'A'; letter <= 'Z'; letter++)
            {
                if (KeyMap.ForControlLetter(letter, pad) is string sign) Assert.True(onPad.Contains(sign), $"Ctrl+{letter} types {sign}");
            }
        }

        [Theory]
        [InlineData('s', "cmd_sin")]
        [InlineData('S', "cmd_asin")]
        [InlineData('o', "cmd_cos")]
        [InlineData('t', "cmd_tan")]
        [InlineData('l', "cmd_log")]
        [InlineData('n', "cmd_ln")]
        [InlineData('q', "cmd_pow_2")]
        [InlineData('@', "cmd_sqrt")]
        [InlineData('^', "cmd_pow_n")]
        [InlineData('y', "cmd_pow_n")]
        [InlineData('!', "cmd_fact")]
        [InlineData('p', "cmd_pi")]
        [InlineData('r', "cmd_inv")]
        [InlineData('x', "cmd_exp")]
        [InlineData('m', "cmd_dms")]
        public void TheLettersAreThoseOfTheWindowsCalculator(char c, string sign)
        {
            Assert.Equal(sign, KeyMap.ForCharacter(c, PadKind.Scientific));
        }

        [Fact]
        public void TheControlLettersTypeTheHyperbolicsAndTheTwoPowers()
        {
            Assert.Equal("cmd_sinh", KeyMap.ForControlLetter('S', PadKind.Scientific));
            Assert.Equal("cmd_pow_e", KeyMap.ForControlLetter('N', PadKind.Scientific));
            Assert.Equal("cmd_root_n", KeyMap.ForControlLetter('Y', PadKind.Scientific));
            Assert.Null(KeyMap.ForControlLetter('S', PadKind.Standard));
        }

        [Fact]
        public void TheStandardPadIgnoresTheScientificLetters()
        {
            Assert.Null(KeyMap.ForCharacter('s', PadKind.Standard));
            Assert.Null(KeyMap.ForCharacter('^', PadKind.Standard));
            Assert.Equal("cmd_sqrt", KeyMap.ForCharacter('@', PadKind.Standard));
        }

        // the numpad sends a comma in a region with a decimal comma:
        // 1,5 → 1.5
        // 1.5 → 1.5
        [Fact]
        public void BothMarksTypeTheDecimalPoint()
        {
            Assert.Equal(".", KeyMap.ForCharacter(',', PadKind.Scientific));
            Assert.Equal(".", KeyMap.ForCharacter(',', PadKind.Converter));
            Assert.Null(KeyMap.ForCharacter('+', PadKind.Converter));
        }

        [Fact]
        public void TypedKeysEvaluateLikeThePad()
        {
            CalculatorViewModel viewModel = new CalculatorViewModel();
            foreach (char c in "2*(3+4)") viewModel.Press(KeyMap.ForCharacter(c, PadKind.Standard)!);
            viewModel.Press(KeyMap.Calculate);

            Assert.Equal("14", viewModel.InputAndResultText);
        }


        // === pasted text ===

        [Theory]
        [InlineData("2*(3+4)", "14")]
        [InlineData(" 2 × 3 ÷ 4 ", "1.5")]
        [InlineData("1,5+1", "2.5")]
        [InlineData("2^(3+1)", "16")] // the whole group is the exponent
        [InlineData("2^3+1", "9")]    // only the 3 is
        [InlineData("2^-1", "0.5")]
        [InlineData("√9+1", "4")]   // only the 9 is under the root
        [InlineData("√(7+9)", "4")] // the whole group is
        [InlineData("3²", "9")]
        [InlineData("1.5E-3*2", "0.003")]
        [InlineData("1.5e-3*2", "0.003")]
        [InlineData("2e3", "2000")]
        [InlineData("2E3", "2000")]
        [InlineData("4!", "24")]
        public void APasteReadsPlainNotation(string text, string result)
        {
            Assert.Equal(result, Pasted(text));
        }

        [Theory]
        [InlineData("sin(30)")] // letters
        [InlineData("1.2.3")]   // a second decimal mark
        [InlineData("2^")]      // no exponent
        [InlineData("√")]       // no radicand
        [InlineData("1E")]      // no power of ten
        [InlineData("")]
        [InlineData("   ")]
        [InlineData("2 = 3")]   // = calculates and is no part of a formula
        public void APasteWithAnythingUnreadableIsRefusedAsAWhole(string text)
        {
            Assert.Null(KeyMap.ForPaste(text, PadKind.Scientific));
        }

        [Fact]
        public void ARefusedPasteChangesNothing()
        {
            CalculatorViewModel viewModel = new CalculatorViewModel();
            viewModel.Press("7");
            string before = viewModel.InputAndResultText;

            Assert.False(viewModel.Paste("7+x", PadKind.Scientific));
            Assert.Equal(before, viewModel.InputAndResultText);
        }

        [Theory]
        [InlineData("2^3")]
        [InlineData("1E3")]
        [InlineData("π")]
        [InlineData("4!")]
        public void TheStandardPadRefusesWhatItHasNoKeyFor(string text)
        {
            Assert.Null(KeyMap.ForPaste(text, PadKind.Standard));
        }

        [Fact]
        public void TheStandardPadReadsItsOwnKeys()
        {
            Assert.Equal("5", Pasted("√16+1", PadKind.Standard));
        }

        [Theory]
        [InlineData("12,5", true)]
        [InlineData(" 3 ", true)]
        [InlineData(".5", true)]
        [InlineData("1+2", false)]
        [InlineData("1.2.3", false)]
        [InlineData(".", false)]
        [InlineData("-3", false)]
        public void AConverterTakesOnePlainNumber(string text, bool taken)
        {
            Assert.Equal(taken, KeyMap.ForPaste(text, PadKind.Converter) != null);
        }


        // === copy ===

        [Fact]
        public void ACopyWritesTheResultInTheDecimalMark()
        {
            CalculatorViewModel viewModel = new CalculatorViewModel(new CalculatorSettings { DecimalMark = DecimalMark.Comma });
            viewModel.Paste("1/4", PadKind.Standard);
            viewModel.Press(KeyMap.Calculate);

            // the display shows the fraction 1/4, the copy is its decimal
            Assert.Equal("0,25", viewModel.CopyText());
        }

        [Fact]
        public void ACopyWritesAPowerOfTenAsE()
        {
            CalculatorViewModel viewModel = new CalculatorViewModel(new CalculatorSettings { DecimalMark = DecimalMark.Dot });
            viewModel.Paste("1.5E20*2", PadKind.Scientific);
            viewModel.Press(KeyMap.Calculate);

            string? copied = viewModel.CopyText();
            Assert.Equal("3E20", copied);
            Assert.NotNull(KeyMap.ForPaste(copied!, PadKind.Scientific)); // the copied text pastes back
        }

        [Theory]
        [InlineData("2*(3+4)", "2×(3+4)")]
        [InlineData("1.5-2/3", "1.5-2÷3")]
        [InlineData("2^(3+1)", "2^(3+1)")]
        [InlineData("√9+√(7+9)", "√9+√(7+9)")]
        [InlineData("1.5E-3", "1.5×10^(-3)")]
        [InlineData("4!+π", "4!+π")]
        public void ACopyDuringInputWritesTheFormula(string typed, string copied)
        {
            CalculatorViewModel viewModel = new CalculatorViewModel(new CalculatorSettings { DecimalMark = DecimalMark.Dot });
            viewModel.Paste(typed, PadKind.Scientific);

            Assert.Equal(copied, viewModel.CopyText());
        }

        [Fact]
        public void ACopiedFormulaPastesBackToTheSameValue()
        {
            CalculatorViewModel source = new CalculatorViewModel(new CalculatorSettings { DecimalMark = DecimalMark.Comma });
            source.Paste("(1,5+2)*3^2-√16", PadKind.Scientific);
            string? copied = source.CopyText();

            CalculatorViewModel target = new CalculatorViewModel(new CalculatorSettings { DecimalMark = DecimalMark.Comma });
            Assert.True(target.Paste(copied!, PadKind.Scientific));
            target.Press(KeyMap.Calculate);
            Assert.Equal("27,5", target.CopyText());
        }

        // a typed pair of brackets is enough, and the copy reads back as the same formula:
        // (1+2)^3 → (1+2)^3, not ((1+2))^3
        [Theory]
        [InlineData("(1+2)^3", "27")]
        [InlineData("(-5)^2", "25")]
        [InlineData("√(9+16)", "5")]
        [InlineData("2^((1+1)(1+1))", "16")] // two groups are not one piece
        public void ACopyBracketsNothingTwice(string text, string result)
        {
            CalculatorViewModel viewModel = new CalculatorViewModel(new CalculatorSettings { DecimalMark = DecimalMark.Dot });
            Assert.True(viewModel.Paste(text, PadKind.Scientific));

            string copied = FormulaText.Write(viewModel.InputTokens, ".");
            Assert.Equal(text, copied);
            Assert.Equal(result, Pasted(copied));
        }

        // the + after Right stands behind the fraction:
        // 1/2, Right, +3 → (1/2)+3
        [Fact]
        public void TheSlashTypesAFractionOnTheScientificPad()
        {
            CalculatorViewModel viewModel = new CalculatorViewModel(new CalculatorSettings { DecimalMark = DecimalMark.Dot });
            foreach (char c in "1/2") viewModel.Press(KeyMap.ForCharacter(c, PadKind.Scientific)!);
            viewModel.Press(KeyMap.Right);
            viewModel.Press("+");
            viewModel.Press("3");

            Assert.Equal("(1/2)+3", viewModel.CopyText());
        }

        [Fact]
        public void TheSlashDividesOnTheStandardPadAndInAPaste()
        {
            Assert.Equal("/", KeyMap.ForCharacter('/', PadKind.Standard));
            Assert.Equal("cmd_frac", KeyMap.ForCharacter('/', PadKind.Scientific));
            Assert.Equal("/", KeyMap.ForCharacter('÷', PadKind.Scientific));
            Assert.Equal("/", KeyMap.ForCharacter(':', PadKind.Scientific));
            Assert.Equal(new[] { "6", "/", "3" }, KeyMap.ForPaste("6/3", PadKind.Scientific));
        }

        [Fact]
        public void AFormulaAnErrorLeftIsCopiedAndAnEmptyOneIsNot()
        {
            CalculatorViewModel viewModel = new CalculatorViewModel(new CalculatorSettings { DecimalMark = DecimalMark.Dot });
            Assert.Null(viewModel.CopyText());

            viewModel.Paste("1/0", PadKind.Standard);
            viewModel.Press(KeyMap.Calculate);
            Assert.Equal("1÷0", viewModel.CopyText());
        }

        [Fact]
        public void TheSpecialKeysReachTheirCommands()
        {
            CalculatorViewModel viewModel = new CalculatorViewModel();
            viewModel.Paste("12", PadKind.Standard);
            viewModel.Press(KeyMap.Backspace);
            viewModel.Press(KeyMap.Calculate);
            Assert.Equal("1", viewModel.InputAndResultText);

            viewModel.Press(KeyMap.Clear);
            Assert.Null(viewModel.CopyText());
        }
    }
}
