using System;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using Windows.ApplicationModel;
using Windows.System;

namespace FluentMath.Distribution
{
    // the distribution channel:
    // the one place that says how this copy of the app was installed: installer, portable or store
    //
    // - installer and portable: the two GitHub downloads; they differ only in where the state lives
    // - store: the packaged build; the store updates it, never the updater of the app
    //
    // a packaged build cannot update itself:
    // - the store forbids it
    // - the install folder is read only and signed
    // - the inno installer would leave a second copy
    public static class AppDistribution
    {
        // === win32 api imports ===

        // the full name of the package the process runs in; the return code says whether it has one
        // https://learn.microsoft.com/en-us/windows/win32/api/appmodel/nf-appmodel-getcurrentpackagefullname
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
        private static extern int GetCurrentPackageFullName(ref int packageFullNameLength, char[]? packageFullName);

        private const int AppmodelErrorNoPackage = 15700; // APPMODEL_ERROR_NO_PACKAGE; no package identity


        // === fields ===

        // the marker of the portable build:
        // a file of this name next to the exe moves the state from %LocalAppData% into the app folder
        // (only the portable zip holds it)
        public const string PortableMarkerFileName = "portable.txt";

        private static readonly Lazy<bool> _isPackaged = new Lazy<bool>(DetectPackaged);
        private static readonly Lazy<bool> _isPortableBuild = new Lazy<bool>(DetectPortableBuild);


        // === public api ===

        public static bool IsPackaged => _isPackaged.Value;

        public static bool IsPortableBuild => _isPortableBuild.Value;

        // whether the app downloads and installs its own update
        // (the store build updates through the store, see StoreUpdateSource)
        public static bool SupportsSelfUpdate => !IsPackaged;

        // opens the product page of the app in the store, where an update can always be installed by hand;
        // nothing happens without a package identity
        //
        // the page is found by the package family name, so no store id has to be kept here
        public static Task OpenStorePageAsync()
        {
            if (!IsPackaged) return Task.CompletedTask;

            string familyName;
            try
            {
                familyName = Package.Current.Id.FamilyName;
            }
            catch
            {
                // the package identity cannot be read, so there is no page to open
                return Task.CompletedTask;
            }

            return LaunchStoreAsync(new Uri($"ms-windows-store://pdp/?PFN={familyName}"));
        }


        // === private helpers ===

        // opens uri with Launcher, or through the shell where Launcher fails
        // (Launcher may never return while the store swaps the package, so no caller waits for this method)
        private static async Task LaunchStoreAsync(Uri uri)
        {
            try
            {
                if (await Launcher.LaunchUriAsync(uri)) return;
            }
            catch { /* the shell below gets the next try */ }

            try
            {
                Process.Start(new ProcessStartInfo(uri.ToString()) { UseShellExecute = true });
            }
            catch { /* nothing left to try, the click simply does nothing */ }
        }

        // asks for the package full name with a buffer of length zero:
        // - ERROR_INSUFFICIENT_BUFFER: the app is packaged
        // - APPMODEL_ERROR_NO_PACKAGE: the app is not packaged
        // (Package.Current would throw on every unpackaged start)
        private static bool DetectPackaged()
        {
            try
            {
                int length = 0;
                return GetCurrentPackageFullName(ref length, null) != AppmodelErrorNoPackage;
            }
            catch
            {
                // a call that fails altogether counts as no package identity
                return false;
            }
        }

        // looks for the marker next to the exe;
        // a packaged build never counts as portable, since its install folder is read only
        private static bool DetectPortableBuild()
        {
            if (IsPackaged) return false;

            try
            {
                string? appFolder = Path.GetDirectoryName(Environment.ProcessPath);
                if (string.IsNullOrEmpty(appFolder)) return false;

                return File.Exists(Path.Combine(appFolder, PortableMarkerFileName));
            }
            catch
            {
                // an unreadable app folder counts as the installer build, so the state stays in %LocalAppData%
                return false;
            }
        }
    }
}
