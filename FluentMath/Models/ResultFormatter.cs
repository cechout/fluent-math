using System;
using System.Collections.Generic;
using System.Globalization;
using System.Numerics;
using System.Text;

namespace FluentMath.Models
{
    // the result formatter:
    // turns a result into what the display shows, in the result form and the number format picked
    //
    // - ToLatex: as LaTeX, which the tests read
    // - ToTokens: as tokens, which the display draws
    // - Write: one number in the number format, which both of them use
    // (a number is rounded to the twelve digits of a Casio first: 0.1+0.2 → 0.3)
    // (InvariantCulture throughout, so the text parses back; the display draws the decimal mark of the settings)
    public static class ResultFormatter
    {
        // === constants ===

        private const int SignificantDigits = 12; // the most digits of a number, as on a Casio

        // from ScientificUpperBound up and below the lower bound of the notation a number gets a power of ten
        private const double ScientificUpperBound = 1e12;
        private const double ScientificLowerBound = 1e-9; // Norm2
        private const double Norm1LowerBound = 1e-2; // Norm1

        private const string PlainNumberFormat = "0.####################"; // room for 1e-9 with twelve digits: 9 decimals + 11 more digits = 20
        private const int MaxRoundingDecimals = 15; // Math.Round takes no more decimals than this
        private const long MaxFractionDenominator = 10000; // of the numeric search; keeps an irrational number out
        private const long MaxFractionNumerator = 10000000000; // of the numeric search; keeps it inside a long

        // the largest number the FACT key takes apart, twelve digits long
        // (a deliberate difference to the Casio, which gives up on a prime factor above 1000)
        private const long MaxFactorised = 999999999999;

        // --- exact forms ---
        // the most characters of a fraction or of the factor of π, as a mixed fraction with sign and separators:
        // 13871 48/89 → 11 characters, shown as a fraction
        // (a Casio takes 10)
        private const int FractionBudget = 12;

        // every factor, denominator and radicand of a form with roots stays below these, as in the Casio manual:
        // 99√2  → 99√2
        // 100√2 → 141.421356237
        private const long MaxFormCoefficient = 100;
        private const long MaxFormRadicand = 1000;

        // the most digits up to the end of the first period, a leading 0 not counted:
        // 1÷17 → 16 digits, shown with its bar
        // 1÷97 → 96 digits, shown as a plain decimal
        private const int MaxRecurringDigits = 16;

        // --- sexagesimal ---
        // the largest angle with a °′″ form is 9999999°59′59″, as on a Casio
        private const long MaxSexagesimalDegrees = 9999999;
        private const long HundredthsPerDegree = 360000; // hundredths of a second: 60 × 60 × 100
        private const long HundredthsPerMinute = 6000; // hundredths of a second: 60 × 100


        // === public formatting ===

        public static string ToLatex(double value)
        {
            return ToLatex(value, NumberFormat.Default);
        }

        public static string ToLatex(double value, NumberFormat format)
        {
            return ToLatex(Write(value, format));
        }

        public static string ToLatex(WrittenDecimal written)
        {
            if (written.Prefix != null) return written.Digits + new PostfixToken(written.Prefix).ToLatex(null!);
            if (written.Exponent is not int exponent) return written.Digits;

            // writes the × with the helper of the input line, so both have the same space around it
            return $"{written.Digits}{LatexHelper.TaggedOperator("\\times")}10^{{{exponent}}}";
        }

        public static string ToLatex(MathValue value, AnswerForm form, bool displayFractions)
        {
            return ToLatex(value, form, displayFractions, NumberFormat.Default);
        }

        // the value in a result form; a form the value does not have falls back to the decimal:
        // 7/3, Improper  → 7/3
        // 7/3, Mixed     → 2 1/3
        // 7/3, Recurring → 2.3 with the bar over the 3
        // 7/3, Decimal   → 2.33333333333
        // (a form with roots or π has no whole part, so Improper and Mixed show the same)
        public static string ToLatex(MathValue value, AnswerForm form, bool displayFractions, NumberFormat format)
        {
            if (form == AnswerForm.Decimal) return ToLatex(value.Value, format);

            string command = displayFractions ? "dfrac" : "frac";

            if (form == AnswerForm.Recurring)
            {
                if (!TryRecurring(value, out string leading, out string period)) return ToLatex(value.Value, format);
                return $"{leading}\\overline{{{period}}}";
            }

            if (form == AnswerForm.Sexagesimal)
            {
                if (!TrySexagesimal(value.Value, out bool negative, out long degrees, out long minutes, out string seconds))
                {
                    return ToLatex(value.Value, format);
                }

                string sign = negative ? "-" : "";
                return $"{sign}{degrees.ToString(CultureInfo.InvariantCulture)}{MarkerLatex("degrees")}"
                    + $"{minutes.ToString(CultureInfo.InvariantCulture)}{MarkerLatex("minutes")}{seconds}{MarkerLatex("seconds")}";
            }

            if (!TryFraction(value, out long numerator, out long denominator))
            {
                return ExactFormLatex(value.Exact, command) ?? ToLatex(value.Value, format);
            }

            if (form == AnswerForm.Improper) return FractionLatex(command, numerator, denominator);

            long whole = numerator / denominator;
            if (whole == 0) return FractionLatex(command, numerator, denominator);

            // the whole part carries the sign, the rest is written without it:
            // −7/3 → −2 1/3
            long remainder = Math.Abs(numerator % denominator);
            return $"{whole.ToString(CultureInfo.InvariantCulture)}{FractionLatex(command, remainder, denominator)}";
        }

