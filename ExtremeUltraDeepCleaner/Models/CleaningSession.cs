namespace ExtremeUltraDeepCleaner.Models
{
    /// <summary>
    /// Complete record of a single cleaning session, persisted to history.
    /// </summary>
    public class CleaningSession
    {
        /// <summary>Unique session identifier.</summary>
        public Guid Id { get; set; } = Guid.NewGuid();

        /// <summary>Date and time the session started.</summary>
        public DateTime StartTime { get; set; }

        /// <summary>Date and time the session ended.</summary>
        public DateTime EndTime { get; set; }

        /// <summary>Total duration of the session.</summary>
        public TimeSpan Duration => EndTime - StartTime;

        /// <summary>Cleaning profile used (Safe, Deep, Custom).</summary>
        public string Profile { get; set; } = string.Empty;

        /// <summary>Total files deleted across all rules.</summary>
        public int TotalFilesDeleted { get; set; }

        /// <summary>Total files skipped across all rules.</summary>
        public int TotalFilesSkipped { get; set; }

        /// <summary>Total non-fatal errors encountered.</summary>
        public int TotalErrors { get; set; }

        /// <summary>Total bytes recovered.</summary>
        public long TotalBytesRecovered { get; set; }

        /// <summary>Whether the session was cancelled before completion.</summary>
        public bool WasCancelled { get; set; }

        /// <summary>Names of the cleaning tasks that were performed.</summary>
        public List<string> TasksPerformed { get; set; } = new();

        /// <summary>Individual per-rule results.</summary>
        public List<CleaningResult> Results { get; set; } = new();

        /// <summary>Formatted start time for display.</summary>
        public string FormattedStartTime => StartTime.ToString("yyyy-MM-dd HH:mm");

        /// <summary>Formatted duration for display.</summary>
        public string FormattedDuration => Duration.TotalMinutes < 1
            ? $"{Duration.TotalSeconds:F0}s"
            : $"{Duration.TotalMinutes:F1}m";

        /// <summary>Formatted bytes recovered for display.</summary>
        public string FormattedBytesRecovered => Helpers.ByteFormatter.Format(TotalBytesRecovered);
    }
}
