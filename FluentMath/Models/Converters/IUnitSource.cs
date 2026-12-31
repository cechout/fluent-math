using System.Collections.Generic;

namespace FluentMath.Models.Converters
{
    // the unit source of a converter:
    // what one converter brings to ConverterViewModel; everything else is the same for all converters
    public interface IUnitSource
    {
        // the key of the converter in page-state.json, e.g. "Currency"
        string Key { get; }

        // empty while the converter has nothing to convert with
        IReadOnlyList<UnitInfo> Units { get; }

        // the ids of the pair a converter starts on, From in the top line and To in the bottom line
        // (each stands in for a saved id that Units does not hold)
        string DefaultFrom { get; }
        string DefaultTo { get; }

        // true for money, which rounds to CurrencyDecimals;
        // a measure rounds to UnitDecimals
        bool IsMoney { get; }

        // the text in place of the rate while Units is empty
        string EmptyText { get; }

        // the rate date; empty for a converter whose units never change
        string DateText { get; }

        // Refresh loads Units and DateText again;
        // a converter without CanRefresh shows no refresh key
        bool CanRefresh { get; }
        void Refresh();

        // value converted from one unit into the other; null when either id is unknown
        double? Convert(string fromId, string toId, double value);
    }
}
