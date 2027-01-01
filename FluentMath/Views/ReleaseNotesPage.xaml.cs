using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media.Imaging;
using Microsoft.UI.Xaml.Navigation;
using System;
using System.Diagnostics;
using System.IO;
using System.Threading.Tasks;
using FluentMath.Controls;
using FluentMath.Distribution;
using Windows.Graphics.Imaging;

namespace FluentMath.Views
{
    // the release page:
    // one release of the release history: banner, date, release notes and changelog line
    //
    // a Page, so the frame of the release history shows it with the page transition of the platform
    public sealed partial class ReleaseNotesPage : Page
    {
        // === fields ===

        // the folder of the banners, one per release, named by its version with dashes for the dots:
        // v2.4.0 → "v2-4-0.png"
        private static readonly string HeroFolder = Path.Combine(AppContext.BaseDirectory, "Assets", "Releases");

        private string _version = ""; // for the banner, which waits for the width of the page (see Page_Loaded)

        private int _heroPixelWidth; // the pixel width the banner was last rendered at
        private int _heroRender; // counts the renders, so a slow one never lands after a newer one


        // === constructor ===

        public ReleaseNotesPage()
        {
            this.InitializeComponent();
        }


        // === navigation ===

        // the page got its release: fills everything but the banner
        protected override void OnNavigatedTo(NavigationEventArgs e)
        {
            base.OnNavigatedTo(e);

            if (e.Parameter is not ReleaseEntry release) return;

            DateText.Text = release.PublishedAt == DateTimeOffset.MinValue
                ? ""
                : release.PublishedAt.ToLocalTime().ToString("dd.MM.yyyy");

            if (Uri.TryCreate(release.ReleaseUrl, UriKind.Absolute, out var releaseUri))
            {
                GitHubLink.NavigateUri = releaseUri;
            }
            else
            {
                GitHubLink.Visibility = Visibility.Collapsed;
            }

            // takes out what the release page shows elsewhere or not at all:
            // - the first image, since the banner ships with the app
            // - the installation section
            // - the changelog line, which has a row of its own
            string body = MarkdownRenderer.ExtractLeadingImage(release.Notes, out _);
            body = MarkdownRenderer.DropSections(body);

            body = MarkdownRenderer.ExtractChangelogLink(body, out string? changelogUrl);

            if (string.IsNullOrWhiteSpace(body))
            {
                NotesHost.Visibility = Visibility.Collapsed;
                EmptyText.Visibility = Visibility.Visible;
            }
            else
            {
                MarkdownRenderer.Render(NotesHost, body);
            }

            ShowChangelog(changelogUrl);

            _version = release.Version;
        }

        // the page is in the visual tree: renders the banner, since the page has a width by now;
        // a change of the screen scale renders it again
        private void Page_Loaded(object sender, RoutedEventArgs e)
        {
            if (XamlRoot != null) XamlRoot.Changed += XamlRoot_Changed;
            _ = RenderHeroAsync();
        }

        private void Page_Unloaded(object sender, RoutedEventArgs e)
        {
            if (XamlRoot != null) XamlRoot.Changed -= XamlRoot_Changed;
        }

        private void Page_SizeChanged(object sender, SizeChangedEventArgs e) => _ = RenderHeroAsync();

        private void XamlRoot_Changed(XamlRoot sender, XamlRootChangedEventArgs args) => _ = RenderHeroAsync();


        // === release content ===

        // renders the banner at the width of the page; a release without a banner file shows none
        // (the banner ships with the app, so it shows offline too)
        //
        // scales once, straight to the physical pixels of the page width, with Fant, which averages every source pixel;
        // a decode width and a stretch to the real size would filter twice and leave the text in the banner soft
        private async Task RenderHeroAsync()
        {
            if (string.IsNullOrWhiteSpace(_version) || XamlRoot == null || ActualWidth <= 0) return;

            double scale = XamlRoot.RasterizationScale;
            int pixelWidth = (int)Math.Ceiling(ActualWidth * scale); // ceiling, so no seam is left at the right edge
            if (pixelWidth == _heroPixelWidth) return;

            string path = Path.Combine(HeroFolder, $"{UpdateService.VersionLabel(_version).Replace('.', '-')}.png");
            if (!File.Exists(path)) return;

            _heroPixelWidth = pixelWidth;
            int render = ++_heroRender;

            try
            {
                using var stream = File.OpenRead(path).AsRandomAccessStream();
                BitmapDecoder decoder = await BitmapDecoder.CreateAsync(stream);

                uint width = (uint)pixelWidth;
                uint height = (uint)Math.Max(1, Math.Round(width * (double)decoder.PixelHeight / decoder.PixelWidth));

                var transform = new BitmapTransform
                {
                    ScaledWidth = width,
                    ScaledHeight = height,
                    InterpolationMode = BitmapInterpolationMode.Fant
                };

                SoftwareBitmap bitmap = await decoder.GetSoftwareBitmapAsync(
                    BitmapPixelFormat.Bgra8, BitmapAlphaMode.Premultiplied, transform,
                    ExifOrientationMode.IgnoreExifOrientation, ColorManagementMode.DoNotColorManage);

                var source = new SoftwareBitmapSource();
                await source.SetBitmapAsync(bitmap);

                if (render != _heroRender) return;

                HeroImage.Source = source;
                HeroImage.Width = width / scale;
                HeroImage.Height = height / scale;
                HeroImage.Visibility = Visibility.Visible;
            }
            catch (Exception ex)
            {
                // an unreadable banner is left out; the next size change tries again
                Debug.WriteLine($"[ReleaseNotesPage] banner render failed: {ex.Message}");
                if (render == _heroRender) _heroPixelWidth = 0;
            }
        }

        // shows the changelog line; it stays hidden without a valid address
        private void ShowChangelog(string? url)
        {
            if (!Uri.TryCreate(url, UriKind.Absolute, out var uri)) return;

            ChangelogLink.NavigateUri = uri;
            ChangelogLink.Content = CompareLabel(uri);

            ChangelogRow.Visibility = Visibility.Visible;
        }

        // the text of the changelog link; the last part of its address, or the host without a path:
        // https://github.com/<owner>/<repo>/compare/v2.2.0...v2.3.0 → "v2.2.0...v2.3.0"
        private static string CompareLabel(Uri uri)
        {
            string last = uri.Segments.Length > 0 ? uri.Segments[^1].Trim('/') : "";

            return last.Length > 0 ? Uri.UnescapeDataString(last) : uri.Host;
        }
    }
}
