using System.IO;
using System.Text;

namespace ExtremeUltraDeepCleaner.Services
{
    /// <summary>
    /// Provides crash-safe atomic file writes (temp-file + WriteThrough flush + atomic replace with .bak backup)
    /// and automatic corruption recovery from backup files.
    /// </summary>
    internal static class AtomicFileHelper
    {
        public static string GetBackupPath(string targetPath) => targetPath + ".bak";
        public static string GetCorruptedPath(string targetPath) => targetPath + ".corrupted";

        /// <summary>
        /// Writes UTF-8 text to a uniquely named temporary sibling file, flushes to disk with WriteThrough,
        /// and atomically replaces <paramref name="targetPath"/> while preserving the previous version as .bak.
        /// </summary>
        public static async Task WriteAtomicTextAsync(string targetPath, string content, CancellationToken ct = default)
        {
            string? dir = Path.GetDirectoryName(targetPath);
            if (!string.IsNullOrWhiteSpace(dir))
                Directory.CreateDirectory(dir);

            string tempPath = $"{targetPath}.{Guid.NewGuid():N}.tmp";
            string backupPath = GetBackupPath(targetPath);

            try
            {
                byte[] utf8Bytes = Encoding.UTF8.GetBytes(content);
                using (var fs = new FileStream(
                    tempPath,
                    FileMode.CreateNew,
                    FileAccess.Write,
                    FileShare.None,
                    bufferSize: 4096,
                    options: FileOptions.Asynchronous | FileOptions.WriteThrough))
                {
                    await fs.WriteAsync(utf8Bytes, ct).ConfigureAwait(false);
                    await fs.FlushAsync(ct).ConfigureAwait(false);
                    fs.Flush(flushToDisk: true);
                }

                if (File.Exists(targetPath))
                {
                    // Native Win32 ReplaceFileW: atomically swaps temp -> target and moves old target -> .bak
                    File.Replace(tempPath, targetPath, backupPath, ignoreMetadataErrors: true);
                }
                else
                {
                    File.Move(tempPath, targetPath, overwrite: true);
                }
            }
            catch
            {
                try { if (File.Exists(tempPath)) File.Delete(tempPath); } catch { }
                throw;
            }
        }

        /// <summary>
        /// Reads and deserializes <paramref name="targetPath"/>. If the primary file is corrupted or missing,
        /// preserves the corrupted copy as .corrupted and automatically recovers from .bak when available.
        /// </summary>
        public static async Task<(T? Value, bool RecoveredFromBackup, bool PrimaryWasCorrupted)> LoadWithRecoveryAsync<T>(
            string targetPath,
            Func<string, T?> deserialize,
            Action<string>? onWarning = null)
        {
            bool primaryCorrupted = false;

            if (File.Exists(targetPath))
            {
                try
                {
                    string json = await File.ReadAllTextAsync(targetPath).ConfigureAwait(false);
                    if (!string.IsNullOrWhiteSpace(json))
                    {
                        var parsed = deserialize(json);
                        if (parsed != null)
                            return (parsed, false, false);
                    }
                    primaryCorrupted = true;
                    onWarning?.Invoke($"Primary file '{Path.GetFileName(targetPath)}' was empty or invalid.");
                }
                catch (Exception ex)
                {
                    primaryCorrupted = true;
                    onWarning?.Invoke($"Primary file '{Path.GetFileName(targetPath)}' is corrupted ({ex.Message}).");
                }

                if (primaryCorrupted)
                {
                    PreserveCorruptedFile(targetPath);
                }
            }

            string backupPath = GetBackupPath(targetPath);
            if (File.Exists(backupPath))
            {
                try
                {
                    string backupJson = await File.ReadAllTextAsync(backupPath).ConfigureAwait(false);
                    if (!string.IsNullOrWhiteSpace(backupJson))
                    {
                        var recovered = deserialize(backupJson);
                        if (recovered != null)
                        {
                            try { File.Copy(backupPath, targetPath, overwrite: true); } catch { }
                            onWarning?.Invoke($"Recovered '{Path.GetFileName(targetPath)}' from backup file.");
                            return (recovered, true, primaryCorrupted);
                        }
                    }
                }
                catch (Exception ex)
                {
                    onWarning?.Invoke($"Backup file '{Path.GetFileName(backupPath)}' could not be read ({ex.Message}).");
                }
            }

            return (default, false, primaryCorrupted);
        }

        /// <summary>Synchronous variant for UI-thread startup loads.</summary>
        public static (T? Value, bool RecoveredFromBackup, bool PrimaryWasCorrupted) LoadWithRecoverySync<T>(
            string targetPath,
            Func<string, T?> deserialize,
            Action<string>? onWarning = null)
        {
            bool primaryCorrupted = false;

            if (File.Exists(targetPath))
            {
                try
                {
                    string json = File.ReadAllText(targetPath);
                    if (!string.IsNullOrWhiteSpace(json))
                    {
                        var parsed = deserialize(json);
                        if (parsed != null)
                            return (parsed, false, false);
                    }
                    primaryCorrupted = true;
                    onWarning?.Invoke($"Primary file '{Path.GetFileName(targetPath)}' was empty or invalid.");
                }
                catch (Exception ex)
                {
                    primaryCorrupted = true;
                    onWarning?.Invoke($"Primary file '{Path.GetFileName(targetPath)}' is corrupted ({ex.Message}).");
                }

                if (primaryCorrupted)
                {
                    PreserveCorruptedFile(targetPath);
                }
            }

            string backupPath = GetBackupPath(targetPath);
            if (File.Exists(backupPath))
            {
                try
                {
                    string backupJson = File.ReadAllText(backupPath);
                    if (!string.IsNullOrWhiteSpace(backupJson))
                    {
                        var recovered = deserialize(backupJson);
                        if (recovered != null)
                        {
                            try { File.Copy(backupPath, targetPath, overwrite: true); } catch { }
                            onWarning?.Invoke($"Recovered '{Path.GetFileName(targetPath)}' from backup file.");
                            return (recovered, true, primaryCorrupted);
                        }
                    }
                }
                catch (Exception ex)
                {
                    onWarning?.Invoke($"Backup file '{Path.GetFileName(backupPath)}' could not be read ({ex.Message}).");
                }
            }

            return (default, false, primaryCorrupted);
        }

        private static void PreserveCorruptedFile(string targetPath)
        {
            try
            {
                if (File.Exists(targetPath))
                    File.Copy(targetPath, GetCorruptedPath(targetPath), overwrite: true);
            }
            catch { }
        }
    }
}
