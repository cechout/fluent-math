using FluentMath.Engines;
using FluentMath.Models;
using FluentMath.Models.Layout;
using System.Collections.Generic;
using System.Linq;
using Xunit;

namespace FluentMath.Tests
{
    // the hit test:
    // turns a point in the display into the address of a place in the formula, e.g. "0.1@2"
    // (each address goes through MathInputManager.SetCursorPosition, and the test looks at where the caret ends up)
    public class MathHitTestTests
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

        // a measurer whose 1 is half as wide as every other character, as in a proportional font:
        // "119" at 10 px → width 5 + 5 + 10 = 20
        private sealed class ProportionalMeasurer : ITextMeasurer
        {
            public TextMetrics Measure(string text, double fontSizePx)
            {
                double width = 0;
                foreach (char character in text) width += character == '1' ? fontSizePx * 0.5 : fontSizePx;

                return new TextMetrics(width, fontSizePx * 0.75, fontSizePx * 0.25);
            }
        }

        private const double FontSize = 10;

        private static RowBox Laid(IReadOnlyList<MathToken> tokens)
        {
            return Laid(tokens, new FakeMeasurer());
        }

        private static RowBox Laid(IReadOnlyList<MathToken> tokens, ITextMeasurer measurer)
        {
            MathLayoutEngine engine = new MathLayoutEngine(
                measurer, new MathLayoutStyle { FontSizePx = FontSize });

            RowBox row = engine.BuildRow(tokens);
            row.Place(0, row.Ascent);

            return row;
        }

        private static List<string> EveryAddress(MathBox box)
        {
            List<string> found = new List<string>();
            Walk(box, found);

            return found.Where(address => address != null).Distinct().ToList();
        }

        private static void Walk(MathBox box, List<string> found)
        {
            found.Add(box.CursorAddress);

            switch (box)
            {
                case RowBox row:
                    found.Add(row.EndAddress);
                    foreach (MathBox child in row.Children) Walk(child, found);
                    break;

                case FractionBox fraction:
                    Walk(fraction.Numerator, found);
                    Walk(fraction.Denominator, found);
                    break;

                case RootBox root:
                    if (root.Index != null) Walk(root.Index, found);
                    Walk(root.Radicand, found);
                    break;

                case StackBox stack:
                    foreach (MathBox child in stack.Children) Walk(child, found);
                    break;

                case TextRunBox run when run.TokenAddresses != null:
                    found.AddRange(run.TokenAddresses);
                    break;
            }
        }


        // === the addresses are the ones the engine parses ===

        [Theory]
        [InlineData("1", "+", "2")]
        [InlineData("1", "frac", "2", "down", "3")]
        [InlineData("2", "pow", "3")]
        [InlineData("sqrt", "9")]
        [InlineData("root", "3", "right", "8")]
        [InlineData("logb", "2", "right", "8")]
        [InlineData("fn:sin", "9")]
        [InlineData("1", "exp", "5")]
        [InlineData("(", "1", "+", "2", ")")]
        [InlineData("(", "1", "frac", "2", "down", "3", ")")]
        [InlineData("fn:gcd", "12", "right", "18")]
        [InlineData("fn:ranint", "right")]
        [InlineData("5", "pre:kilo", "+", "rand")]
        [InlineData("2", "mixed", "1", "right", "3")]
        [InlineData("5", "+", "mixed")]
        [InlineData("17", "divr", "5")]
        [InlineData("fn:rec", "2", "right", "30")]
        [InlineData("sum", "1", "right", "3", "right", "x")]
        [InlineData("integral", "0", "right", "1", "right", "x")]
        [InlineData("deriv", "x", "right", "2")]
        public void EveryAddressTheLayoutWritesIsOneTheInputManagerAccepts(params string[] keys)
        {
            MathInputManager manager = Keys.Press(keys);

            foreach (string address in EveryAddress(Laid(manager.RootTokens)))
            {
                Assert.True(Keys.Press(keys).SetCursorPosition(address),
                    "the input manager refused " + address);
            }
        }

