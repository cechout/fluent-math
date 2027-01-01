using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using Windows.Services.Store;
using WinRT.Interop;

namespace FluentMath.Distribution
{
    public enum StoreInstallPhase
    {
        Waiting, // queued, nothing moves yet
        Downloading,
        Installing // the store swaps the package, which ends this process
    }

    public record StoreInstallProgress(StoreInstallPhase Phase, double Fraction);

    public enum StoreInstallResult
    {
        Installed, // rare; the install usually ends the process first
        Canceled,
        Failed // store error, low battery, metered connection, background installs off
    }


    // the store update source:
    // asks the Microsoft Store for a newer package and installs it
    // (the store never names the version; UpdateService takes the name from GitHub)
    public static class StoreUpdateSource
    {
        // === win32 api imports ===

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
        private static extern int RegisterApplicationRestart(string? commandLine, uint flags);

        [DllImport("kernel32.dll")]
        private static extern int UnregisterApplicationRestart();


        // === fields ===

        // flags of RegisterApplicationRestart:
        // Windows starts the app again after an update only, not after a crash, a hang or a reboot
        private const uint RestartNoCrash = 0x1;
        private const uint RestartNoHang = 0x2;
        private const uint RestartNoReboot = 0x8;

        private static StoreContext? _context;
        private static IReadOnlyList<StorePackageUpdate>? _updates;


        // === public api ===

        // asks the store for updates and keeps them for InstallAsync;
        // true when there is one;
        // throws when the store is unreachable, which UpdateService shows as a failed check
        // (ownerWindow is the window the store context belongs to, see GetContext)
        public static async Task<bool> HasUpdateAsync(nint ownerWindow)
        {
            var context = GetContext(ownerWindow);

            _updates = await context.GetAppAndOptionalStorePackageUpdatesAsync();
            return _updates.Count > 0;
        }

        // downloads and installs the updates the last HasUpdateAsync found;
        // Failed without such an update, or where the store allows no silent install
        //
        // - the install is silent: the update dialog is the consent, as in the GitHub builds
        // - the store ends the process to swap the package, so the app registers for a restart first;
        //   an install that does not complete takes the registration back
        public static async Task<StoreInstallResult> InstallAsync(IProgress<StoreInstallProgress> progress, CancellationToken ct)
        {
            var context = _context;
            if (context == null || _updates == null || _updates.Count == 0) return StoreInstallResult.Failed;
            if (!context.CanSilentlyDownloadStorePackageUpdates) return StoreInstallResult.Failed;

            RegisterApplicationRestart(null, RestartNoCrash | RestartNoHang | RestartNoReboot);

            var reporter = new Progress<StorePackageUpdateStatus>(status =>
            {
                var phase = ToPhase(status.PackageUpdateState);
                if (phase.HasValue) progress.Report(new StoreInstallProgress(phase.Value, status.PackageDownloadProgress));
            });

            try
            {
                var result = await context.TrySilentDownloadAndInstallStorePackageUpdatesAsync(_updates).AsTask(ct, reporter);

                switch (result.OverallState)
                {
                    case StorePackageUpdateState.Completed:
                        return StoreInstallResult.Installed;

                    case StorePackageUpdateState.Canceled:
                        UnregisterApplicationRestart();
                        return StoreInstallResult.Canceled;

                    default:
                        UnregisterApplicationRestart();
                        return StoreInstallResult.Failed;
                }
            }
            catch (OperationCanceledException)
            {
                UnregisterApplicationRestart();
                return StoreInstallResult.Canceled;
            }
            catch
            {
                UnregisterApplicationRestart();
                throw;
            }
        }


        // === private helpers ===

        // creates the store context once and ties it to the main window
        // (a desktop app has no CoreWindow the store could find on its own)
        private static StoreContext GetContext(nint ownerWindow)
        {
            if (_context != null) return _context;

            var context = StoreContext.GetDefault();
            InitializeWithWindow.Initialize(context, ownerWindow);

            _context = context;
            return context;
        }

        // the phase the update dialog shows for a store state;
        // null for the canceled and error states, which the result of InstallAsync reports
        private static StoreInstallPhase? ToPhase(StorePackageUpdateState state) => state switch
        {
            StorePackageUpdateState.Pending => StoreInstallPhase.Waiting,
            StorePackageUpdateState.Downloading => StoreInstallPhase.Downloading,
            StorePackageUpdateState.Deploying => StoreInstallPhase.Installing,
            StorePackageUpdateState.Completed => StoreInstallPhase.Installing,
            _ => null
        };
    }
}
