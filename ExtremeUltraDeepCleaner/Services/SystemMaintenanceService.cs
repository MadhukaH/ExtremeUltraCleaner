using ExtremeUltraDeepCleaner.Helpers;
using ExtremeUltraDeepCleaner.Models;
using System.Diagnostics;
using System.IO;
using System.Text.RegularExpressions;

namespace ExtremeUltraDeepCleaner.Services
{
    public enum DiskCleanupMode
    {
        Interactive,
        ConfigurePreset,
        RunPreset
    }

    public sealed record InstallerCacheInspectionResult(
        bool DirectoryExists,
        string TargetPath,
        long TotalBytes,
        int TotalFiles,
        int MsiCount,
        int MspCount,
        long PatchCacheBytes,
        int PatchCacheFiles,
        string SummaryText,
        string GuidanceText);

    public sealed record ShadowCopyEntry(string ShadowId, string CreationTime, string Volume);

    public sealed record ShadowCopyStatusInfo(
        bool QuerySucceeded,
        bool RequiresElevation,
        int ShadowCopyCount,
        IReadOnlyList<ShadowCopyEntry> Entries,
        string SummaryText,
        string? ErrorMessage);

    public sealed record SystemOperationResult(
        bool Success,
        string StatusMessage,
        long BytesRecovered = 0,
        bool PostVerified = false,
        List<string>? Errors = null)
    {
        public List<string> ErrorList => Errors ?? new List<string>();
    }

    /// <summary>
    /// Safe, verified Windows system maintenance operations for Operations 13–18:
    /// - OP 13: Windows.old supported cleanup workflow (never manual Directory.Delete)
    /// - OP 14: Windows Installer Cache read-only inspection & maintenance guidance (never deletes)
    /// - OP 15: Shadow Copies inspection & confirmation-gated management (protected by default)
    /// - OP 16: Hibernation configuration detection & reversible user-initiated toggle
    /// - OP 17: Pagefile configuration detection & Virtual Memory UI launcher (zero WMIC, preserves pagefile)
    /// - OP 18: Windows Disk Cleanup (cleanmgr.exe) with completion waiting & exit-code verification
    /// </summary>
    public class SystemMaintenanceService
    {
        private readonly IProcessRunner _processRunner;
        private readonly ISystemInfoProvider _systemInfo;

        public SystemMaintenanceService(
            IProcessRunner? processRunner = null,
            ISystemInfoProvider? systemInfo = null)
        {
            _processRunner = processRunner ?? new ProcessRunner();
            _systemInfo = systemInfo ?? new WindowsSystemInfoProvider();
        }

