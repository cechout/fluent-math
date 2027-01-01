using System;
using System.Globalization;

namespace FluentMath.Models.Converters
{
    // the numbers a converter shows, in two steps:
    // 1. Amount and Rate round a value to plain text with a dot, as the keypad types it
    // 2. Display puts in the decimal mark and the digit grouping
    //
    // 1234.567 as money → "1234.57" → "1 234,57" (decimal comma, grouping on)
    //
    // an amount line that becomes active is edited from the plain text of step 1
    public static class UnitFormat
    {
        private const double LargestPlain = 1e15; // a measure from here up is written over a power of ten (see ToMeasure)
        private const int ExtraRateDecimals = 2; // how many more the rate of a currency has than an amount (amount 1.08, rate 1.0842)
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

        // the plain text as an amount line shows it:
        // the decimal mark for the dot, and a gap every three digits of the whole part while GroupDigits is on:
        // "1234567.5" → "1 234 567,5"
        // "1.5e15"    → "1,5e15"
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

        // rounds a measure:
        // - by default: to its decimals, as money
        // - one that would round to nothing or reaches LargestPlain: over a power of ten, the mantissa to its decimals
        //
        // 1 in in ft, 4 decimals → "0.0833"
        // 1 mm in mi, 4 decimals → "6.2137e-7", not "0"
        // 1.5×10¹⁵, 4 decimals   → "1.5e15"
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

        // the format string for that many decimals;
        // it rounds, writes no exponent and drops trailing zeros:
        // 2 decimals → "0.##" (1.499 → "1.5")
        // 0 decimals → "0"
        private static string Pattern(int decimals)
        {
            return decimals > 0 ? "0." + new string('#', decimals) : "0";
        }
    }
}
