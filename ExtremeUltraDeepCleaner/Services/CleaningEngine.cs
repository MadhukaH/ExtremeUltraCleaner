using ExtremeUltraDeepCleaner.Interfaces;
using ExtremeUltraDeepCleaner.Models;

namespace ExtremeUltraDeepCleaner.Services
{
    /// <summary>
    /// Immutable snapshot representing progress of a cleaning or scanning operation.
    /// </summary>
    public class CleaningProgress
    {
        public string CurrentRule { get; set; } = string.Empty;
        public string CurrentAction { get; set; } = string.Empty;
        public int RuleIndex { get; set; }
        public int TotalRules { get; set; }
        public double TaskProgressPercent { get; set; }
        public double OverallProgressPercent => TotalRules > 0
            ? Math.Clamp(((RuleIndex + (TaskProgressPercent / 100.0)) / TotalRules) * 100.0, 0.0, 100.0)
            : 0.0;
        public long BytesRecoveredSoFar { get; set; }
        public int FilesDeletedSoFar { get; set; }
        public int FilesSkippedSoFar { get; set; }
        public int ErrorsSoFar { get; set; }

        public CleaningProgress Snapshot() => new()
        {
            CurrentRule = CurrentRule,
            CurrentAction = CurrentAction,
            RuleIndex = RuleIndex,
            TotalRules = TotalRules,
            TaskProgressPercent = TaskProgressPercent,
            BytesRecoveredSoFar = BytesRecoveredSoFar,
            FilesDeletedSoFar = FilesDeletedSoFar,
            FilesSkippedSoFar = FilesSkippedSoFar,
            ErrorsSoFar = ErrorsSoFar
        };
    }

    /// <summary>
    /// Core cleaning engine — orchestrates multiple ICleaningRule instances,
    /// emits immutable progress snapshots, logs truthful status, and supports cancellation.
    /// </summary>
    public class CleaningEngine
    {
        private readonly LoggingService _logger;

        public CleaningEngine(LoggingService logger)
        {
            _logger = logger ?? throw new ArgumentNullException(nameof(logger));
        }

        /// <summary>
        /// Runs all selected rules sequentially and returns a complete CleaningSession.
        /// Reports immutable progress snapshots before and after each rule.
        /// </summary>
        public async Task<CleaningSession> RunAsync(
            IReadOnlyList<ICleaningRule> rules,
            string profileName,
            IProgress<CleaningProgress>? progress = null,
            CancellationToken cancellationToken = default)
        {
            var session = new CleaningSession
            {
                StartTime = DateTime.Now,
                Profile = profileName
            };

            var progressState = new CleaningProgress { TotalRules = rules.Count };

            _logger.Info("CleaningEngine", $"Starting {profileName} clean: {rules.Count} rules selected");

            for (int i = 0; i < rules.Count; i++)
            {
                if (cancellationToken.IsCancellationRequested)
                {
                    session.WasCancelled = true;
                    _logger.Warning("CleaningEngine", "Operation cancelled by user");
                    break;
                }

                var rule = rules[i];
                progressState.RuleIndex = i;
                progressState.CurrentRule = rule.Name;
                progressState.CurrentAction = $"Cleaning {rule.Name}...";
                progressState.TaskProgressPercent = 0;
                progress?.Report(progressState.Snapshot());

                _logger.Info(rule.Id, $"Starting: {rule.Name}");

                try
                {
                    var result = await rule.CleanAsync(cancellationToken).ConfigureAwait(false);
                    session.Results.Add(result);
                    session.TasksPerformed.Add(rule.Name);
                    session.TotalBytesRecovered += result.BytesRecovered;
                    session.TotalFilesDeleted += result.FilesDeleted;
                    session.TotalFilesSkipped += result.FilesSkipped;
                    session.TotalErrors += result.Errors.Count;

                    if (result.WasCancelled)
                    {
                        session.WasCancelled = true;
                    }

                    progressState.BytesRecoveredSoFar = session.TotalBytesRecovered;
                    progressState.FilesDeletedSoFar = session.TotalFilesDeleted;
                    progressState.FilesSkippedSoFar = session.TotalFilesSkipped;
                    progressState.ErrorsSoFar = session.TotalErrors;
                    progressState.TaskProgressPercent = 100;
                    progressState.CurrentAction = string.IsNullOrWhiteSpace(result.StatusMessage)
                        ? (result.Success ? $"Completed {rule.Name}" : $"Issues in {rule.Name}")
                        : result.StatusMessage;
                    progress?.Report(progressState.Snapshot());

                    string detail = string.IsNullOrWhiteSpace(result.StatusMessage)
                        ? $"{Helpers.ByteFormatter.Format(result.BytesRecovered)} freed, {result.FilesDeleted} deleted, {result.FilesSkipped} skipped"
                        : result.StatusMessage;

                    if (!result.Success)
                    {
                        _logger.Error(rule.Id, $"Failed: {detail}");
                        foreach (var err in result.Errors.Take(10))
                            _logger.Error(rule.Id, $"  {err}");
                    }
                    else if (result.Errors.Count > 0 || result.FilesSkipped > 0)
                    {
                        _logger.Warning(rule.Id, $"Completed with warnings: {detail}");
                        foreach (var err in result.Errors.Take(5))
                            _logger.Debug(rule.Id, $"  {err}");
                    }
                    else
                    {
                        _logger.Success(rule.Id, $"Done: {detail}");
                    }

                    if (result.WasCancelled)
                        break;
                }
                catch (OperationCanceledException)
                {
                    session.WasCancelled = true;
                    session.Results.Add(new CleaningResult
                    {
                        CategoryId = rule.Id,
                        CategoryName = rule.Name,
                        Success = false,
                        WasCancelled = true,
                        StatusMessage = "Cancelled by user."
                    });
                    _logger.Warning(rule.Id, "Cancelled during execution");
                    break;
                }
                catch (Exception ex)
                {
                    _logger.Error(rule.Id, $"Unexpected error: {ex.Message}");
                    session.Results.Add(new CleaningResult
                    {
                        CategoryId = rule.Id,
                        CategoryName = rule.Name,
                        Success = false,
                        StatusMessage = $"Unexpected error: {ex.Message}",
                        Errors = new List<string> { ex.Message }
                    });
                    session.TotalErrors++;
                    progressState.ErrorsSoFar = session.TotalErrors;
                    progressState.TaskProgressPercent = 100;
                    progressState.CurrentAction = $"Error in {rule.Name}: {ex.Message}";
                    progress?.Report(progressState.Snapshot());
                }
            }

            session.EndTime = DateTime.Now;
            _logger.Info("CleaningEngine",
                $"Session {(session.WasCancelled ? "cancelled" : "complete")}: " +
                $"{Helpers.ByteFormatter.Format(session.TotalBytesRecovered)} recovered, " +
                $"{session.TotalFilesDeleted} files deleted, {session.TotalFilesSkipped} skipped, {session.TotalErrors} errors");
            return session;
        }
    }
}
