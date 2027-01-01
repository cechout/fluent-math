using FluentMath.Engines;
using FluentMath.Models;
using FluentMath.Models.Layout;
using System.Collections.Generic;
using System.Linq;
using Xunit;

namespace FluentMath.Tests
{
    // the walk of the caret:
    // walks the caret through a formula with the arrow keys and compares where it is drawn before and after each press;
    // every press has to move it to another spot on screen
    public class CursorWalkTests
    {
        // a measurer without a font: every character as wide as the font size,
        // three quarters of it above the baseline and one quarter below;
        // every expected number is a short multiplication that way:
        // "12" at 10 px → width 2 × 10 = 20, ascent 7.5, descent 2.5
        private sealed class FakeMeasurer : ITextMeasurer
        {
            public TextMetrics Measure(string text, double fontSizePx)
            {
                return new TextMetrics(text.Length * fontSizePx, fontSizePx * 0.75, fontSizePx * 0.25);
            }
        }

        private const double FontSize = 10;

        // where the caret of the manager is drawn
        // (lays the formula out again for every step, since an empty root index and an empty log base are drawn only
        // while the caret is in them)
        private static (double X, double Baseline) CaretPoint(MathInputManager manager)
        {
            MathLayoutEngine engine = new MathLayoutEngine(new FakeMeasurer(),
                new MathLayoutStyle { FontSizePx = FontSize },
                new CaretTarget(manager.ActiveTokens, manager.ActiveCursorIndex));

            RowBox row = engine.BuildRow(manager.RootTokens);
            row.Place(0, row.Ascent);

            CaretPlacement caret = engine.Caret.Value;

            return (caret.Box.X + caret.Offset, caret.Line.Baseline);
        }

        // the caret as the input engine holds it: the token list it is in and its index there
        private static (IReadOnlyList<MathToken> Tokens, int Index) Position(MathInputManager manager)
        {
            return (manager.ActiveTokens, manager.ActiveCursorIndex);
        }

        // the same list and the same index; the lists are compared by reference, which tells two empty slots apart
        private static bool Same((IReadOnlyList<MathToken> Tokens, int Index) first,
            (IReadOnlyList<MathToken> Tokens, int Index) second)
        {
            return ReferenceEquals(first.Tokens, second.Tokens) && first.Index == second.Index;
        }

        private static string Describe((IReadOnlyList<MathToken> Tokens, int Index) position)
        {
            return "[" + string.Join(" ", position.Tokens) + "] at " + position.Index;
        }


        // === one press, one step ===

        [Theory]
        [InlineData("2", "pow", "3")]                  // a power, whose base begins where the token does
        [InlineData("3", "*", "10", "pow", "5")]       // the same inside a formula
        [InlineData("1", "frac", "2", "down", "3")]
        [InlineData("sqrt", "9")]
        [InlineData("root", "3", "right", "8")]
        [InlineData("logb", "2", "right", "8")]
        [InlineData("log", "8")]
        [InlineData("fn:sin", "9")]
        [InlineData("fn:abs", "9")]
        [InlineData("2", "powe")]
        [InlineData("5", "!")]
        [InlineData("(", "1", "+", "2", ")")]
        [InlineData("1", "frac", "2", "pow", "3")]     // a power nested in a denominator
        [InlineData("fn:gcd", "12", "right", "18")]    // two arguments, where the comma keeps their two edges apart
        [InlineData("fn:ranint", "right")]             // both of them empty
        [InlineData("fn:floor", "9")]
        [InlineData("fn:arcoth", "2")]
        [InlineData("5", "ncr", "2")]
        [InlineData("5", "pre:kilo", "rand")]
        [InlineData("2", "mixed", "1", "right", "3")]  // a mixed fraction, whose whole part begins where the token does
        [InlineData("5", "+", "mixed")]                // the empty template behind an operator
        [InlineData("17", "divr", "5")]
        [InlineData("fn:pol", "3", "right", "4")]
        [InlineData("sum", "1", "right", "3", "right", "x")]
        [InlineData("prod", "right", "right")]             // every slot of it empty
        [InlineData("integral", "0", "right", "1", "right", "x")]
        [InlineData("integral")]
        [InlineData("deriv", "x", "right", "2")]
        [InlineData("deriv")]
        [InlineData("2", "+", "sum", "right", "right", "x", "pow", "2")]
        public void EveryPressOfAnArrowKeyMovesTheCaretSomewhereTheEyeCanFollow(params string[] keys)
        {
            MathInputManager manager = Keys.Press(keys);

            // moves the caret to the far left first, so the walk covers the whole formula
            for (int step = 0; step < 40; step++) manager.Move(NavDirection.Left);

            (double X, double Baseline) previous = CaretPoint(manager);
            var previousPosition = Position(manager);

            for (int step = 0; step < 40; step++)
            {
                manager.Move(NavDirection.Right);

                var position = Position(manager);
                if (Same(position, previousPosition)) break; // the end, where Right does nothing at all

                (double X, double Baseline) point = CaretPoint(manager);

                Assert.False(point == previous,
                    "stepping from " + Describe(previousPosition) + " to " + Describe(position)
                    + " left the caret on the same pixel");

                previous = point;
                previousPosition = position;
            }
        }


