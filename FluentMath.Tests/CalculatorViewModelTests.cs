using FluentMath.Models;
using FluentMath.ViewModels;
using System.Collections.Generic;
using Xunit;

namespace FluentMath.Tests
{
    // the calculator view model:
    // - what each key does to a formula being typed
    // - what it does to a shown result: carries it on, edits the formula behind it or starts over
    // - in which result form a result is shown
    public class CalculatorViewModelTests
    {
        // === helpers ===

        // presses the keys one after the other;
        // a text that is no command is split into one key per character:
        // "125" → 1, 2, 5
        internal static void Press(CalculatorViewModel viewModel, params string[] keys)
        {
            foreach (string key in keys)
            {
                switch (key)
                {
                    case "=":
                        viewModel.CalculateCommand.Execute(null);
                        continue;

                    case "AC":
                        viewModel.ClearCommand.Execute(null);
                        continue;

                    case "back":
                        viewModel.BackspaceCommand.Execute(null);
                        continue;

                    case "sd":
                        viewModel.ToggleAnswerFormCommand.Execute(null);
                        continue;
                }

                if (key.StartsWith("cmd_") || key.Length == 1)
                {
                    viewModel.InputCommand.Execute(key);
                    continue;
                }

                foreach (char character in key)
                {
                    viewModel.InputCommand.Execute(character.ToString());
                }
            }
        }

        // a view model that shows every result as its decimal first, where the tests of the S⇔D cycle start:
        // 5÷4 → 1.25, not 5/4
        private static CalculatorViewModel DecimalFirst()
        {
            return new CalculatorViewModel(new CalculatorSettings { ExactFirst = false });
        }

        private static CalculatorViewModel AfterOnePlusOne()
        {
            var viewModel = new CalculatorViewModel();
            Press(viewModel, "1", "+", "1", "=");

            return viewModel;
        }


        // === continuing from a result ===

        [Fact]
        public void ShowsThePlainResultAfterEquals()
        {
            Assert.Equal("2", AfterOnePlusOne().InputAndResultText);
        }

        [Fact]
        public void ContinuesFromTheResultWhenTheExponentKeyIsPressed()
        {
            CalculatorViewModel viewModel = AfterOnePlusOne();
            Press(viewModel, "cmd_exp");

            // the 2 stands with the power of ten behind it, not a bare 0
            Assert.Contains("2", viewModel.InputAndResultText);
            Assert.Contains("m-pow", viewModel.InputAndResultText);
        }

        [Theory]
        [InlineData("+")]
        [InlineData("-")]
        [InlineData("*")]
        [InlineData("/")]
        [InlineData("cmd_pow_2")]
        [InlineData("cmd_pow_n")]
        [InlineData("cmd_fact")]
        [InlineData("cmd_inv")]
        [InlineData("cmd_percent")]
        [InlineData("cmd_frac")]
        [InlineData("cmd_frac_mixed")]
        [InlineData("cmd_exp")]
        public void KeepsTheResultOnScreenForEveryKeyThatReadsAnOperand(string key)
        {
            CalculatorViewModel viewModel = AfterOnePlusOne();
            Press(viewModel, key);

            Assert.Contains("2", viewModel.InputAndResultText);
        }

        [Theory]
        [InlineData("7")]
        [InlineData("cmd_pi")]
        [InlineData("cmd_sin")]
        [InlineData("cmd_sqrt")]
        [InlineData("cmd_root_n")]
        [InlineData("cmd_log")]
        [InlineData("cmd_ln")]
        [InlineData("cmd_paren_open")]
        public void StartsOverForEveryKeyThatOpensSomethingNew(string key)
        {
            CalculatorViewModel viewModel = AfterOnePlusOne();
            Press(viewModel, key);

            Assert.DoesNotContain("2", viewModel.InputAndResultText);
        }

        [Fact]
        public void GoesBackToEditingTheOldFormulaOnAnArrowKey()
        {
            CalculatorViewModel viewModel = AfterOnePlusOne();
            Press(viewModel, "cmd_nav_left");

            // the formula is still 1+1, so the left arrow key shows it again in place of the result
            Assert.Contains("1", viewModel.InputAndResultText);
            Assert.Contains("+", viewModel.InputAndResultText);
        }

        [Fact]
        public void EditsTheOldFormulaOnBackspace()
        {
            CalculatorViewModel viewModel = AfterOnePlusOne();
            Press(viewModel, "back", "3", "=");

            Assert.Equal("4", viewModel.InputAndResultText);
        }

        [Fact]
        public void ClearsEverythingOnAllClear()
        {
            CalculatorViewModel viewModel = AfterOnePlusOne();
            Press(viewModel, "AC");

            Assert.Equal("", viewModel.CalculationText);
            Assert.Contains("0", viewModel.InputAndResultText);
        }

        [Fact]
        public void RepeatsTheSameResultOnASecondEquals()
        {
            CalculatorViewModel viewModel = AfterOnePlusOne();
            Press(viewModel, "=");

            Assert.Equal("2", viewModel.InputAndResultText);
        }


        // === modes leave the formula alone ===

        [Fact]
        public void SwapsTheKeyboardLayerWithoutTouchingTheInput()
        {
            var viewModel = new CalculatorViewModel();
            Press(viewModel, "1", "+", "1");

            string before = viewModel.InputAndResultText;

            Assert.True(viewModel.IsNormalLayer);
            Assert.False(viewModel.IsShiftLayer);

            Press(viewModel, "cmd_shift");
            Assert.False(viewModel.IsNormalLayer);
            Assert.True(viewModel.IsShiftLayer);
            Assert.Equal(before, viewModel.InputAndResultText);

            Press(viewModel, "cmd_shift");
            Assert.True(viewModel.IsNormalLayer);
            Assert.Equal(before, viewModel.InputAndResultText);
        }

