using ExtremeUltraDeepCleaner.ViewModels;

namespace ExtremeUltraDeepCleaner.Models
{
    /// <summary>
    /// Result of scanning a single cleaning category.
    /// Scanning NEVER deletes anything — it only estimates what could be cleaned.
    /// Implements INotifyPropertyChanged so UI checkboxes and totals stay synchronized.
    /// </summary>
    public class ScanResult : ViewModelBase
    {
        private bool _isSelected;
        private long _estimatedSize;
        private int _fileCount;
        private bool _browserIsRunning;
        private string _statusNote = string.Empty;

        /// <summary>Unique identifier matching the cleaning rule.</summary>
        public string CategoryId { get; set; } = string.Empty;

        /// <summary>Display name of the category (e.g., "User Temp Files").</summary>
        public string CategoryName { get; set; } = string.Empty;

        /// <summary>Human-readable description of what this category contains.</summary>
        public string Description { get; set; } = string.Empty;

        /// <summary>Estimated total size in bytes that could be freed.</summary>
        public long EstimatedSize
        {
            get => _estimatedSize;
            set
            {
                if (SetProperty(ref _estimatedSize, value))
                    OnPropertyChanged(nameof(FormattedSize));
            }
        }

        /// <summary>Number of files found that could be cleaned.</summary>
        public int FileCount
        {
            get => _fileCount;
            set
            {
                if (SetProperty(ref _fileCount, value))
                    OnPropertyChanged(nameof(FormattedFileCount));
            }
        }

        /// <summary>Risk level of the cleaning operation.</summary>
        public RiskLevel Risk { get; set; }

        /// <summary>Whether this item is selected for cleaning by the user.</summary>
        public bool IsSelected
        {
            get => _isSelected;
            set => SetProperty(ref _isSelected, value);
        }

        /// <summary>Whether this cleaning rule requires Administrator privileges.</summary>
        public bool RequiresAdmin { get; set; }

        /// <summary>Whether this operation supports rollback/undo.</summary>
        public bool SupportsRollback { get; set; }

        /// <summary>Whether a browser was detected as running (for browser cache rules).</summary>
        public bool BrowserIsRunning
        {
            get => _browserIsRunning;
            set => SetProperty(ref _browserIsRunning, value);
        }

        /// <summary>Optional advisory note shown alongside scan results (e.g., running browser warning or read-only inspection note).</summary>
        public string StatusNote
        {
            get => _statusNote;
            set => SetProperty(ref _statusNote, value);
        }

        /// <summary>Formatted size string for display (e.g., "1.2 GB").</summary>
        public string FormattedSize => Helpers.ByteFormatter.Format(EstimatedSize);

        /// <summary>Formatted file count for display (e.g., "1,234 files").</summary>
        public string FormattedFileCount => FileCount == 1 ? "1 item" : $"{FileCount:N0} files";

        /// <summary>Risk level display string.</summary>
        public string RiskText => Risk switch
        {
            RiskLevel.Low      => "Safe",
            RiskLevel.Medium   => "Medium Risk",
            RiskLevel.High     => "High Risk",
            RiskLevel.Critical => "Critical",
            _                  => "Unknown"
        };

        /// <summary>Risk level color for UI display.</summary>
        public string RiskColor => Risk switch
        {
            RiskLevel.Low      => "#4CAF50",
            RiskLevel.Medium   => "#FF9800",
            RiskLevel.High     => "#F44336",
            RiskLevel.Critical => "#B71C1C",
            _                  => "#808080"
        };
    }
}
