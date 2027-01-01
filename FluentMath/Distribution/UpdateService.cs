using System;
using System.Diagnostics;
using System.Net.Http;
using System.Reflection;
using System.Text.Json;
using System.Threading.Tasks;
using FluentMath.Persistence.Services;
using Microsoft.UI.Dispatching;

namespace FluentMath.Distribution
{
    // one release as the update check sees it: its version, its page and the asset for this distribution channel
    public record UpdateInfo(
        string Version, // three parts without the v, e.g. "2.5.0"; empty for a store update GitHub cannot name
        string ReleaseUrl,
        string Notes, // the raw markdown body
        string AssetName,
        string AssetUrl,
        long AssetSize
    );


    public enum UpdateCheckResult
    {
        UpToDate,
        UpdateAvailable,
        Failed // no network, rate limited, malformed response; the reason is only logged
    }


    // what the update card shows
    // (UpdateCheckResult is the outcome of one check; this enum also has the states before and after it)
    public enum UpdateUiState
    {
        Unknown, // not checked in this run
        Checking,
        UpToDate,
        UpdateAvailable,
        Skipped, // a newer release the user skipped
        Failed
    }


    // the update service:
    // looks for a newer version once per app start and on a click on the update card, for the update pill and the
    // update card
    //
    // - installer and portable build: ask the GitHub releases api
    //   (it returns published releases only, so a draft of the release workflow never reaches a user)
    // - store build: asks the Microsoft Store (see StoreUpdateSource), and GitHub only for the name of the version
    //   (a GitHub release can be public before the store version clears certification)
    public class UpdateService
    {
        // === fields ===

        private const string LatestReleaseUrl = "https://api.github.com/repos/cechout/fluent-math/releases/latest";
        private const string ReleasesPageUrl = "https://github.com/cechout/fluent-math/releases";

        // one client for every request to the api;
        // a client per check would leave a socket in TIME_WAIT each time
        private static readonly HttpClient _http = CreateClient();

        // a check this soon after the last one returns its result without a request,
        // since GitHub allows 60 unauthenticated requests per hour and ip
        // (a failed check leaves LastCheckedAt alone, so a retry is never held back)
        private static readonly TimeSpan CheckCooldown = TimeSpan.FromSeconds(60);

        internal static HttpClient Http => _http; // shared with ReleaseCatalog, so the headers for GitHub are set in one place

        private DispatcherQueue? _dispatcherQueue;
        private bool _hasCheckedOnStartup;

        private nint _ownerWindow; // the main window, which the store context belongs to

        // the release the last successful check found, and whether it is newer than the running version
        private UpdateInfo? _latestRelease;
        private bool _isNewer;


        // === singleton instance ===

        private static readonly UpdateService _instance = new UpdateService();
        public static UpdateService Instance => _instance;

        private UpdateService() { }


        // === public api ===

        // no value; raised on the UI thread at every change of UiState;
        // consumers read UiState again;
        // one event for the update pill and the update card, so both always show the same state
        public event Action? UpdateStateChanged;

        public UpdateUiState UiState { get; private set; } = UpdateUiState.Unknown;

        // the time of the last successful check; a failed one leaves it alone
        public DateTimeOffset? LastCheckedAt { get; private set; }

        public bool IsUpdateAvailable => UiState == UpdateUiState.UpdateAvailable;

        // the release to install; null unless it is newer and not skipped
        // (so the update dialog never offers a skipped version)
        public UpdateInfo? Latest => _isNewer && UiState != UpdateUiState.Skipped ? _latestRelease : null;

        public UpdateInfo? LatestRelease => _latestRelease; // the release the last successful check found, newer or not

        public static string CurrentVersion => FormatVersion(Assembly.GetExecutingAssembly().GetName().Version);

        // a version as every screen shows it, with the v; empty without a version:
        // "2.4.0" → "v2.4.0"
        // (asset names, the skipped version and comparisons use the bare version)
        public static string VersionLabel(string? version) =>
            string.IsNullOrWhiteSpace(version) ? "" : $"v{version.TrimStart('v', 'V')}";

