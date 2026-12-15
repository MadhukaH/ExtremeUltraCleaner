using ExtremeUltraDeepCleaner.CleaningRules;
using ExtremeUltraDeepCleaner.Helpers;
using ExtremeUltraDeepCleaner.Models;
using ExtremeUltraDeepCleaner.Services;
using Microsoft.Win32;
using System.Collections.ObjectModel;
using System.IO;
using System.Windows.Input;

namespace ExtremeUltraDeepCleaner.ViewModels
{
    // ═══════════════════════════════════════════════════════════════════════════
    // DASHBOARD VIEW MODEL
    // ═══════════════════════════════════════════════════════════════════════════
    public class DashboardViewModel : ViewModelBase
    {
        private readonly CleaningHistoryService _historyService;
        private readonly SemaphoreSlim _statsGate = new(1, 1);

        private string _systemStatus = "Ready to Scan";
        public string SystemStatus { get => _systemStatus; set => SetProperty(ref _systemStatus, value); }

        private string _junkFound = "0 B";
        public string JunkFound { get => _junkFound; set => SetProperty(ref _junkFound, value); }

        private string _lastScan = "Never";
        public string LastScan { get => _lastScan; set => SetProperty(ref _lastScan, value); }

        private string _lastClean = "Never";
        public string LastClean { get => _lastClean; set => SetProperty(ref _lastClean, value); }

        private string _totalRecovered = "0 B";
        public string TotalRecovered { get => _totalRecovered; set => SetProperty(ref _totalRecovered, value); }

        private int _totalSessions;
        public int TotalSessions { get => _totalSessions; set => SetProperty(ref _totalSessions, value); }

        public DashboardViewModel(CleaningHistoryService historyService)
        {
            _historyService = historyService;
            _ = LoadStatsAsync();
        }

        public async Task LoadStatsAsync()
        {
            await _statsGate.WaitAsync().ConfigureAwait(false);
            try
            {
                var sessions = await _historyService.LoadAsync().ConfigureAwait(false);
                var last = sessions.OrderByDescending(s => s.StartTime).FirstOrDefault();
                long lifetime = sessions.Sum(s => s.TotalBytesRecovered);

                DispatcherHelper.Invoke(() =>
                {
                    TotalRecovered = ByteFormatter.Format(lifetime);
                    TotalSessions = sessions.Count;
                    LastClean = last != null ? last.FormattedStartTime : "Never";
                    if (LastScan == "Never" && last != null)
                        LastScan = last.FormattedStartTime;
                });
            }
            finally
            {
                _statsGate.Release();
            }
        }

        public void UpdateJunkFound(long bytes, int files)
        {
            DispatcherHelper.Invoke(() =>
            {
                JunkFound = files > 0
                    ? $"{ByteFormatter.Format(bytes)} · {files:N0} items"
                    : "0 B";
                SystemStatus = files > 0 ? "Junk Found" : "System Clean";
                LastScan = DateTime.Now.ToString("yyyy-MM-dd HH:mm");
            });
        }
    }

    // ═══════════════════════════════════════════════════════════════════════════
    // HISTORY VIEW MODEL
    // ═══════════════════════════════════════════════════════════════════════════
    public class HistoryViewModel : ViewModelBase
    {
        private readonly CleaningHistoryService _historyService;
        private readonly IConfirmationService _confirmationService;
        private readonly AsyncRelayCommand _loadCommand;
        private readonly AsyncRelayCommand _clearHistoryCommand;
        private readonly SemaphoreSlim _loadGate = new(1, 1);

        public event Action? HistoryCleared;

        public ObservableCollection<CleaningSession> Sessions { get; } = new();

        private bool _isLoading;
        public bool IsLoading { get => _isLoading; set => SetProperty(ref _isLoading, value); }

        private string _statusMessage = string.Empty;
        public string StatusMessage { get => _statusMessage; set => SetProperty(ref _statusMessage, value); }

        public ICommand LoadCommand => _loadCommand;
        public ICommand ClearHistoryCommand => _clearHistoryCommand;
        public ICommand ExportSessionCommand { get; }

        public HistoryViewModel(CleaningHistoryService historyService, IConfirmationService? confirmationService = null)
        {
            _historyService = historyService;
            _confirmationService = confirmationService ?? new WpfConfirmationService();
            _loadCommand = new AsyncRelayCommand(LoadAsync);
            _clearHistoryCommand = new AsyncRelayCommand(ClearAsync, () => Sessions.Count > 0);
            ExportSessionCommand = new RelayCommand<CleaningSession>(ExportSessionInteractive);
            _ = LoadAsync(CancellationToken.None);
        }

        public Task RefreshAsync() => LoadAsync(CancellationToken.None);

        private async Task LoadAsync(CancellationToken ct)
        {
            await _loadGate.WaitAsync(ct).ConfigureAwait(false);
            try
            {
                DispatcherHelper.Invoke(() => IsLoading = true);
                var sessions = await _historyService.LoadAsync().ConfigureAwait(false);
                DispatcherHelper.Invoke(() =>
                {
                    Sessions.Clear();
                    foreach (var s in sessions.OrderByDescending(s => s.StartTime))
                        Sessions.Add(s);
                    _clearHistoryCommand.RaiseCanExecuteChanged();
                });
            }
            finally
            {
                DispatcherHelper.Invoke(() => IsLoading = false);
                _loadGate.Release();
            }
        }

