using ExtremeUltraDeepCleaner.CleaningRules;
using ExtremeUltraDeepCleaner.Helpers;
using ExtremeUltraDeepCleaner.Interfaces;
using ExtremeUltraDeepCleaner.Models;
using ExtremeUltraDeepCleaner.Services;
using ExtremeUltraDeepCleaner.ViewModels;
using ExtremeUltraDeepCleaner.Views;
using System.Globalization;
using System.IO;
using System.Windows;

namespace ExtremeUltraDeepCleaner.Tests
{
    [Collection("WpfStaUi")]
    public class ViewModelsAndUiIntegrationTests
    {
        private sealed class FakeConfirmationService : IConfirmationService
        {
            public bool NextConfirmResult { get; set; } = true;
            public List<(string Title, string Message, bool Dangerous)> ConfirmCalls { get; } = new();

            public bool Confirm(string title, string message, bool isDangerous = false)
            {
                ConfirmCalls.Add((title, message, isDangerous));
                return NextConfirmResult;
            }

            public void ShowInfo(string title, string message) { }
            public void ShowWarning(string title, string message) { }
            public void ShowError(string title, string message) { }
        }

        private sealed class FakeProcessRunner : IProcessRunner
        {
            public List<(string Exe, string Args)> RunCalls { get; } = new();
            public Func<string, string, ProcessExecutionResult>? Handler { get; set; }

            public Task<ProcessExecutionResult> RunAsync(string fileName, string arguments, TimeSpan? timeout = null, CancellationToken ct = default)
            {
                ct.ThrowIfCancellationRequested();
                RunCalls.Add((fileName, arguments));
                if (Handler != null) return Task.FromResult(Handler(fileName, arguments));
                return Task.FromResult(new ProcessExecutionResult(true, 0, "OK", "", false, false, null));
            }

            public ShellLaunchResult LaunchShell(string fileName, string arguments = "", bool runAsAdmin = false)
                => new(true, null);
        }

        private sealed class FakeSysInfo : ISystemInfoProvider
        {
            public HibernationStatusInfo Hiber { get; set; } = new(true, true, 4_000_000_000L, "Enabled — 3.73 GB");
            public string GetOsDisplayName() => "Windows 11 x64";
            public string GetSystemDriveRoot() => @"C:\";
            public long GetDriveFreeSpace(string driveRoot) => 100_000_000_000L;
            public HibernationStatusInfo GetHibernationStatus() => Hiber;
            public PagefileConfigInfo GetPagefileConfig() => new(
                true,
                new[] { new PagefileEntry(@"C:\pagefile.sys", true, 0, 0, 2_000_000_000L) },
                16_000_000_000L, 8_000_000_000L, 18_000_000_000L, 9_000_000_000L,
                "System-managed: C:\\pagefile.sys (1.86 GB)");
        }

        private sealed class StubRule : ICleaningRule
        {
            public string Id { get; init; } = "stub";
            public string Name { get; init; } = "Stub Rule";
            public string Description => Name;
            public RiskLevel RiskLevel { get; init; } = RiskLevel.Low;
            public bool RequiresAdministrator => false;
            public bool SupportsRollback => false;
            public CleaningProfileType[] SupportedProfiles => new[] { CleaningProfileType.Safe, CleaningProfileType.Deep, CleaningProfileType.Custom };
            public long ScanBytes { get; init; } = 2048;
            public int ScanFiles { get; init; } = 3;
            public bool CleanExecuted { get; private set; }

            public Task<ScanResult> ScanAsync(CancellationToken ct) => Task.FromResult(new ScanResult
            {
                CategoryId = Id,
                CategoryName = Name,
                Description = Description,
                EstimatedSize = ScanBytes,
                FileCount = ScanFiles,
                Risk = RiskLevel,
                IsSelected = RiskLevel == RiskLevel.Low
            });

            public Task<CleaningResult> CleanAsync(CancellationToken ct)
            {
                CleanExecuted = true;
                return Task.FromResult(new CleaningResult
                {
                    CategoryId = Id,
                    CategoryName = Name,
                    Success = true,
                    PostVerified = true,
                    BytesRecovered = ScanBytes,
                    FilesDeleted = ScanFiles,
                    StatusMessage = $"Cleaned {ScanFiles} files"
                });
            }
        }

