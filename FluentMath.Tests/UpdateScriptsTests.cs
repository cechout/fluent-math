using System;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using FluentMath.Distribution;
using Xunit;

namespace FluentMath.Tests
{
    // the scripts of an update, run by the real powershell in a folder of their own
    //
    // two commands are replaced in front of the script, so a test touches nothing outside that folder:
    // - Wait-Process: does nothing, since a running Fluent Math is not part of the test
    // - Start-Process: runs the stand-in of the setup without a window; anything else only goes into started.txt
    public sealed class UpdateScriptsTests : IDisposable
    {
        // the apostrophe and the spaces test the quoting of every path
        private readonly string _root = Path.Combine(Path.GetTempPath(), "FluentMathTests", "it's a test " + Guid.NewGuid().ToString("N"));
        private readonly string _downloads;
        private readonly string _app;
        private readonly string _exe;
        private readonly string _log;

        public UpdateScriptsTests()
        {
            _downloads = Path.Combine(_root, "downloads");
            _app = Path.Combine(_root, "app");
            _exe = Path.Combine(_app, "FluentMath.exe");
            _log = Path.Combine(_root, "started.txt");
            Directory.CreateDirectory(_downloads);
            Directory.CreateDirectory(_app);
            File.WriteAllText(_exe, "old");
        }

        public void Dispose() => Directory.Delete(_root, recursive: true);

        // runs the script and returns what it started, in order
        private string[] Run(string script)
        {
            string log = _log.Replace("'", "''");
            string replaced =
                "function Wait-Process { }; " +
                "function Start-Process { param($FilePath, $ArgumentList, [switch]$Wait, [switch]$PassThru) " +
                "if ($FilePath -like '*.cmd') { " +
                "Microsoft.PowerShell.Management\\Start-Process -FilePath $FilePath -WindowStyle Hidden -Wait:$Wait -PassThru:$PassThru } " +
                $"else {{ Add-Content -LiteralPath '{log}' -Value (\"$FilePath $ArgumentList\".Trim()) }} }}; ";

            var info = new ProcessStartInfo("powershell") { UseShellExecute = false, CreateNoWindow = true };
            foreach (string argument in new[] { "-NoProfile", "-ExecutionPolicy", "Bypass", "-Command", replaced + script })
                info.ArgumentList.Add(argument);

            using Process process = Process.Start(info)!;
            if (!process.WaitForExit(60000))
            {
                process.Kill(entireProcessTree: true);
                Assert.Fail("the script did not end");
            }

            return File.Exists(_log) ? File.ReadAllLines(_log) : Array.Empty<string>();
        }

        private string Setup(int exitCode)
        {
            string path = Path.Combine(_downloads, "setup.cmd");
            File.WriteAllText(path, "@exit " + exitCode);
            return path;
        }


        // === installer build ===

        [Fact]
        public void AFinishedSetupIsDeletedAndTheAppStarts()
        {
            string setup = Setup(0);

            Assert.Equal(new[] { _exe }, Run(UpdateScripts.Installer(setup, _downloads, _exe)));
            Assert.False(File.Exists(setup));
        }

        // a setup that fails stays, its folder opens, and the app starts as it was
        [Theory]
        [InlineData(1)] // could not start
        [InlineData(5)] // cancelled
        public void AFailedSetupIsKeptAndShown(int exitCode)
        {
            string setup = Setup(exitCode);

            Assert.Equal(new[] { "explorer.exe " + _downloads, _exe }, Run(UpdateScripts.Installer(setup, _downloads, _exe)));
            Assert.True(File.Exists(setup));
        }

        // a declined elevation prompt fails the start itself, as a missing file does
        [Fact]
        public void ASetupThatCannotStartShowsTheFolder()
        {
            string missing = Path.Combine(_downloads, "missing.cmd");

            Assert.Equal(new[] { "explorer.exe " + _downloads, _exe }, Run(UpdateScripts.Installer(missing, _downloads, _exe)));
        }


        // === portable build ===

        [Fact]
        public void ThePortableZipReplacesTheFilesAndKeepsTheState()
        {
            string state = Path.Combine(_app, "Persistence", "settings.json");
            Directory.CreateDirectory(Path.GetDirectoryName(state)!);
            File.WriteAllText(state, "mine");

            string source = Path.Combine(_root, "source", "FluentMath_Portable_9.9.9");
            Directory.CreateDirectory(Path.Combine(source, "sub"));
            File.WriteAllText(Path.Combine(source, "FluentMath.exe"), "new");
            File.WriteAllText(Path.Combine(source, "sub", "added.txt"), "new");

            string zip = Path.Combine(_downloads, "portable.zip");
            ZipFile.CreateFromDirectory(Path.Combine(_root, "source"), zip);

            Assert.Equal(new[] { _exe }, Run(UpdateScripts.Portable(zip, _downloads, _app, _exe)));

            Assert.Equal("new", File.ReadAllText(_exe));
            Assert.Equal("new", File.ReadAllText(Path.Combine(_app, "sub", "added.txt")));
            Assert.Equal("mine", File.ReadAllText(state));
            Assert.Empty(Directory.GetFileSystemEntries(_downloads));
        }

        [Fact]
        public void ABrokenPortableZipIsKeptAndShown()
        {
            string zip = Path.Combine(_downloads, "portable.zip");
            File.WriteAllText(zip, "not a zip");

            Assert.Equal(new[] { "explorer.exe " + _downloads, _exe }, Run(UpdateScripts.Portable(zip, _downloads, _app, _exe)));
            Assert.Equal("old", File.ReadAllText(_exe));
            Assert.True(File.Exists(zip));
        }
    }
}
