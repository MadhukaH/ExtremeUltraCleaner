using System.IO;
using System.Security;

namespace ExtremeUltraDeepCleaner.Helpers
{
    /// <summary>
    /// Centralised safe-path validation with fail-closed reparse-point checks,
    /// ancestor junction detection, root containment enforcement, and pre-normalized exclusion caching.
    /// </summary>
    public class SafePathValidator
    {
        private static readonly HashSet<string> ProtectedPaths = BuildProtectedPaths();
        private static readonly string[] ProtectedPrefixes = BuildProtectedPrefixes();

        private readonly Models.AppSettings _settings;
        private readonly object _exclusionSync = new();

        // Cached normalized exclusions (rebuilt automatically if list references or counts change)
        private List<string>? _cachedFoldersRef;
        private List<string>? _cachedFilesRef;
        private List<string>? _cachedExtsRef;
        private int _cachedFolderCount = -1;
        private int _cachedFileCount = -1;
        private int _cachedExtCount = -1;
        private string[] _normalizedExcludedFolders = Array.Empty<string>();
        private HashSet<string> _normalizedExcludedFiles = new(StringComparer.OrdinalIgnoreCase);
        private HashSet<string> _normalizedExcludedExtensions = new(StringComparer.OrdinalIgnoreCase);

        public SafePathValidator(Models.AppSettings settings)
        {
            _settings = settings ?? throw new ArgumentNullException(nameof(settings));
            RefreshExclusionsIfNeeded();
        }

