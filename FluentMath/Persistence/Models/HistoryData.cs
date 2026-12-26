using FluentMath.Models;
using System.Collections.Generic;

namespace FluentMath.Persistence.Models
{
    // the history of every calculator, saved to history.json
    public class HistoryData
    {
        // newest first, keyed by the page type name
        public Dictionary<string, List<HistoryEntryData>> Calculators { get; set; } = new Dictionary<string, List<HistoryEntryData>>();
    }

    public class HistoryEntryData
    {
        public List<TokenData> Formula { get; set; } = new List<TokenData>();
        public List<TokenData> Result { get; set; } = new List<TokenData>();
        public List<TokenData> Value { get; set; } = new List<TokenData>();
    }
}
