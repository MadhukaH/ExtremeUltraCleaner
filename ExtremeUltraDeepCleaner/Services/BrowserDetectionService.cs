using ExtremeUltraDeepCleaner.Helpers;
using ExtremeUltraDeepCleaner.ViewModels;
using System.Diagnostics;
using System.IO;

namespace ExtremeUltraDeepCleaner.Services
{
    /// <summary>
    /// Observable metadata for a detected web browser and its explicitly approved cache directories.
    /// Never includes profile roots, passwords, cookies, history, bookmarks, or extensions.
    /// </summary>
    public class BrowserInfo : ViewModelBase
    {
        private bool _isSelected = true;
        private long _estimatedBytes;
        private int _estimatedFiles;
        private bool _isRunning;

        public BrowserInfo(
            string name,
            string processName,
            bool isInstalled,
            bool isRunning,
            List<string> cachePaths,
            int profileCount = 1)
        {
            Name = name;
            ProcessName = processName;
            IsInstalled = isInstalled;
            _isRunning = isRunning;
            CachePaths = cachePaths;
            ProfileCount = profileCount;
        }

        public string Name { get; }
        public string ProcessName { get; }
        public bool IsInstalled { get; }
        public int ProfileCount { get; }
        public List<string> CachePaths { get; }

        public bool IsRunning
        {
            get => _isRunning;
            set => SetProperty(ref _isRunning, value);
        }

        public bool IsSelected
        {
            get => _isSelected;
            set => SetProperty(ref _isSelected, value);
        }

        public long EstimatedBytes
        {
            get => _estimatedBytes;
            set
            {
                if (SetProperty(ref _estimatedBytes, value))
                    OnPropertyChanged(nameof(FormattedSize));
            }
        }

        public int EstimatedFiles
        {
            get => _estimatedFiles;
            set => SetProperty(ref _estimatedFiles, value);
        }

        public string FormattedSize => ByteFormatter.Format(EstimatedBytes);
        public string ProfileSummary => ProfileCount == 1
            ? $"1 profile · {CachePaths.Count} cache folder(s)"
            : $"{ProfileCount} profiles · {CachePaths.Count} cache folder(s)";
    }

    /// <summary>
    /// Detects Chrome, Edge, Firefox, Brave, Opera, and Opera GX across all user profiles
    /// and resolves ONLY explicitly approved cache directories.
    /// </summary>
    public class BrowserDetectionService
    {
        private static readonly string[] ApprovedChromiumCacheSubDirs =
        {
            "Cache",
            "Code Cache",
            "GPUCache",
            "DawnCache",
            "DawnGraphiteCache",
            "DawnWebGPUCache",
            "GrShaderCache",
            "ShaderCache"
        };

        private static readonly string[] ApprovedFirefoxCacheSubDirs =
        {
            "cache2",
            "startupCache",
            "jumpListCache",
            "thumbnails"
        };

        private readonly string _localAppData;
        private readonly string _roamingAppData;
        private readonly Func<string, bool> _isProcessRunning;

        public BrowserDetectionService(
            string? localAppDataOverride = null,
            string? roamingAppDataOverride = null,
            Func<string, bool>? isProcessRunningOverride = null)
        {
            _localAppData = string.IsNullOrWhiteSpace(localAppDataOverride)
                ? Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData)
                : localAppDataOverride;

            _roamingAppData = string.IsNullOrWhiteSpace(roamingAppDataOverride)
                ? Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData)
                : roamingAppDataOverride;

