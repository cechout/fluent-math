using FluentMath.Engines;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Text.Json;

namespace FluentMath.Models
{
    // one calculation of the history: the formula as typed and the result in the form it was shown in at
    // =, both to draw, and the result as input tokens, which a click types in at the caret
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

        // the formula as the calculation line reads it, with the brackets the evaluator implies
        public IReadOnlyList<MathToken> ShownFormula => MathEvaluator.CloneWithImpliedBrackets(Formula);
    }

    // the history of one calculator, newest first and without a limit
    public class CalculationHistory
    {
        public ObservableCollection<HistoryEntry> Entries { get; } = new ObservableCollection<HistoryEntry>();

        // after every add and clear, for whoever saves it
        public event EventHandler? Changed;

        // the same calculation twice in a row, an = pressed again on its result, is kept once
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

        // the saved entries, oldest last as they are shown; nothing is raised, nothing has changed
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
