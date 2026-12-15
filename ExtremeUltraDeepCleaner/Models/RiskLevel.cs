namespace ExtremeUltraDeepCleaner.Models
{
    /// <summary>
    /// Risk level classification for cleaning operations.
    /// Every cleaning rule must declare a risk level.
    /// </summary>
    public enum RiskLevel
    {
        /// <summary>Safe cleanup — temporary files, caches that regenerate automatically.</summary>
        Low,

        /// <summary>May remove cached or recoverable data that could slow the system temporarily.</summary>
        Medium,

        /// <summary>Changes system configuration or removes data that may not be easily recovered.</summary>
        High,

        /// <summary>May remove recovery capabilities or significantly change Windows behaviour.
        /// Critical tasks must NEVER run silently — always require explicit confirmation.</summary>
        Critical
    }
}