        // the two latches of the trig panel pick one of its four grids;
        // exactly one is up at any time, or the panel would show nothing or two grids over each other
        [Fact]
        public void PicksOneTrigonometryGridForEveryCombinationOfTheTwoLatches()
        {
            var viewModel = new CalculatorViewModel();
            Press(viewModel, "1", "+", "1");

            string before = viewModel.InputAndResultText;

            AssertOneTrigGrid(viewModel, plain: true);

            Press(viewModel, "cmd_trig_inv");
            AssertOneTrigGrid(viewModel, inverse: true);
            Assert.True(viewModel.IsTrigInverseLatched);

            Press(viewModel, "cmd_trig_hyp");
            AssertOneTrigGrid(viewModel, inverseHyperbolic: true);

            Press(viewModel, "cmd_trig_inv");
            AssertOneTrigGrid(viewModel, hyperbolic: true);

            viewModel.ResetTrigLatches(); // the trig panel calls this when it closes, whether a key was pressed or not
            AssertOneTrigGrid(viewModel, plain: true);
            Assert.False(viewModel.IsTrigHyperbolicLatched);

            Assert.Equal(before, viewModel.InputAndResultText);
        }

        private static void AssertOneTrigGrid(CalculatorViewModel viewModel,
                                              bool plain = false,
                                              bool inverse = false,
                                              bool hyperbolic = false,
                                              bool inverseHyperbolic = false)
        {
            Assert.Equal(plain, viewModel.ShowTrigPlain);
            Assert.Equal(inverse, viewModel.ShowTrigInverse);
            Assert.Equal(hyperbolic, viewModel.ShowTrigHyperbolic);
            Assert.Equal(inverseHyperbolic, viewModel.ShowTrigInverseHyperbolic);
        }

        [Fact]
        public void LeavesAShownResultAloneWhenTheAngleUnitChanges()
        {
            CalculatorViewModel viewModel = AfterOnePlusOne();

            Press(viewModel, "cmd_angle_rad");
            Assert.Equal("RAD", viewModel.AngleModeLabel);
            Assert.Equal("2", viewModel.InputAndResultText);

            Press(viewModel, "cmd_angle_gra");
            Assert.Equal("GRA", viewModel.AngleModeLabel);

            Press(viewModel, "cmd_angle_deg");
            Assert.Equal("DEG", viewModel.AngleModeLabel);
            Assert.Equal("2", viewModel.InputAndResultText);
        }

        // the angle key shows the angle unit and switches to the next one:
        // DEG → RAD → GRA → DEG
        // (the only way a key reaches radians and gradians)
        [Fact]
        public void CyclesTheAngleUnitInOneDirectionAndComesBack()
        {
            CalculatorViewModel viewModel = AfterOnePlusOne();
            Assert.Equal("DEG", viewModel.AngleModeLabel);

            Press(viewModel, "cmd_angle_cycle");
            Assert.Equal("RAD", viewModel.AngleModeLabel);

            Press(viewModel, "cmd_angle_cycle");
            Assert.Equal("GRA", viewModel.AngleModeLabel);

            Press(viewModel, "cmd_angle_cycle");
            Assert.Equal("DEG", viewModel.AngleModeLabel);
            Assert.Equal("2", viewModel.InputAndResultText);
        }

        [Fact]
        public void AppliesTheAngleUnitToTheNextEvaluation()
        {
            var viewModel = DecimalFirst();

            Press(viewModel, "cmd_sin", "3", "0", "=");
            Assert.Equal("0.5", viewModel.InputAndResultText);

            Press(viewModel, "AC", "cmd_angle_gra", "cmd_sin", "1", "0", "0", "=");
            Assert.Equal("1", viewModel.InputAndResultText);
        }


        // === the zero an empty display shows ===

        // an empty formula is drawn as a 0, so a key that reads an operand finds a 0 typed in:
        // xⁿ, 2 → 0² = 0
        // n!    → 0! = 1
        [Theory]
        [InlineData("cmd_pow_n", "2", "0")]
        [InlineData("cmd_pow_2", "", "0")]
        [InlineData("cmd_frac", "2", "0")]
        [InlineData("cmd_exp", "5", "0")]
        [InlineData("cmd_fact", "", "1")]
        public void TakesTheZeroOnAnEmptyDisplayAsATypedOne(string key, string followUp, string expected)
        {
            var viewModel = new CalculatorViewModel();

            Press(viewModel, key);
            if (followUp.Length > 0) Press(viewModel, followUp);
            Press(viewModel, "=");

            Assert.Equal(expected, viewModel.InputAndResultText);
        }

        [Fact]
        public void TakesTheReciprocalOfTheZeroOnAnEmptyDisplay()
        {
            var viewModel = new CalculatorViewModel();
            Press(viewModel, "cmd_inv", "=");

            Assert.Contains("Math ERROR", viewModel.InputAndResultText);
        }

        // an empty slot inside a structure is drawn as a box, not as a 0, so the power opens on an empty base:
        // √, xⁿ, 2 → Syntax ERROR
        [Fact]
        public void LeavesAnEmptySlotAloneWhereNoZeroWasPromised()
        {
            var viewModel = new CalculatorViewModel();
            Press(viewModel, "cmd_sqrt", "cmd_pow_n", "2", "=");

            Assert.Contains("ERROR", viewModel.InputAndResultText);
        }


        // === the exponent key ===

