using CommunityToolkit.WinUI.Controls;
using FluentMath.Distribution;
using FluentMath.Models;
using FluentMath.Models.Converters;
using FluentMath.Persistence.Models;
using FluentMath.Persistence.Services;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Microsoft.Windows.AppLifecycle;
using Microsoft.Windows.Storage.Pickers;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Threading.Tasks;
using Windows.UI;
using Windows.UI.Text;

namespace FluentMath.Views
{
    // the settings page:
    // shows the settings of SettingsService and writes every change back at once
    //
    // - general, calculator, converter: the settings themselves
    // - backup and reset: opens the app data folder, exports, imports and resets the saved files
    // - about and open source: the version, the update card and the links
    // - header icons: all hidden at once in a narrow window
    //
    // not cached, so it is built again on every way onto it
    public sealed partial class SettingsPage : Page
    {
        // the constructor fills the controls; their change handlers write nothing until it is done
        private bool _isLoading = true;

        // --- text icons ---
        // sizes in px
        // (weights: 300 = light, 400 = normal, as the key labels, 700 = bold)
        private const double NumberFormatIconSize = 17; // "×10ⁿ"; drawn about twice as wide as this size
        private const ushort NumberFormatIconWeight = 400;
        private const double SeparatorsIconSize = 18; // "0,1"
        private const ushort SeparatorsIconWeight = 400;
        private const double PrecisionIconSize = 17; // ".00"
        private const ushort PrecisionIconWeight = 400;
        private const double IconOverhang = 30; // how far a text icon may draw past its box on either side
        private const double IconBoxSize = 20; // the platform value of SettingsCardHeaderIconMaxSize

        // --- header icons ---
        // in px, the card width; the toolkit value of SettingsCardWrapNoIconThreshold
        private const double HeaderIconsMinWidth = 286;

        // every card and expander with a header icon, and that icon for the way back
        private readonly List<(Control Element, IconElement Icon)> _headerIcons = new();
        private bool _headerIconsShown = true;

        // --- dialogs ---
        private const double DialogMaxWidthShare = 0.9; // of the window width
        private const double DialogPlatformMinWidth = 320; // in px; the platform value of ContentDialogMinWidth

        // --- state badge ---
        // one color for both themes, since the white glyph on it reads the same in both
        // (the states with the accent color take AccentColor)
        private static readonly Color SuccessColor = Color.FromArgb(0xFF, 0x4C, 0xA2, 0x2E);
        private static readonly Color CautionColor = Color.FromArgb(0xFF, 0xC1, 0x8A, 0x1B);
        private static readonly Color CriticalColor = Color.FromArgb(0xFF, 0xC4, 0x3E, 0x1C);
        private static readonly Color NeutralColor = Color.FromArgb(0xFF, 0x6B, 0x6B, 0x6B);
        private static readonly Color AccentFallbackColor = Color.FromArgb(0xFF, 0x00, 0x78, 0xD4);

        public SettingsPage()
        {
            InitializeComponent();

            NumberFormatExpander.HeaderIcon = TextIcon("×10ⁿ", NumberFormatIconSize, NumberFormatIconWeight);
            SeparatorsExpander.HeaderIcon = TextIcon("0,1", SeparatorsIconSize, SeparatorsIconWeight);
            PrecisionExpander.HeaderIcon = TextIcon(".00", PrecisionIconSize, PrecisionIconWeight);
            CollectHeaderIcons();

            RestoreThemeSelection();
            StartupPageComboBox.SelectedIndex = (int)SettingsService.Instance.StartupPage;
            RestoreCalculatorSettings();
            RestoreConverterSettings();
            AppDataFolderCard.Description = PersistenceService.Instance.RootFolder;
            VersionTextBlock.Text = UpdateService.VersionLabel(UpdateService.CurrentVersion);
            CheckUpdatesToggle.IsOn = SettingsService.Instance.CheckUpdatesOnStartup;
            _isLoading = false;

            // follows the update service only while shown, since every way onto the page builds a new one
            Loaded += (_, _) =>
            {
                UpdateService.Instance.UpdateStateChanged += RefreshUpdateState;
                RefreshUpdateState();
            };
            Unloaded += (_, _) => UpdateService.Instance.UpdateStateChanged -= RefreshUpdateState;
        }


