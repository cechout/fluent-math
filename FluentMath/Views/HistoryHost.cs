using FluentMath.Controls;
using FluentMath.ViewModels;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Animation;
using System;

namespace FluentMath.Views
{
    // the place of the history on a calculator page:
    // - wide page: the history pane beside the calculator, with the history splitter between them
    // - narrow page: the history sheet, which slides up over the keypad
    //
    // one history list, moved to whichever of the two is in use
    // (both calculator pages share this class; a page owns the markup and hands its parts in)
    internal sealed class HistoryHost
    {
        // --- history pane ---
        // in px (first cut)
        private const double DockFromWidth = 560; // the page width the history pane shows from
        private const double PaneStartWidth = 240;
        private const double PaneMinWidth = 160;
        private const double CalculatorMinWidth = 300;
        private const double SplitterBandWidth = 9; // the history splitter, with the history divider in its middle

        // --- history sheet ---
        private const double PageMargin = 4; // in px; the page margin the history sheet reaches over to the window edges

        // the slide, on the ease of PadEntrance (first cut)
        private static readonly TimeSpan SlideInTime = TimeSpan.FromMilliseconds(367);
        private static readonly TimeSpan SlideOutTime = TimeSpan.FromMilliseconds(167);
        private const double EaseExponent = 5;

        private readonly FrameworkElement _page;
        private readonly ColumnDefinition _calculatorColumn;
        private readonly ColumnDefinition _splitterColumn;
        private readonly ColumnDefinition _paneColumn;
        private readonly UIElement _splitterLine;
        private readonly UIElement _splitter;
        private readonly Border _dock;
        private readonly Border _sheet;
        private readonly UIElement _dismiss;
        private readonly Button _button;
        private readonly HistoryPanel _panel = new HistoryPanel();
        private readonly TranslateTransform _slide = new TranslateTransform();

        private bool _isCompact;
        private bool _isWide;
        private bool _isOpen; // the history is open, in the history pane or the history sheet; kept until the app ends
        private bool _isSheetShown;
        private double _paneWidth = PaneStartWidth;
        private Storyboard? _sheetMotion;
        private double? _titleBarDivider; // the x last reported for the title bar divider
        private bool _isLoaded; // the page is on screen; a cached page off screen still gets layout passes


        // === constructor ===

        public HistoryHost(FrameworkElement page, CalculatorViewModel viewModel, Button button,
            ColumnDefinition calculatorColumn, ColumnDefinition splitterColumn, ColumnDefinition paneColumn,
            UIElement splitterLine, UIElement splitter, Border dock, Border sheet, UIElement dismiss)
        {
            _page = page;
            _button = button;
            _calculatorColumn = calculatorColumn;
            _splitterColumn = splitterColumn;
            _paneColumn = paneColumn;
            _splitterLine = splitterLine;
            _splitter = splitter;
            _dock = dock;
            _sheet = sheet;
            _dismiss = dismiss;

            _panel.ViewModel = viewModel;
            _panel.EntryRecalled += (s, e) => CloseSheet();

            // lays the history sheet over the caret bar and the keypad, out to the window edges
            double caretBar = (double)Application.Current.Resources["BarKeyHeight"];
            _sheet.Margin = new Thickness(-PageMargin, -caretBar, -PageMargin, -PageMargin);
            _sheet.RenderTransform = _slide;

            _dismiss.Tapped += (s, e) => CloseSheet();
            _page.SizeChanged += (s, e) => Update();

            // keeps the title bar divider over the history divider, which any layout pass can move
            _page.LayoutUpdated += (s, e) => ReportTitleBarDivider();
            _page.Loaded += (s, e) =>
            {
                _isLoaded = true;
                ReportTitleBarDivider();
            };
            _page.Unloaded += (s, e) =>
            {
                _isLoaded = false;
                ReportTitleBarDivider();
            };

            Update();
        }


        // === public api ===

        // false in compact mode, which shows no history
        public bool IsAvailable => !_isCompact;

        // opens or closes the history
        public void Toggle()
        {
            if (_isCompact) return;

            _isOpen = !_isOpen;
            Update(animated: true);
        }

        // compact mode on or off: hides the history, or shows it again as it was
        public void SetCompact(bool compact)
        {
            _isCompact = compact;
            Update();
        }

        // draws the history entries again, for a changed decimal mark or digit grouping
        public void Redraw() => _panel.Redraw();


        // === history pane ===

        // shows the history where it belongs: in the history pane, in the history sheet, or nowhere
        // (animated for a toggle only; a page that turns wide or narrow moves the open history at once)
        private void Update(bool animated = false)
        {
            _isWide = !_isCompact && _page.ActualWidth >= DockFromWidth;

            ShowDock(_isOpen && _isWide);
            ShowSheet(_isOpen && !_isWide && !_isCompact, animated);
            ShowPressed();
        }

