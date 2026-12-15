using ExtremeUltraDeepCleaner.Helpers;
using ExtremeUltraDeepCleaner.Interfaces;
using ExtremeUltraDeepCleaner.Models;
using ExtremeUltraDeepCleaner.Services;
using System.Diagnostics;
using System.IO;

namespace ExtremeUltraDeepCleaner.CleaningRules
{
    /// <summary>Base class providing safe, validator-enforced, post-verified helpers for all cleaning rules.</summary>
    public abstract class BaseCleaningRule : ICleaningRule
    {
        protected readonly SafePathValidator Validator;

        protected BaseCleaningRule(SafePathValidator validator)
        {
            Validator = validator ?? throw new ArgumentNullException(nameof(validator));
        }

        public abstract string Id { get; }
        public abstract string Name { get; }
        public abstract string Description { get; }
        public abstract RiskLevel RiskLevel { get; }
        public virtual bool RequiresAdministrator => false;
        public virtual bool SupportsRollback => false;
        public abstract CleaningProfileType[] SupportedProfiles { get; }
        public abstract Task<ScanResult> ScanAsync(CancellationToken ct);
        public abstract Task<CleaningResult> CleanAsync(CancellationToken ct);

        protected static string GetWindowsDirectory()
        {
            string winDir = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
            return string.IsNullOrWhiteSpace(winDir) ? @"C:\Windows" : winDir;
        }

        /// <summary>Scans a directory safely without deleting, enforcing SafePathValidator and reparse-point checks.</summary>
        protected async Task<DirectoryScanResult> ScanDirectorySafeAsync(
            string path,
            CancellationToken ct,
            string searchPattern = "*",
            bool recursive = true,
            Func<FileInfo, bool>? fileFilter = null)
        {
            return await FileSystemHelper
                .ScanDirectoryAsync(path, Validator, searchPattern, recursive, fileFilter, ct)
                .ConfigureAwait(false);
        }

        /// <summary>
        /// Safely empties a single directory with full per-file validation, cancellation, and post-operation verification.
        /// </summary>
        protected async Task<CleaningResult> EmptyDirectoryAsync(
            string path,
            string categoryId,
            string categoryName,
            CancellationToken ct,
            string searchPattern = "*",
            bool recursive = true,
            Func<FileInfo, bool>? fileFilter = null)
        {
            var sw = Stopwatch.StartNew();

            if (!FileSystemHelper.DirectoryExistsFast(path))
            {
                sw.Stop();
                return new CleaningResult
                {
                    CategoryId = categoryId,
                    CategoryName = categoryName,
                    Success = true,
                    PostVerified = true,
                    StatusMessage = $"Target directory not present (already clean): {path}",
                    Duration = sw.Elapsed
                };
            }

            if (!Validator.IsSafeToDelete(path))
            {
                sw.Stop();
                return new CleaningResult
                {
                    CategoryId = categoryId,
                    CategoryName = categoryName,
                    Success = false,
                    PostVerified = false,
                    StatusMessage = $"Target blocked by SafePathValidator: {path}",
                    Errors = new List<string> { $"Path blocked by SafePathValidator: {path}" },
                    Duration = sw.Elapsed
                };
            }

            var clean = await FileSystemHelper
                .SafeEmptyDirectoryWithResultAsync(path, Validator, searchPattern, recursive, fileFilter, ct)
                .ConfigureAwait(false);

            // Post-operation verification (non-destructive re-scan)
            var remaining = await FileSystemHelper
                .ScanDirectoryAsync(path, Validator, searchPattern, recursive, fileFilter, ct)
                .ConfigureAwait(false);

            sw.Stop();

            bool rootAccessFailed = clean.FilesDeleted == 0 &&
                                    clean.Errors.Any(e => e.StartsWith("Cannot access directory", StringComparison.OrdinalIgnoreCase) ||
                                                          e.StartsWith("Blocked protected", StringComparison.OrdinalIgnoreCase) ||
                                                          e.StartsWith("Refused to clean", StringComparison.OrdinalIgnoreCase));

            bool success = !rootAccessFailed;
            string statusMessage = rootAccessFailed
                ? $"Access failed: {clean.Errors[0]}"
                : remaining.FileCount == 0
                    ? $"Cleaned {clean.FilesDeleted:N0} file(s) ({ByteFormatter.Format(clean.BytesFreed)} freed). Verified empty."
                    : $"Cleaned {clean.FilesDeleted:N0} file(s) ({ByteFormatter.Format(clean.BytesFreed)} freed); {clean.FilesSkipped:N0} skipped ({remaining.FileCount:N0} remaining).";

            return new CleaningResult
            {
                CategoryId = categoryId,
                CategoryName = categoryName,
                Success = success,
                PostVerified = true,
                StatusMessage = statusMessage,
                BytesRecovered = clean.BytesFreed,
                FilesDeleted = clean.FilesDeleted,
                FilesSkipped = clean.FilesSkipped,
                Errors = clean.Errors,
                Duration = sw.Elapsed
            };
        }

