using FluentMath.Models;
using FluentMath.Persistence.Models;
using System.Collections.Generic;

namespace FluentMath.Persistence.Services
{
    // the history of every calculator in memory; every change goes to disk debounced
    public class HistoryService
    {
        // === fields ===

        private HistoryData _data = new HistoryData();
        private readonly Dictionary<string, CalculationHistory> _histories = new Dictionary<string, CalculationHistory>();


        // === singleton instance ===

        public static HistoryService Instance { get; } = new HistoryService();


        // === constructor ===

        private HistoryService() { }


        // === public api ===

        // the one history of a calculator, filled from disk the first time it is asked for
        public CalculationHistory For(string calculator)
        {
            if (_histories.TryGetValue(calculator, out CalculationHistory? history)) return history;

            history = new CalculationHistory();
            history.Load(Saved(calculator));
            history.Changed += (s, e) => Save(calculator, (CalculationHistory)s!);

            _histories[calculator] = history;
            return history;
        }

        // persistence
        // a null in a file edited by hand falls back to the default
        public void LoadFromDisk(HistoryData loaded)
        {
            loaded.Calculators ??= new HistoryData().Calculators;

            _data = loaded;
        }

        // an entry that does not read back is skipped rather than failing the whole list
        private IEnumerable<HistoryEntry> Saved(string calculator)
        {
            if (!_data.Calculators.TryGetValue(calculator, out List<HistoryEntryData>? saved) || saved == null) yield break;

            foreach (HistoryEntryData entry in saved)
            {
                if (entry == null) continue;

                List<MathToken>? formula = TokenCodec.FromData(entry.Formula);
                List<MathToken>? result = TokenCodec.FromData(entry.Result);
                List<MathToken>? value = TokenCodec.FromData(entry.Value);
                if (formula == null || result == null || value == null || result.Count == 0 || value.Count == 0) continue;

                yield return new HistoryEntry(formula, result, value);
            }
        }

        private void Save(string calculator, CalculationHistory history)
        {
            List<HistoryEntryData> entries = new List<HistoryEntryData>(history.Entries.Count);
            foreach (HistoryEntry entry in history.Entries)
            {
                entries.Add(new HistoryEntryData
                {
                    Formula = TokenCodec.ToData(entry.Formula),
                    Result = TokenCodec.ToData(entry.Result),
                    Value = TokenCodec.ToData(entry.Value)
                });
            }

            _data.Calculators[calculator] = entries;
            PersistenceService.Instance.SaveHistoryDebounced(_data);
        }
    }
}