        private static string FractionLatex(string command, long numerator, long denominator)
        {
            string top = numerator.ToString(CultureInfo.InvariantCulture);
            string bottom = denominator.ToString(CultureInfo.InvariantCulture);

            return $"\\{command}{{{top}}}{{{bottom}}}";
        }

        // the value rounded as ToLatex does it, in plain digits, never with a power of ten:
        // 1e15 → 1000000000000000
        public static string ToPlainString(double value)
        {
            double rounded = RoundToSignificantDigits(value, SignificantDigits);
            if (rounded == 0) return "0"; // also −0, which would print as -0

            return rounded.ToString(PlainNumberFormat, CultureInfo.InvariantCulture);
        }

        public static string ToLatex(EvaluationResult result, AnswerForm form, bool displayFractions)
        {
            return ToLatex(result, form, displayFractions, NumberFormat.Default);
        }

        // the whole result in a result form:
        // - single value: in that form
        // - pair: both values with their names, Q=3, R=2
        // - PrimeFactors: 360 → 2³×3²×5
        public static string ToLatex(EvaluationResult result, AnswerForm form, bool displayFractions, NumberFormat format)
        {
            if (form == AnswerForm.PrimeFactors && TryPrimeFactors(result.Value, out List<(long Prime, int Exponent)> factors))
            {
                return PrimeFactorLatex(factors);
            }

            if (result.Kind == ResultKind.Single) return ToLatex(result.FirstValue, form, displayFractions, format);

            (string first, string second) = PairNames(result.Kind);
            return $"{first}={ToLatex(result.FirstValue, form, displayFractions, format)}{PairSeparator}"
                + $"{second}={ToLatex(result.SecondValue, form, displayFractions, format)}";
        }

        private static string PrimeFactorLatex(List<(long Prime, int Exponent)> factors)
        {
            if (factors.Count == 0) return "1";

            List<string> parts = new List<string>();
            foreach ((long prime, int exponent) in factors)
            {
                string text = prime.ToString(CultureInfo.InvariantCulture);
                parts.Add(exponent == 1 ? text : $"{text}^{{{exponent.ToString(CultureInfo.InvariantCulture)}}}");
            }

            return string.Join(LatexHelper.TaggedOperator("\\times"), parts);
        }

        // the error as a Casio words it
        public static string ErrorToText(EvaluationError error)
        {
            if (error == EvaluationError.Syntax) return "Syntax ERROR";
            if (error == EvaluationError.Argument) return "Argument ERROR";
            if (error == EvaluationError.TimeOut) return "Time Out";

            return "Math ERROR";
        }

        public static string ErrorToLatex(EvaluationError error)
        {
            return $"\\text{{{ErrorToText(error)}}}";
        }


        // === results as tokens ===

        public static List<MathToken> ToTokens(EvaluationResult result, AnswerForm form, bool displayFractions)
        {
            return ToTokens(result, form, displayFractions, NumberFormat.Default);
        }

        // the whole result as the tokens the display draws
        // (mirrors ToLatex arm for arm; a change to one belongs in both)
        public static List<MathToken> ToTokens(EvaluationResult result, AnswerForm form, bool displayFractions, NumberFormat format)
        {
            if (form == AnswerForm.PrimeFactors && TryPrimeFactors(result.Value, out List<(long Prime, int Exponent)> factors))
            {
                return PrimeFactorTokens(factors);
            }

            if (result.Kind == ResultKind.Single) return ToTokens(result.FirstValue, form, displayFractions, format);

            // the names go in as digit tokens, so they are drawn as plain text
            (string first, string second) = PairNames(result.Kind);

            List<MathToken> tokens = DigitTokens(first + "=");
            tokens.AddRange(ToTokens(result.FirstValue, form, displayFractions, format));
            tokens.AddRange(DigitTokens(PairSeparator + second + "="));
            tokens.AddRange(ToTokens(result.SecondValue, form, displayFractions, format));

            return tokens;
        }

        public static List<MathToken> ToTokens(MathValue value, AnswerForm form, bool displayFractions)
        {
            return ToTokens(value, form, displayFractions, NumberFormat.Default);
        }