        // === the press count ===

        // the place in front of the power and the start of its base are one spot on screen, so one press crosses both:
        // 3×10⁵|, Left five times → 3|×10⁵
        // 3|×10⁵, Right           → 3×|10⁵
        // 3×|10⁵, Right           → 3×1|0⁵
        [Fact]
        public void CrossingIntoTheBaseOfAPowerCostsOnePressOfAnArrowKey()
        {
            MathInputManager manager = Keys.Press("3", "*", "10", "pow", "5");
            PowerToken power = (PowerToken)manager.RootTokens[2];

            for (int step = 0; step < 5; step++) manager.Move(NavDirection.Left);

            Assert.Same(manager.RootTokens, manager.ActiveTokens);
            Assert.Equal(1, manager.ActiveCursorIndex);

            manager.Move(NavDirection.Right); // over the ×, straight into the base behind it
            manager.Move(NavDirection.Right); // past the 1

            Assert.Same(power.BaseTokens, manager.ActiveTokens);
            Assert.Equal(1, manager.ActiveCursorIndex);
        }

        // a digit typed at the left edge of the 10 becomes a part of it:
        // 3×|10⁵, 7 → 3×710⁵
        //
        // nothing on screen tells the place in front of the power from the start of its base,
        // so the caret always stands in the base there
        [Fact]
        public void ADigitTypedAgainstTheTenJoinsItRatherThanStandingBesideIt()
        {
            MathInputManager manager = Keys.Press("3", "*", "10", "pow", "5");
            PowerToken power = (PowerToken)manager.RootTokens[2];

            for (int step = 0; step < 5; step++) manager.Move(NavDirection.Left);

            manager.Move(NavDirection.Right); // over the ×, into the base
            manager.AddNumber("7");

            Assert.Equal("710", string.Concat(power.BaseTokens.Select(token => token.Value)));
            Assert.Equal(3, manager.RootTokens.Count); // the 3, the × and the power
        }

        // 3×1|0⁵, Left → 3×|10⁵
        // 3×|10⁵, Left → 3|×10⁵
        [Fact]
        public void TheSameHoldsWalkingBackOutOfThatBase()
        {
            MathInputManager manager = Keys.Press("3", "*", "10", "pow", "5");
            PowerToken power = (PowerToken)manager.RootTokens[2];

            Assert.True(manager.SetCursorPosition("2.0@1")); // between the 1 and the 0
            Assert.Same(power.BaseTokens, manager.ActiveTokens);

            manager.Move(NavDirection.Left); // to the start of the base, the same spot as in front of the power
            manager.Move(NavDirection.Left); // over the ×

            Assert.Same(manager.RootTokens, manager.ActiveTokens);
            Assert.Equal(1, manager.ActiveCursorIndex);
        }
    }
}
