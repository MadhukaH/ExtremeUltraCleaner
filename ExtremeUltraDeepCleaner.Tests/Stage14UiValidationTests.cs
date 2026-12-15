using ExtremeUltraDeepCleaner.CleaningRules;
using ExtremeUltraDeepCleaner.Helpers;
using ExtremeUltraDeepCleaner.Interfaces;
using ExtremeUltraDeepCleaner.Models;
using ExtremeUltraDeepCleaner.Services;
using ExtremeUltraDeepCleaner.ViewModels;
using ExtremeUltraDeepCleaner.Views;
using System.IO;
using System.Windows;
using System.Windows.Media;

namespace ExtremeUltraDeepCleaner.Tests
{
    [Collection("WpfStaUi")]
    public class Stage14UiValidationTests
    {
        private sealed class ApproveAllConfirmation : IConfirmationService
        {
            public int ConfirmCount { get; private set; }
            public bool Confirm(string title, string message, bool isDangerous = false)
            {
                ConfirmCount++;
                return true;
            }
            public void ShowInfo(string title, string message) { }
            public void ShowWarning(string title, string message) { }
            public void ShowError(string title, string message) { }
        }

        // Complete E2E User Workflow: Launch → Scan → Review → Select → Confirm → Clean → Results → History → Export → Dashboard
        [Fact]
        public async Task EndToEndUserWorkflow_LaunchScanSelectConfirmCleanHistoryExport_SucceedsCompletely()
        {
            using var appData = new TempTestDirectory("e2e_appdata");
            using var targetDir = new TempTestDirectory("e2e_target");
            targetDir.CreateFile("junk1.tmp", 4096);
            targetDir.CreateFile("junk2.tmp", 2048);

            var logger = new LoggingService(Path.Combine(appData.RootPath, "Logs"), detailedLogs: true);
            var settings = new AppSettings
            {
                DefaultProfile = CleaningProfileType.Deep,
                ConfirmMediumRiskTasks = true,
                KeepCleaningHistory = true
            };
            var confirm = new ApproveAllConfirmation();
            var historySvc = new CleaningHistoryService(appData.RootPath, logger);
            var validator = new SafePathValidator(settings);

            var dashboard = new DashboardViewModel(historySvc);
            var history = new HistoryViewModel(historySvc, confirm);
            var cleaner = new CleanerViewModel(
                settings,
                logger,
                historySvc,
                confirm,
                rulesFactoryOverride: () => new ICleaningRule[]
                {
                    new UserTempCleaningRule(validator, targetDir.RootPath),
                    new PrefetchCleaningRule(validator, targetDir.RootPath) // Medium risk triggers confirmation
                });

            cleaner.ScanCompleted += (bytes, files) => dashboard.UpdateJunkFound(bytes, files);
            cleaner.CleaningCompleted += () =>
            {
                _ = dashboard.LoadStatsAsync();
                _ = history.RefreshAsync();
            };

            // 1. Scan
            await cleaner.RunScanCommandAsync();
            Assert.True(cleaner.HasScanResults);
            Assert.Equal("Junk Found", dashboard.SystemStatus);
            Assert.Contains("6.00 KB", dashboard.JunkFound);

            // 2. Review & Select both (Low + Medium)
            foreach (var r in cleaner.ScanResults) r.IsSelected = true;
            Assert.True(cleaner.CanClean);

            // 3. Confirm & Clean
            await cleaner.RunCleanCommandAsync();
            Assert.True(confirm.ConfirmCount >= 1); // Confirmation dialog was triggered for Medium risk
            Assert.True(cleaner.ShowReport);
            Assert.Equal(2, cleaner.FilesDeleted);
            Assert.Equal("6.00 KB", cleaner.SpaceRecovered);
            Assert.NotEmpty(cleaner.LogMessages);

            // 4. History updated & Report Export works
            await history.RefreshAsync();
            Assert.Single(history.Sessions);
            Assert.Equal(6144, history.Sessions[0].TotalBytesRecovered);

            string exportPath = Path.Combine(appData.RootPath, "E2E_Export.txt");
            await history.ExportReportAsync(exportPath, history.Sessions[0]);
            Assert.True(File.Exists(exportPath));
            string exportedText = await File.ReadAllTextAsync(exportPath);
            Assert.Contains("6.00 KB", exportedText);
            Assert.Contains("User Temp Files", exportedText);

            // 5. Dashboard lifetime stats updated
            await dashboard.LoadStatsAsync();
            Assert.Equal(1, dashboard.TotalSessions);
            Assert.Equal("6.00 KB", dashboard.TotalRecovered);
        }

