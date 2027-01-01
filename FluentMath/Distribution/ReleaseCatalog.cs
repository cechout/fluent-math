using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;
using FluentMath.Persistence.Services;

namespace FluentMath.Distribution
{
    // one published release in the release history
    // (UpdateInfo is the counterpart of the update check: the latest release only, with its asset)
    public record ReleaseEntry(
        string Version, // three parts without the v, e.g. "2.3.0"
        string TagName,
        string Name,
        DateTimeOffset PublishedAt,
        string Notes, // the raw markdown body
        string ReleaseUrl
    );


    // the release catalog:
    // every published minor and major release from 2.0.0 on, for the release history
    //
    // - when it asks: only when the release history opens, also with the startup check switched off
    //   (opening the release history is asking)
    // - disk copy: the last fetched list, so the release history shows offline
    // - UpdateService: asks GitHub for the latest release only, to find an update
    public class ReleaseCatalog
    {
        // === fields ===

        private const string ReleasesUrl = "https://api.github.com/repos/cechout/fluent-math/releases?per_page=100";
        private const string CacheFileName = "releases.json";

        // holds what the network can bring back, apart from the state files;
        // deleting the folder loses no setting
        private const string CacheFolderName = "cache";

        // the oldest release of the catalog; the ones before it are the WPF build, without a banner
        private static readonly Version MinimumVersion = new Version(2, 0, 0);

        private static readonly JsonSerializerOptions _jsonOptions = new JsonSerializerOptions { WriteIndented = true };

        private IReadOnlyList<ReleaseEntry>? _releases;
        private bool _hasFetchedThisRun;


        // === singleton instance ===

        private static readonly ReleaseCatalog _instance = new ReleaseCatalog();
        public static ReleaseCatalog Instance => _instance;

        private ReleaseCatalog() { }


        // === public api ===

        // the releases fetched or read from disk in this run, newest first; empty before either
        public IReadOnlyList<ReleaseEntry> Releases => _releases ?? Array.Empty<ReleaseEntry>();

        // fetches the releases when the disk copy is empty or misses one;
        // null when nothing was fetched, so the caller keeps what it shows
        //
        // - a complete disk copy is not fetched again, so opening the release history costs none of the 60 requests
        //   GitHub allows per hour
        // - one fetch per run at most, so a local build numbered above every release does not ask at every opening
        //   (a failed fetch does not count, so the release history fills once the network is back)
        public async Task<IReadOnlyList<ReleaseEntry>?> EnsureCurrentAsync()
        {
            var cached = LoadCached();

            if (cached.Count > 0 && !IsMissingLatest()) return null;
            if (_hasFetchedThisRun) return null;

            var fresh = await RefreshAsync();
            _hasFetchedThisRun = fresh != null;

            return fresh;
        }

        // the releases of this run, or else the disk copy; empty without one
        // (what the release history shows before GitHub answers, and offline)
        public IReadOnlyList<ReleaseEntry> LoadCached()
        {
            if (_releases != null) return _releases;

            try
            {
                string path = CachePath();
                if (!File.Exists(path)) return Array.Empty<ReleaseEntry>();

                var cached = JsonSerializer.Deserialize<List<ReleaseEntry>>(File.ReadAllText(path));
                if (cached != null) _releases = cached;
            }
            catch (Exception ex)
            {
                // an unreadable disk copy counts as none; the next fetch overwrites it
                Debug.WriteLine($"[ReleaseCatalog] cache read failed: {ex.Message}");
            }

            return Releases;
        }

        // fetches every release from GitHub and writes the disk copy;
        // null when GitHub is unreachable or lists no usable release, and the disk copy stays
        public async Task<IReadOnlyList<ReleaseEntry>?> RefreshAsync()
        {
            try
            {
                string json = await UpdateService.Http.GetStringAsync(ReleasesUrl);

                var parsed = Parse(json);
                if (parsed.Count == 0) return null;

                _releases = parsed;
                WriteCache(parsed);

                return parsed;
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"[ReleaseCatalog] refresh failed: {ex.Message}");
                return null;
            }
        }


        // === private helpers ===

        // whether the catalog misses a release it should hold:
        // - the latest release the update check found, once it ran
        // - the running version, which is known even with the startup check switched off
        private bool IsMissingLatest()
        {
            return IsMissing(UpdateService.Instance.LatestRelease?.Version)
                || IsMissing(UpdateService.CurrentVersion);
        }

        // whether the catalog lacks the minor release a version belongs to:
        // 2.4.1 → looks for 2.4.0
        private bool IsMissing(string? version)
        {
            if (string.IsNullOrWhiteSpace(version)) return false;
            if (!Version.TryParse(version, out var parsed)) return false;

            return !Releases.Any(entry => entry.Version == $"{parsed.Major}.{parsed.Minor}.0");
        }

        // reads the releases out of the GitHub response, newest first;
        // leaves out:
        // - drafts and prereleases
        // - everything below MinimumVersion
        // - patches, which belong to their minor release
        //
        // tag "v2.4.0" → "2.4.0"
        // tag "v2.4.1" → left out, a patch
        // tag "v1.3.0" → left out, below MinimumVersion
        private static List<ReleaseEntry> Parse(string json)
        {
            var entries = new List<ReleaseEntry>();

            using var document = JsonDocument.Parse(json);
            if (document.RootElement.ValueKind != JsonValueKind.Array) return entries;

            foreach (var element in document.RootElement.EnumerateArray())
            {
                if (Flag(element, "draft") || Flag(element, "prerelease")) continue;

                string tag = Text(element, "tag_name");
                string version = tag.TrimStart('v', 'V');
                if (!Version.TryParse(version, out var parsedVersion)) continue;
                if (parsedVersion < MinimumVersion) continue;
                if (parsedVersion.Build > 0) continue;

                var published = element.TryGetProperty("published_at", out var publishedElement)
                    && publishedElement.TryGetDateTimeOffset(out var value)
                        ? value
                        : DateTimeOffset.MinValue;

                string name = Text(element, "name");
                if (string.IsNullOrWhiteSpace(name)) name = tag;

                entries.Add(new ReleaseEntry(
                    $"{parsedVersion.Major}.{parsedVersion.Minor}.{Math.Max(parsedVersion.Build, 0)}",
                    tag,
                    name,
                    published,
                    Text(element, "body"),
                    Text(element, "html_url")));
            }

            // sorts by date, since the release history opens on the first entry (GitHub sends the newest first anyway)
            return entries.OrderByDescending(e => e.PublishedAt).ToList();
        }

        private static string Text(JsonElement element, string property) =>
            element.TryGetProperty(property, out var value) && value.ValueKind == JsonValueKind.String
                ? value.GetString() ?? ""
                : "";

        private static bool Flag(JsonElement element, string property) =>
            element.TryGetProperty(property, out var value) && value.ValueKind == JsonValueKind.True;

        private static void WriteCache(List<ReleaseEntry> releases)
        {
            try
            {
                Directory.CreateDirectory(CacheFolder());
                File.WriteAllText(CachePath(), JsonSerializer.Serialize(releases, _jsonOptions));
            }
            catch (Exception ex)
            {
                // a read only or full disk costs the disk copy only; the releases of this run stay
                Debug.WriteLine($"[ReleaseCatalog] cache write failed: {ex.Message}");
            }
        }

        // under the app data folder, so the portable build keeps its disk copy next to the exe
        private static string CacheFolder() =>
            Path.Combine(PersistenceService.Instance.RootFolder, CacheFolderName);

        private static string CachePath() => Path.Combine(CacheFolder(), CacheFileName);
    }
}