        // ═══════════════════════════════════════════════════════════════════════
        // OP 14 — Windows Installer Cache Safe Read-Only Inspection (NEVER DELETES)
        // ═══════════════════════════════════════════════════════════════════════
        public Task<InstallerCacheInspectionResult> InspectInstallerCacheAsync(
            string? installerPathOverride = null,
            CancellationToken ct = default)
        {
            return Task.Run(() =>
            {
                string winDir = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
                string installerPath = string.IsNullOrWhiteSpace(installerPathOverride)
                    ? Path.Combine(string.IsNullOrWhiteSpace(winDir) ? @"C:\Windows" : winDir, "Installer")
                    : installerPathOverride;

                if (!FileSystemHelper.DirectoryExistsFast(installerPath))
                {
                    return new InstallerCacheInspectionResult(
                        DirectoryExists: false,
                        TargetPath: installerPath,
                        TotalBytes: 0,
                        TotalFiles: 0,
                        MsiCount: 0,
                        MspCount: 0,
                        PatchCacheBytes: 0,
                        PatchCacheFiles: 0,
                        SummaryText: $"Windows Installer directory not found at {installerPath}.",
                        GuidanceText: "No action needed.");
                }

                // Read-only scan (validator: null because SafePathValidator blocks deletion of C:\Windows\Installer)
                var fullScan = FileSystemHelper.ScanDirectory(installerPath, validator: null, "*", recursive: true, null, ct);
                int msiCount = 0;
                int mspCount = 0;

                foreach (var file in FileSystemHelper.EnumerateFilesSafe(installerPath, "*", SearchOption.TopDirectoryOnly, validator: null, ct))
                {
                    ct.ThrowIfCancellationRequested();
                    string ext = Path.GetExtension(file);
                    if (ext.Equals(".msi", StringComparison.OrdinalIgnoreCase)) msiCount++;
                    else if (ext.Equals(".msp", StringComparison.OrdinalIgnoreCase)) mspCount++;
                }

                string patchCachePath = Path.Combine(installerPath, "$PatchCache$");
                var patchScan = FileSystemHelper.DirectoryExistsFast(patchCachePath)
                    ? FileSystemHelper.ScanDirectory(patchCachePath, validator: null, "*", recursive: true, null, ct)
                    : new DirectoryScanResult(0, 0, 0, new List<string>());

                string summary =
                    $"{ByteFormatter.Format(fullScan.TotalBytes)} across {fullScan.FileCount:N0} files " +
                    $"({msiCount:N0} .msi, {mspCount:N0} .msp; $PatchCache$: {ByteFormatter.Format(patchScan.TotalBytes)}).";

                string guidance =
                    "Protected by design: C:\\Windows\\Installer and $PatchCache$ are NEVER deleted because removing " +
                    "cached MSI/MSP packages breaks application repairs, updates, and uninstallers. " +
                    "Safe alternative: uninstall unused applications in Windows Settings → Apps or analyze WinSxS via DISM.";

                return new InstallerCacheInspectionResult(
                    DirectoryExists: true,
                    TargetPath: installerPath,
                    TotalBytes: fullScan.TotalBytes,
                    TotalFiles: fullScan.FileCount,
                    MsiCount: msiCount,
                    MspCount: mspCount,
                    PatchCacheBytes: patchScan.TotalBytes,
                    PatchCacheFiles: patchScan.FileCount,
                    SummaryText: summary,
                    GuidanceText: guidance);
            }, ct);
        }

        // ═══════════════════════════════════════════════════════════════════════
        // OP 15 — Shadow Copies Management (Protected by default; explicit advanced tool)
        // ═══════════════════════════════════════════════════════════════════════
        public async Task<ShadowCopyStatusInfo> InspectShadowCopiesAsync(CancellationToken ct = default)
        {
            var res = await _processRunner.RunAsync("vssadmin", "list shadows", TimeSpan.FromSeconds(20), ct)
                .ConfigureAwait(false);
            return ParseVssAdminShadowsOutput(res.StandardOutput, res.StandardError, res.ExitCode, res.Started, res.ErrorMessage);
        }

        public static ShadowCopyStatusInfo ParseVssAdminShadowsOutput(
            string stdout,
            string stderr,
            int exitCode,
            bool started = true,
            string? fallbackError = null)
        {
            if (!started)
            {
                string err = fallbackError ?? "Unable to execute vssadmin.";
                return new ShadowCopyStatusInfo(false, false, 0, Array.Empty<ShadowCopyEntry>(), err, err);
            }

            string combined = $"{stdout}\n{stderr}";
            bool needsAdmin = combined.Contains("You don't have the correct permissions", StringComparison.OrdinalIgnoreCase) ||
                              combined.Contains("Access is denied", StringComparison.OrdinalIgnoreCase) ||
                              combined.Contains("requires elevation", StringComparison.OrdinalIgnoreCase);

            if (needsAdmin)
            {
                const string msg = "Administrator privileges are required to query Windows Shadow Copies (Restore Points).";
                return new ShadowCopyStatusInfo(false, true, 0, Array.Empty<ShadowCopyEntry>(), msg, msg);
            }

            if (combined.Contains("No items found that satisfy the query", StringComparison.OrdinalIgnoreCase))
            {
                return new ShadowCopyStatusInfo(true, false, 0, Array.Empty<ShadowCopyEntry>(),
                    "No Volume Shadow Copies / Restore Points currently exist.", null);
            }

            var entries = new List<ShadowCopyEntry>();
            var blocks = Regex.Split(stdout ?? string.Empty, @"Contents of shadow copy set ID:", RegexOptions.IgnoreCase);
            foreach (var block in blocks.Skip(1))
            {
                var idMatch = Regex.Match(block, @"Shadow Copy ID:\s*(\{[^}]+\})", RegexOptions.IgnoreCase);
                var timeMatch = Regex.Match(block, @"Contained\s+\d+\s+shadow copies at creation time:\s*(.+)", RegexOptions.IgnoreCase);
                var volMatch = Regex.Match(block, @"Original Volume:\s*\(([^)]+)\)", RegexOptions.IgnoreCase);

                if (idMatch.Success)
                {
                    entries.Add(new ShadowCopyEntry(
                        ShadowId: idMatch.Groups[1].Value.Trim(),
                        CreationTime: timeMatch.Success ? timeMatch.Groups[1].Value.Trim() : "Unknown",
                        Volume: volMatch.Success ? volMatch.Groups[1].Value.Trim() : "System"));
                }
            }

            if (exitCode != 0 && entries.Count == 0)
            {
                string err = !string.IsNullOrWhiteSpace(fallbackError)
                    ? fallbackError
                    : $"vssadmin list shadows exited with code {exitCode}.";
                return new ShadowCopyStatusInfo(false, false, 0, entries, err, err);
            }

            string summary = entries.Count == 0
                ? "No Volume Shadow Copies / Restore Points currently exist."
                : $"{entries.Count} Shadow Copy / Restore Point(s) detected (protected during normal cleaning).";

            return new ShadowCopyStatusInfo(true, false, entries.Count, entries, summary, null);
        }

