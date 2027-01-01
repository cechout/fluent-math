using FluentMath.Engines;
using Xunit;

namespace FluentMath.Tests
{
    // the LaTeX the tokens write, command by command
    // (only the tests read it; the display draws the tokens)
    public class LatexOutputTests
    {
        private static string Latex(params string[] keys)
        {
            return Keys.Press(keys).GetLatexString(withCursor: false);
        }

        [Fact]
        public void WritesAFactorialAsATrailingBang()
        {
            Assert.Contains("{5}\\mathord{!}", Latex("5", "!"));
        }

        [Fact]
        public void WritesAReciprocalAsARaisedMinusOne()
        {
            Assert.Contains("{{}^{-1}}", Latex("4", "inv"));
        }

        [Fact]
        public void EscapesThePercentSign()
        {
            Assert.Contains("\\mathord{\\%}", Latex("50", "%"));
        }

        [Fact]
        public void WritesTheSexagesimalMarkersAsDegreeAndPrimeSigns()
        {
            string latex = Latex("2", "dms", "30", "dms", "15", "dms");

            Assert.Contains("\\mathord{{}^{\\circ}}", latex);
            Assert.Contains("\\mathord{{}'}", latex);
            Assert.Contains("\\mathord{{}''}", latex);
        }

        [Fact]
        public void WritesTheCalculusStructuresWithTheirBoundsAndTheirVariable()
        {
            Assert.Contains("\\sum_{x=\\mathord{1}}^{\\mathord{3}}(\\mathord{x})", Latex("sum", "1", "right", "3", "right", "x"));
            Assert.Contains("\\prod_{x=\\mathord{1}}^{\\mathord{5}}(\\mathord{x})", Latex("prod", "1", "right", "5", "right", "x"));
            Assert.Contains("\\int_{\\mathord{0}}^{\\mathord{1}}\\mathord{x}\\,dx", Latex("integral", "0", "right", "1", "right", "x"));
            Assert.Contains("\\frac{d}{dx}(\\mathord{x})\\Big|_{x=\\mathord{2}}", Latex("deriv", "x", "right", "2"));
        }

        [Fact]
        public void WritesAnAbsoluteValueAsAPairOfBars()
        {
            string latex = Latex("fn:abs", "7");

            Assert.Contains("\\left|", latex);
            Assert.Contains("\\right|", latex);
        }

        // LaTeX has no command for it, so it is written as on a Casio:
        // arsinh(1) → sinh⁻¹(1)
        [Fact]
        public void WritesAnInverseHyperbolicAsARaisedMinusOne()
        {
            Assert.Contains("\\sinh^{-1}(", Latex("fn:arsinh", "1"));
            Assert.DoesNotContain("\\arsinh", Latex("fn:arsinh", "1"));
        }

        // the EXP key types a times sign and a power on a 10, so there is no command of its own:
        // 3 EXP 5 → 3×10⁵
        [Fact]
        public void WritesAScientificExponentAsAPlainMultiplicationAndPower()
        {
            string latex = Latex("3", "exp", "5");

            Assert.Contains("\\htmlClass{m-op}{\\cdot}", latex);
            Assert.Contains("m-pow", latex);
        }

        [Fact]
        public void WritesAnsAsAWord()
        {
            Assert.Contains("\\text{Ans}", Latex("ans"));
        }

        // a function LaTeX has no command for goes through operatorname:
        // sec(1)  → \sec(
        // sech(1) → \operatorname{sech}(
        [Fact]
        public void WritesAPanelFunctionThroughOperatornameWhereKaTeXHasNoCommand()
        {
            Assert.Contains("\\sec(", Latex("fn:sec", "1"));
            Assert.Contains("\\operatorname{sech}(", Latex("fn:sech", "1"));
            Assert.Contains("\\operatorname{sech}^{-1}(", Latex("fn:arsech", "1"));
            Assert.Contains("\\operatorname{RanInt\\#}(", Latex("fn:ranint", "1", "right", "6"));
        }

        [Fact]
        public void SeparatesTwoArgumentsWithAComma()
        {
            string latex = Latex("fn:gcd", "4", "right", "6");

            Assert.Contains("\\operatorname{GCD}(", latex);
            Assert.Contains("},\\mathord{", latex);
        }

        [Fact]
        public void WritesFloorAndCeilingAsTheirBrackets()
        {
            Assert.Contains("\\left\\lfloor", Latex("fn:floor", "2.5"));
            Assert.Contains("\\right\\rceil", Latex("fn:ceil", "2.5"));
        }

        [Fact]
        public void WritesThePanelLeavesAsTheyReadOnACasio()
        {
            Assert.Contains("\\mathrm{k}", Latex("5", "pre:kilo"));
            Assert.Contains("\\mu", Latex("5", "pre:micro"));
            Assert.Contains("\\text{Ran\\#}", Latex("rand"));
            Assert.Contains("\\htmlClass{m-op}{C}", Latex("5", "ncr", "2"));
        }

        // the braces make the whole base carry the exponent, not only its last digit:
        // 10³ → {10}^{3}
        [Fact]
        public void BracesThePowerBaseSoTheExponentCannotSlipOff()
        {
            Assert.Contains("{\\mathord{1}\\mathord{0}}^{", Latex("10", "pow", "3"));
        }

        [Fact]
        public void LeavesOutALogarithmBaseThatWasNeverTyped()
        {
            Assert.Contains("\\log(", Latex("log", "100"));
            Assert.Contains("\\log_{", Latex("logb", "2", "right", "8"));
        }

        [Fact]
        public void WritesAMixedFractionAsItsWholePartInFrontOfAFraction()
        {
            string latex = Latex("2", "mixed", "1", "right", "3");

            Assert.Contains("\\htmlClass{m-mixed}", latex);
            Assert.Contains("\\frac{", latex);

            string template = Keys.Press("mixed").GetLatexString(withCursor: false);
            Assert.Equal(3, template.Split("\\square").Length - 1); // one box per empty slot
        }

        [Fact]
        public void WritesTheDivisionWithRemainderAsADivisionSignAndAnR()
        {
            Assert.Contains("\\div\\mathrm{R}", Latex("17", "divr", "5"));
        }

        [Fact]
        public void ShowsAnEmptySlotAsABox()
        {
            Assert.Contains("\\square", Keys.Press("3", "exp").GetLatexString(withCursor: true));
        }

        [Fact]
        public void DrawsTheCursorOnlyWhenAskedFor()
        {
            MathInputManager manager = Keys.Press("1", "+", "2");

            Assert.Contains("htmlClass{cursor}", manager.GetLatexString(withCursor: true));
            Assert.DoesNotContain("htmlClass{cursor}", manager.GetLatexString(withCursor: false));
        }

        [Fact]
        public void ShowsAnEmptyFormulaAsZero()
        {
            Assert.Equal("0", new MathInputManager().GetLatexString(withCursor: false));
        }
    }
}
