using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Globalization;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Windows.Input;
using FluentMath.Models;
using FluentMath.Models.Converters;
using FluentMath.Persistence.Models;
using FluentMath.Persistence.Services;

namespace FluentMath.ViewModels
{
    // the state of a converter page:
    // two units and two amount lines; the active line takes the keys, the other one shows its number converted
    //
    // - units: come from the IUnitSource, so every converter page shares this view model; the pair is saved
    // - conversion: runs on every key and every change of a unit; the active line keeps its number
    // - numbers: kept as plain text with a dot; the decimal mark and the grouping only join in for display, so a
    //   changed setting redraws them without touching what was typed
    // - extended mode: the unit list in place of the bottom line, every value converted from the top line
    public class ConverterViewModel : INotifyPropertyChanged
    {
        // === fields ===

        private readonly IUnitSource _source;
        private readonly CalculatorSettings _numbers; // the decimal mark and the grouping
        private readonly ConverterSettings _precision; // the decimal places

        // both with a dot, never a comma (1234.5, also where the line shows 1 234,5)
        private string _input = "0"; // the active line, as typed
        private string _result = "0"; // the other line, rounded
        private bool _replaceOnNextKey; // the next digit replaces the number of the active line


        // === display properties ===

        // the units of both unit pickers; a new list only when a refresh brings another set of units
        public IReadOnlyList<UnitInfo> Units { get; private set; } = new List<UnitInfo>();

        // the unit of the top line
        //
        // null and the unit already set are ignored:
        // - null: a unit combo box pushes it back when its list is replaced
        // - the same unit: the two-way binding sends it back, which would convert again
        private UnitInfo? _topUnit;
        public UnitInfo? TopUnit
        {
            get => _topUnit;
            set
            {
                if (value == null || _topUnit == value) return;
                _topUnit = value;
                OnPropertyChanged();
                UnitsChanged();
            }
        }

        // the unit of the bottom line; ignores null and the unit already set, as TopUnit does
        private UnitInfo? _bottomUnit;
        public UnitInfo? BottomUnit
        {
            get => _bottomUnit;
            set
            {
                if (value == null || _bottomUnit == value) return;
                _bottomUnit = value;
                OnPropertyChanged();
                UnitsChanged();
            }
        }

        private string _topText = "0";
        public string TopText
        {
            get => _topText;
            private set { _topText = value; OnPropertyChanged(); }
        }

        private string _bottomText = "0";
        public string BottomText
        {
            get => _bottomText;
            private set { _bottomText = value; OnPropertyChanged(); }
        }

        // whether the top line is the active line
        private bool _isTopActive = true;
        public bool IsTopActive
        {
            get => _isTopActive;
            private set
            {
                _isTopActive = value;
                OnPropertyChanged();
                OnPropertyChanged(nameof(IsBottomActive));
            }
        }

        public bool IsBottomActive => !_isTopActive;

        // the rate, e.g. "1 EUR = 1.0842 USD"
        private string _rateText = "";
        public string RateText
        {
            get => _rateText;
            private set { _rateText = value; OnPropertyChanged(); }
        }

        // the rate date: the day the rates are for; empty on a converter whose units never change
        private string _dateText = "";
        public string DateText
        {
            get => _dateText;
            private set { _dateText = value; OnPropertyChanged(); }
        }

        public bool CanRefresh => _source.CanRefresh;

        // the unit list: every unit but the one of the top line; empty outside of extended mode
        public ObservableCollection<UnitValue> ExtendedValues { get; } = new ObservableCollection<UnitValue>();

        // extended mode as the units-button left it, saved per converter; IsExtended says whether it shows
        private bool _wantsExtended;
        private bool _holdBackExtended; // compact mode is on, which shows no unit list

        public bool WantsExtended
        {
            get => _wantsExtended;
            set
            {
                if (_wantsExtended == value) return;
                _wantsExtended = value;
                PageStateService.Instance.SetConverterExtended(_source.Key, value);
                OnPropertyChanged();
                UpdateExtended();
            }
        }

        // pauses extended mode, or lets it come back; WantsExtended stays as it is
        public void HoldBackExtended(bool holdBack)
        {
            _holdBackExtended = holdBack;
            UpdateExtended();
        }

        // extended mode shows the unit list; the top line is the active line meanwhile
        private bool _isExtended;
        public bool IsExtended
        {
            get => _isExtended;
            private set
            {
                _isExtended = value;
                OnPropertyChanged();
            }
        }

        // the text under the unit list while there are no units, e.g. without any rates
        public string ExtendedEmptyText => Units.Count == 0 ? _source.EmptyText : "";

        public string DecimalMarkLabel => _numbers.DecimalMarkText; // the key label of the decimal key


        // === commands ===

        public ICommand InputCommand { get; }
        public ICommand ClearCommand { get; }
        public ICommand BackspaceCommand { get; }
        public ICommand RefreshCommand { get; }


        // === constructor ===

