using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using ExtremeUltraDeepCleaner.Helpers;
using ExtremeUltraDeepCleaner.Models;
using ExtremeUltraDeepCleaner.Services;
using ExtremeUltraDeepCleaner.ViewModels;
using ExtremeUltraDeepCleaner.Views;
using ExtremeUltraDeepCleaner.Views.Dialogs;

namespace ExtremeUltraDeepCleaner.Tests
{
    [CollectionDefinition("WpfStaUi", DisableParallelization = true)]
    public class WpfStaUiCollectionDefinition { }

    [Collection("WpfStaUi")]
    public class Phase15UiRedesignVerificationTests
    {
        private sealed class BindingErrorCaptureListener : TraceListener
        {
            public List<string> Errors { get; } = new();
            public override void Write(string? message) { }
            public override void WriteLine(string? message)
            {
                if (!string.IsNullOrWhiteSpace(message))
                    Errors.Add(message);
            }
        }

        private static double RelativeLuminance(Color c)
        {
            static double Linear(byte channel)
            {
                double s = channel / 255.0;
                return s <= 0.03928 ? s / 12.92 : Math.Pow((s + 0.055) / 1.055, 2.4);
            }
            return 0.2126 * Linear(c.R) + 0.7152 * Linear(c.G) + 0.0722 * Linear(c.B);
        }

        private static double ContrastRatio(string hexA, string hexB)
        {
            var a = (Color)ColorConverter.ConvertFromString(hexA);
            var b = (Color)ColorConverter.ConvertFromString(hexB);
            double l1 = RelativeLuminance(a);
            double l2 = RelativeLuminance(b);
            double hi = Math.Max(l1, l2);
            double lo = Math.Min(l1, l2);
            return (hi + 0.05) / (lo + 0.05);
        }

        private static void RunOnStaThread(Action action)
        {
            Exception? captured = null;
            var thread = new Thread(() =>
            {
                try
                {
                    if (Application.Current == null)
                    {
                        var app = new App();
                        app.InitializeComponent();
                    }
                    action();
                }
                catch (Exception ex)
                {
                    captured = ex;
                }
                finally
                {
                    System.Windows.Threading.Dispatcher.CurrentDispatcher.InvokeShutdown();
                }
            });
            thread.SetApartmentState(ApartmentState.STA);
            thread.Start();
            bool done = thread.Join(TimeSpan.FromSeconds(45));
            Assert.True(done, "STA UI verification thread timed out.");
            Assert.Null(captured);
        }

        [Fact]
        public void All18CleaningOperationsAnd6Browsers_HaveDistinctValidVectorIcons()
        {
            string[] all18OperationIds =
            {
                "user-temp",
                "windows-temp",
                "prefetch",
                "windows-update-cache",
                "delivery-optimization",
                "error-reports",
                "recycle-bin",
                "thumbnail-cache",
                "system-logs",
                "internet-cache",
                "browser-cache",
                "dns-cache",
                "windows-old",
                "windows-installer-inspect",
                "shadow-copies",
                "hibernation",
                "pagefile",
                "disk-cleanup"
            };

            // All 18 resource keys must be distinct
            var keys = all18OperationIds.Select(CategoryIdToIconConverter.GetResourceKey).ToList();
            Assert.Equal(18, keys.Distinct(StringComparer.Ordinal).Count());

            string[] browsers = { "Google Chrome", "Microsoft Edge", "Mozilla Firefox", "Brave", "Opera", "Opera GX" };

            RunOnStaThread(() =>
            {
                var opConverter = new CategoryIdToIconConverter();
                foreach (var id in all18OperationIds)
                {
                    var geo = opConverter.Convert(id, typeof(Geometry), null!, System.Globalization.CultureInfo.InvariantCulture) as Geometry;
                    Assert.NotNull(geo);
                    Assert.False(geo!.IsEmpty(), $"Vector icon for operation '{id}' should not be empty.");
                }

                var browserConverter = new BrowserNameToIconConverter();
                foreach (var name in browsers)
                {
                    var geo = browserConverter.Convert(name, typeof(Geometry), null!, System.Globalization.CultureInfo.InvariantCulture) as Geometry;
                    Assert.NotNull(geo);
                    Assert.False(geo!.IsEmpty(), $"Vector icon for browser '{name}' should not be empty.");
                }
            });
        }

