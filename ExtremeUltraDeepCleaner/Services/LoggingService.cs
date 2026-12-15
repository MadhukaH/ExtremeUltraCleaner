using System.IO;
using System.Text;
using ExtremeUltraDeepCleaner.Models;

namespace ExtremeUltraDeepCleaner.Services
{
    /// <summary>
    /// Structured logging service with size-bounded rotation (default 10 MB per log file, up to 5 rotated files per day)
    /// and retention-based purging. Writes to Logs/app-{date}.log and Logs/crash-{date}.log.
    /// </summary>
    public class LoggingService
    {
        public const long DefaultMaxLogFileBytes = 10L * 1024 * 1024; // 10 MB
        public const int DefaultMaxRotatedFiles = 5;

        private readonly string _logDir;
        private readonly long _maxFileSizeBytes;
        private readonly int _maxRotatedFiles;
        private readonly object _lock = new();
        private bool _dirEnsured;
        private string? _trackedLogPath;
        private long _trackedLogSize;

        /// <summary>Controls whether Debug entries are persisted. Can be toggled dynamically from Settings.</summary>
        public bool DetailedLogs { get; set; }

        public string LogDirectory => _logDir;
        public long MaxFileSizeBytes => _maxFileSizeBytes;

        public LoggingService(
            string logDirectory,
            bool detailedLogs = false,
            long maxFileSizeBytes = DefaultMaxLogFileBytes,
            int maxRotatedFiles = DefaultMaxRotatedFiles)
        {
            _logDir = logDirectory;
            DetailedLogs = detailedLogs;
            _maxFileSizeBytes = Math.Max(1024, maxFileSizeBytes);
            _maxRotatedFiles = Math.Clamp(maxRotatedFiles, 1, 20);
            EnsureDirectory();
        }

        private string GetAppLogFile(DateTime now) => Path.Combine(_logDir, $"app-{now:yyyy-MM-dd}.log");
        private string GetCrashLogFile(DateTime now) => Path.Combine(_logDir, $"crash-{now:yyyy-MM-dd}.log");

        public void Debug(string category, string message) { if (DetailedLogs) Write(LogLevel.Debug, category, message); }
        public void Info(string category, string message) => Write(LogLevel.Info, category, message);
        public void Success(string category, string message) => Write(LogLevel.Success, category, message);
        public void Warning(string category, string message) => Write(LogLevel.Warning, category, message);
        public void Error(string category, string message) => Write(LogLevel.Error, category, message);

        public void WriteCrashLog(Exception ex)
        {
            try
            {
                lock (_lock)
                {
                    EnsureDirectory();
                    DateTime now = DateTime.Now;
                    string entry = $"[{now:yyyy-MM-dd HH:mm:ss}] [CRASH]\n{ex}\n---\n";
                    File.AppendAllText(GetCrashLogFile(now), entry, Encoding.UTF8);
                }
            }
            catch { /* Cannot log logging errors */ }
        }

        private void Write(LogLevel level, string category, string message)
        {
            try
            {
                lock (_lock)
                {
                    if (!_dirEnsured)
                        EnsureDirectory();

                    DateTime now = DateTime.Now;
                    string logFile = GetAppLogFile(now);
                    string label = level switch
                    {
                        LogLevel.Debug   => "DEBUG",
                        LogLevel.Success => "SUCCESS",
                        LogLevel.Warning => "WARNING",
                        LogLevel.Error   => "ERROR",
                        _                => "INFO"
                    };
                    string entry = $"[{now:HH:mm:ss}] [{label,-7}] [{category}] {message}\n";
                    int entryBytes = Encoding.UTF8.GetByteCount(entry);

                    if (!string.Equals(_trackedLogPath, logFile, StringComparison.OrdinalIgnoreCase))
                    {
                        _trackedLogPath = logFile;
                        _trackedLogSize = File.Exists(logFile) ? new FileInfo(logFile).Length : 0;
                    }

                    if (_trackedLogSize > 0 && _trackedLogSize + entryBytes > _maxFileSizeBytes)
                    {
                        RotateLogFiles(logFile);
                        _trackedLogSize = 0;
                    }

                    try
                    {
                        File.AppendAllText(logFile, entry, Encoding.UTF8);
                    }
                    catch (DirectoryNotFoundException)
                    {
                        _dirEnsured = false;
                        EnsureDirectory();
                        File.AppendAllText(logFile, entry, Encoding.UTF8);
                    }

                    _trackedLogSize += entryBytes;
                }
            }
            catch { /* Never crash due to logging */ }
        }

        private void RotateLogFiles(string baseLogPath)
        {
            try
            {
                string ext = Path.GetExtension(baseLogPath);
                string stem = baseLogPath[..^ext.Length];

                string oldest = $"{stem}.{_maxRotatedFiles}{ext}";
                if (File.Exists(oldest))
                    File.Delete(oldest);

                for (int i = _maxRotatedFiles - 1; i >= 1; i--)
                {
                    string src = $"{stem}.{i}{ext}";
                    string dst = $"{stem}.{i + 1}{ext}";
                    if (File.Exists(src))
                        File.Move(src, dst, overwrite: true);
                }

                if (File.Exists(baseLogPath))
                    File.Move(baseLogPath, $"{stem}.1{ext}", overwrite: true);
            }
            catch
            {
                // If rotation fails (e.g., external viewer holds a lock), continue without throwing
            }
        }

        private void EnsureDirectory()
        {
            try
            {
                Directory.CreateDirectory(_logDir);
                _dirEnsured = true;
            }
            catch
            {
                _dirEnsured = false;
            }
        }

        /// <summary>Deletes log files (including rotated logs) older than the specified number of days.</summary>
        public void PurgeOldLogs(int retentionDays)
        {
            if (retentionDays < 1) retentionDays = 1;
            try
            {
                if (!Directory.Exists(_logDir)) return;
                var cutoff = DateTime.Now.AddDays(-retentionDays);
                foreach (var file in Directory.EnumerateFiles(_logDir, "*.log"))
                {
                    try
                    {
                        if (new FileInfo(file).LastWriteTime < cutoff)
                            File.Delete(file);
                    }
                    catch { }
                }
            }
            catch { }
        }
    }
}