        /// <summary>
        /// Safely empties multiple target directories, aggregating stats and running post-verification on each.
        /// </summary>
        protected async Task<CleaningResult> EmptyDirectoriesAsync(
            IEnumerable<string> paths,
            string categoryId,
            string categoryName,
            CancellationToken ct,
            string searchPattern = "*",
            bool recursive = true,
            Func<FileInfo, bool>? fileFilter = null)
        {
            var sw = Stopwatch.StartNew();
            long totalFreed = 0;
            int totalDeleted = 0;
            int totalSkipped = 0;
            var allErrors = new List<string>();
            int targetsFound = 0;
            int targetsFailed = 0;

            foreach (var path in paths.Distinct(StringComparer.OrdinalIgnoreCase))
            {
                ct.ThrowIfCancellationRequested();
                if (!FileSystemHelper.DirectoryExistsFast(path))
                    continue;

                targetsFound++;
                var r = await EmptyDirectoryAsync(path, categoryId, categoryName, ct, searchPattern, recursive, fileFilter)
                    .ConfigureAwait(false);

                totalFreed += r.BytesRecovered;
                totalDeleted += r.FilesDeleted;
                totalSkipped += r.FilesSkipped;
                allErrors.AddRange(r.Errors);
                if (!r.Success) targetsFailed++;
            }

            sw.Stop();
            bool success = targetsFound == 0 || targetsFailed < targetsFound;
            string status = targetsFound == 0
                ? "No target folders found (already clean)."
                : success
                    ? $"Cleaned {totalDeleted:N0} file(s) ({ByteFormatter.Format(totalFreed)} freed), {totalSkipped:N0} skipped across {targetsFound} location(s)."
                    : $"Failed to clean all {targetsFound} target location(s): {allErrors.FirstOrDefault() ?? "Access denied"}";

            return new CleaningResult
            {
                CategoryId = categoryId,
                CategoryName = categoryName,
                Success = success,
                PostVerified = true,
                StatusMessage = status,
                BytesRecovered = totalFreed,
                FilesDeleted = totalDeleted,
                FilesSkipped = totalSkipped,
                Errors = allErrors,
                Duration = sw.Elapsed
            };
        }

        protected ScanResult BuildScanResult(long size, int count, string statusNote = "", bool browserIsRunning = false) => new()
        {
            CategoryId = Id,
            CategoryName = Name,
            Description = Description,
            EstimatedSize = size,
            FileCount = count,
            Risk = RiskLevel,
            IsSelected = RiskLevel == RiskLevel.Low,
            RequiresAdmin = RequiresAdministrator,
            SupportsRollback = SupportsRollback,
            BrowserIsRunning = browserIsRunning,
            StatusNote = statusNote
        };
    }

    // ═══════════════════════════════════════════════════════════════════════════
    // OP 01 — User Temp Cleaner (Low)
    // ═══════════════════════════════════════════════════════════════════════════
    public class UserTempCleaningRule : BaseCleaningRule
    {
        private readonly string _tempPath;

        public UserTempCleaningRule(SafePathValidator v, string? tempPathOverride = null) : base(v)
        {
            _tempPath = string.IsNullOrWhiteSpace(tempPathOverride) ? Path.GetTempPath() : tempPathOverride;
        }

        public override string Id => "user-temp";
        public override string Name => "User Temp Files";
        public override string Description => "Temporary files in your user profile temp folder (%TEMP%). Safe to delete; active files in use are skipped automatically.";
        public override RiskLevel RiskLevel => RiskLevel.Low;
        public override CleaningProfileType[] SupportedProfiles => new[] { CleaningProfileType.Safe, CleaningProfileType.Deep, CleaningProfileType.Custom };

        public override async Task<ScanResult> ScanAsync(CancellationToken ct)
        {
            var scan = await ScanDirectorySafeAsync(_tempPath, ct).ConfigureAwait(false);
            string note = scan.SkippedCount > 0 ? $"{scan.SkippedCount:N0} excluded/protected item(s) skipped" : string.Empty;
            return BuildScanResult(scan.TotalBytes, scan.FileCount, note);
        }

        public override Task<CleaningResult> CleanAsync(CancellationToken ct)
            => EmptyDirectoryAsync(_tempPath, Id, Name, ct);
    }

    // ═══════════════════════════════════════════════════════════════════════════
    // OP 02 — Windows Temp Cleaner (Low, Admin)
    // ═══════════════════════════════════════════════════════════════════════════
    public class WindowsTempCleaningRule : BaseCleaningRule
    {
        private readonly string _winTempPath;

        public WindowsTempCleaningRule(SafePathValidator v, string? winTempPathOverride = null) : base(v)
        {
            _winTempPath = string.IsNullOrWhiteSpace(winTempPathOverride)
                ? Path.Combine(GetWindowsDirectory(), "Temp")
                : winTempPathOverride;
        }

        public override string Id => "windows-temp";
        public override string Name => "Windows Temp Files";
        public override string Description => "Temporary files in %WINDIR%\\Temp created by Windows services and installers. Safe to delete; files currently in use are skipped.";
        public override RiskLevel RiskLevel => RiskLevel.Low;
        public override bool RequiresAdministrator => true;
        public override CleaningProfileType[] SupportedProfiles => new[] { CleaningProfileType.Safe, CleaningProfileType.Deep, CleaningProfileType.Custom };

        public override async Task<ScanResult> ScanAsync(CancellationToken ct)
        {
            var scan = await ScanDirectorySafeAsync(_winTempPath, ct).ConfigureAwait(false);
            string note = scan.Errors.Count > 0 ? "Some items require Administrator access" : string.Empty;
            return BuildScanResult(scan.TotalBytes, scan.FileCount, note);
        }

