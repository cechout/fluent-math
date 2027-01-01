using System;
using System.Linq;
using FluentMath.Engines;
using FluentMath.Models;
using Xunit;

namespace FluentMath.Tests
{
    // the input engine:
    // - what a key types into the formula and where it leaves the caret
    // - where the arrow keys and a click put the caret
    // - what the delete key takes away
    // (most tests evaluate the formula, since its value shows where a key landed)
    public class MathInputManagerTests
    {
        private static double Value(MathInputManager manager)
        {
            EvaluationResult result = new MathEvaluator().Evaluate(manager.RootTokens);

            Assert.True(result.IsSuccess, "expected a value but got " + result.Error);
            return result.Value;
        }

        private static EvaluationError ErrorOf(MathInputManager manager)
        {
            EvaluationResult result = new MathEvaluator().Evaluate(manager.RootTokens);

            Assert.False(result.IsSuccess, "expected a failure but got " + result.Value);
            return result.Error;
        }


        // === plain input ===

        [Fact]
        public void KeepsOneTokenPerDigit()
        {
            Assert.Equal(3, Keys.Press("125").RootTokens.Count);
        }

        // every key goes in as typed, and the formula is judged once, on =:
        // 1.2.3 → Syntax ERROR, and only on =

        [Fact]
        public void TakesASecondDecimalPointInTheSameNumber()
        {
            Assert.Equal(4, Keys.Press("1.2.").RootTokens.Count);
            Assert.Equal(EvaluationError.Syntax, ErrorOf(Keys.Press("1.2.3")));
        }

        [Fact]
        public void TakesAnOperatorWithNothingOnItsLeft()
        {
            Assert.Single(Keys.Press("+").RootTokens);
            Assert.Single(Keys.Press("*").RootTokens);
            Assert.Equal(EvaluationError.Syntax, ErrorOf(Keys.Press("*", "5")));

            Assert.Equal(-5, Value(Keys.Press("-", "5"))); // a leading minus still reads as a sign
        }

        [Fact]
        public void TakesAsManyOperatorsInARowAsAreTyped()
        {
            // both operators stay, so a mistyped + can be seen
            Assert.Equal(4, Keys.Press("6", "+", "*", "3").RootTokens.Count);
            Assert.Equal(EvaluationError.Syntax, ErrorOf(Keys.Press("6", "+", "*", "3")));

            // a run of signs evaluates: −−5 = 5
            Assert.Equal(5, Value(Keys.Press("-", "-", "5")));
        }

        [Fact]
        public void TakesAPostfixKeyWithNoOperand()
        {
            Assert.Single(Keys.Press("!").RootTokens);
            Assert.Equal(EvaluationError.Syntax, ErrorOf(Keys.Press("!")));
        }

        [Fact]
        public void TakesTheExponentKeyAnywhere()
        {
            Assert.Equal(2, Keys.Press("exp").RootTokens.Count); // × and the power; the 1 and the 0 stand in its base
            Assert.Equal(3, Keys.Press("pi", "exp").RootTokens.Count);
            Assert.Equal(Math.PI * 1000, Value(Keys.Press("pi", "exp", "3")), 9);
        }


        // === backspace ===

        [Fact]
        public void DissolvesAStructureWithOnlyOneSlotInUse()
        {
            MathInputManager manager = Keys.Press("5", "pow", "7", "back", "back");

            Assert.Single(manager.RootTokens);
            Assert.Equal(5, Value(manager));
        }

        [Fact]
        public void PutsTheTimesTenBackWhenAScientificTokenDissolves()
        {
            // the power dissolves and its ten stays:
            // 3×10⁵ → 3×105, not 35
            MathInputManager manager = Keys.Press("3", "exp", "5", "left", "back");

            Assert.Equal(3.0 * 105.0, Value(manager));

            // the caret stays where the two slots met, between the 10 and the 5:
            // 9 → 3×1095
            manager.AddNumber("9");
            Assert.Equal(3.0 * 1095.0, Value(manager));
        }

