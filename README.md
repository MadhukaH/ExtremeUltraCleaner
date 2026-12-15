# Extreme Ultra Deep Cleaner - PRO 2.0

A Windows 10/11 WPF desktop utility built with **C# / .NET 10** and **MVVM** that provides safe, transparent, scan-before-clean system maintenance covering all 18 cleaning and system management operations.

---

## Quick Start

### Build & Test

```powershell
# Build Release
dotnet build ExtremeUltraDeepCleaner/ExtremeUltraDeepCleaner.csproj -c Release

# Run Automated Test Suite
dotnet test ExtremeUltraDeepCleaner.Tests/ExtremeUltraDeepCleaner.Tests.csproj -c Release
```

### Run (Launches as Standard User; Optional Elevation via "Run as Admin")

```powershell
ExtremeUltraDeepCleaner\bin\Release\net10.0-windows\win-x64\ExtremeUltraDeepCleaner.exe
```

### Build Portable ZIP & Windows MSI Installer

```powershell
powershell -ExecutionPolicy Bypass -File .\BUILD_RELEASE.ps1
```

---

## All 18 Operations & Safety Behavior

### Normal Cleaning Operations (Scan → Review → Select → Confirm → Clean)

| # | Operation | Risk | Behavior & Safety Controls |
|---|---|---|---|
| 01 | **User Temp Cleaner** | Low | Cleans `%TEMP%` with per-file exclusion checks, reparse-point blocking, locked-file skipping, and post-verification. |
| 02 | **Windows Temp Cleaner** | Low (Admin) | Cleans `%WINDIR%\Temp` with full path validation and locked-file skipping. |
| 03 | **Prefetch Cleaner** | Medium (Admin) | Targets only `*.pf` files in `%WINDIR%\Prefetch`; preserves the folder and `ReadyBoot` traces. Requires confirmation. |
| 04 | **Windows Update Cache** | Medium (Admin) | Detects running `wuauserv`/`bits`, stops only running services, cleans `SoftwareDistribution\Download`, and always restores prior service states in `finally`. |
| 05 | **Delivery Optimization** | Low (Admin) | Cleans both legacy `SoftwareDistribution\DeliveryOptimization` and modern Win10/11 `ServiceProfiles\NetworkService\...\DeliveryOptimization\Cache`. |
| 06 | **Error Reports Cleaner** | Low | Cleans Windows Error Reporting (`WER`) queues/archives in both `ProgramData` and `LocalAppData`. |
| 07 | **Recycle Bin Cleaner** | Low | Uses official Windows Shell APIs (`SHQueryRecycleBinW` / `SHEmptyRecycleBinW`) across ready fixed and removable drives instead of manual `$Recycle.Bin` deletion. |
| 08 | **Thumbnail Cache Cleaner** | Low | Targets `thumbcache*` in Explorer cache; accurately reports Explorer-locked files as skipped (never falsely counted as deleted). |
| 09 | **Disposable Log Files** | Medium (Admin) | Targets only approved disposable `.log` files older than 7 days (`Windows\Logs`, `Panther\UnattendGC`, temp/WER logs). Never touches `System32\LogFiles` or active `.evtx` Event Logs. |
| 10 | **Internet / Edge Cache** | Low | Safely cleans `INetCache` while preserving `WebCache` metadata database, cookies, and history. |
| 11 | **Browser Cache Cleaner** | Low | Supports **Chrome, Edge, Firefox, Brave, Opera, and Opera GX** across all profiles. Targets strictly approved cache folders only — never touches passwords, cookies, history, bookmarks, or extensions. Detects running browsers and warns before cleaning. |
| 12 | **DNS Cache Flush** | Low (Admin) | Executes `ipconfig /flushdns`, captures stdout/stderr, and verifies exit code `0`. |

### Supported System Maintenance & Advanced Tools (Behavior Changes Documented)

