using System;
using System.IO;
using FluentMath.Distribution;
using Windows.Storage;

namespace FluentMath.Persistence.Services
{
    // the app data folder:
    // decides where the json files live, by the distribution channel
    //
    // - installer: %LocalAppData%\FluentMath
    // - store: the LocalState folder of the package
    // - portable: a Persistence folder next to the exe
    //
    // the store build asks ApplicationData for the path instead of building it from %LocalAppData%:
    // - msix redirects a write to %LocalAppData% into the package, so the app itself would work with that path;
    //   Explorer runs outside the package, so "Open" on the "App Data Folder" card would show an empty folder
    // - LocalState is the same folder for the app and for Explorer, and an uninstall removes it
    public static class AppDataFolder
    {
        // === fields ===

        private const string LocalFolderName = "FluentMath";

        // next to the exe, so the whole state travels with the app folder
        // (portable build only)
        private const string PortableFolderName = "Persistence";


        // === public api ===

        // the folder for this build;
        // %LocalAppData%\FluentMath where the folder of a store or portable build cannot be used
        public static string Resolve()
        {
            if (AppDistribution.IsPackaged)
            {
                try
                {
                    return ApplicationData.Current.LocalFolder.Path;
                }
                catch { /* no app data for this package; %LocalAppData% below takes over */ }
            }

            string localAppData = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), LocalFolderName);

            if (!AppDistribution.IsPortableBuild) return localAppData;

            try
            {
                string? appFolder = Path.GetDirectoryName(Environment.ProcessPath);
                if (string.IsNullOrEmpty(appFolder)) return localAppData;

                // creates the Persistence folder at once, which doubles as the write check:
                // in a zip unpacked somewhere read only it throws, where every later save would be lost silently
                // (a folder that is there already passes even when it is read only: its settings still load,
                // where %LocalAppData% would show the app without them)
                string portableFolder = Path.Combine(appFolder, PortableFolderName);
                Directory.CreateDirectory(portableFolder);
                return portableFolder;
            }
            catch
            {
                // the app folder cannot be written; %LocalAppData% takes over
                return localAppData;
            }
        }
    }
}