        private async Task ClearAsync(CancellationToken ct)
        {
            if (Sessions.Count == 0) return;

            bool confirmed = _confirmationService.Confirm(
                "Clear Cleaning History",
                "Are you sure you want to permanently erase all saved cleaning history records?",
                isDangerous: true);

            if (!confirmed) return;

            await _loadGate.WaitAsync(ct).ConfigureAwait(false);
            try
            {
                await _historyService.ClearAllAsync().ConfigureAwait(false);
                DispatcherHelper.Invoke(() =>
                {
                    Sessions.Clear();
                    StatusMessage = "Cleaning history cleared.";
                    _clearHistoryCommand.RaiseCanExecuteChanged();
                });
            }
            finally
            {
                _loadGate.Release();
            }

            HistoryCleared?.Invoke();
        }

        private void ExportSessionInteractive(CleaningSession? session)
        {
            if (session == null) return;
            _ = ExportSessionInteractiveAsync(session);
        }

        private async Task ExportSessionInteractiveAsync(CleaningSession session)
        {
            try
            {
                string? targetPath = null;
                DispatcherHelper.Invoke(() =>
                {
                    var dlg = new SaveFileDialog
                    {
                        Title = "Export Cleaning Report",
                        Filter = "Text Report (*.txt)|*.txt|All Files (*.*)|*.*",
                        FileName = $"CleaningReport_{session.StartTime:yyyyMMdd_HHmm}.txt"
                    };

                    if (dlg.ShowDialog() == true)
                        targetPath = dlg.FileName;
                });

                if (!string.IsNullOrWhiteSpace(targetPath))
                {
                    await ExportReportAsync(targetPath, session).ConfigureAwait(false);
                    DispatcherHelper.Invoke(() => StatusMessage = $"Report exported to {targetPath}");
                }
            }
            catch (Exception ex)
            {
                DispatcherHelper.Invoke(() => StatusMessage = $"Export failed: {ex.Message}");
            }
        }

        public async Task ExportReportAsync(string filePath, CleaningSession session)
        {
            string report = $"""
                Extreme Ultra Deep Cleaner PRO 2.0
                ===================================

                Date:            {session.FormattedStartTime}
                Duration:        {session.FormattedDuration}
                Profile:         {session.Profile}
                Cancelled:       {(session.WasCancelled ? "Yes" : "No")}

                Files Deleted:   {session.TotalFilesDeleted:N0}
                Files Skipped:   {session.TotalFilesSkipped:N0}
                Errors:          {session.TotalErrors}
                Space Recovered: {session.FormattedBytesRecovered}

                Tasks Performed:
                {string.Join("\n", session.TasksPerformed.Select(t => "  • " + t))}

                Detailed Results:
                {string.Join("\n", session.Results.Select(r => $"  [{(r.Success ? "OK" : "ERR")}] {r.CategoryName}: {r.StatusMessage}"))}
                """;

            await File.WriteAllTextAsync(filePath, report).ConfigureAwait(false);
        }
    }

    // ═══════════════════════════════════════════════════════════════════════════
    // SETTINGS VIEW MODEL
    // ═══════════════════════════════════════════════════════════════════════════
    public class SettingsViewModel : ViewModelBase
    {
        private readonly SettingsService _settingsService;
        private readonly string _currentVersion;
        private readonly IUpdateService? _updateServiceOverride;

        public event Action<AppSettings>? SettingsSaved;

        public AppSettings Settings { get; }
        public ObservableCollection<string> ExcludedFolders { get; }
        public ObservableCollection<string> ExcludedFiles { get; }
        public ObservableCollection<string> ExcludedExtensions { get; }

        private string _newExclusion = string.Empty;
        public string NewExclusion { get => _newExclusion; set => SetProperty(ref _newExclusion, value); }

        private string _newFileExclusion = string.Empty;
        public string NewFileExclusion { get => _newFileExclusion; set => SetProperty(ref _newFileExclusion, value); }

        private string _newExtensionExclusion = string.Empty;
        public string NewExtensionExclusion { get => _newExtensionExclusion; set => SetProperty(ref _newExtensionExclusion, value); }

        private string _saveStatus = string.Empty;
        public string SaveStatus { get => _saveStatus; set => SetProperty(ref _saveStatus, value); }

        private string _updateStatus = string.Empty;
        public string UpdateStatus { get => _updateStatus; set => SetProperty(ref _updateStatus, value); }

        public ICommand SaveCommand { get; }
        public ICommand AddFolderExclusionCommand { get; }
        public ICommand RemoveFolderExclusionCommand { get; }
        public ICommand AddFileExclusionCommand { get; }
        public ICommand RemoveFileExclusionCommand { get; }
        public ICommand AddExtensionExclusionCommand { get; }
        public ICommand RemoveExtensionExclusionCommand { get; }
        public ICommand CheckUpdatesCommand { get; }

        public string[] Themes => new[] { "Dark", "Light", "System" };

        // Strongly-typed enum array matching Settings.DefaultProfile (fixes ComboBox binding bug)
        public CleaningProfileType[] Profiles => Enum.GetValues<CleaningProfileType>();