        public override Task<CleaningResult> CleanAsync(CancellationToken ct)
            => EmptyDirectoryAsync(_winTempPath, Id, Name, ct);
    }

    // ═══════════════════════════════════════════════════════════════════════════
    // OP 03 — Prefetch Cleaner (Medium, Admin) — Restored from v1.0 & hardened
    // ═══════════════════════════════════════════════════════════════════════════
    public class PrefetchCleaningRule : BaseCleaningRule
    {
        private readonly string _prefetchPath;

        public PrefetchCleaningRule(SafePathValidator v, string? prefetchPathOverride = null) : base(v)
        {
            _prefetchPath = string.IsNullOrWhiteSpace(prefetchPathOverride)
                ? Path.Combine(GetWindowsDirectory(), "Prefetch")
                : prefetchPathOverride;
        }

        public override string Id => "prefetch";
        public override string Name => "Windows Prefetch Cache";
        public override string Description => "Application prefetch (.pf) cache files in %WINDIR%\\Prefetch. Windows rebuilds these automatically; first app launch after cleaning may be slightly slower.";
        public override RiskLevel RiskLevel => RiskLevel.Medium;
        public override bool RequiresAdministrator => true;
        public override CleaningProfileType[] SupportedProfiles => new[] { CleaningProfileType.Deep, CleaningProfileType.Custom };

        public override async Task<ScanResult> ScanAsync(CancellationToken ct)
        {
            // Target ONLY top-level *.pf files; never touch ReadyBoot subdirectory or non-.pf system files
            var scan = await ScanDirectorySafeAsync(_prefetchPath, ct, "*.pf", recursive: false).ConfigureAwait(false);
            string note = scan.Errors.Count > 0 ? "Requires Administrator access to inspect Prefetch" : string.Empty;
            return BuildScanResult(scan.TotalBytes, scan.FileCount, note);
        }

        public override Task<CleaningResult> CleanAsync(CancellationToken ct)
            => EmptyDirectoryAsync(_prefetchPath, Id, Name, ct, searchPattern: "*.pf", recursive: false);
    }

    // ═══════════════════════════════════════════════════════════════════════════
    // OP 04 — Windows Update Cache Cleaner (Medium, Admin)
    // ═══════════════════════════════════════════════════════════════════════════
    public class WindowsUpdateCacheCleaningRule : BaseCleaningRule
    {
        private readonly string _downloadPath;
        private readonly IServiceManager _serviceManager;
        private readonly TimeSpan _serviceTimeout;
        private static readonly string[] UpdateServices = { "wuauserv", "bits" };

        public WindowsUpdateCacheCleaningRule(
            SafePathValidator v,
            string? downloadPathOverride = null,
            IServiceManager? serviceManager = null,
            TimeSpan? serviceTimeout = null) : base(v)
        {
            _downloadPath = string.IsNullOrWhiteSpace(downloadPathOverride)
                ? Path.Combine(GetWindowsDirectory(), "SoftwareDistribution", "Download")
                : downloadPathOverride;
            _serviceManager = serviceManager ?? new WindowsServiceManager();
            _serviceTimeout = serviceTimeout ?? TimeSpan.FromSeconds(30);
        }

        public override string Id => "windows-update-cache";
        public override string Name => "Windows Update Cache";
        public override string Description => "Downloaded Windows Update installation packages in SoftwareDistribution\\Download. Safely pauses and restores Windows Update services during maintenance.";
        public override RiskLevel RiskLevel => RiskLevel.Medium;
        public override bool RequiresAdministrator => true;
        public override CleaningProfileType[] SupportedProfiles => new[] { CleaningProfileType.Deep, CleaningProfileType.Custom };

        public override async Task<ScanResult> ScanAsync(CancellationToken ct)
        {
            var scan = await ScanDirectorySafeAsync(_downloadPath, ct).ConfigureAwait(false);
            return BuildScanResult(scan.TotalBytes, scan.FileCount);
        }

