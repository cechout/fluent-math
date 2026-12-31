using FluentMath.Models;
using FluentMath.Persistence.Services;
using FluentMath.ViewModels;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Navigation;
using Windows.Foundation;

namespace FluentMath.Views
{
    // the standard page:
    // the display and the keypad of a pocket calculator, on the CalculatorViewModel and the CalculatorDisplay the
    // scientific page uses too
    //
    // - compact-button: asks MainWindow for compact mode
    // - history-button: opens and closes the history pane or the history sheet (see HistoryHost)
    // - keypad: grows in on every way onto the page; its key labels shrink while it is short (see SmallKeyLabels)
    // - compact mode: brings its start size and its row floors (ICompactPage)
    // - keyboard: a typed key presses its key on the keypad (IKeyboardPage)
    public sealed partial class StandardPage : Page, ICompactPage, IKeyboardPage
    {
        public CalculatorViewModel ViewModel { get; }

        // the keys of the keypad by their sign, so a key typed on the keyboard shows pressed on its key
        private readonly PadKeys _keys;

        // the history pane or the history sheet, whichever the page width calls for
        private readonly HistoryHost _history;

        // --- display ---
        // in px
        // (the scientific page has its own pair)
        private const double InputLineFontSize = 36;
        private const double HistoryLineFontSize = 16; // calculation line

        // --- row floors ---
        // in px
        // (the full window and compact mode each have their own pair)
        private const double DisplayFloor = 96; // the display with the caret bar under it
        private const double PadFloor = 220; // the keypad; 216 for its six rows + 4 for its margin (derived)
        private const double CompactDisplayFloor = 120; // (tuned)
        private const double CompactPadFloor = 180; // (tuned)

        // --- compact mode ---
        // in px
        // (the start size is the size the Windows Calculator opens its keep on top window at; measured)
        private const double CompactStartWidth = 320;
        private const double CompactStartHeight = 394;
        private const double CompactMinWidth = 200;

        // --- small key labels ---
        // the key labels shrink by SmallKeyTextScale while the keypad is shorter than SmallKeysBelowHeight
        private const double SmallKeysBelowHeight = 200; // in px (tuned)
        private const double SmallKeyTextScale = 0.8;


        // === constructor ===

        public StandardPage()
        {
            ViewModel = new CalculatorViewModel(App.Settings, HistoryService.Instance.For(nameof(StandardPage)));
            this.InitializeComponent();

            _history = new HistoryHost(this, ViewModel, HistoryButton, CalculatorColumn, HistorySplitterColumn,
                HistoryColumn, HistoryDividerLine, HistorySplitter, HistoryDock, HistorySheet, HistoryDismiss);

            _keys = new PadKeys(this, PadKeys.CalculatorCommands(ViewModel.CalculateCommand,
                ViewModel.BackspaceCommand, ViewModel.ClearCommand));
            Display.ContextFlyout = ClipboardMenu.Create();

            Display.InputFontSize = InputLineFontSize;
            Display.HistoryFontSize = HistoryLineFontSize;

            DisplayRow.MinHeight = DisplayFloor;
            PadRow.MinHeight = PadFloor;
            SmallKeyLabels.Attach(Pad, SmallKeysBelowHeight, SmallKeyTextScale);

            this.Loaded += StandardPage_Loaded;
        }


        // === compact mode ===

        public Size CompactStartSize => new Size(CompactStartWidth, CompactStartHeight);

        // the sum of:
        // - the two compact row floors
        // - margins: the page margin 4 above + 4 below + the keypad margin 4 above the keypad = 12
        public Size CompactMinSize => new Size(CompactMinWidth, CompactDisplayFloor + CompactPadFloor + 12);

        // compact mode on or off:
        // hides or shows the page header and the history, and swaps the row floors for their compact pair
        public void SetCompactLayout(bool compact)
        {
            _history.SetCompact(compact);
            Header.Visibility = compact ? Visibility.Collapsed : Visibility.Visible;
            DisplayRow.MinHeight = compact ? CompactDisplayFloor : DisplayFloor;
            PadRow.MinHeight = compact ? CompactPadFloor : PadFloor;
        }


        // === page header ===

        // compact-button:
        // asks MainWindow for compact mode
        //
        // MainWindow owns compact mode; the page only lays itself out for it (see SetCompactLayout)
        private void CompactButton_Click(object sender, RoutedEventArgs e)
        {
            MainWindow.Instance.EnterCompactMode();
        }

        // history-button: opens or closes the history
        private void HistoryButton_Click(object sender, RoutedEventArgs e) => _history.Toggle();


        // === navigation ===

        // the page is back in the visual tree:
        // the keypad grows in
        //
        // Loaded rather than OnNavigatedTo, since a cached page is back in the visual tree only by Loaded
        private void StandardPage_Loaded(object sender, RoutedEventArgs e)
        {
            PadEntrance.Play(Pad);
        }

        // a way onto the page:
        // the decimal key reads its key label again and the history list draws its entries again
        //
        // the page is cached, so a decimal mark changed on the settings page reaches it only here
        protected override void OnNavigatedTo(NavigationEventArgs e)
        {
            base.OnNavigatedTo(e);

            ViewModel.RefreshSettingLabels();
            _history.Redraw();
        }


        // === keyboard ===

        public PadKind KeyPad => PadKind.Standard;

        // a key typed on the keyboard: types its sign and shows its key pressed until Release
        public void Press(string sign)
        {
            ViewModel.Press(sign);
            _keys.Hold(sign);
        }

        public void Release() => _keys.Release();

        public string? CopyText() => ViewModel.CopyText();

        public bool Paste(string text) => ViewModel.Paste(text, KeyPad);

        public bool HasHistory => _history.IsAvailable;

        public void ToggleHistory() => _history.Toggle();
    }
}