        // the EXP key types ×10ⁿ, a multiplication like any other:
        // 1÷3 EXP 5 = (1÷3)×10⁵ = 33333.3333333
        [Fact]
        public void ReadsTheExponentKeyAsAnOrdinaryMultiplication()
        {
            var viewModel = DecimalFirst();
            Press(viewModel, "1", "/", "3", "cmd_exp", "5", "=");

            Assert.Equal("33333.3333333", viewModel.InputAndResultText);
        }

        [Fact]
        public void DissolvesTheExponentOnBackspace()
        {
            var viewModel = new CalculatorViewModel();
            Press(viewModel, "3", "cmd_exp", "5", "cmd_nav_left", "back", "=");

            Assert.Equal("315", viewModel.InputAndResultText);
        }


        // === the calculation line ===

        [Fact]
        public void PutsTheEvaluatedFormulaOnTheHistoryLine()
        {
            CalculatorViewModel viewModel = AfterOnePlusOne();

            Assert.Contains("1", viewModel.CalculationText);
            Assert.EndsWith("=", viewModel.CalculationText);
        }


        // === panel keys ===

        // the shown 5 is carried on as n, as a plus carries it:
        // 5 =, nCr 2 → 5C2 = 10
        // (a Casio writes Ans in front of the C)
        [Fact]
        public void ACombinationContinuesFromAShownResult()
        {
            var viewModel = new CalculatorViewModel();
            Press(viewModel, "5", "=", "cmd_ncr", "2", "=");

            Assert.Equal("10", viewModel.InputAndResultText);
        }

        [Fact]
        public void APrefixContinuesFromAShownResult()
        {
            var viewModel = new CalculatorViewModel();
            Press(viewModel, "5", "=", "cmd_prefix_kilo", "=");

            Assert.Equal("5000", viewModel.InputAndResultText);
        }

        [Fact]
        public void ATwoArgumentFunctionTakesItsSecondArgumentAfterRight()
        {
            var viewModel = new CalculatorViewModel();
            Press(viewModel, "cmd_gcd", "12", "cmd_nav_right", "18", "=");

            Assert.Equal("6", viewModel.InputAndResultText);
        }

        [Fact]
        public void NamesAnArgumentErrorTheWayACasioDoes()
        {
            var viewModel = new CalculatorViewModel();
            Press(viewModel, "cmd_ranint", "6", "cmd_nav_right", "1", "=");

            Assert.Equal("Argument ERROR", viewModel.InputErrorText);
        }

        [Fact]
        public void ShowsHowACombinationAfterADivisionWasRead()
        {
            var viewModel = new CalculatorViewModel();
            Press(viewModel, "12", "/", "2", "cmd_ncr", "2", "=");

            Assert.Equal("12", viewModel.InputAndResultText);
            Assert.Equal(8, viewModel.CalculationTokens.Count); // 1, 2, the division, and 2C2 in its brackets
        }

        // the calculation line shows the brackets a Casio writes into the formula on =:
        // 6÷2(1+2) → 6÷(2(1+2))
        // (the left arrow key goes back into the formula as typed, without them)
        [Fact]
        public void ShowsHowAnImplicitProductWasReadWithoutRewritingTheFormula()
        {
            var viewModel = new CalculatorViewModel();
            Press(viewModel, "6", "/", "2", "cmd_paren_open", "1", "+", "2", "cmd_paren_close", "=");

            Assert.Equal("1", viewModel.InputAndResultText);
            Assert.Equal(10, viewModel.CalculationTokens.Count);

            Press(viewModel, "cmd_nav_left");

            Assert.Equal(8, viewModel.InputTokens.Count);
        }


        // === S⇔D ===

        // a deliberate difference to the Casio: S⇔D during input evaluates first and then switches;
        // there it does nothing:
        // 7÷3, S⇔D → 7/3
        [Fact]
        public void EvaluatesFirstWhenPressedWhileAFormulaIsBeingTyped()
        {
            var viewModel = DecimalFirst();
            Press(viewModel, "7", "/", "3", "sd");

            Assert.Contains("frac{7}{3}", viewModel.InputAndResultText);
        }

        [Fact]
        public void SwitchesBothValuesOfAPairTogether()
        {
            var viewModel = DecimalFirst();
            Press(viewModel, "cmd_rec", "1", "cmd_nav_right", "60", "=");
            Assert.StartsWith("x=0.5, y=0.866025403784", viewModel.InputAndResultText);

            Press(viewModel, "sd");
            Assert.Equal("x=\\frac{1}{2}, y=\\frac{\\sqrt{3}}{2}", viewModel.InputAndResultText);
        }

        // a logarithm has no exact value and its decimal no fraction, so there is nothing to switch to:
        // ln(2), S⇔D → 0.69314718056
        [Fact]
        public void DoesNothingOnAResultWithNoFraction()
        {
            var viewModel = new CalculatorViewModel();
            Press(viewModel, "cmd_ln", "2", "=");

            string before = viewModel.InputAndResultText;
            Press(viewModel, "sd");

            Assert.Equal(before, viewModel.InputAndResultText);
        }

        // measured on the Casio: 1÷3 passes the recurring decimal on its way to the decimal:
        // 0.333333333333 → 1/3 → 0.3 with a bar → 0.333333333333
        [Fact]
        public void CyclesThroughTheRecurringDecimal()
        {
            var viewModel = DecimalFirst();
            Press(viewModel, "1", "/", "3", "=");

            string asDecimal = viewModel.InputAndResultText;

            Press(viewModel, "sd");
            Assert.Contains("frac{1}{3}", viewModel.InputAndResultText);

            Press(viewModel, "sd");
            Assert.Equal("0.\\overline{3}", viewModel.InputAndResultText);
            Assert.IsType<RecurringToken>(viewModel.InputTokens[2]);

            Press(viewModel, "sd");
            Assert.Equal(asDecimal, viewModel.InputAndResultText);
        }

