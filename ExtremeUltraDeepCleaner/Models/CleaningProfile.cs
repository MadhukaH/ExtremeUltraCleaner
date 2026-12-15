namespace ExtremeUltraDeepCleaner.Models
{
    /// <summary>
    /// Defines which cleaning profile is active.
    /// </summary>
    public enum CleaningProfileType
    {
        /// <summary>Only low-risk items. Safe for all users.</summary>
        Safe,

        /// <summary>Safe items plus medium-risk items. Requires additional confirmation.</summary>
        Deep,

        /// <summary>User manually selects individual items.</summary>
        Custom
    }

    /// <summary>
    /// Describes a cleaning profile and its metadata.
    /// </summary>
    public class CleaningProfile
    {
        public CleaningProfileType Type { get; set; }

        public string Name { get; set; } = string.Empty;

        public string Description { get; set; } = string.Empty;

        /// <summary>Risk levels included in this profile by default.</summary>
        public RiskLevel[] IncludedRiskLevels { get; set; } = Array.Empty<RiskLevel>();

        /// <summary>Whether this profile requires additional user confirmation before cleaning.</summary>
        public bool RequiresConfirmation { get; set; }

        public static CleaningProfile Safe => new()
        {
            Type = CleaningProfileType.Safe,
            Name = "Safe Clean",
            Description = "Removes only low-risk temporary files that regenerate automatically. Recommended for all users.",
            IncludedRiskLevels = new[] { RiskLevel.Low },
            RequiresConfirmation = false
        };

        public static CleaningProfile Deep => new()
        {
            Type = CleaningProfileType.Deep,
            Name = "Deep Clean",
            Description = "Includes Safe Clean plus medium-risk items such as Windows Update cache and Windows.old. Requires confirmation.",
            IncludedRiskLevels = new[] { RiskLevel.Low, RiskLevel.Medium },
            RequiresConfirmation = true
        };

        public static CleaningProfile Custom => new()
        {
            Type = CleaningProfileType.Custom,
            Name = "Custom Clean",
            Description = "You choose exactly which items to clean. Review the risk level of each item before selecting.",
            IncludedRiskLevels = Array.Empty<RiskLevel>(),
            RequiresConfirmation = true
        };
    }
}
