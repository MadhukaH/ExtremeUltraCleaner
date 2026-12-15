namespace ExtremeUltraDeepCleaner.Helpers
{
    /// <summary>
    /// Formats byte counts into human-readable strings.
    /// </summary>
    public static class ByteFormatter
    {
        private static readonly string[] Units = { "B", "KB", "MB", "GB", "TB", "PB" };

        /// <summary>
        /// Formats a byte count into a human-readable string with the appropriate unit.
        /// </summary>
        /// <param name="bytes">Number of bytes to format.</param>
        /// <returns>Formatted string such as "1.2 GB" or "543 KB".</returns>
        public static string Format(long bytes)
        {
            if (bytes < 0) return "0 B";
            if (bytes == 0) return "0 B";

            int unitIndex = 0;
            double value = bytes;

            while (value >= 1024 && unitIndex < Units.Length - 1)
            {
                value /= 1024;
                unitIndex++;
            }

            return unitIndex == 0
                ? $"{(long)value} {Units[unitIndex]}"
                : $"{value:F2} {Units[unitIndex]}";
        }

        /// <summary>
        /// Formats a byte count with a short compact form (e.g., "1.2GB" without space).
        /// </summary>
        public static string FormatCompact(long bytes)
        {
            if (bytes < 0) return "0B";
            if (bytes == 0) return "0B";

            int unitIndex = 0;
            double value = bytes;

            while (value >= 1024 && unitIndex < Units.Length - 1)
            {
                value /= 1024;
                unitIndex++;
            }

            return unitIndex == 0
                ? $"{(long)value}{Units[unitIndex]}"
                : $"{value:F1}{Units[unitIndex]}";
        }
    }
}
