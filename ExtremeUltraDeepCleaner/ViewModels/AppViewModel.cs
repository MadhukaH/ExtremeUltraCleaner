using ExtremeUltraDeepCleaner.Helpers;
using ExtremeUltraDeepCleaner.Models;
using ExtremeUltraDeepCleaner.Services;
using System.IO;
using System.Reflection;
using System.Windows.Input;

namespace ExtremeUltraDeepCleaner.ViewModels
{
    /// <summary>
    /// Navigation hub ViewModel. Coordinates all child ViewModels, settings propagation,
    /// and live Dashboard/History synchronization.
    /// </summary>
    public class AppViewModel : ViewModelBase
    {
        private readonly LoggingService _logger;
        private readonly CleaningHistoryService _historyService;
        private readonly SettingsService _settingsService;
        private readonly AppSettings _settings;
        private readonly IAdminService _adminService;
        private readonly Action _requestShutdown;

        private object? _currentPage;
        public object? CurrentPage { get => _currentPage; set => SetProperty(ref _currentPage, value); }

        private string _activeNav = "Dashboard";
        public string ActiveNav { get => _activeNav; set => SetProperty(ref _activeNav, value); }

        // Child ViewModels
        public DashboardViewModel Dashboard { get; }
        public CleanerViewModel Cleaner { get; }
        public BrowserCleanerViewModel BrowserCleaner { get; }
        public AdvancedToolsViewModel AdvancedTools { get; }
        public HistoryViewModel History { get; }
        public SettingsViewModel Settings { get; }

        public ICommand NavCommand { get; }
        public ICommand RestartAsAdminCommand { get; }
        public string AppVersion { get; }
        public string OsDisplayName { get; }
        public bool IsAdministrator { get; }
        public string PrivilegeLabel => IsAdministrator ? "Administrator" : "Standard User";

        public AppViewModel(
            AppSettings settings,
            LoggingService logger,
            string? appDataPathOverride = null,
            IConfirmationService? confirmationService = null,
            ISystemInfoProvider? systemInfoProvider = null,
            IProcessRunner? processRunner = null,
            IAdminService? adminService = null,
            Action? requestShutdown = null)
        {
            _settings = settings ?? throw new ArgumentNullException(nameof(settings));
            _logger = logger ?? throw new ArgumentNullException(nameof(logger));
            _adminService = adminService ?? new AdminService();
            _requestShutdown = requestShutdown ?? (() => System.Windows.Application.Current?.Shutdown());
            IsAdministrator = _adminService.IsRunningAsAdmin();

            string appDataPath = string.IsNullOrWhiteSpace(appDataPathOverride)
                ? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "ExtremeUltraDeepCleaner")
                : appDataPathOverride;

            var confirm = confirmationService ?? new WpfConfirmationService();
            var sysInfo = systemInfoProvider ?? new WindowsSystemInfoProvider();
            var runner = processRunner ?? new ProcessRunner();
            var maintenance = new SystemMaintenanceService(runner, sysInfo);

            _historyService = new CleaningHistoryService(appDataPath, logger);
            _settingsService = new SettingsService(appDataPath, logger);

            AppVersion = Assembly.GetExecutingAssembly().GetName().Version?.ToString(3) ?? "2.0.0";
            OsDisplayName = sysInfo.GetOsDisplayName();

            Dashboard = new DashboardViewModel(_historyService);
            Cleaner = new CleanerViewModel(settings, logger, _historyService, confirm, null, null, runner, sysInfo);
            BrowserCleaner = new BrowserCleanerViewModel(settings, logger, _historyService, confirm, autoRefresh: false);
            AdvancedTools = new AdvancedToolsViewModel(settings, logger, maintenance, confirm, runner, sysInfo);
            History = new HistoryViewModel(_historyService, confirm);
            Settings = new SettingsViewModel(settings, _settingsService, AppVersion);

            // Cross-ViewModel workflow integration
            Cleaner.ScanCompleted += (bytes, files) => Dashboard.UpdateJunkFound(bytes, files);
            Cleaner.CleaningCompleted += () =>
            {
                _ = Dashboard.LoadStatsAsync();
                _ = History.RefreshAsync();
            };

            BrowserCleaner.CleaningCompleted += () =>
            {
                _ = Dashboard.LoadStatsAsync();
                _ = History.RefreshAsync();
            };

            History.HistoryCleared += () =>
            {
                _ = Dashboard.LoadStatsAsync();
            };

            Settings.SettingsSaved += updated =>
            {
                _logger.DetailedLogs = updated.EnableDetailedLogs;
                ThemeManager.ApplyTheme(updated.Theme);
                Cleaner.OnSettingsUpdated();
                AdvancedTools.OnSettingsUpdated();
            };

            NavCommand = new RelayCommand<string>(Navigate);
            RestartAsAdminCommand = new RelayCommand(RestartAsAdmin, () => !IsAdministrator);
            CurrentPage = Dashboard;
        }

        private void RestartAsAdmin()
        {
            if (IsAdministrator) return;

            _logger.Info("App", "User requested elevation (Restart as Administrator)");
            if (_adminService.TryRequestElevation())
            {
                _logger.Info("App", "Elevated instance started; closing standard-user instance");
                _requestShutdown();
            }
            else
            {
                _logger.Warning("App", "Elevation request cancelled by user or could not start elevated process");
            }
        }

        private void Navigate(string? page)
        {
            ActiveNav = string.IsNullOrWhiteSpace(page) ? "Dashboard" : page;
            CurrentPage = ActiveNav switch
            {
                "Dashboard" => (object)Dashboard,
                "Cleaner"   => Cleaner,
                "Browser"   => BrowserCleaner,
                "Advanced"  => AdvancedTools,
                "History"   => History,
                "Settings"  => Settings,
                _           => Dashboard
            };

            // Refresh dynamic views lazily when navigated to (zero wasted startup disk I/O)
            if (ActiveNav == "History")
                _ = History.RefreshAsync();
            else if (ActiveNav == "Dashboard")
                _ = Dashboard.LoadStatsAsync();
            else if (ActiveNav == "Browser")
                _ = BrowserCleaner.EnsureInitialRefreshAsync();

            _logger.Debug("Navigation", $"Navigated to: {ActiveNav}");
        }
    }
}
