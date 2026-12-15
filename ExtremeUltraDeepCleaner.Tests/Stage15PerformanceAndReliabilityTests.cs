using System.Diagnostics;
using System.IO;
using ExtremeUltraDeepCleaner.Helpers;
using ExtremeUltraDeepCleaner.Models;
using ExtremeUltraDeepCleaner.Services;

namespace ExtremeUltraDeepCleaner.Tests
{
    public class Stage15PerformanceAndReliabilityTests
    {
        [Fact]
        public async Task SettingsService_CorruptedPrimaryJson_RecoversAutomaticallyFromBackupAndPreservesCorruptedCopy()
        {
            using var appData = new TempTestDirectory("s15_settings_recover");
            var logger = new LoggingService(Path.Combine(appData.RootPath, "Logs"));
            var svc = new SettingsService(appData.RootPath, logger);

            // First save establishes primary
            var v1 = new AppSettings { Theme = "Light", HistoryRetentionDays = 45 };
            await svc.SaveAsync(v1);

            // Second save atomically moves v1 to .bak and writes v2 to primary
            var v2 = new AppSettings { Theme = "System", HistoryRetentionDays = 120 };
            await svc.SaveAsync(v2);
            Assert.True(File.Exists(svc.SettingsFilePath + ".bak"));

            // Simulate power-loss truncation/corruption of primary settings.json
            await File.WriteAllTextAsync(svc.SettingsFilePath, "{ \"Theme\": \"Corrupt");

            var recoveredAsync = await svc.LoadAsync();
            Assert.Equal("Light", recoveredAsync.Theme);
            Assert.Equal(45, recoveredAsync.HistoryRetentionDays);
            Assert.True(File.Exists(svc.SettingsFilePath + ".corrupted"));

            // Also verify LoadSync recovers cleanly if primary gets corrupted again
            await File.WriteAllTextAsync(svc.SettingsFilePath, "<<<NOT JSON>>>");
            var recoveredSync = svc.LoadSync();
            Assert.Equal("Light", recoveredSync.Theme);
            Assert.Equal(45, recoveredSync.HistoryRetentionDays);
        }

        [Fact]
        public async Task SettingsService_CorruptedPrimaryWithoutBackup_ReturnsSafeDefaultsWithoutThrowing()
        {
            using var appData = new TempTestDirectory("s15_settings_nobak");
            var logger = new LoggingService(Path.Combine(appData.RootPath, "Logs"));
            var svc = new SettingsService(appData.RootPath, logger);

            await File.WriteAllTextAsync(svc.SettingsFilePath, "{ truncated");

            var loaded = await svc.LoadAsync();
            Assert.NotNull(loaded);
            Assert.Equal("Dark", loaded.Theme);
            Assert.Equal(CleaningProfileType.Safe, loaded.DefaultProfile);
            Assert.True(File.Exists(svc.SettingsFilePath + ".corrupted"));
        }

        [Fact]
        public async Task CleaningHistoryService_CorruptedPrimary_RecoversFromBackup_AndClearRemovesBackupToo()
        {
            using var appData = new TempTestDirectory("s15_history_recover");
            var logger = new LoggingService(Path.Combine(appData.RootPath, "Logs"));
            var svc = new CleaningHistoryService(appData.RootPath, logger);

            await svc.SaveSessionAsync(new CleaningSession
            {
                StartTime = DateTime.Now.AddMinutes(-10),
                EndTime = DateTime.Now.AddMinutes(-9),
                Profile = "Safe",
                TotalBytesRecovered = 11111,
                TotalFilesDeleted = 3
            });

            await svc.SaveSessionAsync(new CleaningSession
            {
                StartTime = DateTime.Now.AddMinutes(-5),
                EndTime = DateTime.Now.AddMinutes(-4),
                Profile = "Deep",
                TotalBytesRecovered = 22222,
                TotalFilesDeleted = 7
            });

            Assert.True(File.Exists(svc.HistoryFilePath + ".bak"));

            // Corrupt primary history.json
            await File.WriteAllTextAsync(svc.HistoryFilePath, "[{\"StartTime\": ");

            var recovered = await svc.LoadAsync();
            Assert.Single(recovered);
            Assert.Equal(11111, recovered[0].TotalBytesRecovered);
            Assert.True(File.Exists(svc.HistoryFilePath + ".corrupted"));

            // ClearAllAsync must remove BOTH primary and .bak so cleared history never resurrects
            await svc.ClearAllAsync();
            Assert.False(File.Exists(svc.HistoryFilePath));
            Assert.False(File.Exists(svc.HistoryFilePath + ".bak"));
            Assert.Empty(await svc.LoadAsync());
        }