        public SettingsViewModel(
            AppSettings settings,
            SettingsService settingsService,
            string currentVersion = "2.0.0",
            IUpdateService? updateServiceOverride = null)
        {
            Settings = settings;
            _settingsService = settingsService;
            _currentVersion = currentVersion;
            _updateServiceOverride = updateServiceOverride;

            ExcludedFolders = new ObservableCollection<string>(settings.ExcludedFolders);
            ExcludedFiles = new ObservableCollection<string>(settings.ExcludedFiles);
            ExcludedExtensions = new ObservableCollection<string>(settings.ExcludedExtensions);

            SaveCommand = new AsyncRelayCommand(SaveAsync, onError: ex => SaveStatus = $"Save failed: {ex.Message}");
            AddFolderExclusionCommand = new RelayCommand(AddFolderExclusion);
            RemoveFolderExclusionCommand = new RelayCommand<string>(p => { if (p != null) ExcludedFolders.Remove(p); });
            AddFileExclusionCommand = new RelayCommand(AddFileExclusion);
            RemoveFileExclusionCommand = new RelayCommand<string>(p => { if (p != null) ExcludedFiles.Remove(p); });
            AddExtensionExclusionCommand = new RelayCommand(AddExtensionExclusion);
            RemoveExtensionExclusionCommand = new RelayCommand<string>(p => { if (p != null) ExcludedExtensions.Remove(p); });
            CheckUpdatesCommand = new AsyncRelayCommand(CheckUpdatesAsync);
        }

        public Task SaveSettingsAsync() => SaveAsync(CancellationToken.None);

        private async Task SaveAsync(CancellationToken ct)
        {
            Settings.ExcludedFolders = ExcludedFolders.ToList();
            Settings.ExcludedFiles = ExcludedFiles.ToList();
            Settings.ExcludedExtensions = ExcludedExtensions.ToList();
            await _settingsService.SaveAsync(Settings).ConfigureAwait(false);

            DispatcherHelper.Invoke(() =>
            {
                SaveStatus = $"Settings saved and applied ({DateTime.Now:HH:mm:ss}).";
            });

            SettingsSaved?.Invoke(Settings);
        }

        private async Task CheckUpdatesAsync(CancellationToken ct)
        {
            DispatcherHelper.Invoke(() => UpdateStatus = "Checking for updates...");
            var svc = _updateServiceOverride ?? new UpdateService(Settings.UpdateCheckUrl, _currentVersion);
            var result = await svc.CheckForUpdatesDetailedAsync(ct).ConfigureAwait(false);

            DispatcherHelper.Invoke(() =>
            {
                if (!result.Succeeded)
                {
                    UpdateStatus = $"Could not check for updates: {result.ErrorMessage ?? "Network or server unavailable."}";
                }
                else if (result.UpdateAvailable && result.Update != null)
                {
                    UpdateStatus = $"Update available: v{result.Update.Version} ({result.Update.DownloadUrl})";
                }
                else
                {
                    UpdateStatus = $"You are running the latest version (v{_currentVersion}).";
                }
            });
        }

        private void AddFolderExclusion()
        {
            string val = NewExclusion.Trim();
            if (!string.IsNullOrWhiteSpace(val) && !ExcludedFolders.Contains(val, StringComparer.OrdinalIgnoreCase))
            {
                ExcludedFolders.Add(val);
                NewExclusion = string.Empty;
            }
        }

        private void AddFileExclusion()
        {
            string val = NewFileExclusion.Trim();
            if (!string.IsNullOrWhiteSpace(val) && !ExcludedFiles.Contains(val, StringComparer.OrdinalIgnoreCase))
            {
                ExcludedFiles.Add(val);
                NewFileExclusion = string.Empty;
            }
        }

        private void AddExtensionExclusion()
        {
            string val = NewExtensionExclusion.Trim();
            if (!string.IsNullOrWhiteSpace(val) && !ExcludedExtensions.Contains(val, StringComparer.OrdinalIgnoreCase))
            {
                ExcludedExtensions.Add(val);
                NewExtensionExclusion = string.Empty;
            }
        }
    }

    // ═══════════════════════════════════════════════════════════════════════════
    // ADVANCED TOOLS VIEW MODEL (Ops 12, 13, 14, 15, 16, 17, 18 + SFC & DISM)
    // ═══════════════════════════════════════════════════════════════════════════
    public class AdvancedToolsViewModel : ViewModelBase
    {
        private readonly AppSettings _settings;
        private readonly LoggingService _logger;
        private readonly SystemMaintenanceService _maintenance;
        private readonly IConfirmationService _confirmationService;
        private readonly IProcessRunner _processRunner;
        private readonly ISystemInfoProvider _systemInfo;
        private readonly AsyncRelayCommand _enableHibernationCmd;
        private readonly AsyncRelayCommand _disableHibernationCmd;
        private readonly AsyncRelayCommand _flushDnsCmd;
        private readonly AsyncRelayCommand _runDiskCleanupCmd;
        private readonly AsyncRelayCommand _configureDiskCleanupCmd;
        private readonly AsyncRelayCommand _runDiskCleanupPresetCmd;
        private readonly AsyncRelayCommand _inspectInstallerCmd;
        private readonly AsyncRelayCommand _refreshShadowCopiesCmd;
        private readonly AsyncRelayCommand _deleteOldestShadowCmd;
        private readonly AsyncRelayCommand _scanWindowsOldCmd;
        private readonly AsyncRelayCommand _cleanWindowsOldCmd;

        private bool _hibernationEnabled;
        public bool HibernationEnabled { get => _hibernationEnabled; set => SetProperty(ref _hibernationEnabled, value); }

        private string _hibernationStatusText = "Checking hibernation configuration...";
        public string HibernationStatusText { get => _hibernationStatusText; set => SetProperty(ref _hibernationStatusText, value); }

        private string _pagefileStatusText = "Checking pagefile configuration...";
        public string PagefileStatusText { get => _pagefileStatusText; set => SetProperty(ref _pagefileStatusText, value); }

