using ExtremeUltraDeepCleaner.CleaningRules;
using ExtremeUltraDeepCleaner.Helpers;
using ExtremeUltraDeepCleaner.Interfaces;
using ExtremeUltraDeepCleaner.Models;
using ExtremeUltraDeepCleaner.Services;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.IO;
using System.Windows.Input;

namespace ExtremeUltraDeepCleaner.ViewModels
{
    /// <summary>
    /// ViewModel for the Scan → Review → Select → Confirm → Clean workflow.
    /// </summary>
    public class CleanerViewModel : ViewModelBase
    {
        private readonly ScanService _scanService;
        private readonly CleaningEngine _cleaningEngine;
        private readonly CleaningHistoryService _historyService;
        private readonly LoggingService _logger;
        private readonly IConfirmationService _confirmationService;
        private readonly IServiceManager _serviceManager;
        private readonly IRecycleBinApi _recycleBinApi;
        private readonly IProcessRunner _processRunner;
        private readonly ISystemInfoProvider _systemInfo;
        private readonly Func<IReadOnlyList<ICleaningRule>>? _rulesFactoryOverride;
        private readonly AppSettings _settings;
        private readonly AsyncRelayCommand _scanCommand;
        private readonly AsyncRelayCommand _cleanSelectedCommand;

        public event Action<long, int>? ScanCompleted;
        public event Action? CleaningCompleted;

        #region Bindable Properties

        private string _currentTask = "Ready to scan";
        public string CurrentTask { get => _currentTask; set => SetProperty(ref _currentTask, value); }

        private string _currentItem = string.Empty;
        public string CurrentItem { get => _currentItem; set => SetProperty(ref _currentItem, value); }

        private double _taskProgress;
        public double TaskProgress { get => _taskProgress; set => SetProperty(ref _taskProgress, value); }

        private double _overallProgress;
        public double OverallProgress { get => _overallProgress; set => SetProperty(ref _overallProgress, value); }

        private bool _isScanning;
        public bool IsScanning
        {
            get => _isScanning;
            set
            {
                if (SetProperty(ref _isScanning, value))
                {
                    OnPropertyChanged(nameof(IsBusy));
                    OnPropertyChanged(nameof(IsIdle));
                    OnPropertyChanged(nameof(CanClean));
                    OnPropertyChanged(nameof(ShowProgressPanel));
                    RaiseCommandsCanExecuteChanged();
                }
            }
        }

        private bool _isCleaning;
        public bool IsCleaning
        {
            get => _isCleaning;
            set
            {
                if (SetProperty(ref _isCleaning, value))
                {
                    OnPropertyChanged(nameof(IsBusy));
                    OnPropertyChanged(nameof(IsIdle));
                    OnPropertyChanged(nameof(CanClean));
                    OnPropertyChanged(nameof(ShowProgressPanel));
                    RaiseCommandsCanExecuteChanged();
                }
            }
        }

        private bool _hasScanResults;
        public bool HasScanResults
        {
            get => _hasScanResults;
            set
            {
                if (SetProperty(ref _hasScanResults, value))
                {
                    OnPropertyChanged(nameof(CanClean));
                    RaiseCommandsCanExecuteChanged();
                }
            }
        }

        private bool _showReport;
        public bool ShowReport
        {
            get => _showReport;
            set
            {
                if (SetProperty(ref _showReport, value))
                    OnPropertyChanged(nameof(ShowProgressPanel));
            }
        }

        private CleaningProfileType _selectedProfile = CleaningProfileType.Safe;
        public CleaningProfileType SelectedProfile
        {
            get => _selectedProfile;
            set
            {
                if (SetProperty(ref _selectedProfile, value))
                {
                    ApplyProfile();
                }
            }
        }

        private string _totalFoundSize = "0 B";
        public string TotalFoundSize { get => _totalFoundSize; set => SetProperty(ref _totalFoundSize, value); }

        private string _totalFoundFiles = "0 files";
        public string TotalFoundFiles { get => _totalFoundFiles; set => SetProperty(ref _totalFoundFiles, value); }

        private int _filesScanned;
        public int FilesScanned { get => _filesScanned; set => SetProperty(ref _filesScanned, value); }

        private int _filesDeleted;
        public int FilesDeleted { get => _filesDeleted; set => SetProperty(ref _filesDeleted, value); }

        private int _filesSkipped;
        public int FilesSkipped { get => _filesSkipped; set => SetProperty(ref _filesSkipped, value); }

        private int _errors;
        public int Errors { get => _errors; set => SetProperty(ref _errors, value); }