            _isProcessRunning = isProcessRunningOverride ?? DefaultIsProcessRunning;
        }

        public List<BrowserInfo> DetectBrowsers()
        {
            var detected = new List<BrowserInfo>();

            // 1. Multi-profile Chromium browsers (Chrome, Edge, Brave)
            AddChromiumMultiProfileBrowser(detected, "Google Chrome", "chrome",
                Path.Combine(_localAppData, @"Google\Chrome\User Data"));

            AddChromiumMultiProfileBrowser(detected, "Microsoft Edge", "msedge",
                Path.Combine(_localAppData, @"Microsoft\Edge\User Data"));

            AddChromiumMultiProfileBrowser(detected, "Brave", "brave",
                Path.Combine(_localAppData, @"BraveSoftware\Brave-Browser\User Data"));

            // 2. Opera & Opera GX (cache lives under LocalAppData; also check Roaming cache if older install)
            AddOperaBrowser(detected, "Opera", "opera",
                Path.Combine(_localAppData, @"Opera Software\Opera Stable"),
                Path.Combine(_roamingAppData, @"Opera Software\Opera Stable"));

            AddOperaBrowser(detected, "Opera GX", "opera",
                Path.Combine(_localAppData, @"Opera Software\Opera GX Stable"),
                Path.Combine(_roamingAppData, @"Opera Software\Opera GX Stable"));

            // 3. Mozilla Firefox (cache lives strictly under LocalAppData\Mozilla\Firefox\Profiles\<profile>\cache2...)
            AddFirefoxBrowser(detected);

            return detected;
        }

        private void AddChromiumMultiProfileBrowser(List<BrowserInfo> results, string name, string processName, string userDataRoot)
        {
            if (!Directory.Exists(userDataRoot) || SafePathValidator.IsReparsePoint(userDataRoot))
                return;

            var profileDirs = new List<string>();
            try
            {
                foreach (var dir in Directory.EnumerateDirectories(userDataRoot))
                {
                    if (SafePathValidator.IsReparsePoint(dir)) continue;
                    string folderName = Path.GetFileName(dir);
                    if (folderName.Equals("Default", StringComparison.OrdinalIgnoreCase) ||
                        folderName.StartsWith("Profile ", StringComparison.OrdinalIgnoreCase) ||
                        folderName.Equals("Guest Profile", StringComparison.OrdinalIgnoreCase))
                    {
                        profileDirs.Add(dir);
                    }
                }
            }
            catch { }

            if (profileDirs.Count == 0)
                return;

            var cachePaths = new List<string>();
            foreach (var profile in profileDirs)
            {
                AddExistingSubDirs(cachePaths, profile, ApprovedChromiumCacheSubDirs);
            }

            // Also check User Data-level ShaderCache / GrShaderCache (pure GPU shader cache, never profile data)
            AddExistingSubDirs(cachePaths, userDataRoot, new[] { "ShaderCache", "GrShaderCache" });

            bool running = _isProcessRunning(processName);
            results.Add(new BrowserInfo(name, processName, true, running, cachePaths, profileDirs.Count));
        }

        private void AddOperaBrowser(List<BrowserInfo> results, string name, string processName, string localRoot, string roamingRoot)
        {
            bool localExists = Directory.Exists(localRoot) && !SafePathValidator.IsReparsePoint(localRoot);
            bool roamingExists = Directory.Exists(roamingRoot) && !SafePathValidator.IsReparsePoint(roamingRoot);
            if (!localExists && !roamingExists)
                return;

            var cachePaths = new List<string>();
            if (localExists)
            {
                AddExistingSubDirs(cachePaths, localRoot, ApprovedChromiumCacheSubDirs);
                // Opera also puts Default profile cache under LocalAppData\...\Default on newer builds
                string localDefault = Path.Combine(localRoot, "Default");
                if (Directory.Exists(localDefault) && !SafePathValidator.IsReparsePoint(localDefault))
                    AddExistingSubDirs(cachePaths, localDefault, ApprovedChromiumCacheSubDirs);
            }

            if (roamingExists)
            {
                // Only explicitly approved cache subdirs under Roaming (never Login Data, Cookies, Bookmarks, History)
                AddExistingSubDirs(cachePaths, roamingRoot, new[] { "Cache", "Code Cache", "GPUCache", "ShaderCache" });
            }

            bool running = _isProcessRunning(processName);
            results.Add(new BrowserInfo(name, processName, true, running, cachePaths.Distinct(StringComparer.OrdinalIgnoreCase).ToList(), 1));
        }

        private void AddFirefoxBrowser(List<BrowserInfo> results)
        {
            string localProfilesRoot = Path.Combine(_localAppData, @"Mozilla\Firefox\Profiles");
            string roamingProfilesRoot = Path.Combine(_roamingAppData, @"Mozilla\Firefox\Profiles");

            bool localExists = Directory.Exists(localProfilesRoot) && !SafePathValidator.IsReparsePoint(localProfilesRoot);
            bool roamingExists = Directory.Exists(roamingProfilesRoot) && !SafePathValidator.IsReparsePoint(roamingProfilesRoot);
            if (!localExists && !roamingExists)
                return;

            var cachePaths = new List<string>();
            int profileCount = 0;

            if (localExists)
            {
                try
                {
                    foreach (var profileDir in Directory.EnumerateDirectories(localProfilesRoot))
                    {
                        if (SafePathValidator.IsReparsePoint(profileDir)) continue;
                        profileCount++;
                        // ONLY approved Firefox cache folders under LocalAppData — NEVER touches Roaming logins.json, key4.db, places.sqlite, cookies.sqlite
                        AddExistingSubDirs(cachePaths, profileDir, ApprovedFirefoxCacheSubDirs);
                    }
                }
                catch { }
            }

            if (profileCount == 0 && roamingExists)
            {
                try { profileCount = Directory.EnumerateDirectories(roamingProfilesRoot).Count(); }
                catch { profileCount = 1; }
            }

            bool running = _isProcessRunning("firefox");
            results.Add(new BrowserInfo("Mozilla Firefox", "firefox", true, running, cachePaths, Math.Max(1, profileCount)));
        }

        private static void AddExistingSubDirs(List<string> targetList, string baseDir, IEnumerable<string> subDirs)
        {
            foreach (var sub in subDirs)
            {
                string full = Path.Combine(baseDir, sub);
                if (Directory.Exists(full) && !SafePathValidator.IsReparsePoint(full))
                {
                    targetList.Add(full);
                }
            }
        }

        private static bool DefaultIsProcessRunning(string processName)
        {
            try
            {
                var procs = Process.GetProcessesByName(processName);
                bool running = procs.Length > 0;
                foreach (var p in procs) p.Dispose();
                return running;
            }
            catch
            {
                return false;
            }
        }
    }
}
