using System;
using FluentMath.Models;
using FluentMath.Models.Converters;
using FluentMath.Persistence.Models;

namespace FluentMath.Persistence.Services
{
    // the settings service:
    // holds the live settings of the app and saves every change through PersistenceService, debounced
    //
    // - LoadFromData: fills the settings once at launch, before any window exists
    // - Calculator, Converter: the two setups the pages hold; their Changed event triggers the save
    // - ThemeChanged: tells MainWindow to apply the new theme
    public class SettingsService
    {
        // === singleton instance ===

        // the defaults every field starts from
        // (declared above Instance, whose field initializers read Defaults)
        private static readonly AppSettingsData Defaults = new AppSettingsData();

        public static SettingsService Instance { get; } = new SettingsService();


        // === fields ===

        // LoadFromData runs; no save until it is done
        // (it writes both setups through their setters, and each one would save)
        private bool _isLoading;


        // === constructor ===

        private SettingsService()
        {
            Calculator.Changed += SaveDebounced;
            Converter.Changed += SaveDebounced;
        }


        // === public api ===

        public CalculatorSettings Calculator { get; } = new CalculatorSettings(); // the calculator setup every page holds
        public ConverterSettings Converter { get; } = new ConverterSettings(); // the converter setup every converter page holds

        // "Default", "Light" or "Dark"; MainWindow applies the theme
        private string _appTheme = Defaults.AppTheme;
        public string AppTheme
        {
            get => _appTheme;
            set
            {
                if (_appTheme == value) return;

                _appTheme = value;
                ThemeChanged?.Invoke(_appTheme);
                SaveDebounced();
            }
        }

        // read once at launch, so a change takes effect on the next start
        private StartupPage _startupPage = Defaults.StartupPage;
        public StartupPage StartupPage
        {
            get => _startupPage;
            set
            {
                if (_startupPage == value) return;

                _startupPage = value;
                SaveDebounced();
            }
        }

        // the app checks for an update once per start, on GitHub or in the store
        // (see UpdateService.Start)
        private bool _checkUpdatesOnStartup = Defaults.CheckUpdatesOnStartup;
        public bool CheckUpdatesOnStartup
        {
            get => _checkUpdatesOnStartup;
            set
            {
                if (_checkUpdatesOnStartup == value) return;

                _checkUpdatesOnStartup = value;
                SaveDebounced();
            }
        }

        // the version declined with "Skip this version", without the v (e.g. "2.5.0"); empty = none
        private string _skippedUpdateVersion = Defaults.SkippedUpdateVersion;
        public string SkippedUpdateVersion
        {
            get => _skippedUpdateVersion;
            set
            {
                if (_skippedUpdateVersion == value) return;

                _skippedUpdateVersion = value;
                SaveDebounced();
            }
        }


        // === persistence ===

        // fills every value, without a save and without ThemeChanged;
        // a value no build writes, from a file edited by hand, is corrected:
        // - an unknown theme or enum value: falls back to its default (AppTheme "Blue" → "Default")
        // - a number out of range: is clamped to the range (NumberDigits 99 → 9)
        public void LoadFromData(AppSettingsData data)
        {
            _isLoading = true;

            _appTheme = data.AppTheme is "Default" or "Light" or "Dark" ? data.AppTheme : Defaults.AppTheme;
            _startupPage = Defined(data.StartupPage, Defaults.StartupPage);
            _checkUpdatesOnStartup = data.CheckUpdatesOnStartup;
            _skippedUpdateVersion = data.SkippedUpdateVersion ?? Defaults.SkippedUpdateVersion;

            Calculator.AngleMode = Defined(data.AngleMode, Defaults.AngleMode);
            Calculator.ExactFirst = data.ExactFirst;
            Calculator.MixedFirst = data.MixedFirst;
            Calculator.RecurringDecimals = data.RecurringDecimals;
            Calculator.NumberFormat = new NumberFormat(Defined(data.NumberNotation, Defaults.NumberNotation),
                Math.Clamp(data.NumberDigits, 0, NumberFormat.MaxDigits));
            Calculator.UsePrefixes = data.UsePrefixes;
            Calculator.GroupDigits = data.GroupDigits;
            Calculator.DecimalMark = Defined(data.DecimalMark, Defaults.DecimalMark);

            Converter.CurrencyDecimals = Math.Clamp(data.CurrencyDecimals,
                ConverterSettings.MinCurrencyDecimals, ConverterSettings.MaxCurrencyDecimals);
            Converter.UnitDecimals = Math.Clamp(data.UnitDecimals,
                ConverterSettings.MinUnitDecimals, ConverterSettings.MaxUnitDecimals);

            _isLoading = false;
        }

        // the live values as one plain object for the disk
        public AppSettingsData ToData()
        {
            return new AppSettingsData
            {
                AppTheme = _appTheme,
                StartupPage = _startupPage,
                CheckUpdatesOnStartup = _checkUpdatesOnStartup,
                SkippedUpdateVersion = _skippedUpdateVersion,

                AngleMode = Calculator.AngleMode,
                ExactFirst = Calculator.ExactFirst,
                MixedFirst = Calculator.MixedFirst,
                RecurringDecimals = Calculator.RecurringDecimals,
                NumberNotation = Calculator.NumberFormat.Notation,
                NumberDigits = Calculator.NumberFormat.Digits,
                UsePrefixes = Calculator.UsePrefixes,
                GroupDigits = Calculator.GroupDigits,
                DecimalMark = Calculator.DecimalMark,

                CurrencyDecimals = Converter.CurrencyDecimals,
                UnitDecimals = Converter.UnitDecimals
            };
        }

        private void SaveDebounced()
        {
            if (_isLoading) return;

            PersistenceService.Instance.SaveSettingsDebounced(ToData());
        }

        private static T Defined<T>(T value, T fallback) where T : struct, Enum
        {
            return Enum.IsDefined(value) ? value : fallback;
        }


        // === events ===

        public event Action<string>? ThemeChanged;
    }
}
