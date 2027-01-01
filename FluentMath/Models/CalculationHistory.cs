using FluentMath.Engines;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Text.Json;

namespace FluentMath.Models
{
    // one history entry:
    // - Formula: the formula as typed
    // - Result: the result in the result form it opened in
    // - Value: the result as input tokens, which a click types in at the caret
    public class HistoryEntry
    {
        public IReadOnlyList<MathToken> Formula { get; }
        public IReadOnlyList<MathToken> Result { get; }
        public IReadOnlyList<MathToken> Value { get; }

        public HistoryEntry(IReadOnlyList<MathToken> formula, IReadOnlyList<MathToken> result,
            IReadOnlyList<MathToken> value)
        {
            Formula = formula;
            Result = result;
            Value = value;
        }

        // the formula as the calculation line reads it, with the brackets the evaluator implies:
        // 6÷2(1+2) → 6÷(2(1+2))
        public IReadOnlyList<MathToken> ShownFormula => MathEvaluator.CloneWithImpliedBrackets(Formula);
    }

    // the history of a calculator page:
    // its history entries, newest first and without a limit
    public class CalculationHistory
    {
        public ObservableCollection<HistoryEntry> Entries { get; } = new ObservableCollection<HistoryEntry>();

        public event EventHandler? Changed; // the entries changed by an add, a remove or a clear; HistoryService saves them on it

        // adds a history entry as the newest;
        // the same calculation twice in a row is kept once (an = pressed again on its result)
        public void Add(HistoryEntry entry)
        {
            if (Entries.Count > 0 && SameAs(Entries[0], entry)) return;

            Entries.Insert(0, entry);
            Changed?.Invoke(this, EventArgs.Empty);
        }

        public void Remove(HistoryEntry entry)
        {
            if (!Entries.Remove(entry)) return;

            Changed?.Invoke(this, EventArgs.Empty);
        }

        public void Clear()
        {
            if (Entries.Count == 0) return;

            Entries.Clear();
            Changed?.Invoke(this, EventArgs.Empty);
        }

        // fills the history with the saved entries, newest first, in place of the ones it held;
        // Changed is not raised, since there is nothing new to save
        public void Load(IEnumerable<HistoryEntry> entries)
        {
            Entries.Clear();
            foreach (HistoryEntry entry in entries) Entries.Add(entry);
        }

        private static bool SameAs(HistoryEntry a, HistoryEntry b)
        {
            return Serialized(a.Formula) == Serialized(b.Formula) && Serialized(a.Result) == Serialized(b.Result);
        }

        private static string Serialized(IReadOnlyList<MathToken> tokens)
        {
            return JsonSerializer.Serialize(TokenCodec.ToData(tokens));
        }
    }
}
