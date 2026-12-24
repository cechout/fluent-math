using System;
using System.Collections.Generic;
using System.Windows.Input;
using FluentMath.Models;
using FluentMath.ViewModels;
using FluentMath.Views;
using Microsoft.UI.Text;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Windows.Foundation;
using Windows.UI.Text;

namespace FluentMath.Controls
{
    // the converter panel:
    // header, pickers, amount lines, rate line and keypad, the same on every converter;
    // the page only names it and hands it a ConverterViewModel
    public sealed partial class ConverterPanel : UserControl
    {
        // set by the page before the panel is loaded; the bindings read it once
        public ConverterViewModel ViewModel { get; set; } = null!;

        public string Title { get; set; } = "";

        // the pad keys, for the pressed state of a typed key; found once the ViewModel is set
        private PadKeys? _keys;

        // --- row floors ---
        // in px; (the full window and compact mode each have their own pair)
        private const double AmountFloor = 40; // each of the two amount lines
        private const double PadFloor = 0; // the number pad, five rows of keys; (0 = no floor)
        private const double CompactAmountFloor = 40;
        private const double CompactPadFloor = 150;

        // --- compact mode ---
        // in px
        private const double CompactStartWidth = 320;
        private const double CompactStartHeight = 460;
        private const double CompactMinWidth = 200;

        // --- extended mode ---
        private const double ExtendedMinHeight = 580; // in px, the full window while the list is shown
        private const double ExtendedListWeight = 4; // the most of the star space the list takes, against the top line and the pad

        // --- key labels ---
        // key font drops to smaller size once the number pad is shorter than this
        private const double SmallKeysBelowHeight = 170; // number pad height in pixels
        private const double SmallKeyTextScale = 0.8;

        public ConverterPanel()
        {
            this.InitializeComponent();

            AmountRow1.MinHeight = AmountFloor;
            AmountRow2.MinHeight = AmountFloor;
            PadRow.MinHeight = PadFloor;
            SmallKeyLabels.Attach(Pad, SmallKeysBelowHeight, SmallKeyTextScale);
            AmountScroller1.ContextFlyout = ClipboardMenu.Create();
            AmountScroller2.ContextFlyout = ClipboardMenu.Create();

            this.Loaded += ConverterPanel_Loaded;
            this.Unloaded += ConverterPanel_Unloaded;
        }


        // also raised when a cached page is back in the tree, which brings its window floor back with it
        private void ConverterPanel_Loaded(object sender, RoutedEventArgs e)
        {
            PadEntrance.Play(Pad);
            ApplyExtended();
        }

        // the mode stays, the next page gets the normal window floor
        private void ConverterPanel_Unloaded(object sender, RoutedEventArgs e)
        {
            MainWindow.Instance.SetPageMinHeight(this, null);
        }


        // each unit button opens the invisible combo box under it, which does the selecting
        private void UnitButton1_Click(object sender, RoutedEventArgs e)
        {
            UnitComboBox1.IsDropDownOpen = true;
        }

        private void UnitButton2_Click(object sender, RoutedEventArgs e)
        {
            UnitComboBox2.IsDropDownOpen = true;
        }


        // === active line ===

        private void Amount1_Tapped(object sender, TappedRoutedEventArgs e)
        {
            ViewModel.ActivateLine(top: true);
        }

        private void Amount2_Tapped(object sender, TappedRoutedEventArgs e)
        {
            ViewModel.ActivateLine(top: false);
        }

        // a longer or shorter number keeps the line at its right end, where the next digit lands
        // (the offset is clamped to the end; the width of the number is always past it)
        private void Amount1_SizeChanged(object sender, SizeChangedEventArgs e)
        {
            AmountScroller1.ChangeView(e.NewSize.Width, null, null, true);
        }

        private void Amount2_SizeChanged(object sender, SizeChangedEventArgs e)
        {
            AmountScroller2.ChangeView(e.NewSize.Width, null, null, true);
        }