        // the delete key in 3×10⁵, from every caret position of the power, | the caret:
        // 1. behind the 5:     3×(10)^(5|) → 3×10 with an empty exponent, a Syntax ERROR
        // 2. before the 5:     3×(10)^(|5) → 3×105
        // 3. behind the 10:    3×(10|)^(5) → 3×1⁵
        // 4. inside the 10:    3×(1|0)^(5) → 3×0⁵
        // 5. before the 10:    3×(|10)^(5) → 3×105
        // 6. behind the power: 3×(10)^(5)| → 3×, a Syntax ERROR
        [Fact]
        public void BackspacesOutOfATimesTenPowerFromEveryCaretPosition()
        {
            // 1. behind the 5
            MathInputManager insideAtEnd = Keys.Press("3", "exp", "5", "back");
            Assert.Equal(EvaluationError.Syntax, ErrorOf(insideAtEnd));

            // 2. before the 5
            Assert.Equal(315, Value(Keys.Press("3", "exp", "5", "left", "back")));

            // 3. behind the 10
            Assert.Equal(3, Value(Keys.Press("3", "exp", "5", "left", "left", "back")));

            // 4. inside the 10
            Assert.Equal(0, Value(Keys.Press("3", "exp", "5", "left", "left", "left", "back")));

            // 5. before the 10
            Assert.Equal(315, Value(Keys.Press("3", "exp", "5", "left", "left", "left", "left", "back")));

            // 6. behind the power
            Assert.Equal(EvaluationError.Syntax, ErrorOf(Keys.Press("3", "exp", "5", "right", "back")));
        }

        // the EXP key types four tokens, and one press takes back only the power:
        // 3 EXP, delete → 3×10
        [Fact]
        public void LeavesTheTimesTenBehindWhenAnUntouchedExponentIsDeleted()
        {
            MathInputManager manager = Keys.Press("3", "exp", "back");

            Assert.Equal(4, manager.RootTokens.Count);
            Assert.Equal(30, Value(manager));
        }

        // measured on the Casio: 2sin(30) with the sin deleted → 230
        // (the 2 and the 30 end up side by side)
        [Fact]
        public void RunsTwoNumbersTogetherWhenAFunctionDissolves()
        {
            MathInputManager manager = Keys.Press("2", "fn:sin", "30", "left", "left", "back");

            Assert.Equal(230, Value(manager));
        }

        [Fact]
        public void LeavesTheCaretWhereTheDissolvedSlotBegan()
        {
            // out of an argument: in front of the 30, where the argument began:
            // 2sin(|30) → 2|30
            MathInputManager function = Keys.Press("2", "fn:sin", "30", "left", "left", "back");
            function.AddNumber("9");
            Assert.Equal(2930, Value(function));

            // out of an exponent: behind the base, which stood in front of the caret before:
            // 5^| → 5|
            MathInputManager power = Keys.Press("5", "pow", "7", "back", "back");
            power.AddNumber("9");
            Assert.Equal(59, Value(power));
        }

        [Fact]
        public void DeletesAPlainTokenFromTheRight()
        {
            Assert.Equal(12, Value(Keys.Press("123", "back")));
        }

        [Fact]
        public void DoesNothingAtTheStartOfTheRootScope()
        {
            Assert.Empty(Keys.Press("back", "back").RootTokens);
        }


        // === navigation ===

        // four times left leaves the fraction, and right steps into the numerator, not over the fraction:
        // |1/2, then 9 → 91/2
        [Fact]
        public void StepsIntoAStructureFromTheLeft()
        {
            MathInputManager manager = Keys.Press("1", "frac", "2", "left", "left", "left", "left", "right", "9");

            Assert.Equal(91.0 / 2.0, Value(manager));
        }

        [Fact]
        public void CrossesTheTwoSlotsThatSitAboveEachOther()
        {
            MathInputManager manager = Keys.Press("frac", "3", "down", "4");

            Assert.Equal(0.75, Value(manager));
        }

        // left out of the radicand lands in the empty index: √8 → ³√8
        [Fact]
        public void ReachesTheIndexOfAPlainSquareRoot()
        {
            MathInputManager manager = Keys.Press("sqrt", "8", "left", "left", "3");

            Assert.Equal(2, Value(manager), 10);
        }

        // the two arguments of a function sit side by side:
        // - right out of the first: into the second
        // - right out of the second: behind the whole function
        [Fact]
        public void WalksFromOneArgumentIntoTheNext()
        {
            MathInputManager manager = Keys.Press("fn:gcd", "12", "right", "18", "right", "+", "1");
            FunctionToken gcd = (FunctionToken)manager.RootTokens[0];

            Assert.Equal(2, gcd.Arguments[0].Count);
            Assert.Equal(2, gcd.Arguments[1].Count);
            Assert.Equal(7, Value(manager));
        }

