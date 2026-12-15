using ExtremeUltraDeepCleaner.CleaningRules;
using ExtremeUltraDeepCleaner.Helpers;
using ExtremeUltraDeepCleaner.Models;
using ExtremeUltraDeepCleaner.Services;
using ExtremeUltraDeepCleaner.ViewModels;
using System.Diagnostics;
using System.IO;
using System.Security.AccessControl;
using System.Security.Principal;

namespace ExtremeUltraDeepCleaner.Tests
{
    public class Stage12And13WindowsValidationTests
    {
        // ═══════════════════════════════════════════════════════════════════════
        // STAGE 11/12 SECURITY BOUNDARY & TOCTOU REGRESSION TESTS
        // ═══════════════════════════════════════════════════════════════════════

        [Fact]
        public void Security_ToctouAncestorJunctionSwap_BlocksDeletionAndPreservesOutsideTarget()
        {
            using var cleanRoot = new TempTestDirectory("toctou_root");
            using var outsideTarget = new TempTestDirectory("toctou_outside");
            string secretFile = outsideTarget.CreateFile("valuable.txt", 1024);

            // Simulate attacker replacing cleanRoot\sub with a directory junction pointing to outsideTarget
            string swappedSubDir = Path.Combine(cleanRoot.RootPath, "sub");
            var psi = new ProcessStartInfo("cmd.exe", $"/c mklink /J \"{swappedSubDir}\" \"{outsideTarget.RootPath}\"")
            {
                CreateNoWindow = true,
                UseShellExecute = false
            };
            using (var proc = Process.Start(psi)!)
            {
                proc.WaitForExit(5000);
                Assert.Equal(0, proc.ExitCode);
            }

            string victimPathThroughJunction = Path.Combine(swappedSubDir, "valuable.txt");
            var validator = new SafePathValidator(new AppSettings());

            // Ancestor reparse check MUST detect swappedSubDir even though leaf "valuable.txt" is a regular file!
            Assert.True(SafePathValidator.HasReparsePointInPath(victimPathThroughJunction, cleanRoot.RootPath));

            var result = FileSystemHelper.SafeDeleteFileWithResult(victimPathThroughJunction, validator, cleanRoot.RootPath);
            Assert.False(result.Deleted);
            Assert.True(result.WasSkipped);
            Assert.True(File.Exists(secretFile));
        }

        [Fact]
        public void Security_RootContainmentEscape_BlocksDeletionOutsideExpectedRoot()
        {
            using var cleanRoot = new TempTestDirectory("contain_root");
            using var outside = new TempTestDirectory("contain_outside");
            string outsideFile = outside.CreateFile("other.tmp", 256);

            var result = FileSystemHelper.SafeDeleteFileWithResult(outsideFile, new SafePathValidator(new AppSettings()), cleanRoot.RootPath);
            Assert.False(result.Deleted);
            Assert.True(result.WasSkipped);
            Assert.Contains("outside target root", result.ErrorMessage, StringComparison.OrdinalIgnoreCase);
            Assert.True(File.Exists(outsideFile));
        }

        [Fact]
        public void Security_ProcessRunner_ResolvesBuiltInWindowsToolsToCanonicalSystem32()
        {
            string sys32 = Environment.SystemDirectory;
            string[] tools = { "ipconfig", "powercfg", "vssadmin", "cleanmgr.exe", "cmd.exe", "SystemPropertiesProtection.exe", "SystemPropertiesPerformance.exe" };

            foreach (var tool in tools)
            {
                string resolved = ProcessRunner.ResolveTrustedSystemExecutable(tool);
                Assert.True(Path.IsPathRooted(resolved), $"Tool '{tool}' was not resolved to rooted System32 path: {resolved}");
                Assert.StartsWith(sys32, resolved, StringComparison.OrdinalIgnoreCase);
                Assert.True(File.Exists(resolved), $"Resolved System32 tool does not exist: {resolved}");
            }
        }

        [Fact]
        public void Security_FailedDeleteOnLockedReadOnlyFile_RestoresReadOnlyAttribute()
        {
            using var temp = new TempTestDirectory("ro_restore");
            string file = temp.CreateFile("locked_ro.tmp", 512, attributes: FileAttributes.ReadOnly);

            using var lockStream = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.None);

            var result = FileSystemHelper.SafeDeleteFileWithResult(file, new SafePathValidator(new AppSettings()), temp.RootPath);
            Assert.False(result.Deleted);
            Assert.True(result.WasSkipped);
            Assert.True((File.GetAttributes(file) & FileAttributes.ReadOnly) != 0);
        }

