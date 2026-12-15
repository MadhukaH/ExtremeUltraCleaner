using ExtremeUltraDeepCleaner.Helpers;
using ExtremeUltraDeepCleaner.Interfaces;
using ExtremeUltraDeepCleaner.Models;
using ExtremeUltraDeepCleaner.Services;
using ExtremeUltraDeepCleaner.ViewModels;
using System.Diagnostics;
using System.IO;

namespace ExtremeUltraDeepCleaner.Tests
{
    public sealed class TempTestDirectory : IDisposable
    {
        public string RootPath { get; }

        public TempTestDirectory(string prefix = "EUDC_Test")
        {
            RootPath = Path.Combine(Path.GetTempPath(), $"{prefix}_{Guid.NewGuid():N}");
            Directory.CreateDirectory(RootPath);
        }

        public string CreateFile(string relativePath, int byteSize = 128, DateTime? lastWriteTime = null, FileAttributes? attributes = null)
        {
            string full = Path.Combine(RootPath, relativePath);
            Directory.CreateDirectory(Path.GetDirectoryName(full)!);
            File.WriteAllBytes(full, new byte[byteSize]);
            if (lastWriteTime.HasValue)
                File.SetLastWriteTime(full, lastWriteTime.Value);
            if (attributes.HasValue)
                File.SetAttributes(full, attributes.Value);
            return full;
        }

        public string CreateSubDir(string relativePath)
        {
            string full = Path.Combine(RootPath, relativePath);
            Directory.CreateDirectory(full);
            return full;
        }

        public void Dispose()
        {
            try
            {
                if (!Directory.Exists(RootPath)) return;

                // Remove any junctions first without deleting junction targets, and clear ReadOnly attributes
                foreach (var dir in Directory.EnumerateDirectories(RootPath, "*", SearchOption.AllDirectories).OrderByDescending(d => d.Length))
                {
                    try
                    {
                        var attrs = File.GetAttributes(dir);
                        if ((attrs & FileAttributes.ReparsePoint) != 0)
                        {
                            Directory.Delete(dir, false);
                            continue;
                        }
                        if ((attrs & FileAttributes.ReadOnly) != 0)
                            File.SetAttributes(dir, attrs & ~FileAttributes.ReadOnly);
                    }
                    catch { }
                }

                foreach (var file in Directory.EnumerateFiles(RootPath, "*", SearchOption.AllDirectories))
                {
                    try
                    {
                        var attrs = File.GetAttributes(file);
                        if ((attrs & FileAttributes.ReadOnly) != 0)
                            File.SetAttributes(file, attrs & ~FileAttributes.ReadOnly);
                    }
                    catch { }
                }

                Directory.Delete(RootPath, true);
            }
            catch { }
        }
    }

