using System.Collections.Generic;

namespace FluentMath.Persistence.Models
{
    // the page state as saved to page-state.json:
    // what the pages keep across a restart that is not a setting
    public class PageStateData
    {
        // the size compact mode last had on each page, keyed by the page type name
        // (e.g. "StandardPage")
        public Dictionary<string, CompactSize> CompactSizes { get; set; } = new Dictionary<string, CompactSize>();

        // the height of the display on the Scientific page, in dip; null until the display splitter first moves
        public double? ScientificDisplayHeight { get; set; }

        // the units of the two unit pickers of each converter, keyed by the converter key (e.g. "Currency");
        // a converter without an entry starts on its default pair
        public Dictionary<string, UnitPair> ConverterPairs { get; set; } = new Dictionary<string, UnitPair>();

        // the converters left in extended mode, by converter key
        public List<string> ExtendedConverters { get; set; } = new List<string>();
    }


    // the unit ids of the top line and the bottom line, e.g. ISO currency codes
    public class UnitPair
    {
        public string From { get; set; } = "";
        public string To { get; set; } = "";
    }


    // the size of the window in compact mode, in dip, so a screen with another scale gets the same look
    public class CompactSize
    {
        public double Width { get; set; }
        public double Height { get; set; }
    }
}
