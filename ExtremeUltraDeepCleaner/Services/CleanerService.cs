using ExtremeUltraDeepCleaner.CleaningRules;
using ExtremeUltraDeepCleaner.Helpers;
using ExtremeUltraDeepCleaner.Interfaces;
using ExtremeUltraDeepCleaner.Models;

namespace ExtremeUltraDeepCleaner.Services
{
    /// <summary>
    /// Progress reporter interface for sequential cleaning operations.
    /// </summary>
    public interface IProgressReporter
    {
        void ReportProgress(int step, string status);
        void LogMessage(string message, LogLevel level);
    }

    /// <summary>
    /// Unified service exposing ALL 18 cleaning and system maintenance operations.
    /// Delegates directly to the hardened ICleaningRule and SystemMaintenanceService implementations
    /// so there is a single verified, safe code path across the entire application.
    /// </summary>
    public class CleanerService
    {
        private readonly IProgressReporter _progressReporter;
        private readonly SafePathValidator _validator;
        private readonly IServiceManager _serviceManager;
        private readonly IRecycleBinApi _recycleBinApi;
        private readonly IProcessRunner _processRunner;
        private readonly ISystemInfoProvider _systemInfo;
        private readonly BrowserDetectionService _browserDetection;
        private readonly SystemMaintenanceService _maintenance;
        private readonly List<CleaningResult> _results = new();

        private int _filesDeleted;
        private int _filesSkipped;
        private int _errorCount;
        private long _bytesFreed;

        public int FilesDeleted => _filesDeleted;
        public int FilesSkipped => _filesSkipped;
        public int ErrorCount => _errorCount;
        public long BytesFreed => _bytesFreed;
        public IReadOnlyList<CleaningResult> Results => _results;

        public CleanerService(
            IProgressReporter progressReporter,
            AppSettings? settings = null,
            IServiceManager? serviceManager = null,
            IRecycleBinApi? recycleBinApi = null,
            IProcessRunner? processRunner = null,
            ISystemInfoProvider? systemInfo = null,
            BrowserDetectionService? browserDetection = null)
        {
            _progressReporter = progressReporter ?? throw new ArgumentNullException(nameof(progressReporter));
            _validator = new SafePathValidator(settings ?? new AppSettings());
            _serviceManager = serviceManager ?? new WindowsServiceManager();
            _recycleBinApi = recycleBinApi ?? new WindowsRecycleBinApi();
            _processRunner = processRunner ?? new ProcessRunner();
            _systemInfo = systemInfo ?? new WindowsSystemInfoProvider();
            _browserDetection = browserDetection ?? new BrowserDetectionService();
            _maintenance = new SystemMaintenanceService(_processRunner, _systemInfo);
        }

        /// <summary>Resets accumulated statistics before starting a new run.</summary>
        public void ResetStatistics()
        {
            _filesDeleted = 0;
            _filesSkipped = 0;
            _errorCount = 0;
            _bytesFreed = 0;
            _results.Clear();
        }

        // 01. User Temp Cleaner
        public Task<CleaningResult> CleanUserTempAsync(CancellationToken ct = default)
            => ExecuteRuleAsync(1, new UserTempCleaningRule(_validator), ct);

        // 02. Windows Temp Cleaner
        public Task<CleaningResult> CleanWindowsTempAsync(CancellationToken ct = default)
            => ExecuteRuleAsync(2, new WindowsTempCleaningRule(_validator), ct);

        // 03. Prefetch Cleaner
        public Task<CleaningResult> CleanPrefetchAsync(CancellationToken ct = default)
            => ExecuteRuleAsync(3, new PrefetchCleaningRule(_validator), ct);

        // 04. Windows Update Cache Cleaner
        public Task<CleaningResult> CleanWindowsUpdateCacheAsync(CancellationToken ct = default)
            => ExecuteRuleAsync(4, new WindowsUpdateCacheCleaningRule(_validator, serviceManager: _serviceManager), ct);

