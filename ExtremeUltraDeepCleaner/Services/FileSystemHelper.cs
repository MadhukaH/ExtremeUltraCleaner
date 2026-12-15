using ExtremeUltraDeepCleaner.Helpers;
using System.IO;
using System.IO.Enumeration;

namespace ExtremeUltraDeepCleaner.Services
{
    /// <summary>Result of attempting to delete a single file safely.</summary>
    public sealed record FileDeleteResult(
        bool Deleted,
        long BytesFreed,
        bool WasSkipped,
        string? ErrorMessage);

    /// <summary>Result of scanning a directory safely without mutating any files.</summary>
    public sealed record DirectoryScanResult(
        long TotalBytes,
        int FileCount,
        int SkippedCount,
        List<string> Errors);

    /// <summary>Result of safely cleaning or emptying a directory.</summary>
    public sealed record DirectoryCleanResult(
        long BytesFreed,
        int FilesDeleted,
        int FilesSkipped,
        List<string> Errors,
        bool WasCancelled = false);

    /// <summary>
    /// Helper class for safe, cancellable, reparse-point-aware file system operations.
    /// Every delete operation validates against protected system paths, reparse points, and user exclusions.
    /// </summary>
    public static class FileSystemHelper
    {
        /// <summary>Upper bound on detailed error strings stored per directory operation to avoid unbounded memory/history growth.</summary>
        public const int MaxDetailedErrors = 200;

        private static void AddBoundedError(List<string> errors, ref int omittedCount, string message)
        {
            if (errors.Count < MaxDetailedErrors)
                errors.Add(message);
            else
                omittedCount++;
        }

        private static void FinalizeBoundedErrors(List<string> errors, int omittedCount)
        {
            if (omittedCount > 0)
                errors.Add($"... and {omittedCount:N0} additional error(s) omitted.");
        }
        /// <summary>
        /// Quickly checks if a directory exists without throwing.
        /// </summary>
        public static bool DirectoryExistsFast(string? path)
        {
            if (string.IsNullOrWhiteSpace(path)) return false;
            try { return Directory.Exists(ToLongPath(path)); }
            catch { return false; }
        }

        /// <summary>
        /// Checks if the application has write access to a directory without leaving stray files behind.
        /// </summary>
        public static bool HasWriteAccess(string? path)
        {
            if (string.IsNullOrWhiteSpace(path) || !DirectoryExistsFast(path))
                return false;

            string? testFile = null;
            try
            {
                string longDir = ToLongPath(path);
                testFile = Path.Combine(longDir, $"_eudc_access_{Guid.NewGuid():N}.tmp");
                using (File.Create(testFile, 1, FileOptions.DeleteOnClose))
                {
                    return true;
                }
            }
            catch
            {
                return false;
            }
            finally
            {
                if (testFile != null)
                {
                    try { if (File.Exists(testFile)) File.Delete(testFile); }
                    catch { }
                }
            }
        }

        /// <summary>
        /// Calculates the total size of a directory synchronously using safe, non-reparse-following traversal.
        /// </summary>
        public static long GetDirectorySize(string path, SafePathValidator? validator = null)
        {
            return ScanDirectory(path, validator).TotalBytes;
        }

        /// <summary>
        /// Calculates directory size asynchronously with cancellation and reparse-point protection.
        /// </summary>
        public static async Task<long> GetDirectorySizeAsync(
            string path,
            CancellationToken cancellationToken = default,
            SafePathValidator? validator = null)
        {
            var scan = await ScanDirectoryAsync(path, validator, "*", true, null, cancellationToken).ConfigureAwait(false);
            return scan.TotalBytes;
        }