        // (the settings are handed in, so a test can bring its own)
        public ConverterViewModel(IUnitSource source, CalculatorSettings numbers, ConverterSettings precision)
        {
            _source = source;
            _numbers = numbers;
            _precision = precision;

            InputCommand = new RelayCommand<string>(AddInput);
            ClearCommand = new RelayCommand<string>(_ => Clear());
            BackspaceCommand = new RelayCommand<string>(_ => Backspace());
            RefreshCommand = new RelayCommand<string>(_ => Refresh());

            ApplyUnits();
            WantsExtended = PageStateService.Instance.IsConverterExtended(_source.Key);

            // never unsubscribed, since the page and its view model live as long as the app
            _numbers.Changed += SettingsChanged;
            _precision.Changed += SettingsChanged;
        }


        // === units ===

        // takes over the units of the source: the saved pair, or the default for a unit the source does not have
        //
        // Units is only replaced when the ids differ
        // (a start without any rates has none, and a refresh brings them)
        private void ApplyUnits()
        {
            DateText = _source.DateText;

            if (!_source.Units.Select(u => u.Id).SequenceEqual(Units.Select(u => u.Id)))
            {
                Units = _source.Units.ToList();
                OnPropertyChanged(nameof(Units));
                OnPropertyChanged(nameof(ExtendedEmptyText));
            }

            UnitPair? saved = PageStateService.Instance.GetConverterPair(_source.Key);
            TopUnit = FindUnit(saved?.From) ?? FindUnit(_source.DefaultFrom);
            BottomUnit = FindUnit(saved?.To) ?? FindUnit(_source.DefaultTo);

            UnitsChanged();
        }

        private UnitInfo? FindUnit(string? id)
        {
            return Units.FirstOrDefault(u => u.Id == id);
        }

        // the refresh key: loads the units again
        private void Refresh()
        {
            _source.Refresh();
            ApplyUnits();
        }

        // a unit changed: saves the pair and converts again
        private void UnitsChanged()
        {
            if (TopUnit != null && BottomUnit != null)
                PageStateService.Instance.SetConverterPair(_source.Key, TopUnit.Id, BottomUnit.Id);

            UpdateRateText();
            Convert();
        }


        // === input handling ===

        // types a digit or the decimal mark into the active line and converts
        // - after ActivateLine or a pick from the unit list: the number starts over
        // - on "0": a digit replaces the zero, the decimal mark keeps it
        // - a second decimal mark: does nothing
        //
        // "0", then 5   → "5"
        // "0", then .   → "0."
        // "1.5", then . → "1.5"
        private void AddInput(string sign)
        {
            if (_replaceOnNextKey)
            {
                _input = "0";
                _replaceOnNextKey = false;
            }

            if (sign == "." && _input.Contains('.')) return;

            if (_input == "0" && char.IsAsciiDigit(sign[0])) _input = "";
            _input += sign;
            Convert();
        }

        private void Clear()
        {
            _input = "0";
            _replaceOnNextKey = false;
            Convert();
        }

        private void Backspace()
        {
            _replaceOnNextKey = false;

            // a number over a power of ten goes as a whole, since its digits alone would be another value:
            // 6.2137e-7 → 0
            if (_input.Length <= 1 || _input.Contains('e')) _input = "0";
            else _input = _input.Remove(_input.Length - 1);
            Convert();
        }

        // makes the top line or the bottom line the active line;
        // it keeps the number it shows until the next digit replaces it
        public void ActivateLine(bool top)
        {
            if (top == IsTopActive) return;

            _input = _result;
            _replaceOnNextKey = true;
            IsTopActive = top;
            Convert();
        }


        // === keyboard and clipboard ===

        // a key typed on the keyboard, as a sign from KeyMap
        // (Up and Down choose the active line; Down does nothing in extended mode, which has no bottom line)
        public void Press(string sign)
        {
            switch (sign)
            {
                case KeyMap.Backspace:
                    Backspace();
                    break;

                case KeyMap.Clear:
                    Clear();
                    break;

                case KeyMap.Up:
                    ActivateLine(top: true);
                    break;

                case KeyMap.Down:
                    if (!IsExtended) ActivateLine(top: false);
                    break;

                default:
                    if (sign == "." || (sign.Length == 1 && char.IsAsciiDigit(sign[0]))) AddInput(sign);
                    break;
            }
        }

        // pastes a number over the active line; false for a text that is no number, which changes nothing:
        // "1,5"    → 1.5
        // "1.5 km" → false
        public bool Paste(string text)
        {
            List<string>? signs = KeyMap.ForPaste(text, PadKind.Converter);
            if (signs == null) return false;

            _input = "0";
            _replaceOnNextKey = false;
            foreach (string sign in signs) AddInput(sign);

            // the next digit starts over behind an exponent, which it would otherwise lengthen:
            // 1e5, then 7 → 7, not 1e57
            _replaceOnNextKey = _input.Contains('e');
            return true;
        }

