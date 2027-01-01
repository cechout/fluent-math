using System.Collections.Generic;
using System.Globalization;
using FluentMath.Models.Converters;

namespace FluentMath.Models
{
    // the currency names:
    // the display name of an ISO currency code, from the regions Windows knows
    public static class CurrencyHelper
    {
        private static Dictionary<string, string> _currencyNames;

        public static UnitInfo GetInfo(string code)
        {
            if (_currencyNames == null)
            {
                BuildCurrencyMap();
            }

            // a code without a region: the raw code on both halves of the name:
            // XYZ → "XYZ - XYZ"
            string displayName = _currencyNames.ContainsKey(code) ? _currencyNames[code] : $"{code} - {code}";
            return new UnitInfo { Id = code, Symbol = code, DisplayName = displayName };
        }

        // fills the currency names;
        // runs once, on the first name asked for, since enumerating every culture is not cheap
        private static void BuildCurrencyMap()
        {
            _currencyNames = new Dictionary<string, string>();

            var cultures = CultureInfo.GetCultures(CultureTypes.SpecificCultures);

            foreach (var culture in cultures)
            {
                try
                {
                    var region = new RegionInfo(culture.Name);
                    string isoCode = region.ISOCurrencySymbol;

                    // the first region that claims a code wins
                    if (!_currencyNames.ContainsKey(isoCode))
                    {
                        // USD → "United States - US Dollar"
                        // JPY → "Japan - Japanese Yen"
                        _currencyNames[isoCode] = $"{region.EnglishName} - {region.CurrencyEnglishName}";
                    }
                }
                catch { } // a culture without a matching region has no name to give and is skipped
            }

            // the euro would otherwise be labelled by whichever eurozone country came first
            _currencyNames["EUR"] = "Europe - Euro";
        }
    }
}