        public override async Task<CleaningResult> CleanAsync(CancellationToken ct)
        {
            var sw = Stopwatch.StartNew();
            var stoppedServices = new List<string>();
            var serviceWarnings = new List<string>();
            bool restoreFailed = false;

            if (!FileSystemHelper.DirectoryExistsFast(_downloadPath))
            {
                sw.Stop();
                return new CleaningResult
                {
                    CategoryId = Id,
                    CategoryName = Name,
                    Success = true,
                    PostVerified = true,
                    StatusMessage = "Windows Update Download cache folder does not exist (already clean).",
                    Duration = sw.Elapsed
                };
            }

            if (!Validator.IsSafeToDelete(_downloadPath))
            {
                sw.Stop();
                return new CleaningResult
                {
                    CategoryId = Id,
                    CategoryName = Name,
                    Success = false,
                    StatusMessage = $"Path blocked by SafePathValidator: {_downloadPath}",
                    Errors = new List<string> { $"Path blocked by SafePathValidator: {_downloadPath}" },
                    Duration = sw.Elapsed
                };
            }

            CleaningResult? cleanResult = null;
            try
            {
                // Detect and stop running Windows Update services only when needed
                foreach (var svcName in UpdateServices)
                {
                    ct.ThrowIfCancellationRequested();
                    var stopResult = await _serviceManager.StopServiceIfRunningAsync(svcName, _serviceTimeout, ct)
                        .ConfigureAwait(false);

                    if (stopResult.WasRunning)
                    {
                        if (stopResult.Success)
                            stoppedServices.Add(svcName);
                        else if (!string.IsNullOrWhiteSpace(stopResult.ErrorMessage))
                            serviceWarnings.Add(stopResult.ErrorMessage);
                    }
                    else if (!stopResult.Success && !string.IsNullOrWhiteSpace(stopResult.ErrorMessage))
                    {
                        serviceWarnings.Add(stopResult.ErrorMessage);
                    }
                }

                cleanResult = await EmptyDirectoryAsync(_downloadPath, Id, Name, ct).ConfigureAwait(false);
            }
            finally
            {
                // ALWAYS restore previously running services — even after cancellation or exception
                // Use CancellationToken.None so cleanup restoration is never aborted mid-start
                for (int i = stoppedServices.Count - 1; i >= 0; i--)
                {
                    var svcName = stoppedServices[i];
                    var startResult = await _serviceManager.StartServiceAsync(svcName, _serviceTimeout, CancellationToken.None)
                        .ConfigureAwait(false);
                    if (!startResult.Success)
                    {
                        restoreFailed = true;
                        serviceWarnings.Add(startResult.ErrorMessage ?? $"Failed to restore service '{svcName}'.");
                    }
                }

                sw.Stop();
            }

            cleanResult!.Duration = sw.Elapsed;
            cleanResult.Errors.AddRange(serviceWarnings);
            if (restoreFailed)
            {
                cleanResult.Success = false;
                cleanResult.StatusMessage = $"{cleanResult.StatusMessage} WARNING: Failed to restore Windows Update service(s).";
            }

            return cleanResult;
        }
    }

    // ═══════════════════════════════════════════════════════════════════════════
    // OP 05 — Delivery Optimization Cleaner (Low, Admin)
    // ═══════════════════════════════════════════════════════════════════════════
    public class DeliveryOptimizationCleaningRule : BaseCleaningRule
    {
        private readonly IReadOnlyList<string> _cachePaths;
        private readonly IServiceManager _serviceManager;
        private readonly TimeSpan _serviceTimeout;

        public DeliveryOptimizationCleaningRule(
            SafePathValidator v,
            IReadOnlyList<string>? cachePathsOverride = null,
            IServiceManager? serviceManager = null,
            TimeSpan? serviceTimeout = null) : base(v)
        {
            if (cachePathsOverride != null)
            {
                _cachePaths = cachePathsOverride;
            }
            else
            {
                string winDir = GetWindowsDirectory();
                _cachePaths = new[]
                {
                    Path.Combine(winDir, "SoftwareDistribution", "DeliveryOptimization"),
                    Path.Combine(winDir, "ServiceProfiles", "NetworkService", "AppData", "Local", "Microsoft", "Windows", "DeliveryOptimization", "Cache")
                };
            }

            _serviceManager = serviceManager ?? new WindowsServiceManager();
            _serviceTimeout = serviceTimeout ?? TimeSpan.FromSeconds(15);
        }

        public override string Id => "delivery-optimization";
        public override string Name => "Delivery Optimization Cache";
        public override string Description => "Windows Update peer-to-peer Delivery Optimization cache files. Safe to delete and regenerated as needed.";
        public override RiskLevel RiskLevel => RiskLevel.Low;
        public override bool RequiresAdministrator => true;
        public override CleaningProfileType[] SupportedProfiles => new[] { CleaningProfileType.Safe, CleaningProfileType.Deep, CleaningProfileType.Custom };

        public override async Task<ScanResult> ScanAsync(CancellationToken ct)
        {
            long totalSize = 0;
            int totalFiles = 0;
            foreach (var path in _cachePaths)
            {
                ct.ThrowIfCancellationRequested();
                var scan = await ScanDirectorySafeAsync(path, ct).ConfigureAwait(false);
                totalSize += scan.TotalBytes;
                totalFiles += scan.FileCount;
            }
            return BuildScanResult(totalSize, totalFiles);
        }

        public override async Task<CleaningResult> CleanAsync(CancellationToken ct)
        {
            bool doSvcWasRunning = false;
            bool restoreFailed = false;
            var svcWarnings = new List<string>();
            CleaningResult? result = null;

            try
            {
                // Attempt to pause Delivery Optimization service if running (non-fatal if Windows protects DoSvc)
                var stopResult = await _serviceManager.StopServiceIfRunningAsync("DoSvc", _serviceTimeout, ct)
                    .ConfigureAwait(false);
                if (stopResult.WasRunning && stopResult.Success)
                    doSvcWasRunning = true;

                result = await EmptyDirectoriesAsync(_cachePaths, Id, Name, ct).ConfigureAwait(false);
            }
            finally
            {
                if (doSvcWasRunning)
                {
                    var startResult = await _serviceManager.StartServiceAsync("DoSvc", _serviceTimeout, CancellationToken.None)
                        .ConfigureAwait(false);
                    if (!startResult.Success)
                    {
                        restoreFailed = true;
                        svcWarnings.Add(startResult.ErrorMessage ?? "Failed to restore DoSvc.");
                    }
                }
            }

            result!.Errors.AddRange(svcWarnings);
            if (restoreFailed)
            {
                result.Success = false;
                result.StatusMessage = $"{result.StatusMessage} WARNING: Failed to restore Delivery Optimization service.";
            }
            return result;
        }
    }

