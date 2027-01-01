using FluentMath.Models;
using FluentMath.Models.Converters;
using FluentMath.Persistence.Services;
using FluentMath.ViewModels;
using Microsoft.UI.Xaml.Controls;
using Windows.Foundation;

namespace FluentMath.Views
{
    // the volume page:
    // the converter panel for volume units
    public sealed partial class VolumePage : Page, ICompactPage, IKeyboardPage
    {
        public VolumePage()
        {
            this.InitializeComponent();
            Panel.ViewModel = new ConverterViewModel(VolumeUnits.Create(), App.Settings, SettingsService.Instance.Converter);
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