        /// <summary>
        /// Scans a directory synchronously without mutating files, respecting reparse points and optional exclusions.
        /// Uses single-pass <see cref="FileSystemEnumerable{TResult}"/> when no custom <see cref="FileInfo"/> filter is provided
        /// so file size and attributes are read directly from Windows FindNextFile metadata without redundant per-file syscalls.
        /// </summary>
        public static DirectoryScanResult ScanDirectory(
            string directoryPath,
            SafePathValidator? validator = null,
            string searchPattern = "*",
            bool recursive = true,
            Func<FileInfo, bool>? fileFilter = null,
            CancellationToken cancellationToken = default)
        {
            long totalBytes = 0;
            int fileCount = 0;
            int skippedCount = 0;
            int omittedErrors = 0;
            var errors = new List<string>();

            if (!SafePathValidator.TryNormalizePath(directoryPath, out string normalizedRoot))
                return new DirectoryScanResult(0, 0, 0, errors);

            string longRoot = ToLongPath(normalizedRoot);
            if (!Directory.Exists(longRoot))
                return new DirectoryScanResult(0, 0, 0, errors);

            if (SafePathValidator.IsReparsePointOrUnreadable(longRoot))
            {
                skippedCount++;
                AddBoundedError(errors, ref omittedErrors, $"Skipped reparse point directory: {normalizedRoot}");
                FinalizeBoundedErrors(errors, omittedErrors);
                return new DirectoryScanResult(0, 0, skippedCount, errors);
            }

            bool matchAll = string.IsNullOrEmpty(searchPattern) || string.Equals(searchPattern, "*", StringComparison.Ordinal);
            var enumOptions = new EnumerationOptions
            {
                RecurseSubdirectories = false,
                AttributesToSkip = 0, // Must inspect Hidden, System, and ReparsePoint entries explicitly
                IgnoreInaccessible = false
            };

            var dirs = new Stack<string>();
            dirs.Push(normalizedRoot);

            while (dirs.Count > 0)
            {
                cancellationToken.ThrowIfCancellationRequested();
                string currentDir = dirs.Pop();
                string longCurrentDir = ToLongPath(currentDir);

                try
                {
                    var entries = new FileSystemEnumerable<(string Name, FileAttributes Attrs, bool IsDir, long Length)>(
                        longCurrentDir,
                        static (ref FileSystemEntry entry) =>
                            (entry.FileName.ToString(), entry.Attributes, entry.IsDirectory, entry.IsDirectory ? 0L : entry.Length),
                        enumOptions);

                    foreach (var (name, attrs, isDir, length) in entries)
                    {
                        cancellationToken.ThrowIfCancellationRequested();
                        string fullPath = Path.Combine(currentDir, name);
                        bool isReparse = (attrs & FileAttributes.ReparsePoint) != 0;

                        if (isDir)
                        {
                            if (!recursive)
                                continue;

                            if (isReparse)
                            {
                                skippedCount++;
                                continue;
                            }

                            if (validator != null && !validator.IsSafeToDelete(fullPath, attrs))
                            {
                                skippedCount++;
                                continue;
                            }

                            dirs.Push(fullPath);
                            continue;
                        }

                        if (!matchAll && !FileSystemName.MatchesWin32Expression(searchPattern, name, ignoreCase: true))
                            continue;

                        if (isReparse)
                        {
                            skippedCount++;
                            continue;
                        }

                        if (validator != null && !validator.IsSafeToDelete(fullPath, attrs))
                        {
                            skippedCount++;
                            continue;
                        }

                        if (fileFilter != null)
                        {
                            try
                            {
                                var info = new FileInfo(ToLongPath(fullPath));
                                if (!fileFilter(info))
                                    continue;
                                totalBytes += info.Length;
                                fileCount++;
                            }
                            catch (Exception ex) when (ex is UnauthorizedAccessException or IOException or FileNotFoundException)
                            {
                                skippedCount++;
                                AddBoundedError(errors, ref omittedErrors, $"Cannot inspect file {fullPath}: {ex.Message}");
                            }
                        }
                        else
                        {
                            totalBytes += length;
                            fileCount++;
                        }
                    }
                }
                catch (Exception ex) when (ex is UnauthorizedAccessException or IOException or DirectoryNotFoundException)
                {
                    skippedCount++;
                    AddBoundedError(errors, ref omittedErrors, $"Cannot access directory {currentDir}: {ex.Message}");
                }
            }

            FinalizeBoundedErrors(errors, omittedErrors);
            return new DirectoryScanResult(totalBytes, fileCount, skippedCount, errors);
        }