    // ═══════════════════════════════════════════════════════════════════════════
    // OP 06 — Error Reports Cleaner (Low)
    // ═══════════════════════════════════════════════════════════════════════════
    public class ErrorReportsCleaningRule : BaseCleaningRule
    {
        private readonly IReadOnlyList<string> _werPaths;

        public ErrorReportsCleaningRule(SafePathValidator v, IReadOnlyList<string>? werPathsOverride = null) : base(v)
        {
            if (werPathsOverride != null)
            {
                _werPaths = werPathsOverride;
            }
            else
            {
                string programData = Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData);
                string localAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
                _werPaths = new[]
                {
                    Path.Combine(string.IsNullOrWhiteSpace(programData) ? @"C:\ProgramData" : programData, @"Microsoft\Windows\WER\ReportArchive"),
                    Path.Combine(string.IsNullOrWhiteSpace(programData) ? @"C:\ProgramData" : programData, @"Microsoft\Windows\WER\ReportQueue"),
                    Path.Combine(string.IsNullOrWhiteSpace(programData) ? @"C:\ProgramData" : programData, @"Microsoft\Windows\WER\Temp"),
                    Path.Combine(localAppData, @"Microsoft\Windows\WER\ReportArchive"),
                    Path.Combine(localAppData, @"Microsoft\Windows\WER\ReportQueue"),
                    Path.Combine(localAppData, @"Microsoft\Windows\WER\Temp")
                };
            }
        }

        public override string Id => "error-reports";
        public override string Name => "Windows Error Reports";
        public override string Description => "Crash reports and temporary diagnostic queues stored by Windows Error Reporting (WER). Safe to delete.";
        public override RiskLevel RiskLevel => RiskLevel.Low;
        public override CleaningProfileType[] SupportedProfiles => new[] { CleaningProfileType.Safe, CleaningProfileType.Deep, CleaningProfileType.Custom };

        public override async Task<ScanResult> ScanAsync(CancellationToken ct)
        {
            long size = 0;
            int count = 0;
            foreach (var path in _werPaths)
            {
                ct.ThrowIfCancellationRequested();
                var scan = await ScanDirectorySafeAsync(path, ct).ConfigureAwait(false);
                size += scan.TotalBytes;
                count += scan.FileCount;
            }
            return BuildScanResult(size, count);
        }

