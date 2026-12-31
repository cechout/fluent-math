using FluentMath.Models;
using FluentMath.Models.Layout;
using FluentMath.ViewModels;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Automation.Peers;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using System;
using System.Collections.Generic;
using System.ComponentModel;
using Windows.Foundation;

namespace FluentMath.Controls
{
    // the display:
    // the calculation line over the input line, each drawn by a MathPanel
    //
    // - drawing: a MathPanel cannot be bound to, so every change in the view model is handed to it here
    // - click into the input line: places the caret; a hover shows where it would land
    // - caret: kept in sight while the formula is wider than the display
    // - screen reader: puts both lines into words and announces results, errors and caret moves
    public sealed partial class CalculatorDisplay : UserControl
    {
        // === fields ===

        // built again on every Loaded and every theme change (see RebuildStyles)
        private MathLayoutStyle _historyStyle;
        private MathLayoutStyle _inputStyle;

        private CalculatorViewModel _viewModel;

        // set by the page through x:Bind
        // (never unsubscribed, since the page, the display and the view model live as long as each other)
        public CalculatorViewModel ViewModel
        {
            get => _viewModel;
            set
            {
                if (_viewModel == value) return;

                _viewModel = value;
                _viewModel.PropertyChanged += ViewModel_PropertyChanged;
            }
        }

        // in px; set once by the page in its constructor
        public double InputFontSize { get; set; } = MathLayoutStyle.InputLineFontSize;
        public double HistoryFontSize { get; set; } = MathLayoutStyle.HistoryLineFontSize;


        // === constructor ===

        public CalculatorDisplay()
        {
            this.InitializeComponent();

            HookCaretPreview();

            this.Loaded += CalculatorDisplay_Loaded;
            this.ActualThemeChanged += CalculatorDisplay_ActualThemeChanged;
        }


        // === lifecycle ===

        // the display is in the visual tree: builds the styles and draws both lines
        private void CalculatorDisplay_Loaded(object sender, RoutedEventArgs e)
        {
            RebuildStyles();
        }


        // === clicking into the formula ===

        // input line: a tap moves the caret to the nearest place it can stand
        // (the point is relative to the panel, so it counts the scroll offset in)
        private void InputDisplay_Tapped(object sender, TappedRoutedEventArgs e)
        {
            string address = MathDisplay2.AddressAt(e.GetPosition(MathDisplay2));
            if (address == null) return;

            ViewModel.PlaceCursor(address);
        }


        // === caret preview ===

        private bool _isPreviewPressed; // the pointer is down on the input line

        // starts the caret preview: a hover over the input line shows where a click would put the caret
        // - on the scroll viewer, as the tap, so the empty room beside a short formula counts too
        // - with AddHandler for handled events, since the scroll viewer marks pointer input as handled
        private void HookCaretPreview()
        {
            InputScroller.AddHandler(PointerMovedEvent, new PointerEventHandler(InputDisplay_PointerMoved), true);
            InputScroller.AddHandler(PointerPressedEvent, new PointerEventHandler(InputDisplay_PointerPressed), true);
            InputScroller.AddHandler(PointerReleasedEvent, new PointerEventHandler(InputDisplay_PointerReleased), true);
            InputScroller.AddHandler(PointerExitedEvent, new PointerEventHandler(InputDisplay_PointerLeft), true);
            InputScroller.AddHandler(PointerCanceledEvent, new PointerEventHandler(InputDisplay_PointerLeft), true);
        }

        // false for touch, which gets no caret preview, since a finger would drag it along
        private static bool Hovers(PointerRoutedEventArgs e)
        {
            return e.Pointer.PointerDeviceType != Microsoft.UI.Input.PointerDeviceType.Touch;
        }

        // input line: the pointer moved over it
        private void InputDisplay_PointerMoved(object sender, PointerRoutedEventArgs e)
        {
            if (!Hovers(e)) return;

            MathDisplay2.ShowPreviewCaret(e.GetCurrentPoint(MathDisplay2).Position, _isPreviewPressed);
        }

        // input line: the pointer went down
        private void InputDisplay_PointerPressed(object sender, PointerRoutedEventArgs e)
        {
            if (!Hovers(e)) return;

            _isPreviewPressed = true;
            MathDisplay2.ShowPreviewCaret(e.GetCurrentPoint(MathDisplay2).Position, true);
        }

        // input line: the pointer came up
        private void InputDisplay_PointerReleased(object sender, PointerRoutedEventArgs e)
        {
            if (!Hovers(e)) return;

            _isPreviewPressed = false;
            MathDisplay2.ShowPreviewCaret(e.GetCurrentPoint(MathDisplay2).Position, false);
        }

        // input line: the pointer left it or was lost
        private void InputDisplay_PointerLeft(object sender, PointerRoutedEventArgs e)
        {
            _isPreviewPressed = false;
            MathDisplay2.HidePreviewCaret();
        }


        // === theming ===

        private void CalculatorDisplay_ActualThemeChanged(FrameworkElement sender, object args)
        {
            PushStyles();
        }

        private void PushStyles()
        {
            RebuildStyles();
        }