        /// <summary>
        /// Scans a directory asynchronously without modifying files.
        /// </summary>
        public static Task<DirectoryScanResult> ScanDirectoryAsync(
            string directoryPath,
            SafePathValidator? validator = null,
            string searchPattern = "*",
            bool recursive = true,
            Func<FileInfo, bool>? fileFilter = null,
            CancellationToken cancellationToken = default)
        {
            return Task.Run(() =>
                ScanDirectory(directoryPath, validator, searchPattern, recursive, fileFilter, cancellationToken),
                cancellationToken);
        }

        /// <summary>
        /// Safely deletes a single file synchronously and returns full deletion diagnostics.
        /// Re-validates path safety, containment within <paramref name="expectedRootDirectory"/>,
        /// and absence of ancestor/leaf reparse points immediately prior to deletion (TOCTOU mitigation).
        /// Never reports success when deletion fails.
        /// </summary>
        public static FileDeleteResult SafeDeleteFileWithResult(
            string filePath,
            SafePathValidator? validator = null,
            string? expectedRootDirectory = null)
        {
            if (!SafePathValidator.TryNormalizePath(filePath, out string normalized))
                return new FileDeleteResult(false, 0, true, $"Invalid path: {filePath}");

            if (SafePathValidator.IsProtectedWindowsPath(normalized))
                return new FileDeleteResult(false, 0, true, $"Blocked protected path: {normalized}");

            if (!string.IsNullOrWhiteSpace(expectedRootDirectory))
            {
                if (!SafePathValidator.TryNormalizePath(expectedRootDirectory, out string normalizedRoot) ||
                    !SafePathValidator.IsContainedWithinRoot(normalized, normalizedRoot))
                {
                    return new FileDeleteResult(false, 0, true, $"Blocked path outside target root: {normalized}");
                }

                // TOCTOU mitigation: re-verify NO ancestor between target root and leaf was swapped for a junction/symlink
                if (SafePathValidator.HasReparsePointInPath(normalized, normalizedRoot))
                    return new FileDeleteResult(false, 0, true, $"Skipped reparse point in path: {normalized}");
            }
            else
            {
                // Even for direct single-file deletes, verify leaf and immediate parent are not reparse points
                if (SafePathValidator.HasReparsePointInPath(normalized, stopAtRoot: null))
                    return new FileDeleteResult(false, 0, true, $"Skipped reparse point in path: {normalized}");
            }

            if (validator != null && !validator.IsSafeToDelete(normalized))
                return new FileDeleteResult(false, 0, true, $"Skipped excluded or unsafe path: {normalized}");

            string longPath = ToLongPath(normalized);
            bool clearedReadOnly = false;
            FileAttributes originalAttrs = FileAttributes.Normal;

            try
            {
                if (!File.Exists(longPath))
                    return new FileDeleteResult(false, 0, false, null);

                originalAttrs = File.GetAttributes(longPath);
                if ((originalAttrs & FileAttributes.ReparsePoint) != 0)
                    return new FileDeleteResult(false, 0, true, $"Skipped reparse point file: {normalized}");

                long size = new FileInfo(longPath).Length;

                // Clear ReadOnly attribute on verified safe non-reparse files so cleanup succeeds cleanly
                if ((originalAttrs & FileAttributes.ReadOnly) != 0)
                {
                    File.SetAttributes(longPath, originalAttrs & ~FileAttributes.ReadOnly);
                    clearedReadOnly = true;
                }

                File.Delete(longPath);

                // Post-delete verification
                if (File.Exists(longPath))
                    return new FileDeleteResult(false, 0, true, $"File still exists after delete attempt: {normalized}");

                return new FileDeleteResult(true, size, false, null);
            }
            catch (Exception ex) when (ex is UnauthorizedAccessException or IOException or PathTooLongException)
            {
                if (clearedReadOnly)
                {
                    try { File.SetAttributes(longPath, originalAttrs); }
                    catch { }
                }
                return new FileDeleteResult(false, 0, true, $"{Path.GetFileName(normalized)}: {ex.Message}");
            }
            catch (Exception ex)
            {
                if (clearedReadOnly)
                {
                    try { File.SetAttributes(longPath, originalAttrs); }
                    catch { }
                }
                return new FileDeleteResult(false, 0, true, $"{Path.GetFileName(normalized)}: {ex.Message}");
            }
        }

