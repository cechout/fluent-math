using System;
using System.Globalization;

namespace FluentMath.Models.Converters
{
    // the numbers a converter shows, in two steps:
    // Amount and Rate round a value to plain text with a dot, the way the keypad types it, so a line that
    // becomes active can be edited from there; Display then puts in the decimal mark and the grouping
    public static class UnitFormat
    {
        // a measure from here up is written as 1.5e15, like one that would round to nothing
        private const double LargestPlain = 1e15;

        private const int ExtraRateDecimals = 2; // the currency rate line; (more than an amount)
        private const string GroupGap = " "; // thin space

        public static string Amount(double value, bool isMoney, ConverterSettings settings)
        {
            return isMoney
                ? ToDecimals(value, settings.CurrencyDecimals)
                : ToMeasure(value, settings.UnitDecimals);
        }

        public static string Rate(double value, bool isMoney, ConverterSettings settings)
        {
            return isMoney
                ? ToDecimals(value, settings.CurrencyDecimals + ExtraRateDecimals)
                : ToMeasure(value, settings.UnitDecimals);
        }

        // the decimal mark for the dot, and a gap every three digits of the whole part when grouping is on
        public static string Display(string plain, CalculatorSettings settings)
        {
            int end = plain.IndexOfAny(new[] { '.', 'e' });
            if (end < 0) end = plain.Length;

            int start = plain.StartsWith('-') ? 1 : 0;
            string whole = plain.Substring(start, end - start);

            if (settings.GroupDigits)
            {
                for (int i = whole.Length - 3; i > 0; i -= 3)
                    whole = whole.Insert(i, GroupGap);
            }

            return plain.Substring(0, start) + whole + plain.Substring(end).Replace(".", settings.DecimalMarkText);
        }

        private static string ToDecimals(double value, int decimals)
        {
            return value.ToString(Pattern(decimals), CultureInfo.InvariantCulture);
        }

        // the decimals as for money, but a measure that would round to nothing or is too long to write out
        // gets a power of ten, the same decimals on its mantissa, so 1 mm never reads as 0 mi
        private static string ToMeasure(double value, int decimals)
        {
            if (value == 0) return "0";

            string plain = ToDecimals(value, decimals);
            if (plain != "0" && Math.Abs(value) < LargestPlain) return plain;

            string mantissa = value.ToString("E" + decimals, CultureInfo.InvariantCulture);
            int e = mantissa.IndexOf('E');
            string front = mantissa.Substring(0, e);
            if (front.Contains('.')) front = front.TrimEnd('0').TrimEnd('.');
            return front + "e" + int.Parse(mantissa.Substring(e + 1), CultureInfo.InvariantCulture);
        }

        // "0.##" for two decimals; rounds, writes no exponent and drops trailing zeros
        private static string Pattern(int decimals)
        {
            return decimals > 0 ? "0." + new string('#', decimals) : "0";
        }
    }
}
