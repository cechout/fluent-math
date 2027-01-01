using FluentMath.Models;
using FluentMath.Models.Converters;
using FluentMath.Persistence.Services;
using FluentMath.ViewModels;
using Microsoft.UI.Xaml.Controls;
using Windows.Foundation;

namespace FluentMath.Views
{
    // the currency page:
    // the converter panel for currencies, at the daily reference rates of the European Central Bank
    public sealed partial class CurrencyPage : Page, ICompactPage, IKeyboardPage
    {
        public CurrencyPage()
        {
            this.InitializeComponent();
            Panel.ViewModel = new ConverterViewModel(new CurrencyUnitSource(LoadRates),
                App.Settings, SettingsService.Instance.Converter);
        }

        // the rates, null when there are none:
        // - feed reachable: its rates, also saved to disk
        // - feed not reachable: the rates saved last
        private static RateTable? LoadRates()
        {
            try
            {
                RateTable fetched = GetCurrencyData.FetchAllRates();
                PersistenceService.Instance.SaveRates(fetched);
                return fetched;
            }
            catch
            {
                return PersistenceService.Instance.LoadRates();
            }
        }


        // === compact mode ===

        public Size CompactStartSize => Panel.CompactStartSize;
        public Size CompactMinSize => Panel.CompactMinSize;
        public void SetCompactLayout(bool compact) => Panel.SetCompactLayout(compact);


        // === keyboard ===

        public PadKind KeyPad => PadKind.Converter;
        public void Press(string sign) => Panel.Press(sign);
        public void Release() => Panel.Release();
        public string? CopyText() => Panel.CopyText();
        public bool Paste(string text) => Panel.Paste(text);
    }
}
