# Feature Completion Master Plan (Batches 01–06)

**Project:** Extreme Ultra Deep Cleaner PRO  
**Objective:** Complete, harden, integrate, and verify 100% of existing intended features (Core Infrastructure + All 18 Operations + All Existing UI Views & Workflows) before adding any unrelated features or redesigning the app.

---

## 1. Architectural Unification Principle

To eliminate split-brain bugs between the v2.0 rule-based MVVM architecture (`ICleaningRule`, `CleaningEngine`, `CleanerViewModel`, `BrowserCleanerViewModel`, `AdvancedToolsViewModel`) and the legacy facade (`CleanerService`, `MainViewModel`), we will establish a **single source of truth**:

1. **Shared Core Primitives (`Services/` & `Helpers/`):**
   - Hardened `SafePathValidator` (reparse-point blocking, dynamic Windows path protection, invalid-path safety, normalized exclusions).
   - Hardened `FileSystemHelper` (explicit `FileDeleteResult`, `DirectoryCleanResult`, `DirectoryScanResult`, fixed `SafeDeleteFileAsync`, safe reparse-point-aware enumeration, ReadOnly handling, long-path support, `CancellationToken`).
   - New testable OS abstractions:
     - `IProcessRunner` / `ProcessRunner` — async stdout/stderr capture, timeout, `CancellationToken`, verified `ExitCode`.
     - `IServiceManager` / `WindowsServiceManager` — query/stop/start Windows services with timeouts, cancellation, and error messages.
     - `IRecycleBinApi` / `WindowsRecycleBinApi` — Win32 `SHQueryRecycleBinW` + `SHEmptyRecycleBinW`.
     - `ISystemInfoProvider` / `WindowsSystemInfoProvider` — Registry/Win32 queries for Hibernation state & `hiberfil.sys` size, Pagefile configuration & `GlobalMemoryStatusEx`, OS version, Drive free space.
     - `IConfirmationService` / `WpfConfirmationService` — explicit user confirmation dialogs (mockable in tests).
2. **All 18 Operations Implemented as First-Class Units:**
   - Every cleaning/maintenance operation (01–18) has its own dedicated, injectable, unit-testable `ICleaningRule` or system service implementation following all 14 Stage 05 requirements (target detection, pre-validation, accurate scanning, estimated size, confirmation where appropriate, execution, file count, actual storage recovery, error reporting, permission handling, cancellation, status, logging, post-operation verification).
   - **Normal Cleaning Rules (in `CleanerView`):**
     - **Low Risk (Safe / Deep / Custom):**
       - 01 User Temp (`user-temp`)
       - 02 Windows Temp (`windows-temp`)
       - 05 Delivery Optimization (`delivery-optimization`)
       - 06 Error Reports (`error-reports`)
       - 07 Recycle Bin (`recycle-bin`)
       - 08 Thumbnail Cache (`thumbnail-cache`)
       - 10 Internet / Edge Cache (`internet-cache`)
       - 11 Browser Cache (`browser-cache`)
       - 12 DNS Cache Flush (`dns-cache`)
     - **Medium Risk (Deep / Custom — confirmation gated):**
       - 03 Prefetch (`prefetch`)
       - 04 Windows Update Cache (`windows-update-cache`)
       - 09 Disposable Log Files (`system-logs`)
       - 13 Windows.old Supported Cleanup (`windows-old`)
       - 18 Windows Disk Cleanup Integration (`disk-cleanup`)
     - **Safe Read-Only Inspection Rule (Custom / Advanced Tools — NEVER deletes):**
       - 14 Windows Installer Cache Inspector (`installer-cache-inspect`) — safe read-only analysis & maintenance guidance.
   - **System Management Tools (isolated in `AdvancedToolsView` — NEVER run during normal cleaning; explicit user initiation & confirmation):**
     - 14 Windows Installer Cache Inspector & DISM Component Store Analyzer
     - 15 Shadow Copies (Restore Points) Inspector, System Protection Launcher & Explicit Confirmed Cleanup
     - 16 Hibernation Status Detector & Reversible Enable/Disable Toggle
     - 17 Pagefile Configuration Inspector & Virtual Memory Settings Launcher (zero WMIC, never deletes `pagefile.sys`)
     - 18 Windows Disk Cleanup Runner (Interactive & Automated `/sageset`/`/sagerun` with completion & exit-code verification)
     - Plus existing DNS Flush, SFC, DISM, and Windows.old Supported Cleanup launcher.