        public static List<MathToken> ToTokens(MathValue value, AnswerForm form, bool displayFractions, NumberFormat format)
        {
            if (form == AnswerForm.Decimal) return ToTokens(value.Value, format);

            // the digits before the period, then the period as the token that draws the bar
            if (form == AnswerForm.Recurring)
            {
                if (!TryRecurring(value, out string leading, out string period)) return ToTokens(value.Value, format);

                List<MathToken> recurring = DigitTokens(leading);
                recurring.Add(new RecurringToken(period));

                return recurring;
            }

            if (form == AnswerForm.Sexagesimal) return SexagesimalTokens(value.Value, asInput: false) ?? ToTokens(value.Value, format);

            if (TryFraction(value, out long numerator, out long denominator))
            {
                long whole = form == AnswerForm.Mixed ? numerator / denominator : 0;
                if (whole == 0) return new List<MathToken> { FractionTokens(numerator, denominator) };

                // the whole part carries the sign:
                // −7/3 → −2 1/3
                // (the structure the mixed fraction key types, so a result carried on is what was drawn)
                MixedFractionToken mixed = new MixedFractionToken();
                mixed.WholeTokens.AddRange(DigitTokens(whole.ToString(CultureInfo.InvariantCulture)));
                mixed.NumeratorTokens.AddRange(DigitTokens(Math.Abs(numerator % denominator).ToString(CultureInfo.InvariantCulture)));
                mixed.DenominatorTokens.AddRange(DigitTokens(denominator.ToString(CultureInfo.InvariantCulture)));

                return new List<MathToken> { mixed };
            }

            return ExactFormTokens(value, asInput: false) ?? ToTokens(value.Value, format);
        }

        public static List<MathToken> ToTokens(double value)
        {
            return ToTokens(value, NumberFormat.Default);
        }

        public static List<MathToken> ToTokens(double value, NumberFormat format)
        {
            return ToTokens(Write(value, format));
        }

        public static List<MathToken> ToTokens(WrittenDecimal written)
        {
            List<MathToken> tokens = DigitTokens(written.Digits);

            if (written.Prefix != null)
            {
                tokens.Add(new PostfixToken(written.Prefix));
                return tokens;
            }

            if (written.Exponent is not int exponent) return tokens;

            // writes the power of ten as the EXP key types it, so a result carried on is a typed formula:
            // 1.5e20 → 1.5 × 10²⁰
            tokens.Add(new MathToken(TokenType.Operator, "*"));

            PowerToken power = new PowerToken();
            power.BaseTokens.AddRange(DigitTokens("10"));
            power.ExponentTokens.AddRange(DigitTokens(exponent.ToString(CultureInfo.InvariantCulture)));
            tokens.Add(power);

            return tokens;
        }

        private static FractionToken FractionTokens(long numerator, long denominator)
        {
            FractionToken fraction = new FractionToken();
            fraction.NumeratorTokens.AddRange(DigitTokens(numerator.ToString(CultureInfo.InvariantCulture)));
            fraction.DenominatorTokens.AddRange(DigitTokens(denominator.ToString(CultureInfo.InvariantCulture)));

            return fraction;
        }

        // the text as one digit token per character, with the real minus:
        // -12 → −, 1, 2
        // (the minus is part of the number; as an operator it would get the space of one)
        private static List<MathToken> DigitTokens(string text)
        {
            List<MathToken> tokens = new List<MathToken>();
            foreach (char character in text)
            {
                tokens.Add(new MathToken(TokenType.Number, character == '-' ? "−" : character.ToString()));
            }

            return tokens;
        }


        // === pairs ===

        // between the two values of a pair:
        // Q=3, R=2
        // (drawn as a semicolon while the decimal mark is a comma)
        private const string PairSeparator = ", ";

        // the names of the two values, as on a Casio
        private static (string First, string Second) PairNames(ResultKind kind)
        {
            return kind switch
            {
                ResultKind.QuotientRemainder => ("Q", "R"),
                ResultKind.Polar => ("r", "θ"),
                _ => ("x", "y")
            };
        }


        // === number formats ===

        // the value in a number format:
        // 1234.5 → 1234.5     in Norm1
        // 1234.5 → 1234.50    in Fix 2
        // 1234.5 → 1.23×10³   in Sci 3
        public static WrittenDecimal Write(double value, NumberFormat format)
        {
            if (!double.IsFinite(value)) return new WrittenDecimal(ToPlainString(value));

            return format.Notation switch
            {
                NumberNotation.Fix => WriteFixed(value, format.Digits),
                NumberNotation.Sci => WriteScientific(value, SciDigits(format)),
                NumberNotation.Norm1 => WriteNormal(value, Norm1LowerBound),
                _ => WriteNormal(value, ScientificLowerBound)
            };
        }

        // the value rounded as the number format writes it
        public static double RoundToFormat(double value, NumberFormat format)
        {
            if (!double.IsFinite(value)) return value;

            return Write(value, format).Value;
        }

        // up to twelve digits, with a power of ten outside of the bounds:
        // 0.005 → 5×10⁻³ in Norm1
        // 0.005 → 0.005  in Norm2
        // (the rounded value decides, so 999999999999.9 → 1×10¹², not thirteen digits)
        private static WrittenDecimal WriteNormal(double value, double lowerBound)
        {
            double rounded = RoundToSignificantDigits(value, SignificantDigits);
            double absolute = Math.Abs(rounded);

            if (rounded != 0 && (absolute >= ScientificUpperBound || absolute < lowerBound))
            {
                (string mantissa, int exponent) = SplitScientific(value);
                return new WrittenDecimal(mantissa, exponent);
            }

            return new WrittenDecimal(ToPlainString(value));
        }

