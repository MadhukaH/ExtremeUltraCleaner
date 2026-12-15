using ExtremeUltraDeepCleaner.Models;
using ExtremeUltraDeepCleaner.ViewModels;
using System.Globalization;
using System.Windows;
using System.Windows.Data;
using System.Windows.Input;

namespace ExtremeUltraDeepCleaner.Views
{
    public partial class MainWindow : Window
    {
        public MainWindow(AppViewModel vm)
        {
            InitializeComponent();
            DataContext = vm;
            ApplyWorkAreaConstraints();
            StateChanged += MainWindow_StateChanged;
        }

        /// <summary>
        /// Ensures the window never opens larger than the current screen's logical work area
        /// (handles 1280x720 at 100%–200% Windows DPI scaling cleanly) and prevents maximizing over the taskbar.
        /// </summary>
        public void ApplyWorkAreaConstraints(Rect? workAreaOverride = null)
        {
            var workArea = workAreaOverride ?? SystemParameters.WorkArea;
            if (workArea.Width <= 0 || workArea.Height <= 0)
                return;

            MaxHeight = Math.Max(300, workArea.Height + 12);
            MaxWidth = Math.Max(400, workArea.Width + 12);

            if (MinWidth > workArea.Width)
                MinWidth = Math.Max(360, workArea.Width - 16);
            if (MinHeight > workArea.Height)
                MinHeight = Math.Max(280, workArea.Height - 16);

            if (Width > workArea.Width * 0.95)
                Width = Math.Max(MinWidth, workArea.Width * 0.94);
            if (Height > workArea.Height * 0.95)
                Height = Math.Max(MinHeight, workArea.Height * 0.92);
        }

        private void MainWindow_StateChanged(object? sender, EventArgs e)
        {
            if (RootBorder == null) return;
            if (WindowState == WindowState.Maximized)
            {
                RootBorder.Margin = new Thickness(7);
                RootBorder.BorderThickness = new Thickness(0);
                if (MaximizeRestoreIcon != null && Application.Current?.TryFindResource("IconWinRestore") is System.Windows.Media.Geometry restoreGeo)
                    MaximizeRestoreIcon.Data = restoreGeo;
                if (MaximizeRestoreButton != null)
                {
                    MaximizeRestoreButton.ToolTip = "Restore Down";
                    System.Windows.Automation.AutomationProperties.SetName(MaximizeRestoreButton, "Restore Window");
                }
            }
            else
            {
                RootBorder.Margin = new Thickness(0);
                RootBorder.BorderThickness = new Thickness(1);
                if (MaximizeRestoreIcon != null && Application.Current?.TryFindResource("IconWinMaximize") is System.Windows.Media.Geometry maxGeo)
                    MaximizeRestoreIcon.Data = maxGeo;
                if (MaximizeRestoreButton != null)
                {
                    MaximizeRestoreButton.ToolTip = "Maximize";
                    System.Windows.Automation.AutomationProperties.SetName(MaximizeRestoreButton, "Maximize Window");
                }
            }
        }

        private void TitleBar_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
            if (e.ClickCount == 2)
            {
                MaximizeButton_Click(sender, e);
                return;
            }

            if (e.ChangedButton == MouseButton.Left && e.LeftButton == MouseButtonState.Pressed)
            {
                try { DragMove(); }
                catch (InvalidOperationException) { }
            }
        }

        private void MinimizeButton_Click(object sender, RoutedEventArgs e) =>
            WindowState = WindowState.Minimized;

        private void MaximizeButton_Click(object sender, RoutedEventArgs e) =>
            WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;

        private void CloseButton_Click(object sender, RoutedEventArgs e) => Close();
    }

    // ─── Value Converters ───────────────────────────────────────────────────

    public class BoolToVisibilityConverter : IValueConverter
    {
        public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
            => value is bool b && b ? Visibility.Visible : Visibility.Collapsed;

        public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
            => value is Visibility v && v == Visibility.Visible;
    }

    public class InverseBoolToVisibilityConverter : IValueConverter
    {
        public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
            => value is bool b && b ? Visibility.Collapsed : Visibility.Visible;

        public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
            => value is Visibility v && v != Visibility.Visible;
    }

    public class NonEmptyStringToVisibilityConverter : IValueConverter
    {
        public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
            => value is string s && !string.IsNullOrWhiteSpace(s) ? Visibility.Visible : Visibility.Collapsed;

        public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
            => throw new NotImplementedException();
    }

    public class ZeroCountToVisibilityConverter : IValueConverter
    {
        public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
            => value is int count && count == 0 ? Visibility.Visible : Visibility.Collapsed;

        public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
            => throw new NotImplementedException();
    }

    public class InverseBoolConverter : IValueConverter
    {
        public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
            => value is bool b && !b;

        public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
            => value is bool b && !b;
    }

    /// <summary>Two-way converter binding RadioButton IsChecked to CleaningProfileType enum.</summary>
    public class ProfileEnumEqualsConverter : IValueConverter
    {
        public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
        {
            if (value == null || parameter == null) return false;
            return string.Equals(value.ToString(), parameter.ToString(), StringComparison.OrdinalIgnoreCase);
        }

        public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
        {
            if (value is bool isChecked && isChecked && parameter != null &&
                Enum.TryParse<CleaningProfileType>(parameter.ToString(), ignoreCase: true, out var parsed))
            {
                return parsed;
            }
            return Binding.DoNothing;
        }
    }

    /// <summary>Used by the legacy inline ProgressBar template.</summary>
    public class ProgressConverter : IMultiValueConverter
    {
        public object Convert(object[] values, Type targetType, object parameter, CultureInfo culture)
        {
            if (values.Length == 2 && values[0] is double progress && values[1] is double width)
                return (progress / 100.0) * width;
            return 0.0;
        }
        public object[] ConvertBack(object value, Type[] targetTypes, object parameter, CultureInfo culture)
            => throw new NotImplementedException();
    }

    /// <summary>Converts Value/Maximum/ActualWidth to pixel width.</summary>
    public class ProgressWidthConverter : IMultiValueConverter
    {
        public object Convert(object[] values, Type targetType, object parameter, CultureInfo culture)
        {
            if (values.Length == 3 &&
                values[0] is double value &&
                values[1] is double maximum &&
                values[2] is double width &&
                maximum > 0)
                return (value / maximum) * width;
            return 0.0;
        }
        public object[] ConvertBack(object value, Type[] targetTypes, object parameter, CultureInfo culture)
            => throw new NotImplementedException();
    }

    /// <summary>Returns true if string equals the parameter — used for active nav highlighting.</summary>
    public class StringEqualsConverter : IValueConverter
    {
        public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
            => string.Equals(value?.ToString(), parameter?.ToString(), StringComparison.OrdinalIgnoreCase);

        public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
            => throw new NotImplementedException();
    }
}