        private string _spaceRecovered = "0 B";
        public string SpaceRecovered { get => _spaceRecovered; set => SetProperty(ref _spaceRecovered, value); }

        private bool _hasLogs;
        public bool HasLogs { get => _hasLogs; set => SetProperty(ref _hasLogs, value); }

        public ObservableCollection<ScanResult> ScanResults { get; } = new();
        public ObservableCollection<LogEntry> LogMessages { get; } = new();

        public bool IsBusy => IsScanning || IsCleaning;
        public bool IsIdle => !IsScanning && !IsCleaning;
        public bool ShowProgressPanel => IsBusy || ShowReport;
        public bool CanClean => HasScanResults && IsIdle && ScanResults.Any(r => r.IsSelected);

        #endregion

        #region Commands

        public ICommand ScanCommand => _scanCommand;
        public ICommand CleanSelectedCommand => _cleanSelectedCommand;
        public ICommand CancelCommand { get; }
        public ICommand SelectAllCommand { get; }
        public ICommand SelectNoneCommand { get; }

        #endregion

        #region Constructor

        public CleanerViewModel(
            AppSettings settings,
            LoggingService logger,
            CleaningHistoryService? historyService = null,
            IConfirmationService? confirmationService = null,
            IServiceManager? serviceManager = null,
            IRecycleBinApi? recycleBinApi = null,
            IProcessRunner? processRunner = null,
            ISystemInfoProvider? systemInfo = null,
            Func<IReadOnlyList<ICleaningRule>>? rulesFactoryOverride = null)
        {
            _settings = settings ?? throw new ArgumentNullException(nameof(settings));
            _logger = logger ?? throw new ArgumentNullException(nameof(logger));
            _scanService = new ScanService(logger);
            _cleaningEngine = new CleaningEngine(logger);
            _historyService = historyService ?? new CleaningHistoryService(AppDataPath, logger);
            _confirmationService = confirmationService ?? new WpfConfirmationService();
            _serviceManager = serviceManager ?? new WindowsServiceManager();
            _recycleBinApi = recycleBinApi ?? new WindowsRecycleBinApi();
            _processRunner = processRunner ?? new ProcessRunner();
            _systemInfo = systemInfo ?? new WindowsSystemInfoProvider();
            _rulesFactoryOverride = rulesFactoryOverride;

            _selectedProfile = settings.DefaultProfile;

            _scanCommand = new AsyncRelayCommand(
                ScanAsync,
                () => IsIdle,
                ex => HandleCommandException("Scan", ex));

            _cleanSelectedCommand = new AsyncRelayCommand(
                CleanSelectedAsync,
                () => CanClean,
                ex => HandleCommandException("Clean", ex));

            CancelCommand = new RelayCommand(
                () => { _scanCommand.Cancel(); _cleanSelectedCommand.Cancel(); },
                () => IsBusy);

            SelectAllCommand = new RelayCommand(() =>
            {
                foreach (var r in ScanResults) r.IsSelected = true;
                UpdateTotals();
            }, () => HasScanResults && IsIdle);

            SelectNoneCommand = new RelayCommand(() =>
            {
                foreach (var r in ScanResults) r.IsSelected = false;
                UpdateTotals();
            }, () => HasScanResults && IsIdle);
        }

        private static string AppDataPath => Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
            "ExtremeUltraDeepCleaner");

        #endregion

        public void OnSettingsUpdated()
        {
            if (IsIdle)
            {
                SelectedProfile = _settings.DefaultProfile;
            }
        }

        /// <summary>Awaited test/programmatic entry point for scanning.</summary>
        public Task RunScanCommandAsync() => _scanCommand.ExecuteAsync();

        /// <summary>Awaited test/programmatic entry point for cleaning.</summary>
        public Task RunCleanCommandAsync() => _cleanSelectedCommand.ExecuteAsync();

        /// <summary>Cancels any active scan or clean operation.</summary>
        public void CancelActiveOperation()
        {
            _scanCommand.Cancel();
            _cleanSelectedCommand.Cancel();
        }

        #region Scan