        // exactly this many decimals, over a power of ten from 1e12 up:
        // 2     → 2.00       with 2 decimals
        // 5e20  → 5.00×10²⁰  with 2 decimals
        // (a negative number that rounds to 0 keeps its minus)
        private static WrittenDecimal WriteFixed(double value, int decimals)
        {
            (decimal mantissa, int exponent) = Decompose(value);
            if (exponent >= 12) return WriteScientific(value, decimals + 1);

            // takes a number far below the last decimal as 0, since scaling it would leave the range of a decimal
            decimal plain = exponent < -decimals - 1 ? 0m : Scale(mantissa, exponent);
            decimal rounded = Math.Round(plain, decimals, MidpointRounding.AwayFromZero);

            if (Math.Abs(rounded) >= 1e12m) return WriteScientific(value, decimals + 1);

            return new WrittenDecimal(Signed(Math.Abs(rounded).ToString("F" + decimals, CultureInfo.InvariantCulture), value));
        }

        // exactly this many significant digits, always over a power of ten:
        // 1234 → 1.23×10³ with 3 digits
        private static WrittenDecimal WriteScientific(double value, int significant)
        {
            (decimal mantissa, int exponent) = Decompose(value);

            decimal rounded = Math.Round(mantissa, significant - 1, MidpointRounding.AwayFromZero);
            if (Math.Abs(rounded) >= 10)
            {
                rounded /= 10;
                exponent++;
            }

            string digits = Math.Abs(rounded).ToString("F" + (significant - 1), CultureInfo.InvariantCulture);
            return new WrittenDecimal(Signed(digits, value), exponent);
        }

        // the digits of Sci; 0 stands for all twelve, as on a Casio
        private static int SciDigits(NumberFormat format)
        {
            return format.Digits == 0 ? SignificantDigits : format.Digits;
        }

        private static string Signed(string digits, double value)
        {
            return value < 0 ? "-" + digits : digits;
        }

        // the value as a mantissa from 1 to below 10 and its power of ten:
        // 1234 → 1.234 and 3
        // (read off the fifteen digits a Casio holds, so 2.675 is exact and rounds to 2.68)
        private static (decimal Mantissa, int Exponent) Decompose(double value)
        {
            string text = value.ToString("E14", CultureInfo.InvariantCulture);
            int split = text.IndexOf('E');

            decimal mantissa = decimal.Parse(text.Substring(0, split), NumberStyles.Float, CultureInfo.InvariantCulture);
            int exponent = int.Parse(text.Substring(split + 1), NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture);

            return (mantissa, exponent);
        }

        // the value times the power of ten
        private static decimal Scale(decimal value, int exponent)
        {
            for (int step = 0; step < exponent; step++) value *= 10;
            for (int step = 0; step > exponent; step--) value /= 10;

            return value;
        }


        // === engineering ===

        // the power of ten of a first press of the ENG key;
        // the largest multiple of 3 that leaves a digit before the point:
        // 12345  → 3,  written 12.345×10³
        // 0.0123 → −3, written 12.3×10⁻³
        public static int EngineeringExponent(double value)
        {
            double rounded = RoundToSignificantDigits(value, SignificantDigits);
            if (rounded == 0 || !double.IsFinite(rounded)) return 0;

            int magnitude = Decompose(rounded).Exponent;
            return (int)Math.Floor(magnitude / 3.0) * 3;
        }

        // whether the ENG key can write the value over this power of ten;
        // the mantissa has to stay from 1e-9 to below 1e12, where both ENG keys stop
        public static bool CanWriteEngineering(double value, int exponent)
        {
            double rounded = RoundToSignificantDigits(value, SignificantDigits);
            if (rounded == 0 || !double.IsFinite(rounded)) return false;

            int magnitude = Decompose(rounded).Exponent - exponent;
            return magnitude >= -9 && magnitude < 12;
        }

        // the value over this power of ten, with the mantissa in the number format:
        // 1234 → 1.234×10³  over 3
        // 1234 → 1.234k     over 3 with prefixes
        // 1234 → 1234×10⁰   over 0
        // 1234 → 1234       over 0 with prefixes
        public static WrittenDecimal Engineering(double value, int exponent, NumberFormat format, bool usePrefixes)
        {
            (decimal mantissa, int magnitude) = Decompose(value);
            int shift = magnitude - exponent;

            int decimals = format.Notation switch
            {
                NumberNotation.Fix => format.Digits,
                NumberNotation.Sci => SciDigits(format) - 1 - shift,
                _ => SignificantDigits - 1 - shift
            };

            decimal rounded = Math.Abs(RoundDecimal(Scale(mantissa, shift), decimals));
            string digits = format.Notation == NumberNotation.Norm1 || format.Notation == NumberNotation.Norm2
                ? rounded.ToString(PlainNumberFormat, CultureInfo.InvariantCulture)
                : rounded.ToString("F" + Math.Max(0, decimals), CultureInfo.InvariantCulture);

            digits = Signed(digits, value);

            if (!usePrefixes) return new WrittenDecimal(digits, exponent);
            if (exponent == 0) return new WrittenDecimal(digits);

            string? prefix = PostfixToken.PrefixFor(exponent);
            return prefix == null ? new WrittenDecimal(digits, exponent) : new WrittenDecimal(digits, exponent, prefix);
        }