        // builds the styles of both lines from the font sizes and the settings, and draws both lines with them
        private void RebuildStyles()
        {
            _historyStyle = MathLayoutStyle.ForHistoryLine();
            _inputStyle = MathLayoutStyle.ForInputLine();

            // takes the font sizes of the page; everything else in a style is in em and scales with them
            _historyStyle.FontSizePx = HistoryFontSize;
            _inputStyle.FontSizePx = InputFontSize;

            // reads the settings again, since they may have changed while the page was away
            foreach (MathLayoutStyle style in new[] { _historyStyle, _inputStyle })
            {
                style.DecimalMark = App.Settings.DecimalMarkText;
                style.GroupDigits = App.Settings.GroupDigits;
            }

            // hands the styles to the panels
            // (the colors are not part of them; the markup sets them)
            MathDisplay1.LayoutStyle = _historyStyle;
            MathDisplay2.LayoutStyle = _inputStyle;

            MathDisplay1.Show(ViewModel.CalculationTokens);
            ShowInputLine();

            // tells the view model whether fractions are drawn stacked, since it picks the result form by that
            ViewModel.UseDisplayFractions = _inputStyle.UseDisplayFractions;
        }


        // === rendering ===

        // the view model changed one of the lines: draws it and puts it into words
        private void ViewModel_PropertyChanged(object sender, PropertyChangedEventArgs e)
        {
            if (e.PropertyName == nameof(ViewModel.CalculationTokens))
            {
                MathDisplay1.Show(ViewModel.CalculationTokens);
                SpokenCalculation = ViewModel.CalculationTokens.Count == 0
                    ? ""
                    : FormulaSpeech.Speak(ViewModel.CalculationTokens, App.Settings.DecimalMarkText) + " equals";
            }
            else if (e.PropertyName == nameof(ViewModel.InputTokens))
            {
                ShowInputLine();
                SpeakInputLine();
            }
        }

        // draws the input line: the formula or the result, or an error as plain text
        private void ShowInputLine()
        {
            // set before the line is drawn, which reads it for the caret preview and for the room of the caret
            MathDisplay2.CaretIsPlaceable = ViewModel.InputErrorText == null && ViewModel.CanPlaceCursor;

            if (ViewModel.InputErrorText != null)
            {
                MathDisplay2.ShowText(ViewModel.InputErrorText);
                return;
            }

            MathDisplay2.Show(ViewModel.InputTokens,
                new CaretTarget(ViewModel.CaretTokens, ViewModel.CaretIndex));

            RevealCaret();
        }


        // === screen reader ===

        // both lines in words, for CalculatorDisplayAutomationPeer
        public string SpokenFormula { get; private set; } = "0";
        public string SpokenCalculation { get; private set; } = "";

        // the token list the caret was in when last spoken; null on a result
        private IReadOnlyList<MathToken>? _spokenCaret;

        protected override AutomationPeer OnCreateAutomationPeer() => new CalculatorDisplayAutomationPeer(this);

        // puts the input line into words and announces the change, wherever the focus is:
        // - result, error: always
        // - caret: only a move into a slot or out of one
        private void SpeakInputLine()
        {
            string mark = App.Settings.DecimalMarkText;
            string before = SpokenFormula;
            string? notice;

            if (ViewModel.InputErrorText != null)
            {
                notice = ViewModel.InputErrorText;
                SpokenFormula = notice;
            }
            else if (ViewModel.CaretTokens == null)
            {
                string result = FormulaSpeech.Speak(ViewModel.InputTokens, mark);
                SpokenFormula = "result " + result;
                notice = "equals " + result;
            }
            else
            {
                SpokenFormula = FormulaSpeech.Speak(ViewModel.InputTokens, mark);
                notice = FormulaSpeech.CaretMove(ViewModel.InputTokens, _spokenCaret, ViewModel.CaretTokens, ViewModel.CaretIndex);
            }
            _spokenCaret = ViewModel.CaretTokens;

            if (FrameworkElementAutomationPeer.FromElement(this) is not AutomationPeer peer) return;

            if (before != SpokenFormula)
            {
                peer.RaisePropertyChangedEvent(AutomationElementIdentifiers.NameProperty, before, SpokenFormula);
            }
            if (notice != null)
            {
                peer.RaiseNotificationEvent(AutomationNotificationKind.ActionCompleted,
                    AutomationNotificationProcessing.ImportantMostRecent, notice, "FormulaDisplay");
            }
        }

        // scrolls the input line so the caret stays in sight, with one font size of room beside it
        private void RevealCaret()
        {
            // lays the panel out first; the place of the caret would be the one before the last key otherwise
            MathDisplay2.UpdateLayout();

            if (MathDisplay2.CaretViewport is not Rect caret) return;

            double left = InputScroller.HorizontalOffset;
            double right = left + InputScroller.ViewportWidth;
            double margin = _inputStyle.FontSizePx;

            if (caret.Right + margin > right)
            {
                InputScroller.ChangeView(caret.Right + margin - InputScroller.ViewportWidth, null, null, true);
            }
            else if (caret.Left - margin < left)
            {
                InputScroller.ChangeView(Math.Max(0, caret.Left - margin), null, null, true);
            }
        }
    }
}