        [Fact]
        public void WalksBackFromTheSecondArgumentIntoTheEndOfTheFirst()
        {
            MathInputManager manager = Keys.Press("fn:gcd", "12", "right", "left", "3");
            FunctionToken gcd = (FunctionToken)manager.RootTokens[0];

            Assert.Same(gcd.Arguments[0], manager.ActiveTokens);
            Assert.Equal(3, gcd.Arguments[0].Count);
            Assert.Empty(gcd.Arguments[1]);
        }

        // both arguments stay where the function stood, the caret where the second one began:
        // GCD(12,|18) → 12|18
        [Fact]
        public void DissolvesATwoArgumentFunctionFromItsSecondArgument()
        {
            MathInputManager manager = Keys.Press("fn:gcd", "12", "right", "18", "left", "left", "back");

            Assert.Equal(1218, Value(manager));
            Assert.Same(manager.RootTokens, manager.ActiveTokens);
            Assert.Equal(2, manager.ActiveCursorIndex);
        }


        // === click addresses ===

        [Fact]
        public void WritesAnAddressOntoEveryTokenWhenAsked()
        {
            string latex = Keys.Press("1", "frac", "2").GetLatexString(withCursor: true, withAddresses: true);

            Assert.Contains("p=", latex);
            Assert.DoesNotContain("p=", Keys.Press("1", "frac", "2").GetLatexString(withCursor: false));
        }

        [Fact]
        public void PlacesTheCursorFromAnAddress()
        {
            MathInputManager manager = Keys.Press("1", "frac", "2");

            Assert.True(manager.SetCursorPosition("0.0@0")); // token 0, slot 0 (the numerator), place 0
            manager.AddNumber("9");

            Assert.Equal(91.0 / 2.0, Value(manager));
        }

        [Fact]
        public void LeavesTheCursorAloneOnAnUnusableAddress()
        {
            MathInputManager manager = Keys.Press("1", "frac", "2");

            Assert.False(manager.SetCursorPosition("nonsense"));
            Assert.False(manager.SetCursorPosition("5.0@0")); // no token 5
            Assert.False(manager.SetCursorPosition("0.7@0")); // a fraction has no slot 7
            Assert.False(manager.SetCursorPosition(""));

            manager.AddNumber("9");
            Assert.Equal(1.0 / 29.0, Value(manager));
        }


        // === backspace out of the remaining slots ===

        [Fact]
        public void DissolvesTheStructureFromEitherSlot()
        {
            // out of the denominator: the two parts stand side by side, the caret where the denominator began:
            // 1/|2 → 1|2
            MathInputManager denominator = Keys.Press("1", "frac", "2", "left", "back");
            Assert.Equal(12, Value(denominator));
            denominator.AddNumber("9");
            Assert.Equal(192, Value(denominator));

            // out of the numerator: the caret stays in front of both:
            // |1/2 → |12
            MathInputManager numerator = Keys.Press("1", "frac", "2", "left", "left", "left", "back");
            Assert.Equal(12, Value(numerator));
            numerator.AddNumber("9");
            Assert.Equal(912, Value(numerator));

            // out of an exponent: the base stays in front of the caret:
            // 3^|5 → 3|5
            MathInputManager power = Keys.Press("3", "pow", "5", "left", "back");
            Assert.Equal(35, Value(power));
        }

        [Fact]
        public void DissolvesARootAndALogarithmTheSameWay()
        {
            Assert.Equal(38, Value(Keys.Press("sqrt", "8", "up", "3", "down", "back")));
            Assert.Equal(28, Value(Keys.Press("logb", "2", "right", "8", "left", "back")));
        }


        // === operand capture ===

        [Fact]
        public void TakesAPostfixAlongIntoTheNumerator()
        {
            Assert.Equal(60, Value(Keys.Press("5", "!", "frac", "2")));
        }

        [Fact]
        public void TakesAScientificExponentAlongIntoTheNumerator()
        {
            Assert.Equal(150000, Value(Keys.Press("3", "exp", "5", "right", "frac", "2")));
        }

        [Fact]
        public void TakesAWholeNestedStructureAsThePowerBase()
        {
            Assert.Equal(0.25, Value(Keys.Press("1", "frac", "2", "right", "pow", "2")), 12);
        }


        // === navigation across the slots that sit above each other ===