        // rounds to this many decimals; a negative number of them rounds before the point:
        // 1234 → 1230 with −1
        private static decimal RoundDecimal(decimal value, int decimals)
        {
            if (decimals >= 0) return Math.Round(value, Math.Min(decimals, 28), MidpointRounding.AwayFromZero);

            decimal unit = Scale(1m, -decimals);
            return Math.Round(value / unit, 0, MidpointRounding.AwayFromZero) * unit;
        }


        // === prime factors ===

        // takes a whole number from 1 to MaxFactorised apart, the smallest prime first:
        // 360 → 2³, 3², 5¹
        // 1   → an empty list
        // 2.5 → false
        public static bool TryPrimeFactors(double value, out List<(long Prime, int Exponent)> factors)
        {
            factors = new List<(long Prime, int Exponent)>();

            if (double.IsNaN(value) || double.IsInfinity(value)) return false;

            double shown = RoundToSignificantDigits(value, SignificantDigits);
            if (shown < 1 || shown > MaxFactorised || shown != Math.Floor(shown)) return false;

            long remaining = (long)shown;
            for (long divisor = 2; divisor * divisor <= remaining; divisor++)
            {
                int exponent = 0;
                while (remaining % divisor == 0)
                {
                    remaining /= divisor;
                    exponent++;
                }

                if (exponent > 0) factors.Add((divisor, exponent));
            }

            // takes what is left as the last prime, since it has no divisor up to its square root
            if (remaining > 1) factors.Add((remaining, 1));

            return true;
        }

        // the factors as powers with × between them, so a result carried on is a typed formula
        public static List<MathToken> PrimeFactorTokens(List<(long Prime, int Exponent)> factors)
        {
            if (factors.Count == 0) return DigitTokens("1");

            List<MathToken> tokens = new List<MathToken>();
            foreach ((long prime, int exponent) in factors)
            {
                if (tokens.Count > 0) tokens.Add(new MathToken(TokenType.Operator, "*"));

                string text = prime.ToString(CultureInfo.InvariantCulture);
                if (exponent == 1)
                {
                    tokens.AddRange(DigitTokens(text));
                    continue;
                }

                PowerToken power = new PowerToken();
                power.BaseTokens.AddRange(DigitTokens(text));
                power.ExponentTokens.AddRange(DigitTokens(exponent.ToString(CultureInfo.InvariantCulture)));
                tokens.Add(power);
            }

            return tokens;
        }


        // === exact forms ===

        // the fraction a value is shown as, from its exact value or from TryToFraction without one:
        // 0.75          → 3/4
        // 1÷12345       → 1/12345
        // 4             → false, a whole number
        // √2            → false, no fraction
        // 1÷12345678912 → false, longer than FractionBudget
        public static bool TryFraction(MathValue value, out long numerator, out long denominator)
        {
            numerator = 0;
            denominator = 1;

            if (value.Exact != null)
            {
                if (!value.Exact.TryGetRational(out Rational rational) || rational.IsInteger) return false;
                if (MixedLength(rational.Numerator, rational.Denominator) > FractionBudget) return false;

                numerator = (long)rational.Numerator;
                denominator = (long)rational.Denominator;
                return true;
            }

            if (!TryToFraction(value.Value, out numerator, out denominator) || denominator <= 1) return false;

            return MixedLength(numerator, denominator) <= FractionBudget;
        }

        // whether the value is a fraction or has a form with roots or π
        public static bool HasExactForm(MathValue value)
        {
            return HasFractionForm(value) || TryPiForm(value.Exact, out _, out _) || TryRootForm(value.Exact, out _, out _);
        }

        // whether the value is shown as a fraction; false for a whole number
        public static bool HasFractionForm(MathValue value)
        {
            return TryFraction(value, out _, out _);
        }

        // whether the value has a mixed fraction, which takes a whole part:
        // 7/3 → true
        // 2/3 → false
        public static bool HasMixedForm(MathValue value)
        {
            if (!TryFraction(value, out long numerator, out long denominator)) return false;

            return Math.Abs(numerator) > denominator;
        }

        public static bool HasRecurringForm(MathValue value)
        {
            return TryRecurring(value, out _, out _);
        }

        // the characters of the value as a mixed fraction, with sign and separators:
        // −7/3 → −2 1/3, 6 characters
        private static int MixedLength(BigInteger numerator, BigInteger denominator)
        {
            BigInteger magnitude = BigInteger.Abs(numerator);
            BigInteger whole = magnitude / denominator;
            BigInteger rest = magnitude % denominator;

            int length = numerator.Sign < 0 ? 1 : 0;
            if (rest.IsZero) return length + DigitCount(whole);

            length += DigitCount(rest) + 1 + DigitCount(denominator);
            if (!whole.IsZero) length += DigitCount(whole) + 1;

            return length;
        }

        private static int DigitCount(BigInteger value)
        {
            return BigInteger.Abs(value).ToString(CultureInfo.InvariantCulture).Length;
        }


        // === recurring decimals ===

