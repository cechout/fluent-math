using FluentMath.Distribution;
using FluentMath.Persistence.Models;
using FluentMath.Persistence.Services;
using FluentMath.Views;
using Microsoft.UI;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Input;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media.Animation;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using Windows.Foundation;
using Windows.Graphics;
using WinUIEx;
using WindowState = FluentMath.Persistence.Models.WindowState;

namespace FluentMath
{
    // the main window:
    // the title bar and the navigation view, whose frame shows every page
    //
    // - title bar: a Grid of its own; its buttons are cut out of the drag area, its app title gives way
    // - update pill: shows while an update waits and opens the update dialog
    // - navigation view: shows the page of a navigation entry; "What's New" opens the release history
    // - compact mode: shrinks the window around the current page and leads back (the page brings its sizes, see
    //   ICompactPage)
    // - window state: position, size and maximized come back with the next start
    // - theme: reaches the page and the caption buttons
    public sealed partial class MainWindow : Window
    {
        // === win32 api imports ===

        // the bounds of the drawn window frame, without the invisible resize border
        // https://learn.microsoft.com/en-us/windows/win32/api/dwmapi/nf-dwmapi-dwmgetwindowattribute
        [DllImport("dwmapi.dll")]
        private static extern int DwmGetWindowAttribute(IntPtr hwnd, int attribute, out NativeRect value, int size);

        private const int DwmExtendedFrameBounds = 9; // DWMWA_EXTENDED_FRAME_BOUNDS

        [StructLayout(LayoutKind.Sequential)]
        private struct NativeRect
        {
            public int Left;
            public int Top;
            public int Right;
            public int Bottom;
        }


        // === fields ===

        public static MainWindow Instance { get; private set; }

        // the physical keyboard and the clipboard, for the page the frame shows
        public KeyboardRouter Keyboard { get; }

        private const string WindowKey = "Main"; // the entry of the main window in window-state.json

        // --- full window ---
        // in px
        private const double FullStartWidth = 330;
        private const double FullStartHeight = 500;
        private const double FullMinWidth = 300;
        private const double FullMinHeight = 460;

        // --- compact window ---
        // in px
        // (the sizes come from the page, see ICompactPage)
        private const double CompactEdgeGap = 10; // to the top and right edge of the work area
        private const double CompactFloorBuffer = 8; // room over the least size of the page, for pixel rounding
        private const double CompactReturnKeyOverhang = 2; // how far the return-button reaches past the top edge

        private readonly WindowManager _windowManager;
        private double? _pageMinHeight; // in px; the floor of a page that needs more than FullMinHeight
        private object? _pageMinHeightOwner; // the page that raised it (see SetPageMinHeight)
        private bool _isClosed; // the pages unload after Closed, when the window manager has nothing left to size

        // --- way back from compact mode ---
        // (the size a page was dragged to in compact mode is in PageStateService)
        private bool _isCompact;
        private RectInt32 _fullBounds; // the full window as it was before compact mode, not maximized
        private bool _fullWasMaximized;

        // --- title bar ---
        private const double TitleBarDeactivatedOpacity = 0.5; // TitleBarDeactivatedOpacity of the WinUI TitleBar


        // === constructor ===