        public ShellLaunchResult OpenSystemProtectionUi() =>
            _processRunner.LaunchShell("SystemPropertiesProtection.exe");

        public async Task<SystemOperationResult> DeleteOldestShadowCopyAsync(
            bool userExplicitlyConfirmed,
            CancellationToken ct = default)
        {
            if (!userExplicitlyConfirmed)
            {
                return new SystemOperationResult(
                    false,
                    "Operation aborted: explicit user confirmation is required before deleting a Shadow Copy / Restore Point.",
                    Errors: new List<string> { "Confirmation required." });
            }

            string drive = _systemInfo.GetSystemDriveRoot().TrimEnd('\\');
            long freeBefore = _systemInfo.GetDriveFreeSpace(_systemInfo.GetSystemDriveRoot());

            var res = await _processRunner
                .RunAsync("vssadmin", $"delete shadows /for={drive} /oldest /quiet", TimeSpan.FromSeconds(60), ct)
                .ConfigureAwait(false);

            if (!res.Succeeded)
            {
                string err = res.ErrorMessage ?? $"vssadmin failed with exit code {res.ExitCode}.";
                return new SystemOperationResult(false, $"Failed to delete oldest shadow copy: {err}",
                    PostVerified: true, Errors: new List<string> { err });
            }

            long freeAfter = _systemInfo.GetDriveFreeSpace(_systemInfo.GetSystemDriveRoot());
            long freed = Math.Max(0, freeAfter - freeBefore);
            var afterStatus = await InspectShadowCopiesAsync(ct).ConfigureAwait(false);

            return new SystemOperationResult(
                true,
                $"Oldest shadow copy removed on {drive}. Remaining restore points: {afterStatus.ShadowCopyCount}.",
                BytesRecovered: freed,
                PostVerified: true);
        }

        // ═══════════════════════════════════════════════════════════════════════
        // OP 16 — Hibernation Management (Detect + Reversible User-Initiated Toggle)
        // ═══════════════════════════════════════════════════════════════════════
        public HibernationStatusInfo GetHibernationStatus() => _systemInfo.GetHibernationStatus();

        public async Task<SystemOperationResult> SetHibernationEnabledAsync(
            bool enable,
            bool userConfirmed,
            CancellationToken ct = default)
        {
            if (!enable && !userConfirmed)
            {
                return new SystemOperationResult(
                    false,
                    "Operation aborted: explicit user confirmation is required to disable Windows Hibernation.",
                    Errors: new List<string> { "Confirmation required." });
            }

            var before = _systemInfo.GetHibernationStatus();
            string args = enable ? "/h on" : "/h off";

            var proc = await _processRunner.RunAsync("powercfg", args, TimeSpan.FromSeconds(15), ct)
                .ConfigureAwait(false);

            if (!proc.Succeeded)
            {
                string err = proc.ErrorMessage ?? $"powercfg {args} failed with exit code {proc.ExitCode}.";
                return new SystemOperationResult(
                    false,
                    $"Could not {(enable ? "enable" : "disable")} hibernation: {err}",
                    PostVerified: true,
                    Errors: new List<string> { err });
            }

            var after = _systemInfo.GetHibernationStatus();
            long freed = !enable ? Math.Max(0, before.HiberfileSizeBytes - after.HiberfileSizeBytes) : 0L;

            string msg = enable
                ? $"Hibernation enabled. Current status: {after.SummaryText}."
                : freed > 0
                    ? $"Hibernation disabled ({ByteFormatter.Format(freed)} freed from hiberfil.sys). Can be re-enabled anytime."
                    : $"Hibernation disabled. Current status: {after.SummaryText}. Can be re-enabled anytime.";

            return new SystemOperationResult(true, msg, BytesRecovered: freed, PostVerified: true);
        }