        private static HashSet<string> BuildProtectedPaths()
        {
            var set = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
            {
                @"C:",
                @"C:\",
                @"C:\Windows",
                @"C:\Windows\System32",
                @"C:\Windows\SysWOW64",
                @"C:\Windows\WinSxS",
                @"C:\Windows\Installer",
                @"C:\Windows\Boot",
                @"C:\Windows\Fonts",
                @"C:\Windows\servicing",
                @"C:\Windows\System32\drivers",
                @"C:\Program Files",
                @"C:\Program Files (x86)",
                @"C:\Users",
                @"C:\ProgramData",
                @"C:\Recovery",
                @"C:\System Volume Information",
            };

            void AddNormalized(string? path)
            {
                if (TryNormalizePath(path, out var norm))
                    set.Add(norm);
            }

            string winDir = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
            if (!string.IsNullOrWhiteSpace(winDir))
            {
                AddNormalized(winDir);
                AddNormalized(Path.GetPathRoot(winDir));
                AddNormalized(Path.Combine(winDir, "System32"));
                AddNormalized(Path.Combine(winDir, "SysWOW64"));
                AddNormalized(Path.Combine(winDir, "WinSxS"));
                AddNormalized(Path.Combine(winDir, "Installer"));
                AddNormalized(Path.Combine(winDir, "Boot"));
                AddNormalized(Path.Combine(winDir, "Fonts"));
                AddNormalized(Path.Combine(winDir, "servicing"));
                AddNormalized(Path.Combine(winDir, "System32", "drivers"));
                string? root = Path.GetPathRoot(winDir);
                if (!string.IsNullOrWhiteSpace(root))
                {
                    AddNormalized(Path.Combine(root, "Users"));
                    AddNormalized(Path.Combine(root, "Recovery"));
                    AddNormalized(Path.Combine(root, "System Volume Information"));
                }
            }

            AddNormalized(Environment.GetFolderPath(Environment.SpecialFolder.System));
            AddNormalized(Environment.GetFolderPath(Environment.SpecialFolder.SystemX86));
            AddNormalized(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles));
            AddNormalized(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86));
            AddNormalized(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData));
            AddNormalized(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile));
            AddNormalized(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory));
            AddNormalized(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments));
            AddNormalized(Environment.GetFolderPath(Environment.SpecialFolder.MyPictures));
            AddNormalized(Environment.GetFolderPath(Environment.SpecialFolder.MyVideos));
            AddNormalized(Environment.GetFolderPath(Environment.SpecialFolder.MyMusic));

            string userProfile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            if (!string.IsNullOrWhiteSpace(userProfile))
                AddNormalized(Path.Combine(userProfile, "Downloads"));

            return set;
        }

        private static string[] BuildProtectedPrefixes()
        {
            var set = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
            {
                @"C:\Windows\System32\",
                @"C:\Windows\SysWOW64\",
                @"C:\Windows\WinSxS\",
                @"C:\Windows\Installer\",
                @"C:\Windows\Boot\",
                @"C:\Windows\Fonts\",
                @"C:\Windows\servicing\",
                @"C:\Program Files\",
                @"C:\Program Files (x86)\",
                @"C:\Users\All Users\",
                @"C:\Users\Default\",
                @"C:\Users\Default User\",
                @"C:\Recovery\",
                @"C:\System Volume Information\",
            };

            void AddPrefix(string? path)
            {
                if (TryNormalizePath(path, out var norm) && !string.IsNullOrWhiteSpace(norm))
                    set.Add(norm.EndsWith(Path.DirectorySeparatorChar) ? norm : norm + Path.DirectorySeparatorChar);
            }

            string winDir = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
            if (!string.IsNullOrWhiteSpace(winDir))
            {
                AddPrefix(Path.Combine(winDir, "System32"));
                AddPrefix(Path.Combine(winDir, "SysWOW64"));
                AddPrefix(Path.Combine(winDir, "WinSxS"));
                AddPrefix(Path.Combine(winDir, "Installer"));
                AddPrefix(Path.Combine(winDir, "Boot"));
                AddPrefix(Path.Combine(winDir, "Fonts"));
                AddPrefix(Path.Combine(winDir, "servicing"));
                string? root = Path.GetPathRoot(winDir);
                if (!string.IsNullOrWhiteSpace(root))
                {
                    AddPrefix(Path.Combine(root, "Users", "All Users"));
                    AddPrefix(Path.Combine(root, "Users", "Default"));
                    AddPrefix(Path.Combine(root, "Users", "Default User"));
                    AddPrefix(Path.Combine(root, "Recovery"));
                    AddPrefix(Path.Combine(root, "System Volume Information"));
                }
            }

            AddPrefix(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles));
            AddPrefix(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86));
            AddPrefix(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory));
            AddPrefix(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments));
            AddPrefix(Environment.GetFolderPath(Environment.SpecialFolder.MyPictures));
            AddPrefix(Environment.GetFolderPath(Environment.SpecialFolder.MyVideos));
            AddPrefix(Environment.GetFolderPath(Environment.SpecialFolder.MyMusic));

            string userProfile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            if (!string.IsNullOrWhiteSpace(userProfile))
                AddPrefix(Path.Combine(userProfile, "Downloads"));

            return set.ToArray();
        }

        /// <summary>
        /// Safely normalizes a file system path (supporting long paths ≥260 chars).
        /// Returns false if the path is invalid, relative-ambiguous, or malformed.
        /// </summary>
        public static bool TryNormalizePath(string? path, out string normalized)
        {
            normalized = string.Empty;
            if (string.IsNullOrWhiteSpace(path))
                return false;

            string trimmed = path.Trim();

            // Block raw Windows device namespaces (\\.\, \\?\GLOBALROOT, \\?\Volume{...})
            if (trimmed.StartsWith(@"\\.\", StringComparison.Ordinal) ||
                trimmed.StartsWith(@"\\?\GLOBALROOT", StringComparison.OrdinalIgnoreCase) ||
                trimmed.StartsWith(@"\\?\Volume", StringComparison.OrdinalIgnoreCase))
            {
                return false;
            }

            string checkPath = trimmed.StartsWith(@"\\?\UNC\", StringComparison.Ordinal)
                ? @"\\" + trimmed[8..]
                : trimmed.StartsWith(@"\\?\", StringComparison.Ordinal)
                    ? trimmed[4..]
                    : trimmed;

            if (checkPath.IndexOfAny(Path.GetInvalidPathChars()) >= 0)
                return false;

            // Reject wildcard or illegal Windows filename characters after drive specifier
            string afterDrive = checkPath.Length >= 2 && checkPath[1] == ':' ? checkPath[2..] : checkPath;
            if (afterDrive.IndexOfAny(new[] { '*', '?', '<', '>', '|', '"', ':' }) >= 0)
                return false;

            try
            {
                string full = Path.GetFullPath(checkPath);
                string root = Path.GetPathRoot(full) ?? string.Empty;

                if (full.Equals(root, StringComparison.OrdinalIgnoreCase))
                    normalized = full;
                else
                    normalized = full.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);

                return !string.IsNullOrWhiteSpace(normalized);
            }
            catch (Exception ex) when (ex is ArgumentException or NotSupportedException or PathTooLongException or SecurityException)
            {
                return false;
            }
        }

        /// <summary>
        /// Returns true if the given path is safe to delete or clean.
        /// Blocks null/empty/malformed paths, drive roots, protected Windows/user paths,
        /// user exclusions, and ANY reparse point (symbolic link or junction) — failing closed on unreadable paths.
        /// </summary>
        public bool IsSafeToDelete(string? path)
        {
            if (!TryNormalizePath(path, out string normalized))
                return false;

            if (IsProtectedWindowsPathNormalized(normalized))
                return false;

            if (IsExcluded(normalized))
                return false;

            // NEVER follow or delete through any reparse point (symbolic link / junction) — fail closed
            if (IsReparsePointOrUnreadable(normalized))
                return false;

            return true;
        }

        /// <summary>
        /// Fast-path validation when the caller already obtained <see cref="FileAttributes"/> directly
        /// from a single-pass directory enumeration (e.g., <c>FileSystemEnumerable</c>), avoiding redundant
        /// per-file Win32 GetFileAttributes syscalls during read-only scans.
        /// Note: Deletion paths still perform live TOCTOU re-checks immediately before File.Delete.
        /// </summary>
        public bool IsSafeToDelete(string? path, FileAttributes knownAttributes)
        {
            if ((knownAttributes & FileAttributes.ReparsePoint) != 0)
                return false;

            if (!TryNormalizePath(path, out string normalized))
                return false;

            if (IsProtectedWindowsPathNormalized(normalized))
                return false;

            if (IsExcluded(normalized))
                return false;

            return true;
        }

        /// <summary>
        /// Verifies that <paramref name="normalizedChild"/> strictly resides within <paramref name="normalizedRoot"/>.
        /// Prevents directory-traversal or root-escape attacks.
        /// </summary>
        public static bool IsContainedWithinRoot(string normalizedChild, string normalizedRoot)
        {
            if (string.IsNullOrWhiteSpace(normalizedChild) || string.IsNullOrWhiteSpace(normalizedRoot))
                return false;

            string rootClean = normalizedRoot.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            string childClean = normalizedChild.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);

            if (childClean.Equals(rootClean, StringComparison.OrdinalIgnoreCase))
                return false; // Child must be strictly inside root, not root itself

            return childClean.StartsWith(rootClean + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase);
        }

        /// <summary>
        /// Checks whether <paramref name="path"/> OR ANY intermediate ancestor directory up to
        /// <paramref name="stopAtRoot"/> (inclusive) is a reparse point or unreadable.
        /// Mitigates TOCTOU intermediate directory junction swaps between scan and deletion.
        /// </summary>
        public static bool HasReparsePointInPath(string path, string? stopAtRoot = null)
        {
            if (!TryNormalizePath(path, out string current))
                return true; // Fail closed

            string? normalizedStop = null;
            if (!string.IsNullOrWhiteSpace(stopAtRoot) && TryNormalizePath(stopAtRoot, out string stopNorm))
                normalizedStop = stopNorm.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);

            int safetyDepth = 0;
            while (!string.IsNullOrEmpty(current) && safetyDepth++ < 256)
            {
                if (IsReparsePointOrUnreadable(current))
                    return true;

                string cleanCurrent = current.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
                if (normalizedStop != null && cleanCurrent.Equals(normalizedStop, StringComparison.OrdinalIgnoreCase))
                    break;

                string? parent = Path.GetDirectoryName(current);
                if (string.IsNullOrEmpty(parent) || parent.Equals(current, StringComparison.OrdinalIgnoreCase))
                    break;

                // If no explicit stop root was provided, check leaf + immediate parent only
                if (normalizedStop == null && safetyDepth >= 2)
                    break;

                current = parent;
            }

            return false;
        }

        /// <summary>
        /// Returns true if the path is an absolutely protected Windows or root system path.
        /// </summary>
        public static bool IsProtectedWindowsPath(string? path)
        {
            if (!TryNormalizePath(path, out string normalized))
                return true;

            return IsProtectedWindowsPathNormalized(normalized);
        }

        /// <summary>
        /// Returns true if the path points to or inside the Windows Installer cache.
        /// </summary>
        public static bool IsWindowsInstallerPath(string? path)
        {
            if (!TryNormalizePath(path, out string normalized))
                return false;

            string winDir = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
            string installerDir = string.IsNullOrWhiteSpace(winDir)
                ? @"C:\Windows\Installer"
                : Path.Combine(winDir, "Installer");

            return normalized.Equals(installerDir, StringComparison.OrdinalIgnoreCase)
                || normalized.StartsWith(installerDir + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase)
                || normalized.Equals(@"C:\Windows\Installer", StringComparison.OrdinalIgnoreCase)
                || normalized.StartsWith(@"C:\Windows\Installer\", StringComparison.OrdinalIgnoreCase);
        }

        /// <summary>
        /// Returns true if an existing file or directory at <paramref name="path"/> is a reparse point
        /// (symbolic link, junction, mount point, etc.). Supports extended-length paths (≥260 chars).
        /// </summary>
        public static bool IsReparsePoint(string? path)
        {
            if (string.IsNullOrWhiteSpace(path))
                return false;

            try
            {
                string longPath = Services.FileSystemHelper.ToLongPath(path);
                var attributes = File.GetAttributes(longPath);
                return (attributes & FileAttributes.ReparsePoint) != 0;
            }
            catch (Exception ex) when (ex is FileNotFoundException or DirectoryNotFoundException)
            {
                return false;
            }
            catch
            {
                // Fail closed: if attributes of an existing/inaccessible path cannot be read, treat as unsafe
                return true;
            }
        }

        /// <summary>
        /// Fail-closed check: returns true if path is a reparse point OR its attributes cannot be verified safely.
        /// Returns false ONLY when path either does not exist or is verified to be a non-reparse entry.
        /// </summary>
        public static bool IsReparsePointOrUnreadable(string? path) => IsReparsePoint(path);

        private static bool IsProtectedWindowsPathNormalized(string normalized)
        {
            string? root = Path.GetPathRoot(normalized);
            if (!string.IsNullOrEmpty(root) &&
                normalized.TrimEnd('\\', '/').Equals(root.TrimEnd('\\', '/'), StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }

            if (ProtectedPaths.Contains(normalized))
                return true;

            foreach (var prefix in ProtectedPrefixes)
            {
                if (normalized.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
                    return true;

                // Match directory itself without trailing separator (zero string allocation)
                if (normalized.Length == prefix.Length - 1 &&
                    prefix[prefix.Length - 1] == Path.DirectorySeparatorChar &&
                    prefix.StartsWith(normalized, StringComparison.OrdinalIgnoreCase))
                {
                    return true;
                }
            }

            return false;
        }

        private void RefreshExclusionsIfNeeded()
        {
            var foldersList = _settings.ExcludedFolders;
            var filesList = _settings.ExcludedFiles;
            var extsList = _settings.ExcludedExtensions;

            int folderCount = foldersList?.Count ?? 0;
            int fileCount = filesList?.Count ?? 0;
            int extCount = extsList?.Count ?? 0;

            if (ReferenceEquals(foldersList, _cachedFoldersRef) &&
                ReferenceEquals(filesList, _cachedFilesRef) &&
                ReferenceEquals(extsList, _cachedExtsRef) &&
                folderCount == _cachedFolderCount &&
                fileCount == _cachedFileCount &&
                extCount == _cachedExtCount)
            {
                return;
            }

            lock (_exclusionSync)
            {
                foldersList = _settings.ExcludedFolders;
                filesList = _settings.ExcludedFiles;
                extsList = _settings.ExcludedExtensions;
                folderCount = foldersList?.Count ?? 0;
                fileCount = filesList?.Count ?? 0;
                extCount = extsList?.Count ?? 0;

                if (ReferenceEquals(foldersList, _cachedFoldersRef) &&
                    ReferenceEquals(filesList, _cachedFilesRef) &&
                    ReferenceEquals(extsList, _cachedExtsRef) &&
                    folderCount == _cachedFolderCount &&
                    fileCount == _cachedFileCount &&
                    extCount == _cachedExtCount)
                {
                    return;
                }

                string[] newFolders;
                if (folderCount > 0)
                {
                    var folders = new List<string>(folderCount);
                    foreach (var f in foldersList!)
                    {
                        if (TryNormalizePath(f, out var norm))
                            folders.Add(norm.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar));
                    }
                    newFolders = folders.ToArray();
                }
                else
                {
                    newFolders = Array.Empty<string>();
                }

                var newFiles = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                if (fileCount > 0)
                {
                    foreach (var f in filesList!)
                    {
                        if (TryNormalizePath(f, out var norm))
                            newFiles.Add(norm);
                    }
                }

                var newExts = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                if (extCount > 0)
                {
                    foreach (var ext in extsList!)
                    {
                        if (string.IsNullOrWhiteSpace(ext)) continue;
                        string cleaned = ext.Trim().TrimStart('*');
                        if (string.IsNullOrWhiteSpace(cleaned)) continue;
                        newExts.Add(cleaned.StartsWith('.') ? cleaned : "." + cleaned);
                    }
                }

                _normalizedExcludedFolders = newFolders;
                _normalizedExcludedFiles = newFiles;
                _normalizedExcludedExtensions = newExts;
                _cachedFoldersRef = foldersList;
                _cachedFilesRef = filesList;
                _cachedExtsRef = extsList;
                _cachedFolderCount = folderCount;
                _cachedFileCount = fileCount;
                _cachedExtCount = extCount;
            }
        }

        private bool IsExcluded(string normalizedPath)
        {
            RefreshExclusionsIfNeeded();

            // Fast-path when no exclusions configured (zero allocations per file!)
            if (_normalizedExcludedFolders.Length == 0 &&
                _normalizedExcludedFiles.Count == 0 &&
                _normalizedExcludedExtensions.Count == 0)
            {
                return false;
            }

            foreach (var cleanExcluded in _normalizedExcludedFolders)
            {
                if (normalizedPath.Equals(cleanExcluded, StringComparison.OrdinalIgnoreCase) ||
                    (normalizedPath.Length > cleanExcluded.Length &&
                     normalizedPath[cleanExcluded.Length] == Path.DirectorySeparatorChar &&
                     normalizedPath.StartsWith(cleanExcluded, StringComparison.OrdinalIgnoreCase)))
                {
                    return true;
                }
            }

            if (_normalizedExcludedFiles.Count > 0 && _normalizedExcludedFiles.Contains(normalizedPath))
                return true;

            if (_normalizedExcludedExtensions.Count > 0)
            {
                string ext = Path.GetExtension(normalizedPath);
                if (!string.IsNullOrEmpty(ext) && _normalizedExcludedExtensions.Contains(ext))
                    return true;
            }

            return false;
        }
    }
}
