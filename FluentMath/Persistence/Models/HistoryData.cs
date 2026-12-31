using FluentMath.Models;
using System.Collections.Generic;

namespace FluentMath.Persistence.Models
{
    // the history of both calculators as saved to history.json
    public class HistoryData
    {
        // the history entries of each calculator, newest first, keyed by its page type name
        // (e.g. "StandardPage")
        public Dictionary<string, List<HistoryEntryData>> Calculators { get; set; } = new Dictionary<string, List<HistoryEntryData>>();
    }

    // one history entry as plain data
    // (see HistoryEntry)
    public class HistoryEntryData
    {
        public List<TokenData> Formula { get; set; } = new List<TokenData>();
        public List<TokenData> Result { get; set; } = new List<TokenData>();
        public List<TokenData> Value { get; set; } = new List<TokenData>();
    }
}