        private async Task ScanAsync(CancellationToken ct)
        {
            try
            {
                DispatcherHelper.Invoke(() =>
                {
                    IsScanning = true;
                    HasScanResults = false;
                    ShowReport = false;
                    ClearScanResults();
                    LogMessages.Clear();
                    HasLogs = false;
                    CurrentTask = "Scanning system...";
                    CurrentItem = "Inspecting configured targets (read-only)";
                    TaskProgress = 0;
                    OverallProgress = 0;
                    FilesScanned = 0;
                    FilesDeleted = 0;
                    FilesSkipped = 0;
                    Errors = 0;
                    SpaceRecovered = "0 B";
                    AddLog("Starting read-only system scan...", LogLevel.Info);
                });

                var rules = BuildRules();
                var progress = new Progress<(string RuleName, int Index, int Total)>(p =>
                {
                    DispatcherHelper.Invoke(() =>
                    {
                        CurrentTask = p.Index < p.Total ? $"Scanning {p.RuleName}..." : "Finalizing scan results...";
                        CurrentItem = $"Step {Math.Min(p.Index + 1, p.Total)} of {p.Total}";
                        OverallProgress = p.Total > 0 ? (p.Index / (double)p.Total) * 100.0 : 0;
                    });
                });

                var results = await _scanService.ScanAsync(rules, progress, ct).ConfigureAwait(false);

                long totalBytesAll = results.Sum(r => r.EstimatedSize);
                int totalFilesAll = results.Sum(r => r.FileCount);

                DispatcherHelper.Invoke(() =>
                {
                    ClearScanResults();
                    foreach (var r in results)
                    {
                        r.PropertyChanged += ScanResult_PropertyChanged;
                        ScanResults.Add(r);
                    }

                    ApplyProfile();
                    UpdateTotals();
                    FilesScanned = totalFilesAll;
                    HasScanResults = results.Count > 0;
                    CurrentTask = "Scan complete — review results below";
                    CurrentItem = $"Found {ByteFormatter.Format(totalBytesAll)} across {totalFilesAll:N0} items";
                    OverallProgress = 100;
                    AddLog($"Scan complete: {ByteFormatter.Format(totalBytesAll)} across {totalFilesAll:N0} items found.", LogLevel.Success);
                });

                ScanCompleted?.Invoke(totalBytesAll, totalFilesAll);
            }
            catch (OperationCanceledException)
            {
                DispatcherHelper.Invoke(() =>
                {
                    CurrentTask = "Scan cancelled";
                    CurrentItem = "No files were modified.";
                    AddLog("Scan cancelled by user.", LogLevel.Warning);
                });
            }
            catch (Exception ex)
            {
                _logger.Error("CleanerViewModel", $"Scan failed: {ex.Message}");
                DispatcherHelper.Invoke(() =>
                {
                    CurrentTask = "Scan failed";
                    CurrentItem = ex.Message;
                    Errors++;
                    AddLog($"Scan failed: {ex.Message}", LogLevel.Error);
                });
            }
            finally
            {
                DispatcherHelper.Invoke(() => IsScanning = false);
            }
        }

        #endregion

        #region Clean