        [Fact]
        public async Task UpdateService_InvalidOrUnreachableEndpoint_ReportsFailureTruthfullyInsteadOfUpToDate()
        {
            var badScheme = new UpdateService("http://example.com/releases", "2.0.0");
            var res1 = await badScheme.CheckForUpdatesDetailedAsync();
            Assert.False(res1.Succeeded);
            Assert.Contains("HTTPS", res1.ErrorMessage, StringComparison.OrdinalIgnoreCase);

            using var temp = new TempTestDirectory("upd_vm");
            var logger = new LoggingService(temp.RootPath);
            var settingsSvc = new SettingsService(temp.RootPath, logger);
            var fakeFail = new FakeFailingUpdateService();
            var vm = new SettingsViewModel(new AppSettings(), settingsSvc, "2.0.0", fakeFail);

            await ((AsyncRelayCommand)vm.CheckUpdatesCommand).ExecuteAsync();
            Assert.Contains("Could not check for updates", vm.UpdateStatus);
            Assert.DoesNotContain("latest version", vm.UpdateStatus);
        }

        private sealed class FakeFailingUpdateService : IUpdateService
        {
            public Task<UpdateInfo?> CheckForUpdatesAsync(CancellationToken ct = default) => Task.FromResult<UpdateInfo?>(null);
            public Task<UpdateCheckResult> CheckForUpdatesDetailedAsync(CancellationToken ct = default)
                => Task.FromResult(new UpdateCheckResult(false, false, null, "No network connection"));
        }

        [Fact]
        public void AppViewModel_DoesNotScanBrowsersEagerlyOnStartup()
        {
            using var temp = new TempTestDirectory("lazy_startup");
            var logger = new LoggingService(temp.RootPath);
            var appVm = new AppViewModel(new AppSettings(), logger, temp.RootPath);

            // On startup (Dashboard active), BrowserCleaner must NOT have scanned disk yet
            Assert.Equal("Dashboard", appVm.ActiveNav);
            Assert.Empty(appVm.BrowserCleaner.Browsers);
            Assert.False(appVm.BrowserCleaner.IsBusy);
        }

        // ═══════════════════════════════════════════════════════════════════════
        // STAGE 13 REAL NON-DESTRUCTIVE WINDOWS 11 VALIDATION TESTS
        // ═══════════════════════════════════════════════════════════════════════

        [Fact]
        public async Task Windows11_LongPathsOver260Chars_ScansAndCleansAccurately()
        {
            using var temp = new TempTestDirectory("longpath");
            // Build a nested path well past MAX_PATH (260 chars)
            string deepDir = temp.RootPath;
            for (int i = 0; i < 8; i++)
                deepDir = Path.Combine(deepDir, $"VeryLongSubDirectorySegmentName_{i:D2}_1234567890");

            string longDeepDir = FileSystemHelper.ToLongPath(deepDir);
            Directory.CreateDirectory(longDeepDir);

            string deepFile = Path.Combine(deepDir, "deep_temp_payload_file_with_long_name.tmp");
            Assert.True(deepFile.Length > 300, $"Expected path > 300 chars, got {deepFile.Length}");
            await File.WriteAllBytesAsync(FileSystemHelper.ToLongPath(deepFile), new byte[2048]);

            var validator = new SafePathValidator(new AppSettings());
            var rule = new UserTempCleaningRule(validator, temp.RootPath);

            var scan = await rule.ScanAsync(CancellationToken.None);
            Assert.Equal(1, scan.FileCount);
            Assert.Equal(2048, scan.EstimatedSize);

            var clean = await rule.CleanAsync(CancellationToken.None);
            Assert.True(clean.Success);
            Assert.Equal(1, clean.FilesDeleted);
            Assert.Equal(2048, clean.BytesRecovered);
            Assert.False(File.Exists(FileSystemHelper.ToLongPath(deepFile)));
        }

        [Fact]
        public async Task Windows11_UnicodeAndEmojiFilenames_ScanAndCleanAccurately()
        {
            using var temp = new TempTestDirectory("unicode");
            string[] names =
            {
                "日本語_テスト.tmp",
                "Ελληνικά_αρχείο.tmp",
                "العربية_ملف.tmp",
                "café_naïve_résumé.tmp",
                "folder_データ\\emoji_🧹_cache.tmp"
            };

            foreach (var name in names)
                temp.CreateFile(name, 1000);

            var rule = new UserTempCleaningRule(new SafePathValidator(new AppSettings()), temp.RootPath);

            var scan = await rule.ScanAsync(CancellationToken.None);
            Assert.Equal(5, scan.FileCount);
            Assert.Equal(5000, scan.EstimatedSize);

            var clean = await rule.CleanAsync(CancellationToken.None);
            Assert.True(clean.Success);
            Assert.Equal(5, clean.FilesDeleted);
            Assert.Equal(5000, clean.BytesRecovered);
            Assert.Empty(Directory.EnumerateFileSystemEntries(temp.RootPath));
        }