        [Fact]
        public async Task Persistence_ConcurrentParallelWrites_ProduceValidUnCorruptedJsonAndKeepAllSessions()
        {
            using var appData = new TempTestDirectory("s15_concurrent");
            var logger = new LoggingService(Path.Combine(appData.RootPath, "Logs"));
            var settingsSvc = new SettingsService(appData.RootPath, logger);
            var historySvc = new CleaningHistoryService(appData.RootPath, logger);

            var settingsTasks = Enumerable.Range(1, 10).Select(i =>
                settingsSvc.SaveAsync(new AppSettings { HistoryRetentionDays = 10 + i, Theme = i % 2 == 0 ? "Light" : "Dark" }));

            var historyTasks = Enumerable.Range(1, 10).Select(i =>
                historySvc.SaveSessionAsync(new CleaningSession
                {
                    StartTime = DateTime.Now.AddSeconds(-i),
                    EndTime = DateTime.Now,
                    Profile = $"Profile-{i}",
                    TotalFilesDeleted = i,
                    TotalBytesRecovered = i * 1024
                }));

            await Task.WhenAll(settingsTasks.Concat(historyTasks));

            var finalSettings = await settingsSvc.LoadAsync();
            Assert.InRange(finalSettings.HistoryRetentionDays, 11, 20);

            var allSessions = await historySvc.LoadAsync();
            Assert.Equal(10, allSessions.Count);
            Assert.Equal(55 * 1024, allSessions.Sum(s => s.TotalBytesRecovered));

            // No leftover .tmp files should remain
            Assert.Empty(Directory.EnumerateFiles(appData.RootPath, "*.tmp"));
        }

        [Fact]
        public void LoggingService_RotatesWhenMaxFileSizeExceeded_AndCapsRotatedFileCount()
        {
            using var logTemp = new TempTestDirectory("s15_logrot");
            // Configure 2 KB rotation limit with max 3 rotated files
            var logger = new LoggingService(logTemp.RootPath, detailedLogs: false, maxFileSizeBytes: 2048, maxRotatedFiles: 3);

            string payload = new string('X', 180);
            for (int i = 0; i < 120; i++)
                logger.Info("RotationTest", $"Entry {i:D3}: {payload}");

            var logFiles = Directory.GetFiles(logTemp.RootPath, "app-*.log");
            Assert.InRange(logFiles.Length, 2, 4); // active + up to 3 rotated files
            Assert.All(logFiles, f => Assert.True(new FileInfo(f).Length <= 2400, $"Log file {Path.GetFileName(f)} exceeded rotation threshold."));
        }

        [Theory]
        [InlineData(@"\\.\PhysicalDrive0")]
        [InlineData(@"\\.\C:\Temp\file.tmp")]
        [InlineData(@"\\?\GLOBALROOT\Device\HarddiskVolume1\Temp\a.tmp")]
        [InlineData(@"\\?\Volume{12345678-1234-1234-1234-1234567890ab}\Temp\a.tmp")]
        [InlineData(@"C:\Temp\file.tmp:hiddenStream")]
        public void SafePathValidator_BlocksWindowsDeviceNamespacesAndAlternateDataStreams(string dangerousPath)
        {
            var validator = new SafePathValidator(new AppSettings());
            Assert.False(SafePathValidator.TryNormalizePath(dangerousPath, out _));
            Assert.False(validator.IsSafeToDelete(dangerousPath));
        }

        [Fact]
        public void SafePathValidator_RefreshesExclusionCacheWhenListReplacedWithSameCount()
        {
            using var temp = new TempTestDirectory("s15_excl_cache");
            string fileA = temp.CreateFile("a.tmp", 128);
            string fileB = temp.CreateFile("b.tmp", 128);

            var settings = new AppSettings { ExcludedFiles = new List<string> { fileA } };
            var validator = new SafePathValidator(settings);

            Assert.False(validator.IsSafeToDelete(fileA));
            Assert.True(validator.IsSafeToDelete(fileB));

            // Replace list with a NEW list of the EXACT SAME COUNT (1) pointing to fileB
            settings.ExcludedFiles = new List<string> { fileB };

            Assert.True(validator.IsSafeToDelete(fileA));
            Assert.False(validator.IsSafeToDelete(fileB));
        }

