namespace ExtremeUltraDeepCleaner.Models
{
    /// <summary>
    /// Log message severity levels.
    /// </summary>
    public enum LogLevel
    {
        Debug,
        Info,
        Success,
        Warning,
        Error
    }

    /// <summary>
    /// Represents a single structured log entry.
    /// </summary>
    public class LogEntry
    {
        /// <summary>Timestamp when the log was created.</summary>
        public DateTime Timestamp { get; set; }

        /// <summary>Log message text.</summary>
        public string Message { get; set; } = string.Empty;

        /// <summary>Severity level of the log.</summary>
        public LogLevel Level { get; set; }

        /// <summary>Category / rule name that produced this log entry.</summary>
        public string Category { get; set; } = string.Empty;

        /// <summary>Formatted timestamp for display.</summary>
        public string FormattedTime => Timestamp.ToString("HH:mm:ss");

        /// <summary>Color for the log level (for UI binding).</summary>
        public string LevelColor => Level switch
        {
            LogLevel.Debug   => "#666666",
            LogLevel.Success => "#4CAF50",
            LogLevel.Warning => "#FF9800",
            LogLevel.Error   => "#F44336",
            _                => "#FFFFFF"
        };

        /// <summary>Icon for the log level.</summary>
        public string LevelIcon => Level switch
        {
            LogLevel.Debug   => "·",
            LogLevel.Success => "✓",
            LogLevel.Warning => "⚠",
            LogLevel.Error   => "✗",
            _                => "•"
        };

        /// <summary>Short level label for structured display.</summary>
        public string LevelLabel => Level switch
        {
            LogLevel.Debug   => "DEBUG",
            LogLevel.Info    => "INFO",
            LogLevel.Success => "SUCCESS",
            LogLevel.Warning => "WARNING",
            LogLevel.Error   => "ERROR",
            _                => "INFO"
        };
    }
}
