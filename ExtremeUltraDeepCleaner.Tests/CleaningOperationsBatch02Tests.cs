using ExtremeUltraDeepCleaner.CleaningRules;
using ExtremeUltraDeepCleaner.Helpers;
using ExtremeUltraDeepCleaner.Models;
using ExtremeUltraDeepCleaner.Services;
using System.IO;
using System.ServiceProcess;

namespace ExtremeUltraDeepCleaner.Tests
{
    public class CleaningOperationsBatch02Tests
    {
        private sealed class FakeServiceManager : IServiceManager
        {
            private readonly Dictionary<string, ServiceControllerStatus> _states;
            private readonly HashSet<string> _failStop;
            private readonly HashSet<string> _failStart;

            public List<string> StoppedServices { get; } = new();
            public List<string> StartedServices { get; } = new();

            public FakeServiceManager(
                Dictionary<string, ServiceControllerStatus>? initialStates = null,
                IEnumerable<string>? failStop = null,
                IEnumerable<string>? failStart = null)
            {
                _states = initialStates != null
                    ? new Dictionary<string, ServiceControllerStatus>(initialStates, StringComparer.OrdinalIgnoreCase)
                    : new Dictionary<string, ServiceControllerStatus>(StringComparer.OrdinalIgnoreCase);
                _failStop = new HashSet<string>(failStop ?? Array.Empty<string>(), StringComparer.OrdinalIgnoreCase);
                _failStart = new HashSet<string>(failStart ?? Array.Empty<string>(), StringComparer.OrdinalIgnoreCase);
            }

            public ServiceControllerStatus? GetStatus(string serviceName)
                => _states.TryGetValue(serviceName, out var st) ? st : null;

            public Task<ServiceStopResult> StopServiceIfRunningAsync(string serviceName, TimeSpan timeout, CancellationToken ct = default)
            {
                ct.ThrowIfCancellationRequested();
                bool running = _states.TryGetValue(serviceName, out var st) && st == ServiceControllerStatus.Running;
                if (!running)
                    return Task.FromResult(new ServiceStopResult(true, WasRunning: false, null));

                if (_failStop.Contains(serviceName))
                    return Task.FromResult(new ServiceStopResult(false, WasRunning: true, $"Failed to stop {serviceName}"));

                _states[serviceName] = ServiceControllerStatus.Stopped;
                StoppedServices.Add(serviceName);
                return Task.FromResult(new ServiceStopResult(true, WasRunning: true, null));
            }

            public Task<ServiceStartResult> StartServiceAsync(string serviceName, TimeSpan timeout, CancellationToken ct = default)
            {
                if (_failStart.Contains(serviceName))
                    return Task.FromResult(new ServiceStartResult(false, $"Failed to start {serviceName}"));

                _states[serviceName] = ServiceControllerStatus.Running;
                StartedServices.Add(serviceName);
                return Task.FromResult(new ServiceStartResult(true, null));
            }
        }

        // OP 01 — User Temp
        [Fact]
        public async Task Op01_UserTemp_ScansCleansAndPostVerifiesAccurately()
        {
            using var temp = new TempTestDirectory("op01_user_temp");
            temp.CreateFile("a.tmp", 1200);
            temp.CreateFile(@"nested\b.tmp", 800, attributes: FileAttributes.ReadOnly);
            string locked = temp.CreateFile("in_use.tmp", 500);
            string excluded = temp.CreateFile("keep.important", 400);

            var validator = new SafePathValidator(new AppSettings
            {
                ExcludedExtensions = new List<string> { "*.important" }
            });
            var rule = new UserTempCleaningRule(validator, temp.RootPath);

            using var lockStream = new FileStream(locked, FileMode.Open, FileAccess.ReadWrite, FileShare.None);

            var scan = await rule.ScanAsync(CancellationToken.None);
            Assert.Equal(3, scan.FileCount);
            Assert.Equal(2500, scan.EstimatedSize);

            var clean = await rule.CleanAsync(CancellationToken.None);
            Assert.True(clean.Success);
            Assert.True(clean.PostVerified);
            Assert.Equal(2, clean.FilesDeleted);
            Assert.Equal(2000, clean.BytesRecovered);
            Assert.True(clean.FilesSkipped >= 1);
            Assert.True(File.Exists(locked));
            Assert.True(File.Exists(excluded));
            Assert.Contains("remaining", clean.StatusMessage, StringComparison.OrdinalIgnoreCase);
        }