        // ═══════════════════════════════════════════════════════════════════════
        // OP 17 — Pagefile Management (Detect & Display Only — ZERO WMIC, Preserves Pagefile)
        // ═══════════════════════════════════════════════════════════════════════
        public PagefileConfigInfo GetPagefileConfig() => _systemInfo.GetPagefileConfig();

        public ShellLaunchResult OpenVirtualMemorySettingsUi() =>
            _processRunner.LaunchShell("SystemPropertiesPerformance.exe");

        // ═══════════════════════════════════════════════════════════════════════
        // OP 18 — Windows Disk Cleanup Integration (Verified Exit Code & Completion)
        // ═══════════════════════════════════════════════════════════════════════
        public async Task<SystemOperationResult> RunDiskCleanupAsync(
            DiskCleanupMode mode = DiskCleanupMode.Interactive,
            int sageSlot = 1,
            CancellationToken ct = default)
        {
            string driveRoot = _systemInfo.GetSystemDriveRoot();
            string driveLetter = driveRoot.TrimEnd('\\');
            long freeBefore = _systemInfo.GetDriveFreeSpace(driveRoot);

            string args = mode switch
            {
                DiskCleanupMode.ConfigurePreset => $"/sageset:{sageSlot}",
                DiskCleanupMode.RunPreset       => $"/sagerun:{sageSlot}",
                _                               => $"/d {driveLetter}"
            };

            var proc = await _processRunner
                .RunAsync("cleanmgr.exe", args, TimeSpan.FromMinutes(15), ct)
                .ConfigureAwait(false);

            if (!proc.Succeeded)
            {
                string err = proc.ErrorMessage ?? $"cleanmgr.exe {args} exited with code {proc.ExitCode}.";
                return new SystemOperationResult(
                    false,
                    $"Windows Disk Cleanup did not complete cleanly: {err}",
                    PostVerified: true,
                    Errors: new List<string> { err });
            }

            long freeAfter = _systemInfo.GetDriveFreeSpace(driveRoot);
            long freed = Math.Max(0, freeAfter - freeBefore);

            string msg = mode == DiskCleanupMode.ConfigurePreset
                ? $"Windows Disk Cleanup preset #{sageSlot} configuration closed cleanly (exit code 0)."
                : freed > 0
                    ? $"Windows Disk Cleanup completed (exit code 0). Estimated drive space freed: {ByteFormatter.Format(freed)}."
                    : "Windows Disk Cleanup completed cleanly (exit code 0).";

            return new SystemOperationResult(true, msg, BytesRecovered: freed, PostVerified: true);
        }

        // ═══════════════════════════════════════════════════════════════════════
        // Supported Windows Storage Sense / System Repair Launchers
        // ═══════════════════════════════════════════════════════════════════════
        public ShellLaunchResult OpenStorageSense() =>
            _processRunner.LaunchShell("ms-settings:storagesense");

        public ShellLaunchResult LaunchSfc() =>
            _processRunner.LaunchShell("cmd.exe", "/k sfc /scannow", runAsAdmin: true);

        public ShellLaunchResult LaunchDismRestoreHealth() =>
            _processRunner.LaunchShell("cmd.exe", "/k DISM /Online /Cleanup-Image /RestoreHealth", runAsAdmin: true);

        public ShellLaunchResult LaunchDismAnalyzeComponentStore() =>
            _processRunner.LaunchShell("cmd.exe", "/k DISM /Online /Cleanup-Image /AnalyzeComponentStore", runAsAdmin: true);
    }
}
