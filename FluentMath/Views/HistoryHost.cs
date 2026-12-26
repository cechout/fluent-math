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
        private bool _isDockOpen; // closed the first time, then remembered for the session
        private bool _isSheetOpen;
        private double _paneWidth = PaneStartWidth;
        private Storyboard? _sheetMotion;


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

            Update();
        }


        // === public api ===

        // compact mode shows no history
        public bool IsAvailable => !_isCompact;

        public void Toggle()
        {
            if (_isCompact) return;

            if (_isWide)
            {
                _isDockOpen = !_isDockOpen;
                Update();
            }
            else if (_isSheetOpen) CloseSheet();
            else OpenSheet();
        }

        public void SetCompact(bool compact)
        {
            _isCompact = compact;
            if (compact) CloseSheet(animated: false);

            Update();
        }

        // a way back to the page; the settings may have changed the decimal mark
        public void Redraw() => _panel.Redraw();


        // === docking ===

        private void Update()
        {
            bool wide = !_isCompact && _page.ActualWidth >= DockFromWidth;
            if (wide && !_isWide) CloseSheet(animated: false);
            _isWide = wide;

            ShowDock(wide && _isDockOpen);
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


        // the width the splitter or the last show left, before the layout pass that makes it actual
        private double PaneWidthNow()
        {
            return _paneColumn.Width.IsAbsolute ? _paneColumn.Width.Value : _paneColumn.ActualWidth;
        }


        // === sheet ===

        private void OpenSheet()
        {
            _isSheetOpen = true;
            ShowPressed();

            MoveTo(_sheet);
            _sheet.Visibility = Visibility.Visible;
            _dismiss.Visibility = Visibility.Visible;

            // the height is only known after a layout pass
            _sheet.UpdateLayout();
            Slide(_sheet.ActualHeight, 0, SlideInTime, null);
        }

        private void CloseSheet() => CloseSheet(animated: true);

        private void CloseSheet(bool animated)
        {
            if (!_isSheetOpen) return;

            _isSheetOpen = false;
            ShowPressed();
            _dismiss.Visibility = Visibility.Collapsed;

            if (!animated)
            {
                _sheetMotion?.Stop();
                _sheet.Visibility = Visibility.Collapsed;
                return;
            }

            Slide(_slide.Y, _sheet.ActualHeight, SlideOutTime, () =>
            {
                if (!_isSheetOpen) _sheet.Visibility = Visibility.Collapsed;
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
            bool on = _isWide ? _isDockOpen : _isSheetOpen;
            string style = on ? "AccentButtonStyle" : "SubtleBarButtonStyle";

            _button.Style = (Style)Application.Current.Resources[style];
        }
    }
}
