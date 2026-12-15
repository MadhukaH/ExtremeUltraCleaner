using ExtremeUltraDeepCleaner.Helpers;
using ExtremeUltraDeepCleaner.Models;
using ExtremeUltraDeepCleaner.Services;
using System.Diagnostics;
using System.IO;

namespace ExtremeUltraDeepCleaner.CleaningRules
{
    // ═══════════════════════════════════════════════════════════════════════════
    // OP 13 — Windows.old Supported Cleanup Workflow (NEVER Manual Directory.Delete)
    // ═══════════════════════════════════════════════════════════════════════════
    public class WindowsOldCleaningRule : BaseCleaningRule
    {
        private readonly string _windowsOldPath;
        private readonly IProcessRunner _processRunner;
        private readonly ISystemInfoProvider _systemInfo;

        public WindowsOldCleaningRule(
            SafePathValidator v,
            string? windowsOldPathOverride = null,
            IProcessRunner? processRunner = null,
            ISystemInfoProvider? systemInfo = null) : base(v)
        {
            _systemInfo = systemInfo ?? new WindowsSystemInfoProvider();
            _processRunner = processRunner ?? new ProcessRunner();
            _windowsOldPath = string.IsNullOrWhiteSpace(windowsOldPathOverride)
                ? Path.Combine(_systemInfo.GetSystemDriveRoot(), "Windows.old")
                : windowsOldPathOverride;
        }

        public override string Id => "windows-old";
        public override string Name => "Windows.old (Previous Windows)";
        public override string Description => "Detects previous Windows installation files and runs the supported Windows Disk Cleanup workflow (cleanmgr.exe). Never manually deletes Windows.old; removing it disables Windows version rollback.";
        public override RiskLevel RiskLevel => RiskLevel.Medium;
        public override bool RequiresAdministrator => true;
        public override CleaningProfileType[] SupportedProfiles => new[] { CleaningProfileType.Deep, CleaningProfileType.Custom };

        public override async Task<ScanResult> ScanAsync(CancellationToken ct)
        {
            if (!FileSystemHelper.DirectoryExistsFast(_windowsOldPath))
                return BuildScanResult(0, 0, "Not present on this PC");

            // Read-only scan (never mutates files)
            var scan = await FileSystemHelper
                .ScanDirectoryAsync(_windowsOldPath, validator: null, "*", recursive: true, null, ct)
                .ConfigureAwait(false);

            return BuildScanResult(
                scan.TotalBytes,
                scan.FileCount,
                "Uses Windows Disk Cleanup (requires Administrator & Windows confirmation)");
        }

        public override async Task<CleaningResult> CleanAsync(CancellationToken ct)
        {
            var sw = Stopwatch.StartNew();

            if (!FileSystemHelper.DirectoryExistsFast(_windowsOldPath))
            {
                sw.Stop();
                return new CleaningResult
                {
                    CategoryId = Id,
                    CategoryName = Name,
                    Success = true,
                    PostVerified = true,
                    StatusMessage = "Windows.old not found (no previous Windows installation to remove).",
                    Duration = sw.Elapsed
                };
            }

            // Capture size before invoking supported Windows Disk Cleanup (NEVER manual Directory.Delete!)
            var before = await FileSystemHelper
                .ScanDirectoryAsync(_windowsOldPath, validator: null, "*", recursive: true, null, ct)
                .ConfigureAwait(false);

            string driveLetter = _systemInfo.GetSystemDriveRoot().TrimEnd('\\');
            var proc = await _processRunner
                .RunAsync("cleanmgr.exe", $"/d {driveLetter}", TimeSpan.FromMinutes(15), ct)
                .ConfigureAwait(false);

            if (!proc.Succeeded)
            {
                sw.Stop();
                string err = proc.ErrorMessage ?? $"Windows Disk Cleanup exited with code {proc.ExitCode}.";
                return new CleaningResult
                {
                    CategoryId = Id,
                    CategoryName = Name,
                    Success = false,
                    PostVerified = true,
                    StatusMessage = $"Windows.old supported cleanup failed: {err}",
                    Errors = new List<string> { err },
                    Duration = sw.Elapsed
                };
            }

            // Post-operation verification: re-scan Windows.old to verify actual space recovered
            bool stillExists = FileSystemHelper.DirectoryExistsFast(_windowsOldPath);
            var after = stillExists
                ? await FileSystemHelper.ScanDirectoryAsync(_windowsOldPath, validator: null, "*", recursive: true, null, ct).ConfigureAwait(false)
                : new DirectoryScanResult(0, 0, 0, new List<string>());

            sw.Stop();
            long recovered = Math.Max(0, before.TotalBytes - after.TotalBytes);
            int removedFiles = Math.Max(0, before.FileCount - after.FileCount);

            string status = !stillExists
                ? $"Windows.old removed via Windows Disk Cleanup ({ByteFormatter.Format(recovered)} recovered)."
                : recovered > 0
                    ? $"Windows Disk Cleanup freed {ByteFormatter.Format(recovered)} from Windows.old; {ByteFormatter.Format(after.TotalBytes)} remains (confirm 'Clean up system files' → 'Previous Windows installation(s)' or Storage Sense)."
                    : $"Windows Disk Cleanup finished, but Windows.old ({ByteFormatter.Format(after.TotalBytes)}) still exists. To remove it safely, select 'Clean up system files' → 'Previous Windows installation(s)' inside Disk Cleanup or use Windows Settings → Storage → Temporary files.";

            return new CleaningResult
            {
                CategoryId = Id,
                CategoryName = Name,
                Success = true,
                PostVerified = true,
                StatusMessage = status,
                BytesRecovered = recovered,
                FilesDeleted = removedFiles,
                FilesSkipped = stillExists ? after.FileCount : 0,
                Duration = sw.Elapsed
            };
        }
    }