        [Fact]
        public void ASlotAddressWalksIntoThatSlotAndNowhereElse()
        {
            MathInputManager manager = Keys.Press("1", "frac", "2", "down", "3");
            FractionToken fraction = (FractionToken)manager.RootTokens.Last();

            FractionBox box = (FractionBox)Laid(manager.RootTokens).Children.Last();
            string numerator = ((RowBox)box.Numerator).EndAddress;

            Assert.True(manager.SetCursorPosition(numerator));
            Assert.Same(fraction.NumeratorTokens, manager.ActiveTokens);
        }


        // === what a point answers with ===

        [Fact]
        public void APointAtTheStartAnswersWithTheFirstPosition()
        {
            MathInputManager manager = Keys.Press("12");
            RowBox row = Laid(manager.RootTokens);

            Assert.True(manager.SetCursorPosition(MathHitTest.NearestAddress(row, -50, row.Baseline)));
            Assert.Equal(0, manager.ActiveCursorIndex);
        }

        [Fact]
        public void APointPastTheEndAnswersWithTheLastPosition()
        {
            MathInputManager manager = Keys.Press("12");
            RowBox row = Laid(manager.RootTokens);

            Assert.True(manager.SetCursorPosition(MathHitTest.NearestAddress(row, 500, row.Baseline)));
            Assert.Equal(2, manager.ActiveCursorIndex);
        }

        [Fact]
        public void APointBetweenTwoDigitsOfOneNumberLandsBetweenThem()
        {
            MathInputManager manager = Keys.Press("123");
            RowBox row = Laid(manager.RootTokens);

            // 11 from the left, the places being 0, 10, 20 and 30
            string address = MathHitTest.NearestAddress(row, FontSize * 1.1, row.Baseline);

            Assert.True(manager.SetCursorPosition(address));
            Assert.Equal(1, manager.ActiveCursorIndex);
        }

        [Fact]
        public void APointLowUnderAFractionAnswersInTheDenominatorRatherThanTheNumerator()
        {
            MathInputManager manager = Keys.Press("frac", "1", "down", "2");
            RowBox row = Laid(manager.RootTokens);
            FractionToken fraction = (FractionToken)manager.RootTokens.Single();

            FractionBox box = (FractionBox)row.Children.Single();
            string address = MathHitTest.NearestAddress(row, box.X + box.Width / 2, box.Bottom);

            Assert.True(manager.SetCursorPosition(address));
            Assert.Same(fraction.DenominatorTokens, manager.ActiveTokens);
        }

        [Fact]
        public void AnEmptySlotCanBeClickedInto()
        {
            // an empty numerator, drawn as a small square
            MathInputManager manager = Keys.Press("frac");
            FractionToken fraction = (FractionToken)manager.RootTokens.Single();

            RowBox row = Laid(manager.RootTokens);
            FractionBox box = (FractionBox)row.Children.Single();
            string address = MathHitTest.NearestAddress(row, box.X + box.Width / 2, box.Numerator.Baseline);

            Assert.True(manager.SetCursorPosition(address));
            Assert.Same(fraction.NumeratorTokens, manager.ActiveTokens);
        }

        [Fact]
        public void AnEmptyFormulaAnswersWithNothingRatherThanThrowing()
        {
            RowBox row = Laid(new List<MathToken>());

            Assert.NotNull(MathHitTest.NearestAddress(row, 10, 10));
        }

        [Fact]
        public void APointBetweenTwoDigitsTakesTheGapThatWasMeasuredRatherThanAnEqualShare()
        {
            // the places the caret can stand at:
            // measured     → 0, 5, 10, 20     (8.5 is nearest to 10, behind the second 1)
            // equal shares → 0, 6.7, 13.3, 20 (8.5 would be nearest to 6.7, in front of it)
            MathInputManager manager = Keys.Press("119");
            RowBox row = Laid(manager.RootTokens, new ProportionalMeasurer());

            string address = MathHitTest.NearestAddress(row, 8.5, row.Baseline);

            Assert.True(manager.SetCursorPosition(address));
            Assert.Equal(2, manager.ActiveCursorIndex);
        }