    public class CoreSafePathValidatorTests
    {
        [Theory]
        [InlineData(@"C:\")]
        [InlineData(@"D:\")]
        [InlineData(@"C:\Windows\WinSxS")]
        [InlineData(@"C:\Windows\WinSxS\amd64_test")]
        [InlineData(@"C:\Windows\Boot")]
        [InlineData(@"C:\Windows\Fonts\arial.ttf")]
        [InlineData(@"C:\Recovery")]
        [InlineData(@"C:\System Volume Information")]
        public void IsSafeToDelete_AdditionalProtectedPaths_ReturnsFalse(string path)
        {
            var validator = new SafePathValidator(new AppSettings());
            Assert.False(validator.IsSafeToDelete(path));
        }

        [Theory]
        [InlineData("C:\\bad|path\\file.tmp")]
        [InlineData("C:\\bad<name>\\file.tmp")]
        [InlineData("C:\\wild*card\\file.tmp")]
        public void IsSafeToDelete_InvalidPaths_ReturnsFalseWithoutThrowing(string path)
        {
            var validator = new SafePathValidator(new AppSettings());
            Assert.False(validator.IsSafeToDelete(path));
        }

        [Theory]
        [InlineData("*.bak")]
        [InlineData(".bak")]
        [InlineData("bak")]
        public void IsSafeToDelete_ExcludedExtensionFormats_AllBlockMatchingFiles(string pattern)
        {
            using var temp = new TempTestDirectory();
            string bakFile = temp.CreateFile("keep.bak", 64);
            string tmpFile = temp.CreateFile("delete.tmp", 64);

            var settings = new AppSettings { ExcludedExtensions = new List<string> { pattern } };
            var validator = new SafePathValidator(settings);

            Assert.False(validator.IsSafeToDelete(bakFile));
            Assert.True(validator.IsSafeToDelete(tmpFile));
        }

        [Fact]
        public void IsSafeToDelete_DirectoryJunctionInsideTemp_ReturnsFalse()
        {
            using var temp = new TempTestDirectory("temp_junction");
            using var outsideTarget = new TempTestDirectory("outside_protected");
            string secretFile = outsideTarget.CreateFile("important.txt", 256);

            string junctionPath = Path.Combine(temp.RootPath, "temp", "evil_junction");
            Directory.CreateDirectory(Path.GetDirectoryName(junctionPath)!);

            // Create a real Windows directory junction using cmd /c mklink /J (does not require admin!)
            var psi = new ProcessStartInfo("cmd.exe", $"/c mklink /J \"{junctionPath}\" \"{outsideTarget.RootPath}\"")
            {
                CreateNoWindow = true,
                UseShellExecute = false,
                RedirectStandardOutput = true,
                RedirectStandardError = true
            };
            using var proc = Process.Start(psi)!;
            proc.WaitForExit(5000);
            Assert.Equal(0, proc.ExitCode);

            var validator = new SafePathValidator(new AppSettings());
            Assert.True(SafePathValidator.IsReparsePoint(junctionPath));
            Assert.False(validator.IsSafeToDelete(junctionPath));
            Assert.True(File.Exists(secretFile));
        }
    }

    public class FileSystemHelperTests
    {
        [Fact]
        public async Task SafeDeleteFileAsync_ReturnsActualDeletedByteSize()
        {
            using var temp = new TempTestDirectory();
            string file = temp.CreateFile("sample.tmp", 4096);

            long freed = await FileSystemHelper.SafeDeleteFileAsync(file);

            Assert.Equal(4096, freed);
            Assert.False(File.Exists(file));
        }

        [Fact]
        public async Task SafeDeleteFileWithResultAsync_LockedFile_ReportsSkippedAndError_NeverDeleted()
        {
            using var temp = new TempTestDirectory();
            string lockedFile = temp.CreateFile("locked.tmp", 1024);

            using var lockStream = new FileStream(lockedFile, FileMode.Open, FileAccess.ReadWrite, FileShare.None);

            var result = await FileSystemHelper.SafeDeleteFileWithResultAsync(lockedFile);

            Assert.False(result.Deleted);
            Assert.True(result.WasSkipped);
            Assert.Equal(0, result.BytesFreed);
            Assert.False(string.IsNullOrWhiteSpace(result.ErrorMessage));
            Assert.True(File.Exists(lockedFile));
        }

        [Fact]
        public async Task SafeDeleteFileWithResultAsync_ReadOnlyFile_DeletesSuccessfully()
        {
            using var temp = new TempTestDirectory();
            string roFile = temp.CreateFile("readonly.tmp", 512, attributes: FileAttributes.ReadOnly);

            var result = await FileSystemHelper.SafeDeleteFileWithResultAsync(roFile);

            Assert.True(result.Deleted);
            Assert.Equal(512, result.BytesFreed);
            Assert.False(File.Exists(roFile));
        }

        [Fact]
        public async Task SafeEmptyDirectoryWithResultAsync_RespectsExclusionsLockedFilesAndJunctions()
        {
            using var temp = new TempTestDirectory();
            using var externalDir = new TempTestDirectory("external_target");
            string externalSecret = externalDir.CreateFile("do_not_delete.txt", 2048);

            string deletable1 = temp.CreateFile("a.tmp", 1000);
            string deletable2 = temp.CreateFile(@"sub\b.tmp", 2000);
            string excludedByExt = temp.CreateFile("keep.keepme", 500);
            string excludedDir = temp.CreateSubDir("keep_dir");
            string excludedInsideDir = temp.CreateFile(@"keep_dir\saved.tmp", 700);
            string lockedFile = temp.CreateFile(@"locked_sub\busy.tmp", 300);

            string junctionPath = Path.Combine(temp.RootPath, "link_to_external");
            var psi = new ProcessStartInfo("cmd.exe", $"/c mklink /J \"{junctionPath}\" \"{externalDir.RootPath}\"")
            {
                CreateNoWindow = true,
                UseShellExecute = false
            };
            using (var proc = Process.Start(psi)!)
            {
                proc.WaitForExit(5000);
                Assert.Equal(0, proc.ExitCode);
            }

            var settings = new AppSettings
            {
                ExcludedFolders = new List<string> { excludedDir },
                ExcludedExtensions = new List<string> { "*.keepme" }
            };
            var validator = new SafePathValidator(settings);

            using var lockHandle = new FileStream(lockedFile, FileMode.Open, FileAccess.ReadWrite, FileShare.None);

            // Scan should only count deletable1, deletable2, and lockedFile (not excluded, not junction target!)
            var scan = await FileSystemHelper.ScanDirectoryAsync(temp.RootPath, validator);
            Assert.Equal(3, scan.FileCount);
            Assert.Equal(3300, scan.TotalBytes);

            // Clean should delete deletable1 and deletable2, skip locked/excluded/junction, and preserve externalSecret
            var clean = await FileSystemHelper.SafeEmptyDirectoryWithResultAsync(temp.RootPath, validator);

            Assert.Equal(2, clean.FilesDeleted);
            Assert.Equal(3000, clean.BytesFreed);
            Assert.True(clean.FilesSkipped >= 2); // locked file + junction + excluded items
            Assert.False(File.Exists(deletable1));
            Assert.False(File.Exists(deletable2));
            Assert.False(Directory.Exists(Path.Combine(temp.RootPath, "sub"))); // empty subdir cleaned up
            Assert.True(File.Exists(excludedByExt));
            Assert.True(File.Exists(excludedInsideDir));
            Assert.True(File.Exists(lockedFile));
            Assert.True(File.Exists(externalSecret)); // CRITICAL: junction target untouched!
        }

        [Fact]
        public async Task SafeEmptyDirectoryWithResultAsync_HonorsCancellationToken()
        {
            using var temp = new TempTestDirectory();
            for (int i = 0; i < 10; i++)
                temp.CreateFile($"file_{i}.tmp", 64);

            using var cts = new CancellationTokenSource();
            cts.Cancel();

            await Assert.ThrowsAnyAsync<OperationCanceledException>(
                () => FileSystemHelper.SafeEmptyDirectoryWithResultAsync(temp.RootPath, null, "*", true, null, cts.Token));
        }
    }

    public class EngineAndPersistenceTests
    {
        private sealed class FakeRule : ICleaningRule
        {
            private readonly Func<CancellationToken, Task<ScanResult>> _scan;
            private readonly Func<CancellationToken, Task<CleaningResult>> _clean;

            public FakeRule(
                string id,
                string name,
                Func<CancellationToken, Task<ScanResult>>? scan = null,
                Func<CancellationToken, Task<CleaningResult>>? clean = null)
            {
                Id = id;
                Name = name;
                _scan = scan ?? (_ => Task.FromResult(new ScanResult { CategoryId = id, CategoryName = name, EstimatedSize = 100, FileCount = 1 }));
                _clean = clean ?? (_ => Task.FromResult(new CleaningResult { CategoryId = id, CategoryName = name, Success = true, BytesRecovered = 100, FilesDeleted = 1 }));
            }

            public string Id { get; }
            public string Name { get; }
            public string Description => Name;
            public RiskLevel RiskLevel => RiskLevel.Low;
            public bool RequiresAdministrator => false;
            public bool SupportsRollback => false;
            public CleaningProfileType[] SupportedProfiles => new[] { CleaningProfileType.Safe };

            public Task<ScanResult> ScanAsync(CancellationToken ct) => _scan(ct);
            public Task<CleaningResult> CleanAsync(CancellationToken ct) => _clean(ct);
        }

        private sealed class SynchronousProgress<T> : IProgress<T>
        {
            public List<T> Reports { get; } = new();
            public void Report(T value) => Reports.Add(value);
        }

        [Fact]
        public async Task CleaningEngine_EmitsImmutableProgressSnapshots_AndTracksTruthfulFailure()
        {
            using var temp = new TempTestDirectory("engine_logs");
            var logger = new LoggingService(temp.RootPath, detailedLogs: true);
            var engine = new CleaningEngine(logger);

            var rules = new ICleaningRule[]
            {
                new FakeRule("r1", "Rule One", clean: _ => Task.FromResult(new CleaningResult
                {
                    CategoryId = "r1", CategoryName = "Rule One", Success = true, BytesRecovered = 500, FilesDeleted = 2
                })),
                new FakeRule("r2", "Rule Two", clean: _ => Task.FromResult(new CleaningResult
                {
                    CategoryId = "r2", CategoryName = "Rule Two", Success = false, FilesSkipped = 1, Errors = new List<string> { "Access denied" }
                }))
            };

            var progress = new SynchronousProgress<CleaningProgress>();
            var session = await engine.RunAsync(rules, "Safe", progress);

            Assert.False(session.WasCancelled);
            Assert.Equal(500, session.TotalBytesRecovered);
            Assert.Equal(2, session.TotalFilesDeleted);
            Assert.Equal(1, session.TotalFilesSkipped);
            Assert.Equal(1, session.TotalErrors);

            // Verify snapshots were NOT mutated in place
            Assert.Equal(4, progress.Reports.Count);
            Assert.Equal("Rule One", progress.Reports[0].CurrentRule);
            Assert.Equal(0, progress.Reports[0].OverallProgressPercent);
            Assert.Equal(50, progress.Reports[1].OverallProgressPercent);
            Assert.Equal("Rule Two", progress.Reports[2].CurrentRule);
            Assert.Equal(100, progress.Reports[3].OverallProgressPercent);

            // Verify log recorded ERROR for failed rule, NOT SUCCESS
            string logText = File.ReadAllText(Directory.GetFiles(temp.RootPath, "app-*.log").Single());
            Assert.Contains("[ERROR  ] [r2]", logText);
            Assert.DoesNotContain("[SUCCESS] [r2]", logText);
        }

        [Fact]
        public async Task ScanService_PropagatesCancellation()
        {
            using var temp = new TempTestDirectory("scan_cancel");
            var logger = new LoggingService(temp.RootPath);
            var scanService = new ScanService(logger);
            using var cts = new CancellationTokenSource();

            var rules = new ICleaningRule[]
            {
                new FakeRule("r1", "First", scan: ct => { cts.Cancel(); ct.ThrowIfCancellationRequested(); return Task.FromResult(new ScanResult()); }),
                new FakeRule("r2", "Second")
            };

            await Assert.ThrowsAnyAsync<OperationCanceledException>(
                () => scanService.ScanAsync(rules, null, cts.Token));
        }

        [Fact]
        public async Task AsyncRelayCommand_PreventsConcurrentDoubleExecution()
        {
            int runCount = 0;
            var gate = new TaskCompletionSource<bool>();

            var cmd = new AsyncRelayCommand(async ct =>
            {
                Interlocked.Increment(ref runCount);
                await gate.Task;
            });

            var firstRun = cmd.ExecuteAsync();
            Assert.True(cmd.IsBusy);
            Assert.False(cmd.CanExecute(null));

            // Second attempt while busy must be ignored
            await cmd.ExecuteAsync();
            Assert.Equal(1, runCount);

            gate.SetResult(true);
            await firstRun;
            Assert.False(cmd.IsBusy);
            Assert.True(cmd.CanExecute(null));
        }

        [Fact]
        public async Task SettingsAndHistoryServices_RoundTripPersistCleanly()
        {
            using var temp = new TempTestDirectory("persistence");
            var logger = new LoggingService(temp.RootPath);
            var settingsSvc = new SettingsService(temp.RootPath, logger);
            var historySvc = new CleaningHistoryService(temp.RootPath, logger);

            var settings = new AppSettings
            {
                DefaultProfile = CleaningProfileType.Deep,
                EnableDetailedLogs = true,
                ExcludedExtensions = new List<string> { "*.bak" }
            };
            await settingsSvc.SaveAsync(settings);
            var loaded = await settingsSvc.LoadAsync();
            Assert.Equal(CleaningProfileType.Deep, loaded.DefaultProfile);
            Assert.True(loaded.EnableDetailedLogs);
            Assert.Contains("*.bak", loaded.ExcludedExtensions);

            await historySvc.SaveSessionAsync(new CleaningSession
            {
                StartTime = DateTime.Now.AddSeconds(-5),
                EndTime = DateTime.Now,
                Profile = "Safe",
                TotalBytesRecovered = 12345,
                TotalFilesDeleted = 3
            });
            Assert.Equal(12345, await historySvc.GetLifetimeBytesRecoveredAsync());

            await historySvc.ClearAllAsync();
            Assert.Empty(await historySvc.LoadAsync());
        }
    }
}