        private string _shadowCopyStatusText = "Click Refresh to inspect restore points.";
        public string ShadowCopyStatusText { get => _shadowCopyStatusText; set => SetProperty(ref _shadowCopyStatusText, value); }

        private string _installerCacheStatusText = "Click Inspect to analyze C:\\Windows\\Installer (read-only).";
        public string InstallerCacheStatusText { get => _installerCacheStatusText; set => SetProperty(ref _installerCacheStatusText, value); }

        private string _windowsOldStatusText = "Click Scan to check for previous Windows installation.";
        public string WindowsOldStatusText { get => _windowsOldStatusText; set => SetProperty(ref _windowsOldStatusText, value); }

        private string _advancedStatus = string.Empty;
        public string AdvancedStatus { get => _advancedStatus; set => SetProperty(ref _advancedStatus, value); }

        private string _advancedStatusColor = "#4CAF50";
        public string AdvancedStatusColor { get => _advancedStatusColor; set => SetProperty(ref _advancedStatusColor, value); }

        private bool _isBusy;
        public bool IsBusy
        {
            get => _isBusy;
            set
            {
                if (SetProperty(ref _isBusy, value))
                    RaiseAllCanExecute();
            }
        }

        public bool IsAdvancedActionsUnlocked => _settings.EnableAdvancedTools;

        public ICommand EnableHibernationCommand => _enableHibernationCmd;
        public ICommand DisableHibernationCommand => _disableHibernationCmd;
        public ICommand RefreshSystemInfoCommand { get; }
        public ICommand FlushDnsCommand => _flushDnsCmd;
        public ICommand LaunchDiskCleanupCommand => _runDiskCleanupCmd;
        public ICommand ConfigureDiskCleanupCommand => _configureDiskCleanupCmd;
        public ICommand RunDiskCleanupPresetCommand => _runDiskCleanupPresetCmd;
        public ICommand OpenVirtualMemoryCommand { get; }
        public ICommand InspectInstallerCacheCommand => _inspectInstallerCmd;
        public ICommand LaunchDismAnalyzeCommand { get; }
        public ICommand RefreshShadowCopiesCommand => _refreshShadowCopiesCmd;
        public ICommand OpenSystemProtectionCommand { get; }
        public ICommand DeleteOldestShadowCopyCommand => _deleteOldestShadowCmd;
        public ICommand ScanWindowsOldCommand => _scanWindowsOldCmd;
        public ICommand CleanWindowsOldCommand => _cleanWindowsOldCmd;
        public ICommand OpenStorageSenseCommand { get; }
        public ICommand LaunchSfcCommand { get; }
        public ICommand LaunchDismCommand { get; }
        public ICommand CancelCommand { get; }

        public AdvancedToolsViewModel(
            AppSettings settings,
            LoggingService logger,
            SystemMaintenanceService? maintenance = null,
            IConfirmationService? confirmationService = null,
            IProcessRunner? processRunner = null,
            ISystemInfoProvider? systemInfo = null)
        {
            _settings = settings ?? throw new ArgumentNullException(nameof(settings));
            _logger = logger ?? throw new ArgumentNullException(nameof(logger));
            _processRunner = processRunner ?? new ProcessRunner();
            _systemInfo = systemInfo ?? new WindowsSystemInfoProvider();
            _maintenance = maintenance ?? new SystemMaintenanceService(_processRunner, _systemInfo);
            _confirmationService = confirmationService ?? new WpfConfirmationService();

            _enableHibernationCmd = new AsyncRelayCommand(EnableHibernationAsync, () => !IsBusy, ex => SetError(ex.Message));
            _disableHibernationCmd = new AsyncRelayCommand(DisableHibernationAsync, () => !IsBusy, ex => SetError(ex.Message));
            _flushDnsCmd = new AsyncRelayCommand(FlushDnsAsync, () => !IsBusy, ex => SetError(ex.Message));
            _runDiskCleanupCmd = new AsyncRelayCommand(ct => RunDiskCleanupAsync(DiskCleanupMode.Interactive, ct), () => !IsBusy, ex => SetError(ex.Message));
            _configureDiskCleanupCmd = new AsyncRelayCommand(ct => RunDiskCleanupAsync(DiskCleanupMode.ConfigurePreset, ct), () => !IsBusy, ex => SetError(ex.Message));
            _runDiskCleanupPresetCmd = new AsyncRelayCommand(ct => RunDiskCleanupAsync(DiskCleanupMode.RunPreset, ct), () => !IsBusy, ex => SetError(ex.Message));
            _inspectInstallerCmd = new AsyncRelayCommand(InspectInstallerCacheAsync, () => !IsBusy, ex => SetError(ex.Message));
            _refreshShadowCopiesCmd = new AsyncRelayCommand(RefreshShadowCopiesAsync, () => !IsBusy, ex => SetError(ex.Message));
            _deleteOldestShadowCmd = new AsyncRelayCommand(DeleteOldestShadowCopyAsync, () => !IsBusy, ex => SetError(ex.Message));
            _scanWindowsOldCmd = new AsyncRelayCommand(ScanWindowsOldAsync, () => !IsBusy, ex => SetError(ex.Message));
            _cleanWindowsOldCmd = new AsyncRelayCommand(CleanWindowsOldAsync, () => !IsBusy, ex => SetError(ex.Message));

            RefreshSystemInfoCommand = new RelayCommand(RefreshLocalSystemInfo);
            OpenVirtualMemoryCommand = new RelayCommand(() => ReportLaunch("Virtual Memory Settings", _maintenance.OpenVirtualMemorySettingsUi()));
            OpenSystemProtectionCommand = new RelayCommand(() => ReportLaunch("System Protection", _maintenance.OpenSystemProtectionUi()));
            OpenStorageSenseCommand = new RelayCommand(() => ReportLaunch("Windows Storage Sense", _maintenance.OpenStorageSense()));
            LaunchSfcCommand = new RelayCommand(() => ReportLaunch("System File Checker (SFC)", _maintenance.LaunchSfc()));
            LaunchDismCommand = new RelayCommand(() => ReportLaunch("DISM RestoreHealth", _maintenance.LaunchDismRestoreHealth()));
            LaunchDismAnalyzeCommand = new RelayCommand(() => ReportLaunch("DISM AnalyzeComponentStore", _maintenance.LaunchDismAnalyzeComponentStore()));
            CancelCommand = new RelayCommand(CancelAll, () => IsBusy);

            // Detect real Hibernation & Pagefile states immediately on load (fast, non-destructive)
            RefreshLocalSystemInfo();
        }

