using ExtremeUltraDeepCleaner.Helpers;
using ExtremeUltraDeepCleaner.Models;
using ExtremeUltraDeepCleaner.Services;
using ExtremeUltraDeepCleaner.ViewModels;
using ExtremeUltraDeepCleaner.Views;
using System.IO;
using System.Threading;
using System.Windows;

namespace ExtremeUltraDeepCleaner
{
    public partial class App : Application
    {
        private const string MutexName = "ExtremeUltraDeepCleaner_SingleInstance_2.0";
        private Mutex? _mutex;
        private bool _ownsMutex;
        private LoggingService? _logger;

        protected override void OnStartup(StartupEventArgs e)
        {
            base.OnStartup(e);

            // ── Single-instance (waits briefly to allow clean Standard → Admin UAC restart handoff) ─
            _mutex = new Mutex(false, MutexName);
            try
            {
                _ownsMutex = _mutex.WaitOne(TimeSpan.FromMilliseconds(2500), false);
            }
            catch (AbandonedMutexException)
            {
                _ownsMutex = true;
            }

            if (!_ownsMutex)
            {
                MessageBox.Show(
                    "Extreme Ultra Deep Cleaner PRO 2.0 is already running.",
                    "Already Running",
                    MessageBoxButton.OK,
                    MessageBoxImage.Information);
                Current.Shutdown();
                return;
            }

            // ── Privilege detection (least-privilege asInvoker; elevation available on demand) ──
            var adminSvc = new AdminService();
            bool isAdmin = adminSvc.IsRunningAsAdmin();

            // ── AppData & Settings setup ───────────────────────────────────────
            string appDataPath = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
                "ExtremeUltraDeepCleaner");
            Directory.CreateDirectory(appDataPath);

            string logDir = Path.Combine(appDataPath, "Logs");
            _logger = new LoggingService(logDir, detailedLogs: false);

            var settingsService = new SettingsService(appDataPath, _logger);
            AppSettings settings = settingsService.LoadSync();

            // Apply loaded logging and theme settings immediately
            _logger.DetailedLogs = settings.EnableDetailedLogs;
            _logger.Info("App", $"Extreme Ultra Deep Cleaner PRO 2.0 starting ({(isAdmin ? "Administrator" : "Standard User")})");
            _logger.PurgeOldLogs(settings.LogRetentionDays);
            ThemeManager.ApplyTheme(settings.Theme);

            // ── Global exception handlers ──────────────────────────────────────
            DispatcherUnhandledException += (s, ev) =>
            {
                _logger?.WriteCrashLog(ev.Exception);
                _logger?.Error("App", $"Unhandled UI exception: {ev.Exception.Message}");
                MessageBox.Show(
                    $"An unexpected error occurred:\n\n{ev.Exception.Message}\n\nA crash log has been written to:\n{logDir}",
                    "Unexpected Error",
                    MessageBoxButton.OK,
                    MessageBoxImage.Error);
                ev.Handled = true;
            };

            TaskScheduler.UnobservedTaskException += (s, ev) =>
            {
                _logger?.WriteCrashLog(ev.Exception);
                _logger?.Error("App", $"Unobserved task exception: {ev.Exception.Message}");
                ev.SetObserved();
            };

            // ── Build and show main window ─────────────────────────────────────
            var appViewModel = new AppViewModel(settings, _logger, appDataPath);
            var mainWindow = new MainWindow(appViewModel);
            mainWindow.Show();

            _logger.Info("App", "Main window shown");

            // ── Optional non-blocking startup update check ─────────────────────
            if (settings.CheckForUpdatesOnStartup && !string.IsNullOrWhiteSpace(settings.UpdateCheckUrl))
            {
                _ = CheckStartupUpdatesAsync(settings.UpdateCheckUrl, appViewModel.AppVersion);
            }
        }

        private async Task CheckStartupUpdatesAsync(string url, string currentVersion)
        {
            try
            {
                var updateSvc = new UpdateService(url, currentVersion);
                var info = await updateSvc.CheckForUpdatesAsync().ConfigureAwait(false);
                if (info != null)
                {
                    _logger?.Info("Update", $"New version available: v{info.Version} ({info.DownloadUrl})");
                    DispatcherHelper.Invoke(() =>
                    {
                        MessageBox.Show(
                            $"A new version (v{info.Version}) is available.\n\nVisit:\n{info.DownloadUrl}",
                            "Update Available",
                            MessageBoxButton.OK,
                            MessageBoxImage.Information);
                    });
                }
            }
            catch { }
        }

        protected override void OnExit(ExitEventArgs e)
        {
            _logger?.Info("App", "Application exiting");
            if (_ownsMutex && _mutex != null)
            {
                try { _mutex.ReleaseMutex(); }
                catch { }
            }
            _mutex?.Dispose();
            _mutex = null;
            base.OnExit(e);
        }
    }
}