        [Fact]
        public void CrossesUpIntoARootIndex()
        {
            Assert.Equal(2, Value(Keys.Press("sqrt", "8", "up", "3")), 10);
        }

        [Fact]
        public void CrossesDownIntoALogarithmBase()
        {
            Assert.Equal(3, Value(Keys.Press("log", "8", "down", "2")), 10);
        }

        // down from the exponent lands at the start of the base, so the 3 goes in front of the 5:
        // 5² → 35² = 1225
        [Fact]
        public void CrossesDownIntoAPowerBase()
        {
            Assert.Equal(1225, Value(Keys.Press("5", "pow", "2", "down", "3")));
        }

        // - up: nothing, since the exponent is the upper slot
        // - down: the start of the 10 under the exponent, so the 9 makes it 910
        [Fact]
        public void WalksBetweenTheTenAndItsExponentWithUpAndDown()
        {
            MathInputManager manager = Keys.Press("3", "exp", "5", "up", "down", "9");

            Assert.Equal(3 * Math.Pow(910, 5), Value(manager), 0);
        }


        // === click addresses in the slots ===

        [Fact]
        public void PlacesTheCursorInEverySlotOfAStructure()
        {
            MathInputManager fraction = Keys.Press("1", "frac", "2");
            Assert.True(fraction.SetCursorPosition("0.1@0"));
            fraction.AddNumber("9");
            Assert.Equal(1.0 / 92.0, Value(fraction), 12);

            MathInputManager root = Keys.Press("sqrt", "8");
            Assert.True(root.SetCursorPosition("0.0@0"));
            root.AddNumber("3");
            Assert.Equal(2, Value(root), 10);

            // three tokens: the 3, the ×, and the power with the 10 in its base
            // (2.1@0: token 2, slot 1 (the exponent), place 0)
            MathInputManager scientific = Keys.Press("3", "exp", "5");
            Assert.True(scientific.SetCursorPosition("2.1@0"));
            scientific.AddNumber("1");
            Assert.Equal(3e15, Value(scientific));

            MathInputManager gcd = Keys.Press("fn:gcd", "4", "right", "6");
            Assert.True(gcd.SetCursorPosition("0.1@0"));
            gcd.AddNumber("1");
            Assert.Equal(4, Value(gcd));
        }

        [Fact]
        public void RefusesAnAddressThatTheTreeNoLongerHas()
        {
            MathInputManager manager = Keys.Press("1", "frac", "2");
            manager.Clear();

            Assert.False(manager.SetCursorPosition("0.0@0")); // an address read off a formula that is gone moves nothing
        }


        // === guards ===

        // the digits in front of the caret are the mantissa, and the rest multiplies on behind the power:
        // 12|3, EXP 5 → 12×10⁵3 = 3600000
        [Fact]
        public void TakesAnExponentInTheMiddleOfANumber()
        {
            Assert.Equal(12e5 * 3, Value(Keys.Press("123", "left", "exp", "5")));
        }

        [Fact]
        public void AllowsADecimalPointOnceInEverySlot()
        {
            Assert.Equal(0.6, Value(Keys.Press("1.5", "frac", "2.5")), 12);
        }


        // === mixed fractions ===

        // measured on the Casio: the 2 in front of the mixed fraction key becomes the whole part,
        // and the caret stands in the empty numerator
        [Fact]
        public void LiftsTheNumberInFrontIntoTheWholePart()
        {
            MathInputManager manager = Keys.Press("2", "mixed");
            MixedFractionToken mixed = Assert.IsType<MixedFractionToken>(Assert.Single(manager.RootTokens));

            Assert.Equal("2", Assert.Single(mixed.WholeTokens).Value);
            Assert.Same(mixed.NumeratorTokens, manager.ActiveTokens);
        }

        [Fact]
        public void OpensAnEmptyTemplateInTheWholePart()
        {
            MathInputManager manager = Keys.Press("mixed");
            MixedFractionToken mixed = Assert.IsType<MixedFractionToken>(Assert.Single(manager.RootTokens));

            Assert.Same(mixed.WholeTokens, manager.ActiveTokens);
        }

        // the minus stays a sign in front of the token, so it negates the whole mixed fraction:
        // −2 1/3 = −(2+1/3)
        [Fact]
        public void LeavesALeadingMinusInFrontOfTheMixedFraction()
        {
            MathInputManager manager = Keys.Press("-", "2", "mixed");

            Assert.Equal(2, manager.RootTokens.Count);
            Assert.Equal("-", manager.RootTokens[0].Value);
            Assert.IsType<MixedFractionToken>(manager.RootTokens[1]);
        }

