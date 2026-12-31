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
    // everything a converter page shows; the page only sets its Title and hands in a ConverterViewModel
    //
    // - compact-button: asks MainWindow for compact mode
    // - units-button: switches extended mode
    // - unit pickers: each opens the list of the unit combo box behind it
    // - amount lines: a tap makes one the active line; a long number stays scrolled to its right end
    // - unit list: replaces the bottom line in extended mode, in a window with a higher floor
    // - keypad: grows in on every way onto the page; its key labels shrink while it is short (see SmallKeyLabels)
    public sealed partial class ConverterPanel : UserControl
    {
        // set by the page before the panel is loaded, since the bindings read it once
        public ConverterViewModel ViewModel { get; set; } = null!;

        public string Title { get; set; } = "";

        // the keys of the keypad by their sign, so a key typed on the keyboard shows pressed on its key
        private PadKeys? _keys;

        // --- row floors ---
        // in px
        // (the full window and compact mode each have their own pair)
        private const double AmountFloor = 40; // each of the two amount lines
        private const double PadFloor = 0; // the keypad; 0 = no floor
        private const double CompactAmountFloor = 40;
        private const double CompactPadFloor = 150;

        // --- compact mode ---
        // in px
        private const double CompactStartWidth = 320;
        private const double CompactStartHeight = 460;
        private const double CompactMinWidth = 200;

        // --- extended mode ---
        private const double ExtendedMinHeight = 580; // in px, the floor of the full window (first cut)
        private const double ExtendedListWeight = 4; // the most star rows the unit list takes (first cut)

        // --- small key labels ---
        // the key labels shrink by SmallKeyTextScale while the keypad is shorter than SmallKeysBelowHeight
        private const double SmallKeysBelowHeight = 170; // in px; five rows of 32 with their gaps (derived)
        private const double SmallKeyTextScale = 0.8;


        // === constructor ===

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


        // === compact mode ===

        public Size CompactStartSize => new Size(CompactStartWidth, CompactStartHeight);

        // the sum of:
        // - the unit pickers and the rate line, as high as they are laid out
        // - the compact row floors of both amount lines and the keypad
        // - the six row gaps
        // - the margin of the panel: 4 above + 4 below = 8
        public Size CompactMinSize => new Size(CompactMinWidth,
            PickerRow1.ActualHeight + PickerRow2.ActualHeight + RateRow.ActualHeight
            + (2 * CompactAmountFloor) + CompactPadFloor + (6 * RootGrid.RowSpacing) + 8);

        // compact mode on or off:
        // hides or shows the page header and swaps the row floors for their compact pair;
        // extended mode pauses while compact mode is on and comes back with the full window
        public void SetCompactLayout(bool compact)
        {
            ViewModel.HoldBackExtended(compact);
            ApplyExtended();
            Header.Visibility = compact ? Visibility.Collapsed : Visibility.Visible;
            AmountRow1.MinHeight = compact ? CompactAmountFloor : AmountFloor;
            AmountRow2.MinHeight = compact ? CompactAmountFloor : AmountFloor;
            PadRow.MinHeight = compact ? CompactPadFloor : PadFloor;
        }


        // === page header ===

        // compact-button:
        // leaves extended mode and asks MainWindow for compact mode
        //
        // the layout runs in between, so CompactMinSize counts the bottom line with its unit picker and the rate line
        private void CompactButton_Click(object sender, RoutedEventArgs e)
        {
            ViewModel.HoldBackExtended(true);
            ApplyExtended();
            UpdateLayout();
            MainWindow.Instance.EnterCompactMode();
        }

        // units-button: switches extended mode on or off
        private void ExtendedButton_Click(object sender, RoutedEventArgs e)
        {
            ViewModel.WantsExtended = !ViewModel.WantsExtended;
            ApplyExtended();
        }


        // === amount lines ===

        // unit picker of the top line: opens the list of the invisible unit combo box behind it
        private void UnitButton1_Click(object sender, RoutedEventArgs e)
        {
            UnitComboBox1.IsDropDownOpen = true;
        }

        // unit picker of the bottom line: opens the list of the invisible unit combo box behind it
        private void UnitButton2_Click(object sender, RoutedEventArgs e)
        {
            UnitComboBox2.IsDropDownOpen = true;
        }

        // top line: a tap makes it the active line
        private void Amount1_Tapped(object sender, TappedRoutedEventArgs e)
        {
            ViewModel.ActivateLine(top: true);
        }

        // bottom line: a tap makes it the active line
        private void Amount2_Tapped(object sender, TappedRoutedEventArgs e)
        {
            ViewModel.ActivateLine(top: false);
        }

        // number of the top line: got longer or shorter, so the line scrolls to its right end;
        // the next digit lands there
        // (the offset is the whole width of the number, which the scroll viewer clamps to the end)
        private void Amount1_SizeChanged(object sender, SizeChangedEventArgs e)
        {
            AmountScroller1.ChangeView(e.NewSize.Width, null, null, true);
        }

        // number of the bottom line: got longer or shorter, so the line scrolls to its right end
        private void Amount2_SizeChanged(object sender, SizeChangedEventArgs e)
        {
            AmountScroller2.ChangeView(e.NewSize.Width, null, null, true);
        }

        // the font weight of an amount line: SemiBold for the active line, SemiLight for the other one
        private FontWeight WeightOf(bool active)
        {
            return active ? FontWeights.SemiBold : FontWeights.SemiLight;
        }


        // === unit list ===

        // lays the panel out for extended mode, on or off:
        // the units-button turns into an accent button, the row of the bottom line fits the unit list,
        // and the full window gets a higher floor
        private void ApplyExtended()
        {
            bool on = ViewModel.IsExtended;
            ExtendedButton.Style = (Style)Application.Current.Resources[on ? "AccentButtonStyle" : "SubtleBarButtonStyle"];
            AmountRow2.Height = on ? GridLength.Auto : new GridLength(1, GridUnitType.Star);
            LimitExtendedList();
            MainWindow.Instance.SetPageMinHeight(this, on ? ExtendedMinHeight : null);
        }

        // panel: its size changed, so the limit of the unit list follows
        private void RootGrid_SizeChanged(object sender, SizeChangedEventArgs e)
        {
            LimitExtendedList();
        }

        // limits the height of the unit list to the share a star row of ExtendedListWeight would get;
        // a longer unit list scrolls
        //
        // the row itself is Auto, so a short unit list leaves its room to the top line and the keypad
        // (fixed rows: the page header and the unit picker of the top line; the other two are collapsed in
        // extended mode)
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


        // === navigation ===

        // the page is back in the visual tree:
        // the keypad grows in, and extended mode raises the window floor again
        private void ConverterPanel_Loaded(object sender, RoutedEventArgs e)
        {
            PadEntrance.Play(Pad);
            ApplyExtended();
        }

        // the page left the visual tree:
        // the window floor drops to its default for the next page; extended mode itself stays on
        private void ConverterPanel_Unloaded(object sender, RoutedEventArgs e)
        {
            MainWindow.Instance.SetPageMinHeight(this, null);
        }


        // === keyboard ===

        // a key typed on the keyboard: types its sign and shows its key pressed until Release
        // (the converter pages hand their IKeyboardPage calls on to here)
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