        // === a click lands in the line it was aimed at ===

        // the base and the line around the power cover the same spot, so the hit test picks the innermost line first,
        // then the place in it
        // (by the distance alone, the place in front of the power and the start of its base would tie)
        [Fact]
        public void APointOnTheBaseOfAPowerLandsInTheBaseRatherThanInFrontOfTheWholePower()
        {
            MathInputManager manager = Keys.Press("2", "pow", "3");
            PowerToken power = (PowerToken)manager.RootTokens.Single();

            RowBox row = Laid(manager.RootTokens);
            MathBox baseBox = ((RowBox)row.Children.Single()).Children[0];

            // a point in the left half of the base, as far from the start of the base as from the place in front of the
            // power
            string address = MathHitTest.NearestAddress(row, baseBox.X + baseBox.Width * 0.3, baseBox.Baseline);

            Assert.True(manager.SetCursorPosition(address));
            Assert.Same(power.BaseTokens, manager.ActiveTokens);
        }

        [Fact]
        public void APointOnADigitInANumeratorLandsInTheNumerator()
        {
            MathInputManager manager = Keys.Press("frac", "12", "down", "3");
            FractionToken fraction = (FractionToken)manager.RootTokens.Single();

            RowBox row = Laid(manager.RootTokens);
            MathBox numerator = ((FractionBox)row.Children.Single()).Numerator;

            string address = MathHitTest.NearestAddress(row, numerator.X + 1, numerator.Baseline);

            Assert.True(manager.SetCursorPosition(address));
            Assert.Same(fraction.NumeratorTokens, manager.ActiveTokens);
        }

        [Fact]
        public void APointOnTheNameOfALogarithmLandsBesideItRatherThanInsideIt()
        {
            // "log" and the brackets belong to no slot, so a click on them puts the caret in front of the logarithm or
            // behind it
            MathInputManager manager = Keys.Press("logb", "2", "right", "8");

            RowBox row = Laid(manager.RootTokens);
            MathBox name = ((RowBox)row.Children.Single()).Children[0];

            string address = MathHitTest.NearestAddress(row, name.X + name.Width / 2, name.Baseline);

            Assert.True(manager.SetCursorPosition(address));
            Assert.Same(manager.RootTokens, manager.ActiveTokens);
        }

        [Fact]
        public void APointInTheAirAboveTheFormulaAnswersAtTheEdgeItIsNearest()
        {
            // the display is larger than a short formula, so many clicks land beside the formula
            MathInputManager manager = Keys.Press("12", "+", "34");
            RowBox row = Laid(manager.RootTokens);

            Assert.True(manager.SetCursorPosition(MathHitTest.NearestAddress(row, row.Width, row.Top - 400)));
            Assert.Equal(5, manager.ActiveCursorIndex);

            Assert.True(manager.SetCursorPosition(MathHitTest.NearestAddress(row, 0, row.Bottom + 400)));
            Assert.Equal(0, manager.ActiveCursorIndex);
        }


        // === the caret and a click agree ===

        // the caret of the manager as the layout places it, and the row of the formula
        private static (RowBox Row, CaretPlacement Caret) CaretOf(MathInputManager manager)
        {
            MathLayoutEngine engine = new MathLayoutEngine(new FakeMeasurer(),
                new MathLayoutStyle { FontSizePx = FontSize },
                new CaretTarget(manager.ActiveTokens, manager.ActiveCursorIndex));

            RowBox row = engine.BuildRow(manager.RootTokens);
            row.Place(0, row.Ascent);

            return (row, engine.Caret.Value);
        }

        // where the caret of the manager is drawn, and the row of the formula
        private static (RowBox Row, double X, double Baseline) CaretPoint(MathInputManager manager)
        {
            (RowBox row, CaretPlacement caret) = CaretOf(manager);

            return (row, caret.Box.X + caret.Offset, caret.Line.Baseline);
        }