        [Fact]
        public void WalksTheWholePartTheNumeratorAndTheDenominatorInThatOrder()
        {
            Assert.Equal(1 + 2.0 / 3.0 + 1, Value(Keys.Press("mixed", "1", "right", "2", "right", "3", "right", "+", "1")), 12);
            Assert.Equal(25 + 1.0 / 3.0, Value(Keys.Press("2", "mixed", "left", "5", "right", "1", "right", "3")), 12);
        }

        [Fact]
        public void CrossesBetweenNumeratorAndDenominatorWithUpAndDownButNotOutOfTheWholePart()
        {
            Assert.Equal(7.0 / 3.0, Value(Keys.Press("2", "mixed", "1", "down", "3")), 12);

            MathInputManager whole = Keys.Press("mixed", "up", "down", "5");
            Assert.Same(((MixedFractionToken)whole.RootTokens[0]).WholeTokens, whole.ActiveTokens);
        }

        // the whole part begins where the token does, so the place in front of the token is no stop of its own
        // and the left arrow key carries on past it
        [Fact]
        public void NeverStandsInFrontOfTheMixedFraction()
        {
            MathInputManager manager = Keys.Press("5", "+", "2", "mixed", "left", "left", "left", "9");

            Assert.Equal(4, manager.RootTokens.Count);
            Assert.Equal("9", manager.RootTokens[1].Value);

            MathInputManager atTheStart = Keys.Press("2", "mixed", "left", "left", "left", "9");
            Assert.Equal(2, ((MixedFractionToken)atTheStart.RootTokens[0]).WholeTokens.Count);
            Assert.True(atTheStart.SetCursorPosition("@0"));
            Assert.Same(((MixedFractionToken)atTheStart.RootTokens[0]).WholeTokens, atTheStart.ActiveTokens);
        }

        [Fact]
        public void DissolvesTheMixedFractionIntoItsDigits()
        {
            // right after the mixed fraction key, the delete key takes it back: the 2 stays, the caret behind it
            MathInputManager undone = Keys.Press("2", "mixed", "back", "7");
            Assert.Equal(27, Value(undone));

            MathInputManager filled = Keys.Press("2", "mixed", "1", "right", "3", "left", "left", "left", "back");
            Assert.Equal(213, Value(filled));
            Assert.Equal(1, filled.ActiveCursorIndex);
        }

        [Fact]
        public void PlacesTheCursorInEveryPartOfAMixedFraction()
        {
            MathInputManager manager = Keys.Press("2", "mixed", "1", "right", "3");

            Assert.True(manager.SetCursorPosition("0.2@0"));
            manager.AddNumber("1");
            Assert.Equal(2 + 1.0 / 13.0, Value(manager), 12);

            Assert.True(manager.SetCursorPosition("0.0@1"));
            manager.AddNumber("0");
            Assert.Equal(20 + 1.0 / 13.0, Value(manager), 12);
        }

        [Fact]
        public void SeedsAShownMixedNumberAsTheStructureItIsDrawnAs()
        {
            MathInputManager manager = new MathInputManager();
            manager.SeedWithMixedFraction(-1, 1, 4);

            Assert.IsType<MixedFractionToken>(Assert.Single(manager.RootTokens));
            Assert.Equal(-1.25, Value(manager));

            // the sign is inside the token, so the square takes it along:
            // (−1 1/4)² = 1.5625
            manager.StartPower();
            manager.AddNumber("2");
            Assert.Equal(1.5625, Value(manager));
        }


        // === calculus structures ===

        // Σ opens in its lower bound; the right arrow key walks on to the upper bound, the body and out behind it
        [Fact]
        public void WalksTheBoundsAndThenTheBodyOfASum()
        {
            MathInputManager manager = Keys.Press("sum");
            LargeOperatorToken sum = Assert.IsType<LargeOperatorToken>(Assert.Single(manager.RootTokens));

            Assert.Same(sum.LowerTokens, manager.ActiveTokens);
            manager.Move(NavDirection.Right);
            Assert.Same(sum.UpperTokens, manager.ActiveTokens);
            manager.Move(NavDirection.Right);
            Assert.Same(sum.BodyTokens, manager.ActiveTokens);
            manager.Move(NavDirection.Right);
            Assert.Same(manager.RootTokens, manager.ActiveTokens);
        }

