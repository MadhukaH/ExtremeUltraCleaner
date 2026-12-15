namespace ExtremeUltraDeepCleaner.Interfaces
{
    /// <summary>
    /// Contract for all cleaning rules in the rule-based engine.
    /// Each rule is responsible for one specific category of cleanup.
    /// </summary>
    public interface ICleaningRule
    {
        /// <summary>Unique identifier for this rule.</summary>
        string Id { get; }

        /// <summary>Display name for UI.</summary>
        string Name { get; }

        /// <summary>Human-readable description of what this rule cleans.</summary>
        string Description { get; }

        /// <summary>Risk classification for this operation.</summary>
        Models.RiskLevel RiskLevel { get; }

        /// <summary>Whether this rule requires elevated (Admin) privileges to operate.</summary>
        bool RequiresAdministrator { get; }

        /// <summary>Whether this operation supports rollback after execution.</summary>
        bool SupportsRollback { get; }

        /// <summary>Cleaning profiles in which this rule participates by default.</summary>
        Models.CleaningProfileType[] SupportedProfiles { get; }

        /// <summary>
        /// Scans for cleanable items. MUST NOT delete anything.
        /// Returns a ScanResult with estimated size and file count.
        /// </summary>
        Task<Models.ScanResult> ScanAsync(CancellationToken cancellationToken);

        /// <summary>
        /// Cleans the items found during the last scan.
        /// Must use SafePathValidator before deleting any file or directory.
        /// </summary>
        Task<Models.CleaningResult> CleanAsync(CancellationToken cancellationToken);
    }
}
