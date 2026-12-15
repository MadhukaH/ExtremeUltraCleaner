using ExtremeUltraDeepCleaner.Models;
using ExtremeUltraDeepCleaner.Services;
using System.Collections.ObjectModel;
using System.Diagnostics;
using System.Windows.Input;

namespace ExtremeUltraDeepCleaner.ViewModels
{
    /// <summary>
    /// Legacy single-screen ViewModel maintained and hardened for backward compatibility
    /// and direct sequential execution through CleanerService.
    /// </summary>
    public class MainViewModel : ViewModelBase, IProgressReporter
    {
        private const int TotalSafeSteps = 10;

        private int _currentStep;
        private double _progressPercentage;
        private string _currentStatus = "Ready to clean";
        private bool _isCleaningInProgress;
        private bool _showSummary;
        private CleaningSummary _summary = new();
        private readonly CleanerService _cleanerService;
        private readonly AsyncRelayCommand _startCleaningCommand;

        public int CurrentStep
        {
            get => _currentStep;
            set => SetProperty(ref _currentStep, value);
        }

        public double ProgressPercentage
        {
            get => _progressPercentage;
            set => SetProperty(ref _progressPercentage, value);
        }

        public string CurrentStatus
        {
            get => _currentStatus;
            set => SetProperty(ref _currentStatus, value);
        }

        public bool IsCleaningInProgress
        {
            get => _isCleaningInProgress;
            set
            {
                if (SetProperty(ref _isCleaningInProgress, value))
                {
                    _startCleaningCommand.RaiseCanExecuteChanged();
                    (CancelCommand as RelayCommand)?.RaiseCanExecuteChanged();
                }
            }
        }

        public bool ShowSummary
        {
            get => _showSummary;
            set => SetProperty(ref _showSummary, value);
        }

        public CleaningSummary Summary
        {
            get => _summary;
            set => SetProperty(ref _summary, value);
        }

        public ObservableCollection<LogEntry> LogMessages { get; } = new();

        public ICommand StartCleaningCommand => _startCleaningCommand;
        public ICommand CancelCommand { get; }

        public MainViewModel(CleanerService? cleanerService = null)
        {
            _cleanerService = cleanerService ?? new CleanerService(this);
            _startCleaningCommand = new AsyncRelayCommand(
                ExecuteCleaningAsync,
                canExecute: () => !IsCleaningInProgress,
                onError: ex =>
                {
                    LogMessage($"Unexpected error: {ex.Message}", LogLevel.Error);
                    CurrentStatus = $"Error: {ex.Message}";
                });

            CancelCommand = new RelayCommand(
                execute: () => _startCleaningCommand.Cancel(),
                canExecute: () => IsCleaningInProgress);
        }

        /// <summary>Awaited execution helper for deterministic testing.</summary>
        public Task ExecuteStartCommandAsync() => _startCleaningCommand.ExecuteAsync();

        private async Task ExecuteCleaningAsync(CancellationToken ct)
        {
            var stopwatch = Stopwatch.StartNew();
            bool wasCancelled = false;

            try
            {
                DispatcherHelper.Invoke(() =>
                {
                    IsCleaningInProgress = true;
                    ShowSummary = false;
                    LogMessages.Clear();
                    CurrentStep = 0;
                    ProgressPercentage = 0;
                    CurrentStatus = "Starting cleaning...";
                });

                _cleanerService.ResetStatistics();
                LogMessage("Starting Extreme Ultra Deep Cleaner PRO 2.0...", LogLevel.Info);

                // Execute all safe default cleaning operations in sequence with cancellation checkpoints
                Func<CancellationToken, Task>[] steps =
                {
                    token => _cleanerService.CleanUserTempAsync(token),
                    token => _cleanerService.CleanWindowsTempAsync(token),
                    token => _cleanerService.CleanDeliveryOptimizationAsync(token),
                    token => _cleanerService.CleanErrorReportsAsync(token),
                    token => _cleanerService.EmptyRecycleBinAsync(token),
                    token => _cleanerService.CleanThumbnailCacheAsync(token),
                    token => _cleanerService.CleanInternetCacheAsync(token),
                    token => _cleanerService.CleanBrowserCachesAsync(token),
                    token => _cleanerService.FlushDnsCacheAsync(token),
                    token => _cleanerService.InspectInstallerCacheAsync(token) // Safe read-only inspection
                };

                for (int i = 0; i < steps.Length; i++)
                {
                    if (ct.IsCancellationRequested)
                    {
                        wasCancelled = true;
                        break;
                    }

                    await steps[i](ct).ConfigureAwait(false);
                    int completed = i + 1;
                    DispatcherHelper.Invoke(() =>
                    {
                        CurrentStep = completed;
                        ProgressPercentage = (completed / (double)TotalSafeSteps) * 100.0;
                    });
                }
            }
            catch (OperationCanceledException)
            {
                wasCancelled = true;
                LogMessage("Operation cancelled by user.", LogLevel.Warning);
            }
            catch (Exception ex)
            {
                LogMessage($"Error: {ex.Message}", LogLevel.Error);
            }
            finally
            {
                stopwatch.Stop();
                DispatcherHelper.Invoke(() =>
                {
                    Summary = new CleaningSummary
                    {
                        TotalFilesDeleted = _cleanerService.FilesDeleted,
                        TotalFilesSkipped = _cleanerService.FilesSkipped,
                        ErrorCount = _cleanerService.ErrorCount,
                        TotalBytesFreed = _cleanerService.BytesFreed,
                        TimeTaken = stopwatch.Elapsed
                    };

                    CurrentStatus = wasCancelled ? "Cancelled" : "Cleaning Complete";
                    if (!wasCancelled)
                        ProgressPercentage = 100;
                    ShowSummary = true;
                    IsCleaningInProgress = false;
                });

                LogMessage(
                    $"{(wasCancelled ? "Cancelled" : "Done")}! Freed {Summary.SpaceFreedFormatted}, " +
                    $"{Summary.TotalFilesDeleted:N0} deleted, {Summary.TotalFilesSkipped:N0} skipped, " +
                    $"{Summary.ErrorCount} error(s), took {Summary.TimeTakenFormatted}.",
                    wasCancelled ? LogLevel.Warning : LogLevel.Success);
            }
        }

        public void ReportProgress(int step, string status)
        {
            DispatcherHelper.Invoke(() =>
            {
                CurrentStatus = status;
            });
        }

        public void LogMessage(string message, LogLevel level)
        {
            DispatcherHelper.Invoke(() =>
            {
                LogMessages.Add(new LogEntry
                {
                    Timestamp = DateTime.Now,
                    Message = message,
                    Level = level
                });
            });
        }
    }
}
