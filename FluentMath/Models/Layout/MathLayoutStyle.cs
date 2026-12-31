namespace FluentMath.Models.Layout
{
    // the formula layout style:
    // every number that shapes a drawn formula, one object per drawn line
    //
    // lengths are in em, 1.0 being the font size of the part they belong to, so the formula scales with FontSizePx
    // (no WinUI types, so the tests build the class on plain net10.0)
    // (the colors stay in the markup)
    public class MathLayoutStyle
    {
        // === the two display lines ===

        // in px; the defaults
        // (each calculator page and the history list set sizes of their own)
        public const double InputLineFontSize = 30;
        public const double HistoryLineFontSize = 16; // calculation line

        public static MathLayoutStyle ForInputLine()
        {
            return new MathLayoutStyle { FontSizePx = InputLineFontSize };
        }

        public static MathLayoutStyle ForHistoryLine()
        {
            return new MathLayoutStyle { FontSizePx = HistoryLineFontSize };
        }


        // === text ===

        public double FontSizePx { get; set; } = InputLineFontSize; // everything below scales with this

        // both halves of a fraction stand at full size; off, they stand at script size
        // (CalculatorDisplay hands the value on to the view model, which writes the result with it)
        public bool UseDisplayFractions { get; set; } = true;

        // the smallest scale a formula too tall for its line is shrunk to, 0.45 being 45 percent;
        // a formula too tall even at that scale is cut off
        public double MinFitScale { get; set; } = 0.45;


        // === numbers ===

        // the mark between the whole part and the decimals
        // (the tokens always hold a dot)
        public string DecimalMark { get; set; } = ".";

        // between two arguments and between the two values of a pair;
        // a semicolon with a decimal comma, as on a Casio
        public string ListSeparator => DecimalMark == "," ? ";" : ",";

        // a gap every three digits of the whole part, 1 234 567
        // (empty space rather than a character, so the gap adds no place for the caret)
        public bool GroupDigits { get; set; } = false;
        public double DigitGroupGap { get; set; } = 0.2; // width of the gap


        // === script sizes ===

        // exponents, logarithm bases, the raised −1, the point of a derivative and the bounds of Σ, Π and ∫:
        // - one level in: ScriptScale
        // - two or more levels in: ScriptScriptScale
        // (both against the full text size)
        // (the halves of a fraction shrink with them only while UseDisplayFractions is off)
        public double ScriptScale { get; set; } = 0.6;       // an exponent, 0.5 being half the text (tuned)
        public double ScriptScriptScale { get; set; } = 0.5; // an exponent in an exponent, the index of a root (tuned)


        // === structures ===

        // the size of a whole structure compared to the text around it; 1.0 keeps it the same
        public double FractionScale { get; set; } = 1.0;
        public double PowerScale { get; set; } = 1.0;
        public double RootScale { get; set; } = 1.0;
        public double LogarithmScale { get; set; } = 1.0;
        public double FunctionScale { get; set; } = 1.0;

        public double ArgumentSeparatorGap { get; set; } = 0.15; // space after the ListSeparator in GCD(12, 18)


        // === operators ===

        // plus, minus, times and divided by, a little smaller than full size signs, as on a pocket calculator
        // (OperatorGap and OperatorRaise are in em of the sign, so they follow OperatorScale)
        public double OperatorScale { get; set; } = 0.9; // size of the sign compared to the text
        public double OperatorGap { get; set; } = 0.10;  // space on each side of the sign

        // moves the sign up; a negative value moves the sign down
        public double OperatorRaise { get; set; } = 0.0;

        // the font weight of the sign: 400 normal, 600 semibold, 700 bold
        // (not applied: ITextMeasurer measures at normal weight, so a bolder sign would get the wrong space)
        public int OperatorWeight { get; set; } = 500;

        // how much the space around a smaller sign shrinks with the sign:
        // 1 = just as much, 0 = not at all
        public double OperatorGapScaling { get; set; } = 0.0;


        // === fractions ===

        // the fraction bars and the middle of plus and minus stand MathAxisHeight plus MathAxisRaise above the baseline
        public double MathAxisHeight { get; set; } = 0.25;

        // moves the fraction bars and the operators up together; a negative value moves both down
        public double MathAxisRaise { get; set; } = 0.1;

        public double FractionBarThickness { get; set; } = 0.04;
        public double FractionNumeratorGap { get; set; } = 0.04;   // space between the bar and the numerator above it
        public double FractionDenominatorGap { get; set; } = 0.01; // space between the bar and the denominator below it
        public double FractionSidePadding { get; set; } = 0.05;    // reach of the bar past the wider half, per side
        public double MixedFractionGap { get; set; } = 0.1;        // space after the whole part of a mixed fraction


        // === Σ and Π ===

        // a big Σ or Π with a bound above and below the sign, x= in front of the lower one, and the body in brackets
        // (the bounds are measured baseline to baseline)
        // (a bound taller than a digit moves further out by its extra height)
        public double SumSignScale { get; set; } = 1.4;        // size of the Σ or Π compared to the text
        public double SumSignRaise { get; set; } = -0.14;      // moves the Σ or Π up; a negative value moves it down
        public double SumUpperBoundRaise { get; set; } = 1.2; // how far above the Σ the upper bound sits
        public double SumLowerBoundDrop { get; set; } = 0.7;  // how far below the Σ the lower bound sits
        public double SumGap { get; set; } = 0.1;              // space between the Σ and the opening bracket


        // === integral ===

        // a big ∫ with its bounds at the top and bottom right, then the integrand and dx
        // (the bounds are measured as those of Σ and Π)
        public double IntegralSignScale { get; set; } = 1.4;        // size of the ∫ compared to the text
        public double IntegralSignRaise { get; set; } = -0.14;      // moves the ∫ up; a negative value moves it down
        public double IntegralUpperBoundRaise { get; set; } = 0.7;  // how far above the ∫ the upper bound sits
        public double IntegralLowerBoundDrop { get; set; } = 0.28;  // how far below the ∫ the lower bound sits
        public double IntegralGap { get; set; } = 0.1;              // space between the bounds and the integrand
        public double IntegralDxGap { get; set; } = 0.15;           // space between the integrand and the dx


        // === derivative ===

        // d/dx, the function in brackets, a bar, and the point with x= in front at the bottom right of the bar
        public double DerivativePointDrop { get; set; } = 0.3; // how far below the baseline the point sits

        // space after the point, so the caret at the end of the point and the caret after the derivative stand apart
        public double DerivativePointPad { get; set; } = 0.06;


        // === recurring decimals ===

        // the bar over the repeating digits;
        // its gap is negative, as the one over a radicand: closer to 0 moves the bar up
        public double RecurringBarThickness { get; set; } = 0.05;
        public double RecurringBarGap { get; set; } = -0.18;


        // === exponents and subscripts ===

        // how high an exponent and a raised −1 sit, as a share of the height of the base
        public double SuperscriptShift { get; set; } = 0.55;

        // how far below the baseline the base of a logarithm sits
        public double SubscriptShift { get; set; } = 0.2;


        // === roots ===

        public double RadicalHookWidth { get; set; } = 0.55;     // width of the √ sign in front of the radicand
        public double RadicalRuleThickness { get; set; } = 0.07; // thickness of the bar over the radicand

        // thickness of the √ sign itself, apart from the bar
        public double RadicalHookThickness { get; set; } = 0.05;

        // space between the bar and the radicand;
        // negative, since the box of the digits reaches well above the digits: closer to 0 moves the bar up
        public double RadicalVerticalGap { get; set; } = -0.20;

        // how far below the baseline the tip of the √ reaches
        // (a radicand deeper than a digit takes the tip down by its extra depth)
        public double RadicalBottomDrop { get; set; } = 0.10;

        // space between the √ sign and the radicand
        public double RadicalLeadingPad { get; set; } = 0.08;

        // how far the bar reaches past the radicand, so the caret at the end of the radicand and the caret after
        // the root stand apart
        public double RadicalTrailingPad { get; set; } = 0.06;

        // how much RadicalLeadingPad and RadicalTrailingPad shrink with a smaller root:
        // 1 = just as much, 0 = not at all
        public double RadicalPadScaling { get; set; } = 0.5;

        // how high the index sits, the 3 of a cube root, as a share of the height of the √ sign
        public double RadicalIndexRaise { get; set; } = 0.25;


        // === brackets and bars ===

        // brackets, the bars of |x|, floor and ceiling, and the bar of a derivative grow with their content;
        // only width, stroke and space are set here
        public double DelimiterWidth { get; set; } = 0.3;        // width of the bracket, how far its curve bulges
        public double DelimiterPadding { get; set; } = 0.05;     // reach of the bracket above and below its content
        public double DelimiterThickness { get; set; } = 0.06;   // thickness of the stroke
        public double DelimiterSidePadding { get; set; } = 0.05; // space between the bracket and its content

        // the share of the content height a bracket takes, before DelimiterPadding
        // (less than 1, since the box of a digit is taller than the digit)
        public double DelimiterHeightScale { get; set; } = 0.85;


        // === caret ===

        // in em of the slot the caret stands in;
        // the caret stands on the baseline of the slot and reaches the top of the digits
        public double CursorWidth { get; set; } = 0.07;
        public double CursorHeight { get; set; } = 0.71;
        public double CursorShift { get; set; } = -0.04; // moves the caret up; a negative value moves it down
        public double CursorCornerRadius { get; set; } = 0.03;

        // room right of the formula for the half of the caret that stands past its end
        // (kept on every line a caret can stand in, a shown result included, so = does not shift the formula)
        public double CursorTrailingSpace { get; set; } = 0.06;


        // === empty slots ===

        // an empty slot draws a small square, so it can be seen and the caret has a place to stand
        public double PlaceholderSize { get; set; } = 0.5;       // side of the square
        public double PlaceholderThickness { get; set; } = 0.04; // thickness of its outline

        // how far above the baseline the middle of the square sits
        // (0.35 is the middle of a digit)
        public double PlaceholderRaise { get; set; } = 0.35;
    }
}
