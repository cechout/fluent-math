using FluentMath.Models;
using FluentMath.Persistence.Services;
using FluentMath.ViewModels;
using Microsoft.UI.Composition;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Hosting;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Navigation;
using System;
using System.Linq;
using Windows.Foundation;
using Windows.UI;

namespace FluentMath.Views
{
    // the scientific page:
    // the display and the pad of a scientific calculator, on the CalculatorViewModel and the CalculatorDisplay the
    // standard page uses too
    //
    // - compact-button: asks MainWindow for compact mode
    // - history-button: opens and closes the history pane or the history sheet (see HistoryHost)
    // - display: keeps the height the display splitter gave it, until a short window pushes it
    // - panel bar: scrolls by its chevrons, fades out at the edges, and accents the button of an open panel
    // - pad: grows in on every way onto the page; the key labels shrink while the keypad is short (see SmallKeyLabels)
    // - compact mode: brings its start size and its row floors (ICompactPage)
    // - keyboard: a typed key presses its key on the page (IKeyboardPage)
    public sealed partial class ScientificPage : Page, ICompactPage, IKeyboardPage
    {
        public CalculatorViewModel ViewModel { get; }

        // the keys of the page by their sign, so a key typed on the keyboard shows pressed on its key
        private readonly PadKeys _keys;

        // the history pane or the history sheet, whichever the page width calls for
        private readonly HistoryHost _history;

        // --- display ---
        // in px
        // (the standard page has its own pair)
        private const double InputLineFontSize = 30;
        private const double HistoryLineFontSize = 16; // calculation line

        // --- row floors ---
        // in px
        // (the display splitter goes no further than these)
        // (the full window and compact mode each have their own pair)
        private const double DisplayFloor = 96; // the display with the caret bar under it
        private const double PadFloor = 252; // the pad; 216 for the keypad + 36 for the panel bar (derived)
        private const double CompactDisplayFloor = 96;
        private const double CompactPadFloor = 220; // (tuned)
        private const double PushBuffer = 4; // room the pad keeps over its floor when it pushes the display divider up

        // --- compact mode ---
        // in px
        private const double CompactStartWidth = 340;
        private const double CompactStartHeight = 520;
        private const double CompactMinWidth = 220; // the angle key and the arrow keys fit in one row

        // --- small key labels ---
        // the key labels shrink by SmallKeyTextScale while the keypad is shorter than SmallKeysBelowHeight
        // (the panel bar keeps its size)
        private const double SmallKeysBelowHeight = 205; // in px; six rows of 32 with their gaps (derived)
        private const double SmallKeyTextScale = 0.8;


        // === constructor ===

        public ScientificPage()
        {
            ViewModel = new CalculatorViewModel(App.Settings, HistoryService.Instance.For(nameof(ScientificPage)));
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
            RestoreDisplayHeight();
            SmallKeyLabels.Attach(Keypad, SmallKeysBelowHeight, SmallKeyTextScale);

            ApplyPanelBarFade();
            AccentPanelButtonsWhileOpen();

            this.Loaded += ScientificPage_Loaded;
        }


        // === compact mode ===

        public Size CompactStartSize => new Size(CompactStartWidth, CompactStartHeight);

        // the sum of:
        // - the two compact row floors
        // - the row of the display divider
        // - the page margin: 4 above + 4 below = 8
        public Size CompactMinSize => new Size(CompactMinWidth,
            CompactDisplayFloor + DividerRow.ActualHeight + CompactPadFloor + 8);