        /// <summary>
        /// Safely deletes a single file asynchronously and returns detailed result (deleted flag, freed bytes, error).
        /// </summary>
        public static Task<FileDeleteResult> SafeDeleteFileWithResultAsync(
            string filePath,
            SafePathValidator? validator = null,
            CancellationToken cancellationToken = default)
        {
            cancellationToken.ThrowIfCancellationRequested();
            return Task.Run(() =>
            {
                cancellationToken.ThrowIfCancellationRequested();
                return SafeDeleteFileWithResult(filePath, validator);
            }, cancellationToken);
        }

        /// <summary>
        /// Safely deletes a single file synchronously. Returns exact bytes freed, or 0 on failure/skip.
        /// Prefer <see cref="SafeDeleteFileWithResult"/> when callers need skipped/error diagnostics.
        /// </summary>
        public static long SafeDeleteFile(string filePath, SafePathValidator? validator = null)
        {
            var result = SafeDeleteFileWithResult(filePath, validator);
            return result.Deleted ? result.BytesFreed : 0L;
        }

        /// <summary>
        /// Safely deletes a single file asynchronously and returns the actual byte size of the deleted file
        /// (0 if the file was missing, protected, locked, or could not be deleted).
        /// </summary>
        public static async Task<long> SafeDeleteFileAsync(
            string filePath,
            SafePathValidator? validator = null,
            CancellationToken cancellationToken = default)
        {
            var result = await SafeDeleteFileWithResultAsync(filePath, validator, cancellationToken).ConfigureAwait(false);
            return result.Deleted ? result.BytesFreed : 0L;
        }

        /// <summary>
        /// Safely empties a directory's contents without deleting the root directory itself.
        /// Backward-compatible tuple overload.
        /// </summary>
        public static async Task<(long BytesFreed, int FilesDeleted, int FilesSkipped, List<string> Errors)>
            SafeEmptyDirectoryAsync(string directoryPath, CancellationToken cancellationToken = default)
        {
            var result = await SafeEmptyDirectoryWithResultAsync(directoryPath, null, "*", true, null, cancellationToken)
                .ConfigureAwait(false);
            return (result.BytesFreed, result.FilesDeleted, result.FilesSkipped, result.Errors);
        }