        // 05. Delivery Optimization Cleaner
        public Task<CleaningResult> CleanDeliveryOptimizationAsync(CancellationToken ct = default)
            => ExecuteRuleAsync(5, new DeliveryOptimizationCleaningRule(_validator, serviceManager: _serviceManager), ct);

        // 06. Error Reports Cleaner
        public Task<CleaningResult> CleanErrorReportsAsync(CancellationToken ct = default)
            => ExecuteRuleAsync(6, new ErrorReportsCleaningRule(_validator), ct);

        // 07. Recycle Bin Cleaner (Official Windows Shell API)
        public Task<CleaningResult> EmptyRecycleBinAsync(CancellationToken ct = default)
            => ExecuteRuleAsync(7, new RecycleBinCleaningRule(_validator, _recycleBinApi), ct);

        // 08. Thumbnail Cache Cleaner
        public Task<CleaningResult> CleanThumbnailCacheAsync(CancellationToken ct = default)
            => ExecuteRuleAsync(8, new ThumbnailCacheCleaningRule(_validator), ct);

        // 09. Disposable Log Files Cleaner
        public Task<CleaningResult> CleanLogFilesAsync(CancellationToken ct = default)
            => ExecuteRuleAsync(9, new SystemLogCleaningRule(_validator), ct);

        // 10. Internet / Edge Cache Cleaner
        public Task<CleaningResult> CleanInternetCacheAsync(CancellationToken ct = default)
            => ExecuteRuleAsync(10, new InternetCacheCleaningRule(_validator), ct);

        // 11. Browser Cache Cleaner (Chrome, Edge, Firefox, Brave, Opera, Opera GX)
        public Task<CleaningResult> CleanBrowserCachesAsync(CancellationToken ct = default)
            => ExecuteRuleAsync(11, new BrowserCacheCleaningRule(_validator, _browserDetection), ct);

        // 12. DNS Cache Flush
        public Task<CleaningResult> FlushDnsCacheAsync(CancellationToken ct = default)
            => ExecuteRuleAsync(12, new DnsCacheCleaningRule(_validator, _processRunner), ct);

        // 13. Windows.old Supported Cleanup Workflow
        public Task<CleaningResult> CleanWindowsOldAsync(CancellationToken ct = default)
            => ExecuteRuleAsync(13, new WindowsOldCleaningRule(_validator, processRunner: _processRunner, systemInfo: _systemInfo), ct);

        // 14. Windows Installer Cache Safe Read-Only Inspection (NEVER deletes files)
        public Task<CleaningResult> InspectInstallerCacheAsync(CancellationToken ct = default)
            => ExecuteRuleAsync(14, new WindowsInstallerCacheRule(_validator, _maintenance), ct);

        /// <summary>Safe compatibility alias: strictly performs read-only inspection and NEVER deletes Installer cache.</summary>
        public Task<CleaningResult> CleanInstallerCacheAsync(CancellationToken ct = default)
            => InspectInstallerCacheAsync(ct);

        // 15. Shadow Copies Inspection & Explicit Confirmed Management
        public async Task<ShadowCopyStatusInfo> InspectShadowCopiesAsync(CancellationToken ct = default)
        {
            _progressReporter.ReportProgress(15, "Inspecting Shadow Copies (Restore Points)...");
            var info = await _maintenance.InspectShadowCopiesAsync(ct).ConfigureAwait(false);
            _progressReporter.LogMessage($"Shadow Copies: {info.SummaryText}",
                info.QuerySucceeded ? LogLevel.Info : LogLevel.Warning);
            return info;
        }

        public async Task<SystemOperationResult> DeleteOldestShadowCopyAsync(bool userExplicitlyConfirmed, CancellationToken ct = default)
        {
            _progressReporter.ReportProgress(15, "Managing Shadow Copies...");
            var op = await _maintenance.DeleteOldestShadowCopyAsync(userExplicitlyConfirmed, ct).ConfigureAwait(false);
            RecordSystemOp(15, "Shadow Copies", op);
            return op;
        }