        [Fact]
        public void CyclesStraightBackWhenTheDecimalEnds()
        {
            var viewModel = DecimalFirst();
            Press(viewModel, "5", "/", "4", "=");
            Assert.Equal("1.25", viewModel.InputAndResultText);

            Press(viewModel, "sd");
            Assert.Contains("frac{5}{4}", viewModel.InputAndResultText);

            Press(viewModel, "sd");
            Assert.Equal("1.25", viewModel.InputAndResultText);
        }

        [Fact]
        public void LeavesTheRecurringDecimalOutWhenTheSettingsSaySo()
        {
            var viewModel = new CalculatorViewModel(new CalculatorSettings { RecurringDecimals = false });
            Press(viewModel, "1", "/", "3", "=", "sd");

            Assert.Equal("0.333333333333", viewModel.InputAndResultText);
        }

        // measured on the Casio:
        // 7÷3, S⇔D again and again → 7/3, 2.3 with a bar, 2.33333333333
        // 7÷3, SHIFT S⇔D           → 2 1/3
        [Fact]
        public void SwapsBetweenImproperAndMixedOnTheShiftOfSToD()
        {
            var viewModel = new CalculatorViewModel();
            Press(viewModel, "7", "/", "3", "=");
            Assert.IsType<FractionToken>(viewModel.InputTokens[0]);

            Press(viewModel, "cmd_frac_swap");
            Assert.IsType<MixedFractionToken>(viewModel.InputTokens[0]);

            // the cycle keeps the fraction form that was swapped to
            Press(viewModel, "sd", "sd", "sd");
            Assert.IsType<MixedFractionToken>(viewModel.InputTokens[0]);

            Press(viewModel, "cmd_frac_swap");
            Assert.IsType<FractionToken>(viewModel.InputTokens[0]);

            // from the decimal the swap shows the fraction in the other form
            Press(viewModel, "sd", "sd", "cmd_frac_swap");
            Assert.IsType<MixedFractionToken>(viewModel.InputTokens[0]);
        }

        // SHIFT S⇔D changes neither of them:
        // - 1/4: a proper fraction, which has no mixed form
        // - 1.41421356237 from √2: a root, which has no fraction
        [Fact]
        public void LeavesAResultWithoutAMixedFormAloneOnTheShiftOfSToD()
        {
            var fraction = new CalculatorViewModel();
            Press(fraction, "1", "/", "4", "=", "cmd_frac_swap");
            Assert.Equal("\\frac{1}{4}", fraction.InputAndResultText);

            var root = new CalculatorViewModel();
            Press(root, "cmd_sqrt", "2", "=", "sd", "cmd_frac_swap");
            Assert.StartsWith("1.41421356237", root.InputAndResultText);
        }

        [Fact]
        public void StartsEveryResultBackAtTheDecimalForm()
        {
            var viewModel = DecimalFirst();
            Press(viewModel, "5", "/", "4", "=", "sd");
            Assert.Contains("frac", viewModel.InputAndResultText);

            Press(viewModel, "AC", "5", "/", "4", "=");
            Assert.Equal("1.25", viewModel.InputAndResultText);
        }

        [Fact]
        public void CarriesTheShownFractionIntoTheNextCalculation()
        {
            var viewModel = DecimalFirst();
            Press(viewModel, "5", "/", "4", "=", "sd");

            Press(viewModel, "+");
            Assert.Contains("frac", viewModel.InputAndResultText);

            Press(viewModel, "1", "=");
            Assert.Equal("2.25", viewModel.InputAndResultText);
        }

        // a deliberate difference to the Casio: the shown number becomes the whole part, as a typed one would;
        // there the key starts over with an empty template:
        // 5 =, mixed fraction, 1, 2 → 5 1/2
        [Fact]
        public void ContinuesAMixedFractionFromTheResult()
        {
            var viewModel = DecimalFirst();
            Press(viewModel, "5", "=", "cmd_frac_mixed", "1", "cmd_nav_right", "2", "=");

            Assert.Equal("5.5", viewModel.InputAndResultText);
        }

        // the 0 of an empty display is not taken as the whole part, since the empty template is typed from there:
        // mixed fraction, 1, 1, 2 → 1 1/2
        [Fact]
        public void OpensAnEmptyMixedFractionOnAnEmptyDisplay()
        {
            var viewModel = DecimalFirst();
            Press(viewModel, "cmd_frac_mixed", "1", "cmd_nav_right", "1", "cmd_nav_right", "2", "=");

            Assert.Equal("1.5", viewModel.InputAndResultText);
        }

        [Fact]
        public void CarriesAShownMixedNumberOnAsAMixedFraction()
        {
            var viewModel = DecimalFirst();
            Press(viewModel, "5", "/", "4", "=", "cmd_frac_swap", "+");

            Assert.IsType<MixedFractionToken>(viewModel.InputTokens[0]);

            Press(viewModel, "1", "=");
            Assert.Equal("2.25", viewModel.InputAndResultText);

            // the sign belongs to the whole mixed fraction, so the square takes it along:
            // (−1 1/4)² = 1.5625
            var negative = DecimalFirst();
            Press(negative, "-", "5", "/", "4", "=", "cmd_frac_swap", "cmd_pow_2", "=");
            Assert.Equal("1.5625", negative.InputAndResultText);
        }

        // the address is worked out against the drawn result, so the result is seeded as the same mixed fraction:
        // 1 1/4, a click behind the 1, then 0 → 10 1/4
        [Fact]
        public void PlacesAClickInsideAShownMixedNumber()
        {
            var viewModel = DecimalFirst();
            Press(viewModel, "5", "/", "4", "=", "cmd_frac_swap");

            viewModel.PlaceCursor("0.0@1");
            Press(viewModel, "0", "=");

            Assert.Equal("10.25", viewModel.InputAndResultText);
        }