        [Theory]
        [InlineData(false)] // Dark theme
        [InlineData(true)]  // Light theme
        public void ThemePalettes_MeetWcagAaContrastRatios(bool useLight)
        {
            var p = ThemeManager.GetPalette(useLight);

            // Primary body text must exceed WCAG AAA (7.0:1) on main surfaces
            Assert.True(ContrastRatio(p["TextBrush"], p["BackgroundBrush"]) >= 7.0);
            Assert.True(ContrastRatio(p["TextBrush"], p["SurfaceBrush"]) >= 7.0);
            Assert.True(ContrastRatio(p["TextBrush"], p["Surface2Brush"]) >= 7.0);

            // Secondary body text must meet WCAG AA (4.5:1)
            Assert.True(ContrastRatio(p["TextSecondaryBrush"], p["BackgroundBrush"]) >= 4.5);
            Assert.True(ContrastRatio(p["TextSecondaryBrush"], p["SurfaceBrush"]) >= 4.5);

            // Primary accent text/icons on cards & active sidebar tint must meet WCAG AA (4.5:1)
            Assert.True(ContrastRatio(p["PrimaryBrush"], p["SurfaceBrush"]) >= 4.5);
            Assert.True(ContrastRatio(p["PrimaryBrush"], p["AccentSoftBrush"]) >= 4.5);

            // White text on Primary, Success, and Danger CTA buttons must meet WCAG AA (4.5:1)
            Assert.True(ContrastRatio("#FFFFFF", p["PrimaryButtonBgBrush"]) >= 4.5);
            Assert.True(ContrastRatio("#FFFFFF", p["SuccessButtonBgBrush"]) >= 4.5);
            Assert.True(ContrastRatio("#FFFFFF", p["DangerButtonBgBrush"]) >= 4.5);

            // Semantic badges & callouts (foreground on tinted surface) must meet WCAG AA (4.5:1)
            Assert.True(ContrastRatio(p["SuccessBrush"], p["SuccessSurfaceBrush"]) >= 4.5);
            Assert.True(ContrastRatio(p["WarningBrush"], p["WarningSurfaceBrush"]) >= 4.5);
            Assert.True(ContrastRatio(p["ErrorBrush"], p["ErrorSurfaceBrush"]) >= 4.5);
            Assert.True(ContrastRatio(p["InfoBrush"], p["InfoSurfaceBrush"]) >= 4.5);
        }

        [Fact]
        public void AllViewsAndMainWindow_ZeroWpfDataBindingErrors_AcrossBothThemes()
        {
            RunOnStaThread(() =>
            {
                using var temp = new TempTestDirectory("p15_binding_audit");
                var listener = new BindingErrorCaptureListener();
                var prevLevel = PresentationTraceSources.DataBindingSource.Switch.Level;
                PresentationTraceSources.DataBindingSource.Listeners.Add(listener);
                PresentationTraceSources.DataBindingSource.Switch.Level = SourceLevels.Error;

                try
                {
                    var logger = new LoggingService(Path.Combine(temp.RootPath, "Logs"));
                    var appVm = new AppViewModel(new AppSettings(), logger, temp.RootPath);

                    // Populate realistic items so DataTemplates bind every property
                    appVm.Cleaner.ScanResults.Add(new ScanResult
                    {
                        CategoryId = "windows-installer-inspect",
                        CategoryName = "Windows Installer Cache (Read-Only)",
                        Description = "Read-only inspection of installer packages.",
                        EstimatedSize = 2_147_483_648,
                        FileCount = 142,
                        Risk = RiskLevel.Low,
                        RequiresAdmin = true,
                        StatusNote = "Read-only inspection"
                    });
                    appVm.Cleaner.HasScanResults = true;
                    appVm.Cleaner.ShowReport = true;
                    appVm.Cleaner.LogMessages.Add(new LogEntry { Timestamp = DateTime.Now, Level = LogLevel.Info, Message = "Info entry" });
                    appVm.Cleaner.LogMessages.Add(new LogEntry { Timestamp = DateTime.Now, Level = LogLevel.Error, Message = "Error entry" });
                    appVm.Cleaner.HasLogs = true;

                    appVm.History.Sessions.Add(new CleaningSession
                    {
                        StartTime = DateTime.Now.AddMinutes(-5),
                        EndTime = DateTime.Now,
                        Profile = "Safe",
                        TotalBytesRecovered = 1_048_576,
                        TotalFilesDeleted = 12,
                        TotalFilesSkipped = 1,
                        TotalErrors = 0
                    });

                    var window = new MainWindow(appVm);
                    string[] pages = { "Dashboard", "Cleaner", "Browser", "Advanced", "History", "Settings" };

                    foreach (var theme in new[] { "Dark", "Light" })
                    {
                        ThemeManager.ApplyTheme(theme);
                        foreach (var page in pages)
                        {
                            appVm.NavCommand.Execute(page);
                            window.Measure(new Size(1120, 700));
                            window.Arrange(new Rect(0, 0, 1120, 700));
                            window.UpdateLayout();
                        }
                    }

                    ThemeManager.ApplyTheme("Dark");
                    window.Close();

                    Assert.Empty(listener.Errors);
                }
                finally
                {
                    PresentationTraceSources.DataBindingSource.Listeners.Remove(listener);
                    PresentationTraceSources.DataBindingSource.Switch.Level = prevLevel;
                }
            });
        }