        [Fact]
        public void Security_DirectSingleFileDelete_BlocksFileInsideParentJunction()
        {
            using var outer = new TempTestDirectory("s15_junc_outer");
            using var victim = new TempTestDirectory("s15_junc_victim");
            string secretFile = victim.CreateFile("do_not_delete.dat", 512);
            string junctionDir = Path.Combine(outer.RootPath, "parent_junction");

            var psi = new ProcessStartInfo
            {
                FileName = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System), "cmd.exe"),
                Arguments = $"/c mklink /J \"{junctionDir}\" \"{victim.RootPath}\"",
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true
            };
            using var p = Process.Start(psi)!;
            p.WaitForExit(5000);
            Assert.Equal(0, p.ExitCode);

            try
            {
                string pathThroughJunction = Path.Combine(junctionDir, "do_not_delete.dat");
                var validator = new SafePathValidator(new AppSettings());

                // Direct single-file delete WITHOUT expectedRootDirectory must STILL reject parent junction!
                var delResult = FileSystemHelper.SafeDeleteFileWithResult(pathThroughJunction, validator);
                Assert.False(delResult.Deleted);
                Assert.True(delResult.WasSkipped);
                Assert.True(File.Exists(secretFile), "Victim file behind parent junction must remain untouched.");
            }
            finally
            {
                try { if (Directory.Exists(junctionDir)) Directory.Delete(junctionDir, false); } catch { }
            }
        }

        private sealed class FakeAdminService : IAdminService
        {
            public bool IsAdmin { get; set; }
            public bool ApproveElevation { get; set; }
            public int ElevationRequests { get; private set; }
            public bool IsRunningAsAdmin() => IsAdmin;
            public void RequestElevation() => _ = TryRequestElevation();
            public bool TryRequestElevation()
            {
                ElevationRequests++;
                return ApproveElevation;
            }
        }

        [Fact]
        public void LeastPrivilegeElevation_StandardUser_HandlesUacApprovalAndUacCancellationCleanly()
        {
            using var appData = new TempTestDirectory("s15_uac");
            var logger = new LoggingService(Path.Combine(appData.RootPath, "Logs"));

            // 1. Standard user + UAC cancelled: stays open without calling shutdown
            var fakeAdmin = new FakeAdminService { IsAdmin = false, ApproveElevation = false };
            int shutdownCalls = 0;
            var vm = new ExtremeUltraDeepCleaner.ViewModels.AppViewModel(
                new AppSettings(), logger, appData.RootPath,
                adminService: fakeAdmin,
                requestShutdown: () => shutdownCalls++);

            Assert.False(vm.IsAdministrator);
            Assert.Equal("Standard User", vm.PrivilegeLabel);
            Assert.True(vm.RestartAsAdminCommand.CanExecute(null));

            vm.RestartAsAdminCommand.Execute(null);
            Assert.Equal(1, fakeAdmin.ElevationRequests);
            Assert.Equal(0, shutdownCalls); // UAC cancelled → app stays open

            // 2. Standard user + UAC approved: triggers clean shutdown handoff
            fakeAdmin.ApproveElevation = true;
            vm.RestartAsAdminCommand.Execute(null);
            Assert.Equal(2, fakeAdmin.ElevationRequests);
            Assert.Equal(1, shutdownCalls);

            // 3. Elevated administrator: command disabled, label reflects Administrator
            var elevatedVm = new ExtremeUltraDeepCleaner.ViewModels.AppViewModel(
                new AppSettings(), logger, appData.RootPath,
                adminService: new FakeAdminService { IsAdmin = true },
                requestShutdown: () => shutdownCalls++);
            Assert.True(elevatedVm.IsAdministrator);
            Assert.Equal("Administrator", elevatedVm.PrivilegeLabel);
            Assert.False(elevatedVm.RestartAsAdminCommand.CanExecute(null));
        }
    }
}