        public void OnSettingsUpdated()
        {
            OnPropertyChanged(nameof(IsAdvancedActionsUnlocked));
        }

        public void RefreshLocalSystemInfo()
        {
            var hiber = _maintenance.GetHibernationStatus();
            HibernationEnabled = hiber.IsEnabled;
            HibernationStatusText = hiber.SummaryText;

            var pagefile = _maintenance.GetPagefileConfig();
            PagefileStatusText = pagefile.SummaryText;
        }

        private async Task EnableHibernationAsync(CancellationToken ct)
        {
            IsBusy = true;
            try
            {
                var res = await _maintenance.SetHibernationEnabledAsync(enable: true, userConfirmed: true, ct).ConfigureAwait(false);
                DispatcherHelper.Invoke(() =>
                {
                    RefreshLocalSystemInfo();
                    SetStatus(res.StatusMessage, res.Success);
                });
                if (res.Success) _logger.Info("AdvancedTools", res.StatusMessage);
                else _logger.Error("AdvancedTools", res.StatusMessage);
            }
            catch (OperationCanceledException)
            {
                DispatcherHelper.Invoke(() => SetStatus("Hibernation enable cancelled.", false, isWarning: true));
            }
            finally { DispatcherHelper.Invoke(() => IsBusy = false); }
        }

        private async Task DisableHibernationAsync(CancellationToken ct)
        {
            bool confirmed = _confirmationService.Confirm(
                "Disable Windows Hibernation",
                "Disabling hibernation deletes hiberfil.sys and turns off Hibernation (and may affect Fast Startup).\n\n" +
                "This action is reversible at any time by clicking 'Enable'.\n\nDo you want to disable hibernation?",
                isDangerous: true);

            if (!confirmed)
            {
                SetStatus("Hibernation change cancelled by user.", isSuccess: false, isWarning: true);
                return;
            }

            IsBusy = true;
            try
            {
                var res = await _maintenance.SetHibernationEnabledAsync(enable: false, userConfirmed: true, ct).ConfigureAwait(false);
                DispatcherHelper.Invoke(() =>
                {
                    RefreshLocalSystemInfo();
                    SetStatus(res.StatusMessage, res.Success);
                });
                if (res.Success) _logger.Info("AdvancedTools", res.StatusMessage);
                else _logger.Error("AdvancedTools", res.StatusMessage);
            }
            catch (OperationCanceledException)
            {
                DispatcherHelper.Invoke(() => SetStatus("Hibernation disable cancelled.", false, isWarning: true));
            }
            finally { DispatcherHelper.Invoke(() => IsBusy = false); }
        }

        private async Task FlushDnsAsync(CancellationToken ct)
        {
            IsBusy = true;
            try
            {
                var rule = new DnsCacheCleaningRule(new SafePathValidator(_settings), _processRunner);
                var result = await rule.CleanAsync(ct).ConfigureAwait(false);
                DispatcherHelper.Invoke(() => SetStatus(result.StatusMessage, result.Success));
                if (result.Success) _logger.Success("AdvancedTools", result.StatusMessage);
                else _logger.Error("AdvancedTools", result.StatusMessage);
            }
            catch (OperationCanceledException)
            {
                DispatcherHelper.Invoke(() => SetStatus("DNS flush cancelled.", false, isWarning: true));
            }
            finally { DispatcherHelper.Invoke(() => IsBusy = false); }
        }

        private async Task RunDiskCleanupAsync(DiskCleanupMode mode, CancellationToken ct)
        {
            IsBusy = true;
            try
            {
                DispatcherHelper.Invoke(() => SetStatus("Running Windows Disk Cleanup (waiting for completion)...", true));
                var res = await _maintenance.RunDiskCleanupAsync(mode, 1, ct).ConfigureAwait(false);
                DispatcherHelper.Invoke(() => SetStatus(res.StatusMessage, res.Success));
                if (res.Success) _logger.Success("AdvancedTools", res.StatusMessage);
                else _logger.Error("AdvancedTools", res.StatusMessage);
            }
            catch (OperationCanceledException)
            {
                DispatcherHelper.Invoke(() => SetStatus("Disk Cleanup cancelled.", false, isWarning: true));
            }
            finally { DispatcherHelper.Invoke(() => IsBusy = false); }
        }

