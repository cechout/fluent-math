using System;
using System.Collections.Generic;
using System.Globalization;

namespace FluentMath.Models
{
    // the number format of a Casio setup:
    // - Norm1: up to twelve significant digits, over a power of ten from 1e12 up and below 0.01
    // - Norm2: up to twelve significant digits, over a power of ten from 1e12 up and below 1e-9
    // - Fix: a fixed number of decimals, over a power of ten from 1e12 up
    // - Sci: a fixed number of significant digits, always over a power of ten
    //
    // Norm1: 0.005  → 5×10⁻³
    // Norm2: 0.005  → 0.005
    // Fix 2: 1234.5 → 1234.50
    // Sci 3: 1234.5 → 1.23×10³
    public enum NumberNotation
    {
        Norm1,
        Norm2,
        Fix,
        Sci
    }

    public readonly struct NumberFormat
    {
        public const int MaxDigits = 9;

        public NumberNotation Notation { get; }

        // the decimals of Fix or the significant digits of Sci, 0 to MaxDigits; Norm does not read it
        // (Sci 0 is every digit, as on a Casio: 1234.5 → 1.23450000000×10³)
        public int Digits { get; }

        public NumberFormat(NumberNotation notation, int digits = 0)
        {
            Notation = notation;
            Digits = digits;
        }

        public static NumberFormat Default => new NumberFormat(NumberNotation.Norm2);
    }

    public enum DecimalMark
    {
        Region, // whatever the Windows region format uses
        Dot,
        Comma
    }


    // the calculator setup:
    // the settings both calculator pages read, one object for the whole app, since every page has its own view model
    //
    // every setter that changes a value raises Changed, which is what saves it
    // (the converters read DecimalMark and GroupDigits too)
    public sealed class CalculatorSettings
    {
        public event Action? Changed; // raised once per value that actually changed

        // the angle unit; set by the angle key and by the settings page
        private AngleMode _angleMode = AngleMode.Degrees;
        public AngleMode AngleMode { get => _angleMode; set => Set(ref _angleMode, value); }

        // a result opens in its exact form when it has one, as in MathI/MathO on a Casio;
        // off, and for a result without one, it opens as its decimal:
        // on:  1÷4 → 1/4
        // off: 1÷4 → 0.25
        // (an angle opens as °′″ either way)
        private bool _exactFirst = true;
        public bool ExactFirst { get => _exactFirst; set => Set(ref _exactFirst, value); }

        // a fraction opens mixed rather than improper:
        // on:  7÷3 → 2 1/3
        // off: 7÷3 → 7/3
        private bool _mixedFirst;
        public bool MixedFirst { get => _mixedFirst; set => Set(ref _mixedFirst, value); }

        // the S⇔D key passes the recurring decimal on its way to the decimal:
        // on:  7/3 → 2.3̅ → 2.33333333333
        // off: 7/3 → 2.33333333333
        // (a result whose period is too long skips it)
        private bool _recurringDecimals = true;
        public bool RecurringDecimals { get => _recurringDecimals; set => Set(ref _recurringDecimals, value); }

        private NumberFormat _numberFormat = NumberFormat.Default;
        public NumberFormat NumberFormat { get => _numberFormat; set => Set(ref _numberFormat, value); }

        // the engineering result form is written with its decimal prefix:
        // on:  1234 → 1.234k
        // off: 1234 → 1.234×10³
        private bool _usePrefixes;
        public bool UsePrefixes { get => _usePrefixes; set => Set(ref _usePrefixes, value); }

        // a thin gap every three digits of a whole part, on the display, in the history list and in the converters:
        // 1234567 → 1 234 567
        private bool _groupDigits;
        public bool GroupDigits { get => _groupDigits; set => Set(ref _groupDigits, value); }

        private DecimalMark _decimalMark = DecimalMark.Region;
        public DecimalMark DecimalMark { get => _decimalMark; set => Set(ref _decimalMark, value); }

        // the decimal mark as it is drawn;
        // the region is asked on every read, and any mark but a comma counts as a dot
        public string DecimalMarkText => DecimalMark switch
        {
            DecimalMark.Comma => ",",
            DecimalMark.Dot => ".",
            _ => CultureInfo.CurrentCulture.NumberFormat.NumberDecimalSeparator == "," ? "," : "."
        };

        private void Set<T>(ref T field, T value)
        {
            if (EqualityComparer<T>.Default.Equals(field, value)) return;

            field = value;
            Changed?.Invoke();
        }
    }
}
