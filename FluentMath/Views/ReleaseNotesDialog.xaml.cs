using System;
using System.Collections.Generic;
using System.Linq;
using FluentMath.Distribution;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace FluentMath.Views
{
    // the release history:
    // one release tab per published minor and major release from 2.0.0 on, over the release page of the chosen one
    //
    // the saved releases show at once and are replaced once newer ones are fetched, so the dialog works offline too
    public sealed partial class ReleaseNotesDialog : ContentDialog
    {
        // === fields ===

        private List<ReleaseEntry> _releases = new List<ReleaseEntry>();

        // --- dialog geometry ---
        // in px
        // (both sides are capped to a share of the window, which can be far smaller than the dialog)
        private const double DialogWidth = 550;
        private const double MaxDialogHeight = 740;
        private const double MinDialogHeight = 400;
        private const double HeightFraction = 0.85; // of the window height
        private const double MaxWindowShare = 1.0; // of the window width and height


        // === constructor ===

        public ReleaseNotesDialog()
        {
            this.InitializeComponent();
        }


        // === lifecycle ===

        // the dialog opened:
        // shows the saved releases, or the loading ring without any, and fetches the missing ones
        private async void Dialog_Loaded(object sender, RoutedEventArgs e)
        {
            ResizeToWindow();

            // follows the size of the window, since a dialog cannot be resized by hand
            if (this.XamlRoot != null) this.XamlRoot.Changed += OnXamlRootChanged;
            this.Closed += (_, _) =>
            {
                if (this.XamlRoot != null) this.XamlRoot.Changed -= OnXamlRootChanged;
            };

            var catalog = ReleaseCatalog.Instance;

            var cached = catalog.LoadCached();
            if (cached.Count > 0) Populate(cached);
            else SetBusy(true);

            // asks GitHub only when a release is missing (see EnsureCurrentAsync)
            var fresh = await catalog.EnsureCurrentAsync();

            SetBusy(false);

            if (fresh != null && fresh.Count > 0)
            {
                // fills the release tabs again only for another number of releases, since that resets the selection
                if (fresh.Count != _releases.Count) Populate(fresh);
            }
            else if (_releases.Count == 0)
            {
                // nothing saved and nothing fetched
                ShowStatus("The release history could not be loaded, and nothing has been saved yet");
            }
        }

        private void OnXamlRootChanged(XamlRoot sender, XamlRootChangedEventArgs args) => ResizeToWindow();

        // sizes the dialog: a fixed width and a share of the window height, neither larger than the window
        private void ResizeToWindow()
        {
            var size = this.XamlRoot?.Size ?? default;
            if (size.Width <= 0 || size.Height <= 0) return;

            double height = Math.Clamp(size.Height * HeightFraction, MinDialogHeight, MaxDialogHeight);

            RootGrid.Width = Math.Min(DialogWidth, size.Width * MaxWindowShare);
            RootGrid.Height = Math.Min(height, size.Height * MaxWindowShare);
        }


        // === dialog header ===

        // close-button: closes the release history
        private void CloseButton_Click(object sender, RoutedEventArgs e) => this.Hide();


        // === release tabs ===

        // fills the release tabs and selects the newest release
        private void Populate(IReadOnlyList<ReleaseEntry> releases)
        {
            _releases = releases.ToList();

            ReleaseNav.MenuItems.Clear();
            foreach (var release in _releases)
            {
                ReleaseNav.MenuItems.Add(new NavigationViewItem
                {
                    Content = UpdateService.VersionLabel(release.Version),
                    Tag = release
                });
            }

            StatusText.Visibility = Visibility.Collapsed;
            ReleaseFrame.Visibility = Visibility.Visible;

            if (ReleaseNav.MenuItems.Count > 0) ReleaseNav.SelectedItem = ReleaseNav.MenuItems[0];
        }

        // release tabs: a release was chosen
        private void ReleaseNav_SelectionChanged(NavigationView sender, NavigationViewSelectionChangedEventArgs args)
        {
            if (args.SelectedItem is not NavigationViewItem item || item.Tag is not ReleaseEntry release) return;

            // takes the transition the NavigationView recommends, a slide toward the chosen release tab
            ReleaseFrame.Navigate(typeof(ReleaseNotesPage), release, args.RecommendedNavigationTransitionInfo);
        }


        // === release page ===

        private void SetBusy(bool busy)
        {
            LoadingRing.IsActive = busy;
            LoadingRing.Visibility = busy ? Visibility.Visible : Visibility.Collapsed;
        }

        // shows the status text in place of the release page
        private void ShowStatus(string message)
        {
            StatusText.Text = message;
            StatusText.Visibility = Visibility.Visible;
            ReleaseFrame.Visibility = Visibility.Collapsed;
        }
    }
}