        public MainWindow()
        {
            this.InitializeComponent();
            Instance = this;
            Keyboard = new KeyboardRouter((UIElement)Content, MainFrame);
            this.AppWindow.SetIcon("Assets\\Icon\\Icon.ico");

            // opens on the start page of the settings and selects its navigation entry
            // (found by its tag, since the list starts with a header)
            string startTag = SettingsService.Instance.StartupPage.ToString();
            ShowPage(PageForTag(startTag) ?? typeof(StandardPage));
            NavView.SelectedItem = NavView.MenuItems.OfType<NavigationViewItem>().First(item => (string)item.Tag == startTag);

            // extends the window content into the caption area, where AppTitleBar stands in for the system title bar;
            // the caption buttons are transparent, so the Mica shows through
            AppWindow.TitleBar.PreferredTheme = TitleBarTheme.UseDefaultAppMode;
            AppWindow.TitleBar.ExtendsContentIntoTitleBar = true;

            if (AppWindow.TitleBar.ExtendsContentIntoTitleBar)
            {
                AppWindow.TitleBar.PreferredHeightOption = TitleBarHeightOption.Standard;
                AppWindow.TitleBar.ButtonBackgroundColor = Colors.Transparent;
                AppWindow.TitleBar.ButtonInactiveBackgroundColor = Colors.Transparent;
            }

            // makes the whole title bar drag the window
            // (its buttons are cut out of that, see UpdateTitleBarPassthrough)
            this.SetTitleBar(AppTitleBar);
            this.Activated += MainWindow_Activated;

            ApplyTheme(SettingsService.Instance.AppTheme);
            SettingsService.Instance.ThemeChanged += ApplyTheme;

            // sets the floor of the window first, then the saved bounds or the start size
            _windowManager = WindowManager.Get(this);
            _windowManager.MinWidth = FullMinWidth;
            _windowManager.MinHeight = FullMinHeight;
            RestoreWindowState();

            AppWindow.Changed += AppWindow_Changed;
            this.Closed += MainWindow_Closed;

            // starts the update check last; it runs in the background and only ever adds the update pill
            UpdateService.Instance.UpdateStateChanged += ShowUpdatePill;
            UpdateService.Instance.Start(this.GetWindowHandle());
        }


        // === title bar ===

        // the window was activated or deactivated:
        // the title bar dims while another window is active, as the WinUI TitleBar does
        private void MainWindow_Activated(object sender, WindowActivatedEventArgs args)
        {
            bool inactive = args.WindowActivationState == WindowActivationState.Deactivated;

            AppTitleText.Opacity = inactive ? TitleBarDeactivatedOpacity : 1;
            AppTitleIcon.Opacity = inactive ? TitleBarDeactivatedOpacity : 1;
            UpdatePillButton.Opacity = inactive ? TitleBarDeactivatedOpacity : 1;

            if (inactive) Keyboard.ReleaseHeld(); // releases a held key, whose key up goes to the other window
        }

        // the page whose history divider the title bar divider continues
        private object? _titleBarDividerOwner;

        // title bar divider:
        // shows it at x in the window; null hides it
        // (a page only hides what it showed itself, since the next page may have reported first)
        public void ShowTitleBarDivider(object owner, double? x)
        {
            if (x is double left)
            {
                _titleBarDividerOwner = owner;
                TitleBarDivider.Margin = new Thickness(left, 0, 0, 0);
                TitleBarDivider.Visibility = Visibility.Visible;
                return;
            }

            if (_titleBarDividerOwner != owner) return;

            _titleBarDividerOwner = null;
            TitleBarDivider.Visibility = Visibility.Collapsed;
        }

        // title bar: its buttons and its app title follow the new size
        private void AppTitleBar_SizeChanged(object sender, SizeChangedEventArgs e) => UpdateTitleBarLayout();

        // update pill and return-button: they appear and go without the title bar changing its size
        private void TitleBarElement_SizeChanged(object sender, SizeChangedEventArgs e) => UpdateTitleBarLayout();

        private void UpdateTitleBarLayout()
        {
            FitTitle();
            UpdateTitleBarPassthrough();
        }

        // app title: trims it in a narrow window, so the update pill never gets under the caption buttons
        private void FitTitle()
        {
            if (Content?.XamlRoot == null) return;

            double captionButtons = AppWindow.TitleBar.RightInset / Content.XamlRoot.RasterizationScale;

            double others = AppTitleText.Margin.Left + AppTitleText.Margin.Right;
            for (int column = 0; column < AppTitleBar.ColumnDefinitions.Count; column++)
            {
                GridLength width = AppTitleBar.ColumnDefinitions[column].Width;
                if (width.IsAbsolute || (width.IsAuto && column != Grid.GetColumn(AppTitleText)))
                {
                    others += AppTitleBar.ColumnDefinitions[column].ActualWidth;
                }
            }

            AppTitleText.MaxWidth = Math.Max(0, AppTitleBar.ActualWidth - captionButtons - others);
        }