        // the seeded digits carry the value behind them;
        // measured on the Casio: 1÷3, then ×3 → 1
        [Fact]
        public void CarriesTheFullValueBehindTheShownDigits()
        {
            var seeded = DecimalFirst();
            Press(seeded, "1", "/", "3", "=", "*", "3", "=");
            Assert.Equal("1", seeded.InputAndResultText);

            // until a digit is edited: the last 3 deleted and typed again is a number typed by hand:
            // 0.333333333333×3 = 0.999999999999
            var edited = DecimalFirst();
            Press(edited, "1", "/", "3", "=", "+", "back", "back", "3", "*", "3", "=");
            Assert.Equal("0.999999999999", edited.InputAndResultText);

            var carried = DecimalFirst();
            Press(carried, "1", "/", "3", "=", "AC", "cmd_ans", "*", "3", "=");
            Assert.Equal("1", carried.InputAndResultText);
        }


        // === division with remainder, Pol and Rec ===

        // measured on the Casio:
        // 17÷R5   → Q=3, R=2
        // then +1 → 4, carried on from the quotient
        [Fact]
        public void ShowsTheRemainderAndCarriesOnFromTheQuotient()
        {
            var viewModel = new CalculatorViewModel();
            Press(viewModel, "17", "cmd_div_r", "5", "=");
            Assert.Equal("Q=3, R=2", viewModel.InputAndResultText);

            Press(viewModel, "+", "1", "=");
            Assert.Equal("4", viewModel.InputAndResultText);
        }

        [Fact]
        public void ContinuesADivisionWithRemainderFromAResult()
        {
            var viewModel = new CalculatorViewModel();
            Press(viewModel, "17", "=", "cmd_div_r", "5", "=");

            Assert.Equal("Q=3, R=2", viewModel.InputAndResultText);
        }

        [Fact]
        public void ShowsPolarCoordinatesAndCarriesOnFromR()
        {
            var viewModel = new CalculatorViewModel();
            Press(viewModel, "cmd_pol", "3", "cmd_nav_right", "4", "=");
            Assert.Equal("r=5, θ=53.1301023542", viewModel.InputAndResultText);

            Press(viewModel, "+", "1", "=");
            Assert.Equal("6", viewModel.InputAndResultText);
        }


        // === FACT ===

        [Fact]
        public void ShowsThePrimeFactorsAndGoesBackOnASecondPress()
        {
            var viewModel = new CalculatorViewModel();
            Press(viewModel, "1440", "=", "cmd_prime");
            Assert.StartsWith("2^{5}", viewModel.InputAndResultText);

            Press(viewModel, "cmd_prime");
            Assert.Equal("1440", viewModel.InputAndResultText);
        }

        [Fact]
        public void CarriesThePrimeFactorsOnAsTheProductTheyAre()
        {
            var viewModel = new CalculatorViewModel();
            Press(viewModel, "1440", "=", "cmd_prime", "+");
            Assert.IsType<PowerToken>(viewModel.InputTokens[0]);

            Press(viewModel, "1", "=");
            Assert.Equal("1441", viewModel.InputAndResultText);
        }

        // a deliberate difference to the Casio: FACT during input evaluates first, there it does nothing:
        // 1440, FACT → 2⁵×3²×5
        [Fact]
        public void EvaluatesFirstWhenFactIsPressedDuringInput()
        {
            var viewModel = new CalculatorViewModel();
            Press(viewModel, "1440", "cmd_prime");

            Assert.StartsWith("2^{5}", viewModel.InputAndResultText);
        }

        [Fact]
        public void AnswersAResultWithoutPrimeFactorsWithAMathError()
        {
            var viewModel = new CalculatorViewModel();
            Press(viewModel, "3", "/", "2", "=", "cmd_prime");
            Assert.Equal("Math ERROR", viewModel.InputErrorText);

            // the formula is still there to be corrected
            Press(viewModel, "cmd_nav_left");
            Assert.Equal(3, viewModel.InputTokens.Count);
        }

        [Fact]
        public void LeavesTheFactorsForTheDecimalOnSToD()
        {
            var viewModel = new CalculatorViewModel();
            Press(viewModel, "1440", "=", "cmd_prime", "sd");

            Assert.Equal("1440", viewModel.InputAndResultText);
        }


        // === clicking into the display ===

        // the 0 of an empty formula is drawn, not typed, so a click beside it moves nothing:
        // a click before the 0, then 5 → 5
        // (the = is there because the input line is LaTeX, not the digits)
        [Fact]
        public void AClickBesideTheZeroOnAnEmptyDisplayIsNotAPlace()
        {
            CalculatorViewModel viewModel = new CalculatorViewModel();

            Assert.False(viewModel.CanPlaceCursor);

            viewModel.PlaceCursor("@0");
            Press(viewModel, "5", "=");

            Assert.Equal("5", viewModel.InputAndResultText);
        }

        // a click on a shown result carries it on like an operator and puts the caret where it was aimed
        // (the result is seeded first, so the address means what it looked like)
        [Fact]
        public void AClickOnAShownResultCarriesItAndTakesTheCursorWithIt()
        {
            CalculatorViewModel viewModel = AfterOnePlusOne();

            viewModel.PlaceCursor("@0"); // in front of the shown 2
            Press(viewModel, "3", "=");

            Assert.Equal("32", viewModel.InputAndResultText);
        }