        private async Task InspectInstallerCacheAsync(CancellationToken ct)
        {
            IsBusy = true;
            try
            {
                DispatcherHelper.Invoke(() => InstallerCacheStatusText = "Inspecting Windows Installer cache (read-only)...");
                var info = await _maintenance.InspectInstallerCacheAsync(null, ct).ConfigureAwait(false);
                DispatcherHelper.Invoke(() =>
                {
                    InstallerCacheStatusText = info.SummaryText;
                    SetStatus($"Installer Cache Inspection (Read-Only): {info.SummaryText}", true);
                });
                _logger.Info("AdvancedTools", $"Installer Cache inspected: {info.SummaryText}");
            }
            catch (OperationCanceledException)
            {
                DispatcherHelper.Invoke(() => SetStatus("Installer Cache inspection cancelled.", false, isWarning: true));
            }
            finally { DispatcherHelper.Invoke(() => IsBusy = false); }
        }

        private async Task RefreshShadowCopiesAsync(CancellationToken ct)
        {
            IsBusy = true;
            try
            {
                var info = await _maintenance.InspectShadowCopiesAsync(ct).ConfigureAwait(false);
                DispatcherHelper.Invoke(() =>
                {
                    ShadowCopyStatusText = info.SummaryText;
                    SetStatus(info.SummaryText, info.QuerySucceeded, isWarning: info.RequiresElevation);
                });
            }
            catch (OperationCanceledException)
            {
                DispatcherHelper.Invoke(() => SetStatus("Shadow Copy inspection cancelled.", false, isWarning: true));
            }
            finally { DispatcherHelper.Invoke(() => IsBusy = false); }
        }

        private async Task DeleteOldestShadowCopyAsync(CancellationToken ct)
        {
            if (!_settings.EnableAdvancedTools)
            {
                SetStatus("Shadow Copy cleanup is locked. Enable 'Enable Advanced Tools section' in Settings first.", false, isWarning: true);
                return;
            }

            bool confirmed = _confirmationService.Confirm(
                "WARNING: Delete Oldest Shadow Copy / Restore Point",
                "This will permanently delete the oldest Volume Shadow Copy (System Restore Point) on your system drive.\n\n" +
                "• Deleted restore points CANNOT be recovered.\n" +
                "• Newer restore points remain intact.\n\n" +
                "Are you absolutely sure you want to delete the oldest shadow copy?",
                isDangerous: true);

            if (!confirmed)
            {
                SetStatus("Shadow Copy deletion cancelled by user.", false, isWarning: true);
                return;
            }

            IsBusy = true;
            try
            {
                var res = await _maintenance.DeleteOldestShadowCopyAsync(userExplicitlyConfirmed: true, ct).ConfigureAwait(false);
                if (res.Success)
                {
                    var updated = await _maintenance.InspectShadowCopiesAsync(ct).ConfigureAwait(false);
                    DispatcherHelper.Invoke(() => ShadowCopyStatusText = updated.SummaryText);
                }

                DispatcherHelper.Invoke(() => SetStatus(res.StatusMessage, res.Success));
                if (res.Success) _logger.Warning("AdvancedTools", res.StatusMessage);
                else _logger.Error("AdvancedTools", res.StatusMessage);
            }
            catch (OperationCanceledException)
            {
                DispatcherHelper.Invoke(() => SetStatus("Shadow Copy cleanup cancelled.", false, isWarning: true));
            }
            finally { DispatcherHelper.Invoke(() => IsBusy = false); }
        }

        private async Task ScanWindowsOldAsync(CancellationToken ct)
        {
            IsBusy = true;
            try
            {
                var rule = new WindowsOldCleaningRule(new SafePathValidator(_settings), processRunner: _processRunner, systemInfo: _systemInfo);
                var scan = await rule.ScanAsync(ct).ConfigureAwait(false);
                DispatcherHelper.Invoke(() =>
                {
                    WindowsOldStatusText = scan.FileCount > 0
                        ? $"Detected: {scan.FormattedSize} ({scan.FormattedFileCount}) — {scan.StatusNote}"
                        : "Windows.old not present on this PC.";
                    SetStatus($"Windows.old scan: {WindowsOldStatusText}", true);
                });
            }
            catch (OperationCanceledException)
            {
                DispatcherHelper.Invoke(() => SetStatus("Windows.old scan cancelled.", false, isWarning: true));
            }
            finally { DispatcherHelper.Invoke(() => IsBusy = false); }
        }

        private async Task CleanWindowsOldAsync(CancellationToken ct)
        {
            bool confirmed = _confirmationService.Confirm(
                "Clean Previous Windows Installation (Windows.old)",
                "Removing Windows.old uses Windows Disk Cleanup (cleanmgr.exe) and permanently removes the ability to roll back to your previous Windows version.\n\n" +
                "Inside Disk Cleanup, select 'Clean up system files' → 'Previous Windows installation(s)' and confirm.\n\nLaunch supported Windows cleanup now?",
                isDangerous: true);

            if (!confirmed) return;

            IsBusy = true;
            try
            {
                var rule = new WindowsOldCleaningRule(new SafePathValidator(_settings), processRunner: _processRunner, systemInfo: _systemInfo);
                var result = await rule.CleanAsync(ct).ConfigureAwait(false);
                DispatcherHelper.Invoke(() =>
                {
                    WindowsOldStatusText = result.StatusMessage;
                    SetStatus(result.StatusMessage, result.Success);
                });
            }
            catch (OperationCanceledException)
            {
                DispatcherHelper.Invoke(() => SetStatus("Windows.old cleanup cancelled.", false, isWarning: true));
            }
            finally { DispatcherHelper.Invoke(() => IsBusy = false); }
        }