        // the recurring decimal of a fraction, split before its period:
        // 7/3  → 2. and 3
        // 5/12 → 0.41 and 6
        // 1/4  → false, the decimal ends
        // (false for a period that ends past MaxRecurringDigits)
        public static bool TryRecurring(MathValue value, out string leading, out string period)
        {
            leading = "";
            period = "";

            if (!TryFraction(value, out long numerator, out long denominator)) return false;

            long magnitude = Math.Abs(numerator);
            long whole = magnitude / denominator;
            long remainder = magnitude % denominator;
            int wholeDigits = whole == 0 ? 0 : whole.ToString(CultureInfo.InvariantCulture).Length;

            StringBuilder digits = new StringBuilder();
            Dictionary<long, int> seen = new Dictionary<long, int>();

            // divides digit by digit until a remainder comes back, from which on the digits repeat
            while (remainder != 0)
            {
                if (seen.TryGetValue(remainder, out int start))
                {
                    string sign = numerator < 0 ? "-" : "";
                    leading = sign + whole.ToString(CultureInfo.InvariantCulture) + "." + digits.ToString(0, start);
                    period = digits.ToString(start, digits.Length - start);
                    return true;
                }

                if (wholeDigits + digits.Length >= MaxRecurringDigits) return false;

                seen[remainder] = digits.Length;
                remainder *= 10;
                digits.Append((char)('0' + remainder / denominator));
                remainder %= denominator;
            }

            return false;
        }


        // === sexagesimal ===

        // the value in degrees, minutes and seconds, the seconds to two decimals:
        // 2.5    → 2°30′0″
        // 2.2583 → 2°15′29.88″
        // (a negative value that rounds to 0 keeps its minus)
        public static bool TrySexagesimal(double value, out bool negative, out long degrees, out long minutes, out string seconds)
        {
            negative = value < 0;
            degrees = 0;
            minutes = 0;
            seconds = "0";

            if (!double.IsFinite(value) || Math.Abs(value) >= MaxSexagesimalDegrees + 1) return false;

            (decimal mantissa, int exponent) = Decompose(value);
            long hundredths = (long)Math.Round(Math.Abs(Scale(mantissa, exponent)) * HundredthsPerDegree, MidpointRounding.AwayFromZero);

            degrees = hundredths / HundredthsPerDegree;
            if (degrees > MaxSexagesimalDegrees) return false;

            minutes = hundredths % HundredthsPerDegree / HundredthsPerMinute;
            seconds = (hundredths % HundredthsPerMinute / 100m).ToString("0.##", CultureInfo.InvariantCulture);
            return true;
        }

        public static bool HasSexagesimalForm(double value)
        {
            return TrySexagesimal(value, out _, out _, out _, out _);
        }

        // the °′″ form as the tokens its keys type, so a result carried on is an angle again
        // (asInput: a leading minus is the sign, not part of the number, see LeadingSign)
        public static List<MathToken>? SexagesimalTokens(double value, bool asInput)
        {
            if (!TrySexagesimal(value, out bool negative, out long degrees, out long minutes, out string seconds)) return null;

            List<MathToken> tokens = LeadingSign(negative, asInput);
            tokens.AddRange(DigitTokens(degrees.ToString(CultureInfo.InvariantCulture)));
            tokens.Add(new PostfixToken("degrees"));
            tokens.AddRange(DigitTokens(minutes.ToString(CultureInfo.InvariantCulture)));
            tokens.Add(new PostfixToken("minutes"));
            tokens.AddRange(DigitTokens(seconds));
            tokens.Add(new PostfixToken("seconds"));

            return tokens;
        }

        private static string MarkerLatex(string kind)
        {
            return new PostfixToken(kind).ToLatex(null!);
        }


        // === roots and π ===

        // the exact form with roots or π as LaTeX; null for a value outside of the Casio ranges:
        // sin(15)   → (√6−√2)/4
        // 5+√24     → 5+2√6
        // sin⁻¹(0.5) → (1/6)π in radians
        private static string? ExactFormLatex(ExactValue? exact, string command)
        {
            if (TryPiForm(exact, out long piNumerator, out long piDenominator))
            {
                string sign = piNumerator < 0 ? "-" : "";
                long magnitude = Math.Abs(piNumerator);

                if (piDenominator > 1) return $"{sign}{FractionLatex(command, magnitude, piDenominator)}\\pi";
                return magnitude == 1 ? $"{sign}\\pi" : $"{sign}{magnitude.ToString(CultureInfo.InvariantCulture)}\\pi";
            }

            if (!TryRootForm(exact, out List<(long Coefficient, long Radicand)> terms, out long denominator)) return null;

            if (denominator == 1) return TermsLatex(terms);

            string bottom = denominator.ToString(CultureInfo.InvariantCulture);

            // a single term keeps its sign in front of the bar, two keep theirs inside it
            if (terms.Count == 1 && terms[0].Coefficient < 0)
            {
                return $"-\\{command}{{{TermsLatex(new List<(long, long)> { (-terms[0].Coefficient, terms[0].Radicand) })}}}{{{bottom}}}";
            }

            return $"\\{command}{{{TermsLatex(terms)}}}{{{bottom}}}";
        }