        // a click on the spot where the caret is drawn leaves it on that spot, for every place in the formula
        // (compares the spot, not the place: in front of a power and at the start of its base are two places on one
        // spot)
        [Theory]
        [InlineData("123", "+", "456")]
        [InlineData("1", "frac", "2", "down", "3")]
        [InlineData("2", "pow", "3")]
        [InlineData("sqrt", "9")]
        [InlineData("root", "3", "right", "8")]
        [InlineData("logb", "2", "right", "8")]
        [InlineData("fn:sin", "9")]
        [InlineData("1", "exp", "5")]
        [InlineData("frac", "down", "2")]
        [InlineData("(", "1", "+", "2", ")")]
        [InlineData("(", "1", "frac", "2", "down", "3", ")")]
        [InlineData("fn:gcd", "12", "right", "18")]
        [InlineData("fn:floor", "9")]
        [InlineData("5", "ncr", "2")]
        [InlineData("12", "mixed", "1", "right", "34")]
        [InlineData("5", "+", "mixed", "right", "right")]
        [InlineData("17", "divr", "5")]
        [InlineData("sum", "1", "right", "3", "right", "x")]
        [InlineData("prod", "right", "right")]
        [InlineData("integral", "0", "right", "1", "right", "x")]
        [InlineData("deriv", "x", "right", "2")]
        public void AClickOnTheCaretLeavesItExactlyWhereItStands(params string[] keys)
        {
            // every place the caret reaches with Left from where the typing ended
            // (the start of the formula is at most 7 presses away)
            for (int steps = 0; steps < 12; steps++)
            {
                List<string> run = new List<string>(keys);
                for (int step = 0; step < steps; step++) run.Add("left");

                MathInputManager manager = Keys.Press(run.ToArray());
                (RowBox row, double x, double baseline) = CaretPoint(manager);

                string address = MathHitTest.NearestAddress(row, x, baseline);
                Assert.True(manager.SetCursorPosition(address), "the input manager refused " + address);

                (RowBox _, double clickedX, double clickedBaseline) = CaretPoint(manager);

                Assert.Equal(x, clickedX, 6);
                Assert.Equal(baseline, clickedBaseline, 6);
            }
        }


        // === a preview and the caret it previews ===

        // the two ways to a caret agree at sample points all over the formula:
        // - the caret preview: NearestCaret at the point
        // - the caret: placed by the layout after a click on the point
        [Theory]
        [InlineData("1", "+", "2")]
        [InlineData("1", "frac", "2", "down", "3")]
        [InlineData("2", "pow", "3")]
        [InlineData("sqrt", "9")]
        [InlineData("root", "3", "right", "8")]
        [InlineData("fn:sin", "9")]
        [InlineData("frac", "down", "2")]
        [InlineData("(", "1", "+", "2", ")")]
        [InlineData("(", "1", "frac", "2", "down", "3", ")")]
        [InlineData("sum", "1", "right", "3", "right", "x")]
        [InlineData("integral", "0", "right", "1", "right", "x")]
        [InlineData("deriv", "x", "right", "2")]
        public void APreviewStandsExactlyWhereAClickPutsTheCaret(params string[] keys)
        {
            RowBox laid = Laid(Keys.Press(keys).RootTokens);

            double across = FontSize / 2;
            double down = (laid.Bottom - laid.Top) / 3;

            for (double x = laid.X - across; x <= laid.X + laid.Width + across; x += across)
            {
                for (double y = laid.Top; y <= laid.Bottom; y += down)
                {
                    CaretPlacement? previewed = MathHitTest.NearestCaret(laid, x, y);
                    Assert.NotNull(previewed);

                    MathInputManager manager = Keys.Press(keys);
                    string address = MathHitTest.NearestAddress(laid, x, y);
                    Assert.True(manager.SetCursorPosition(address), "the input manager refused " + address);

                    CaretPlacement preview = previewed.Value;
                    CaretPlacement landed = CaretOf(manager).Caret;

                    Assert.Equal(preview.Box.X + preview.Offset, landed.Box.X + landed.Offset, 6);
                    Assert.Equal(preview.Line.Baseline, landed.Line.Baseline, 6);
                    Assert.Equal(preview.FontSize, landed.FontSize, 6);
                }
            }
        }
    }
}
