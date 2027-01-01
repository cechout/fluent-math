using System.Collections.Generic;
using System.Linq;

namespace FluentMath.Models.Converters
{
    // a converter of linear units:
    // every unit is a fixed multiple of one base unit, e.g. length in metres
    //
    // another converter of this kind is one more table and nothing else (see LengthUnits)
    public class LinearUnitSource : IUnitSource
    {
        // === fields ===

        private readonly Dictionary<string, double> _factors; // the size of a unit in the base unit, by id


        // === unit source ===

        public string Key { get; }
        public IReadOnlyList<UnitInfo> Units { get; }
        public string DefaultFrom { get; }
        public string DefaultTo { get; }
        public bool IsMoney => false;
        public string EmptyText => "";
        public string DateText => "";
        public bool CanRefresh => false;


        // === constructor ===

        // units in the order of the unit picker, each with its size in the base unit
        public LinearUnitSource(string key, string defaultFrom, string defaultTo,
            IEnumerable<(string Id, string Symbol, string DisplayName, double Factor)> units)
        {
            Key = key;
            DefaultFrom = defaultFrom;
            DefaultTo = defaultTo;

            var list = units.ToList();
            Units = list.Select(u => new UnitInfo { Id = u.Id, Symbol = u.Symbol, DisplayName = u.DisplayName }).ToList();
            _factors = list.ToDictionary(u => u.Id, u => u.Factor);
        }


        // === conversion ===

        public void Refresh() { }

        // through the base unit:
        // 5 ft = 5×0.3048÷1 m = 1.524 m
        public double? Convert(string fromId, string toId, double value)
        {
            if (!_factors.TryGetValue(fromId, out double from) || !_factors.TryGetValue(toId, out double to))
                return null;

            return fromId == toId ? value : value * from / to;
        }
    }
}