        // cuts the return-button and the update pill out of the drag area, as passthrough rects in window pixels;
        // called again whenever one of them appears, goes or moves
        //
        // SetTitleBar makes the whole title bar drag the window, so a button in it would never see a click
        private void UpdateTitleBarPassthrough()
        {
            if (Content?.XamlRoot == null) return;

            double scale = Content.XamlRoot.RasterizationScale;
            var rects = new List<RectInt32>();

            foreach (FrameworkElement element in new FrameworkElement[] { CompactReturnButton, UpdatePillButton })
            {
                if (element.Visibility != Visibility.Visible || element.ActualWidth <= 0) continue;

                Rect bounds = element.TransformToVisual(null).TransformBounds(
                    new Rect(0, 0, element.ActualWidth, element.ActualHeight));

                rects.Add(new RectInt32(
                    (int)Math.Round(bounds.X * scale),
                    (int)Math.Round(bounds.Y * scale),
                    (int)Math.Round(bounds.Width * scale),
                    (int)Math.Round(bounds.Height * scale)));
            }

            InputNonClientPointerSource.GetForWindowId(AppWindow.Id)
                .SetRegionRects(NonClientRegionKind.Passthrough, rects.ToArray());
        }

        // --- update pill ---

        // shows the update pill with the waiting version while there is one, never in compact mode;
        // "Update" stands in for a store update GitHub cannot name yet
        private void ShowUpdatePill()
        {
            UpdateService service = UpdateService.Instance;

            string versionLabel = UpdateService.VersionLabel(service.Latest?.Version);
            UpdatePillText.Text = versionLabel.Length > 0 ? versionLabel : "Update";

            UpdatePillButton.Visibility = service.IsUpdateAvailable && !_isCompact ? Visibility.Visible : Visibility.Collapsed;

            // fits the title bar after the next layout, since a button that just went raises no SizeChanged
            DispatcherQueue.TryEnqueue(DispatcherQueuePriority.Low, UpdateTitleBarLayout);
        }

        private async void UpdatePillButton_Click(object sender, RoutedEventArgs e)
        {
            await UpdateDialog.ShowAsync(Content.XamlRoot, UpdateService.Instance.Latest);
        }

        // ends the app for the update script, which waits for this process;
        // MainWindow_Closed saves what still waits
        public void ExitForUpdate()
        {
            this.Close();
        }


        // === navigation view ===

        // a click on a navigation entry: its page shows, or the release history opens
        private void NavView_ItemInvoked(NavigationView sender, NavigationViewItemInvokedEventArgs args)
        {
            if (args.InvokedItemContainer.Tag?.ToString() == "WhatsNew")
            {
                _ = ShowReleaseNotesAsync();
                return;
            }

            Type? page = PageForTag(args.InvokedItemContainer.Tag.ToString());

            // a click on the entry of the shown page changes nothing; navigating would load the page onto itself
            if (page == null || MainFrame.CurrentSourcePageType == page) return;

            ShowPage(page);
        }

        // the page of a navigation entry; null for a tag without a page
        private static Type? PageForTag(string? itemTag)
        {
            return itemTag switch
            {
                "Standard" => typeof(StandardPage),
                "Scientific" => typeof(ScientificPage),
                "Currency" => typeof(CurrencyPage),
                "Volume" => typeof(VolumePage),
                "Length" => typeof(LengthPage),
                "Settings" => typeof(SettingsPage),
                _ => null
            };
        }

        // opens the release history;
        // the theme is handed over, since a dialog sits beside the window content, where the app sets it
        private async Task ShowReleaseNotesAsync()
        {
            var dialog = new ReleaseNotesDialog
            {
                XamlRoot = Content.XamlRoot,
                RequestedTheme = Content is FrameworkElement root ? root.ActualTheme : ElementTheme.Default
            };

            await dialog.ShowAsync();
        }