        [Fact]
        public void CrossesBetweenTheBoundsWithUpAndDownButNotOutOfTheBody()
        {
            MathInputManager manager = Keys.Press("integral", "up");
            LargeOperatorToken integral = (LargeOperatorToken)manager.RootTokens[0];
            Assert.Same(integral.UpperTokens, manager.ActiveTokens);

            manager.Move(NavDirection.Down);
            Assert.Same(integral.LowerTokens, manager.ActiveTokens);

            MathInputManager body = Keys.Press("prod", "right", "right", "up", "down");
            Assert.Same(((LargeOperatorToken)body.RootTokens[0]).BodyTokens, body.ActiveTokens);
        }

        [Fact]
        public void WalksFromTheFunctionOfADerivativeToItsPoint()
        {
            MathInputManager manager = Keys.Press("deriv");
            DerivativeToken derivative = Assert.IsType<DerivativeToken>(Assert.Single(manager.RootTokens));

            Assert.Same(derivative.FunctionTokens, manager.ActiveTokens);
            manager.Move(NavDirection.Down);
            Assert.Same(derivative.PointTokens, manager.ActiveTokens);
            manager.Move(NavDirection.Up);
            Assert.Same(derivative.FunctionTokens, manager.ActiveTokens);
            manager.Move(NavDirection.Right);
            Assert.Same(derivative.PointTokens, manager.ActiveTokens);
        }

        // the calculus structures read no operand on their left, so a number in front stays in front:
        // 2, Σ → 2Σ
        [Fact]
        public void LeavesTheNumberInFrontOfACalculusStructureWhereItIs()
        {
            MathInputManager manager = Keys.Press("2", "sum");

            Assert.Equal(2, manager.RootTokens.Count);
            Assert.Equal("2", manager.RootTokens[0].Value);
            Assert.Empty(((LargeOperatorToken)manager.RootTokens[1]).LowerTokens);
        }

        [Fact]
        public void DissolvesACalculusStructureIntoWhatWasTyped()
        {
            MathInputManager sum = Keys.Press("sum", "1", "right", "3", "right", "x", "left", "left", "left", "left", "left", "back");
            Assert.Equal(3, sum.RootTokens.Count);
            Assert.IsType<VariableToken>(sum.RootTokens[2]);

            MathInputManager derivative = Keys.Press("deriv", "x", "right", "2", "left", "back");
            Assert.Equal(2, derivative.RootTokens.Count);
            Assert.Equal(1, derivative.ActiveCursorIndex);
        }

        [Fact]
        public void PlacesTheCursorInEverySlotOfACalculusStructure()
        {
            MathInputManager manager = Keys.Press("sum", "1", "right", "3", "right", "x");
            LargeOperatorToken sum = (LargeOperatorToken)manager.RootTokens[0];

            Assert.True(manager.SetCursorPosition("0.0@1"));
            Assert.Same(sum.LowerTokens, manager.ActiveTokens);
            Assert.True(manager.SetCursorPosition("0.1@0"));
            Assert.Same(sum.UpperTokens, manager.ActiveTokens);
            Assert.True(manager.SetCursorPosition("0.2@1"));
            Assert.Same(sum.BodyTokens, manager.ActiveTokens);

            MathInputManager derivative = Keys.Press("deriv", "x", "right", "2");
            Assert.True(derivative.SetCursorPosition("0.1@0"));
            Assert.Same(((DerivativeToken)derivative.RootTokens[0]).PointTokens, derivative.ActiveTokens);
        }


        // === sexagesimal markers ===

        // one key for all three markers: a number gets the marker after the one in front of it:
        // 2 °′″ 30 °′″ 15 °′″ → 2°30′15″
        [Fact]
        public void TypesTheMarkerTheNumberInFrontNeeds()
        {
            MathInputManager manager = Keys.Press("2", "dms", "30", "dms", "15", "dms");

            Assert.Equal(new[] { "degrees", "minutes", "seconds" },
                manager.RootTokens.OfType<PostfixToken>().Select(marker => marker.Value));
        }

