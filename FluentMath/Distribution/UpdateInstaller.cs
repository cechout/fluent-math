using System;
using System.Diagnostics;
using System.IO;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;

namespace FluentMath.Distribution
{
    // the update installer:
    // downloads the asset of this build and hands the installation to a detached powershell script,
    // since a running process cannot replace its own files
    //
    // each GitHub build takes its own asset:
    // - installer build: FluentMath_Installer.exe
    // - portable build: the portable zip
    //
    // the portable zip over an installed build would leave a stale uninstall entry, and its portable.txt would move the
    // state into Program Files
    public static class UpdateInstaller
    {
        // === fields ===

        private const string InstallerAssetName = "FluentMath_Installer.exe";
        private const string PortableAssetPrefix = "FluentMath_Portable_";
        private const string DownloadFolderName = "FluentMath_Update";

        // a client of its own for the download, apart from the one in UpdateService:
        // its timeout is 30 minutes instead of ten seconds, and it sends no api header
        private static readonly HttpClient _http = CreateClient();


        // === public api ===

        // the asset of this build in a release, by its version:
        // installer build: "2.5.0" → "FluentMath_Installer.exe"
        // portable build:  "2.5.0" → "FluentMath_Portable_2.5.0.zip"
        public static string PickAssetName(string version) =>
            AppDistribution.IsPortableBuild ? $"{PortableAssetPrefix}{version}.zip" : InstallerAssetName;

        public static string DownloadFolder =>
            Path.Combine(Path.GetTempPath(), DownloadFolderName);

        // downloads the asset into DownloadFolder and returns its path;
        // progress runs from 0 to 1;
        // null for a release without a matching asset, where the caller opens the release page
        public static async Task<string?> DownloadAsync(UpdateInfo? info, IProgress<double>? progress, CancellationToken ct)
        {
            if (info == null || string.IsNullOrEmpty(info.AssetUrl)) return null;

            Directory.CreateDirectory(DownloadFolder);
            string targetPath = Path.Combine(DownloadFolder, info.AssetName);

            using var response = await _http.GetAsync(info.AssetUrl, HttpCompletionOption.ResponseHeadersRead, ct);
            response.EnsureSuccessStatusCode();

            long total = response.Content.Headers.ContentLength ?? info.AssetSize;
            long received = 0;

            try
            {
                using (var source = await response.Content.ReadAsStreamAsync(ct))
                using (var target = new FileStream(targetPath, FileMode.Create, FileAccess.Write, FileShare.None, 81920, true))
                {
                    byte[] buffer = new byte[81920];
                    int read;

                    while ((read = await source.ReadAsync(buffer, ct)) > 0)
                    {
                        await target.WriteAsync(buffer.AsMemory(0, read), ct);
                        received += read;

                        if (total > 0) progress?.Report((double)received / total);
                    }
                }
            }
            catch
            {
                // deletes the partial file, which could leave up to 90 MB in %TEMP% otherwise
                TryDeletePartial(targetPath);
                throw;
            }

            return targetPath;
        }

        // starts the script that installs the downloaded file and starts the app again;
        // true once it runs, and the caller exits the app right after, since the script waits for that
        public static bool ApplyAndRestart(string downloadedPath)
        {
            string? exePath = Environment.ProcessPath;
            string? appFolder = Path.GetDirectoryName(exePath);
            if (string.IsNullOrEmpty(exePath) || string.IsNullOrEmpty(appFolder)) return false;

            bool portable = AppDistribution.IsPortableBuild;
            string script = portable
                ? UpdateScripts.Portable(downloadedPath, DownloadFolder, appFolder, exePath)
                : UpdateScripts.Installer(downloadedPath, DownloadFolder, exePath);

            var psi = new ProcessStartInfo
            {
                FileName = "powershell",
                UseShellExecute = false,

                // without a console window:
                // - installer build: the setup shows its own progress
                // - portable build: nothing shows, so UpdateScripts.Portable unpacks the zip the fast way
                CreateNoWindow = true,
                WorkingDirectory = DownloadFolder
            };

            psi.ArgumentList.Add("-NoProfile");
            psi.ArgumentList.Add("-ExecutionPolicy");
            psi.ArgumentList.Add("Bypass");
            psi.ArgumentList.Add("-Command");
            psi.ArgumentList.Add(script);

            return Process.Start(psi) != null;
        }


        // === private helpers ===

        private static HttpClient CreateClient()
        {
            var client = new HttpClient { Timeout = TimeSpan.FromMinutes(30) };
            client.DefaultRequestHeaders.Add("User-Agent", "FluentMath");

            return client;
        }

        private static void TryDeletePartial(string path)
        {
            try
            {
                if (File.Exists(path)) File.Delete(path);
            }
            catch { /* still locked or already gone; the next attempt truncates it anyway */ }
        }
    }
}
