using ExtremeUltraDeepCleaner.CleaningRules;
using ExtremeUltraDeepCleaner.Helpers;
using ExtremeUltraDeepCleaner.Models;
using ExtremeUltraDeepCleaner.Services;
using System.IO;
using System.ServiceProcess;

namespace ExtremeUltraDeepCleaner.Tests
{
    public class CleaningOperationsBatch03Tests
    {
        private sealed class FakeRecycleBinApi : IRecycleBinApi
        {
            private readonly Dictionary<string, (long Size, long Items)> _drives;
            private readonly HashSet<string> _failEmpty;

            public List<string> EmptiedDrives { get; } = new();

            public FakeRecycleBinApi(
                Dictionary<string, (long Size, long Items)> drives,
                IEnumerable<string>? failEmpty = null)
            {
                _drives = new Dictionary<string, (long, long)>(drives, StringComparer.OrdinalIgnoreCase);
                _failEmpty = new HashSet<string>(failEmpty ?? Array.Empty<string>(), StringComparer.OrdinalIgnoreCase);
            }

            public IReadOnlyList<string> GetSupportedDriveRoots() => _drives.Keys.ToList();

            public RecycleBinDriveQuery QueryDrive(string? driveRoot)
            {
                if (driveRoot != null && _drives.TryGetValue(driveRoot, out var state))
                    return new RecycleBinDriveQuery(driveRoot, state.Size, state.Items, true, null);
                return new RecycleBinDriveQuery(driveRoot ?? "", 0, 0, false, "Not found");
            }

            public RecycleBinEmptyResult EmptyDrive(string? driveRoot)
            {
                if (driveRoot == null) return new RecycleBinEmptyResult(false, -1, "Null drive");
                EmptiedDrives.Add(driveRoot);

                if (_failEmpty.Contains(driveRoot))
                    return new RecycleBinEmptyResult(false, unchecked((int)0x80070005), $"Access denied on {driveRoot}");

                _drives[driveRoot] = (0, 0);
                return new RecycleBinEmptyResult(true, 0, null);
            }
        }

        private sealed class FakeProcessRunner : IProcessRunner
        {
            private readonly Func<string, string, ProcessExecutionResult> _handler;
            public List<(string FileName, string Args)> Invocations { get; } = new();

            public FakeProcessRunner(Func<string, string, ProcessExecutionResult> handler)
            {
                _handler = handler;
            }

            public Task<ProcessExecutionResult> RunAsync(string fileName, string arguments, TimeSpan? timeout = null, CancellationToken ct = default)
            {
                ct.ThrowIfCancellationRequested();
                Invocations.Add((fileName, arguments));
                return Task.FromResult(_handler(fileName, arguments));
            }

            public ShellLaunchResult LaunchShell(string fileName, string arguments = "", bool runAsAdmin = false)
            {
                Invocations.Add((fileName, arguments));
                return new ShellLaunchResult(true, null);
            }
        }

        // Batch 02 regression test: service restart failure must set Success = false
        [Fact]
        public async Task Op04_WindowsUpdateCache_ServiceRestoreFailure_ReportsFailureTruthfully()
        {
            using var temp = new TempTestDirectory("op04_restore_fail");
            temp.CreateFile("pkg.cab", 1024);

            var svcMgr = new FailingRestoreServiceManager();
            var rule = new WindowsUpdateCacheCleaningRule(new SafePathValidator(new AppSettings()), temp.RootPath, svcMgr);

            var result = await rule.CleanAsync(CancellationToken.None);
            Assert.False(result.Success);
            Assert.Contains(result.Errors, e => e.Contains("wuauserv", StringComparison.OrdinalIgnoreCase));
        }

        private sealed class FailingRestoreServiceManager : IServiceManager
        {
            public ServiceControllerStatus? GetStatus(string serviceName) => ServiceControllerStatus.Running;
            public Task<ServiceStopResult> StopServiceIfRunningAsync(string serviceName, TimeSpan timeout, CancellationToken ct = default)
                => Task.FromResult(new ServiceStopResult(true, WasRunning: true, null));
            public Task<ServiceStartResult> StartServiceAsync(string serviceName, TimeSpan timeout, CancellationToken ct = default)
                => Task.FromResult(new ServiceStartResult(false, $"Could not restart {serviceName}"));
        }

