using ExtremeUltraDeepCleaner.CleaningRules;
using ExtremeUltraDeepCleaner.Helpers;
using ExtremeUltraDeepCleaner.Models;
using ExtremeUltraDeepCleaner.Services;
using System.IO;

namespace ExtremeUltraDeepCleaner.Tests
{
    public class CleaningOperationsBatch04Tests
    {
        private sealed class FakeProcessRunner : IProcessRunner
        {
            private readonly Func<string, string, ProcessExecutionResult> _handler;
            public List<(string FileName, string Args)> RunCalls { get; } = new();
            public List<(string FileName, string Args, bool Admin)> ShellCalls { get; } = new();

            public FakeProcessRunner(Func<string, string, ProcessExecutionResult> handler)
            {
                _handler = handler;
            }

            public Task<ProcessExecutionResult> RunAsync(string fileName, string arguments, TimeSpan? timeout = null, CancellationToken ct = default)
            {
                ct.ThrowIfCancellationRequested();
                RunCalls.Add((fileName, arguments));
                return Task.FromResult(_handler(fileName, arguments));
            }

            public ShellLaunchResult LaunchShell(string fileName, string arguments = "", bool runAsAdmin = false)
            {
                ShellCalls.Add((fileName, arguments, runAsAdmin));
                return new ShellLaunchResult(true, null);
            }
        }

        private sealed class FakeSystemInfoProvider : ISystemInfoProvider
        {
            public long FreeSpaceBytes { get; set; } = 50_000_000_000L;
            public HibernationStatusInfo Hibernation { get; set; } = new(true, true, 8_000_000_000L, "Enabled — hiberfil.sys size: 7.45 GB");
            public PagefileConfigInfo Pagefile { get; set; } = new(
                true,
                new[] { new PagefileEntry(@"C:\pagefile.sys", true, 0, 0, 4_294_967_296L) },
                17_179_869_184L,
                8_589_934_592L,
                21_474_836_480L,
                10_737_418_240L,
                "System-managed: C:\\pagefile.sys (4.00 GB)");

            public string GetOsDisplayName() => "Windows 11 x64 (Build 26300)";
            public string GetSystemDriveRoot() => @"C:\";
            public long GetDriveFreeSpace(string driveRoot) => FreeSpaceBytes;
            public HibernationStatusInfo GetHibernationStatus() => Hibernation;
            public PagefileConfigInfo GetPagefileConfig() => Pagefile;
        }

        // OP 13 — Windows.old (Supported workflow — NEVER manual Directory.Delete)
        [Fact]
        public async Task Op13_WindowsOld_NeverDeletesManually_UsesCleanmgrAndPostVerifies()
        {
            using var fakeOld = new TempTestDirectory("op13_windows_old");
            string sysFile = fakeOld.CreateFile(@"Windows\System32\kernel32.dll", 4096);
            string userFile = fakeOld.CreateFile(@"Users\OldUser\doc.txt", 2048);

            var sysInfo = new FakeSystemInfoProvider();
            var runner = new FakeProcessRunner((exe, args) =>
            {
                Assert.Equal("cleanmgr.exe", exe, ignoreCase: true);
                Assert.Contains("/d C:", args);
                return new ProcessExecutionResult(true, 0, "", "", false, false, null);
            });

            var rule = new WindowsOldCleaningRule(new SafePathValidator(new AppSettings()), fakeOld.RootPath, runner, sysInfo);

            var scan = await rule.ScanAsync(CancellationToken.None);
            Assert.Equal(2, scan.FileCount);
            Assert.Equal(6144, scan.EstimatedSize);

            var clean = await rule.CleanAsync(CancellationToken.None);
            Assert.True(clean.Success);
            Assert.True(clean.PostVerified);
            Assert.Single(runner.RunCalls);

            // CRITICAL: Manual Directory.Delete was NEVER called, so files remain until Windows cleanmgr deletes them
            Assert.True(File.Exists(sysFile));
            Assert.True(File.Exists(userFile));
            Assert.Equal(0, clean.BytesRecovered);
            Assert.Contains("Clean up system files", clean.StatusMessage);
        }