        private static string TermsLatex(List<(long Coefficient, long Radicand)> terms)
        {
            StringBuilder latex = new StringBuilder();

            foreach ((long coefficient, long radicand) in terms)
            {
                if (coefficient < 0) latex.Append('-');
                else if (latex.Length > 0) latex.Append('+');

                long magnitude = Math.Abs(coefficient);
                if (magnitude != 1 || radicand == 1) latex.Append(magnitude.ToString(CultureInfo.InvariantCulture));
                if (radicand != 1) latex.Append($"\\sqrt{{{radicand.ToString(CultureInfo.InvariantCulture)}}}");
            }

            return latex.ToString();
        }

        // the exact form with roots or π as tokens that evaluate back to it exactly
        // (asInput: a leading minus is the sign, not part of the number, see LeadingSign)
        // (mirrors ExactFormLatex; a change to one belongs in both)
        public static List<MathToken>? ExactFormTokens(MathValue value, bool asInput)
        {
            if (TryPiForm(value.Exact, out long piNumerator, out long piDenominator))
            {
                List<MathToken> pi = LeadingSign(piNumerator < 0, asInput);
                long magnitude = Math.Abs(piNumerator);

                if (piDenominator > 1) pi.Add(FractionTokens(magnitude, piDenominator));
                else if (magnitude != 1) pi.AddRange(DigitTokens(magnitude.ToString(CultureInfo.InvariantCulture)));

                pi.Add(new ConstantToken("pi"));
                return pi;
            }

            if (!TryRootForm(value.Exact, out List<(long Coefficient, long Radicand)> terms, out long denominator)) return null;

            if (denominator == 1) return TermTokens(terms, asInput);

            FractionToken fraction = new FractionToken();
            fraction.DenominatorTokens.AddRange(DigitTokens(denominator.ToString(CultureInfo.InvariantCulture)));

            // a single term keeps its sign in front of the bar, two keep theirs inside it
            if (terms.Count == 1 && terms[0].Coefficient < 0)
            {
                fraction.NumeratorTokens.AddRange(TermTokens(new List<(long, long)> { (-terms[0].Coefficient, terms[0].Radicand) }, asInput));

                List<MathToken> negative = LeadingSign(true, asInput);
                negative.Add(fraction);
                return negative;
            }

            fraction.NumeratorTokens.AddRange(TermTokens(terms, asInput));
            return new List<MathToken> { fraction };
        }

        private static List<MathToken> TermTokens(List<(long Coefficient, long Radicand)> terms, bool asInput)
        {
            List<MathToken> tokens = new List<MathToken>();

            foreach ((long coefficient, long radicand) in terms)
            {
                if (tokens.Count == 0) tokens.AddRange(LeadingSign(coefficient < 0, asInput));
                else tokens.Add(new MathToken(TokenType.Operator, coefficient < 0 ? "-" : "+"));

                long magnitude = Math.Abs(coefficient);
                if (magnitude != 1 || radicand == 1) tokens.AddRange(DigitTokens(magnitude.ToString(CultureInfo.InvariantCulture)));

                if (radicand == 1) continue;

                RootToken root = new RootToken();
                root.RadicandTokens.AddRange(DigitTokens(radicand.ToString(CultureInfo.InvariantCulture)));
                tokens.Add(root);
            }

            return tokens;
        }

        // the minus in front of a whole form:
        // - drawn: part of the number
        // - asInput: the sign, which the evaluator reads
        private static List<MathToken> LeadingSign(bool negative, bool asInput)
        {
            if (!negative) return new List<MathToken>();
            if (asInput) return new List<MathToken> { new MathToken(TokenType.Operator, "-") };

            return DigitTokens("-");
        }

        // the value as a factor of π; false without π or past FractionBudget:
        // π÷6 → 1 and 6
        private static bool TryPiForm(ExactValue? exact, out long numerator, out long denominator)
        {
            numerator = 0;
            denominator = 1;

            if (exact == null || !exact.TimesPi) return false;

            Rational coefficient = exact.Terms[0].Coefficient;
            if (MixedLength(coefficient.Numerator, coefficient.Denominator) > FractionBudget) return false;

            numerator = (long)coefficient.Numerator;
            denominator = (long)coefficient.Denominator;
            return true;
        }

        // the terms with roots over one denominator, every factor whole; false outside of the Casio ranges:
        // √6/4−√2/4 → 1√6 and −1√2 over 4
        private static bool TryRootForm(ExactValue? exact, out List<(long Coefficient, long Radicand)> terms,
            out long denominator)
        {
            terms = new List<(long Coefficient, long Radicand)>();
            denominator = 1;

            if (exact == null || exact.TimesPi || exact.IsRational) return false;

            BigInteger common = BigInteger.One;
            foreach (SurdTerm term in exact.Terms)
            {
                BigInteger termDenominator = term.Coefficient.Denominator;
                common = common * termDenominator / BigInteger.GreatestCommonDivisor(common, termDenominator);
            }

            if (common >= MaxFormCoefficient) return false;

            foreach (SurdTerm term in exact.Terms)
            {
                BigInteger coefficient = term.Coefficient.Numerator * (common / term.Coefficient.Denominator);
                if (BigInteger.Abs(coefficient) >= MaxFormCoefficient || term.Radicand >= MaxFormRadicand) return false;

                terms.Add(((long)coefficient, term.Radicand));
            }

            denominator = (long)common;
            return true;
        }