        /// <summary>
        /// Safely empties a directory's contents while validating EVERY file and subdirectory against
        /// <paramref name="validator"/>, blocking reparse points, handling locked files, and removing only empty subdirectories.
        /// </summary>
        public static Task<DirectoryCleanResult> SafeEmptyDirectoryWithResultAsync(
            string directoryPath,
            SafePathValidator? validator = null,
            string searchPattern = "*",
            bool recursive = true,
            Func<FileInfo, bool>? fileFilter = null,
            CancellationToken cancellationToken = default)
        {
            return Task.Run(() =>
            {
                long bytesFreed = 0;
                int deleted = 0;
                int skipped = 0;
                int omittedErrors = 0;
                var errors = new List<string>();

                if (!SafePathValidator.TryNormalizePath(directoryPath, out string normalizedRoot))
                {
                    errors.Add($"Invalid directory path: {directoryPath}");
                    return new DirectoryCleanResult(0, 0, 0, errors);
                }

                if (SafePathValidator.IsProtectedWindowsPath(normalizedRoot))
                {
                    errors.Add($"Blocked protected directory: {normalizedRoot}");
                    return new DirectoryCleanResult(0, 0, 1, errors);
                }

                if (validator != null && !validator.IsSafeToDelete(normalizedRoot))
                {
                    errors.Add($"Directory blocked by SafePathValidator: {normalizedRoot}");
                    return new DirectoryCleanResult(0, 0, 1, errors);
                }

                string longRoot = ToLongPath(normalizedRoot);
                if (!Directory.Exists(longRoot))
                    return new DirectoryCleanResult(0, 0, 0, errors);

                if (SafePathValidator.IsReparsePointOrUnreadable(longRoot))
                {
                    errors.Add($"Refused to clean reparse point or unreadable directory: {normalizedRoot}");
                    return new DirectoryCleanResult(0, 0, 1, errors);
                }

                var dirsToVisit = new Stack<string>();
                var visitedSubDirs = new List<string>();
                dirsToVisit.Push(normalizedRoot);

                while (dirsToVisit.Count > 0)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    string currentDir = dirsToVisit.Pop();

                    // TOCTOU check: re-verify directory wasn't replaced with a junction/symlink before entering
                    if (SafePathValidator.HasReparsePointInPath(currentDir, normalizedRoot))
                    {
                        skipped++;
                        AddBoundedError(errors, ref omittedErrors, $"Skipped reparse point directory: {currentDir}");
                        continue;
                    }

                    string longCurrentDir = ToLongPath(currentDir);

                    // 1. Delete matching files in currentDir
                    IEnumerable<string> files;
                    try
                    {
                        files = Directory.EnumerateFiles(longCurrentDir, searchPattern, SearchOption.TopDirectoryOnly);
                    }
                    catch (Exception ex) when (ex is UnauthorizedAccessException or IOException or DirectoryNotFoundException)
                    {
                        skipped++;
                        AddBoundedError(errors, ref omittedErrors, $"Cannot access directory {currentDir}: {ex.Message}");
                        continue;
                    }

                    foreach (var rawFile in files)
                    {
                        cancellationToken.ThrowIfCancellationRequested();
                        string file = StripLongPathPrefix(rawFile);

                        if (fileFilter != null)
                        {
                            try
                            {
                                var info = new FileInfo(rawFile);
                                if (!fileFilter(info))
                                    continue;
                            }
                            catch (Exception ex)
                            {
                                skipped++;
                                AddBoundedError(errors, ref omittedErrors, $"Cannot inspect {Path.GetFileName(file)}: {ex.Message}");
                                continue;
                            }
                        }

                        var fileResult = SafeDeleteFileWithResult(file, validator, normalizedRoot);
                        if (fileResult.Deleted)
                        {
                            bytesFreed += fileResult.BytesFreed;
                            deleted++;
                        }
                        else if (fileResult.WasSkipped)
                        {
                            skipped++;
                            if (!string.IsNullOrWhiteSpace(fileResult.ErrorMessage))
                                AddBoundedError(errors, ref omittedErrors, fileResult.ErrorMessage);
                        }
                    }

                    if (!recursive)
                        continue;

                    // 2. Discover subdirectories without following reparse points
                    IEnumerable<string> subDirs;
                    try
                    {
                        subDirs = Directory.EnumerateDirectories(longCurrentDir, "*", SearchOption.TopDirectoryOnly);
                    }
                    catch (Exception ex) when (ex is UnauthorizedAccessException or IOException or DirectoryNotFoundException)
                    {
                        skipped++;
                        AddBoundedError(errors, ref omittedErrors, $"Cannot enumerate subdirectories in {currentDir}: {ex.Message}");
                        continue;
                    }

                    foreach (var rawSubDir in subDirs)
                    {
                        cancellationToken.ThrowIfCancellationRequested();
                        string subDir = StripLongPathPrefix(rawSubDir);

                        if (SafePathValidator.IsReparsePointOrUnreadable(rawSubDir))
                        {
                            skipped++;
                            AddBoundedError(errors, ref omittedErrors, $"Skipped reparse point directory: {subDir}");
                            continue;
                        }

                        if (!SafePathValidator.IsContainedWithinRoot(subDir, normalizedRoot) ||
                            SafePathValidator.IsProtectedWindowsPath(subDir) ||
                            (validator != null && !validator.IsSafeToDelete(subDir)))
                        {
                            skipped++;
                            continue;
                        }

                        dirsToVisit.Push(subDir);
                        visitedSubDirs.Add(subDir);
                    }
                }

                // 3. Remove empty subdirectories bottom-up (deepest paths first, NEVER recursive=true)
                if (recursive && fileFilter == null && searchPattern == "*")
                {
                    visitedSubDirs.Sort((a, b) => b.Length.CompareTo(a.Length));
                    foreach (var subDir in visitedSubDirs)
                    {
                        cancellationToken.ThrowIfCancellationRequested();
                        string longSub = ToLongPath(subDir);
                        try
                        {
                            if (!Directory.Exists(longSub)) continue;
                            if (SafePathValidator.HasReparsePointInPath(subDir, normalizedRoot)) continue;
                            if (Directory.EnumerateFileSystemEntries(longSub).Any()) continue;

                            var attrs = File.GetAttributes(longSub);
                            if ((attrs & FileAttributes.ReadOnly) != 0)
                                File.SetAttributes(longSub, attrs & ~FileAttributes.ReadOnly);

                            Directory.Delete(longSub, recursive: false);
                        }
                        catch (Exception ex) when (ex is UnauthorizedAccessException or IOException)
                        {
                            AddBoundedError(errors, ref omittedErrors, $"Could not remove empty directory {Path.GetFileName(subDir)}: {ex.Message}");
                        }
                    }
                }

                FinalizeBoundedErrors(errors, omittedErrors);
                return new DirectoryCleanResult(bytesFreed, deleted, skipped, errors);
            }, cancellationToken);
        }