        [Fact]
        public async Task Op13_WindowsOld_ReportsFailureWhenCleanmgrFails()
        {
            using var fakeOld = new TempTestDirectory("op13_fail");
            fakeOld.CreateFile("test.bin", 1024);

            var runner = new FakeProcessRunner((_, _) =>
                new ProcessExecutionResult(true, 5, "", "Access denied", false, false, "Access denied"));
            var rule = new WindowsOldCleaningRule(new SafePathValidator(new AppSettings()), fakeOld.RootPath, runner, new FakeSystemInfoProvider());

            var clean = await rule.CleanAsync(CancellationToken.None);
            Assert.False(clean.Success);
            Assert.NotEmpty(clean.Errors);
        }

        // OP 14 — Windows Installer Cache (Safe Read-Only Inspection — NEVER DELETES!)
        [Fact]
        public async Task Op14_WindowsInstallerCache_InspectsAccuratelyAndNeverDeletesAnyFiles()
        {
            using var fakeInstaller = new TempTestDirectory("op14_installer");
            string msi1 = fakeInstaller.CreateFile("app1.msi", 5000);
            string msi2 = fakeInstaller.CreateFile("app2.msi", 3000);
            string msp1 = fakeInstaller.CreateFile("patch1.msp", 2000);
            string patchCache = fakeInstaller.CreateFile(@"$PatchCache$\Managed\123\base.dll", 4000);

            var svc = new SystemMaintenanceService();
            var inspection = await svc.InspectInstallerCacheAsync(fakeInstaller.RootPath);

            Assert.True(inspection.DirectoryExists);
            Assert.Equal(4, inspection.TotalFiles);
            Assert.Equal(14000, inspection.TotalBytes);
            Assert.Equal(2, inspection.MsiCount);
            Assert.Equal(1, inspection.MspCount);
            Assert.Equal(4000, inspection.PatchCacheBytes);

            var rule = new WindowsInstallerCacheRule(new SafePathValidator(new AppSettings()), svc, fakeInstaller.RootPath);
            var scan = await rule.ScanAsync(CancellationToken.None);
            Assert.False(scan.IsSelected); // Opt-in read-only inspection only
            Assert.Equal(14000, scan.EstimatedSize);

            var clean = await rule.CleanAsync(CancellationToken.None);
            Assert.True(clean.Success);
            Assert.True(clean.PostVerified);
            Assert.Equal(0, clean.FilesDeleted);
            Assert.Equal(0, clean.BytesRecovered);

            // CRITICAL: 100% of Installer cache files MUST STILL EXIST!
            Assert.True(File.Exists(msi1));
            Assert.True(File.Exists(msi2));
            Assert.True(File.Exists(msp1));
            Assert.True(File.Exists(patchCache));
        }

        // OP 15 — Shadow Copies Management
        [Fact]
        public void Op15_ShadowCopies_ParsesVssAdminOutputsAccurately()
        {
            const string sampleOutput = """
                vssadmin 1.1 - Volume Shadow Copy Service administrative command-line tool
                Contents of shadow copy set ID: {11111111-1111-1111-1111-111111111111}
                   Contained 1 shadow copies at creation time: 12/10/2026 9:00:00 AM
                      Shadow Copy ID: {aaaa1111-1111-1111-1111-111111111111}
                         Original Volume: (C:)\\?\Volume{abcd}\

                Contents of shadow copy set ID: {22222222-2222-2222-2222-222222222222}
                   Contained 1 shadow copies at creation time: 12/14/2026 6:30:00 PM
                      Shadow Copy ID: {bbbb2222-2222-2222-2222-222222222222}
                         Original Volume: (C:)\\?\Volume{abcd}\
                """;

            var parsed = SystemMaintenanceService.ParseVssAdminShadowsOutput(sampleOutput, "", 0);
            Assert.True(parsed.QuerySucceeded);
            Assert.Equal(2, parsed.ShadowCopyCount);
            Assert.Equal("C:", parsed.Entries[0].Volume);

            var none = SystemMaintenanceService.ParseVssAdminShadowsOutput("No items found that satisfy the query.", "", 0);
            Assert.True(none.QuerySucceeded);
            Assert.Equal(0, none.ShadowCopyCount);

            var denied = SystemMaintenanceService.ParseVssAdminShadowsOutput(
                "Error: You don't have the correct permissions to run this command.", "", 2);
            Assert.False(denied.QuerySucceeded);
            Assert.True(denied.RequiresElevation);
        }