        // the text for the clipboard, with the decimal mark and without grouping:
        // 1 542,5 → 1542,5
        // (the converted number, in extended mode the number of the top line)
        public string CopyText()
        {
            string plain = IsExtended ? _input : _result;
            return plain.Replace(".", _numbers.DecimalMarkText);
        }


        // === extended mode ===

        // shows or hides the unit list, as WantsExtended and compact mode ask for;
        // the top line becomes the active line with it, since every value is converted from there
        private void UpdateExtended()
        {
            bool shown = _wantsExtended && !_holdBackExtended;
            if (shown == IsExtended) return;

            IsExtended = shown;
            if (shown) ActivateLine(top: true);
            Convert();
        }

        // a click on a unit value: its unit and its number move into the top line, whose unit joins the unit list;
        // a pick of the unit of the bottom line swaps the pair, so both amount lines never show one unit:
        // EUR over USD, a pick of USD → USD over EUR
        public void PickExtended(UnitValue picked)
        {
            if (!IsExtended || TopUnit == null || picked.Unit == TopUnit) return;

            _input = picked.Plain;
            _replaceOnNextKey = true;

            UnitInfo previousTop = TopUnit;
            if (picked.Unit == BottomUnit) _bottomUnit = previousTop;
            _topUnit = picked.Unit;
            OnPropertyChanged(nameof(TopUnit));
            OnPropertyChanged(nameof(BottomUnit));
            UnitsChanged();
        }

        // fills the unit list with the amount converted into every other unit
        // (the rows stay while the unit of the top line does, so a key only rewrites their values)
        private void UpdateExtendedValues(double? amount)
        {
            if (!IsExtended || TopUnit == null)
            {
                ExtendedValues.Clear();
                return;
            }

            var units = Units.Where(u => u != TopUnit).ToList();
            if (!units.SequenceEqual(ExtendedValues.Select(v => v.Unit)))
            {
                ExtendedValues.Clear();
                foreach (UnitInfo unit in units) ExtendedValues.Add(new UnitValue(unit, PickExtended));
            }

            foreach (UnitValue row in ExtendedValues)
            {
                string plain = "0";
                if (amount is double a && _source.Convert(TopUnit.Id, row.Unit.Id, a) is double converted)
                    plain = UnitFormat.Amount(converted, _source.IsMoney, _precision);

                row.Update(plain, UnitFormat.Display(plain, _numbers));
            }
        }


        // === conversion ===

        // converts the active line into the other one and redraws both, with the unit list in extended mode
        // (parsed with the invariant culture, since _input always has a dot)
        private void Convert()
        {
            UnitInfo? from = IsTopActive ? TopUnit : BottomUnit;
            UnitInfo? to = IsTopActive ? BottomUnit : TopUnit;

            double? amount = double.TryParse(_input, NumberStyles.Float, CultureInfo.InvariantCulture, out double parsed)
                ? parsed : null;

            _result = "0";
            if (from != null && to != null && amount is double a
                && _source.Convert(from.Id, to.Id, a) is double converted)
            {
                _result = UnitFormat.Amount(converted, _source.IsMoney, _precision);
            }

            string input = UnitFormat.Display(_input, _numbers);
            string result = UnitFormat.Display(_result, _numbers);
            TopText = IsTopActive ? input : result;
            BottomText = IsTopActive ? result : input;

            UpdateExtendedValues(amount);
        }

        // the rate of the two units; the empty text of the source while there are no units
        private void UpdateRateText()
        {
            if (TopUnit == null || BottomUnit == null)
            {
                RateText = _source.EmptyText;
                return;
            }

            double? rate = _source.Convert(TopUnit.Id, BottomUnit.Id, 1);
            RateText = rate is double r
                ? $"1 {TopUnit.Symbol} = {UnitFormat.Display(UnitFormat.Rate(r, _source.IsMoney, _precision), _numbers)} {BottomUnit.Symbol}"
                : "";
        }

        // a setting changed: the decimal key, the rate and both amount lines are drawn again
        private void SettingsChanged()
        {
            OnPropertyChanged(nameof(DecimalMarkLabel));
            UpdateRateText();
            Convert();
        }


        // === property changed ===

        public event PropertyChangedEventHandler? PropertyChanged;

        protected void OnPropertyChanged([CallerMemberName] string? propertyName = null)
        {
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
        }
    }

    // a unit value of the unit list:
    // one unit with the amount of the top line converted into it
    public class UnitValue : INotifyPropertyChanged
    {
        public UnitInfo Unit { get; }
        public string Plain { get; private set; } = "0"; // with a dot; moves into the top line on a pick
        public string Value { get; private set; } = ""; // as shown

        // a click on the unit value
        public ICommand PickCommand { get; }

        public UnitValue(UnitInfo unit, Action<UnitValue> pick)
        {
            Unit = unit;
            PickCommand = new RelayCommand<object>(_ => pick(this));
        }

        public void Update(string plain, string value)
        {
            Plain = plain;
            if (Value == value) return;
            Value = value;
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Value)));
        }

        public event PropertyChangedEventHandler? PropertyChanged;
    }
}