        /// <summary>
        /// Safely deletes a directory and its safe contents, returning detailed results.
        /// Never traverses reparse points and never removes protected/excluded content.
        /// </summary>
        public static async Task<DirectoryCleanResult> SafeDeleteDirectoryWithResultAsync(
            string directoryPath,
            SafePathValidator? validator = null,
            CancellationToken cancellationToken = default)
        {
            var result = await SafeEmptyDirectoryWithResultAsync(directoryPath, validator, "*", true, null, cancellationToken)
                .ConfigureAwait(false);

            if (SafePathValidator.TryNormalizePath(directoryPath, out string normalized) &&
                !SafePathValidator.IsProtectedWindowsPath(normalized) &&
                (validator == null || validator.IsSafeToDelete(normalized)))
            {
                string longPath = ToLongPath(normalized);
                bool clearedReadOnly = false;
                FileAttributes originalAttrs = FileAttributes.Directory;
                try
                {
                    if (Directory.Exists(longPath) &&
                        !SafePathValidator.IsReparsePointOrUnreadable(longPath) &&
                        !Directory.EnumerateFileSystemEntries(longPath).Any())
                    {
                        originalAttrs = File.GetAttributes(longPath);
                        if ((originalAttrs & FileAttributes.ReadOnly) != 0)
                        {
                            File.SetAttributes(longPath, originalAttrs & ~FileAttributes.ReadOnly);
                            clearedReadOnly = true;
                        }

                        Directory.Delete(longPath, recursive: false);
                    }
                }
                catch (Exception ex) when (ex is UnauthorizedAccessException or IOException)
                {
                    if (clearedReadOnly)
                    {
                        try { File.SetAttributes(longPath, originalAttrs); } catch { }
                    }
                    result.Errors.Add($"Could not remove directory {normalized}: {ex.Message}");
                }
            }

            return result;
        }