        [Fact]
        public async Task Op15_ShadowCopies_RefusesDeletionWithoutExplicitConfirmation()
        {
            var runner = new FakeProcessRunner((_, _) => new ProcessExecutionResult(true, 0, "", "", false, false, null));
            var svc = new SystemMaintenanceService(runner, new FakeSystemInfoProvider());

            var refused = await svc.DeleteOldestShadowCopyAsync(userExplicitlyConfirmed: false);
            Assert.False(refused.Success);
            Assert.Empty(runner.RunCalls); // vssadmin MUST NOT be invoked!

            var confirmed = await svc.DeleteOldestShadowCopyAsync(userExplicitlyConfirmed: true);
            Assert.True(confirmed.Success);
            Assert.Contains(runner.RunCalls, c => c.FileName == "vssadmin" && c.Args.Contains("/oldest"));
        }

        // OP 16 — Hibernation Management
        [Fact]
        public async Task Op16_Hibernation_DetectsState_RequiresConfirmationToDisable_AndIsReversible()
        {
            var sysInfo = new FakeSystemInfoProvider();
            var runner = new FakeProcessRunner((exe, args) =>
            {
                Assert.Equal("powercfg", exe);
                if (args == "/h off")
                    sysInfo.Hibernation = new HibernationStatusInfo(false, false, 0, "Disabled");
                else if (args == "/h on")
                    sysInfo.Hibernation = new HibernationStatusInfo(true, true, 8_000_000_000L, "Enabled");

                return new ProcessExecutionResult(true, 0, "", "", false, false, null);
            });

            var svc = new SystemMaintenanceService(runner, sysInfo);
            Assert.True(svc.GetHibernationStatus().IsEnabled);

            // Without confirmation -> refused!
            var denied = await svc.SetHibernationEnabledAsync(enable: false, userConfirmed: false);
            Assert.False(denied.Success);
            Assert.Empty(runner.RunCalls);

            // Confirmed disable -> runs powercfg /h off and reports freed hiberfil.sys size
            var disabled = await svc.SetHibernationEnabledAsync(enable: false, userConfirmed: true);
            Assert.True(disabled.Success);
            Assert.Equal(8_000_000_000L, disabled.BytesRecovered);
            Assert.False(svc.GetHibernationStatus().IsEnabled);

            // Reversible re-enable -> runs powercfg /h on
            var enabled = await svc.SetHibernationEnabledAsync(enable: true, userConfirmed: true);
            Assert.True(enabled.Success);
            Assert.True(svc.GetHibernationStatus().IsEnabled);
        }

        [Fact]
        public void Op16_LiveWindows_HibernationDetection_ReadsStateNonDestructively()
        {
            var liveInfo = new WindowsSystemInfoProvider();
            var status = liveInfo.GetHibernationStatus();
            Assert.False(string.IsNullOrWhiteSpace(status.SummaryText));
            Assert.True(status.HiberfileSizeBytes >= 0);
        }

        // OP 17 — Pagefile Management (ZERO WMIC, Preserves Virtual Memory)
        [Fact]
        public void Op17_Pagefile_ParsesSystemManagedAndCustomConfigs_NeverInvokesWmic()
        {
            var sysManaged = WindowsSystemInfoProvider.ParsePagefileConfig(
                new[] { @"?:\\pagefile.sys" },
                new[] { @"\??\C:\pagefile.sys" },
                16L * 1024 * 1024 * 1024,
                8L * 1024 * 1024 * 1024,
                20L * 1024 * 1024 * 1024,
                10L * 1024 * 1024 * 1024,
                _ => 4L * 1024 * 1024 * 1024);

            Assert.True(sysManaged.IsAutomaticallyManaged);
            Assert.Single(sysManaged.Entries);
            Assert.Equal(@"C:\pagefile.sys", sysManaged.Entries[0].Path);
            Assert.Equal(4L * 1024 * 1024 * 1024, sysManaged.Entries[0].CurrentSizeBytes);
            Assert.Contains("System-managed", sysManaged.SummaryText);

            var custom = WindowsSystemInfoProvider.ParsePagefileConfig(
                new[] { @"D:\pagefile.sys 4096 8192" },
                Array.Empty<string>(),
                16L * 1024 * 1024 * 1024,
                8L * 1024 * 1024 * 1024,
                24L * 1024 * 1024 * 1024,
                12L * 1024 * 1024 * 1024,
                _ => 4096L * 1024 * 1024);

            Assert.False(custom.IsAutomaticallyManaged);
            Assert.Equal(4096, custom.Entries[0].InitialSizeMb);
            Assert.Equal(8192, custom.Entries[0].MaximumSizeMb);
            Assert.Contains("Custom configured", custom.SummaryText);
        }