        // === fractions ===

        // the simplest fraction with the twelve digits of the value, by continued fractions:
        // 0.333333333333 → 1/3
        // (only for a value without an exact one; MaxFractionDenominator keeps an irrational number out)
        public static bool TryToFraction(double value, out long numerator, out long denominator)
        {
            numerator = 0;
            denominator = 1;

            if (double.IsNaN(value) || double.IsInfinity(value)) return false;

            double rounded = RoundToSignificantDigits(value, SignificantDigits);
            if (Math.Abs(rounded) >= MaxFractionNumerator) return false;

            long sign = rounded < 0 ? -1 : 1;
            double remaining = Math.Abs(rounded);

            // keeps the last two fractions of the expansion, which are all the next one needs
            long previousNumerator = 1;
            long currentNumerator = (long)Math.Floor(remaining);
            long previousDenominator = 0;
            long currentDenominator = 1;

            for (int step = 0; step < 32; step++)
            {
                if (currentNumerator > MaxFractionNumerator) break;

                double fraction = remaining - Math.Floor(remaining);
                if (fraction < 1e-15) break; // a whole number is left, so the fraction is exact

                remaining = 1.0 / fraction;

                // stops at a term past the limit, since it gives a denominator past it
                // (keeps the product inside a long)
                long term = (long)Math.Floor(remaining);
                if (term > MaxFractionDenominator) break;

                long nextNumerator = term * currentNumerator + previousNumerator;
                long nextDenominator = term * currentDenominator + previousDenominator;
                if (nextDenominator > MaxFractionDenominator) break;

                previousNumerator = currentNumerator;
                currentNumerator = nextNumerator;
                previousDenominator = currentDenominator;
                currentDenominator = nextDenominator;
            }

            if (currentDenominator <= 0) return false;

            // takes the fraction only when it shows the same twelve digits as the value
            double candidate = (double)currentNumerator / currentDenominator;
            if (RoundToSignificantDigits(candidate, SignificantDigits) != Math.Abs(rounded)) return false;

            numerator = sign * currentNumerator;
            denominator = currentDenominator;
            return true;
        }


        // === helpers ===

        // the value as a rounded mantissa and its power of ten:
        // 1.5e20 → 1.5 and 20
        private static (string Mantissa, int Exponent) SplitScientific(double value)
        {
            int exponent = (int)Math.Floor(Math.Log10(Math.Abs(value)));
            double mantissa = RoundToSignificantDigits(value / Math.Pow(10, exponent), SignificantDigits);

            // a mantissa rounded up to 10 moves to the next power:
            // 9.9999999999999e15 → 1 and 16
            if (Math.Abs(mantissa) >= 10)
            {
                mantissa /= 10;
                exponent++;
            }

            return (mantissa.ToString(PlainNumberFormat, CultureInfo.InvariantCulture), exponent);
        }

        // rounds to a number of significant digits, halves away from 0:
        // 1234.56 → 1235   with 4 digits
        // 123456  → 123500 with 4 digits
        public static double RoundToSignificantDigits(double value, int digits)
        {
            if (value == 0 || double.IsNaN(value) || double.IsInfinity(value)) return value;

            int magnitude = (int)Math.Floor(Math.Log10(Math.Abs(value)));
            int decimals = digits - 1 - magnitude;

            // rounds before the point on the scaled down value, since Math.Round takes no negative decimals
            if (decimals < 0)
            {
                double scale = Math.Pow(10, -decimals);
                return Math.Round(value / scale, MidpointRounding.AwayFromZero) * scale;
            }

            if (decimals <= MaxRoundingDecimals) return Math.Round(value, decimals, MidpointRounding.AwayFromZero);

            // rounds the mantissa of a small number, which needs more decimals than Math.Round takes
            double unit = Math.Pow(10, magnitude);
            return Math.Round(value / unit, digits - 1, MidpointRounding.AwayFromZero) * unit;
        }
    }


    // one number as the display writes it: its digits, then a power of ten, a decimal prefix or nothing
    // 1.5×10³ → Digits "1.5", Exponent 3
    // 1.5k    → Digits "1.5", Exponent 3, Prefix "kilo"
    public readonly struct WrittenDecimal
    {
        public string Digits { get; } // a negative number begins with a plain hyphen
        public int? Exponent { get; } // null without a power of ten
        public string? Prefix { get; } // written for the power of ten, by its postfix name

        public WrittenDecimal(string digits, int? exponent = null, string? prefix = null)
        {
            Digits = digits;
            Exponent = exponent;
            Prefix = prefix;
        }

        public double Value
        {
            get
            {
                string text = Exponent is int exponent
                    ? Digits + "E" + exponent.ToString(CultureInfo.InvariantCulture)
                    : Digits;

                return double.Parse(text, NumberStyles.Float, CultureInfo.InvariantCulture);
            }
        }
    }
}
