using FluentMath.Models;
using FluentMath.Models.Converters;

namespace FluentMath.Persistence.Models
{
    // the page the app opens on:
    // - names: the tags of the navigation entries
    // - order: the order of the "Start Page" card, which selects by index
    public enum StartupPage
    {
        Standard,
        Scientific,
        Currency,
        Volume,
        Length
    }


    // the settings as saved to settings.json:
    // a data holder; its initial values are the defaults
    //
    // the defaults count for:
    // - a fresh install or a broken file
    // - a key an older file lacks
    // - a reset
    //
    // the calculator and converter defaults are read off a fresh CalculatorSettings and a fresh ConverterSettings,
    // so each default is written in one place
    public class AppSettingsData
    {
        private static readonly CalculatorSettings CalculatorDefaults = new CalculatorSettings();
        private static readonly ConverterSettings ConverterDefaults = new ConverterSettings();

        // --- general ---
        public string AppTheme { get; set; } = "Default"; // "Default", "Light" or "Dark"
        public StartupPage StartupPage { get; set; } = StartupPage.Standard;

        // --- updates ---
        public bool CheckUpdatesOnStartup { get; set; } = true;
        public string SkippedUpdateVersion { get; set; } = ""; // e.g. "2.5.0"; empty = none

        // --- calculator ---
        // (see CalculatorSettings)
        // (its NumberFormat is saved flat, as NumberNotation and NumberDigits)
        public AngleMode AngleMode { get; set; } = CalculatorDefaults.AngleMode;
        public bool ExactFirst { get; set; } = CalculatorDefaults.ExactFirst;
        public bool MixedFirst { get; set; } = CalculatorDefaults.MixedFirst;
        public bool RecurringDecimals { get; set; } = CalculatorDefaults.RecurringDecimals;
        public NumberNotation NumberNotation { get; set; } = CalculatorDefaults.NumberFormat.Notation;
        public int NumberDigits { get; set; } = CalculatorDefaults.NumberFormat.Digits;
        public bool UsePrefixes { get; set; } = CalculatorDefaults.UsePrefixes;
        public bool GroupDigits { get; set; } = CalculatorDefaults.GroupDigits;
        public DecimalMark DecimalMark { get; set; } = CalculatorDefaults.DecimalMark;

        // --- converter ---
        // (see ConverterSettings)
        public int CurrencyDecimals { get; set; } = ConverterDefaults.CurrencyDecimals;
        public int UnitDecimals { get; set; } = ConverterDefaults.UnitDecimals;
    }
}