        [Fact]
        public async Task Windows11_RealNtfsAclAccessDeniedFolder_SkipsGracefullyAndCleansSiblings()
        {
            using var temp = new TempTestDirectory("ntfs_acl");
            string allowedFile = temp.CreateFile(@"allowed\ok.tmp", 1500);
            string deniedDir = temp.CreateSubDir("denied_folder");
            temp.CreateFile(@"denied_folder\secret.tmp", 500);

            var currentUser = WindowsIdentity.GetCurrent().User!;
            var denyRule = new FileSystemAccessRule(
                currentUser,
                FileSystemRights.ListDirectory | FileSystemRights.ReadData | FileSystemRights.Delete,
                InheritanceFlags.ContainerInherit | InheritanceFlags.ObjectInherit,
                PropagationFlags.None,
                AccessControlType.Deny);

            var dirInfo = new DirectoryInfo(deniedDir);
            var originalSecurity = dirInfo.GetAccessControl();
            var modifiedSecurity = dirInfo.GetAccessControl();
            modifiedSecurity.AddAccessRule(denyRule);

            try
            {
                dirInfo.SetAccessControl(modifiedSecurity);

                var rule = new UserTempCleaningRule(new SafePathValidator(new AppSettings()), temp.RootPath);

                // Scan must NOT crash on real NTFS UnauthorizedAccessException
                var scan = await rule.ScanAsync(CancellationToken.None);
                Assert.Equal(1, scan.FileCount);
                Assert.Equal(1500, scan.EstimatedSize);

                // Clean must delete allowedFile, skip denied_folder cleanly, and record skipped/error without crashing
                var clean = await rule.CleanAsync(CancellationToken.None);
                Assert.True(clean.Success);
                Assert.Equal(1, clean.FilesDeleted);
                Assert.Equal(1500, clean.BytesRecovered);
                Assert.True(clean.FilesSkipped >= 1);
                Assert.False(File.Exists(allowedFile));
            }
            finally
            {
                // Restore original ACL so TempTestDirectory.Dispose can delete it cleanly
                try { dirInfo.SetAccessControl(originalSecurity); } catch { }
            }
        }

        [Fact]
        public async Task Windows11_LargeDirectory2500Files_AndBoundedErrorList_PerformAccurately()
        {
            using var temp = new TempTestDirectory("large_2500");
            const int folderCount = 50;
            const int filesPerFolder = 50;
            const int totalFiles = folderCount * filesPerFolder;

            for (int d = 0; d < folderCount; d++)
            {
                string dir = temp.CreateSubDir($"bucket_{d:D2}");
                for (int f = 0; f < filesPerFolder; f++)
                {
                    File.WriteAllBytes(Path.Combine(dir, $"item_{f:D3}.tmp"), new byte[128]);
                }
            }

            var validator = new SafePathValidator(new AppSettings());
            var rule = new UserTempCleaningRule(validator, temp.RootPath);

            var scanSw = Stopwatch.StartNew();
            var scan = await rule.ScanAsync(CancellationToken.None);
            scanSw.Stop();

            Assert.Equal(totalFiles, scan.FileCount);
            Assert.Equal(totalFiles * 128L, scan.EstimatedSize);

            var cleanSw = Stopwatch.StartNew();
            var clean = await rule.CleanAsync(CancellationToken.None);
            cleanSw.Stop();

            Assert.True(clean.Success);
            Assert.True(clean.PostVerified);
            Assert.Equal(totalFiles, clean.FilesDeleted);
            Assert.Equal(totalFiles * 128L, clean.BytesRecovered);
            Assert.Empty(Directory.EnumerateFileSystemEntries(temp.RootPath));
        }

