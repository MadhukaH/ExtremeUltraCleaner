using ExtremeUltraDeepCleaner.Helpers;
using ExtremeUltraDeepCleaner.Models;
using Xunit;

namespace ExtremeUltraDeepCleaner.Tests
{
    public class ByteFormatterTests
    {
        [Theory]
        [InlineData(0,        "0 B")]
        [InlineData(512,      "512 B")]
        [InlineData(1024,     "1.00 KB")]
        [InlineData(1536,     "1.50 KB")]
        [InlineData(1048576,  "1.00 MB")]
        [InlineData(1073741824, "1.00 GB")]
        public void Format_ReturnsCorrectUnit(long bytes, string expected)
        {
            Assert.Equal(expected, ByteFormatter.Format(bytes));
        }

        [Fact]
        public void Format_NegativeBytes_ReturnsZero()
        {
            Assert.Equal("0 B", ByteFormatter.Format(-100));
        }
    }

    public class SafePathValidatorTests
    {
        private static SafePathValidator CreateValidator() =>
            new SafePathValidator(new AppSettings());

        [Theory]
        [InlineData(@"C:\Windows")]
        [InlineData(@"C:\Windows\System32")]
        [InlineData(@"C:\Windows\Installer")]
        [InlineData(@"C:\Windows\Installer\SomeSubFolder")]
        [InlineData(@"C:\Program Files")]
        [InlineData(@"C:\Program Files (x86)")]
        [InlineData(@"C:\Users")]
        public void IsSafeToDelete_ProtectedPath_ReturnsFalse(string path)
        {
            var validator = CreateValidator();
            Assert.False(validator.IsSafeToDelete(path));
        }

        [Theory]
        [InlineData(null)]
        [InlineData("")]
        [InlineData("   ")]
        public void IsSafeToDelete_NullOrEmpty_ReturnsFalse(string? path)
        {
            var validator = CreateValidator();
            Assert.False(validator.IsSafeToDelete(path));
        }

        [Fact]
        public void IsSafeToDelete_NormalTempPath_ReturnsTrue()
        {
            var validator = CreateValidator();
            // User temp should be safe to delete (not in protected list)
            string tempPath = System.IO.Path.GetTempPath().TrimEnd('\\', '/');
            Assert.True(validator.IsSafeToDelete(tempPath));
        }

        [Fact]
        public void IsSafeToDelete_ExcludedFolder_ReturnsFalse()
        {
            var settings = new AppSettings { ExcludedFolders = new System.Collections.Generic.List<string> { @"C:\MyData" } };
            var validator = new SafePathValidator(settings);
            Assert.False(validator.IsSafeToDelete(@"C:\MyData"));
            Assert.False(validator.IsSafeToDelete(@"C:\MyData\ImportantFile.txt"));
        }

        [Fact]
        public void IsProtectedWindowsPath_InstallerPath_ReturnsTrue()
        {
            Assert.True(SafePathValidator.IsProtectedWindowsPath(@"C:\Windows\Installer"));
            Assert.True(SafePathValidator.IsProtectedWindowsPath(@"C:\Windows\Installer\SomePatch.msp"));
        }

        [Fact]
        public void IsProtectedWindowsPath_System32_ReturnsTrue()
        {
            Assert.True(SafePathValidator.IsProtectedWindowsPath(@"C:\Windows\System32"));
            Assert.True(SafePathValidator.IsProtectedWindowsPath(@"C:\Windows\System32\ntdll.dll"));
        }
    }

    public class CleaningProfileTests
    {
        [Fact]
        public void SafeProfile_IncludesOnlyLowRisk()
        {
            var profile = CleaningProfile.Safe;
            Assert.Equal(CleaningProfileType.Safe, profile.Type);
            Assert.Contains(RiskLevel.Low, profile.IncludedRiskLevels);
            Assert.DoesNotContain(RiskLevel.Medium, profile.IncludedRiskLevels);
            Assert.DoesNotContain(RiskLevel.High, profile.IncludedRiskLevels);
            Assert.DoesNotContain(RiskLevel.Critical, profile.IncludedRiskLevels);
            Assert.False(profile.RequiresConfirmation);
        }

        [Fact]
        public void DeepProfile_IncludesLowAndMedium()
        {
            var profile = CleaningProfile.Deep;
            Assert.Contains(RiskLevel.Low, profile.IncludedRiskLevels);
            Assert.Contains(RiskLevel.Medium, profile.IncludedRiskLevels);
            Assert.DoesNotContain(RiskLevel.High, profile.IncludedRiskLevels);
            Assert.True(profile.RequiresConfirmation);
        }

        [Fact]
        public void CustomProfile_HasNoDefaultRiskLevels()
        {
            var profile = CleaningProfile.Custom;
            Assert.Empty(profile.IncludedRiskLevels);
            Assert.True(profile.RequiresConfirmation);
        }
    }

    public class CleaningSessionTests
    {
        [Fact]
        public void Duration_IsEndMinusStart()
        {
            var session = new CleaningSession
            {
                StartTime = new System.DateTime(2026, 1, 1, 10, 0, 0),
                EndTime   = new System.DateTime(2026, 1, 1, 10, 2, 30)
            };
            Assert.Equal(System.TimeSpan.FromSeconds(150), session.Duration);
        }

        [Fact]
        public void FormattedBytesRecovered_UsesFormatter()
        {
            var session = new CleaningSession { TotalBytesRecovered = 1073741824 };
            Assert.Equal("1.00 GB", session.FormattedBytesRecovered);
        }
    }

    public class AppSettingsDefaultsTests
    {
        [Fact]
        public void DefaultProfile_IsSafe()
        {
            var settings = new AppSettings();
            Assert.Equal(CleaningProfileType.Safe, settings.DefaultProfile);
        }

        [Fact]
        public void ExclusionLists_AreEmptyByDefault()
        {
            var settings = new AppSettings();
            Assert.Empty(settings.ExcludedFiles);
            Assert.Empty(settings.ExcludedFolders);
            Assert.Empty(settings.ExcludedExtensions);
        }

        [Fact]
        public void ConfirmMediumRiskTasks_TrueByDefault()
        {
            var settings = new AppSettings();
            Assert.True(settings.ConfirmMediumRiskTasks);
        }

        [Fact]
        public void SkipHighRiskTasks_TrueByDefault()
        {
            var settings = new AppSettings();
            Assert.True(settings.SkipHighRiskTasks);
        }
    }

    public class RiskLevelColorTests
    {
        [Fact]
        public void LowRisk_IsGreen()
        {
            var result = new ScanResult { Risk = RiskLevel.Low };
            Assert.Equal("#4CAF50", result.RiskColor);
        }

        [Fact]
        public void MediumRisk_IsOrange()
        {
            var result = new ScanResult { Risk = RiskLevel.Medium };
            Assert.Equal("#FF9800", result.RiskColor);
        }

        [Fact]
        public void HighRisk_IsRed()
        {
            var result = new ScanResult { Risk = RiskLevel.High };
            Assert.Equal("#F44336", result.RiskColor);
        }

        [Fact]
        public void CriticalRisk_IsDarkRed()
        {
            var result = new ScanResult { Risk = RiskLevel.Critical };
            Assert.Equal("#B71C1C", result.RiskColor);
        }
    }
}
