using FluentMath.Controls;
using FluentMath.ViewModels;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Animation;
using System;

namespace FluentMath.Views
{
    // where a calculator shows its history:
    // docked in a pane beside the calculator once the page is wide enough, with a splitter between them,
    // else in a sheet that slides up over the pad; one HistoryPanel, moved to whichever is in use
    // (the page owns the markup and hands its parts in, both calculator pages share this)
    internal sealed class HistoryHost
    {
        // --- docking ---
        // in px; first cut
        private const double DockFromWidth = 560; // the page width the pane docks from
        private const double PaneStartWidth = 240;
        private const double PaneMinWidth = 160;
        private const double CalculatorMinWidth = 300;
        private const double SplitterBandWidth = 9; // the grab band, the divider in its middle

        // --- sheet ---
        // the page margin the sheet reaches over to the window edges, in px
        private const double PageMargin = 4;
        // the slide, with the pad entrance ease; first cut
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
        private bool _isOpen; // closed the first time, then kept for the session, narrow or wide
        private bool _isSheetShown;
        private double _paneWidth = PaneStartWidth;
        private Storyboard? _sheetMotion;
        private double? _titleBarDivider; // where the divider was last reported to the title bar
        private bool _isLoaded; // a cached page off screen still sees every layout pass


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

            // from just under the input line, over the caret bar and the pad, to the window edges
            double caretBar = (double)Application.Current.Resources["BarKeyHeight"];
            _sheet.Margin = new Thickness(-PageMargin, -caretBar, -PageMargin, -PageMargin);
            _sheet.RenderTransform = _slide;

            _dismiss.Tapped += (s, e) => CloseSheet();
            _page.SizeChanged += (s, e) => Update();

            // the title bar continues the divider; any layout pass can move it, a drag or a resize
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

        // compact mode shows no history
        public bool IsAvailable => !_isCompact;

        public void Toggle()
        {
            if (_isCompact) return;

            _isOpen = !_isOpen;
            Update(animated: true);
        }

        public void SetCompact(bool compact)
        {
            _isCompact = compact;
            Update();
        }

        // a way back to the page; the settings may have changed the decimal mark
        public void Redraw() => _panel.Redraw();


        // === docking ===

        // open or closed stays as it was across a change between narrow and wide, only the place changes
        // (that change is not animated; a toggle is)
        private void Update(bool animated = false)
        {
            _isWide = !_isCompact && _page.ActualWidth >= DockFromWidth;

            ShowDock(_isOpen && _isWide);
            ShowSheet(_isOpen && !_isWide && !_isCompact, animated);
            ShowPressed();
        }

        // the pane keeps its width as the window changes, the calculator takes the rest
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

            // a pane dragged wide gives way before the calculator gets narrower than its floor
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


        // the x of the line in the window, null while the pane is not docked or the page is not shown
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

        // the width the splitter or the last show left, before the layout pass that makes it actual
        private double PaneWidthNow()
        {
            return _paneColumn.Width.IsAbsolute ? _paneColumn.Width.Value : _paneColumn.ActualWidth;
        }


        // === sheet ===

        // a tap beside the sheet or a click on an entry closes it
        private void CloseSheet()
        {
            if (!_isSheetShown) return;

            _isOpen = false;
            Update(animated: true);
        }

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

                // the height is only known after a layout pass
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

        private void MoveTo(Border host)
        {
            if (_panel.Parent == host) return;
            if (_panel.Parent is Border previous) previous.Child = null;

            host.Child = _panel;
        }

        // a toggle that switches a mode is an accent key while on
        private void ShowPressed()
        {
            bool on = _isOpen && !_isCompact;
            string style = on ? "AccentButtonStyle" : "SubtleBarButtonStyle";

            _button.Style = (Style)Application.Current.Resources[style];
        }
    }
}
