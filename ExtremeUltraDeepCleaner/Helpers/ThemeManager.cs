using Microsoft.Win32;
using System.Windows;
using System.Windows.Media;

namespace ExtremeUltraDeepCleaner.Helpers
{
    /// <summary>
    /// Applies Windows 11 Fluent Dark, Light, or System theme semantic palettes dynamically
    /// to Application resource brushes via frozen SolidColorBrush replacement and DynamicResource.
    /// </summary>
    public static class ThemeManager
    {
        public static bool IsCurrentThemeLight { get; private set; }

        public static IReadOnlyDictionary<string, string> GetPalette(bool useLight) => useLight
            ? new Dictionary<string, string>
            {
                ["BackgroundBrush"]         = "#F5F7FA",
                ["SidebarBrush"]            = "#EDF1F7",
                ["SurfaceBrush"]            = "#FFFFFF",
                ["Surface2Brush"]           = "#F0F3F8",
                ["Surface3Brush"]           = "#E3E8F0",
                ["BorderBrush"]             = "#DCE2EC",
                ["BorderStrongBrush"]       = "#B8C3D4",

                ["TextBrush"]               = "#111827",
                ["TextSecondaryBrush"]      = "#4B5565",
                ["DisabledTextBrush"]       = "#9CA3AF",

                ["PrimaryBrush"]            = "#0067C0",
                ["PrimaryButtonBgBrush"]    = "#0067C0",
                ["PrimaryButtonHoverBrush"] = "#0058A6",
                ["PrimaryButtonPressBrush"] = "#004B8D",
                ["AccentBrush"]             = "#6D28D9",
                ["AccentSoftBrush"]         = "#E5F1FB",
                ["FocusBrush"]              = "#005FB8",
                ["HoverBrush"]              = "#E8EEF6",
                ["PressedBrush"]            = "#DCE5F1",
                ["ScrollThumbBrush"]        = "#BCC6D8",
                ["ScrollThumbHoverBrush"]   = "#95A4BE",

                ["SuccessBrush"]            = "#15803D",
                ["SuccessSurfaceBrush"]     = "#ECFDF5",
                ["SuccessButtonBgBrush"]    = "#15803D",
                ["SuccessButtonHoverBrush"] = "#166534",
                ["SuccessButtonPressBrush"] = "#14532D",

                ["WarningBrush"]            = "#B45309",
                ["WarningSurfaceBrush"]     = "#FFFBEB",

                ["ErrorBrush"]              = "#C5221F",
                ["ErrorSurfaceBrush"]       = "#FEF2F2",
                ["DangerButtonBgBrush"]     = "#C5221F",
                ["DangerButtonHoverBrush"]  = "#B91C1C",
                ["DangerButtonPressBrush"]  = "#991B1B",

                ["CriticalBrush"]           = "#991B1B",
                ["CriticalSurfaceBrush"]    = "#FEE2E2",

                ["InfoBrush"]               = "#0369A1",
                ["InfoSurfaceBrush"]        = "#F0F9FF"
            }
            : new Dictionary<string, string>
            {
                ["BackgroundBrush"]         = "#0F1117",
                ["SidebarBrush"]            = "#141720",
                ["SurfaceBrush"]            = "#191D28",
                ["Surface2Brush"]           = "#212635",
                ["Surface3Brush"]           = "#2B3144",
                ["BorderBrush"]             = "#2C3347",
                ["BorderStrongBrush"]       = "#3E4761",

                ["TextBrush"]               = "#F3F5F9",
                ["TextSecondaryBrush"]      = "#9BA5BC",
                ["DisabledTextBrush"]       = "#5E677E",

                ["PrimaryBrush"]            = "#4CC2FF",
                ["PrimaryButtonBgBrush"]    = "#0078D4",
                ["PrimaryButtonHoverBrush"] = "#1484DA",
                ["PrimaryButtonPressBrush"] = "#005EA8",
                ["AccentBrush"]             = "#A78BFA",
                ["AccentSoftBrush"]         = "#1C2C42",
                ["FocusBrush"]              = "#60CDFF",
                ["HoverBrush"]              = "#252C3D",
                ["PressedBrush"]            = "#1B2130",
                ["ScrollThumbBrush"]        = "#454E68",
                ["ScrollThumbHoverBrush"]   = "#5D6888",

                ["SuccessBrush"]            = "#34D399",
                ["SuccessSurfaceBrush"]     = "#132B24",
                ["SuccessButtonBgBrush"]    = "#15803D",
                ["SuccessButtonHoverBrush"] = "#16A34A",
                ["SuccessButtonPressBrush"] = "#166534",

                ["WarningBrush"]            = "#FBBF24",
                ["WarningSurfaceBrush"]     = "#2D2314",

                ["ErrorBrush"]              = "#F87171",
                ["ErrorSurfaceBrush"]       = "#30181D",
                ["DangerButtonBgBrush"]     = "#C5221F",
                ["DangerButtonHoverBrush"]  = "#DC2626",
                ["DangerButtonPressBrush"]  = "#991B1B",

                ["CriticalBrush"]           = "#EF4444",
                ["CriticalSurfaceBrush"]    = "#3D1419",

                ["InfoBrush"]               = "#60A5FA",
                ["InfoSurfaceBrush"]        = "#15253B"
            };

        public static void ApplyTheme(string? themeName)
        {
            var app = Application.Current;
            if (app == null) return;

            bool useLight = string.Equals(themeName, "Light", StringComparison.OrdinalIgnoreCase) ||
                            (string.Equals(themeName, "System", StringComparison.OrdinalIgnoreCase) && IsWindowsLightTheme());

            IsCurrentThemeLight = useLight;
            var palette = GetPalette(useLight);

            Services.DispatcherHelper.Invoke(() =>
            {
                foreach (var kv in palette)
                {
                    var color = (Color)ColorConverter.ConvertFromString(kv.Value);
                    var newBrush = new SolidColorBrush(color);
                    newBrush.Freeze();
                    app.Resources[kv.Key] = newBrush;
                    UpdateBrushInDictionary(app.Resources, kv.Key, newBrush);
                }
            });
        }

        private static void UpdateBrushInDictionary(ResourceDictionary dict, string key, SolidColorBrush newBrush)
        {
            foreach (var merged in dict.MergedDictionaries)
            {
                if (merged.Contains(key))
                {
                    merged[key] = newBrush;
                }

                UpdateBrushInDictionary(merged, key, newBrush);
            }
        }

        private static bool IsWindowsLightTheme()
        {
            try
            {
                using var key = Registry.CurrentUser.OpenSubKey(
                    @"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize");
                if (key?.GetValue("AppsUseLightTheme") is int val)
                    return val == 1;
            }
            catch { }
            return false;
        }
    }
}
