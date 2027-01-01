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
        // the caller exits the app right after, since the script waits for that
        public static void ApplyAndRestart(string downloadedPath)
        {
            string? exePath = Environment.ProcessPath;
            string? appFolder = Path.GetDirectoryName(exePath);
            if (string.IsNullOrEmpty(exePath) || string.IsNullOrEmpty(appFolder)) return;

            bool portable = AppDistribution.IsPortableBuild;
            string script = portable
                ? BuildPortableScript(downloadedPath, appFolder, exePath)
                : BuildInstallerScript(downloadedPath, exePath);

            var psi = new ProcessStartInfo
            {
                FileName = "powershell",
                UseShellExecute = false,

                // without a console window:
                // - installer build: the setup shows its own progress
                // - portable build: nothing shows, so BuildPortableScript unpacks the zip the fast way
                CreateNoWindow = true,
                WorkingDirectory = DownloadFolder
            };

            psi.ArgumentList.Add("-NoProfile");
            psi.ArgumentList.Add("-ExecutionPolicy");
            psi.ArgumentList.Add("Bypass");
            psi.ArgumentList.Add("-Command");
            psi.ArgumentList.Add(script);

            Process.Start(psi);
        }


        // === private helpers ===

        private static HttpClient CreateClient()
        {
            var client = new HttpClient { Timeout = TimeSpan.FromMinutes(30) };
            client.DefaultRequestHeaders.Add("User-Agent", "FluentMath");

            return client;
        }

        // the script of the portable build:
        // 1. waits until the app has exited
        // 2. unpacks the zip into an extract folder
        // 3. copies the files over the app folder
        // 4. deletes the extract folder and the zip
        // 5. starts the app again
        //
        // - a failure opens the download folder in Explorer; the app starts either way, since the start sits in finally
        // - the zip holds one top level folder, so the files are copied out of that folder
        // - ExtractToDirectory unpacks the more than five hundred files much faster than Expand-Archive
        // - every path stands in single quotes (see Quote)
        private static string BuildPortableScript(string zipPath, string appFolder, string exePath)
        {
            string extractPath = Path.Combine(DownloadFolder, "extract");

            return "$ErrorActionPreference='Stop'; " +
                   "try { " +
                   "Wait-Process -Name 'FluentMath' -ErrorAction SilentlyContinue; " +
                   $"if (Test-Path -LiteralPath {Quote(extractPath)}) {{ Remove-Item -LiteralPath {Quote(extractPath)} -Recurse -Force }}; " +
                   "Add-Type -AssemblyName System.IO.Compression.FileSystem; " +
                   $"[System.IO.Compression.ZipFile]::ExtractToDirectory({Quote(zipPath)}, {Quote(extractPath)}); " +
                   $"$inner = Get-ChildItem -LiteralPath {Quote(extractPath)} -Directory | Select-Object -First 1; " +
                   $"$source = if ($inner) {{ $inner.FullName }} else {{ {Quote(extractPath)} }}; " +
                   $"Copy-Item -Path (Join-Path $source '*') -Destination {Quote(appFolder)} -Recurse -Force; " +
                   $"Remove-Item -LiteralPath {Quote(extractPath)} -Recurse -Force; " +
                   $"Remove-Item -LiteralPath {Quote(zipPath)} -Force " +
                   "} " +
                   $"catch {{ Start-Process explorer.exe {Quote(DownloadFolder)} }} " +
                   $"finally {{ Start-Process -FilePath {Quote(exePath)} }}";
        }

        // the script of the installer build:
        // 1. waits until the app has exited
        // 2. runs the setup and waits for it
        // 3. deletes the setup
        // 4. starts the app again
        //
        // - /SILENT shows the progress of the setup; with /VERYSILENT a minute without a window would look like a crash
        // - the script starts the app, since a silent setup skips its own launch entry (skipifsilent)
        // - the app runs unelevated, so the setup asks for elevation itself (it writes into Program Files);
        //   a declined prompt opens the download folder and starts the installed build again
        private static string BuildInstallerScript(string installerPath, string exePath)
        {
            return "$ErrorActionPreference='Stop'; " +
                   "try { " +
                   "Wait-Process -Name 'FluentMath' -ErrorAction SilentlyContinue; " +
                   $"Start-Process -FilePath {Quote(installerPath)} -ArgumentList '/SILENT','/SUPPRESSMSGBOXES','/NORESTART','/CLOSEAPPLICATIONS' -Wait; " +
                   $"Remove-Item -LiteralPath {Quote(installerPath)} -Force -ErrorAction SilentlyContinue " +
                   "} " +
                   $"catch {{ Start-Process explorer.exe {Quote(DownloadFolder)} }} " +
                   $"finally {{ Start-Process -FilePath {Quote(exePath)} }}";
        }

        private static void TryDeletePartial(string path)
        {
            try
            {
                if (File.Exists(path)) File.Delete(path);
            }
            catch { /* still locked or already gone; the next attempt truncates it anyway */ }
        }

        private static string Quote(string value) => "'" + value.Replace("'", "''") + "'";
    }
}