        // Multi-Resolution (1280x720 to 3840x2160) × Multi-DPI (100% to 200%) × Dark & Light Theme STA Layout Verification
        [Fact]
        public void UiLayout_AllResolutionsAndDpiScalesAndThemes_FitCleanlyWithoutOverflowOrExceptions()
        {
            var resolutions = new (int W, int H)[]
            {
                (1280, 720),
                (1366, 768),
                (1920, 1080),
                (2560, 1440),
                (3840, 2160)
            };

            double[] dpiScales = { 1.0, 1.25, 1.5, 1.75, 2.0 };
            Exception? threadException = null;

            var thread = new Thread(() =>
            {
                using var temp = new TempTestDirectory("ui_dpi");
                try
                {
                    if (Application.Current == null)
                    {
                        var app = new App();
                        app.InitializeComponent();
                    }

                    var logger = new LoggingService(temp.RootPath);
                    var appVm = new AppViewModel(new AppSettings(), logger, temp.RootPath);

                    // Populate sample state so non-empty templates are also laid out
                    appVm.Cleaner.ScanResults.Add(new ScanResult
                    {
                        CategoryId = "user-temp",
                        CategoryName = "User Temp Files",
                        Description = "Temporary files in user profile temp folder.",
                        EstimatedSize = 10485760,
                        FileCount = 42,
                        Risk = RiskLevel.Low,
                        IsSelected = true,
                        StatusNote = "Sample status note for layout check"
                    });
                    appVm.Cleaner.HasScanResults = true;
                    appVm.Cleaner.ShowReport = true;
                    appVm.AdvancedTools.AdvancedStatus = "Status banner visible check";

                    var views = new FrameworkElement[]
                    {
                        new DashboardView      { DataContext = appVm.Dashboard },
                        new CleanerView        { DataContext = appVm.Cleaner },
                        new BrowserCleanerView { DataContext = appVm.BrowserCleaner },
                        new AdvancedToolsView  { DataContext = appVm.AdvancedTools },
                        new HistoryView        { DataContext = appVm.History },
                        new SettingsView       { DataContext = appVm.Settings }
                    };

                    var window = new MainWindow(appVm);

                    foreach (var theme in new[] { "Dark", "Light" })
                    {
                        ThemeManager.ApplyTheme(theme);

                        // Verify palette actually switched on Application resources, live MainWindow RootBorder, and navigated views
                        var bgBrush = Application.Current?.FindResource("BackgroundBrush") as SolidColorBrush;
                        Assert.NotNull(bgBrush);
                        var rootBorder = window.FindName("RootBorder") as System.Windows.Controls.Border;
                        Assert.NotNull(rootBorder);
                        var rootBg = rootBorder!.Background as SolidColorBrush;
                        Assert.NotNull(rootBg);
                        var freshDash = new DashboardView { DataContext = appVm.Dashboard };
                        var dashBg = freshDash.Background as SolidColorBrush;
                        Assert.NotNull(dashBg);
                        if (theme == "Light")
                        {
                            Assert.True(bgBrush!.Color.R > 200, "Light theme resource BackgroundBrush should be light.");
                            Assert.True(rootBg!.Color.R > 200, "Live MainWindow RootBorder should switch to light via DynamicResource.");
                            Assert.True(dashBg!.Color.R > 200, "Navigated DashboardView background should be light.");
                        }
                        else
                        {
                            Assert.True(bgBrush!.Color.R < 30, "Dark theme resource BackgroundBrush should be dark.");
                            Assert.True(rootBg!.Color.R < 30, "Live MainWindow RootBorder should switch to dark via DynamicResource.");
                            Assert.True(dashBg!.Color.R < 30, "Navigated DashboardView background should be dark.");
                        }

                        foreach (var (physW, physH) in resolutions)
                        {
                            foreach (double scale in dpiScales)
                            {
                                // Logical WPF DIPs accounting for typical 40px taskbar
                                double workW = physW / scale;
                                double workH = Math.Max(300, (physH - 40) / scale);

                                window.Width = 1040;
                                window.Height = 660;
                                window.MinWidth = 720;
                                window.MinHeight = 480;
                                window.ApplyWorkAreaConstraints(new Rect(0, 0, workW, workH));

                                Assert.True(window.Width <= workW + 1, $"Window width {window.Width} exceeded workArea {workW} at {physW}x{physH}@{scale * 100}%");
                                Assert.True(window.Height <= workH + 1, $"Window height {window.Height} exceeded workArea {workH} at {physW}x{physH}@{scale * 100}%");

                                double contentW = Math.Max(320, window.Width - 200);
                                double contentH = Math.Max(260, window.Height - 40);

                                foreach (var view in views)
                                {
                                    view.Measure(new Size(contentW, contentH));
                                    view.Arrange(new Rect(0, 0, contentW, contentH));
                                    Assert.False(double.IsNaN(view.DesiredSize.Width));
                                    Assert.False(double.IsNaN(view.DesiredSize.Height));
                                }
                            }
                        }
                    }

                    // Restore Dark theme cleanly
                    ThemeManager.ApplyTheme("Dark");
                    window.Close();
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
            bool finished = thread.Join(TimeSpan.FromSeconds(30));
            Assert.True(finished, "UI layout validation thread timed out.");
            Assert.Null(threadException);
        }
    }
}