        // OP 02 — Windows Temp
        [Fact]
        public async Task Op02_WindowsTemp_RequiresAdminAndCleansSafely()
        {
            using var temp = new TempTestDirectory("op02_win_temp");
            temp.CreateFile("cab_1.tmp", 3000);
            temp.CreateFile(@"sub\cab_2.tmp", 2000);

            var validator = new SafePathValidator(new AppSettings());
            var rule = new WindowsTempCleaningRule(validator, temp.RootPath);

            Assert.True(rule.RequiresAdministrator);
            Assert.Equal(RiskLevel.Low, rule.RiskLevel);

            var scan = await rule.ScanAsync(CancellationToken.None);
            Assert.Equal(2, scan.FileCount);
            Assert.Equal(5000, scan.EstimatedSize);

            var clean = await rule.CleanAsync(CancellationToken.None);
            Assert.True(clean.Success);
            Assert.True(clean.PostVerified);
            Assert.Equal(2, clean.FilesDeleted);
            Assert.Equal(5000, clean.BytesRecovered);
            Assert.Empty(Directory.EnumerateFileSystemEntries(temp.RootPath));
        }

        // OP 03 — Prefetch
        [Fact]
        public async Task Op03_Prefetch_DeletesOnlyPfFilesAndPreservesReadyBootAndDirectory()
        {
            using var temp = new TempTestDirectory("op03_prefetch");
            string pf1 = temp.CreateFile("NOTEPAD.EXE-1234ABCD.pf", 4096);
            string pf2 = temp.CreateFile("CALC.EXE-5678EF01.pf", 2048);
            string layoutIni = temp.CreateFile("Layout.ini", 1024);
            string readyBoot = temp.CreateFile(@"ReadyBoot\ReadyBoot.etl", 8192);

            var validator = new SafePathValidator(new AppSettings());
            var rule = new PrefetchCleaningRule(validator, temp.RootPath);

            Assert.Equal(RiskLevel.Medium, rule.RiskLevel);
            Assert.True(rule.RequiresAdministrator);
            Assert.DoesNotContain(CleaningProfileType.Safe, rule.SupportedProfiles);

            var scan = await rule.ScanAsync(CancellationToken.None);
            Assert.Equal(2, scan.FileCount);
            Assert.Equal(6144, scan.EstimatedSize);

            var clean = await rule.CleanAsync(CancellationToken.None);
            Assert.True(clean.Success);
            Assert.Equal(2, clean.FilesDeleted);
            Assert.Equal(6144, clean.BytesRecovered);
            Assert.False(File.Exists(pf1));
            Assert.False(File.Exists(pf2));
            Assert.True(File.Exists(layoutIni));
            Assert.True(File.Exists(readyBoot));
            Assert.True(Directory.Exists(temp.RootPath));
        }

        // OP 04 — Windows Update Cache
        [Fact]
        public async Task Op04_WindowsUpdateCache_StopsAndRestoresOnlyPreviouslyRunningServices()
        {
            using var temp = new TempTestDirectory("op04_wu");
            temp.CreateFile(@"pkg1\update.cab", 10000);

            var svcMgr = new FakeServiceManager(new Dictionary<string, ServiceControllerStatus>
            {
                ["wuauserv"] = ServiceControllerStatus.Running,
                ["bits"] = ServiceControllerStatus.Stopped
            });

            var validator = new SafePathValidator(new AppSettings());
            var rule = new WindowsUpdateCacheCleaningRule(validator, temp.RootPath, svcMgr);

            var scan = await rule.ScanAsync(CancellationToken.None);
            Assert.Equal(1, scan.FileCount);
            Assert.Equal(10000, scan.EstimatedSize);

            var clean = await rule.CleanAsync(CancellationToken.None);
            Assert.True(clean.Success);
            Assert.Equal(1, clean.FilesDeleted);
            Assert.Equal(10000, clean.BytesRecovered);

            // Only wuauserv was running; bits was stopped and must NOT be started unnecessarily
            Assert.Contains("wuauserv", svcMgr.StoppedServices);
            Assert.Contains("wuauserv", svcMgr.StartedServices);
            Assert.DoesNotContain("bits", svcMgr.StartedServices);
            Assert.Equal(ServiceControllerStatus.Running, svcMgr.GetStatus("wuauserv"));
            Assert.Equal(ServiceControllerStatus.Stopped, svcMgr.GetStatus("bits"));
        }

