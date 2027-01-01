using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace FluentMath.Models.Converters
{
    // the currency converter:
    // the reference rates of the European Central Bank, every conversion through the euro
    //
    // the rates come through a function handed in, so the models stay out of persistence
    public class CurrencyUnitSource : IUnitSource
    {
        // === fields ===

        private readonly Func<RateTable?> _loadRates; // returns null when there are no rates at all
        private Dictionary<string, double> _rates = new Dictionary<string, double>(); // per euro, by currency code


        // === unit source ===

        public string Key => "Currency";
        public IReadOnlyList<UnitInfo> Units { get; private set; } = new List<UnitInfo>();
        public string DefaultFrom => "EUR";
        public string DefaultTo => "USD";
        public bool IsMoney => true;
        public string EmptyText => "No rates available";
        public string DateText { get; private set; } = "";
        public bool CanRefresh => true;


        // === constructor ===

        public CurrencyUnitSource(Func<RateTable?> loadRates)
        {
            _loadRates = loadRates;
            ApplyRates(_loadRates());
        }


        // === rates ===

        // loads the rates again, the way the constructor does
        public void Refresh()
        {
            ApplyRates(_loadRates());
        }

        // takes over a rate table:
        // - units: every currency in the table
        // - rate date: in the region format
        // (without a table both are empty)
        private void ApplyRates(RateTable? rates)
        {
            _rates = rates?.Rates ?? new Dictionary<string, double>();
            DateText = rates?.Date?.ToString("d", CultureInfo.CurrentCulture) ?? "";
            Units = _rates.Keys.Select(CurrencyHelper.GetInfo).ToList();
        }

        // through the euro, with 1.25 USD and 0.9 CHF per euro:
        // 10 USD = 10÷1.25×0.9 CHF = 7.2 CHF
        public double? Convert(string fromId, string toId, double value)
        {
            if (!_rates.TryGetValue(fromId, out double fromRate) || !_rates.TryGetValue(toId, out double toRate))
                return null;

            return value / fromRate * toRate;
        }
    }
}
