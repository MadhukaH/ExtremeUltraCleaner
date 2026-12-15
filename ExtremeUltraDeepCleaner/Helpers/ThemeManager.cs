using Microsoft.Win32;
using System.Windows;
using System.Windows.Media;

namespace ExtremeUltraDeepCleaner.Helpers
{
    /// <summary>
    /// Applies Dark, Light, or System theme palettes dynamically to existing Application resource brushes.
    /// </summary>
    public static class ThemeManager
    {
        public static void ApplyTheme(string? themeName)
        {
            var app = Application.Current;
            if (app == null) return;

            bool useLight = string.Equals(themeName, "Light", StringComparison.OrdinalIgnoreCase) ||
                            (string.Equals(themeName, "System", StringComparison.OrdinalIgnoreCase) && IsWindowsLightTheme());

            var palette = useLight
                ? new Dictionary<string, string>
                {
                    ["BackgroundBrush"]    = "#F3F4F8",
                    ["SurfaceBrush"]       = "#FFFFFF",
                    ["Surface2Brush"]      = "#E9ECF3",
                    ["Surface3Brush"]      = "#DCE1EC",
                    ["TextBrush"]          = "#161822",
                    ["TextSecondaryBrush"] = "#565B70",
                    ["SidebarBrush"]       = "#E4E8F1",
                    ["BorderBrush"]        = "#C9D0DF",
                    ["PrimaryBrush"]       = "#0088B8"
                }
                : new Dictionary<string, string>
                {
                    ["BackgroundBrush"]    = "#0a0a0f",
                    ["SurfaceBrush"]       = "#12121a",
                    ["Surface2Brush"]      = "#1a1a26",
                    ["Surface3Brush"]      = "#222232",
                    ["TextBrush"]          = "#FFFFFF",
                    ["TextSecondaryBrush"] = "#9090A0",
                    ["SidebarBrush"]       = "#0d0d15",
                    ["BorderBrush"]        = "#2a2a3a",
                    ["PrimaryBrush"]       = "#00D9FF"
                };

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
