using System.Text.Json.Serialization;

namespace ExtremeUltraDeepCleaner.Models
{
    /// <summary>
    /// Strongly-typed application settings persisted as JSON.
    /// </summary>
    public class AppSettings
    {
        // ── Cleaning ──────────────────────────────────────────────────────────
        public CleaningProfileType DefaultProfile { get; set; } = CleaningProfileType.Safe;
        public bool ConfirmMediumRiskTasks { get; set; } = true;
        public bool SkipHighRiskTasks { get; set; } = true;
        public bool EnableAdvancedTools { get; set; } = false;

        // ── Interface ─────────────────────────────────────────────────────────
        /// <summary>Dark, Light, or System</summary>
        public string Theme { get; set; } = "Dark";

        // ── History ───────────────────────────────────────────────────────────
        public bool KeepCleaningHistory { get; set; } = true;
        public int HistoryRetentionDays { get; set; } = 90;

        // ── Logging ───────────────────────────────────────────────────────────
        public bool EnableDetailedLogs { get; set; } = false;
        public int LogRetentionDays { get; set; } = 30;

        // ── Exclusions ────────────────────────────────────────────────────────
        /// <summary>Full paths of files to exclude from cleaning.</summary>
        public List<string> ExcludedFiles { get; set; } = new();

        /// <summary>Full paths of folders to exclude from cleaning (and all their contents).</summary>
        public List<string> ExcludedFolders { get; set; } = new();

        /// <summary>File extensions to exclude (e.g., ".log", "*.bak").</summary>
        public List<string> ExcludedExtensions { get; set; } = new();

        // ── Update ────────────────────────────────────────────────────────────
        public string UpdateCheckUrl { get; set; } = "https://api.github.com/repos/MadhukaH/ExtremeUltraCleaner/releases/latest";
        public bool CheckForUpdatesOnStartup { get; set; } = false;

        // ── Schema ────────────────────────────────────────────────────────────
        [JsonPropertyName("settingsVersion")]
        public int SettingsVersion { get; set; } = 2;
    }
}
