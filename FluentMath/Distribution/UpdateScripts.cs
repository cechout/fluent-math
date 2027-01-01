using System.IO;

namespace FluentMath.Distribution
{
    // the two powershell scripts of an update, as text:
    // UpdateInstaller starts one of them, and the app exits
    // (apart from UpdateInstaller, so the tests can run them on files of their own)
    public static class UpdateScripts
    {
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
        public static string Portable(string zipPath, string downloadFolder, string appFolder, string exePath)
        {
            string extractPath = Path.Combine(downloadFolder, "extract");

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
                   $"catch {{ Start-Process explorer.exe {Quote(downloadFolder)} }} " +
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
        // - a setup that ends with an error code goes the same way and is not deleted, so it can be run by hand
        //   (an exit code that cannot be read counts as success)
        public static string Installer(string installerPath, string downloadFolder, string exePath)
        {
            return "$ErrorActionPreference='Stop'; " +
                   "try { " +
                   "Wait-Process -Name 'FluentMath' -ErrorAction SilentlyContinue; " +
                   $"$setup = Start-Process -FilePath {Quote(installerPath)} -ArgumentList '/SILENT','/SUPPRESSMSGBOXES','/NORESTART','/CLOSEAPPLICATIONS' -Wait -PassThru; " +
                   "if ($setup.ExitCode) { throw 'the setup failed' }; " +
                   $"Remove-Item -LiteralPath {Quote(installerPath)} -Force -ErrorAction SilentlyContinue " +
                   "} " +
                   $"catch {{ Start-Process explorer.exe {Quote(downloadFolder)} }} " +
                   $"finally {{ Start-Process -FilePath {Quote(exePath)} }}";
        }

        private static string Quote(string value) => "'" + value.Replace("'", "''") + "'";
    }
}