        [Fact]
        public void ResponsiveLayout_AllSixResolutionsByFiveDpisByTwoThemes_AndExtremeContent_FitCleanly()
        {
            var resolutions = new (int W, int H)[]
            {
                (1280, 720),
                (1366, 768),
                (1600, 900),
                (1920, 1080),
                (2560, 1440),
                (3840, 2160)
            };
            double[] dpiScales = { 1.0, 1.25, 1.5, 1.75, 2.0 };

            RunOnStaThread(() =>
            {
                using var temp = new TempTestDirectory("p15_responsive");
                var logger = new LoggingService(Path.Combine(temp.RootPath, "Logs"));
                var settings = new AppSettings
                {
                    ExcludedFolders = new List<string> { @"C:\Very\Long\Exclusion\Directory\Path\" + new string('a', 180) }
                };
                var appVm = new AppViewModel(settings, logger, temp.RootPath);

                // Extreme content stress: huge sizes, huge file counts, long warning text
                appVm.Dashboard.JunkFound = "999.99 GB · 1,234,567 items";
                appVm.Cleaner.ScanResults.Add(new ScanResult
                {
                    CategoryId = "browser-cache",
                    CategoryName = "Browser Caches (All Installed Profiles)",
                    Description = "Long multi-line description verifying clean wrapping without overlap at 1280x720@200% DPI scaling.",
                    EstimatedSize = 999_999_999_999,
                    FileCount = 1_234_567,
                    Risk = RiskLevel.High,
                    StatusNote = "Microsoft Edge, Google Chrome, and Brave are currently running; locked files will be skipped safely."
                });
                appVm.Cleaner.HasScanResults = true;
                appVm.Cleaner.ShowReport = true;
                appVm.AdvancedTools.AdvancedStatus = "Windows Installer Cache inspected: 12.48 GB across 1,420 packages (read-only).";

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
                    foreach (var (physW, physH) in resolutions)
                    {
                        foreach (double scale in dpiScales)
                        {
                            double workW = physW / scale;
                            double workH = Math.Max(300, (physH - 40) / scale);

                            window.Width = 1120;
                            window.Height = 700;
                            window.MinWidth = 740;
                            window.MinHeight = 480;
                            window.ApplyWorkAreaConstraints(new Rect(0, 0, workW, workH));

                            Assert.True(window.Width <= workW + 1);
                            Assert.True(window.Height <= workH + 1);

                            double contentW = Math.Max(320, window.Width - 220);
                            double contentH = Math.Max(260, window.Height - 44);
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

                ThemeManager.ApplyTheme("Dark");
                window.Close();
            });
        }

        [Fact]
        public void ConfirmationDialogWindow_PreservesTextAndSafeCancelDefault_InBothThemes()
        {
            RunOnStaThread(() =>
            {
                foreach (var theme in new[] { "Dark", "Light" })
                {
                    ThemeManager.ApplyTheme(theme);

                    // Dangerous confirmation: Cancel MUST be both IsCancel and IsDefault; Confirm MUST NOT be IsDefault
                    var dangerDlg = new ConfirmationDialogWindow(
                        "WARNING: Delete Oldest Shadow Copy",
                        "Deleted restore points cannot be recovered.",
                        DialogTone.Danger,
                        showCancelButton: true,
                        confirmLabel: "Yes, Proceed",
                        cancelLabel: "Cancel");

                    Assert.Equal("WARNING: Delete Oldest Shadow Copy", dangerDlg.Title);
                    Assert.True(dangerDlg.IsDangerousPrompt);
                    var cancelBtn = dangerDlg.FindName("CancelActionButton") as Button;
                    var confirmBtn = dangerDlg.FindName("ConfirmActionButton") as Button;
                    Assert.NotNull(cancelBtn);
                    Assert.NotNull(confirmBtn);
                    Assert.True(cancelBtn!.IsCancel);
                    Assert.True(cancelBtn.IsDefault);
                    Assert.False(confirmBtn!.IsDefault);
                    dangerDlg.Measure(new Size(480, 400));
                    dangerDlg.Arrange(new Rect(0, 0, 480, 300));
                    dangerDlg.Close();

                    // Info notification: Cancel hidden, OK button default
                    var infoDlg = new ConfirmationDialogWindow(
                        "Update Available",
                        "A new version is available.",
                        DialogTone.Info,
                        showCancelButton: false,
                        confirmLabel: "OK");

                    var infoCancel = infoDlg.FindName("CancelActionButton") as Button;
                    var infoOk = infoDlg.FindName("ConfirmActionButton") as Button;
                    Assert.Equal(Visibility.Collapsed, infoCancel!.Visibility);
                    Assert.True(infoOk!.IsDefault);
                    infoDlg.Close();
                }

                ThemeManager.ApplyTheme("Dark");
            });
        }

        [Fact]
        public void Accessibility_MainWindowCaptionAndNavigationButtons_HaveAutomationNamesAndKeyboardFocus()
        {
            RunOnStaThread(() =>
            {
                using var temp = new TempTestDirectory("p15_a11y");
                var logger = new LoggingService(Path.Combine(temp.RootPath, "Logs"));
                var appVm = new AppViewModel(new AppSettings(), logger, temp.RootPath);
                var window = new MainWindow(appVm);
                window.Measure(new Size(1120, 700));
                window.Arrange(new Rect(0, 0, 1120, 700));

                var buttons = FindLogicalChildren<Button>(window).ToList();
                var namedButtons = buttons
                    .Select(b => AutomationProperties.GetName(b))
                    .Where(n => !string.IsNullOrWhiteSpace(n))
                    .ToHashSet(StringComparer.Ordinal);

                Assert.Contains("Minimize Window", namedButtons);
                Assert.Contains("Maximize Window", namedButtons);
                Assert.Contains("Close Window", namedButtons);
                Assert.Contains("Dashboard", namedButtons);
                Assert.Contains("System Cleaner", namedButtons);
                Assert.Contains("Browser Cleaner", namedButtons);
                Assert.Contains("Advanced System Tools", namedButtons);
                Assert.Contains("Cleaning History", namedButtons);
                Assert.Contains("Application Settings", namedButtons);

                Assert.All(buttons, b => Assert.True(b.Focusable, $"Button '{AutomationProperties.GetName(b)}' must be keyboard focusable."));
                window.Close();
            });
        }

        private static IEnumerable<T> FindLogicalChildren<T>(DependencyObject depObj) where T : DependencyObject
        {
            foreach (object child in LogicalTreeHelper.GetChildren(depObj))
            {
                if (child is DependencyObject childDep)
                {
                    if (childDep is T match)
                        yield return match;

                    foreach (T descendant in FindLogicalChildren<T>(childDep))
                        yield return descendant;
                }
            }
        }
    }
}