        private async Task CleanSelectedAsync(CancellationToken ct)
        {
            var selected = ScanResults.Where(r => r.IsSelected).ToList();
            if (selected.Count == 0) return;

            // Enforce SkipHighRiskTasks setting
            if (_settings.SkipHighRiskTasks)
            {
                var skippedHigh = selected.Where(r => r.Risk >= RiskLevel.High).ToList();
                if (skippedHigh.Count > 0)
                {
                    selected = selected.Where(r => r.Risk < RiskLevel.High).ToList();
                    DispatcherHelper.Invoke(() =>
                    {
                        foreach (var item in skippedHigh)
                        {
                            item.IsSelected = false;
                            AddLog($"Skipped high-risk task '{item.CategoryName}' per Settings (Skip High Risk Tasks).", LogLevel.Warning);
                        }
                    });
                    if (selected.Count == 0)
                        return;
                }
            }

            // Enforce confirmation for Medium/High/Critical tasks
            var riskyItems = selected.Where(r => r.Risk >= RiskLevel.Medium).ToList();
            if (riskyItems.Count > 0 && (_settings.ConfirmMediumRiskTasks || SelectedProfile != CleaningProfileType.Safe))
            {
                string list = string.Join("\n", riskyItems.Select(r => $"  • {r.CategoryName} ({r.RiskText}, {r.FormattedSize})"));
                bool confirmed = _confirmationService.Confirm(
                    "Confirm Cleaning Operations",
                    $"You have selected the following medium/high-risk item(s):\n\n{list}\n\n" +
                    "Please review before proceeding. Do you want to continue?",
                    isDangerous: riskyItems.Any(r => r.Risk >= RiskLevel.High));

                if (!confirmed)
                {
                    DispatcherHelper.Invoke(() => AddLog("Cleaning cancelled at confirmation prompt.", LogLevel.Warning));
                    return;
                }
            }

            // Warn if browsers are running while Browser Cache is selected
            var runningBrowserItem = selected.FirstOrDefault(r => r.BrowserIsRunning);
            if (runningBrowserItem != null)
            {
                bool proceed = _confirmationService.Confirm(
                    "Running Browsers Detected",
                    $"{runningBrowserItem.StatusNote}\n\n" +
                    "Locked cache files in running browsers will be safely skipped. Continue anyway?",
                    isDangerous: false);

                if (!proceed)
                {
                    DispatcherHelper.Invoke(() => AddLog("Cleaning cancelled so running browsers can be closed first.", LogLevel.Warning));
                    return;
                }
            }

            try
            {
                DispatcherHelper.Invoke(() =>
                {
                    IsCleaning = true;
                    ShowReport = false;
                    FilesDeleted = 0;
                    FilesSkipped = 0;
                    Errors = 0;
                    SpaceRecovered = "0 B";
                    OverallProgress = 0;
                    TaskProgress = 0;
                    CurrentTask = "Starting clean...";
                    CurrentItem = $"{selected.Count} selected category(s)";
                    AddLog($"Starting {SelectedProfile} clean ({selected.Count} selected categories)...", LogLevel.Info);
                });

                var allRules = BuildRules();
                var selectedIds = new HashSet<string>(selected.Select(s => s.CategoryId), StringComparer.OrdinalIgnoreCase);
                var rulesToRun = allRules.Where(r => selectedIds.Contains(r.Id)).ToList();
                var profileName = SelectedProfile.ToString();

                var progress = new Progress<CleaningProgress>(p =>
                {
                    DispatcherHelper.Invoke(() =>
                    {
                        CurrentTask = p.CurrentRule;
                        CurrentItem = p.CurrentAction;
                        TaskProgress = p.TaskProgressPercent;
                        OverallProgress = p.OverallProgressPercent;
                        FilesDeleted = p.FilesDeletedSoFar;
                        FilesSkipped = p.FilesSkippedSoFar;
                        Errors = p.ErrorsSoFar;
                        SpaceRecovered = ByteFormatter.Format(p.BytesRecoveredSoFar);
                    });
                });

                var session = await _cleaningEngine.RunAsync(rulesToRun, profileName, progress, ct).ConfigureAwait(false);

                DispatcherHelper.Invoke(() =>
                {
                    FilesDeleted = session.TotalFilesDeleted;
                    FilesSkipped = session.TotalFilesSkipped;
                    Errors = session.TotalErrors;
                    SpaceRecovered = ByteFormatter.Format(session.TotalBytesRecovered);
                    CurrentTask = session.WasCancelled ? "Cleaning cancelled" : "Cleaning complete!";
                    CurrentItem = $"{SpaceRecovered} recovered · {FilesDeleted:N0} deleted · {FilesSkipped:N0} skipped · {Errors:N0} errors";
                    OverallProgress = session.WasCancelled ? OverallProgress : 100;
                    ShowReport = true;

                    foreach (var r in session.Results)
                    {
                        string detail = string.IsNullOrWhiteSpace(r.StatusMessage)
                            ? $"{ByteFormatter.Format(r.BytesRecovered)} freed, {r.FilesDeleted} deleted, {r.FilesSkipped} skipped"
                            : r.StatusMessage;

                        var level = !r.Success
                            ? LogLevel.Error
                            : r.Errors.Count > 0 || r.FilesSkipped > 0
                                ? LogLevel.Warning
                                : LogLevel.Success;

                        AddLog($"{r.CategoryName}: {detail}", level);
                    }
                });

                if (_settings.KeepCleaningHistory)
                {
                    await _historyService.SaveSessionAsync(session, _settings.HistoryRetentionDays).ConfigureAwait(false);
                }

                CleaningCompleted?.Invoke();
            }
            catch (OperationCanceledException)
            {
                DispatcherHelper.Invoke(() =>
                {
                    CurrentTask = "Cleaning cancelled";
                    CurrentItem = "Operation stopped by user.";
                    ShowReport = true;
                    AddLog("Cleaning cancelled by user.", LogLevel.Warning);
                });
            }
            catch (Exception ex)
            {
                _logger.Error("CleanerViewModel", $"Cleaning failed: {ex.Message}");
                DispatcherHelper.Invoke(() =>
                {
                    CurrentTask = "Cleaning encountered an error";
                    CurrentItem = ex.Message;
                    Errors++;
                    ShowReport = true;
                    AddLog($"Cleaning error: {ex.Message}", LogLevel.Error);
                });
            }
            finally
            {
                DispatcherHelper.Invoke(() => IsCleaning = false);
            }
        }

        #endregion

        #region Helpers