        [Fact]
        public void AClickBehindAShownResultCarriesItAndWritesOnTheEnd()
        {
            CalculatorViewModel viewModel = AfterOnePlusOne();

            viewModel.PlaceCursor("@1"); // behind the shown 2
            Press(viewModel, "3", "=");

            Assert.Equal("23", viewModel.InputAndResultText);
        }


        // === the calculator setup ===

        // measured on the Casio:
        // 1÷4      → 1/4
        // then S⇔D → 0.25
        [Fact]
        public void OpensAResultAsItsFractionWhenExactComesFirst()
        {
            var viewModel = new CalculatorViewModel();
            Press(viewModel, "1", "/", "4", "=");
            Assert.Contains("frac{1}{4}", viewModel.InputAndResultText);

            Press(viewModel, "sd");
            Assert.Equal("0.25", viewModel.InputAndResultText);

            Press(viewModel, "sd");
            Assert.Contains("frac{1}{4}", viewModel.InputAndResultText);

            // a root opens in its exact form as well, a logarithm has none and opens as the decimal:
            // √2    → √2
            // ln(2) → 0.69314718056
            Press(viewModel, "AC", "cmd_sqrt", "2", "=");
            Assert.Equal("\\sqrt{2}", viewModel.InputAndResultText);

            Press(viewModel, "AC", "cmd_ln", "2", "=");
            Assert.StartsWith("0.69314718056", viewModel.InputAndResultText);
        }

        [Fact]
        public void OpensTheMixedFormFirstWhenTheSettingsSaySo()
        {
            var viewModel = new CalculatorViewModel(new CalculatorSettings { MixedFirst = true });
            Press(viewModel, "5", "/", "4", "=");
            Assert.IsType<MixedFractionToken>(viewModel.InputTokens[0]);

            Press(viewModel, "cmd_frac_swap");
            Assert.IsType<FractionToken>(viewModel.InputTokens[0]);

            // a proper fraction has no mixed form and opens as it is: 1÷4 → 1/4
            Press(viewModel, "AC", "1", "/", "4", "=");
            Assert.IsType<FractionToken>(viewModel.InputTokens[0]);
        }

        [Fact]
        public void WritesTheDecimalInTheNumberFormatAndCarriesTheFullValueOn()
        {
            var settings = new CalculatorSettings { ExactFirst = false, NumberFormat = new NumberFormat(NumberNotation.Fix, 2) };
            var viewModel = new CalculatorViewModel(settings);

            Press(viewModel, "1", "/", "3", "=");
            Assert.Equal("0.33", viewModel.InputAndResultText);

            Press(viewModel, "*", "3", "=");
            Assert.Equal("1.00", viewModel.InputAndResultText);

            // a power of ten is carried on as it is written, with the full value behind its digits:
            // 3.33×10⁻¹, then ×3 → 1.00×10⁰, not 9.99×10⁻¹
            settings.NumberFormat = new NumberFormat(NumberNotation.Sci, 3);
            Press(viewModel, "AC", "1", "/", "3", "=");
            Assert.StartsWith("3.33", viewModel.InputAndResultText);

            Press(viewModel, "*", "3", "=");
            Assert.StartsWith("1.00", viewModel.InputAndResultText);
        }

        // measured on the Casio in Fix 2:
        // Rnd(1÷3)   → 33/100
        // Rnd(1÷3)×3 → 99/100
        [Fact]
        public void RoundsToTheNumberFormatWithRnd()
        {
            var viewModel = new CalculatorViewModel(new CalculatorSettings { NumberFormat = new NumberFormat(NumberNotation.Fix, 2) });

            Press(viewModel, "cmd_rnd", "1", "/", "3", "=");
            Assert.Contains("frac{33}{100}", viewModel.InputAndResultText);

            Press(viewModel, "*", "3", "=");
            Assert.Contains("frac{99}{100}", viewModel.InputAndResultText);
        }

        [Fact]
        public void KeepsTheAngleUnitForTheNextViewModel()
        {
            var settings = new CalculatorSettings();
            Press(new CalculatorViewModel(settings), "cmd_angle_cycle");

            Assert.Equal("RAD", new CalculatorViewModel(settings).AngleModeLabel);
        }

        [Fact]
        public void LabelsTheDecimalKeyWithTheMarkTheDisplayDraws()
        {
            Assert.Equal(",", new CalculatorViewModel(new CalculatorSettings { DecimalMark = DecimalMark.Comma }).DecimalMarkLabel);
            Assert.Equal(".", new CalculatorViewModel(new CalculatorSettings { DecimalMark = DecimalMark.Dot }).DecimalMarkLabel);
        }

        // the settings page writes the settings directly, and the view model of a cached page lives on behind it
        [Fact]
        public void RefreshingTheLabelsAnnouncesWhatTheSettingsPageChanged()
        {
            var settings = new CalculatorSettings { DecimalMark = DecimalMark.Dot };
            var viewModel = new CalculatorViewModel(settings);
            var raised = new List<string>();
            viewModel.PropertyChanged += (_, e) => raised.Add(e.PropertyName);

            settings.AngleMode = AngleMode.Radians;
            settings.DecimalMark = DecimalMark.Comma;
            viewModel.RefreshSettingLabels();

            Assert.Contains(nameof(CalculatorViewModel.AngleModeLabel), raised);
            Assert.Contains(nameof(CalculatorViewModel.DecimalMarkLabel), raised);
            Assert.Equal("RAD", viewModel.AngleModeLabel);
            Assert.Equal(",", viewModel.DecimalMarkLabel);
        }


        // === ENG ===