        // shows the page without a transition of the frame
        // (the pages with a keypad bring their own, see PadEntrance)
        private void ShowPage(Type page)
        {
            MainFrame.Navigate(page, null, new SuppressNavigationTransitionInfo());
        }


        // === compact mode ===

        // shrinks the window around the current page and keeps it on top of every other one
        //
        // the window keeps its OverlappedPresenter and changes three things on it: on top, no minimize, no maximize;
        // the CompactOverlay presenter would do that alone, but cannot be resized
        // (it drops the resize border, Windows App SDK 2.5.1)
        public void EnterCompactMode()
        {
            if (_isCompact || MainFrame.Content is not ICompactPage page) return;

            OverlappedPresenter presenter = (OverlappedPresenter)AppWindow.Presenter;

            // restores a maximized window first, so _fullBounds holds its normal bounds
            _fullWasMaximized = presenter.State == OverlappedPresenterState.Maximized;
            if (_fullWasMaximized) presenter.Restore();

            _fullBounds = new RectInt32(AppWindow.Position.X, AppWindow.Position.Y,
                AppWindow.Size.Width, AppWindow.Size.Height);

            presenter.IsAlwaysOnTop = true;
            presenter.IsMinimizable = false;
            presenter.IsMaximizable = false;

            // the floor of the window:
            // the title bar, the least size of the page, the buffer and the invisible resize border
            // (WindowManager counts the outer window, which includes that border)
            double scale = Content.XamlRoot.RasterizationScale;
            double borderWidth = (AppWindow.Size.Width - AppWindow.ClientSize.Width) / scale;
            double borderHeight = (AppWindow.Size.Height - AppWindow.ClientSize.Height) / scale;

            _windowManager.MinWidth = page.CompactMinSize.Width + borderWidth;
            _windowManager.MinHeight = AppTitleBar.ActualHeight + page.CompactMinSize.Height + borderHeight
                + CompactFloorBuffer;

            // the return-button takes the size of the close button, the one caption button left in compact mode
            CompactReturnButton.Width = AppWindow.TitleBar.RightInset / scale;
            CompactReturnButton.Height = (AppWindow.TitleBar.Height / scale) + CompactReturnKeyOverhang;
            CompactReturnButton.Margin = new Thickness(0, -CompactReturnKeyOverhang, 0, 0);
            CompactReturnButton.Padding = new Thickness(0, CompactReturnKeyOverhang, 0, 0);

            // lays the page out for compact mode before the window shrinks,
            // so no layout pass sees it small with the row floors of the full window
            _isCompact = true;
            ShowCompactChrome(true);

            CompactSize? dragged = PageStateService.Instance.GetCompactSize(page.GetType().Name);
            Size size = dragged != null ? new Size(dragged.Width, dragged.Height) : page.CompactStartSize;
            this.SetWindowSize(size.Width, size.Height);
            PinCompactWindow();
        }

        // leads back to the full window as it was
        //
        // the bounds come first, then the maximize, so a later restore gives the size before compact mode
        public void ExitCompactMode()
        {
            if (!_isCompact) return;

            SaveCompactSize();

            OverlappedPresenter presenter = (OverlappedPresenter)AppWindow.Presenter;
            presenter.IsAlwaysOnTop = false;
            presenter.IsMinimizable = true;
            presenter.IsMaximizable = true;

            _windowManager.MinWidth = FullMinWidth;
            _windowManager.MinHeight = Math.Max(FullMinHeight, _pageMinHeight ?? 0);

            AppWindow.MoveAndResize(_fullBounds);
            if (_fullWasMaximized) presenter.Maximize();

            _isCompact = false;
            ShowCompactChrome(false);
        }