        // === general ===

        // "App Theme": a theme was picked
        private void ThemeComboBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (_isLoading) return;

            if (ThemeComboBox.SelectedItem is ComboBoxItem selectedItem)
            {
                SettingsService.Instance.AppTheme = selectedItem.Tag.ToString() ?? "Default";
            }
        }

        // selects the saved theme; the first item for an unknown one
        private void RestoreThemeSelection()
        {
            string currentTheme = SettingsService.Instance.AppTheme;

            foreach (ComboBoxItem item in ThemeComboBox.Items)
            {
                if (item.Tag?.ToString() == currentTheme)
                {
                    ThemeComboBox.SelectedItem = item;
                    return;
                }
            }
            ThemeComboBox.SelectedIndex = 0;
        }

        // "Start Page": a page was picked
        // (the items stand in the order of the StartupPage enum, so the index is the value)
        private void StartupPageComboBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (_isLoading) return;

            SettingsService.Instance.StartupPage = (StartupPage)StartupPageComboBox.SelectedIndex;
        }


        // === calculator ===

        // fills the controls with the saved calculator settings
        // (every combo box lists its items in the order of the values they stand for, so an index is a value)
        private void RestoreCalculatorSettings()
        {
            CalculatorSettings settings = App.Settings;

            AngleUnitComboBox.SelectedIndex = (int)settings.AngleMode;
            ResultFormComboBox.SelectedIndex = settings.ExactFirst ? 0 : 1;
            FractionFormComboBox.SelectedIndex = settings.MixedFirst ? 1 : 0;
            RecurringToggle.IsOn = settings.RecurringDecimals;
            NotationComboBox.SelectedIndex = (int)settings.NumberFormat.Notation;
            DigitsComboBox.SelectedIndex = settings.NumberFormat.Digits;
            PrefixesToggle.IsOn = settings.UsePrefixes;
            DecimalMarkComboBox.SelectedIndex = (int)settings.DecimalMark;
            GroupDigitsToggle.IsOn = settings.GroupDigits;

            UpdateDigitsAvailability();
        }

        // a calculator setting or a separator was changed
        private void CalculatorComboBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            WriteCalculatorSettings();
        }

        // a calculator setting or the digit grouping was switched
        private void CalculatorToggle_Toggled(object sender, RoutedEventArgs e)
        {
            WriteCalculatorSettings();
        }

        // writes every calculator setting back, whichever control was changed
        private void WriteCalculatorSettings()
        {
            if (_isLoading) return;

            CalculatorSettings settings = App.Settings;

            settings.AngleMode = (AngleMode)AngleUnitComboBox.SelectedIndex;
            settings.ExactFirst = ResultFormComboBox.SelectedIndex == 0;
            settings.MixedFirst = FractionFormComboBox.SelectedIndex == 1;
            settings.RecurringDecimals = RecurringToggle.IsOn;
            settings.NumberFormat = new NumberFormat((NumberNotation)NotationComboBox.SelectedIndex, DigitsComboBox.SelectedIndex);
            settings.UsePrefixes = PrefixesToggle.IsOn;
            settings.DecimalMark = (DecimalMark)DecimalMarkComboBox.SelectedIndex;
            settings.GroupDigits = GroupDigitsToggle.IsOn;

            UpdateDigitsAvailability();
        }

        // "Digits": enabled for Fix and Sci only, since Norm 1 and Norm 2 write every digit a result has
        private void UpdateDigitsAvailability()
        {
            DigitsCard.IsEnabled = NotationComboBox.SelectedIndex >= (int)NumberNotation.Fix;
        }


        // === converter ===

        // fills the combo boxes with their ranges and selects the saved values
        // (a range starts at its minimum, so the index is the value minus the minimum)
        private void RestoreConverterSettings()
        {
            ConverterSettings settings = SettingsService.Instance.Converter;

            FillRange(CurrencyDecimalsComboBox, ConverterSettings.MinCurrencyDecimals, ConverterSettings.MaxCurrencyDecimals);
            FillRange(UnitDecimalsComboBox, ConverterSettings.MinUnitDecimals, ConverterSettings.MaxUnitDecimals);

            CurrencyDecimalsComboBox.SelectedIndex = settings.CurrencyDecimals - ConverterSettings.MinCurrencyDecimals;
            UnitDecimalsComboBox.SelectedIndex = settings.UnitDecimals - ConverterSettings.MinUnitDecimals;
        }

        private static void FillRange(ComboBox comboBox, int min, int max)
        {
            for (int value = min; value <= max; value++)
                comboBox.Items.Add(value.ToString());
        }

        // a converter setting was changed
        private void ConverterComboBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (_isLoading) return;

            ConverterSettings settings = SettingsService.Instance.Converter;

            settings.CurrencyDecimals = CurrencyDecimalsComboBox.SelectedIndex + ConverterSettings.MinCurrencyDecimals;
            settings.UnitDecimals = UnitDecimalsComboBox.SelectedIndex + ConverterSettings.MinUnitDecimals;
        }


        // === backup and reset ===

        // "Open": opens the app data folder in Explorer
        // (creates it first, since it does not exist before the first save)
        private void OpenAppDataFolder_Click(object sender, RoutedEventArgs e)
        {
            string folder = PersistenceService.Instance.RootFolder;

            try
            {
                Directory.CreateDirectory(folder);
                Process.Start(new ProcessStartInfo(folder) { UseShellExecute = true });
            }
            catch { /* the folder stays closed; the card still shows its path */ }
        }

        // "Export": saves every file into a zip at the place the user picks
        private async void ExportSettings_Click(object sender, RoutedEventArgs e)
        {
            var picker = new FileSavePicker(MainWindow.Instance.AppWindow.Id)
            {
                SuggestedFileName = $"FluentMath-Backup-{DateTime.Now:yyyy-MM-dd}",
                SuggestedStartLocation = PickerLocationId.DocumentsLibrary
            };
            picker.FileTypeChoices.Add("Backup File", new List<string> { ".zip" });

            PickFileResult? picked = await picker.PickSaveFileAsync();
            if (picked == null) return;

            try
            {
                PersistenceService.Instance.ExportBackup(picked.Path);
                await ShowInfoAsync("Export Successful", "Your settings have been exported.");
            }
            catch
            {
                await ShowInfoAsync("Export Failed", "The settings could not be exported.");
            }
        }

        // "Import": puts the files of a backup in place of the current ones and restarts, after a confirmation
        private async void ImportSettings_Click(object sender, RoutedEventArgs e)
        {
            var picker = new FileOpenPicker(MainWindow.Instance.AppWindow.Id)
            {
                SuggestedStartLocation = PickerLocationId.DocumentsLibrary
            };
            picker.FileTypeFilter.Add(".zip");

            PickFileResult? picked = await picker.PickSingleFileAsync();
            if (picked == null) return;

            if (!await ConfirmAsync("Import Settings?",
                "This overwrites all settings, window and page states, then restarts the app.", "Import")) return;

            if (PersistenceService.Instance.ImportBackup(picked.Path))
            {
                await RestartAsync();
            }
            else
            {
                await ShowInfoAsync("Import Failed", "The selected file is not a valid Fluent Math backup.");
            }
        }

        // "Reset All": resets everything and restarts, after a confirmation
        private async void ResetAll_Click(object sender, RoutedEventArgs e)
        {
            if (!await ConfirmResetAsync("All Settings")) return;

            PersistenceService.Instance.ResetAll();
            await RestartAsync();
        }

        // "General Settings", "Reset": resets the settings and restarts, after a confirmation
        private async void ResetGeneralSettings_Click(object sender, RoutedEventArgs e)
        {
            if (!await ConfirmResetAsync("General Settings")) return;

            PersistenceService.Instance.ResetSettings();
            await RestartAsync();
        }

        // "Window and Page States", "Reset": resets both and restarts, after a confirmation
        private async void ResetWindowAndPageStates_Click(object sender, RoutedEventArgs e)
        {
            if (!await ConfirmResetAsync("Window and Page States")) return;

            PersistenceService.Instance.ResetWindowAndPageStates();
            await RestartAsync();
        }

        // "History", "Reset": empties the history of both calculators and restarts, after a confirmation
        private async void ResetHistory_Click(object sender, RoutedEventArgs e)
        {
            if (!await ConfirmResetAsync("History")) return;

            PersistenceService.Instance.ResetHistory();
            await RestartAsync();
        }

        private Task<bool> ConfirmResetAsync(string what)
        {
            return ConfirmAsync($"Reset {what}?",
                "This restores the default values and restarts the app. It cannot be undone.", "Reset");
        }

        // restarts the app, since every file is read only at launch;
        // asks for a restart by hand when that fails
        //
        // Restart returns only after a failure;
        // the files are changed by then and nothing is saved over them, so a start by hand finishes the job
        private async Task RestartAsync()
        {
            AppInstance.Restart("");

            await ShowInfoAsync("Restart Fluent Math", "Close Fluent Math and open it again to finish.");
        }

        // asks before something that cannot be undone; true for a yes
        private async Task<bool> ConfirmAsync(string title, string message, string confirmText)
        {
            ContentDialog dialog = NewDialog(title, message);
            dialog.PrimaryButtonText = confirmText;
            dialog.CloseButtonText = "Cancel";
            dialog.DefaultButton = ContentDialogButton.Close;

            return await dialog.ShowAsync() == ContentDialogResult.Primary;
        }

        private async Task ShowInfoAsync(string title, string message)
        {
            ContentDialog dialog = NewDialog(title, message);
            dialog.CloseButtonText = "OK";

            await dialog.ShowAsync();
        }

        // a dialog with a title and a text, ready for its buttons
        // - theme: handed over, since a dialog sits beside the window content, where the app sets it
        // - width: at most DialogMaxWidthShare of the window; the least width shrinks with it in a narrow window
        private ContentDialog NewDialog(string title, string message)
        {
            var dialog = new ContentDialog
            {
                Title = title,
                Content = message,
                XamlRoot = this.XamlRoot,
                RequestedTheme = XamlRoot.Content is FrameworkElement root ? root.ActualTheme : ElementTheme.Default
            };

            double maxWidth = XamlRoot.Size.Width * DialogMaxWidthShare;
            dialog.Resources["ContentDialogMaxWidth"] = maxWidth;
            dialog.Resources["ContentDialogMinWidth"] = Math.Min(DialogPlatformMinWidth, maxWidth);

            return dialog;
        }


        // === about and open source ===

        // draws the update pill and the update card from the state of UpdateService
        private void RefreshUpdateState()
        {
            UpdateService service = UpdateService.Instance;

            string versionLabel = UpdateService.VersionLabel(service.Latest?.Version);
            UpdatePillText.Text = versionLabel.Length > 0 ? versionLabel : "Update";
            UpdatePillButton.Visibility = service.IsUpdateAvailable ? Visibility.Visible : Visibility.Collapsed;

            bool checking = service.UiState == UpdateUiState.Checking;
            UpdateCheckingRing.IsActive = checking;
            UpdateCheckingRing.Visibility = checking ? Visibility.Visible : Visibility.Collapsed;
            UpdateBadge.Visibility = checking ? Visibility.Collapsed : Visibility.Visible;
            UpdateStatusCard.IsEnabled = !checking;

            string lastChecked = service.LastCheckedAt.HasValue
                ? $"Last checked {service.LastCheckedAt.Value:dd.MM. HH:mm}"
                : "Not checked yet";

            switch (service.UiState)
            {
                case UpdateUiState.UpToDate:
                    SetUpdateState("\uE73E", SuccessColor, "You are up to date", lastChecked);
                    break;

                case UpdateUiState.Checking:
                    SetUpdateState("\uE895", AccentColor(), "Checking for updates", "");
                    break;

                case UpdateUiState.UpdateAvailable:
                    // (a store update GitHub cannot name has no version)
                    SetUpdateState("\uE896", AccentColor(), "Update available", versionLabel.Length > 0
                        ? $"{versionLabel} is ready to install"
                        : "A new version is ready to install");
                    break;

                case UpdateUiState.Skipped:
                    SetUpdateState("\uE7BA", CautionColor, $"{UpdateService.VersionLabel(service.SkippedVersion)} skipped",
                        "Select to install it anyway");
                    break;

                case UpdateUiState.Failed:
                    SetUpdateState("\uE711", CriticalColor, "Check failed", AppDistribution.SupportsSelfUpdate
                        ? "Could not reach GitHub, select to try again"
                        : "Could not reach the Microsoft Store, select to try again");
                    break;

                default:
                    SetUpdateState("\uE895", NeutralColor, "Check for updates", lastChecked);
                    break;
            }
        }

        private void SetUpdateState(string glyph, Color color, string title, string description)
        {
            UpdateBadgeIcon.Glyph = glyph;
            UpdateBadge.Background = new SolidColorBrush(color);
            UpdateStatusCard.Header = title;
            UpdateStatusCard.Description = description;
        }

        // the accent color of Windows; the WinUI default when it cannot be read
        private static Color AccentColor() =>
            Application.Current.Resources.TryGetValue("SystemAccentColor", out object value) && value is Color color
                ? color
                : AccentFallbackColor;

        // update card: a click does what its state offers:
        // - an update waits: opens the update dialog
        // - a version is skipped: takes the skip back and opens the update dialog
        // - any other state: checks for an update
        private async void UpdateStatusCard_Click(object sender, RoutedEventArgs e)
        {
            UpdateService service = UpdateService.Instance;

            switch (service.UiState)
            {
                case UpdateUiState.UpdateAvailable:
                    await UpdateDialog.ShowAsync(XamlRoot, service.Latest);
                    break;

                case UpdateUiState.Skipped:
                    service.ClearSkippedVersion();
                    await UpdateDialog.ShowAsync(XamlRoot, service.Latest);
                    break;

                default:
                    await service.CheckAsync();
                    break;
            }
        }

        // update pill: opens the update dialog
        private async void UpdatePillButton_Click(object sender, RoutedEventArgs e)
        {
            await UpdateDialog.ShowAsync(XamlRoot, UpdateService.Instance.Latest);
        }

        // "Check for Updates on Startup": switched on or off
        private void CheckUpdatesToggle_Toggled(object sender, RoutedEventArgs e)
        {
            if (_isLoading) return;

            SettingsService.Instance.CheckUpdatesOnStartup = CheckUpdatesToggle.IsOn;
        }


        // === header icons ===

        // a text icon: a header icon drawn as text, in the font of the key labels
        // (a FontIcon draws any string as its glyph)
        //
        // the card scales a header icon into a box of 20 by 20, which would shrink a wide text;
        // so the icon is IconOverhang wider on both sides, and a negative margin takes that out of the layout again
        private static FontIcon TextIcon(string text, double fontSize, ushort weight)
        {
            return new FontIcon
            {
                Glyph = text,
                FontFamily = new FontFamily("XamlAutoFontFamily"), // the font of the key labels
                FontSize = fontSize,
                FontWeight = new FontWeight { Weight = weight },
                Width = IconBoxSize + 2 * IconOverhang,
                Height = IconBoxSize,
                Margin = new Thickness(-IconOverhang, 0, -IconOverhang, 0)
            };
        }

        // remembers every header icon of the page, so UpdateHeaderIcons can take it out and put it back
        private void CollectHeaderIcons()
        {
            foreach (UIElement child in CardsPanel.Children)
            {
                IconElement? icon = child switch
                {
                    SettingsCard card => card.HeaderIcon,
                    SettingsExpander expander => expander.HeaderIcon,
                    _ => null
                };
                if (icon != null) _headerIcons.Add(((Control)child, icon));
            }
        }

        // cards: their width changed
        private void CardsPanel_SizeChanged(object sender, SizeChangedEventArgs e)
        {
            UpdateHeaderIcons(e.NewSize.Width >= HeaderIconsMinWidth);
        }

        // shows or hides every header icon at once
        //
        // the toolkit would hide each header icon by the width of its own card;
        // the header of an expander is narrower by its chevron, so it would lose its icon before a plain card does
        // (the threshold of the toolkit is off, see the page resources)
        private void UpdateHeaderIcons(bool show)
        {
            if (show == _headerIconsShown) return;
            _headerIconsShown = show;

            foreach (var (element, icon) in _headerIcons)
            {
                IconElement value = show ? icon : null!; // null takes the header icon and its gap out
                if (element is SettingsCard card) card.HeaderIcon = value;
                else if (element is SettingsExpander expander) expander.HeaderIcon = value;
            }
        }
    }
}