        /// <summary>
        /// Safely deletes a directory recursively. Returns actual bytes freed.
        /// </summary>
        public static async Task<long> SafeDeleteDirectoryAsync(
            string directoryPath,
            CancellationToken cancellationToken = default,
            SafePathValidator? validator = null)
        {
            var result = await SafeDeleteDirectoryWithResultAsync(directoryPath, validator, cancellationToken)
                .ConfigureAwait(false);
            return result.BytesFreed;
        }

        /// <summary>
        /// Enumerates files safely without following reparse points and skipping inaccessible directories.
        /// </summary>
        public static IEnumerable<string> EnumerateFilesSafe(
            string path,
            string pattern = "*",
            SearchOption option = SearchOption.AllDirectories,
            SafePathValidator? validator = null,
            CancellationToken cancellationToken = default)
        {
            if (!SafePathValidator.TryNormalizePath(path, out string normalizedRoot))
                yield break;

            string longRoot = ToLongPath(normalizedRoot);
            if (!Directory.Exists(longRoot) || SafePathValidator.IsReparsePoint(longRoot))
                yield break;

            var dirs = new Stack<string>();
            dirs.Push(normalizedRoot);

            while (dirs.Count > 0)
            {
                cancellationToken.ThrowIfCancellationRequested();
                string currentDir = dirs.Pop();
                string longCurrent = ToLongPath(currentDir);

                List<string> currentFiles;
                try
                {
                    currentFiles = Directory.EnumerateFiles(longCurrent, pattern, SearchOption.TopDirectoryOnly).ToList();
                }
                catch
                {
                    continue;
                }

                foreach (var rawFile in currentFiles)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    string file = StripLongPathPrefix(rawFile);

                    if (SafePathValidator.IsReparsePoint(rawFile))
                        continue;

                    if (validator != null && !validator.IsSafeToDelete(file))
                        continue;

                    yield return file;
                }

                if (option != SearchOption.AllDirectories)
                    continue;

                List<string> subDirs;
                try
                {
                    subDirs = Directory.EnumerateDirectories(longCurrent, "*", SearchOption.TopDirectoryOnly).ToList();
                }
                catch
                {
                    continue;
                }

                foreach (var rawSub in subDirs)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    string sub = StripLongPathPrefix(rawSub);

                    if (SafePathValidator.IsReparsePoint(rawSub))
                        continue;

                    if (validator != null && !validator.IsSafeToDelete(sub))
                        continue;

                    dirs.Push(sub);
                }
            }
        }

        /// <summary>
        /// Enumerates top-level non-reparse directories safely.
        /// </summary>
        public static IEnumerable<string> EnumerateDirectoriesSafe(string path)
        {
            if (!SafePathValidator.TryNormalizePath(path, out string normalized))
                return Array.Empty<string>();

            try
            {
                string longPath = ToLongPath(normalized);
                if (!Directory.Exists(longPath) || SafePathValidator.IsReparsePoint(longPath))
                    return Array.Empty<string>();

                return Directory.EnumerateDirectories(longPath)
                    .Where(d => !SafePathValidator.IsReparsePoint(d))
                    .Select(StripLongPathPrefix)
                    .ToList();
            }
            catch
            {
                return Array.Empty<string>();
            }
        }

        /// <summary>
        /// Returns an extended-length path (\\?\ prefix) for paths approaching or exceeding 260 characters.
        /// </summary>
        public static string ToLongPath(string path)
        {
            if (string.IsNullOrWhiteSpace(path) || path.Length < 248)
                return path;

            if (path.StartsWith(@"\\?\", StringComparison.Ordinal))
                return path;

            if (path.StartsWith(@"\\", StringComparison.Ordinal))
                return @"\\?\UNC\" + path[2..];

            return @"\\?\" + path;
        }

        private static string StripLongPathPrefix(string path)
        {
            if (path.StartsWith(@"\\?\UNC\", StringComparison.Ordinal))
                return @"\\" + path[8..];
            if (path.StartsWith(@"\\?\", StringComparison.Ordinal))
                return path[4..];
            return path;
        }
    }
}