        // raises the least height of the full window for a page (a converter in extended mode); null = the default
        // - a window below the new floor: grows down to it, and up where the screen ends
        // - null from another page than the one that raised it: changes nothing, since the page left unloads after
        //   the next one has loaded
        public void SetPageMinHeight(object page, double? height)
        {
            if (height == null && _pageMinHeightOwner != page) return;

            _pageMinHeightOwner = height == null ? null : page;
            _pageMinHeight = height;
            if (_isCompact || _isClosed) return;

            double minHeight = Math.Max(FullMinHeight, height ?? 0);
            _windowManager.MinHeight = minHeight;

            if (AppWindow.Presenter is OverlappedPresenter { State: OverlappedPresenterState.Maximized }) return;

            double scale = this.GetDpiForWindow() / 96.0;
            int minPixels = (int)Math.Ceiling(minHeight * scale);
            if (AppWindow.Size.Height >= minPixels) return;

            RectInt32 work = DisplayArea.GetFromWindowId(AppWindow.Id, DisplayAreaFallback.Nearest).WorkArea;
            int y = Math.Max(work.Y, Math.Min(AppWindow.Position.Y, work.Y + work.Height - minPixels));
            AppWindow.MoveAndResize(new RectInt32(AppWindow.Position.X, y, AppWindow.Size.Width, minPixels));
        }

        // moves the compact window to the top right of the work area of its screen, CompactEdgeGap from both edges;
        // the gap is measured to the drawn window frame, so the invisible resize border is counted back in
        private void PinCompactWindow()
        {
            double scale = Content.XamlRoot.RasterizationScale;
            int gap = (int)Math.Round(CompactEdgeGap * scale);

            RectInt32 work = DisplayArea.GetFromWindowId(AppWindow.Id, DisplayAreaFallback.Nearest).WorkArea;

            int rightBorder = 0;
            int topBorder = 0;

            if (DwmGetWindowAttribute(this.GetWindowHandle(), DwmExtendedFrameBounds, out NativeRect frame,
                Marshal.SizeOf<NativeRect>()) == 0)
            {
                rightBorder = AppWindow.Position.X + AppWindow.Size.Width - frame.Right;
                topBorder = frame.Top - AppWindow.Position.Y;
            }

            AppWindow.Move(new PointInt32(
                work.X + work.Width - gap - AppWindow.Size.Width + rightBorder,
                work.Y + gap - topBorder));
        }

        // compact mode on or off:
        // the title bar keeps only the return-button and the close button, and the page changes its layout
        private void ShowCompactChrome(bool compact)
        {
            NavView.IsPaneOpen = false;
            NavView.IsPaneToggleButtonVisible = !compact;

            AppTitleIcon.Visibility = compact ? Visibility.Collapsed : Visibility.Visible;
            AppTitleText.Visibility = compact ? Visibility.Collapsed : Visibility.Visible;
            CompactReturnButton.Visibility = compact ? Visibility.Visible : Visibility.Collapsed;
            ShowUpdatePill();

            if (MainFrame.Content is ICompactPage page)
            {
                page.SetCompactLayout(compact);
            }
        }

        // return-button: leads back to the full window
        private void CompactReturnButton_Click(object sender, RoutedEventArgs e)
        {
            ExitCompactMode();
        }

        // saves the size the current page was dragged to in compact mode, for its next way in
        // (the scale comes from the window handle, which still answers while the window closes)
        private void SaveCompactSize()
        {
            double scale = this.GetDpiForWindow() / 96.0;
            PageStateService.Instance.SetCompactSize(MainFrame.Content.GetType().Name,
                AppWindow.Size.Width / scale, AppWindow.Size.Height / scale);
        }


        // === window state ===

