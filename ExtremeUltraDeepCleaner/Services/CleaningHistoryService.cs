using System.IO;
using System.Text.Json;
using ExtremeUltraDeepCleaner.Models;

namespace ExtremeUltraDeepCleaner.Services
{
    /// <summary>
    /// Persists and retrieves cleaning session history as JSON using crash-safe atomic writes (.tmp + WriteThrough + .bak)
    /// with automatic corruption recovery and thread-safe serialization.
    /// </summary>
    public class CleaningHistoryService
    {
        private readonly string _historyFilePath;
        private readonly LoggingService _logger;
        private readonly SemaphoreSlim _ioLock = new(1, 1);
        private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true };

        public string HistoryFilePath => _historyFilePath;

        public CleaningHistoryService(string appDataPath, LoggingService logger)
        {
            _historyFilePath = Path.Combine(appDataPath, "history.json");
            _logger = logger;
        }

        /// <summary>Loads all cleaning sessions from disk, recovering from .bak if primary history is corrupted.</summary>
        public async Task<List<CleaningSession>> LoadAsync()
        {
            await _ioLock.WaitAsync().ConfigureAwait(false);
            try
            {
                return await LoadUnlockedAsync().ConfigureAwait(false);
            }
            finally
            {
                _ioLock.Release();
            }
        }

        private async Task<List<CleaningSession>> LoadUnlockedAsync()
        {
            try
            {
                var (loaded, _, primaryCorrupted) = await AtomicFileHelper.LoadWithRecoveryAsync(
                    _historyFilePath,
                    json => JsonSerializer.Deserialize<List<CleaningSession>>(json, JsonOptions),
                    warn => _logger.Warning("History", warn)).ConfigureAwait(false);

                if (loaded != null)
                    return loaded;

                if (primaryCorrupted)
                    _logger.Warning("History", "No valid history backup available; starting with empty history.");

                return new List<CleaningSession>();
            }
            catch (Exception ex)
            {
                _logger.Error("History", $"Failed to load history: {ex.Message}");
                return new List<CleaningSession>();
            }
        }

        /// <summary>Atomically appends a session to the history file under lock.</summary>
        public async Task SaveSessionAsync(CleaningSession session, int retentionDays = 90)
        {
            await _ioLock.WaitAsync().ConfigureAwait(false);
            try
            {
                if (retentionDays < 1) retentionDays = 1;

                var sessions = await LoadUnlockedAsync().ConfigureAwait(false);
                sessions.Add(session);

                // Apply retention policy
                var cutoff = DateTime.Now.AddDays(-retentionDays);
                sessions = sessions.Where(s => s.StartTime >= cutoff).OrderByDescending(s => s.StartTime).ToList();

                string json = JsonSerializer.Serialize(sessions, JsonOptions);
                await AtomicFileHelper.WriteAtomicTextAsync(_historyFilePath, json).ConfigureAwait(false);
                _logger.Info("History", $"Session saved: {session.FormattedBytesRecovered} recovered");
            }
            catch (Exception ex)
            {
                _logger.Error("History", $"Failed to save session: {ex.Message}");
            }
            finally
            {
                _ioLock.Release();
            }
        }

        /// <summary>Clears all saved history and its backup file atomically under lock.</summary>
        public async Task ClearAllAsync()
        {
            await _ioLock.WaitAsync().ConfigureAwait(false);
            try
            {
                if (File.Exists(_historyFilePath))
                    File.Delete(_historyFilePath);

                string backupPath = AtomicFileHelper.GetBackupPath(_historyFilePath);
                if (File.Exists(backupPath))
                    File.Delete(backupPath);

                _logger.Info("History", "History cleared");
            }
            catch (Exception ex)
            {
                _logger.Error("History", $"Failed to clear history: {ex.Message}");
            }
            finally
            {
                _ioLock.Release();
            }
        }

        /// <summary>Gets the total bytes recovered across all sessions.</summary>
        public async Task<long> GetLifetimeBytesRecoveredAsync()
        {
            var sessions = await LoadAsync().ConfigureAwait(false);
            return sessions.Sum(s => s.TotalBytesRecovered);
        }
    }
}