        // the key starts with degrees where no number stands right behind a ° or a ′ marker
        [Theory]
        [InlineData("(", "1", ")", "dms")] // (1)°
        [InlineData("2", "dms", "+", "30", "dms")] // 2°+30°
        [InlineData("2", "dms", "30", "dms", "15", "dms", "5", "dms")] // 2°30′15″5°
        [InlineData("2", "dms", "dms")] // 2°°
        public void StartsWithDegreesWhereNoNumberFollowsAMarker(params string[] keys)
        {
            Assert.Equal("degrees", Keys.Press(keys).RootTokens.Last().Value);
        }


        // === continuing from a result ===

        [Fact]
        public void SeedsTheNextCalculationWithTheDigitsOfTheResult()
        {
            MathInputManager manager = Keys.Press("1", "+", "2");
            manager.SeedWithValue("42");

            // one token per digit, so a seeded result stays editable like a typed one
            Assert.Equal(2, manager.RootTokens.Count);
            Assert.Equal(42, Value(manager));
        }

        [Fact]
        public void SeedsALeadingMinusAsASign()
        {
            MathInputManager manager = new MathInputManager();
            manager.SeedWithValue("-7");

            Assert.Equal(-7, Value(manager));
        }

        [Fact]
        public void SeedsAShownFractionAsAFraction()
        {
            MathInputManager manager = new MathInputManager();
            manager.SeedWithFraction(5, 4);

            Assert.Single(manager.RootTokens);
            Assert.IsType<FractionToken>(manager.RootTokens[0]);
            Assert.Equal(1.25, Value(manager));
        }

        [Fact]
        public void KeepsTypingAfterASeededResult()
        {
            MathInputManager manager = new MathInputManager();
            manager.SeedWithValue("2");
            manager.AddOperator("+");
            manager.AddNumber("3");

            Assert.Equal(5, Value(manager));
        }

        [Fact]
        public void ClearsEverythingIncludingTheScopeStack()
        {
            MathInputManager manager = Keys.Press("1", "frac", "2");
            manager.Clear();
            manager.AddNumber("7");

            Assert.Single(manager.RootTokens);
            Assert.Equal(7, Value(manager));
        }


        // === a delete in front of a power ===

        // a digit typed right in front of a power or a mixed fraction joins its first slot,
        // since nothing on screen stands between the two (| is the caret):
        // √(2³) without its root: |2³, then 1 → 12³ = 1728
        [Theory]
        [InlineData(1728, "sqrt", "2", "pow", "3", "left", "left", "left", "left", "back", "1")]
        [InlineData(12.5, "sqrt", "mixed", "2", "right", "1", "right", "2", "left", "left", "left", "left", "left", "left", "back", "1")]
        public void ADigitAfterADeleteJoinsTheNumberBehindIt(double expected, params string[] keys)
        {
            Assert.Equal(expected, Value(Keys.Press(keys)));
        }

        // in front of a plain number nothing changes:
        // √ deleted in front of 23: |23, then 1 → 123
        [Fact]
        public void ADigitAfterADeleteInFrontOfANumberJoinsItToo()
        {
            Assert.Equal(123, Value(Keys.Press("sqrt", "right", "2", "3", "left", "left", "left", "back", "1")));
        }


        // === refused addresses ===

        // an address that fails on a later step leaves the caret where it is, at every place of 7+2³+
        [Theory]
        [InlineData("2.0/9.0@0")] // no token 9 in the base
        [InlineData("2.0/0.0@0")] // a digit has no slots
        [InlineData("2.0/0@0")]   // a step without a slot
        [InlineData("2.0/x.0@0")] // a step that is no number
        [InlineData("2.7@0")]     // a power has no slot 7
        public void ARefusedAddressLeavesTheCaretAlone(string address)
        {
            for (int place = 0; place <= 4; place++)
            {
                MathInputManager manager = Keys.Press("7", "+", "2", "pow", "3", "right", "+");
                Assert.True(manager.SetCursorPosition("@" + place));
                string before = manager.GetLatexString(withCursor: true);

                Assert.False(manager.SetCursorPosition(address));
                Assert.Equal(before, manager.GetLatexString(withCursor: true));

                // inside a slot, the caret of the list around it counts as well, which shows on the way out
                MathInputManager untouched = Keys.Press("7", "+", "2", "pow", "3", "right", "+");
                untouched.SetCursorPosition("@" + place);
                manager.Move(NavDirection.Left);
                untouched.Move(NavDirection.Left);
                Assert.Equal(untouched.GetLatexString(withCursor: true), manager.GetLatexString(withCursor: true));
            }
        }
    }
}
