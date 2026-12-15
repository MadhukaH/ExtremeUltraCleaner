using ExtremeUltraDeepCleaner.Models;
using System.Globalization;
using System.Windows;
using System.Windows.Data;
using System.Windows.Media;

namespace ExtremeUltraDeepCleaner.Helpers
{
    /// <summary>
    /// Presentation-only converter mapping all 18 cleaning operation CategoryIds to their distinct vector Geometry resource.
    /// </summary>
    public sealed class CategoryIdToIconConverter : IValueConverter
    {
        public static string GetResourceKey(string? categoryId) => (categoryId ?? string.Empty).Trim().ToLowerInvariant() switch
        {
            "user-temp"                 => "IconOpUserTemp",
            "windows-temp"              => "IconOpWindowsTemp",
            "prefetch"                  => "IconOpPrefetch",
            "windows-update-cache"      => "IconOpWindowsUpdate",
            "delivery-optimization"     => "IconOpDeliveryOpt",
            "error-reports"             => "IconOpErrorReports",
            "recycle-bin"               => "IconOpRecycleBin",
            "thumbnail-cache"           => "IconOpThumbnailCache",
            "system-logs"               => "IconOpLogFiles",
            "internet-cache"            => "IconOpInternetCache",
            "browser-cache"             => "IconOpBrowserCache",
            "dns-cache"                 => "IconOpDnsCache",
            "windows-old"               => "IconOpWindowsOld",
            "windows-installer-inspect" => "IconOpInstallerCache",
            "shadow-copies"             => "IconOpShadowCopies",
            "hibernation"               => "IconOpHibernation",
            "pagefile"                  => "IconOpPagefile",
            "disk-cleanup"              => "IconOpDiskCleanup",
            _                           => "IconNavCleaner"
        };

        public object? Convert(object value, Type targetType, object parameter, CultureInfo culture)
        {
            string key = GetResourceKey(value as string);
            return Application.Current?.TryFindResource(key) as Geometry;
        }

        public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
            => throw new NotSupportedException();
    }

    /// <summary>
    /// Presentation-only converter mapping browser display names to their unified vector Geometry resource.
    /// </summary>
    public sealed class BrowserNameToIconConverter : IValueConverter
    {
        public static string GetResourceKey(string? browserName)
        {
            string lower = (browserName ?? string.Empty).ToLowerInvariant();
            if (lower.Contains("chrome"))  return "IconBrowserChrome";
            if (lower.Contains("edge"))    return "IconBrowserEdge";
            if (lower.Contains("firefox")) return "IconBrowserFirefox";
            if (lower.Contains("brave"))   return "IconBrowserBrave";
            if (lower.Contains("opera"))   return "IconBrowserOpera";
            return "IconNavBrowser";
        }

        public object? Convert(object value, Type targetType, object parameter, CultureInfo culture)
        {
            string key = GetResourceKey(value as string);
            return Application.Current?.TryFindResource(key) as Geometry;
        }

        public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
            => throw new NotSupportedException();
    }

    /// <summary>
    /// Presentation-only converter resolving theme-aware semantic brushes for LogLevel (fixes Light theme invisible white Info icons).
    /// </summary>
    public sealed class LogLevelToBrushConverter : IValueConverter
    {
        public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
        {
            string key = value is LogLevel level
                ? level switch
                {
                    LogLevel.Debug   => "TextSecondaryBrush",
                    LogLevel.Success => "SuccessBrush",
                    LogLevel.Warning => "WarningBrush",
                    LogLevel.Error   => "ErrorBrush",
                    _                => "InfoBrush"
                }
                : "InfoBrush";

            return Application.Current?.TryFindResource(key) as Brush ?? Brushes.Gray;
        }

        public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
            => throw new NotSupportedException();
    }

    /// <summary>
    /// Presentation-only converter mapping LogLevel to crisp vector Geometry icons.
    /// </summary>
    public sealed class LogLevelToIconConverter : IValueConverter
    {
        public object? Convert(object value, Type targetType, object parameter, CultureInfo culture)
        {
            string key = value is LogLevel level
                ? level switch
                {
                    LogLevel.Success => "IconCheck",
                    LogLevel.Warning => "IconWarning",
                    LogLevel.Error   => "IconError",
                    _                => "IconInfo"
                }
                : "IconInfo";

            return Application.Current?.TryFindResource(key) as Geometry;
        }

        public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
            => throw new NotSupportedException();
    }

    /// <summary>
    /// Presentation-only converter mapping RiskLevel to theme-aware subtle badge surfaces.
    /// </summary>
    public sealed class RiskLevelToSurfaceBrushConverter : IValueConverter
    {
        public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
        {
            string key = value is RiskLevel risk
                ? risk switch
                {
                    RiskLevel.Low      => "SuccessSurfaceBrush",
                    RiskLevel.Medium   => "WarningSurfaceBrush",
                    RiskLevel.High     => "ErrorSurfaceBrush",
                    RiskLevel.Critical => "CriticalSurfaceBrush",
                    _                  => "Surface2Brush"
                }
                : "Surface2Brush";

            return Application.Current?.TryFindResource(key) as Brush ?? Brushes.Transparent;
        }

        public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
            => throw new NotSupportedException();
    }

    /// <summary>
    /// Presentation-only converter mapping RiskLevel to theme-aware high-contrast badge foreground brushes.
    /// </summary>
    public sealed class RiskLevelToForegroundBrushConverter : IValueConverter
    {
        public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
        {
            string key = value is RiskLevel risk
                ? risk switch
                {
                    RiskLevel.Low      => "SuccessBrush",
                    RiskLevel.Medium   => "WarningBrush",
                    RiskLevel.High     => "ErrorBrush",
                    RiskLevel.Critical => "CriticalBrush",
                    _                  => "TextSecondaryBrush"
                }
                : "TextSecondaryBrush";

            return Application.Current?.TryFindResource(key) as Brush ?? Brushes.Gray;
        }

        public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
            => throw new NotSupportedException();
    }

    /// <summary>
    /// Returns Visible for strictly inspection-only operations (e.g., Windows Installer Cache)
    /// so users clearly distinguish read-only inspection from deletion rules.
    /// </summary>
    public sealed class CategoryIdToReadOnlyVisibilityConverter : IValueConverter
    {
        public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
            => string.Equals(value as string, "windows-installer-inspect", StringComparison.OrdinalIgnoreCase)
                ? Visibility.Visible
                : Visibility.Collapsed;

        public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
            => throw new NotSupportedException();
    }
}