        [Fact]
        public void Op17_LiveWindows_PagefileDetection_ReadsRealVirtualMemoryNonDestructively()
        {
            var liveInfo = new WindowsSystemInfoProvider();
            var cfg = liveInfo.GetPagefileConfig();
            Assert.True(cfg.TotalPhysicalMemoryBytes > 0);
            Assert.False(string.IsNullOrWhiteSpace(cfg.SummaryText));
        }

        // OP 18 — Windows Disk Cleanup Integration
        [Fact]
        public async Task Op18_DiskCleanup_VerifiesExitCodeAndMeasuresFreedSpace()
        {
            var sysInfo = new FakeSystemInfoProvider { FreeSpaceBytes = 100_000_000L };
            var okRunner = new FakeProcessRunner((exe, args) =>
            {
                Assert.Equal("cleanmgr.exe", exe);
                Assert.Equal("/sagerun:1", args);
                // Simulate 50 MB freed during Disk Cleanup
                sysInfo.FreeSpaceBytes = 150_000_000L;
                return new ProcessExecutionResult(true, 0, "", "", false, false, null);
            });

            var rule = new DiskCleanupRule(
                new SafePathValidator(new AppSettings()),
                new SystemMaintenanceService(okRunner, sysInfo),
                DiskCleanupMode.RunPreset);

            var ok = await rule.CleanAsync(CancellationToken.None);
            Assert.True(ok.Success);
            Assert.True(ok.PostVerified);
            Assert.Equal(50_000_000L, ok.BytesRecovered);

            // Non-zero exit code MUST report failure!
            var failRunner = new FakeProcessRunner((_, _) =>
                new ProcessExecutionResult(true, 1, "", "cleanmgr failed", false, false, "cleanmgr failed"));
            var failRule = new DiskCleanupRule(
                new SafePathValidator(new AppSettings()),
                new SystemMaintenanceService(failRunner, sysInfo));
            var fail = await failRule.CleanAsync(CancellationToken.None);
            Assert.False(fail.Success);
            Assert.Equal(0, fail.FilesDeleted);
            Assert.NotEmpty(fail.Errors);
        }

        // Unified CleanerService check
        [Fact]
        public async Task CleanerService_ResetsStatisticsAndReportsAllOperationsCleanly()
        {
            var logs = new List<(string Msg, LogLevel Level)>();
            var reporter = new TestProgressReporter(logs);
            var sysInfo = new FakeSystemInfoProvider();
            var runner = new FakeProcessRunner((_, _) =>
                new ProcessExecutionResult(true, 0, "Successfully flushed the DNS Resolver Cache.", "", false, false, null));

            var service = new CleanerService(reporter, new AppSettings(), processRunner: runner, systemInfo: sysInfo);
            var dns = await service.FlushDnsCacheAsync();
            Assert.True(dns.Success);
            Assert.Equal(1, service.FilesDeleted);

            var pf = await service.InspectPagefileAsync();
            Assert.True(pf.IsAutomaticallyManaged);

            service.ResetStatistics();
            Assert.Equal(0, service.FilesDeleted);
            Assert.Equal(0, service.BytesFreed);
            Assert.Empty(service.Results);
        }

        private sealed class TestProgressReporter : IProgressReporter
        {
            private readonly List<(string Msg, LogLevel Level)> _logs;
            public TestProgressReporter(List<(string Msg, LogLevel Level)> logs) => _logs = logs;
            public void ReportProgress(int step, string status) { }
            public void LogMessage(string message, LogLevel level) => _logs.Add((message, level));
        }
    }
}