        // the TitleLarge semibold for the line that takes the input, two steps lighter for the other
        private FontWeight WeightOf(bool active)
        {
            return active ? FontWeights.SemiBold : FontWeights.SemiLight;
        }


        // === extended mode ===

        private void ExtendedButton_Click(object sender, RoutedEventArgs e)
        {
            ViewModel.WantsExtended = !ViewModel.WantsExtended;
            ApplyExtended();
        }

        // the list takes the row of the bottom line and the window a higher floor while it is shown
        private void ApplyExtended()
        {
            bool on = ViewModel.IsExtended;
            ExtendedButton.Style = (Style)Application.Current.Resources[on ? "AccentButtonStyle" : "SubtleBarButtonStyle"];
            AmountRow2.Height = on ? GridLength.Auto : new GridLength(1, GridUnitType.Star);
            LimitExtendedList();
            MainWindow.Instance.SetPageMinHeight(this, on ? ExtendedMinHeight : null);
        }

        // the list row is Auto, so a short list hands its room to the top line and the pad; a long one stops at
        // the share it would have as a star row of ExtendedListWeight, and scrolls
        // (the bottom picker and the rate line are collapsed, so the fixed rows are the header and the top picker)
        private void RootGrid_SizeChanged(object sender, SizeChangedEventArgs e)
        {
            LimitExtendedList();
        }

        private void LimitExtendedList()
        {
            double stars = AmountRow1.Height.Value + ExtendedListWeight + PadRow.Height.Value;
            double fixedRows = RootGrid.RowDefinitions[0].ActualHeight + PickerRow1.ActualHeight
                + ((RootGrid.RowDefinitions.Count - 1) * RootGrid.RowSpacing);

            ExtendedList.MaxHeight = Math.Max(0, (RootGrid.ActualHeight - fixedRows) * ExtendedListWeight / stars);
        }

        private Visibility ShownUnless(bool hidden)
        {
            return hidden ? Visibility.Collapsed : Visibility.Visible;
        }

        private Visibility ShownIfText(string text)
        {
            return text.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
        }


        // === compact mode ===

        // MainWindow owns compact mode; the page only asks for it and lays itself out
        // (the two line view first, laid out at once, so the compact floor counts the bottom picker and the rate line)
        private void CompactButton_Click(object sender, RoutedEventArgs e)
        {
            ViewModel.HoldBackExtended(true);
            ApplyExtended();
            UpdateLayout();
            MainWindow.Instance.EnterCompactMode();
        }

        public Size CompactStartSize => new Size(CompactStartWidth, CompactStartHeight);

        // the floors, the pickers and the rate line as laid out, six row gaps and 8 of margins
        public Size CompactMinSize => new Size(CompactMinWidth,
            PickerRow1.ActualHeight + PickerRow2.ActualHeight + RateRow.ActualHeight
            + (2 * CompactAmountFloor) + CompactPadFloor + (6 * RootGrid.RowSpacing) + 8);

        // the extended mode waits out compact mode and comes back with the full window
        public void SetCompactLayout(bool compact)
        {
            ViewModel.HoldBackExtended(compact);
            ApplyExtended();
            Header.Visibility = compact ? Visibility.Collapsed : Visibility.Visible;
            AmountRow1.MinHeight = compact ? CompactAmountFloor : AmountFloor;
            AmountRow2.MinHeight = compact ? CompactAmountFloor : AmountFloor;
            PadRow.MinHeight = compact ? CompactPadFloor : PadFloor;
        }

        // === keyboard ===

        // the converter pages hand their IKeyboardPage calls on to here
        public void Press(string sign)
        {
            ViewModel.Press(sign);

            _keys ??= new PadKeys(Pad, new Dictionary<ICommand, string>
            {
                [ViewModel.BackspaceCommand] = KeyMap.Backspace,
                [ViewModel.ClearCommand] = KeyMap.Clear
            });
            _keys.Hold(sign);
        }

        public void Release() => _keys?.Release();

        public string CopyText() => ViewModel.CopyText();

        public bool Paste(string text) => ViewModel.Paste(text);
    }
}