        // opens the window at its saved bounds, or at the start size when they are on no monitor;
        // a saved maximize applies either way
        private void RestoreWindowState()
        {
            WindowState? saved = WindowStateService.Instance.GetState(WindowKey);
            RectInt32 bounds = saved != null ? new RectInt32(saved.X, saved.Y, saved.Width, saved.Height) : default;

            if (bounds.Width > 0 && bounds.Height > 0 && IsOnScreen(bounds))
            {
                AppWindow.MoveAndResize(bounds);
            }
            else
            {
                this.SetWindowSize(FullStartWidth, FullStartHeight);
            }

            if (saved?.IsMaximized == true) ((OverlappedPresenter)AppWindow.Presenter).Maximize();
        }

        private void AppWindow_Changed(AppWindow sender, AppWindowChangedEventArgs args)
        {
            if (args.DidPositionChange || args.DidSizeChange || args.DidPresenterChange) SaveWindowState();
        }

        // saves the bounds the next start opens with:
        // - minimized or hidden: nothing, since the rect means nothing then
        // - compact mode: the full window kept for the way back, so a restart opens the full window
        // - maximized: the saved rect it returns to, marked as maximized
        // - else: the bounds as they are
        private void SaveWindowState()
        {
            OverlappedPresenter presenter = (OverlappedPresenter)AppWindow.Presenter;
            if (presenter.State == OverlappedPresenterState.Minimized || !AppWindow.IsVisible) return;

            WindowState state;
            if (_isCompact)
            {
                state = StateOf(_fullBounds, _fullWasMaximized);
            }
            else if (presenter.State == OverlappedPresenterState.Maximized)
            {
                WindowState? existing = WindowStateService.Instance.GetState(WindowKey);
                state = existing != null
                    ? new WindowState { X = existing.X, Y = existing.Y, Width = existing.Width, Height = existing.Height }
                    : new WindowState();
                state.IsMaximized = true;
            }
            else
            {
                state = StateOf(new RectInt32(AppWindow.Position.X, AppWindow.Position.Y,
                    AppWindow.Size.Width, AppWindow.Size.Height), false);
            }

            WindowStateService.Instance.SetState(WindowKey, state);
        }

        private static WindowState StateOf(RectInt32 bounds, bool isMaximized)
        {
            return new WindowState
            {
                X = bounds.X,
                Y = bounds.Y,
                Width = bounds.Width,
                Height = bounds.Height,
                IsMaximized = isMaximized
            };
        }

        // whether the bounds overlap the work area of any monitor
        // (a monitor taken away or arranged differently can leave a saved rect on none)
        //
        // indexed, since a foreach over FindAll throws an InvalidCastException in the WinRT projection
        private static bool IsOnScreen(RectInt32 bounds)
        {
            var displayAreas = DisplayArea.FindAll();
            for (int i = 0; i < displayAreas.Count; i++)
            {
                RectInt32 work = displayAreas[i].WorkArea;
                if (bounds.X < work.X + work.Width && bounds.X + bounds.Width > work.X
                    && bounds.Y < work.Y + work.Height && bounds.Y + bounds.Height > work.Y)
                {
                    return true;
                }
            }

            return false;
        }

        // the window closed:
        // whatever still waits on a debounce goes to disk before the process ends;
        // a window closed in compact mode saves its size here, which else only ExitCompactMode does
        private void MainWindow_Closed(object sender, WindowEventArgs args)
        {
            _isClosed = true;
            if (_isCompact) SaveCompactSize();

            PersistenceService.Instance.FlushAll();
        }


        // === theming ===

        // applies a theme to the window content and to the caption buttons
        // (the caption buttons only follow PreferredTheme)
        private void ApplyTheme(string themeTag)
        {
            if (this.Content is FrameworkElement rootElement)
            {
                rootElement.RequestedTheme = themeTag switch
                {
                    "Light" => ElementTheme.Light,
                    "Dark" => ElementTheme.Dark,
                    _ => ElementTheme.Default
                };
            }

            AppWindow.TitleBar.PreferredTheme = themeTag switch
            {
                "Light" => TitleBarTheme.Light,
                "Dark" => TitleBarTheme.Dark,
                _ => TitleBarTheme.UseDefaultAppMode
            };
        }
    }
}