        // 1. Value Converter Tests
        [Fact]
        public void AllConverters_ReturnExpectedTypesAndValues()
        {
            var boolVis = new BoolToVisibilityConverter();
            Assert.Equal(Visibility.Visible, boolVis.Convert(true, typeof(Visibility), null!, CultureInfo.InvariantCulture));
            Assert.Equal(Visibility.Collapsed, boolVis.Convert(false, typeof(Visibility), null!, CultureInfo.InvariantCulture));

            var invVis = new InverseBoolToVisibilityConverter();
            Assert.Equal(Visibility.Collapsed, invVis.Convert(true, typeof(Visibility), null!, CultureInfo.InvariantCulture));
            Assert.Equal(Visibility.Visible, invVis.Convert(false, typeof(Visibility), null!, CultureInfo.InvariantCulture));

            var strVis = new NonEmptyStringToVisibilityConverter();
            Assert.Equal(Visibility.Visible, strVis.Convert("Done", typeof(Visibility), null!, CultureInfo.InvariantCulture));
            Assert.Equal(Visibility.Collapsed, strVis.Convert("", typeof(Visibility), null!, CultureInfo.InvariantCulture));
            Assert.Equal(Visibility.Collapsed, strVis.Convert("   ", typeof(Visibility), null!, CultureInfo.InvariantCulture));

            var zeroVis = new ZeroCountToVisibilityConverter();
            Assert.Equal(Visibility.Visible, zeroVis.Convert(0, typeof(Visibility), null!, CultureInfo.InvariantCulture));
            Assert.Equal(Visibility.Collapsed, zeroVis.Convert(2, typeof(Visibility), null!, CultureInfo.InvariantCulture));

            var profConv = new ProfileEnumEqualsConverter();
            Assert.Equal(true, profConv.Convert(CleaningProfileType.Deep, typeof(bool), "Deep", CultureInfo.InvariantCulture));
            Assert.Equal(false, profConv.Convert(CleaningProfileType.Safe, typeof(bool), "Deep", CultureInfo.InvariantCulture));
            Assert.Equal(CleaningProfileType.Custom, profConv.ConvertBack(true, typeof(CleaningProfileType), "Custom", CultureInfo.InvariantCulture));
        }

        // 2. CleanerViewModel: ScanResult INPC, totals, confirmations, SkipHighRisk, KeepHistory
        [Fact]
        public async Task CleanerViewModel_UpdatesTotalsOnSelection_EnforcesConfirmationsAndHistorySetting()
        {
            using var temp = new TempTestDirectory("vm_cleaner");
            var logger = new LoggingService(temp.RootPath);
            var history = new CleaningHistoryService(temp.RootPath, logger);
            var confirm = new FakeConfirmationService { NextConfirmResult = false };
            var settings = new AppSettings
            {
                DefaultProfile = CleaningProfileType.Safe,
                ConfirmMediumRiskTasks = true,
                SkipHighRiskTasks = true,
                KeepCleaningHistory = true
            };

            var lowRule = new StubRule { Id = "low", Name = "Low Rule", RiskLevel = RiskLevel.Low, ScanBytes = 1024, ScanFiles = 2 };
            var medRule = new StubRule { Id = "med", Name = "Med Rule", RiskLevel = RiskLevel.Medium, ScanBytes = 4096, ScanFiles = 4 };
            var highRule = new StubRule { Id = "high", Name = "High Rule", RiskLevel = RiskLevel.High, ScanBytes = 8192, ScanFiles = 5 };

            var vm = new CleanerViewModel(
                settings, logger, history, confirm,
                rulesFactoryOverride: () => new ICleaningRule[] { lowRule, medRule, highRule });

            await vm.RunScanCommandAsync();

            Assert.True(vm.HasScanResults);
            Assert.Equal(3, vm.ScanResults.Count);
            // Safe profile selects only Low risk initially
            Assert.Equal("1.00 KB", vm.TotalFoundSize);
            Assert.Equal("2 files", vm.TotalFoundFiles);
            Assert.True(vm.CanClean);

            // Toggling ScanResult.IsSelected directly MUST recalculate totals via INotifyPropertyChanged!
            vm.ScanResults[1].IsSelected = true;
            Assert.Equal("5.00 KB", vm.TotalFoundSize);
            Assert.Equal("6 files", vm.TotalFoundFiles);

            // User declines Medium-risk confirmation -> neither rule executes!
            await vm.RunCleanCommandAsync();
            Assert.Single(confirm.ConfirmCalls);
            Assert.False(lowRule.CleanExecuted);
            Assert.False(medRule.CleanExecuted);

            // Select High-risk too and approve confirmation -> SkipHighRisk skips highRule, executes low & med
            vm.ScanResults[2].IsSelected = true;
            confirm.NextConfirmResult = true;
            await vm.RunCleanCommandAsync();

            Assert.True(lowRule.CleanExecuted);
            Assert.True(medRule.CleanExecuted);
            Assert.False(highRule.CleanExecuted); // Skipped per SkipHighRiskTasks!
            Assert.True(vm.ShowReport);
            Assert.Equal(6, vm.FilesDeleted);
            Assert.NotEmpty(vm.LogMessages);

            // Verify history persisted
            var savedSessions = await history.LoadAsync();
            Assert.Single(savedSessions);
            Assert.Equal(5120, savedSessions[0].TotalBytesRecovered);
        }