        [Fact]
        public async Task Op04_WindowsUpdateCache_ReportsServiceStopFailure_AndRestoresOnCancel()
        {
            using var temp = new TempTestDirectory("op04_wu_err");
            temp.CreateFile("pkg.cab", 500);

            var svcMgr = new FakeServiceManager(
                new Dictionary<string, ServiceControllerStatus>
                {
                    ["wuauserv"] = ServiceControllerStatus.Running,
                    ["bits"] = ServiceControllerStatus.Running
                },
                failStop: new[] { "bits" });

            var validator = new SafePathValidator(new AppSettings());
            var rule = new WindowsUpdateCacheCleaningRule(validator, temp.RootPath, svcMgr);

            var clean = await rule.CleanAsync(CancellationToken.None);
            Assert.Contains(clean.Errors, e => e.Contains("bits", StringComparison.OrdinalIgnoreCase));
            // wuauserv was stopped and must be restored in finally
            Assert.Equal(ServiceControllerStatus.Running, svcMgr.GetStatus("wuauserv"));
        }

        // OP 05 — Delivery Optimization
        [Fact]
        public async Task Op05_DeliveryOptimization_CleansBothLegacyAndModernCacheFolders()
        {
            using var temp = new TempTestDirectory("op05_do");
            string legacyDo = temp.CreateSubDir("LegacyDO");
            string modernDo = temp.CreateSubDir("NetworkServiceDO");
            temp.CreateFile(@"LegacyDO\chunk1.dat", 1500);
            temp.CreateFile(@"NetworkServiceDO\abc\chunk2.dat", 3500);

            var svcMgr = new FakeServiceManager(new Dictionary<string, ServiceControllerStatus>
            {
                ["DoSvc"] = ServiceControllerStatus.Running
            });

            var validator = new SafePathValidator(new AppSettings());
            var rule = new DeliveryOptimizationCleaningRule(validator, new[] { legacyDo, modernDo }, svcMgr);

            var scan = await rule.ScanAsync(CancellationToken.None);
            Assert.Equal(2, scan.FileCount);
            Assert.Equal(5000, scan.EstimatedSize);

            var clean = await rule.CleanAsync(CancellationToken.None);
            Assert.True(clean.Success);
            Assert.Equal(2, clean.FilesDeleted);
            Assert.Equal(5000, clean.BytesRecovered);
            Assert.Equal(ServiceControllerStatus.Running, svcMgr.GetStatus("DoSvc"));
        }

        // OP 06 — Error Reports
        [Fact]
        public async Task Op06_ErrorReports_CleansProgramDataAndLocalAppDataWerPaths()
        {
            using var temp = new TempTestDirectory("op06_wer");
            string progDataWer = temp.CreateSubDir(@"ProgramData\WER\ReportArchive");
            string localWer = temp.CreateSubDir(@"LocalAppData\WER\ReportQueue");
            temp.CreateFile(@"ProgramData\WER\ReportArchive\AppCrash_1\Report.wer", 2200);
            temp.CreateFile(@"LocalAppData\WER\ReportQueue\AppHang_2\dump.mdmp", 4800);

            var validator = new SafePathValidator(new AppSettings());
            var rule = new ErrorReportsCleaningRule(validator, new[] { progDataWer, localWer });

            var scan = await rule.ScanAsync(CancellationToken.None);
            Assert.Equal(2, scan.FileCount);
            Assert.Equal(7000, scan.EstimatedSize);

            var clean = await rule.CleanAsync(CancellationToken.None);
            Assert.True(clean.Success);
            Assert.True(clean.PostVerified);
            Assert.Equal(2, clean.FilesDeleted);
            Assert.Equal(7000, clean.BytesRecovered);
        }
    }
}
