using FluentMath.Models;
using FluentMath.Persistence.Services;
using Microsoft.UI.Xaml;

namespace FluentMath
{
    // the app:
    // loads everything saved on disk, then opens the one MainWindow
    public partial class App : Application
    {
        private Window? _window;

        // the settings of the calculator, one object shared by every page
        public static CalculatorSettings Settings => SettingsService.Instance.Calculator;

        public App()
        {
            InitializeComponent();

            PersistenceService.Initialize(AppDataFolder.Resolve());

            // a crash: saves what still waits on a debounce, as MainWindow_Closed does on a normal end
            // (a killed process saves nothing, since no managed code runs then)
            this.UnhandledException += (s, e) => PersistenceService.Instance.FlushAll();
        }

        protected override void OnLaunched(LaunchActivatedEventArgs args)
        {
            // loads everything from disk before MainWindow reads any of it
            SettingsService.Instance.LoadFromData(PersistenceService.Instance.LoadSettings());
            WindowStateService.Instance.LoadFromDisk(PersistenceService.Instance.LoadWindowStates());
            PageStateService.Instance.LoadFromDisk(PersistenceService.Instance.LoadPageState());
            HistoryService.Instance.LoadFromDisk(PersistenceService.Instance.LoadHistory());

            _window = new MainWindow();
            _window.Activate();
        }
    }
}