        // 3. BrowserCleanerViewModel end-to-end isolated clean
        [Fact]
        public async Task BrowserCleanerViewModel_ScansAndCleansSelectedBrowsersOnly()
        {
            using var fakeLocal = new TempTestDirectory("vm_browser_local");
            using var fakeRoaming = new TempTestDirectory("vm_browser_roaming");
            using var appData = new TempTestDirectory("vm_browser_appdata");

            string chromeCache = fakeLocal.CreateFile(@"Google\Chrome\User Data\Default\Cache\c1.bin", 2048);
            string edgeCache = fakeLocal.CreateFile(@"Microsoft\Edge\User Data\Default\Cache\e1.bin", 4096);
            string chromePasswords = fakeLocal.CreateFile(@"Google\Chrome\User Data\Default\Login Data", 1000);

            var detector = new BrowserDetectionService(fakeLocal.RootPath, fakeRoaming.RootPath, _ => false);
            var logger = new LoggingService(appData.RootPath);
            var history = new CleaningHistoryService(appData.RootPath, logger);
            var confirm = new FakeConfirmationService { NextConfirmResult = true };

            var vm = new BrowserCleanerViewModel(new AppSettings(), logger, history, confirm, detector, autoRefresh: false);
            await vm.ExecuteRefreshAsync();

            Assert.Equal(2, vm.Browsers.Count);
            // Unselect Edge, keep Chrome selected
            vm.Browsers.Single(b => b.Name == "Microsoft Edge").IsSelected = false;

            await vm.ExecuteCleanAsync();

            Assert.False(File.Exists(chromeCache));
            Assert.True(File.Exists(edgeCache));        // Unselected browser NOT touched
            Assert.True(File.Exists(chromePasswords));  // Passwords NEVER touched
            Assert.Equal("2.00 KB", vm.SpaceRecovered);
        }