        private IReadOnlyList<ICleaningRule> BuildRules()
        {
            if (_rulesFactoryOverride != null)
                return _rulesFactoryOverride();

            var validator = new SafePathValidator(_settings);
            var maintenance = new SystemMaintenanceService(_processRunner, _systemInfo);
            var browserDetection = new BrowserDetectionService();

            return new List<ICleaningRule>
            {
                // Operations 01–14 + 18 (Ops 15–17 are isolated safely in Advanced Tools)
                new UserTempCleaningRule(validator),                                                // 01
                new WindowsTempCleaningRule(validator),                                             // 02
                new PrefetchCleaningRule(validator),                                                // 03
                new WindowsUpdateCacheCleaningRule(validator, serviceManager: _serviceManager),     // 04
                new DeliveryOptimizationCleaningRule(validator, serviceManager: _serviceManager),   // 05
                new ErrorReportsCleaningRule(validator),                                            // 06
                new RecycleBinCleaningRule(validator, _recycleBinApi),                              // 07
                new ThumbnailCacheCleaningRule(validator),                                          // 08
                new SystemLogCleaningRule(validator),                                               // 09
                new InternetCacheCleaningRule(validator),                                           // 10
                new BrowserCacheCleaningRule(validator, browserDetection),                          // 11
                new DnsCacheCleaningRule(validator, _processRunner),                                // 12
                new WindowsOldCleaningRule(validator, processRunner: _processRunner, systemInfo: _systemInfo), // 13
                new WindowsInstallerCacheRule(validator, maintenance),                              // 14 (read-only inspection)
                new DiskCleanupRule(validator, maintenance),                                        // 18 (opt-in Custom)
            };
        }

        private void ApplyProfile()
        {
            var profile = SelectedProfile switch
            {
                CleaningProfileType.Safe   => CleaningProfile.Safe,
                CleaningProfileType.Deep   => CleaningProfile.Deep,
                CleaningProfileType.Custom => CleaningProfile.Custom,
                _                          => CleaningProfile.Safe
            };

            if (SelectedProfile != CleaningProfileType.Custom)
            {
                foreach (var r in ScanResults)
                {
                    // Keep read-only Installer inspection and interactive Disk Cleanup opt-in even under Safe/Deep
                    bool optInOnly = r.CategoryId is "windows-installer-inspect" or "disk-cleanup";
                    r.IsSelected = !optInOnly && profile.IncludedRiskLevels.Contains(r.Risk);
                }
            }

            UpdateTotals();
        }

        private void ScanResult_PropertyChanged(object? sender, PropertyChangedEventArgs e)
        {
            if (e.PropertyName == nameof(ScanResult.IsSelected))
            {
                UpdateTotals();
            }
        }

        private void ClearScanResults()
        {
            foreach (var r in ScanResults)
                r.PropertyChanged -= ScanResult_PropertyChanged;
            ScanResults.Clear();
        }

        private void UpdateTotals()
        {
            long total = ScanResults.Where(r => r.IsSelected).Sum(r => r.EstimatedSize);
            int files = ScanResults.Where(r => r.IsSelected).Sum(r => r.FileCount);
            TotalFoundSize = ByteFormatter.Format(total);
            TotalFoundFiles = files == 1 ? "1 item" : $"{files:N0} files";
            OnPropertyChanged(nameof(CanClean));
            RaiseCommandsCanExecuteChanged();
        }

        private const int MaxUiLogEntries = 1000;

        private void AddLog(string message, LogLevel level)
        {
            if (LogMessages.Count >= MaxUiLogEntries)
                LogMessages.RemoveAt(0);
            LogMessages.Add(new LogEntry { Timestamp = DateTime.Now, Message = message, Level = level });
            HasLogs = LogMessages.Count > 0;
        }

        private void HandleCommandException(string operation, Exception ex)
        {
            _logger.Error("CleanerViewModel", $"{operation} error: {ex.Message}");
            DispatcherHelper.Invoke(() =>
            {
                CurrentTask = $"{operation} failed";
                CurrentItem = ex.Message;
                Errors++;
                AddLog($"{operation} error: {ex.Message}", LogLevel.Error);
            });
        }

        private void RaiseCommandsCanExecuteChanged()
        {
            _scanCommand.RaiseCanExecuteChanged();
            _cleanSelectedCommand.RaiseCanExecuteChanged();
            (CancelCommand as RelayCommand)?.RaiseCanExecuteChanged();
            (SelectAllCommand as RelayCommand)?.RaiseCanExecuteChanged();
            (SelectNoneCommand as RelayCommand)?.RaiseCanExecuteChanged();
        }

        #endregion
    }
}