        // compact mode on or off:
        // hides or shows the page header and the history, and swaps the row floors for their compact pair
        public void SetCompactLayout(bool compact)
        {
            _history.SetCompact(compact);
            Header.Visibility = compact ? Visibility.Collapsed : Visibility.Visible;
            DisplayRow.MinHeight = compact ? CompactDisplayFloor : DisplayFloor;
            PadRow.MinHeight = compact ? CompactPadFloor : PadFloor;

            InvalidateMeasure();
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


        // === display divider ===

        // lowers the display when the window is too short for the pad;
        // it stays that low until the display splitter is dragged
        //
        // done while measuring, since a Grid that does not fit is clipped and its SizeChanged never reports that
        protected override Size MeasureOverride(Size availableSize)
        {
            if (!double.IsInfinity(availableSize.Height))
            {
                double header = Header.Visibility == Visibility.Visible ? Header.Height : 0;
                double divider = DividerLine.Height + DividerLine.Margin.Top + DividerLine.Margin.Bottom;
                double room = availableSize.Height - RootGrid.Margin.Top - RootGrid.Margin.Bottom
                    - header - divider - PadRow.MinHeight - PushBuffer;

                if (DisplayRow.Height.Value > room)
                {
                    DisplayRow.Height = new GridLength(Math.Max(DisplayRow.MinHeight, room));
                }
            }

            return base.MeasureOverride(availableSize);
        }

        // gives the display the height it was last dragged to, and saves every later drag of the display splitter
        // (the handlers take handled events too, since the display splitter marks its own as handled)
        private void RestoreDisplayHeight()
        {
            if (PageStateService.Instance.ScientificDisplayHeight is double saved)
            {
                DisplayRow.Height = new GridLength(Math.Max(DisplayFloor, saved));
            }

            DisplaySplitter.AddHandler(ManipulationCompletedEvent, new ManipulationCompletedEventHandler((s, e) => SaveDisplayHeight()), true);
            DisplaySplitter.AddHandler(KeyUpEvent, new KeyEventHandler((s, e) => SaveDisplayHeight()), true);
        }

        // saves the height of the display after the display splitter moved, by the pointer or a key
        // (a height a short window pushed it to is not saved, since the same window does that again)
        private void SaveDisplayHeight()
        {
            PageStateService.Instance.ScientificDisplayHeight = DisplayRow.Height.Value;
        }


        // === panel bar ===

        // the share of the visible panel bar one click on a chevron scrolls
        private const double PanelScrollRatio = 0.7;

        // panel bar: it is laid out for the first time
        private void PanelScroller_Loaded(object sender, RoutedEventArgs e)
        {
            // lays the panel bar out first; it has no scroll range before that, so no chevron would show
            PanelScroller.UpdateLayout();

            UpdatePanelChevrons();
        }

        // panel bar: its width changed
        private void PanelScroller_SizeChanged(object sender, SizeChangedEventArgs e)
        {
            UpdatePanelChevrons();
        }

        // panel bar: it was scrolled
        private void PanelScroller_ViewChanged(object sender, ScrollViewerViewChangedEventArgs e)
        {
            UpdatePanelChevrons();
        }

        // left chevron: scrolls the panel bar to the left
        private void PanelScrollLeft_Click(object sender, RoutedEventArgs e)
        {
            ScrollPanelBar(-1);
        }

        // right chevron: scrolls the panel bar to the right
        private void PanelScrollRight_Click(object sender, RoutedEventArgs e)
        {
            ScrollPanelBar(1);
        }

        // shows a chevron and the fade on each side the panel bar can scroll to
        // (with a pixel of slack, since an offset often lands a fraction short of its end)
        private void UpdatePanelChevrons()
        {
            double offset = PanelScroller.HorizontalOffset;

            bool left = offset > 1;
            bool right = offset < PanelScroller.ScrollableWidth - 1;

            PanelScrollLeft.Visibility = left ? Visibility.Visible : Visibility.Collapsed;
            PanelScrollRight.Visibility = right ? Visibility.Visible : Visibility.Collapsed;

            UpdatePanelFade(left, right);
        }

        private void ScrollPanelBar(int direction)
        {
            double step = PanelScroller.ViewportWidth * PanelScrollRatio;

            PanelScroller.ChangeView(PanelScroller.HorizontalOffset + (direction * step), null, null);
        }

        // --- panel bar fade ---

        // in px; how far in from the edge the panel bar is back at full strength, chevron included
        private const double PanelFadeWidth = 44;

        // the panel bar stays, the panel bar disappears
        // (a mask reads only the alpha)
        private static readonly Color MaskKeep = Color.FromArgb(0xFF, 0xFF, 0xFF, 0xFF);
        private static readonly Color MaskDrop = Color.FromArgb(0x00, 0xFF, 0xFF, 0xFF);

        // fades the panel bar out toward the window edge without painting over it, so the Mica still shows through:
        // - one visual surface captures the panel bar, a second one the gradient of PanelStripMask
        // - a mask brush draws the first with the alpha of the second
        // - a sprite on the empty PanelStripFade shows the result
        // (built like the OpacityMaskView of the Toolkit Labs)
        private void ApplyPanelBarFade()
        {
            Compositor compositor = ElementCompositionPreview.GetElementVisual(PanelStripFade).Compositor;

            CompositionMaskBrush mask = compositor.CreateMaskBrush();
            mask.Source = RedirectOf(PanelScroller);
            mask.Mask = RedirectOf(PanelStripMask);

            // takes its size from the panel bar itself, so no rounding pixel scales the copy
            SpriteVisual sprite = compositor.CreateSpriteVisual();
            sprite.Brush = mask;
            sprite.StartAnimation(nameof(sprite.Size), SizeOf(PanelScroller));

            ElementCompositionPreview.SetElementChildVisual(PanelStripFade, sprite);
        }

        // a brush that shows the element, which itself turns invisible
        // (the size of the brush follows the element)
        //
        // the element is hidden through the opacity of its visual, not through UIElement.Opacity:
        // the capture ignores the first, and hit testing reads only the second, so the panel bar stays clickable
        private static CompositionBrush RedirectOf(UIElement element)
        {
            Visual visual = ElementCompositionPreview.GetElementVisual(element);
            Compositor compositor = visual.Compositor;

            CompositionVisualSurface surface = compositor.CreateVisualSurface();
            surface.SourceVisual = visual;
            surface.StartAnimation(nameof(surface.SourceSize), SizeOf(element));

            visual.Opacity = 0;

            return compositor.CreateSurfaceBrush(surface);
        }

        // follows the size of the element while it changes
        private static ExpressionAnimation SizeOf(UIElement element)
        {
            Visual visual = ElementCompositionPreview.GetElementVisual(element);

            ExpressionAnimation size = visual.Compositor.CreateExpressionAnimation("source.Size");
            size.SetReferenceParameter("source", visual);

            return size;
        }

        // places the stops of the gradient for each side:
        // - side with a fade: nothing under the chevron, then a ramp up to full strength at PanelFadeWidth
        // - side without a fade: every stop on the edge at full strength, which changes nothing
        // (reads the Width of a chevron, since its ActualWidth is still zero on the frame it appears)
        private void UpdatePanelFade(bool fadeLeft, bool fadeRight)
        {
            double width = PanelScroller.ActualWidth;
            double ramp = width > 0 ? Math.Min(0.5, PanelFadeWidth / width) : 0;

            double leftCut = width > 0 ? Math.Min(ramp, PanelScrollLeft.Width / width) : 0;
            double rightCut = width > 0 ? Math.Min(ramp, PanelScrollRight.Width / width) : 0;

            PanelFadeLeftOuter.Color = fadeLeft ? MaskDrop : MaskKeep;
            PanelFadeLeftCut.Color = fadeLeft ? MaskDrop : MaskKeep;
            PanelFadeLeftCut.Offset = fadeLeft ? leftCut : 0;
            PanelFadeLeftInner.Offset = fadeLeft ? ramp : 0;

            PanelFadeRightInner.Offset = fadeRight ? 1 - ramp : 1;
            PanelFadeRightCut.Offset = fadeRight ? 1 - rightCut : 1;
            PanelFadeRightCut.Color = fadeRight ? MaskDrop : MaskKeep;
            PanelFadeRightOuter.Color = fadeRight ? MaskDrop : MaskKeep;
        }


        // === panels ===

        // a key of a panel: closes the panel (the key types through its own Command)
        // (hides every panel, since hiding a closed one changes nothing; a new panel is added here)
        private void FlyoutKey_Click(object sender, RoutedEventArgs e)
        {
            TrigonometryFlyout.Hide();
            FunctionFlyout.Hide();
            CalculusFlyout.Hide();
            NumberTheoryFlyout.Hide();
            ProbabilityFlyout.Hide();
            CoordinatesFlyout.Hide();
            PrefixesFlyout.Hide();
        }

        // shows the button of a panel in the accent color while its panel is open
        // (the look is the FlyoutStates group of SubtleBarButtonStyle)
        private void AccentPanelButtonsWhileOpen()
        {
            foreach (Button button in PanelStrip.Children.OfType<Button>())
            {
                if (button.Flyout == null) continue;

                button.Flyout.Opened += (_, _) => VisualStateManager.GoToState(button, "FlyoutOpen", false);
                button.Flyout.Closed += (_, _) => VisualStateManager.GoToState(button, "FlyoutClosed", false);
            }
        }

        // Trigonometry panel: it closed, after a key or a click beside it, so both latches are released
        private void TrigonometryFlyout_Closed(object sender, object e)
        {
            ViewModel.ResetTrigLatches();
        }


        // === navigation ===

        // the page is back in the visual tree:
        // the pad grows in
        //
        // Loaded rather than OnNavigatedTo, since a cached page is back in the visual tree only by Loaded
        private void ScientificPage_Loaded(object sender, RoutedEventArgs e)
        {
            PadEntrance.Play(Pad);
        }

        // a way onto the page:
        // the decimal key and the angle key read their key labels again and the history list draws its entries again
        //
        // the page is cached, so a setting changed on the settings page reaches it only here
        protected override void OnNavigatedTo(NavigationEventArgs e)
        {
            base.OnNavigatedTo(e);

            ViewModel.RefreshSettingLabels();
            _history.Redraw();
        }


        // === keyboard ===

        public PadKind KeyPad => PadKind.Scientific;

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