        // 4. AdvancedToolsViewModel: Hibernation, Pagefile, Shadow Copies gating, Disk Cleanup
        [Fact]
        public async Task AdvancedToolsViewModel_LoadsLiveStatusAndEnforcesConfirmationsAndGating()
        {
            using var temp = new TempTestDirectory("vm_adv");
            var logger = new LoggingService(temp.RootPath);
            var settings = new AppSettings { EnableAdvancedTools = false };
            var runner = new FakeProcessRunner();
            var sysInfo = new FakeSysInfo();
            var confirm = new FakeConfirmationService { NextConfirmResult = false };
            var maint = new SystemMaintenanceService(runner, sysInfo);

            var vm = new AdvancedToolsViewModel(settings, logger, maint, confirm, runner);

            Assert.True(vm.HibernationEnabled);
            Assert.Contains("Enabled", vm.HibernationStatusText);
            Assert.Contains("System-managed", vm.PagefileStatusText);

            // Shadow Copy deletion locked when EnableAdvancedTools == false
            await ((AsyncRelayCommand)vm.DeleteOldestShadowCopyCommand).ExecuteAsync();
            Assert.Empty(runner.RunCalls);
            Assert.Contains("Enable Advanced Tools", vm.AdvancedStatus);

            // Unlock EnableAdvancedTools, confirm=true -> executes vssadmin /oldest
            settings.EnableAdvancedTools = true;
            confirm.NextConfirmResult = true;
            await ((AsyncRelayCommand)vm.DeleteOldestShadowCopyCommand).ExecuteAsync();
            Assert.Contains(runner.RunCalls, c => c.Exe == "vssadmin" && c.Args.Contains("/oldest"));

            // Disable hibernation declined -> does not invoke powercfg
            confirm.NextConfirmResult = false;
            runner.RunCalls.Clear();
            await ((AsyncRelayCommand)vm.DisableHibernationCommand).ExecuteAsync();
            Assert.Empty(runner.RunCalls);
        }

        // 5. SettingsViewModel + HistoryViewModel + AppViewModel full coordination
        [Fact]
        public async Task AppViewModel_CoordinatesSettingsHistoryAndDashboard()
        {
            using var temp = new TempTestDirectory("vm_app");
            var logger = new LoggingService(temp.RootPath, detailedLogs: false);
            var confirm = new FakeConfirmationService { NextConfirmResult = true };
            var settings = new AppSettings { DefaultProfile = CleaningProfileType.Safe };

            var appVm = new AppViewModel(settings, logger, temp.RootPath, confirm, new FakeSysInfo(), new FakeProcessRunner());

            // Navigation switches ActiveNav & CurrentPage
            appVm.NavCommand.Execute("Cleaner");
            Assert.Equal("Cleaner", appVm.ActiveNav);
            Assert.Same(appVm.Cleaner, appVm.CurrentPage);

            appVm.NavCommand.Execute("Settings");
            Assert.Equal("Settings", appVm.ActiveNav);
            Assert.Same(appVm.Settings, appVm.CurrentPage);

            // Strongly-typed enum array for SettingsView ComboBox
            Assert.Contains(CleaningProfileType.Safe, appVm.Settings.Profiles);
            Assert.Contains(CleaningProfileType.Deep, appVm.Settings.Profiles);
            Assert.Contains(CleaningProfileType.Custom, appVm.Settings.Profiles);

            // Update settings & save -> propagates DetailedLogs and DefaultProfile immediately
            appVm.Settings.Settings.EnableDetailedLogs = true;
            appVm.Settings.Settings.DefaultProfile = CleaningProfileType.Deep;
            appVm.Settings.NewExclusion = @"C:\KeepMe";
            appVm.Settings.AddFolderExclusionCommand.Execute(null);
            appVm.Settings.NewExtensionExclusion = "*.keep";
            appVm.Settings.AddExtensionExclusionCommand.Execute(null);
            await appVm.Settings.SaveSettingsAsync();

            Assert.True(logger.DetailedLogs);
            Assert.Equal(CleaningProfileType.Deep, appVm.Cleaner.SelectedProfile);
            Assert.Contains("Settings saved", appVm.Settings.SaveStatus);

            // History export report test
            string reportFile = Path.Combine(temp.RootPath, "report.txt");
            await appVm.History.ExportReportAsync(reportFile, new CleaningSession
            {
                StartTime = DateTime.Now.AddSeconds(-10),
                EndTime = DateTime.Now,
                Profile = "Safe",
                TotalBytesRecovered = 4096,
                TotalFilesDeleted = 2,
                TasksPerformed = new List<string> { "User Temp Files" }
            });
            Assert.True(File.Exists(reportFile));
            Assert.Contains("4.00 KB", File.ReadAllText(reportFile));
        }