        // measured on the Casio:
        // 1234, ENG                 → 1.234×10³
        // 1234, ENG, ENG            → 1234×10⁰
        // 1234, ENG, ENG, SHIFT ENG → 1.234×10³
        [Fact]
        public void StepsThroughTheEngineeringForms()
        {
            var viewModel = new CalculatorViewModel();

            Press(viewModel, "1234", "=", "cmd_eng");
            Assert.StartsWith("1.234", viewModel.InputAndResultText);
            Assert.EndsWith("10^{3}", viewModel.InputAndResultText);

            Press(viewModel, "cmd_eng");
            Assert.StartsWith("1234", viewModel.InputAndResultText);
            Assert.EndsWith("10^{0}", viewModel.InputAndResultText);

            Press(viewModel, "cmd_eng_back");
            Assert.StartsWith("1.234", viewModel.InputAndResultText);

            // SHIFT ENG pressed first goes one power up: 123 → 0.123×10³
            Press(viewModel, "AC", "123", "=", "cmd_eng_back");
            Assert.StartsWith("0.123", viewModel.InputAndResultText);
            Assert.EndsWith("10^{3}", viewModel.InputAndResultText);

            Press(viewModel, "sd");
            Assert.Equal("123", viewModel.InputAndResultText);
        }

        [Fact]
        public void WritesTheEngineeringFormWithAPrefixAndCarriesItOn()
        {
            var viewModel = new CalculatorViewModel(new CalculatorSettings { UsePrefixes = true });

            Press(viewModel, "1234", "=", "cmd_eng");
            Assert.Equal("1.234\\mathrm{k}", viewModel.InputAndResultText);

            Press(viewModel, "+");
            Assert.IsType<PostfixToken>(viewModel.InputTokens[5]);

            Press(viewModel, "1", "=");
            Assert.Equal("1235", viewModel.InputAndResultText);
        }


        // === sexagesimal ===

        private const string TwoThirty = "2{}^{\\circ}30{}'0{}''";

        private static string ResultOf(params string[] keys)
        {
            var viewModel = new CalculatorViewModel();
            Press(viewModel, keys);
            Press(viewModel, "=");

            return viewModel.InputAndResultText;
        }

        // measured on the Casio:
        // 2°30′       → 2°30′0″
        // 2.2583, °′″ → 2°15′29.88″
        [Fact]
        public void ShowsAnAngleInDegreesMinutesAndSeconds()
        {
            Assert.Equal(TwoThirty, ResultOf("2", "cmd_dms", "30", "cmd_dms"));

            var viewModel = new CalculatorViewModel();
            Press(viewModel, "2.2583", "=", "cmd_dms");
            Assert.Equal("2{}^{\\circ}15{}'29.88{}''", viewModel.InputAndResultText);
        }

        // an angle stays one where it does on the Casio (measured):
        // 1°30′+1°30′ → 3°0′0″
        // 2°30′×2     → 5°0′0″
        // −2°30′      → −2°30′0″
        // 2°30′×2°30′ → 25/4, not an angle
        [Fact]
        public void KeepsAnAngleWhereTheCasioDoes()
        {
            Assert.Equal("3{}^{\\circ}0{}'0{}''", ResultOf("1", "cmd_dms", "30", "cmd_dms", "+", "1", "cmd_dms", "30", "cmd_dms"));
            Assert.Equal("5{}^{\\circ}0{}'0{}''", ResultOf("2", "cmd_dms", "30", "cmd_dms", "*", "2"));
            Assert.Equal("-" + TwoThirty, ResultOf("-", "2", "cmd_dms", "30", "cmd_dms"));
            Assert.Equal("\\frac{25}{4}", ResultOf("2", "cmd_dms", "30", "cmd_dms", "*", "2", "cmd_dms", "30", "cmd_dms"));
        }

        // the three keys on a shown angle:
        // - °′″: switches between the angle and the decimal
        // - deg and S⇔D: go to the decimal
        [Fact]
        public void SwitchesBetweenTheAngleAndTheDecimal()
        {
            var viewModel = new CalculatorViewModel();
            Press(viewModel, "2", "cmd_dms", "30", "cmd_dms", "=", "cmd_dms");
            Assert.Equal("2.5", viewModel.InputAndResultText);

            Press(viewModel, "cmd_dms");
            Assert.Equal(TwoThirty, viewModel.InputAndResultText);

            Press(viewModel, "cmd_degrees");
            Assert.Equal("2.5", viewModel.InputAndResultText);

            Press(viewModel, "cmd_dms", "sd");
            Assert.Equal("2.5", viewModel.InputAndResultText);
        }

        // during input the °′″ key types a marker, and the deg key evaluates first
        // (on an empty display the marker stands behind the 0, so minutes alone can be typed: 0°39′)
        [Fact]
        public void TypesAMarkerDuringInputAndEvaluatesOnDeg()
        {
            var viewModel = new CalculatorViewModel();
            Press(viewModel, "2", "cmd_dms", "30", "cmd_dms", "cmd_degrees");
            Assert.Equal("2.5", viewModel.InputAndResultText);

            Assert.Equal("0{}^{\\circ}39{}'0{}''", ResultOf("cmd_dms", "39", "cmd_dms"));
        }

        // the angle carries on as real markers, with the full value behind the rounded seconds:
        // 1÷7 → 0°8′34.29″, then ×7 → 1°0′0″
        [Fact]
        public void CarriesAnAngleOnAtItsFullValue()
        {
            var viewModel = new CalculatorViewModel();
            Press(viewModel, "1", "/", "7", "=", "cmd_dms");
            Assert.Equal("0{}^{\\circ}8{}'34.29{}''", viewModel.InputAndResultText);

            Press(viewModel, "*");
            Assert.IsType<PostfixToken>(viewModel.InputTokens[1]);

            Press(viewModel, "7", "=");
            Assert.Equal("1{}^{\\circ}0{}'0{}''", viewModel.InputAndResultText);
        }

