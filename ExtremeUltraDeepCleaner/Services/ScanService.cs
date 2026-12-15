using ExtremeUltraDeepCleaner.Interfaces;
using ExtremeUltraDeepCleaner.Models;

namespace ExtremeUltraDeepCleaner.Services
{
    /// <summary>
    /// Orchestrates the scan phase. NEVER deletes anything.
    /// Returns scan results for all provided rules for UI display.
    /// </summary>
    public class ScanService
    {
        private readonly LoggingService _logger;

        public ScanService(LoggingService logger)
        {
            _logger = logger ?? throw new ArgumentNullException(nameof(logger));
        }

        /// <summary>
        /// Scans all provided rules and returns a list of ScanResults.
        /// No files are deleted during this operation.
        /// Propagates <see cref="OperationCanceledException"/> when cancelled.
        /// </summary>
        public async Task<List<ScanResult>> ScanAsync(
            IReadOnlyList<ICleaningRule> rules,
            IProgress<(string RuleName, int Index, int Total)>? progress = null,
            CancellationToken cancellationToken = default)
        {
            var results = new List<ScanResult>();
            _logger.Info("ScanService", $"Starting scan: {rules.Count} rules");

            for (int i = 0; i < rules.Count; i++)
            {
                cancellationToken.ThrowIfCancellationRequested();

                var rule = rules[i];
                progress?.Report((rule.Name, i, rules.Count));
                _logger.Debug("ScanService", $"Scanning: {rule.Name}");

                try
                {
                    var result = await rule.ScanAsync(cancellationToken).ConfigureAwait(false);
                    results.Add(result);
                    _logger.Debug("ScanService", $"{rule.Name}: {Helpers.ByteFormatter.Format(result.EstimatedSize)}, {result.FileCount} items");
                }
                catch (OperationCanceledException)
                {
                    _logger.Warning("ScanService", $"Scan cancelled at: {rule.Name}");
                    throw;
                }
                catch (Exception ex)
                {
                    _logger.Error("ScanService", $"Scan error in {rule.Name}: {ex.Message}");
                    results.Add(new ScanResult
                    {
                        CategoryId = rule.Id,
                        CategoryName = rule.Name,
                        Description = rule.Description,
                        EstimatedSize = 0,
                        FileCount = 0,
                        Risk = rule.RiskLevel,
                        IsSelected = false,
                        RequiresAdmin = rule.RequiresAdministrator,
                        SupportsRollback = rule.SupportsRollback,
                        StatusNote = $"Scan error: {ex.Message}"
                    });
                }
            }

            progress?.Report(("Complete", rules.Count, rules.Count));

            long totalSize = results.Sum(r => r.EstimatedSize);
            int totalFiles = results.Sum(r => r.FileCount);
            _logger.Info("ScanService", $"Scan complete: {Helpers.ByteFormatter.Format(totalSize)}, {totalFiles:N0} items found");
            return results;
        }
    }
}