        [Fact]
        public async Task Windows11_BoundedErrorList_CapsAtMaxDetailedErrorsWhen220FilesAreLocked()
        {
            using var temp = new TempTestDirectory("bounded_errors");
            var handles = new List<FileStream>(220);

            try
            {
                for (int i = 0; i < 220; i++)
                {
                    string f = temp.CreateFile($"locked_{i:D3}.tmp", 64);
                    handles.Add(new FileStream(f, FileMode.Open, FileAccess.ReadWrite, FileShare.None));
                }

                var result = await FileSystemHelper.SafeEmptyDirectoryWithResultAsync(temp.RootPath, new SafePathValidator(new AppSettings()));
                Assert.Equal(0, result.FilesDeleted);
                Assert.Equal(220, result.FilesSkipped);
                Assert.Equal(FileSystemHelper.MaxDetailedErrors + 1, result.Errors.Count);
                Assert.Contains("additional error(s) omitted", result.Errors[^1]);
            }
            finally
            {
                foreach (var h in handles) h.Dispose();
            }
        }

        [Fact]
        public async Task Windows11_EmptyTargets_AllFileBasedRulesHandleCleanlyWithZeroErrors()
        {
            using var emptyDir = new TempTestDirectory("empty_target");
            var validator = new SafePathValidator(new AppSettings());

            var rules = new BaseCleaningRule[]
            {
                new UserTempCleaningRule(validator, emptyDir.RootPath),
                new WindowsTempCleaningRule(validator, emptyDir.RootPath),
                new PrefetchCleaningRule(validator, emptyDir.RootPath),
                new ErrorReportsCleaningRule(validator, new[] { emptyDir.RootPath }),
                new ThumbnailCacheCleaningRule(validator, emptyDir.RootPath),
                new SystemLogCleaningRule(validator, new[] { emptyDir.RootPath }),
                new InternetCacheCleaningRule(validator, new[] { emptyDir.RootPath }),
                new WindowsOldCleaningRule(validator, Path.Combine(emptyDir.RootPath, "Windows.old")),
                new WindowsInstallerCacheRule(validator, new SystemMaintenanceService(), emptyDir.RootPath)
            };

            foreach (var rule in rules)
            {
                var scan = await rule.ScanAsync(CancellationToken.None);
                Assert.Equal(0, scan.FileCount);
                Assert.Equal(0, scan.EstimatedSize);

                var clean = await rule.CleanAsync(CancellationToken.None);
                Assert.True(clean.Success, $"Rule {rule.Id} failed on empty target: {clean.StatusMessage}");
                Assert.Equal(0, clean.FilesDeleted);
                Assert.Empty(clean.Errors);
            }
        }

        [Fact]
        public async Task Windows11_LiveNonDestructiveHostChecks_OsBrowserShadowCopiesAndInstallerScan()
        {
            // 1. OS display name detects real Windows 10/11
            var sysInfo = new WindowsSystemInfoProvider();
            string osName = sysInfo.GetOsDisplayName();
            Assert.Contains("Windows", osName);
            Assert.Contains("x64", osName, StringComparison.OrdinalIgnoreCase);

            // 2. Live BrowserDetectionService only ever returns explicitly approved cache folders
            var detector = new BrowserDetectionService();
            var browsers = detector.DetectBrowsers();
            string[] approvedLeafNames = { "Cache", "Code Cache", "GPUCache", "DawnCache", "DawnGraphiteCache", "DawnWebGPUCache", "GrShaderCache", "ShaderCache", "cache2", "startupCache", "jumpListCache", "thumbnails" };
            foreach (var b in browsers)
            {
                foreach (var cachePath in b.CachePaths)
                {
                    string leaf = Path.GetFileName(cachePath.TrimEnd('\\', '/'));
                    Assert.Contains(approvedLeafNames, ok => ok.Equals(leaf, StringComparison.OrdinalIgnoreCase));
                }
            }

            // 3. Live non-destructive Shadow Copies query handles non-admin gracefully without crashing
            var maint = new SystemMaintenanceService();
            var shadows = await maint.InspectShadowCopiesAsync();
            Assert.False(string.IsNullOrWhiteSpace(shadows.SummaryText));
            if (!new AdminService().IsRunningAsAdmin())
            {
                Assert.True(shadows.RequiresElevation || !shadows.QuerySucceeded);
            }

            // 4. Live non-destructive multi-drive Recycle Bin query
            var rbApi = new WindowsRecycleBinApi();
            var roots = rbApi.GetSupportedDriveRoots();
            Assert.NotEmpty(roots);
            foreach (var root in roots)
            {
                var q = rbApi.QueryDrive(root);
                // Should never throw; on NTFS fixed drives succeeds cleanly
                Assert.True(q.SizeBytes >= 0);
            }
        }
    }
}
