using System;
using System.Collections.Generic;

namespace FluentMath.Models.Converters
{
    // the converter setup:
    // how many decimals the converters show, one object for the whole app
    //
    // every setter that changes a value raises Changed, which is what saves it
    // (the decimal mark and the digit grouping stand in CalculatorSettings, which the converters share)
    public sealed class ConverterSettings
    {
        // --- ranges ---
        public const int MinCurrencyDecimals = 0;
        public const int MaxCurrencyDecimals = 6;
        public const int MinUnitDecimals = 0;
        public const int MaxUnitDecimals = 10;

        // raised once per value that actually changed
        public event Action? Changed;

        // the decimals of a money amount; trailing zeros are dropped
        private int _currencyDecimals = 2;
        public int CurrencyDecimals { get => _currencyDecimals; set => Set(ref _currencyDecimals, value); }

        // the decimals of a measure; trailing zeros are dropped
        private int _unitDecimals = 4;
        public int UnitDecimals { get => _unitDecimals; set => Set(ref _unitDecimals, value); }

        private void Set<T>(ref T field, T value)
        {
            if (EqualityComparer<T>.Default.Equals(field, value)) return;

            field = value;
            Changed?.Invoke();
        }
    }
}
