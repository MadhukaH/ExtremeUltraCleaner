using System.IO;
using System.Text.Json;
using ExtremeUltraDeepCleaner.Models;

namespace ExtremeUltraDeepCleaner.Services
{
    /// <summary>
    /// Persists and retrieves AppSettings as JSON using crash-safe atomic writes (.tmp + WriteThrough + .bak)
    /// with automatic corruption recovery and thread-safe serialization.
    /// </summary>
    public class SettingsService
    {
        private readonly string _settingsFilePath;
        private readonly LoggingService _logger;
        private readonly SemaphoreSlim _ioLock = new(1, 1);
        private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true };

        public string SettingsFilePath => _settingsFilePath;

        public SettingsService(string appDataPath, LoggingService logger)
        {
            _settingsFilePath = Path.Combine(appDataPath, "settings.json");
            _logger = logger;
        }

        /// <summary>Loads settings from disk, automatically recovering from .bak if corrupted, or returning defaults.</summary>
        public async Task<AppSettings> LoadAsync()
        {
            await _ioLock.WaitAsync().ConfigureAwait(false);
            try
            {
                var (loaded, _, primaryCorrupted) = await AtomicFileHelper.LoadWithRecoveryAsync(
                    _settingsFilePath,
                    json => JsonSerializer.Deserialize<AppSettings>(json, JsonOptions),
                    warn => _logger.Warning("Settings", warn)).ConfigureAwait(false);

                if (loaded != null)
                {
                    NormalizeSettings(loaded);
                    return loaded;
                }

                if (primaryCorrupted)
                    _logger.Warning("Settings", "No valid backup available; reverting to safe default settings.");

                return new AppSettings();
            }
            catch (Exception ex)
            {
                _logger.Warning("Settings", $"Could not load settings ({ex.Message}), using defaults");
                return new AppSettings();
            }
            finally
            {
                _ioLock.Release();
            }
        }

        /// <summary>Loads settings synchronously without risking WPF UI deadlocks, with automatic .bak recovery.</summary>
        public AppSettings LoadSync()
        {
            _ioLock.Wait();
            try
            {
                var (loaded, _, primaryCorrupted) = AtomicFileHelper.LoadWithRecoverySync(
                    _settingsFilePath,
                    json => JsonSerializer.Deserialize<AppSettings>(json, JsonOptions),
                    warn => _logger.Warning("Settings", warn));

                if (loaded != null)
                {
                    NormalizeSettings(loaded);
                    return loaded;
                }

                if (primaryCorrupted)
                    _logger.Warning("Settings", "No valid backup available; reverting to safe default settings.");

                return new AppSettings();
            }
            catch (Exception ex)
            {
                _logger.Warning("Settings", $"Could not load settings ({ex.Message}), using defaults");
                return new AppSettings();
            }
            finally
            {
                _ioLock.Release();
            }
        }

        /// <summary>Atomically saves settings to disk with WriteThrough flush and .bak backup preservation.</summary>
        public async Task SaveAsync(AppSettings settings)
        {
            await _ioLock.WaitAsync().ConfigureAwait(false);
            try
            {
                NormalizeSettings(settings);
                string json = JsonSerializer.Serialize(settings, JsonOptions);
                await AtomicFileHelper.WriteAtomicTextAsync(_settingsFilePath, json).ConfigureAwait(false);
                _logger.Info("Settings", "Settings saved");
            }
            catch (Exception ex)
            {
                _logger.Error("Settings", $"Failed to save settings: {ex.Message}");
                throw;
            }
            finally
            {
                _ioLock.Release();
            }
        }

        private static void NormalizeSettings(AppSettings settings)
        {
            settings.HistoryRetentionDays = Math.Clamp(settings.HistoryRetentionDays, 1, 3650);
            settings.LogRetentionDays = Math.Clamp(settings.LogRetentionDays, 1, 365);
            settings.ExcludedFolders ??= new List<string>();
            settings.ExcludedFiles ??= new List<string>();
            settings.ExcludedExtensions ??= new List<string>();
            if (string.IsNullOrWhiteSpace(settings.Theme))
                settings.Theme = "Dark";
        }
    }
}