3. **Legacy Compatibility (`CleanerService` & `MainViewModel`):**
   - `CleanerService` exposes all **18** methods delegating directly to the same hardened rules/services (no duplicated deletion logic!), with proper counter reset, error tracking, skipped counts, cancellation, and truthful logging.
   - `MainViewModel` is fixed for safe async command execution, accurate progress calculation, concurrency protection, cancellation, error recovery, and dispatcher safety.

---

## 2. Detailed Implementation Sequence

### Batch 01 — Core Infrastructure
1. **`Helpers/SafePathValidator.cs`:**
   - Dynamically resolve protected system paths (`Windows`, `System32`, `SysWOW64`, `WinSxS`, `Installer`, `Boot`, `Fonts`, `servicing`, `ProgramFiles`, `ProgramFilesX86`, `Users`, `ProgramData`, `System Volume Information`, `Recovery`, drive roots, user personal folders Desktop/Documents/Downloads/Pictures/Videos/Music) in addition to `C:\` defaults.
   - Block **ALL** reparse points (file or directory with `FileAttributes.ReparsePoint`) unconditionally from deletion/traversal.
   - Safely catch invalid path characters/exceptions in `Path.GetFullPath` and return `false`.
   - Normalize `ExcludedExtensions` (`*.bak`, `.bak`, `bak` → `.bak`).
   - Add `IsReparsePoint(string path)` helper.
2. **`Services/FileSystemHelper.cs`:**
   - Add immutable result types: `FileDeleteResult`, `DirectoryScanResult`, `DirectoryCleanResult`.
   - Fix/restore **`SafeDeleteFileAsync(string filePath, SafePathValidator? validator = null, CancellationToken ct = default)`** (returns `long` bytes actually freed, or `SafeDeleteFileWithResultAsync` returning `FileDeleteResult` with `Deleted`, `BytesFreed`, `WasSkipped`, `ErrorMessage`). Never report deleted when `File.Delete` throws.
   - Clear `FileAttributes.ReadOnly` (on verified non-reparse, safe files) before deleting so read-only temp files clean properly.
   - Implement safe recursive directory walker (`EnumerateFilesSafe`, `ScanDirectoryAsync`, `SafeEmptyDirectoryAsync`, `SafeDeleteDirectoryAsync`) that:
     - Uses `ToLongPath` for paths ≥ 248 chars.
     - Explicitly checks and skips `FileAttributes.ReparsePoint` on every directory and file (NEVER traverses into junctions/symlinks).
     - Checks `SafePathValidator.IsSafeToDelete` on **every** file and directory before scanning/deleting.
     - Handles `UnauthorizedAccessException`, `IOException` (locked files), `DirectoryNotFoundException`, `PathTooLongException` cleanly without aborting.
     - Supports `CancellationToken` at every step (propagating `OperationCanceledException` cleanly when requested).
     - Removes empty subdirectories bottom-up without calling unsafe `Directory.Delete(dir, true)` on trees that may contain junctions or excluded files.
     - Verifies deletion post-condition and reports exact `BytesFreed`, `FilesDeleted`, `FilesSkipped`, `Errors`.
3. **OS & UI Abstractions (`Services/SystemAbstractions.cs`):**
   - `IProcessRunner` / `ProcessRunner` (`ProcessExecutionResult`: `ExitCode`, `StandardOutput`, `StandardError`, `TimedOut`, `Started`, `ErrorMessage`).
   - `IServiceManager` / `WindowsServiceManager` (`ServiceActionResult`).
   - `IRecycleBinApi` / `WindowsRecycleBinApi`.
   - `ISystemInfoProvider` / `WindowsSystemInfoProvider`.
   - `IConfirmationService` / `WpfConfirmationService`.
   - `DispatcherHelper` (safely invokes on `Application.Current.Dispatcher` when available, or executes inline in headless unit tests).
4. **`Services/CleaningEngine.cs`, `ScanService.cs`, `LoggingService.cs`, `AdminService.cs`, `CleaningHistoryService.cs`, `SettingsService.cs`:**
   - Fix `CleaningEngine` to emit fresh immutable `CleaningProgress` snapshots, compute accurate weighted `OverallProgressPercent`, log `Error`/`Warning` truthfully when `result.Success == false`, and include `CleaningResult.StatusMessage` / post-verification summaries.
   - Fix `ScanService` to rethrow `OperationCanceledException` when cancelled.
   - Make `LoggingService.DetailedLogs` updatable at runtime; ensure directory creation in `CleaningHistoryService` and `.ConfigureAwait(false)` in `SettingsService`.
   - Dispose `WindowsIdentity` in `AdminService`.
   - Fix `AsyncRelayCommand` safe error handling and UI-thread CanExecute notification.
5. **Build & Test Gate 01:** Run `dotnet build` and write + run comprehensive Batch 01 unit tests.

---

### Batch 02 — Cleaning Options 01–06
Complete and harden each operation (both `ICleaningRule` and `CleanerService` wiring), with injectable target paths/abstractions for deterministic isolated testing:
- **01 User Temp (`UserTempCleaningRule`):** `%TEMP%`, validator-aware scan & clean, reparse protection, post-verification.
- **02 Windows Temp (`WindowsTempCleaningRule`):** Dynamic `%WINDIR%\Temp`, Admin check, validator-aware scan & clean, post-verification.
- **03 Prefetch (`PrefetchCleaningRule`):** **NEW rule restoring v1.0 feature.** Medium risk (Deep/Custom, requires Admin). Targets ONLY `*.pf` files inside `%WINDIR%\Prefetch` (preserves folder & `ReadyBoot`), accurate scan/clean/post-verification.
- **04 Windows Update Cache (`WindowsUpdateCacheCleaningRule`):** Uses `IServiceManager` to inspect and stop running `wuauserv` and `bits` (with cancellation/timeout), cleans `%WINDIR%\SoftwareDistribution\Download`, **always** restores previously running services in `finally`, reports any stop/start/restart errors truthfully, post-verifies remaining bytes.
- **05 Delivery Optimization (`DeliveryOptimizationCleaningRule`):** Targets both `%WINDIR%\SoftwareDistribution\DeliveryOptimization` and `%WINDIR%\ServiceProfiles\NetworkService\AppData\Local\Microsoft\Windows\DeliveryOptimization\Cache` (with optional `DoSvc` state awareness & restoration), accurate scan/clean/post-verification.
- **06 Error Reports (`ErrorReportsCleaningRule`):** Targets both `%ProgramData%\Microsoft\Windows\WER` and `%LOCALAPPDATA%\Microsoft\Windows\WER` (`ReportArchive`, `ReportQueue`, `Temp` and direct WER files), accurate scan/clean/post-verification.
- **Build & Test Gate 02:** Build and run automated isolated tests for Operations 01–06.

---

### Batch 03 — Cleaning Options 07–12
- **07 Recycle Bin (`RecycleBinCleaningRule`):** Uses `IRecycleBinApi` (`SHQueryRecycleBinW` across all ready `Fixed` & `Removable` drives for accurate size/count scan + `SHEmptyRecycleBinW` for emptying + post-query verification). Zero manual `$Recycle.Bin` / `.Bin` directory deletion.
- **08 Thumbnail Cache (`ThumbnailCacheCleaningRule`):** Targets `thumbcache*.db` (and `thumbcache*`) in `%LOCALAPPDATA%\Microsoft\Windows\Explorer`, uses `SafeDeleteFileWithResultAsync` so Explorer-locked files are accurately reported as **skipped** (never falsely counted as deleted), with clear explanatory log messages and post-verification.
- **09 Log Files (`SystemLogCleaningRule`):** Targets ONLY explicitly approved disposable logs older than 7 days (`%WINDIR%\Logs` `.log`/`.bak`, `%WINDIR%\Panther\UnattendGC` `.log`, `%WINDIR%\Temp` `.log`, `%LOCALAPPDATA%\Temp` `.log`, `%ProgramData%\Microsoft\Windows\WER` `.log`). Never touches `System32\LogFiles`, Event Logs (`*.evtx`), or active logs < 7 days old. Scan and Clean evaluate the exact same validated file set.
- **10 Internet / Edge Cache (`InternetCacheCleaningRule`):** Targets `%LOCALAPPDATA%\Microsoft\Windows\INetCache` safely (including hidden cache items, excluding `Content.IE5` critical index locks gracefully, never deleting `WebCache` root DB or cookies/history), validator-enforced, post-verified.
- **11 Browser Cache (`BrowserDetectionService` + `BrowserCacheCleaningRule`):**
  - Supports all 6 required browsers: **Google Chrome, Microsoft Edge, Mozilla Firefox, Brave, Opera, Opera GX**.
  - Discovers **all profiles** (`Default`, `Profile *` for Chromium; `*.default*` / all profile subdirs under `%LOCALAPPDATA%\Mozilla\Firefox\Profiles` for Firefox; `%LOCALAPPDATA%\Opera Software\Opera Stable` and `Opera GX Stable` for Opera/Opera GX).
  - Strictly targets ONLY explicitly approved cache directories (`Cache`, `Cache\Cache_Data`, `Code Cache`, `GPUCache`, `DawnCache`, `GrShaderCache`, `ShaderCache`; Firefox `cache2`, `startupCache`, `jumpListCache`).
  - Explicitly asserts non-cache user data (`Login Data`, `Cookies`, `History`, `Bookmarks`, `Extensions`, `Preferences`, `places.sqlite`, `logins.json`, `cookies.sqlite`, `key4.db`) is NEVER targeted.
  - Detects running browser processes (`chrome`, `msedge`, `firefox`, `brave`, `opera`), surfaces running warnings in `ScanResult.BrowserIsRunning` and `BrowserCleanerView`, and gracefully skips locked files with accurate counts.
- **12 DNS Cache Flush (`DnsCacheCleaningRule`):** Executes `ipconfig /flushdns` via `IProcessRunner` with timeout, cancellation, full stdout/stderr capture, and strict `ExitCode == 0` verification. Reports actual failure message if DNS Client service is disabled or command fails.
- **Build & Test Gate 03:** Build and run automated isolated tests (including multi-browser sensitive-data preservation tests and Win32 Recycle Bin live read check) for Operations 07–12.

---

### Batch 04 — Cleaning Options 13–18
- **13 Windows.old (`WindowsOldCleaningRule`):**
  - Accurately detects and scans `%SystemDrive%\Windows.old` (read-only).
  - **NEVER** calls `Directory.Delete(@"C:\Windows.old", true)`.
  - On Clean (Medium/High risk, confirmation required): checks if `Windows.old` exists; invokes supported Windows cleanup (`cleanmgr.exe` with `Previous Installations` volume cache flag / interactive Disk Cleanup on system drive) via `IProcessRunner`, awaits completion with cancellation, verifies exit code, re-scans `Windows.old` to compute actual recovered bytes, and clearly logs whether Windows confirmation/administrator action completed or if `Windows.old` still requires Windows Storage Sense / Disk Cleanup confirmation.
- **14 Windows Installer Cache (`WindowsInstallerCacheRule` + Advanced Tools Inspector):**
  - **NEVER** deletes `C:\Windows\Installer` or `$PatchCache$` (reinforced by `SafePathValidator`).
  - Provides accurate read-only inspection: total size, `.msi` count, `.msp` count, `$PatchCache$` size, and clear safety explanation why removing files breaks repair/uninstall.
  - Offers safe maintenance alternative: inspect status + launch supported Windows Component Store analysis (`DISM /Online /Cleanup-Image /AnalyzeComponentStore`).
- **15 Shadow Copies Management (Advanced Tools + `CleanerService` explicit opt-in):**
  - 100% protected during normal cleaning (excluded from Safe/Deep clean).
  - Queries and lists existing restore points / shadow copies via `vssadmin list shadows` (`IProcessRunner`) with parsed count, creation times, and storage info (handles non-admin / no shadow copies cleanly).
  - Provides button to open Windows System Protection (`SystemPropertiesProtection.exe`).
  - Retains optional advanced management action ("Delete Oldest Shadow Copy" or "Clean Shadow Copies") gated behind explicit multi-line warning confirmation dialog detailing irreversible restore point loss, checks exit code, and re-queries status post-operation.
- **16 Hibernation Management (Advanced Tools + `CleanerService` explicit opt-in):**
  - Never disabled during normal cleaning.
  - Detects actual current configuration on startup/refresh via `ISystemInfoProvider` (Registry `HKLM\SYSTEM\CurrentControlSet\Control\Power\HibernateEnabled` + `%SystemDrive%\hiberfil.sys` size + `powercfg /a` fallback).
  - Displays current state (`Enabled` / `Disabled` / `Unavailable`) and `hiberfil.sys` size.
  - User-initiated reversible Enable (`powercfg /h on`) and Disable (`powercfg /h off`) with confirmation dialog before disabling, exit-code check, error capture, and post-operation state verification.
- **17 Pagefile Management (Advanced Tools + `CleanerService` safe inspector):**
  - **NEVER** invokes obsolete `wmic` or deletes `pagefile.sys`.
  - Detects and displays current virtual memory / pagefile configuration via `ISystemInfoProvider`:
    - Registry `HKLM\SYSTEM\CurrentControlSet\Control\Session Manager\Memory Management\PagingFiles` & `ExistingPageFiles`.
    - System-managed vs custom size detection.
    - Actual `pagefile.sys` size(s) on disk.
    - Physical RAM & Commit charge via Win32 `GlobalMemoryStatusEx`.
  - Provides button to open Windows Performance Options (`SystemPropertiesPerformance.exe`) for safe OS-managed adjustments.
- **18 Windows Disk Cleanup Integration (`DiskCleanupRule` + Advanced Tools + `CleanerService`):**
  - Supports running `cleanmgr.exe` via `IProcessRunner` (interactive `/d <systemDrive>` or configured `/sageset:1` + `/sagerun:1`).
  - Measures system drive free space before and after, awaits actual process exit with `CancellationToken`, verifies `ExitCode == 0`, and truthfully reports completion, cancellation, or error (never claims success merely because launch succeeded).
- **Restore Complete `CleanerService` (all 18 methods):** Wire all 18 operations cleanly into `CleanerService` delegating to the hardened implementations above.
- **Build & Test Gate 04:** Build and run automated tests for Operations 13–18 (plus live non-destructive read-only verification on Windows).

---

### Batch 05 — Existing UI and Workflow
Fix every verified XAML, converter, binding, style, dialog, and ViewModel bug across all existing views without performing a visual redesign:
1. **Converters & Resources (`App.xaml`, `Views/MainWindow.xaml.cs`, `Resources/Styles/DarkTheme.xaml`):**
   - Register converters (`BoolToVisibilityConverter`, `InverseBoolToVisibilityConverter`, `NonEmptyStringToVisibilityConverter`, `InverseBoolConverter`, `StringEqualsConverter`) globally in `App.xaml` so every UserControl resolves them cleanly.
   - Add dark-theme `ComboBox` & `ComboBoxItem` styling so dropdown items are clearly legible.
   - Fix `MainWindow` OS version display (dynamically detect Windows 10/11 + architecture), active sidebar button highlight bound to `ActiveNav`, safe `DragMove` + double-click maximize/restore, and bind Advanced Tools nav visibility/enabled state to `Settings.EnableAdvancedTools` (defaulting cleanly or allowing easy toggle). Wait — check default of `AppSettings.EnableAdvancedTools`: currently `false` in `AppSettings.cs`! If we hide the sidebar tab completely when `false`, existing users might wonder where Advanced Tools went; better: show the Advanced Tools tab with either an inline notice/toggle when disabled OR enable access clearly and honor `Settings.EnableAdvancedTools` to unlock destructive actions on `AdvancedToolsView` (while keeping read-only inspectors like Pagefile/Hibernation status/Installer Inspector visible!). That preserves 100% of existing UI usability while genuinely honoring `EnableAdvancedTools`!
2. **`Models/ScanResult.cs`:** Implement `INotifyPropertyChanged` (inheriting `ViewModelBase`) so `IsSelected` changes propagate immediately both directions.
3. **`Views/CleanerView.xaml` & `ViewModels/CleanerViewModel.cs`:**
   - Fix empty state visibility (`InverseBoolToVisibilityConverter`).
   - Show progress panel during BOTH `IsScanning` AND `IsCleaning` (`IsBusy`).
   - Show `CANCEL` button during BOTH `IsScanning` AND `IsCleaning`.
   - Fix `UniformGrid` columns (`Columns="4"` matching the 4 stats) and show `CurrentItem` / `TaskProgress`.
   - Display `ShowReport` summary banner AND live scrollable `LogMessages` console panel in `CleanerView.xaml`.
   - Wire `ScanResult.PropertyChanged` subscription so toggling any checkbox immediately updates `TotalFoundSize`, `TotalFoundFiles`, and `CanClean`.
   - Wire confirmation dialogs via `IConfirmationService` when cleaning Medium/High/Critical risk tasks (respecting `ConfirmMediumRiskTasks`, `SkipHighRiskTasks`, and `CleaningProfile.RequiresConfirmation`), plus running-browser warnings.
   - Respect `Settings.KeepCleaningHistory` before saving history; respect `Settings.DefaultProfile` on startup (sync RadioButtons via two-way binding instead of hardcoded `IsChecked="True"`!).
4. **`Views/BrowserCleanerView.xaml` & `ViewModels/BrowserCleanerViewModel.cs`:**
   - Show per-browser profile count, detected cache folder count, estimated cache size, `RUNNING` badge, and selection checkbox.
   - Warn user via `IConfirmationService` if any selected browser is currently running.
   - Add `Scan` / `Refresh` (async with size calculation) + `Clean Selected Browsers` + `Cancel` + accurate result summary (`BytesRecovered`, `FilesDeleted`, `FilesSkipped`).
5. **`Views/AdvancedToolsView.xaml` & `ViewModels/AdvancedToolsViewModel.cs`:**
   - Fix status banner binding (`NonEmptyStringToVisibilityConverter`, remove broken `RelativeSource=Self`).
   - Add real live status + controls for:
     - **Hibernation (16):** Shows current status + `hiberfil.sys` size, Refresh, Enable, Disable (with confirmation).
     - **Pagefile (17):** Shows current pagefile config, size, system RAM/commit, Open Virtual Memory Settings.
     - **Shadow Copies (15):** Shows detected restore point count/summary, Refresh, Open System Protection, and Advanced Cleanup (gated by `EnableAdvancedTools` + explicit confirmation).
     - **Windows Installer Cache (14):** Safe Read-Only Inspector showing size & `.msi`/`.msp` counts + DISM Component Store Analyzer (never deletes Installer files).
     - **Windows.old (13):** Shows detection status & size + Supported Disk Cleanup / Storage Sense launch.
     - **Windows Disk Cleanup (18):** Launch Interactive, Configure Preset (`/sageset:1`), Run Preset (`/sagerun:1`) with verified exit code & recovered space report.
     - **DNS Flush (12), SFC, DISM:** Verified error handling & status updates.
6. **`Views/HistoryView.xaml` & `ViewModels/HistoryViewModel.cs`:**
   - Add empty state when no history exists.
   - Add confirmation dialog before `ClearHistoryCommand`.
   - Add `Export` button per session (wired to `SaveFileDialog` → `ExportReportAsync`).
   - Notify `DashboardViewModel` when history is cleared.
7. **`Views/SettingsView.xaml` & `ViewModels/SettingsViewModel.cs`:**
   - Fix `DefaultProfile` ComboBox to bind `CleaningProfileType[]` directly.
   - Fix `ExclusionInput` Grid layout (2 columns so `Add` button never overlaps TextBox).
   - Add UI for `ExcludedFiles`, `ExcludedExtensions`, `EnableDetailedLogs`, `LogRetentionDays`, and `CheckForUpdates` (`UpdateService`).
   - Add `"Settings saved successfully"` visual status banner and live-apply changed settings (including `Theme`, `DetailedLogs`, `DefaultProfile`, `EnableAdvancedTools`) immediately!
8. **`App.xaml.cs` & `MainViewModel.cs`:**
   - Fix `Mutex` release bug (`_ownsMutex`).
   - Load settings before applying `EnableDetailedLogs` and `Theme`.
   - Fix `MainViewModel` (uses `AsyncRelayCommand`, resets `CleanerService`, accurate step progress across tasks, safe dispatcher).
9. **Build & Test Gate 05:** Build and run ViewModel & WPF STA view instantiation tests.

---

### Batch 06 — Full Integration & Stage 09 Verification
1. Wire cross-ViewModel events in `AppViewModel`:
   - `CleanerViewModel` scan complete → updates `DashboardViewModel.UpdateJunkFound`.
   - `CleanerViewModel` / `BrowserCleanerViewModel` clean complete → refreshes `DashboardViewModel.LoadStatsAsync()` and `HistoryViewModel.LoadCommand`.
   - `HistoryViewModel` cleared → refreshes `DashboardViewModel.LoadStatsAsync()`.
   - `SettingsViewModel` saved → refreshes `LoggingService.DetailedLogs`, applies `Theme`, updates `CleanerViewModel` & `AdvancedToolsViewModel` settings dynamically.
2. Verify every single one of the 18 operations independently AND through the integrated application workflow.
3. Clean Release build (`dotnet build -c Release`), resolve all compiler errors & warnings.
4. Run full automated test suite (`dotnet test -c Release`) + live non-destructive Windows verification checks.
5. Update existing documentation (`README.md`, `MASTER_GUIDE.md`, `DISTRIBUTION.md`, `app.manifest` version) to reflect accurate `.NET 10` / `v2.0` reality and behavior changes for unsafe legacy operations.
6. Produce all four Stage 09 final reports:
   - `EXISTING_FEATURES_COMPLETION_REPORT.md`
   - `TEST_RESULTS.md`
   - `FINAL_BUG_REPORT.md`
   - `FINAL_BUILD_REPORT.md`