        // a negative angle goes in brackets for a key that takes the operand on its left, as any negative result:
        // −2°30′, then x² → (−2°30′)² = 25/4
        [Fact]
        public void SquaresANegativeAngleAsAWhole()
        {
            var viewModel = new CalculatorViewModel();
            Press(viewModel, "-", "2", "cmd_dms", "30", "cmd_dms", "=", "cmd_pow_2", "=");

            Assert.Equal("\\frac{25}{4}", viewModel.InputAndResultText);
        }

        // the angle is seeded as the tokens it is drawn as, so a click lands where it was aimed:
        // @3 → 2°3|0′0″
        [Fact]
        public void PlacesTheCaretInAShownAngle()
        {
            var viewModel = new CalculatorViewModel();
            Press(viewModel, "2", "cmd_dms", "30", "cmd_dms", "=");
            viewModel.PlaceCursor("@3");

            Assert.Equal(7, viewModel.InputTokens.Count);
            Assert.Equal(3, viewModel.CaretIndex);
        }

        // a pair shows its first value as the angle, a value past the largest angle stays as it is:
        // Pol(1,1)  → 1°24′51.17″, from r=√2
        // 100000000 → 100000000
        [Fact]
        public void ShowsAPairByItsFirstValueAndLeavesAValueTooLargeAlone()
        {
            var pair = new CalculatorViewModel();
            Press(pair, "cmd_pol", "1", "cmd_nav_right", "1", "=", "cmd_dms");
            Assert.Equal("1{}^{\\circ}24{}'51.17{}''", pair.InputAndResultText);

            var tooLarge = new CalculatorViewModel();
            Press(tooLarge, "1", "cmd_exp", "8", "=", "cmd_dms");
            Assert.Equal("100000000", tooLarge.InputAndResultText);
        }


        // === calculus ===

        // measured on the Casio: Σ of 1÷x from 1 to 3 → 11/6, an exact value
        [Fact]
        public void ShowsASumAsTheFractionItIs()
        {
            Assert.Equal("\\frac{11}{6}", ResultOf("cmd_sum", "1", "cmd_nav_right", "3", "cmd_nav_right", "1", "/", "cmd_x"));
            Assert.Equal("120", ResultOf("cmd_product", "1", "cmd_nav_right", "5", "cmd_nav_right", "cmd_x"));
        }

        // the integral and the derivative are plain doubles, so their fraction comes from the numeric search:
        // ∫ of x² from 0 to 1 → 1/3
        [Fact]
        public void ShowsAnIntegralAndADerivativeTheWayItShowsAnyOtherDouble()
        {
            Assert.Contains("frac{1}{3}", ResultOf("cmd_integral", "0", "cmd_nav_right", "1", "cmd_nav_right", "cmd_x", "cmd_pow_2"));
            Assert.Equal("6", ResultOf("cmd_derivative", "cmd_x", "cmd_pow_2", "cmd_nav_right", "3"));
        }

        [Fact]
        public void NamesATimeOutTheWayACasioDoes()
        {
            var viewModel = new CalculatorViewModel();
            Press(viewModel, "cmd_sum", "1", "cmd_nav_right", "100001", "cmd_nav_right", "cmd_x", "=");

            Assert.Equal("Time Out", viewModel.InputErrorText);
        }

        [Fact]
        public void ReadsXAsZeroOutsideTheCalculusStructures()
        {
            Assert.Equal("1", ResultOf("cmd_x", "+", "1"));
        }

        // no calculus key reads an operand, so on a shown result it starts over
        [Fact]
        public void StartsOverWhenACalculusKeyIsPressedOnAResult()
        {
            var viewModel = new CalculatorViewModel();
            Press(viewModel, "1", "+", "1", "=", "cmd_sum");

            Assert.IsType<LargeOperatorToken>(Assert.Single(viewModel.InputTokens));
        }


        // === a result taken as the operand of the next key ===

        // a shown result is squared as a whole, as a Casio squares Ans:
        // −5 =, then x² → (−5)² = 25
        // −5² typed     = −25
        [Fact]
        public void SquaresANegativeResultAsAWhole()
        {
            var viewModel = new CalculatorViewModel();
            Press(viewModel, "-", "5", "=", "cmd_pow_2", "=");

            Assert.Equal("25", viewModel.InputAndResultText);
        }

        [Fact]
        public void SquaresThePrimeFactorsAsAWhole()
        {
            var viewModel = new CalculatorViewModel();
            Press(viewModel, "1440", "=", "cmd_prime", "cmd_pow_2", "=");

            Assert.Equal("2073600", viewModel.InputAndResultText);
        }

        [Fact]
        public void SquaresAPowerOfTenAsAWhole()
        {
            var viewModel = new CalculatorViewModel();
            Press(viewModel, "3", "cmd_exp", "20", "=", "cmd_pow_2", "=");

            Assert.StartsWith("9", viewModel.InputAndResultText);
            Assert.EndsWith("10^{40}", viewModel.InputAndResultText);
        }

        // no brackets where they change nothing:
        // 5, then x² → 5²
        // −5, then + → −5+
        [Fact]
        public void LeavesTheBracketsOutWhereTheyChangeNothing()
        {
            var positive = new CalculatorViewModel();
            Press(positive, "5", "=", "cmd_pow_2");
            Assert.IsType<PowerToken>(Assert.Single(positive.InputTokens));

            var negative = new CalculatorViewModel();
            Press(negative, "-", "5", "=", "+");
            Assert.Equal(TokenType.Operator, negative.InputTokens[0].Type);
        }
    }
}