        private void ReportLaunch(string toolName, ShellLaunchResult result)
        {
            if (result.Launched)
            {
                SetStatus($"Launched {toolName}.", true);
                _logger.Info("AdvancedTools", $"Launched {toolName}");
            }
            else
            {
                SetError($"Failed to launch {toolName}: {result.ErrorMessage}");
            }
        }

        private void SetStatus(string message, bool isSuccess, bool isWarning = false)
        {
            AdvancedStatus = message;
            AdvancedStatusColor = isSuccess ? "#4CAF50" : isWarning ? "#FF9800" : "#F44336";
        }

        private void SetError(string message)
        {
            SetStatus(message, false);
            _logger.Error("AdvancedTools", message);
        }

        private void CancelAll()
        {
            _enableHibernationCmd.Cancel();
            _disableHibernationCmd.Cancel();
            _flushDnsCmd.Cancel();
            _runDiskCleanupCmd.Cancel();
            _configureDiskCleanupCmd.Cancel();
            _runDiskCleanupPresetCmd.Cancel();
            _inspectInstallerCmd.Cancel();
            _refreshShadowCopiesCmd.Cancel();
            _deleteOldestShadowCmd.Cancel();
            _scanWindowsOldCmd.Cancel();
            _cleanWindowsOldCmd.Cancel();
        }

        private void RaiseAllCanExecute()
        {
            _enableHibernationCmd.RaiseCanExecuteChanged();
            _disableHibernationCmd.RaiseCanExecuteChanged();
            _flushDnsCmd.RaiseCanExecuteChanged();
            _runDiskCleanupCmd.RaiseCanExecuteChanged();
            _configureDiskCleanupCmd.RaiseCanExecuteChanged();
            _runDiskCleanupPresetCmd.RaiseCanExecuteChanged();
            _inspectInstallerCmd.RaiseCanExecuteChanged();
            _refreshShadowCopiesCmd.RaiseCanExecuteChanged();
            _deleteOldestShadowCmd.RaiseCanExecuteChanged();
            _scanWindowsOldCmd.RaiseCanExecuteChanged();
            _cleanWindowsOldCmd.RaiseCanExecuteChanged();
            (CancelCommand as RelayCommand)?.RaiseCanExecuteChanged();
        }
    }

    // ═══════════════════════════════════════════════════════════════════════════
    // BROWSER CLEANER VIEW MODEL (All 6 browsers, per-browser sizes & selection)
    // ═══════════════════════════════════════════════════════════════════════════
    public class BrowserCleanerViewModel : ViewModelBase
    {
        private readonly BrowserDetectionService _browserService;
        private readonly LoggingService _logger;
        private readonly CleaningHistoryService? _historyService;
        private readonly IConfirmationService _confirmationService;
        private readonly AppSettings _settings;
        private readonly AsyncRelayCommand _refreshCommand;
        private readonly AsyncRelayCommand _cleanCommand;
        private readonly Task _initialRefreshTask;
        private bool _hasLoadedOnce;

        public event Action? CleaningCompleted;

        public ObservableCollection<BrowserInfo> Browsers { get; } = new();

        private string _status = "Detecting browsers...";
        public string Status { get => _status; set => SetProperty(ref _status, value); }

        private string _spaceRecovered = "0 B";
        public string SpaceRecovered { get => _spaceRecovered; set => SetProperty(ref _spaceRecovered, value); }

        private bool _isBusy;
        public bool IsBusy
        {
            get => _isBusy;
            set
            {
                if (SetProperty(ref _isBusy, value))
                {
                    _refreshCommand.RaiseCanExecuteChanged();
                    _cleanCommand.RaiseCanExecuteChanged();
                    (CancelCommand as RelayCommand)?.RaiseCanExecuteChanged();
                }
            }
        }

        public ICommand RefreshCommand => _refreshCommand;
        public ICommand CleanCommand => _cleanCommand;
        public ICommand CancelCommand { get; }

        public BrowserCleanerViewModel(
            AppSettings settings,
            LoggingService logger,
            CleaningHistoryService? historyService = null,
            IConfirmationService? confirmationService = null,
            BrowserDetectionService? browserService = null,
            bool autoRefresh = true)
        {
            _settings = settings;
            _logger = logger;
            _historyService = historyService;
            _confirmationService = confirmationService ?? new WpfConfirmationService();
            _browserService = browserService ?? new BrowserDetectionService();

            _refreshCommand = new AsyncRelayCommand(RefreshAsync, () => !IsBusy, ex => Status = $"Detection error: {ex.Message}");
            _cleanCommand = new AsyncRelayCommand(CleanAsync, () => !IsBusy && Browsers.Any(b => b.IsSelected), ex => Status = $"Clean error: {ex.Message}");
            CancelCommand = new RelayCommand(() => { _refreshCommand.Cancel(); _cleanCommand.Cancel(); }, () => IsBusy);

            _initialRefreshTask = autoRefresh ? _refreshCommand.ExecuteAsync() : Task.CompletedTask;
            _hasLoadedOnce = autoRefresh;
        }

        /// <summary>Lazily scans browsers once when the user first navigates to the Browser Cleaner tab.</summary>
        public Task EnsureInitialRefreshAsync()
        {
            if (_hasLoadedOnce) return Task.CompletedTask;
            _hasLoadedOnce = true;
            return _refreshCommand.ExecuteAsync();
        }