    // ═══════════════════════════════════════════════════════════════════════════
    // OP 14 — Windows Installer Cache Safe Read-Only Inspector (NEVER DELETES)
    // ═══════════════════════════════════════════════════════════════════════════
    public class WindowsInstallerCacheRule : BaseCleaningRule
    {
        private readonly SystemMaintenanceService _maintenance;
        private readonly string? _installerPathOverride;

        public WindowsInstallerCacheRule(
            SafePathValidator v,
            SystemMaintenanceService? maintenance = null,
            string? installerPathOverride = null) : base(v)
        {
            _maintenance = maintenance ?? new SystemMaintenanceService();
            _installerPathOverride = installerPathOverride;
        }

        public override string Id => "windows-installer-inspect";
        public override string Name => "Windows Installer Cache (Safe Read-Only Inspection)";
        public override string Description => "Safely inspects C:\\Windows\\Installer & $PatchCache$ size without deleting any files. Preserves MSI repair and uninstall capability.";
        public override RiskLevel RiskLevel => RiskLevel.Low;
        public override bool RequiresAdministrator => false;
        public override CleaningProfileType[] SupportedProfiles => new[] { CleaningProfileType.Custom };

        public override async Task<ScanResult> ScanAsync(CancellationToken ct)
        {
            var info = await _maintenance.InspectInstallerCacheAsync(_installerPathOverride, ct).ConfigureAwait(false);
            var result = BuildScanResult(info.TotalBytes, info.TotalFiles,
                "Read-only inspection ONLY — files are protected and never deleted");
            // Never auto-select in Safe/Deep clean; user explicitly inspects if desired
            result.IsSelected = false;
            return result;
        }

        public override async Task<CleaningResult> CleanAsync(CancellationToken ct)
        {
            var sw = Stopwatch.StartNew();
            // STRICT SAFETY: Never deletes any file in C:\Windows\Installer or $PatchCache$!
            var info = await _maintenance.InspectInstallerCacheAsync(_installerPathOverride, ct).ConfigureAwait(false);
            sw.Stop();

            return new CleaningResult
            {
                CategoryId = Id,
                CategoryName = Name,
                Success = true,
                PostVerified = true,
                BytesRecovered = 0,
                FilesDeleted = 0,
                FilesSkipped = info.TotalFiles,
                StatusMessage = $"Read-only inspection complete (0 files deleted to protect app repairs/uninstalls): {info.SummaryText}",
                Duration = sw.Elapsed
            };
        }
    }

    // ═══════════════════════════════════════════════════════════════════════════
    // OP 18 — Windows Disk Cleanup Integration (Verified Exit Code & Completion)
    // ═══════════════════════════════════════════════════════════════════════════
    public class DiskCleanupRule : BaseCleaningRule
    {
        private readonly SystemMaintenanceService _maintenance;
        private readonly DiskCleanupMode _mode;

        public DiskCleanupRule(
            SafePathValidator v,
            SystemMaintenanceService? maintenance = null,
            DiskCleanupMode mode = DiskCleanupMode.Interactive) : base(v)
        {
            _maintenance = maintenance ?? new SystemMaintenanceService();
            _mode = mode;
        }

        public override string Id => "disk-cleanup";
        public override string Name => "Windows Disk Cleanup (cleanmgr.exe)";
        public override string Description => "Runs the official Windows Disk Cleanup utility, waits for actual completion, checks exit codes, and verifies freed space.";
        public override RiskLevel RiskLevel => RiskLevel.Medium;
        public override bool RequiresAdministrator => true;
        public override CleaningProfileType[] SupportedProfiles => new[] { CleaningProfileType.Custom };

        public override Task<ScanResult> ScanAsync(CancellationToken ct)
        {
            ct.ThrowIfCancellationRequested();
            var res = BuildScanResult(0, 1, "Runs official Windows Disk Cleanup (cleanmgr.exe) and verifies completion");
            res.IsSelected = false;
            return Task.FromResult(res);
        }

        public override async Task<CleaningResult> CleanAsync(CancellationToken ct)
        {
            var sw = Stopwatch.StartNew();
            var op = await _maintenance.RunDiskCleanupAsync(_mode, 1, ct).ConfigureAwait(false);
            sw.Stop();

            return new CleaningResult
            {
                CategoryId = Id,
                CategoryName = Name,
                Success = op.Success,
                PostVerified = op.PostVerified,
                StatusMessage = op.StatusMessage,
                BytesRecovered = op.BytesRecovered,
                FilesDeleted = op.Success ? 1 : 0,
                Errors = op.ErrorList,
                Duration = sw.Elapsed
            };
        }
    }
}