| # | Operation | Risk | Safe Supported Behavior |
|---|---|---|---|
| 13 | **Windows.old Cleaner** | Medium (Admin) | **Changed from legacy manual `Directory.Delete`:** Scans `Windows.old` read-only and invokes supported Windows Disk Cleanup (`cleanmgr.exe`) / Storage Sense with Administrator & Windows confirmation, then post-verifies recovered space. |
| 14 | **Windows Installer Cache** | Safe Inspection | **Changed from legacy `$PatchCache$` deletion:** Strictly **read-only inspection** of `C:\Windows\Installer` (`.msi`, `.msp`, `$PatchCache$` breakdown) + DISM Component Store analysis (`DISM /AnalyzeComponentStore`). Files in `C:\Windows\Installer` are **never deleted** to preserve app repair and uninstall functionality. |
| 15 | **Shadow Copies Management** | Advanced (Protected) | Restore points are **protected by default** during normal cleaning. Isolated in **Advanced Tools** with `vssadmin list shadows` inspection, System Protection UI launcher (`SystemPropertiesProtection.exe`), and confirmation-gated oldest-shadow cleanup requiring `Enable Advanced Tools` in Settings. |
| 16 | **Hibernation Management** | Advanced (Reversible) | Never disabled during normal cleaning. Isolated in **Advanced Tools**: detects current Registry & `hiberfil.sys` state/size, provides reversible user-initiated Enable/Disable (`powercfg /h on|off`) with confirmation and verified post-state. |
| 17 | **Pagefile Management** | Advanced (Preserved) | **Changed from legacy obsolete `wmic` deletion:** Never uses `wmic` and never deletes `pagefile.sys`. Detects and displays Registry `PagingFiles`/`ExistingPageFiles` configuration, allocated sizes, and RAM/commit memory (`GlobalMemoryStatusEx`), with a launcher to Windows Virtual Memory settings (`SystemPropertiesPerformance.exe`). |
| 18 | **Windows Disk Cleanup** | Medium / Advanced | Runs `cleanmgr.exe` (Interactive `/d`, Configure `/sageset:1`, Run `/sagerun:1`), awaits actual completion with cancellation support, checks `ExitCode == 0`, and verifies before/after drive free space. |

---

## Project Structure

- `CleaningRules/` — All rule-based operations (`CleaningRules.cs`, `SystemMaintenanceRules.cs`)
- `Services/` — `FileSystemHelper`, `CleanerService` (18 operations), `CleaningEngine`, `ScanService`, `SystemMaintenanceService`, `SystemAbstractions`, `BrowserDetectionService`, `AdminService`, `LoggingService`, `SettingsService`, `CleaningHistoryService`, `UpdateService`
- `Helpers/` — `SafePathValidator`, `ByteFormatter`, `ThemeManager`
- `ViewModels/` — `AppViewModel`, `CleanerViewModel`, `SupportViewModels`, `MainViewModel`, `AsyncRelayCommand`, `RelayCommand`, `ViewModelBase`
- `Views/` — `MainWindow`, `DashboardView`, `CleanerView`, `BrowserCleanerView`, `AdvancedToolsView`, `HistoryView`, `SettingsView`
- `Models/` — `AppSettings`, `CleaningProfile`, `CleaningResult`, `CleaningSession`, `CleaningSummary`, `CleaningTask`, `LogEntry`, `RiskLevel`, `ScanResult`
- `Resources/Styles/` — `DarkTheme.xaml`
- `ExtremeUltraDeepCleaner.Tests/` — Automated xUnit test suite

---

## Requirements

- Windows 10 (1809+) or Windows 11 (x64)
- .NET 10 SDK (for building from source; Portable and MSI packages are self-contained)
- Standard User by default; Administrator privileges optional via in-app **Run as Admin** for system-wide cleanup tasks

---

## Audit & Verification Reports

- [EXISTING_FEATURES_INVENTORY.md](EXISTING_FEATURES_INVENTORY.md)
- [COMPLETE_SOURCE_AUDIT.md](COMPLETE_SOURCE_AUDIT.md)
- [EXISTING_BUGS_REPORT.md](EXISTING_BUGS_REPORT.md)
- [FEATURE_COMPLETION_PLAN.md](FEATURE_COMPLETION_PLAN.md)
- [FEATURE_TESTING_PLAN.md](FEATURE_TESTING_PLAN.md)
- [EXISTING_FEATURES_COMPLETION_REPORT.md](EXISTING_FEATURES_COMPLETION_REPORT.md)
- [TEST_RESULTS.md](TEST_RESULTS.md)
- [FINAL_BUG_REPORT.md](FINAL_BUG_REPORT.md)
- [FINAL_BUILD_REPORT.md](FINAL_BUILD_REPORT.md)
