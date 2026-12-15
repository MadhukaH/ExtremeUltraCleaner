namespace ExtremeUltraDeepCleaner.Models
{
    /// <summary>
    /// Result of executing a single cleaning rule.
    /// </summary>
    public class CleaningResult
    {
        /// <summary>Identifier of the rule that produced this result.</summary>
        public string CategoryId { get; set; } = string.Empty;

        /// <summary>Display name of the category.</summary>
        public string CategoryName { get; set; } = string.Empty;

        /// <summary>Whether the operation completed without a fatal error.</summary>
        public bool Success { get; set; }

        /// <summary>Human-readable summary of execution and post-operation verification.</summary>
        public string StatusMessage { get; set; } = string.Empty;

        /// <summary>Whether post-operation verification ran and confirmed expected state.</summary>
        public bool PostVerified { get; set; }

        /// <summary>Total bytes recovered during this operation.</summary>
        public long BytesRecovered { get; set; }

        /// <summary>Number of files successfully deleted.</summary>
        public int FilesDeleted { get; set; }

        /// <summary>Number of files skipped (locked, excluded, or protected).</summary>
        public int FilesSkipped { get; set; }

        /// <summary>Non-fatal error messages encountered during cleaning.</summary>
        public List<string> Errors { get; set; } = new();

        /// <summary>Time taken to execute this rule.</summary>
        public TimeSpan Duration { get; set; }

        /// <summary>Whether the operation was cancelled by the user.</summary>
        public bool WasCancelled { get; set; }

        /// <summary>Formatted bytes recovered for display.</summary>
        public string FormattedBytesRecovered => Helpers.ByteFormatter.Format(BytesRecovered);
    }
}
