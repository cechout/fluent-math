using System;
using System.Diagnostics;
using System.Threading;
using System.Threading.Tasks;
using FluentMath.Distribution;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace FluentMath.Views
{
    // the update dialog:
    // offers a waiting update, shows its download and starts the installation
    //
    // - "Update": downloads and installs the update; the dialog stays open and shows the progress
    // - the link: opens the release page, or the page of the app in the store for the store build
    // - "Skip this version": counts when the dialog closes
    // - "Close": closes the dialog, "Cancel" while a download runs
    //
    // built in code, like the dialogs of the settings page
    public static class UpdateDialog
    {
        // === fields ===

        private const double MaxWidthShare = 0.9; // of the window width
        private const double PlatformMinWidth = 320; // in px; the platform value of ContentDialogMinWidth


        // === public api ===

        // shows the update dialog for info and returns once it is closed;
        // nothing happens without a window or an update
        public static async Task ShowAsync(XamlRoot? xamlRoot, UpdateInfo? info)
        {
            if (xamlRoot == null || info == null) return;

            bool isStoreBuild = !AppDistribution.SupportsSelfUpdate;

            // false for a store update GitHub cannot name (see UpdateService.AskStoreAsync)
            bool hasVersion = !string.IsNullOrEmpty(info.Version);
            string current = UpdateService.VersionLabel(UpdateService.CurrentVersion);

            // kept across restarts until the update card takes the skip back
            // (hidden for an update without a version, which cannot be skipped)
            var skipCheckBox = new CheckBox
            {
                Content = "Skip this version",
                Margin = new Thickness(0, 12, 0, 0),
                Visibility = hasVersion ? Visibility.Visible : Visibility.Collapsed
            };

            // opens the release page, or the page of the app in the store for the store build
            // (the negative left margin takes 8 of the 12 of its border and padding back)
            var manualLink = new HyperlinkButton
            {
                Content = isStoreBuild ? "Open the Microsoft Store" : "Install manually from GitHub",
                Margin = new Thickness(-8, 12, -4, 0)
            };

            manualLink.Click += (_, _) =>
            {
                if (isStoreBuild) _ = AppDistribution.OpenStorePageAsync();
                else OpenReleasePage(info.ReleaseUrl);
            };

            var progress = new ProgressBar
            {
                Margin = new Thickness(0, 8, 0, 0),
                Maximum = 1,
                Visibility = Visibility.Collapsed
            };

            var statusText = new TextBlock
            {
                Margin = new Thickness(0, 8, 0, 0),
                Visibility = Visibility.Collapsed,
                TextWrapping = TextWrapping.Wrap
            };

            var content = new StackPanel();
            content.Children.Add(new TextBlock
            {
                Text = hasVersion
                    ? $"Fluent Math {UpdateService.VersionLabel(info.Version)} is available. You are running {current}."
                    : $"A new version of Fluent Math is available. You are running {current}.",
                TextWrapping = TextWrapping.Wrap
            });
            content.Children.Add(skipCheckBox);
            content.Children.Add(manualLink);
            content.Children.Add(progress);
            content.Children.Add(statusText);

            // the dialog does not inherit the theme the app sets on the window content, so it gets that theme here
            var dialog = new ContentDialog
            {
                Title = "Update available",
                Content = content,
                PrimaryButtonText = "Update",
                CloseButtonText = "Close",
                DefaultButton = ContentDialogButton.Primary,
                XamlRoot = xamlRoot,
                RequestedTheme = xamlRoot.Content is FrameworkElement root ? root.ActualTheme : ElementTheme.Default
            };

            // caps the width to a share of the window; the least width shrinks with it in a narrow window
            double maxWidth = xamlRoot.Size.Width * MaxWidthShare;
            dialog.Resources["ContentDialogMaxWidth"] = maxWidth;
            dialog.Resources["ContentDialogMinWidth"] = Math.Min(PlatformMinWidth, maxWidth);

            // set while a download runs, which turns "Close" into "Cancel"
            CancellationTokenSource? downloadCts = null;
            bool handedOverToScript = false;

            // store build: the store swaps the package, which nothing can cancel
            bool storeIsInstalling = false;

            void SetDownloading(bool downloading)
            {
                dialog.IsPrimaryButtonEnabled = !downloading;
                manualLink.IsEnabled = !downloading;
                dialog.CloseButtonText = downloading ? "Cancel" : "Close";
                skipCheckBox.IsEnabled = !downloading;
                progress.Visibility = downloading ? Visibility.Visible : Visibility.Collapsed;
            }

            // "Update": downloads and installs the update
            //
            // args.Cancel keeps the dialog open, and no deferral is taken:
            // a pending deferral makes the dialog ignore every further press, "Cancel" included
            dialog.PrimaryButtonClick += async (_, args) =>
            {
                // the dialog stays open and shows the progress
                args.Cancel = true;

                downloadCts = new CancellationTokenSource();
                SetDownloading(true);
                statusText.Visibility = Visibility.Visible;

                if (isStoreBuild)
                {
                    // returns only when the install did not end the process;
                    // "Cancel" disappears once the store installs, since nothing can be cancelled from there on
                    await RunStoreUpdateAsync(progress, statusText, () =>
                    {
                        storeIsInstalling = true;
                        dialog.CloseButtonText = "";
                    }, downloadCts.Token);

                    storeIsInstalling = false;
                    downloadCts.Dispose();
                    downloadCts = null;
                    SetDownloading(false);
                    return;
                }

                statusText.Text = $"Downloading {info.AssetName}...";

                bool handedOver = await RunUpdateAsync(info, progress, statusText, downloadCts.Token);

                downloadCts.Dispose();
                downloadCts = null;

                if (handedOver)
                {
                    // exits the app, which the script of UpdateInstaller waits for
                    handedOverToScript = true;
                    dialog.Hide();
                    MainWindow.Instance?.ExitForUpdate();
                    return;
                }

                SetDownloading(false);
            };

            // every way out of the dialog, ESC included:
            // - the store installs: the dialog stays
            // - a download runs: cancels the download, and the dialog stays
            // - the script has the update: closes without a skip
            // - otherwise: skips the version when "Skip this version" is ticked
            //
            // hooked on Closing, so ESC takes the same path as "Close"
            dialog.Closing += (_, args) =>
            {
                if (storeIsInstalling)
                {
                    args.Cancel = true;
                    return;
                }

                if (downloadCts != null)
                {
                    // cancels the download only; the handler of "Update" then resets the dialog
                    args.Cancel = true;
                    downloadCts.Cancel();
                    return;
                }

                // the version being installed is never skipped
                if (handedOverToScript) return;

                if (skipCheckBox.IsChecked == true) UpdateService.Instance.SkipVersion();
            };

            await dialog.ShowAsync();
        }


        // === private helpers ===

        // downloads the update and starts the script that installs it;
        // true once the script runs and the app has to exit;
        // false after a cancel, a failure or a release without a matching asset, with the reason in the status text
        private static async Task<bool> RunUpdateAsync(
            UpdateInfo info, ProgressBar progress, TextBlock statusText, CancellationToken ct)
        {
            try
            {
                var reporter = new Progress<double>(fraction => progress.Value = fraction);
                string? downloadedPath = await UpdateInstaller.DownloadAsync(info, reporter, ct);

                if (string.IsNullOrEmpty(downloadedPath))
                {
                    // a release without an asset for this build: opens the release page instead
                    OpenReleasePage(info.ReleaseUrl);
                    statusText.Text = "This release has no matching download, opening the release page instead";
                    return false;
                }

                statusText.Text = "Installing, the app will restart on its own";
                progress.IsIndeterminate = true;

                if (UpdateInstaller.ApplyAndRestart(downloadedPath)) return true;

                statusText.Text = "The installation could not start, you can grab the release manually instead";
                ResetProgress(progress);
                OpenReleasePage(info.ReleaseUrl);
                return false;
            }
            catch (OperationCanceledException)
            {
                // the user cancelled, so neither the release page nor an error text shows
                statusText.Text = "Download cancelled";
                ResetProgress(progress);
                return false;
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"[UpdateDialog] update failed: {ex.Message}");
                statusText.Text = "The download failed, you can grab the release manually instead";
                ResetProgress(progress);
                OpenReleasePage(info.ReleaseUrl);
                return false;
            }
        }

        // downloads and installs the update through the store;
        // returns when the store finished or gave up (a finished install usually ends the process first);
        // onInstalling runs when the store starts to swap the package
        private static async Task RunStoreUpdateAsync(
            ProgressBar progress, TextBlock statusText, Action onInstalling, CancellationToken ct)
        {
            // drops late reports: Progress posts them, so one could arrive after the result and overwrite its text
            bool isFinished = false;

            var reporter = new Progress<StoreInstallProgress>(step =>
            {
                if (isFinished) return;

                switch (step.Phase)
                {
                    case StoreInstallPhase.Waiting:
                        statusText.Text = "Waiting for the Microsoft Store...";
                        progress.IsIndeterminate = true;
                        break;

                    case StoreInstallPhase.Downloading:
                        // the fraction stays 0 until the first bytes arrive, so the bar runs indeterminate until then
                        statusText.Text = "Downloading from the Microsoft Store...";
                        progress.IsIndeterminate = step.Fraction <= 0;
                        progress.Value = step.Fraction;
                        break;

                    case StoreInstallPhase.Installing:
                        statusText.Text = "Installing, the app will restart on its own";
                        progress.IsIndeterminate = true;
                        onInstalling();
                        break;
                }
            });

            statusText.Text = "Waiting for the Microsoft Store...";
            progress.IsIndeterminate = true;

            StoreInstallResult result;
            try
            {
                result = await StoreUpdateSource.InstallAsync(reporter, ct);
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"[UpdateDialog] store update failed: {ex.Message}");
                result = StoreInstallResult.Failed;
            }

            isFinished = true;
            ResetProgress(progress);

            if (result == StoreInstallResult.Installed)
            {
                statusText.Text = "Update installed, it takes effect the next time the app starts";
                return;
            }

            // a cancel the user did not ask for came from the store and counts as a failure below
            if (result == StoreInstallResult.Canceled && ct.IsCancellationRequested)
            {
                statusText.Text = "Download cancelled";
                return;
            }

            statusText.Text = "The Microsoft Store could not install the update, opening the Store instead";
            _ = AppDistribution.OpenStorePageAsync();
        }

        private static void ResetProgress(ProgressBar progress)
        {
            progress.IsIndeterminate = false;
            progress.Value = 0;
        }

        private static void OpenReleasePage(string url)
        {
            try
            {
                Process.Start(new ProcessStartInfo(url) { UseShellExecute = true });
            }
            catch { /* no browser; the dialog names the version anyway */ }
        }
    }
}
