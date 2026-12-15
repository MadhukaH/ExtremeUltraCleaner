namespace ExtremeUltraDeepCleaner.Models
{
    /// <summary>
    /// Summary statistics for a completed cleaning operation.
    /// </summary>
    public class CleaningSummary
    {
        /// <summary>Total number of files deleted.</summary>
        public int TotalFilesDeleted { get; set; }

        /// <summary>Total number of files skipped (locked, excluded, or protected).</summary>
        public int TotalFilesSkipped { get; set; }

        /// <summary>Total number of non-fatal errors encountered.</summary>
        public int ErrorCount { get; set; }

        /// <summary>Total bytes freed (in bytes).</summary>
        public long TotalBytesFreed { get; set; }

        /// <summary>Time taken to complete all cleaning tasks.</summary>
        public TimeSpan TimeTaken { get; set; }

        /// <summary>Formatted space freed using ByteFormatter.</summary>
        public string SpaceFreedFormatted => Helpers.ByteFormatter.Format(TotalBytesFreed);

        /// <summary>Legacy property for backward compatibility.</summary>
        public string SpaceFreedGB => SpaceFreedFormatted;

        /// <summary>Formatted time taken string.</summary>
        public string TimeTakenFormatted => TimeTaken.TotalMinutes < 1
            ? $"{TimeTaken.TotalSeconds:F1} seconds"
            : $"{TimeTaken.TotalMinutes:F1} minutes";
    }
}