        // runs the one automatic check of an app start, unless the startup check is switched off;
        // called once the main window exists
        //
        // the window is kept even without the startup check, since a check from the update card needs it
        public void Start(nint ownerWindow)
        {
            _ownerWindow = ownerWindow;
            _dispatcherQueue = DispatcherQueue.GetForCurrentThread();

            if (!SettingsService.Instance.CheckUpdatesOnStartup) return;
            if (_hasCheckedOnStartup) return;

            _hasCheckedOnStartup = true;

            _ = CheckAsync();
        }

        // asks for the latest release and moves UiState along;
        // ignoreSkippedVersion reports a skipped version as available (no caller sets it)
        public async Task<UpdateCheckResult> CheckAsync(bool ignoreSkippedVersion = false)
        {
            _dispatcherQueue ??= DispatcherQueue.GetForCurrentThread();

            // within CheckCooldown: returns the result of the last check and leaves UiState alone
            if (LastCheckedAt.HasValue && DateTimeOffset.Now - LastCheckedAt.Value < CheckCooldown)
            {
                return UiState == UpdateUiState.UpdateAvailable
                    ? UpdateCheckResult.UpdateAvailable
                    : UpdateCheckResult.UpToDate;
            }

            UiState = UpdateUiState.Checking;
            RaiseStateChanged();

            try
            {
                var (parsed, isNewer) = AppDistribution.SupportsSelfUpdate
                    ? await FetchLatestReleaseAsync()
                    : await AskStoreAsync();

                _latestRelease = Simulate(parsed, ref isNewer);
                _isNewer = isNewer;
                LastCheckedAt = DateTimeOffset.Now;

                if (_latestRelease == null || !isNewer)
                {
                    UiState = UpdateUiState.UpToDate;
                    RaiseStateChanged();
                    return UpdateCheckResult.UpToDate;
                }

                // a skipped version shows no update pill;
                // the release is kept, so ClearSkippedVersion can offer it again
                bool skipped = !ignoreSkippedVersion && IsSkipped(_latestRelease.Version);
                if (skipped)
                {
                    UiState = UpdateUiState.Skipped;
                    RaiseStateChanged();
                    return UpdateCheckResult.UpToDate;
                }

                UiState = UpdateUiState.UpdateAvailable;
                RaiseStateChanged();

                return UpdateCheckResult.UpdateAvailable;
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"[UpdateService] check failed: {ex.Message}");

                UiState = UpdateUiState.Failed;
                RaiseStateChanged();

                return UpdateCheckResult.Failed;
            }
        }

        // skips the found release, also across restarts, as "Skip this version" says
        // (the update card names the skipped version and takes the skip back with a click)
        public void SkipVersion()
        {
            if (_latestRelease == null || !_isNewer) return;
            if (string.IsNullOrEmpty(_latestRelease.Version)) return; // a store update GitHub cannot name

            SettingsService.Instance.SkippedUpdateVersion = _latestRelease.Version;

            UiState = UpdateUiState.Skipped;
            RaiseStateChanged();
        }

        // takes the skip back; a newer release found in this run is available again
        public void ClearSkippedVersion()
        {
            SettingsService.Instance.SkippedUpdateVersion = "";

            if (_isNewer && _latestRelease != null) UiState = UpdateUiState.UpdateAvailable;
            RaiseStateChanged();
        }

        public string SkippedVersion => SettingsService.Instance.SkippedUpdateVersion;


        // === private helpers ===

        private static HttpClient CreateClient()
        {
            var client = new HttpClient { Timeout = TimeSpan.FromSeconds(10) };

            // GitHub rejects a request without a user agent
            client.DefaultRequestHeaders.Add("User-Agent", "FluentMath");
            client.DefaultRequestHeaders.Add("Accept", "application/vnd.github+json");

            return client;
        }

        private static async Task<(UpdateInfo? Release, bool IsNewer)> FetchLatestReleaseAsync()
        {
            string json = await _http.GetStringAsync(LatestReleaseUrl);

            var release = ParseRelease(json, out bool isNewer);
            return (release, isNewer);
        }

        // asks the store whether there is an update, and GitHub for its version:
        // - the store has one: the latest GitHub release names it when it is newer than this build;
        //   otherwise the update has no version
        // - the store has none: a GitHub release newer than this build is dropped, since the store does not offer it
        private async Task<(UpdateInfo? Release, bool IsNewer)> AskStoreAsync()
        {
            var storeCheck = StoreUpdateSource.HasUpdateAsync(_ownerWindow);

            UpdateInfo? release = null;
            bool isNewer = false;

            try
            {
                (release, isNewer) = await FetchLatestReleaseAsync();
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"[UpdateService] release lookup failed: {ex.Message}");
            }