        // 16. Hibernation Status Detection & Reversible User-Initiated Toggle
        public HibernationStatusInfo GetHibernationStatus() => _maintenance.GetHibernationStatus();

        public async Task<SystemOperationResult> SetHibernationEnabledAsync(bool enable, bool userConfirmed, CancellationToken ct = default)
        {
            _progressReporter.ReportProgress(16, enable ? "Enabling Hibernation..." : "Disabling Hibernation...");
            var op = await _maintenance.SetHibernationEnabledAsync(enable, userConfirmed, ct).ConfigureAwait(false);
            RecordSystemOp(16, "Hibernation", op);
            return op;
        }

        // 17. Pagefile Inspection (Preserves virtual memory; NEVER invokes WMIC or deletes pagefile.sys)
        public Task<PagefileConfigInfo> InspectPagefileAsync(CancellationToken ct = default)
        {
            ct.ThrowIfCancellationRequested();
            _progressReporter.ReportProgress(17, "Inspecting Pagefile Configuration...");
            var config = _maintenance.GetPagefileConfig();
            _progressReporter.LogMessage($"Pagefile (Preserved): {config.SummaryText}", LogLevel.Info);
            return Task.FromResult(config);
        }

        // 18. Windows Disk Cleanup Integration (Verified Completion & Exit Code)
        public Task<CleaningResult> RunDiskCleanupAsync(DiskCleanupMode mode = DiskCleanupMode.Interactive, CancellationToken ct = default)
            => ExecuteRuleAsync(18, new DiskCleanupRule(_validator, _maintenance, mode), ct);

        private async Task<CleaningResult> ExecuteRuleAsync(int step, ICleaningRule rule, CancellationToken ct)
        {
            _progressReporter.ReportProgress(step, $"Running {rule.Name}...");
            try
            {
                var result = await rule.CleanAsync(ct).ConfigureAwait(false);
                _results.Add(result);
                _bytesFreed += result.BytesRecovered;
                _filesDeleted += result.FilesDeleted;
                _filesSkipped += result.FilesSkipped;
                _errorCount += result.Errors.Count;

                string msg = string.IsNullOrWhiteSpace(result.StatusMessage)
                    ? $"{rule.Name}: {ByteFormatter.Format(result.BytesRecovered)} freed, {result.FilesDeleted} deleted"
                    : $"{rule.Name}: {result.StatusMessage}";

                var level = !result.Success
                    ? LogLevel.Error
                    : result.Errors.Count > 0 || result.FilesSkipped > 0
                        ? LogLevel.Warning
                        : LogLevel.Success;

                _progressReporter.LogMessage(msg, level);
                return result;
            }
            catch (OperationCanceledException)
            {
                _progressReporter.LogMessage($"{rule.Name}: Cancelled by user.", LogLevel.Warning);
                throw;
            }
            catch (Exception ex)
            {
                _errorCount++;
                var failed = new CleaningResult
                {
                    CategoryId = rule.Id,
                    CategoryName = rule.Name,
                    Success = false,
                    StatusMessage = ex.Message,
                    Errors = new List<string> { ex.Message }
                };
                _results.Add(failed);
                _progressReporter.LogMessage($"{rule.Name}: {ex.Message}", LogLevel.Error);
                return failed;
            }
        }

        private void RecordSystemOp(int step, string name, SystemOperationResult op)
        {
            _bytesFreed += op.BytesRecovered;
            _errorCount += op.ErrorList.Count;
            _results.Add(new CleaningResult
            {
                CategoryId = $"op-{step}",
                CategoryName = name,
                Success = op.Success,
                PostVerified = op.PostVerified,
                BytesRecovered = op.BytesRecovered,
                StatusMessage = op.StatusMessage,
                Errors = op.ErrorList
            });
            _progressReporter.LogMessage($"{name}: {op.StatusMessage}", op.Success ? LogLevel.Success : LogLevel.Error);
        }
    }
}