        public async Task ExecuteRefreshAsync()
        {
            _hasLoadedOnce = true;
            await _initialRefreshTask.ConfigureAwait(false);
            await _refreshCommand.ExecuteAsync().ConfigureAwait(false);
        }

        public async Task ExecuteCleanAsync()
        {
            await _initialRefreshTask.ConfigureAwait(false);
            await _cleanCommand.ExecuteAsync().ConfigureAwait(false);
        }

        private void BrowserInfo_PropertyChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
        {
            if (e.PropertyName == nameof(BrowserInfo.IsSelected))
                _cleanCommand.RaiseCanExecuteChanged();
        }

        private void ClearBrowsers()
        {
            foreach (var b in Browsers)
                b.PropertyChanged -= BrowserInfo_PropertyChanged;
            Browsers.Clear();
        }

        private async Task RefreshAsync(CancellationToken ct)
        {
            DispatcherHelper.Invoke(() =>
            {
                IsBusy = true;
                Status = "Scanning installed browsers and cache sizes...";
            });

            try
            {
                var validator = new SafePathValidator(_settings);
                var detected = await Task.Run(() => _browserService.DetectBrowsers(), ct).ConfigureAwait(false);

                foreach (var browser in detected)
                {
                    ct.ThrowIfCancellationRequested();
                    long totalBytes = 0;
                    int totalFiles = 0;
                    foreach (var path in browser.CachePaths)
                    {
                        var scan = await FileSystemHelper.ScanDirectoryAsync(path, validator, "*", true, null, ct).ConfigureAwait(false);
                        totalBytes += scan.TotalBytes;
                        totalFiles += scan.FileCount;
                    }
                    browser.EstimatedBytes = totalBytes;
                    browser.EstimatedFiles = totalFiles;
                }

                long grandTotal = detected.Sum(b => b.EstimatedBytes);
                int runningCount = detected.Count(b => b.IsRunning);

                DispatcherHelper.Invoke(() =>
                {
                    ClearBrowsers();
                    foreach (var b in detected)
                    {
                        b.PropertyChanged += BrowserInfo_PropertyChanged;
                        Browsers.Add(b);
                    }

                    Status = detected.Count > 0
                        ? $"{detected.Count} browser(s) detected · {ByteFormatter.Format(grandTotal)} total cache" +
                          (runningCount > 0 ? $" ({runningCount} currently running)" : "")
                        : "No supported browsers found (Chrome, Edge, Firefox, Brave, Opera, Opera GX).";
                    _cleanCommand.RaiseCanExecuteChanged();
                });
            }
            catch (OperationCanceledException)
            {
                DispatcherHelper.Invoke(() => Status = "Browser scan cancelled.");
            }
            finally
            {
                DispatcherHelper.Invoke(() => IsBusy = false);
            }
        }

        private async Task CleanAsync(CancellationToken ct)
        {
            var selected = Browsers.Where(b => b.IsSelected).ToList();
            if (selected.Count == 0) return;

            var runningSelected = selected.Where(b => b.IsRunning).Select(b => b.Name).ToList();
            if (runningSelected.Count > 0)
            {
                bool proceed = _confirmationService.Confirm(
                    "Running Browsers Detected",
                    $"The following selected browser(s) are currently running:\n\n  • {string.Join("\n  • ", runningSelected)}\n\n" +
                    "Active cache files may be locked and safely skipped until the browser is closed. Continue?",
                    isDangerous: false);
                if (!proceed) return;
            }

            var startTime = DateTime.Now;
            DispatcherHelper.Invoke(() =>
            {
                IsBusy = true;
                Status = "Cleaning selected browser caches...";
            });

            try
            {
                var validator = new SafePathValidator(_settings);
                var selectedNames = selected.Select(b => b.Name).ToList();
                var rule = new BrowserCacheCleaningRule(validator, _browserService, selectedNames);
                var result = await rule.CleanAsync(ct).ConfigureAwait(false);

                DispatcherHelper.Invoke(() =>
                {
                    SpaceRecovered = ByteFormatter.Format(result.BytesRecovered);
                    Status = result.StatusMessage;
                });

                if (result.Success)
                    _logger.Success("BrowserCleaner", result.StatusMessage);
                else
                    _logger.Error("BrowserCleaner", result.StatusMessage);

                if (_historyService != null && _settings.KeepCleaningHistory)
                {
                    var session = new CleaningSession
                    {
                        StartTime = startTime,
                        EndTime = DateTime.Now,
                        Profile = "Browser Cache",
                        TotalBytesRecovered = result.BytesRecovered,
                        TotalFilesDeleted = result.FilesDeleted,
                        TotalFilesSkipped = result.FilesSkipped,
                        TotalErrors = result.Errors.Count,
                        TasksPerformed = selectedNames.Select(n => $"{n} Cache").ToList(),
                        Results = new List<CleaningResult> { result }
                    };
                    await _historyService.SaveSessionAsync(session, _settings.HistoryRetentionDays).ConfigureAwait(false);
                }

                CleaningCompleted?.Invoke();
            }
            catch (OperationCanceledException)
            {
                DispatcherHelper.Invoke(() => Status = "Browser cleaning cancelled.");
            }
            finally
            {
                DispatcherHelper.Invoke(() => IsBusy = false);
            }

            // Re-scan cache sizes post-clean so UI reflects actual state
            if (!ct.IsCancellationRequested)
                await RefreshAsync(CancellationToken.None);
        }
    }
}