            // awaited outside the try, so an unreachable store fails the whole check
            bool hasUpdate = await storeCheck;

            if (!hasUpdate) return (isNewer ? null : release, false);

            return isNewer && release != null
                ? (release, true)
                : (new UpdateInfo("", ReleasesPageUrl, "", "", "", 0), true);
        }

        // debug builds only: with a simulatedVersion set, every check reports the found release under that version,
        // with its real notes, address and asset
        private static UpdateInfo? Simulate(UpdateInfo? release, ref bool isNewer)
        {
#if DEBUG
            const string simulatedVersion = ""; // e.g. "9.9.9"; empty = off

            if (simulatedVersion.Length > 0 && release != null)
            {
                Debug.WriteLine($"[UpdateService] simulating an available update: {simulatedVersion}");

                isNewer = true;
                return release with { Version = simulatedVersion };
            }
#endif

            return release;
        }

        // reads the release out of the GitHub response, newer than the running version or not (isNewer says which);
        // null when its tag is not a version
        private static UpdateInfo? ParseRelease(string json, out bool isNewer)
        {
            isNewer = false;

            using var document = JsonDocument.Parse(json);
            var root = document.RootElement;

            string tag = root.GetProperty("tag_name").GetString() ?? "";
            string version = tag.TrimStart('v', 'V');
            if (!Version.TryParse(version, out var releaseVersion)) return null;

            var currentVersion = Assembly.GetExecutingAssembly().GetName().Version;
            if (currentVersion == null) return null;

            // compares three parts only;
            // the tag has no fourth part, which counts as -1 and would sort below the 0 of the assembly version:
            // tag 2.5.0, running 2.5.0.0 → equal, so no update
            isNewer = Normalize(releaseVersion) > Normalize(currentVersion);

            string releaseUrl = root.TryGetProperty("html_url", out var htmlUrl)
                ? htmlUrl.GetString() ?? ReleasesPageUrl
                : ReleasesPageUrl;

            string notes = root.TryGetProperty("body", out var bodyElement)
                ? bodyElement.GetString() ?? ""
                : "";

            string formattedVersion = FormatVersion(releaseVersion);
            string wantedAsset = UpdateInstaller.PickAssetName(formattedVersion);

            if (root.TryGetProperty("assets", out var assets))
            {
                foreach (var asset in assets.EnumerateArray())
                {
                    string name = asset.TryGetProperty("name", out var nameElement) ? nameElement.GetString() ?? "" : "";
                    if (!string.Equals(name, wantedAsset, StringComparison.OrdinalIgnoreCase)) continue;

                    string url = asset.TryGetProperty("browser_download_url", out var urlElement)
                        ? urlElement.GetString() ?? ""
                        : "";
                    if (string.IsNullOrEmpty(url)) continue;

                    long size = asset.TryGetProperty("size", out var sizeElement) ? sizeElement.GetInt64() : 0;

                    return new UpdateInfo(formattedVersion, releaseUrl, notes, name, url, size);
                }
            }

            // a release without a matching asset still counts; the update dialog opens its release page instead
            return new UpdateInfo(formattedVersion, releaseUrl, notes, "", "", 0);
        }

        private static bool IsSkipped(string version) =>
            !string.IsNullOrEmpty(version)
            && string.Equals(SettingsService.Instance.SkippedUpdateVersion, version, StringComparison.OrdinalIgnoreCase);

        private static Version Normalize(Version version) =>
            new Version(version.Major, version.Minor, Math.Max(version.Build, 0));

        // three parts without the v:
        // 2.5.0.0 → "2.5.0"
        // 2.5     → "2.5.0"
        private static string FormatVersion(Version? version) =>
            version == null ? "" : $"{version.Major}.{version.Minor}.{Math.Max(version.Build, 0)}";

        // raises UpdateStateChanged on the UI thread, so no consumer has to dispatch
        // (a check may resume on another thread)
        private void RaiseStateChanged()
        {
            var queue = _dispatcherQueue;
            if (queue == null || queue.HasThreadAccess)
            {
                UpdateStateChanged?.Invoke();
                return;
            }

            queue.TryEnqueue(() => UpdateStateChanged?.Invoke());
        }
    }
}