        public override Task<CleaningResult> CleanAsync(CancellationToken ct)
            => EmptyDirectoriesAsync(_werPaths, Id, Name, ct);
    }

    // ═══════════════════════════════════════════════════════════════════════════
    // OP 07 — Recycle Bin Cleaner (Low) — Windows Shell Recycle Bin API
    // ═══════════════════════════════════════════════════════════════════════════
    public class RecycleBinCleaningRule : BaseCleaningRule
    {
        private readonly IRecycleBinApi _recycleBinApi;

        public RecycleBinCleaningRule(SafePathValidator v, IRecycleBinApi? recycleBinApi = null) : base(v)
        {
            _recycleBinApi = recycleBinApi ?? new WindowsRecycleBinApi();
        }

        public override string Id => "recycle-bin";
        public override string Name => "Recycle Bin";
        public override string Description => "Permanently empties the Windows Recycle Bin across available fixed and removable drives using official Windows Shell APIs.";
        public override RiskLevel RiskLevel => RiskLevel.Low;
        public override CleaningProfileType[] SupportedProfiles => new[] { CleaningProfileType.Safe, CleaningProfileType.Deep, CleaningProfileType.Custom };

        public override Task<ScanResult> ScanAsync(CancellationToken ct)
        {
            return Task.Run(() =>
            {
                long totalSize = 0;
                long totalItems = 0;
                int drivesWithItems = 0;
                var drives = _recycleBinApi.GetSupportedDriveRoots();

                foreach (var root in drives)
                {
                    ct.ThrowIfCancellationRequested();
                    var q = _recycleBinApi.QueryDrive(root);
                    if (!q.Succeeded) continue;
                    totalSize += q.SizeBytes;
                    totalItems += q.ItemCount;
                    if (q.ItemCount > 0 || q.SizeBytes > 0)
                        drivesWithItems++;
                }

                int clampedItems = (int)Math.Min(totalItems, int.MaxValue);
                string note = drivesWithItems > 0
                    ? $"Items detected on {drivesWithItems} drive(s)"
                    : "Recycle Bin is empty";
                return BuildScanResult(totalSize, clampedItems, note);
            }, ct);
        }

        public override Task<CleaningResult> CleanAsync(CancellationToken ct)
        {
            return Task.Run(() =>
            {
                var sw = Stopwatch.StartNew();
                long totalRecovered = 0;
                long totalDeletedItems = 0;
                long totalRemainingItems = 0;
                var errors = new List<string>();
                int drivesAttempted = 0;
                int drivesFailed = 0;

                var drives = _recycleBinApi.GetSupportedDriveRoots();

                foreach (var root in drives)
                {
                    ct.ThrowIfCancellationRequested();
                    var before = _recycleBinApi.QueryDrive(root);
                    if (!before.Succeeded || (before.ItemCount == 0 && before.SizeBytes == 0))
                        continue;

                    drivesAttempted++;
                    var emptyResult = _recycleBinApi.EmptyDrive(root);

                    // Post-operation verification using SHQueryRecycleBinW
                    var after = _recycleBinApi.QueryDrive(root);
                    long afterSize = after.Succeeded ? after.SizeBytes : before.SizeBytes;
                    long afterItems = after.Succeeded ? after.ItemCount : before.ItemCount;

                    if (emptyResult.Succeeded)
                    {
                        totalRecovered += Math.Max(0, before.SizeBytes - afterSize);
                        totalDeletedItems += Math.Max(0, before.ItemCount - afterItems);
                        totalRemainingItems += afterItems;
                    }
                    else
                    {
                        drivesFailed++;
                        totalRemainingItems += afterItems;
                        errors.Add(emptyResult.ErrorMessage ?? $"Failed to empty Recycle Bin on {root}.");
                    }
                }

                sw.Stop();
                bool success = drivesFailed == 0;
                string status = drivesAttempted == 0
                    ? "Recycle Bin was already empty across all supported drives."
                    : success
                        ? $"Emptied {totalDeletedItems:N0} item(s) ({ByteFormatter.Format(totalRecovered)} freed) across {drivesAttempted} drive(s)."
                        : $"Failed to empty Recycle Bin on {drivesFailed} of {drivesAttempted} drive(s): {errors.FirstOrDefault()}";

                return new CleaningResult
                {
                    CategoryId = Id,
                    CategoryName = Name,
                    Success = success,
                    PostVerified = true,
                    StatusMessage = status,
                    BytesRecovered = totalRecovered,
                    FilesDeleted = (int)Math.Min(totalDeletedItems, int.MaxValue),
                    FilesSkipped = (int)Math.Min(totalRemainingItems, int.MaxValue),
                    Errors = errors,
                    Duration = sw.Elapsed
                };
            }, ct);
        }
    }

    // ═══════════════════════════════════════════════════════════════════════════
    // OP 08 — Thumbnail Cache Cleaner (Low)
    // ═══════════════════════════════════════════════════════════════════════════
    public class ThumbnailCacheCleaningRule : BaseCleaningRule
    {
        private readonly string _explorerPath;

        public ThumbnailCacheCleaningRule(SafePathValidator v, string? explorerPathOverride = null) : base(v)
        {
            _explorerPath = string.IsNullOrWhiteSpace(explorerPathOverride)
                ? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), @"Microsoft\Windows\Explorer")
                : explorerPathOverride;
        }

        public override string Id => "thumbnail-cache";
        public override string Name => "Thumbnail Cache";
        public override string Description => "Windows Explorer thumbnail database files (thumbcache*.db). Regenerate automatically; actively locked files are safely skipped.";
        public override RiskLevel RiskLevel => RiskLevel.Low;
        public override CleaningProfileType[] SupportedProfiles => new[] { CleaningProfileType.Safe, CleaningProfileType.Deep, CleaningProfileType.Custom };

        public override async Task<ScanResult> ScanAsync(CancellationToken ct)
        {
            var scan = await ScanDirectorySafeAsync(_explorerPath, ct, "thumbcache*", recursive: false).ConfigureAwait(false);
            string note = scan.FileCount > 0 ? "Active Explorer caches may be locked and skipped safely" : string.Empty;
            return BuildScanResult(scan.TotalBytes, scan.FileCount, note);
        }

        public override async Task<CleaningResult> CleanAsync(CancellationToken ct)
        {
            var result = await EmptyDirectoryAsync(_explorerPath, Id, Name, ct, searchPattern: "thumbcache*", recursive: false)
                .ConfigureAwait(false);

            if (result.FilesSkipped > 0 && result.Success)
            {
                result.StatusMessage = $"{result.StatusMessage} (Locked files are held by Windows Explorer.)";
            }

            return result;
        }
    }

    // ═══════════════════════════════════════════════════════════════════════════
    // OP 09 — Log Files Cleaner (Medium, Admin) — Approved disposable logs > 7 days ONLY
    // ═══════════════════════════════════════════════════════════════════════════
    public class SystemLogCleaningRule : BaseCleaningRule
    {
        private readonly IReadOnlyList<string> _logDirectories;
        private readonly TimeSpan _minAge;
        private readonly Func<DateTime> _clock;

        public SystemLogCleaningRule(
            SafePathValidator v,
            IReadOnlyList<string>? logDirectoriesOverride = null,
            TimeSpan? minAgeOverride = null,
            Func<DateTime>? clockOverride = null) : base(v)
        {
            if (logDirectoriesOverride != null)
            {
                _logDirectories = logDirectoriesOverride;
            }
            else
            {
                string winDir = GetWindowsDirectory();

                // Strictly approved dedicated disposable diagnostic/setup log locations
                // (never overlaps %TEMP%, %WINDIR%\Temp, or WER already covered by Ops 01/02/06,
                //  and NEVER touches System32\LogFiles or System32\winevt\Logs!).
                _logDirectories = new[]
                {
                    Path.Combine(winDir, "Logs"),
                    Path.Combine(winDir, "Panther", "UnattendGC"),
                    Path.Combine(winDir, "Panther", "Rollback"),
                    Path.Combine(winDir, "debug")
                };
            }

            _minAge = minAgeOverride ?? TimeSpan.FromDays(7);
            _clock = clockOverride ?? (() => DateTime.Now);
        }

        public override string Id => "system-logs";
        public override string Name => "Disposable Log Files";
        public override string Description => "Approved disposable .log files older than 7 days (Windows\\Logs, setup/temp logs). Active Windows Event Logs (.evtx) and System32 logs are never touched.";
        public override RiskLevel RiskLevel => RiskLevel.Medium;
        public override bool RequiresAdministrator => true;
        public override CleaningProfileType[] SupportedProfiles => new[] { CleaningProfileType.Deep, CleaningProfileType.Custom };

        private bool IsEligibleDisposableLog(FileInfo info)
        {
            if (!info.Extension.Equals(".log", StringComparison.OrdinalIgnoreCase))
                return false;

            return (_clock() - info.LastWriteTime) > _minAge;
        }

        public override async Task<ScanResult> ScanAsync(CancellationToken ct)
        {
            long totalSize = 0;
            int totalFiles = 0;

            foreach (var dir in _logDirectories)
            {
                ct.ThrowIfCancellationRequested();
                if (!FileSystemHelper.DirectoryExistsFast(dir) || !Validator.IsSafeToDelete(dir))
                    continue;

                var scan = await ScanDirectorySafeAsync(dir, ct, "*.log", recursive: true, IsEligibleDisposableLog)
                    .ConfigureAwait(false);
                totalSize += scan.TotalBytes;
                totalFiles += scan.FileCount;
            }

            return BuildScanResult(totalSize, totalFiles, $"Only .log files older than {_minAge.TotalDays:F0} days");
        }

        public override Task<CleaningResult> CleanAsync(CancellationToken ct)
            => EmptyDirectoriesAsync(_logDirectories, Id, Name, ct, searchPattern: "*.log", recursive: true, IsEligibleDisposableLog);
    }

    // ═══════════════════════════════════════════════════════════════════════════
    // OP 10 — Internet / Edge Cache Cleaner (Low)
    // ═══════════════════════════════════════════════════════════════════════════
    public class InternetCacheCleaningRule : BaseCleaningRule
    {
        private readonly IReadOnlyList<string> _cachePaths;

        public InternetCacheCleaningRule(SafePathValidator v, IReadOnlyList<string>? cachePathsOverride = null) : base(v)
        {
            if (cachePathsOverride != null)
            {
                _cachePaths = cachePathsOverride;
            }
            else
            {
                string local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
                // Strictly INetCache only — never delete WebCache database root or Cookies/History
                _cachePaths = new[]
                {
                    Path.Combine(local, @"Microsoft\Windows\INetCache")
                };
            }
        }

        public override string Id => "internet-cache";
        public override string Name => "Internet / Windows Web Cache";
        public override string Description => "Windows INetCache temporary internet files. Preserves cookies, history, and Windows WebCache metadata database.";
        public override RiskLevel RiskLevel => RiskLevel.Low;
        public override CleaningProfileType[] SupportedProfiles => new[] { CleaningProfileType.Safe, CleaningProfileType.Deep, CleaningProfileType.Custom };

        public override async Task<ScanResult> ScanAsync(CancellationToken ct)
        {
            long totalSize = 0;
            int totalFiles = 0;
            foreach (var path in _cachePaths)
            {
                ct.ThrowIfCancellationRequested();
                var scan = await ScanDirectorySafeAsync(path, ct).ConfigureAwait(false);
                totalSize += scan.TotalBytes;
                totalFiles += scan.FileCount;
            }
            return BuildScanResult(totalSize, totalFiles);
        }

        public override Task<CleaningResult> CleanAsync(CancellationToken ct)
            => EmptyDirectoriesAsync(_cachePaths, Id, Name, ct);
    }

    // ═══════════════════════════════════════════════════════════════════════════
    // OP 11 — Browser Cache Cleaner (Low) — Chrome, Edge, Firefox, Brave, Opera, Opera GX
    // ═══════════════════════════════════════════════════════════════════════════
    public class BrowserCacheCleaningRule : BaseCleaningRule
    {
        private readonly BrowserDetectionService _detectionService;
        private readonly IReadOnlyCollection<string>? _browserNameFilter;

        public BrowserCacheCleaningRule(
            SafePathValidator v,
            BrowserDetectionService? detectionService = null,
            IReadOnlyCollection<string>? browserNameFilter = null) : base(v)
        {
            _detectionService = detectionService ?? new BrowserDetectionService();
            _browserNameFilter = browserNameFilter;
        }

        public override string Id => "browser-cache";
        public override string Name => "Browser Cache";
        public override string Description => "Approved cache folders only for Chrome, Edge, Firefox, Brave, Opera, and Opera GX across all profiles. Never deletes passwords, cookies, history, bookmarks, or extensions.";
        public override RiskLevel RiskLevel => RiskLevel.Low;
        public override CleaningProfileType[] SupportedProfiles => new[] { CleaningProfileType.Safe, CleaningProfileType.Deep, CleaningProfileType.Custom };

        private List<BrowserInfo> GetTargetBrowsers()
        {
            var browsers = _detectionService.DetectBrowsers();
            if (_browserNameFilter != null && _browserNameFilter.Count > 0)
            {
                browsers = browsers
                    .Where(b => _browserNameFilter.Contains(b.Name, StringComparer.OrdinalIgnoreCase))
                    .ToList();
            }
            return browsers;
        }

        public override async Task<ScanResult> ScanAsync(CancellationToken ct)
        {
            var browsers = GetTargetBrowsers();
            long totalSize = 0;
            int totalFiles = 0;
            var runningNames = new List<string>();

            foreach (var browser in browsers)
            {
                ct.ThrowIfCancellationRequested();
                if (browser.IsRunning)
                    runningNames.Add(browser.Name);

                foreach (var cachePath in browser.CachePaths)
                {
                    ct.ThrowIfCancellationRequested();
                    var scan = await ScanDirectorySafeAsync(cachePath, ct).ConfigureAwait(false);
                    totalSize += scan.TotalBytes;
                    totalFiles += scan.FileCount;
                }
            }

            string note = runningNames.Count > 0
                ? $"Running: {string.Join(", ", runningNames)} — close browser(s) to clean locked cache files"
                : browsers.Count > 0
                    ? $"Detected: {string.Join(", ", browsers.Select(b => b.Name))}"
                    : "No supported browsers detected";

            return BuildScanResult(totalSize, totalFiles, note, browserIsRunning: runningNames.Count > 0);
        }

        public override async Task<CleaningResult> CleanAsync(CancellationToken ct)
        {
            var browsers = GetTargetBrowsers();
            var runningNames = browsers.Where(b => b.IsRunning).Select(b => b.Name).ToList();
            var allCachePaths = browsers.SelectMany(b => b.CachePaths).Distinct(StringComparer.OrdinalIgnoreCase).ToList();

            if (allCachePaths.Count == 0)
            {
                return new CleaningResult
                {
                    CategoryId = Id,
                    CategoryName = Name,
                    Success = true,
                    PostVerified = true,
                    StatusMessage = browsers.Count == 0
                        ? "No supported browsers detected."
                        : "No browser cache directories found (already clean)."
                };
            }

            var result = await EmptyDirectoriesAsync(allCachePaths, Id, Name, ct).ConfigureAwait(false);
            if (runningNames.Count > 0)
            {
                string warn = $"Running browser(s) detected ({string.Join(", ", runningNames)}); locked files were safely skipped.";
                result.StatusMessage = $"{result.StatusMessage} {warn}";
            }

            return result;
        }
    }

    // ═══════════════════════════════════════════════════════════════════════════
    // OP 12 — DNS Cache Flush (Low)
    // ═══════════════════════════════════════════════════════════════════════════
    public class DnsCacheCleaningRule : BaseCleaningRule
    {
        private readonly IProcessRunner _processRunner;
        private readonly TimeSpan _timeout;

        public DnsCacheCleaningRule(
            SafePathValidator v,
            IProcessRunner? processRunner = null,
            TimeSpan? timeout = null) : base(v)
        {
            _processRunner = processRunner ?? new ProcessRunner();
            _timeout = timeout ?? TimeSpan.FromSeconds(10);
        }

        public override string Id => "dns-cache";
        public override string Name => "DNS Cache Flush";
        public override string Description => "Flushes the Windows DNS resolver cache via ipconfig /flushdns and verifies command exit status. No files are deleted.";
        public override RiskLevel RiskLevel => RiskLevel.Low;
        public override bool RequiresAdministrator => true;
        public override CleaningProfileType[] SupportedProfiles => new[] { CleaningProfileType.Safe, CleaningProfileType.Deep, CleaningProfileType.Custom };

        public override Task<ScanResult> ScanAsync(CancellationToken ct)
        {
            ct.ThrowIfCancellationRequested();
            return Task.FromResult(BuildScanResult(0, 1, "DNS resolver cache ready to flush"));
        }

        public override async Task<CleaningResult> CleanAsync(CancellationToken ct)
        {
            var sw = Stopwatch.StartNew();
            var procResult = await _processRunner.RunAsync("ipconfig", "/flushdns", _timeout, ct).ConfigureAwait(false);
            sw.Stop();

            if (procResult.Succeeded)
            {
                string outputLine = procResult.StandardOutput
                    .Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries)
                    .LastOrDefault()?.Trim() ?? "DNS resolver cache flushed successfully.";

                return new CleaningResult
                {
                    CategoryId = Id,
                    CategoryName = Name,
                    Success = true,
                    PostVerified = true,
                    StatusMessage = outputLine,
                    BytesRecovered = 0,
                    FilesDeleted = 1,
                    Duration = sw.Elapsed
                };
            }

            string err = procResult.ErrorMessage ?? $"ipconfig /flushdns failed with exit code {procResult.ExitCode}.";
            return new CleaningResult
            {
                CategoryId = Id,
                CategoryName = Name,
                Success = false,
                PostVerified = true,
                StatusMessage = $"DNS flush failed: {err}",
                BytesRecovered = 0,
                FilesDeleted = 0,
                Errors = new List<string> { err },
                Duration = sw.Elapsed
            };
        }
    }

    // Operations 13, 14, and 18 live in SystemMaintenanceRules.cs (same namespace).
}