        // shows or hides the history pane;
        // it keeps its width as the window changes, and the calculator takes the rest
        private void ShowDock(bool show)
        {
            bool shown = _dock.Visibility == Visibility.Visible;

            if (!show)
            {
                if (shown) _paneWidth = PaneWidthNow();

                _dock.Visibility = Visibility.Collapsed;
                _splitterLine.Visibility = Visibility.Collapsed;
                _splitter.Visibility = Visibility.Collapsed;
                _calculatorColumn.MinWidth = 0;
                _splitterColumn.Width = new GridLength(0);
                _paneColumn.MinWidth = 0;
                _paneColumn.Width = new GridLength(0);
                return;
            }

            if (shown) _paneWidth = PaneWidthNow();

            // narrows a wide history pane before the calculator gets narrower than CalculatorMinWidth
            double room = _page.ActualWidth - 2 * PageMargin - SplitterBandWidth - CalculatorMinWidth;
            _paneWidth = Math.Max(PaneMinWidth, Math.Min(_paneWidth, room));

            MoveTo(_dock);
            _dock.Visibility = Visibility.Visible;
            _splitterLine.Visibility = Visibility.Visible;
            _splitter.Visibility = Visibility.Visible;
            _calculatorColumn.MinWidth = CalculatorMinWidth;
            _splitterColumn.Width = new GridLength(SplitterBandWidth);
            _paneColumn.MinWidth = PaneMinWidth;
            _paneColumn.Width = new GridLength(_paneWidth);
        }


        // tells the title bar divider the x of the history divider in the window;
        // null while the history pane is hidden or the page is off screen
        private void ReportTitleBarDivider()
        {
            double? x = null;
            if (_isLoaded && _splitterLine.Visibility == Visibility.Visible)
            {
                x = _splitterLine.TransformToVisual(null).TransformPoint(new Windows.Foundation.Point(0, 0)).X;
            }

            if (x == _titleBarDivider) return;

            _titleBarDivider = x;
            MainWindow.Instance.ShowTitleBarDivider(this, x);
        }

        // the width of the history pane as it is set, which a layout pass may not have made actual yet
        private double PaneWidthNow()
        {
            return _paneColumn.Width.IsAbsolute ? _paneColumn.Width.Value : _paneColumn.ActualWidth;
        }


        // === history sheet ===

        // closes the history while it shows in the history sheet
        // (called by a tap beside the history sheet and by a click on a history entry)
        private void CloseSheet()
        {
            if (!_isSheetShown) return;

            _isOpen = false;
            Update(animated: true);
        }

        // shows or hides the history sheet, sliding up or down when animated
        private void ShowSheet(bool show, bool animated)
        {
            if (show == _isSheetShown) return;
            _isSheetShown = show;

            _dismiss.Visibility = show ? Visibility.Visible : Visibility.Collapsed;

            if (show)
            {
                MoveTo(_sheet);
                _sheet.Visibility = Visibility.Visible;

                if (!animated)
                {
                    _sheetMotion?.Stop();
                    _slide.Y = 0;
                    return;
                }

                // lays the history sheet out first, since the slide starts from its height
                _sheet.UpdateLayout();
                Slide(_sheet.ActualHeight, 0, SlideInTime, null);
                return;
            }

            if (!animated)
            {
                _sheetMotion?.Stop();
                _sheet.Visibility = Visibility.Collapsed;
                return;
            }

            Slide(_slide.Y, _sheet.ActualHeight, SlideOutTime, () =>
            {
                if (!_isSheetShown) _sheet.Visibility = Visibility.Collapsed;
            });
        }

        // slides the history sheet from one offset to another; done runs at the end
        private void Slide(double from, double to, TimeSpan time, Action? done)
        {
            _sheetMotion?.Stop();

            var animation = new DoubleAnimation
            {
                From = from,
                To = to,
                Duration = new Duration(time),
                EasingFunction = new ExponentialEase { EasingMode = EasingMode.EaseOut, Exponent = EaseExponent }
            };
            Storyboard.SetTarget(animation, _slide);
            Storyboard.SetTargetProperty(animation, nameof(TranslateTransform.Y));

            var storyboard = new Storyboard();
            storyboard.Children.Add(animation);
            if (done != null) storyboard.Completed += (s, e) => done();

            _sheetMotion = storyboard;
            storyboard.Begin();
        }


        // === helpers ===

        // moves the one history list into the history pane or the history sheet
        private void MoveTo(Border host)
        {
            if (_panel.Parent == host) return;
            if (_panel.Parent is Border previous) previous.Child = null;

            host.Child = _panel;
        }

        // history-button: an accent button while the history is open
        private void ShowPressed()
        {
            bool on = _isOpen && !_isCompact;
            string style = on ? "AccentButtonStyle" : "SubtleBarButtonStyle";

            _button.Style = (Style)Application.Current.Resources[style];
        }
    }
}