        // OP 07 — Recycle Bin (API-based)
        [Fact]
        public async Task Op07_RecycleBin_QueriesAndEmptiesFixedAndRemovableDrivesViaShellApi()
        {
            var api = new FakeRecycleBinApi(new Dictionary<string, (long, long)>
            {
                [@"C:\"] = (50000, 12),
                [@"E:\"] = (15000, 3), // removable drive
                [@"D:\"] = (0, 0)      // already empty
            });

            var rule = new RecycleBinCleaningRule(new SafePathValidator(new AppSettings()), api);

            var scan = await rule.ScanAsync(CancellationToken.None);
            Assert.Equal(65000, scan.EstimatedSize);
            Assert.Equal(15, scan.FileCount);

            var clean = await rule.CleanAsync(CancellationToken.None);
            Assert.True(clean.Success);
            Assert.True(clean.PostVerified);
            Assert.Equal(65000, clean.BytesRecovered);
            Assert.Equal(15, clean.FilesDeleted);
            Assert.Equal(0, clean.FilesSkipped);
            Assert.Contains(@"C:\", api.EmptiedDrives);
            Assert.Contains(@"E:\", api.EmptiedDrives);
            Assert.DoesNotContain(@"D:\", api.EmptiedDrives); // skipped already-empty drive
        }

        [Fact]
        public async Task Op07_RecycleBin_ReportsFailureWhenShellApiFails()
        {
            var api = new FakeRecycleBinApi(
                new Dictionary<string, (long, long)> { [@"C:\"] = (1000, 2) },
                failEmpty: new[] { @"C:\" });

            var rule = new RecycleBinCleaningRule(new SafePathValidator(new AppSettings()), api);
            var clean = await rule.CleanAsync(CancellationToken.None);

            Assert.False(clean.Success);
            Assert.Equal(0, clean.FilesDeleted);
            Assert.Equal(2, clean.FilesSkipped);
            Assert.NotEmpty(clean.Errors);
        }

        [Fact]
        public void Op07_LiveWindows_SHQueryRecycleBinW_SucceedsNonDestructively()
        {
            var liveApi = new WindowsRecycleBinApi();
            var drives = liveApi.GetSupportedDriveRoots();
            Assert.NotEmpty(drives);

            var systemRoot = Path.GetPathRoot(Environment.GetFolderPath(Environment.SpecialFolder.Windows)) ?? @"C:\";
            var query = liveApi.QueryDrive(systemRoot);
            Assert.True(query.Succeeded, $"SHQueryRecycleBinW failed: {query.ErrorMessage}");
            Assert.True(query.SizeBytes >= 0);
            Assert.True(query.ItemCount >= 0);
        }

        // OP 08 — Thumbnail Cache
        [Fact]
        public async Task Op08_ThumbnailCache_SeparatesDeletedVsLockedFiles_AndLeavesOtherFilesUntouched()
        {
            using var temp = new TempTestDirectory("op08_thumbs");
            string unlocked = temp.CreateFile("thumbcache_32.db", 2048);
            string locked = temp.CreateFile("thumbcache_256.db", 4096);
            string unrelated = temp.CreateFile("icon_layout.dat", 1024);

            using var lockHandle = new FileStream(locked, FileMode.Open, FileAccess.ReadWrite, FileShare.None);

            var rule = new ThumbnailCacheCleaningRule(new SafePathValidator(new AppSettings()), temp.RootPath);

            var scan = await rule.ScanAsync(CancellationToken.None);
            Assert.Equal(2, scan.FileCount);
            Assert.Equal(6144, scan.EstimatedSize);

            var clean = await rule.CleanAsync(CancellationToken.None);
            Assert.True(clean.Success);
            Assert.Equal(1, clean.FilesDeleted); // CRITICAL: locked file NOT counted as deleted!
            Assert.Equal(2048, clean.BytesRecovered);
            Assert.Equal(1, clean.FilesSkipped);
            Assert.False(File.Exists(unlocked));
            Assert.True(File.Exists(locked));
            Assert.True(File.Exists(unrelated));
        }

        // OP 09 — Disposable Log Files
        [Fact]
        public async Task Op09_LogFiles_DeletesOnlyApprovedOldLogFiles_NeverRecentOrEventLogs()
        {
            using var temp = new TempTestDirectory("op09_logs");
            var now = new DateTime(2026, 12, 15, 12, 0, 0);

            string oldLog = temp.CreateFile("old_cbs.log", 3000, lastWriteTime: now.AddDays(-10));
            string recentLog = temp.CreateFile("active_today.log", 2000, lastWriteTime: now.AddDays(-1));
            string eventLog = temp.CreateFile("security.evtx", 5000, lastWriteTime: now.AddDays(-30));
            string lockedOldLog = temp.CreateFile("locked_old.log", 1500, lastWriteTime: now.AddDays(-15));

            using var lockHandle = new FileStream(lockedOldLog, FileMode.Open, FileAccess.ReadWrite, FileShare.None);

            var rule = new SystemLogCleaningRule(
                new SafePathValidator(new AppSettings()),
                new[] { temp.RootPath },
                TimeSpan.FromDays(7),
                () => now);

            // Scan finds ONLY old .log files (oldLog + lockedOldLog)
            var scan = await rule.ScanAsync(CancellationToken.None);
            Assert.Equal(2, scan.FileCount);
            Assert.Equal(4500, scan.EstimatedSize);

            // Clean deletes ONLY oldLog, skips lockedOldLog, leaves recentLog and eventLog untouched
            var clean = await rule.CleanAsync(CancellationToken.None);
            Assert.True(clean.Success);
            Assert.Equal(1, clean.FilesDeleted);
            Assert.Equal(3000, clean.BytesRecovered);
            Assert.Equal(1, clean.FilesSkipped);
            Assert.False(File.Exists(oldLog));
            Assert.True(File.Exists(recentLog));
            Assert.True(File.Exists(eventLog));
            Assert.True(File.Exists(lockedOldLog));
        }

        // OP 10 — Internet / Edge Cache
        [Fact]
        public async Task Op10_InternetCache_CleansHiddenAndRegularCacheFilesWithoutTouchingLockedFiles()
        {
            using var temp = new TempTestDirectory("op10_inet");
            string regular = temp.CreateFile(@"IE\page.htm", 1000);
            string hidden = temp.CreateFile(@"IE\hidden.js", 1500, attributes: FileAttributes.Hidden);
            string locked = temp.CreateFile("container.dat", 500);

            using var lockHandle = new FileStream(locked, FileMode.Open, FileAccess.ReadWrite, FileShare.None);

            var rule = new InternetCacheCleaningRule(new SafePathValidator(new AppSettings()), new[] { temp.RootPath });

            var scan = await rule.ScanAsync(CancellationToken.None);
            Assert.Equal(3, scan.FileCount);
            Assert.Equal(3000, scan.EstimatedSize);

            var clean = await rule.CleanAsync(CancellationToken.None);
            Assert.True(clean.Success);
            Assert.Equal(2, clean.FilesDeleted);
            Assert.Equal(2500, clean.BytesRecovered);
            Assert.Equal(1, clean.FilesSkipped);
            Assert.False(File.Exists(regular));
            Assert.False(File.Exists(hidden));
            Assert.True(File.Exists(locked));
        }

        // OP 11 — Browser Cache (All 6 browsers + multi-profile + ZERO sensitive data loss)
        [Fact]
        public async Task Op11_BrowserCache_SupportsAll6BrowsersAndNeverTouchesSensitiveProfileData()
        {
            using var fakeLocal = new TempTestDirectory("op11_local");
            using var fakeRoaming = new TempTestDirectory("op11_roaming");

            // 1. Chrome (Default + Profile 1)
            string chromeCache1 = fakeLocal.CreateFile(@"Google\Chrome\User Data\Default\Cache\Cache_Data\f_0001", 1000);
            string chromeCache2 = fakeLocal.CreateFile(@"Google\Chrome\User Data\Profile 1\Code Cache\js\script.bin", 1200);
            string chromePasswords = fakeLocal.CreateFile(@"Google\Chrome\User Data\Default\Login Data", 5000);
            string chromeCookies = fakeLocal.CreateFile(@"Google\Chrome\User Data\Default\Network\Cookies", 4000);
            string chromeBookmarks = fakeLocal.CreateFile(@"Google\Chrome\User Data\Default\Bookmarks", 3000);
            string chromeHistory = fakeLocal.CreateFile(@"Google\Chrome\User Data\Default\History", 3000);
            string chromeExt = fakeLocal.CreateFile(@"Google\Chrome\User Data\Default\Extensions\ext1\manifest.json", 2000);

            // 2. Edge
            string edgeCache = fakeLocal.CreateFile(@"Microsoft\Edge\User Data\Default\GPUCache\data_0", 1500);
            string edgePasswords = fakeLocal.CreateFile(@"Microsoft\Edge\User Data\Default\Login Data", 5000);

            // 3. Brave
            string braveCache = fakeLocal.CreateFile(@"BraveSoftware\Brave-Browser\User Data\Default\Cache\data_1", 800);
            string braveBookmarks = fakeLocal.CreateFile(@"BraveSoftware\Brave-Browser\User Data\Default\Bookmarks", 2000);

            // 4. Opera (LocalAppData cache + Roaming profile data)
            string operaCache = fakeLocal.CreateFile(@"Opera Software\Opera Stable\Cache\Cache_Data\f_0002", 900);
            string operaPasswords = fakeRoaming.CreateFile(@"Opera Software\Opera Stable\Login Data", 3000);

            // 5. Opera GX
            string operaGxCache = fakeLocal.CreateFile(@"Opera Software\Opera GX Stable\Code Cache\gx.bin", 1100);
            string operaGxCookies = fakeRoaming.CreateFile(@"Opera Software\Opera GX Stable\Network\Cookies", 3000);

            // 6. Firefox (LocalAppData cache2 + Roaming logins.json / places.sqlite / cookies.sqlite)
            string ffCache = fakeLocal.CreateFile(@"Mozilla\Firefox\Profiles\xyz123.default-release\cache2\entries\abc", 2500);
            string ffPasswords = fakeRoaming.CreateFile(@"Mozilla\Firefox\Profiles\xyz123.default-release\logins.json", 4000);
            string ffKeyDb = fakeRoaming.CreateFile(@"Mozilla\Firefox\Profiles\xyz123.default-release\key4.db", 4000);
            string ffHistory = fakeRoaming.CreateFile(@"Mozilla\Firefox\Profiles\xyz123.default-release\places.sqlite", 6000);
            string ffCookies = fakeRoaming.CreateFile(@"Mozilla\Firefox\Profiles\xyz123.default-release\cookies.sqlite", 3500);

            var detector = new BrowserDetectionService(
                fakeLocal.RootPath,
                fakeRoaming.RootPath,
                proc => proc.Equals("chrome", StringComparison.OrdinalIgnoreCase));

            var detected = detector.DetectBrowsers();
            Assert.Equal(6, detected.Count);
            Assert.Contains(detected, b => b.Name == "Google Chrome" && b.IsRunning && b.ProfileCount == 2);
            Assert.Contains(detected, b => b.Name == "Microsoft Edge" && !b.IsRunning);
            Assert.Contains(detected, b => b.Name == "Brave");
            Assert.Contains(detected, b => b.Name == "Opera");
            Assert.Contains(detected, b => b.Name == "Opera GX");
            Assert.Contains(detected, b => b.Name == "Mozilla Firefox");

            var rule = new BrowserCacheCleaningRule(new SafePathValidator(new AppSettings()), detector);

            // Total expected cache = 1000 + 1200 + 1500 + 800 + 900 + 1100 + 2500 = 9000 bytes, 7 files
            var scan = await rule.ScanAsync(CancellationToken.None);
            Assert.True(scan.BrowserIsRunning);
            Assert.Equal(7, scan.FileCount);
            Assert.Equal(9000, scan.EstimatedSize);

            var clean = await rule.CleanAsync(CancellationToken.None);
            Assert.True(clean.Success);
            Assert.Equal(7, clean.FilesDeleted);
            Assert.Equal(9000, clean.BytesRecovered);

            // ALL cache files deleted
            Assert.False(File.Exists(chromeCache1));
            Assert.False(File.Exists(chromeCache2));
            Assert.False(File.Exists(edgeCache));
            Assert.False(File.Exists(braveCache));
            Assert.False(File.Exists(operaCache));
            Assert.False(File.Exists(operaGxCache));
            Assert.False(File.Exists(ffCache));

            // 100% of sensitive profile files MUST SURVIVE UNTOUCHED!
            Assert.True(File.Exists(chromePasswords));
            Assert.True(File.Exists(chromeCookies));
            Assert.True(File.Exists(chromeBookmarks));
            Assert.True(File.Exists(chromeHistory));
            Assert.True(File.Exists(chromeExt));
            Assert.True(File.Exists(edgePasswords));
            Assert.True(File.Exists(braveBookmarks));
            Assert.True(File.Exists(operaPasswords));
            Assert.True(File.Exists(operaGxCookies));
            Assert.True(File.Exists(ffPasswords));
            Assert.True(File.Exists(ffKeyDb));
            Assert.True(File.Exists(ffHistory));
            Assert.True(File.Exists(ffCookies));
        }

        // OP 12 — DNS Cache Flush
        [Fact]
        public async Task Op12_DnsFlush_ChecksExitCodeTruthfully()
        {
            var okRunner = new FakeProcessRunner((_, _) =>
                new ProcessExecutionResult(true, 0, "Successfully flushed the DNS Resolver Cache.", "", false, false, null));
            var failRunner = new FakeProcessRunner((_, _) =>
                new ProcessExecutionResult(true, 1, "", "Could not flush the DNS Resolver Cache: Function failed during execution.", false, false, "DNS Client service stopped"));

            var okRule = new DnsCacheCleaningRule(new SafePathValidator(new AppSettings()), okRunner);
            var okRes = await okRule.CleanAsync(CancellationToken.None);
            Assert.True(okRes.Success);
            Assert.Equal(1, okRes.FilesDeleted);
            Assert.Contains("Successfully flushed", okRes.StatusMessage);

            var failRule = new DnsCacheCleaningRule(new SafePathValidator(new AppSettings()), failRunner);
            var failRes = await failRule.CleanAsync(CancellationToken.None);
            Assert.False(failRes.Success);
            Assert.Equal(0, failRes.FilesDeleted);
            Assert.NotEmpty(failRes.Errors);
        }

        [Fact]
        public async Task Op12_LiveWindows_DnsFlush_ExecutesAndVerifiesExitCode()
        {
            var liveRule = new DnsCacheCleaningRule(new SafePathValidator(new AppSettings()), new ProcessRunner());
            bool isAdmin = new AdminService().IsRunningAsAdmin();
            var result = await liveRule.CleanAsync(CancellationToken.None);

            Assert.True(liveRule.RequiresAdministrator);
            Assert.True(result.PostVerified);

            if (isAdmin)
            {
                Assert.True(result.Success, $"Elevated ipconfig /flushdns failed: {result.StatusMessage}");
                Assert.Equal(1, result.FilesDeleted);
            }
            else
            {
                // Non-elevated Windows 11 accurately fails ipconfig /flushdns with elevation required — must NOT lie and claim success
                Assert.False(result.Success);
                Assert.Equal(0, result.FilesDeleted);
                Assert.NotEmpty(result.Errors);
            }
        }
    }
}