        // 6. MainViewModel (legacy sequential facade) headless execution & summary verification
        [Fact]
        public async Task MainViewModel_ExecutesSafelyWithFakeDependenciesAndProducesSummary()
        {
            var reporterLogs = new List<string>();
            var runner = new FakeProcessRunner();
            var sysInfo = new FakeSysInfo();
            var fakeRecycle = new EmptyRecycleBinFake();
            var emptyBrowserDetector = new BrowserDetectionService(
                Path.Combine(Path.GetTempPath(), $"empty_local_{Guid.NewGuid():N}"),
                Path.Combine(Path.GetTempPath(), $"empty_roam_{Guid.NewGuid():N}"),
                _ => false);

            var vm = new MainViewModel();
            var fakeService = new CleanerService(vm, new AppSettings
            {
                // Exclude real user/windows folders during headless MainViewModel test so real system dirs are NEVER mutated!
                ExcludedFolders = new List<string>
                {
                    Path.GetTempPath(),
                    Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "Temp"),
                    Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "SoftwareDistribution"),
                    Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "ServiceProfiles"),
                    Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), @"Microsoft\Windows\WER"),
                    Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), @"Microsoft\Windows\WER"),
                    Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), @"Microsoft\Windows\Explorer"),
                    Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), @"Microsoft\Windows\INetCache")
                }
            },
            recycleBinApi: fakeRecycle,
            processRunner: runner,
            systemInfo: sysInfo,
            browserDetection: emptyBrowserDetector);

            var safeVm = new MainViewModel(fakeService);
            await safeVm.ExecuteStartCommandAsync();

            Assert.False(safeVm.IsCleaningInProgress);
            Assert.True(safeVm.ShowSummary);
            Assert.Equal(100, safeVm.ProgressPercentage);
            Assert.Equal("Cleaning Complete", safeVm.CurrentStatus);
            Assert.NotEmpty(safeVm.LogMessages);
        }

        private sealed class EmptyRecycleBinFake : IRecycleBinApi
        {
            public IReadOnlyList<string> GetSupportedDriveRoots() => Array.Empty<string>();
            public RecycleBinDriveQuery QueryDrive(string? driveRoot) => new(driveRoot ?? "", 0, 0, true, null);
            public RecycleBinEmptyResult EmptyDrive(string? driveRoot) => new(true, 0, null);
        }

        // 7. Real WPF STA Thread Instantiation of ALL Views & MainWindow (0 XAML / StaticResource errors!)
        [Fact]
        public void WpfViews_AllViewsAndMainWindow_InstantiateAndMeasureWithoutErrors()
        {
            Exception? threadException = null;

            var thread = new Thread(() =>
            {
                using var temp = new TempTestDirectory("wpf_sta");
                try
                {
                    // Ensure App.xaml resources (DarkTheme + Global Converters) are loaded cleanly
                    if (Application.Current == null)
                    {
                        var app = new App();
                        app.InitializeComponent();
                    }

                    var logger = new LoggingService(temp.RootPath);
                    var settings = new AppSettings();
                    var appVm = new AppViewModel(settings, logger, temp.RootPath, new FakeConfirmationService(), new FakeSysInfo(), new FakeProcessRunner());

                    var views = new FrameworkElement[]
                    {
                        new DashboardView      { DataContext = appVm.Dashboard },
                        new CleanerView        { DataContext = appVm.Cleaner },
                        new BrowserCleanerView { DataContext = appVm.BrowserCleaner },
                        new AdvancedToolsView  { DataContext = appVm.AdvancedTools },
                        new HistoryView        { DataContext = appVm.History },
                        new SettingsView       { DataContext = appVm.Settings },
                    };

                    foreach (var v in views)
                    {
                        v.Measure(new Size(900, 650));
                        v.Arrange(new Rect(0, 0, 900, 650));
                    }

                    var window = new MainWindow(appVm);
                    window.Measure(new Size(1120, 740));
                    window.Close();

                    ThemeManager.ApplyTheme("Light");
                    ThemeManager.ApplyTheme("Dark");
                }
                catch (Exception ex)
                {
                    threadException = ex;
                }
                finally
                {
                    System.Windows.Threading.Dispatcher.CurrentDispatcher.InvokeShutdown();
                }
            });

            thread.SetApartmentState(ApartmentState.STA);
            thread.Start();
            bool completed = thread.Join(TimeSpan.FromSeconds(25));
            Assert.True(completed, "WPF STA view instantiation thread timed out.");
            Assert.Null(threadException);
        }
    }
}
