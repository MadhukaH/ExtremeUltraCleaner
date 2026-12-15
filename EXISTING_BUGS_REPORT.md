# Existing Bugs & Security Vulnerabilities Report

**Project:** Extreme Ultra Deep Cleaner PRO  
**Audit Date:** 2026-12-15  
**Total Verified Issues:** 36 (5 Critical Security/Safety, 13 High Functional/Broken Features, 12 Medium UI/Workflow/Reliability, 6 Low Polish/Docs)

---

## Severity 1 — CRITICAL (Security & System Safety)

### BUG-SEC-01: Reparse Point (Symlink / Junction) Traversal Allowed in Temp & Cache Folders
- **Location:** `Helpers/SafePathValidator.cs` (lines 150–179), `Services/FileSystemHelper.cs` (lines 129–159, 168–182)
- **Root Cause:** `IsUnsafeReparsePoint` explicitly returns `false` ("safe") when a symlink or junction path contains `\temp\`, `\tmp\`, `\cache\`, or `\appdata\local\temp`. Meanwhile `FileSystemHelper.SafeEmptyDirectoryAsync` and `EnumerateFilesSafe` never check `FileAttributes.ReparsePoint` and call `Directory.Delete(dir, recursive: true)`.
- **Impact:** Because the application runs elevated (`requireAdministrator`), any standard user or malicious process planting a junction inside `%TEMP%` pointing to `C:\Windows` or personal documents can cause the cleaner to delete protected or user data outside the intended target.

### BUG-SEC-02: `SafeEmptyDirectoryAsync` Bypasses `SafePathValidator` for All Child Files & Subdirectories
- **Location:** `CleaningRules/CleaningRules.cs` (lines 48–67), `Services/FileSystemHelper.cs` (lines 116–163), `Services/CleanerService.cs` (all methods)
- **Root Cause:** `BaseCleaningRule.EmptyDirectoryAsync` checks `Validator.IsSafeToDelete(path)` only once on the top-level directory, then delegates to `FileSystemHelper.SafeEmptyDirectoryAsync(path, ct)` which accepts no validator.
- **Impact:** User-configured `ExcludedFolders`, `ExcludedFiles`, and `ExcludedExtensions` inside any cleaned directory (e.g., excluding a folder inside `%TEMP%` or excluding `.log` files) are **completely ignored** and deleted anyway.

### BUG-SEC-03: Unsafe Manual Recursive Deletion of `C:\Windows.old`
- **Location:** `CleaningRules/CleaningRules.cs` (lines 514–535)
- **Root Cause:** `WindowsOldCleaningRule.CleanAsync` calls `Directory.Delete(@"C:\Windows.old", recursive: true)`.
- **Impact:** Fails on TrustedInstaller-protected system files, can leave partial corrupted leftovers, bypasses Windows rollback cleanup mechanics, and executes without explicit user confirmation.

### BUG-SEC-04: Zero Confirmation Dialogs for Medium/High/Critical Operations
- **Location:** `ViewModels/CleanerViewModel.cs` (lines 181–243), `ViewModels/SupportViewModels.cs` (lines 213–219)
- **Root Cause:** `AppSettings.ConfirmMediumRiskTasks`, `AppSettings.SkipHighRiskTasks`, and `CleaningProfile.RequiresConfirmation` are never checked. Clicking **Disable** on Hibernation immediately runs `powercfg -h off` with no warning; Deep Clean runs Windows Update Cache and `Windows.old` with no confirmation.
- **Impact:** Users can accidentally disable hibernation/Fast Startup or trigger destructive rollback removal with a single accidental click.

### BUG-SEC-05: Hardcoded `C:\` Protected Paths & Unhandled Malformed Path Exceptions
- **Location:** `Helpers/SafePathValidator.cs` (lines 14–44, 67, 98, 117, 129)
- **Root Cause:** Protected paths only list `C:\...` (missing non-`C:` Windows installations and user personal folders like Desktop/Documents), and `Path.GetFullPath` is called without catching invalid-path exceptions.
- **Impact:** Reduced path protection on non-C Windows systems and crashes on invalid exclusion entries.

---

## Severity 2 — HIGH (Broken Core Features & Data Accuracy)

### BUG-FUNC-01: Recycle Bin Cleaner Targets Non-Existent `".Bin"` Directory
- **Location:** `CleaningRules/CleaningRules.cs` (line 237), `Services/CleanerService.cs` (line 135)
- **Root Cause:** `Path.Combine(d.RootDirectory.FullName, ".Bin")` (corrupted `$Recycle.Bin` literal) AND uses manual directory deletion instead of Windows Shell Recycle Bin APIs (`SHQueryRecycleBinW` / `SHEmptyRecycleBinW`).
- **Impact:** Recycle Bin scanning always finds `0 files / 0 B`, and cleaning never empties the Recycle Bin while still reporting `"Recycle Bin emptied"` (`Success = true`).

### BUG-FUNC-02: `SafeDeleteFile` Swallows Exceptions & Causes Callers to Count Locked Files as Deleted
- **Location:** `Services/FileSystemHelper.cs` (lines 82–92), `CleaningRules/CleaningRules.cs` (lines 170–171, 599–600), `Services/CleanerService.cs` (line 162)
- **Root Cause:** `SafeDeleteFile` catches all exceptions and returns `0`. Callers wrap it in `try { freed += SafeDeleteFile(file); del++; } catch { skip++; }`. Since no exception escapes, every locked/inaccessible file increments `FilesDeleted`! Also `SafeDeleteFileAsync` is missing completely.
- **Impact:** Thumbnail Cache and System Log cleaners falsely report locked files as deleted and lose all error details.

### BUG-FUNC-03: Browser Cache Cleaner Missing Firefox, Wrong Opera Paths, Single-Profile Only
- **Location:** `CleaningRules/CleaningRules.cs` (lines 375–395), `Services/BrowserDetectionService.cs` (lines 15–39)
- **Root Cause:**
  1. `BrowserCacheCleaningRule` completely omits Firefox.
  2. `BrowserDetectionService` looks for Firefox `cache2` in `%APPDATA%\Mozilla\Firefox\Profiles\cache2` instead of `%LOCALAPPDATA%\Mozilla\Firefox\Profiles\<profile>\cache2`.
  3. Both look for Opera and Opera GX caches in `%APPDATA%` (Roaming) instead of `%LOCALAPPDATA%` (Local).
  4. Chrome, Edge, and Brave only inspect `Default` profile, ignoring `Profile 1`, `Profile 2`, etc., and `Cache\Cache_Data`.
  5. Neither warns or adapts when a browser process is actively running.
- **Impact:** Firefox and Opera caches are never cleaned; multi-profile Chromium users miss caches; running browsers produce unexplained locked-file errors.

### BUG-FUNC-04: `SystemLogCleaningRule` Scans Blocked `System32\LogFiles` Path
- **Location:** `CleaningRules/CleaningRules.cs` (lines 551, 598), `Helpers/SafePathValidator.cs` (line 35)
- **Root Cause:** `LogPaths` includes `C:\Windows\System32\LogFiles`, which `ScanAsync` counts (since `ScanAsync` doesn't call `Validator.IsSafeToDelete`), while `CleanAsync` skips 100% of those files because `ProtectedPrefixes` blocks `C:\Windows\System32\`.
- **Impact:** Scan claims large log space can be freed, then Clean skips all of them; additionally `System32\LogFiles` shouldn't be recursively targeted directly.

### BUG-FUNC-05: 6 of the 18 Documented Operations Missing or Unimplemented
- **Location:** `CleaningRules/CleaningRules.cs`, `Services/CleanerService.cs`, `ViewModels/SupportViewModels.cs`
- **Root Cause:** Refactor `ad480b4` dropped **Prefetch (03)**, **Windows Installer Cache safe inspection (14)**, **Shadow Copies Management (15)**, and **Pagefile Management (17)**, while leaving **Hibernation (16)** and **Disk Cleanup (18)** partially broken and absent from `CleanerService`.
- **Impact:** One-third of the application's documented feature set is missing or broken.

### BUG-FUNC-06: `DnsCacheCleaningRule` & `AdvancedToolsViewModel` Ignore Process Exit Codes and Stdout Deadlock
- **Location:** `CleaningRules/CleaningRules.cs` (lines 318–333), `Services/CleanerService.cs` (lines 206–218), `ViewModels/SupportViewModels.cs` (lines 221–232, 245–255)
- **Root Cause:** `ipconfig /flushdns` and `powercfg` never check `process.ExitCode` or timeout return value of `WaitForExit`; `DnsCacheCleaningRule` redirects `StandardOutput` without draining it and unconditionally sets `success = true`.
- **Impact:** Failed or timed-out commands are reported as `"Success"`.

### BUG-FUNC-07: `WindowsUpdateCacheCleaningRule` Silently Ignores Service Stop/Start Failures
- **Location:** `CleaningRules/CleaningRules.cs` (lines 444–490), `Services/CleanerService.cs` (lines 69–91, 224–260)
- **Root Cause:** `StopServiceAsync` and `StartServiceAsync` catch and swallow all exceptions returning `false`, ignore `bits` service, ignore `CancellationToken`, and never log or report if `wuauserv` failed to stop or failed to restart.
- **Impact:** Cache files remain locked without explanation, or `wuauserv` can fail to restart silently.

### BUG-FUNC-08: `DeliveryOptimizationCleaningRule` Misses Modern Windows 10/11 Cache Location
- **Location:** `CleaningRules/CleaningRules.cs` (line 279), `Services/CleanerService.cs` (line 98)
- **Root Cause:** Only checks `C:\Windows\SoftwareDistribution\DeliveryOptimization`; modern Windows 10/11 stores Delivery Optimization cache in `C:\Windows\ServiceProfiles\NetworkService\AppData\Local\Microsoft\Windows\DeliveryOptimization\Cache`.
- **Impact:** Misses the majority of Delivery Optimization cache on Windows 10/11 systems.

### BUG-FUNC-09: `Hibernation` Tool Never Detects Real State & Always Displays `false`
- **Location:** `ViewModels/SupportViewModels.cs` (lines 181–219)
- **Root Cause:** `HibernationEnabled` defaults to `false` and is never queried from Registry/`powercfg`/`hiberfil.sys` on initialization.
- **Impact:** User cannot see whether hibernation is currently enabled or how much disk space `hiberfil.sys` uses.

### BUG-FUNC-10: `LaunchDiskCleanup` Fire-and-Forget With No Verification or Error Handling
- **Location:** `ViewModels/SupportViewModels.cs` (lines 234–235)
- **Root Cause:** Calls `Process.Start(new ProcessStartInfo("cleanmgr") { UseShellExecute = true })` with no `try/catch`, no completion wait, no exit-code check, and no status update.
- **Impact:** No feedback on completion, failure, or recovered space.

### BUG-FUNC-11: `GetDirectorySize` / `GetDirectorySizeAsync` Aborts on First Access-Denied Subdirectory
- **Location:** `Services/FileSystemHelper.cs` (lines 40–77)
- **Root Cause:** Calls `Directory.EnumerateFiles(path, "*", SearchOption.AllDirectories)` without `EnumerationOptions { IgnoreInaccessible = true }`.
- **Impact:** Returns `0` or incomplete size on system folders like `C:\Windows\Temp`, `INetCache`, or `C:\Windows.old`.

### BUG-FUNC-12: `App.xaml.cs` Throws `ApplicationException` on Second Instance Exit
- **Location:** `App.xaml.cs` (lines 22–33, 98)
- **Root Cause:** `OnExit` calls `_mutex?.ReleaseMutex()` even when `isNewInstance == false` and the current process does not own the mutex.
- **Impact:** Crash on shutdown when a second instance detects the already-running instance.

### BUG-FUNC-13: `SafePathValidator` `ExcludedExtensions` Fails for Wildcard Patterns Like `"*.bak"`
- **Location:** `Helpers/SafePathValidator.cs` (lines 138–144)
- **Root Cause:** Prepends `.` to any entry not starting with `.`, turning `"*.bak"` into `".*.bak"`.
- **Impact:** Extension exclusions written as `"*.bak"` never match any files.

---

## Severity 3 — MEDIUM (UI Bindings, State Sync & Architecture)

### BUG-UI-01: `CleanerView.xaml` Empty State Binds `Visibility` to `bool`
- **Location:** `Views/CleanerView.xaml` (line 72)
- **Root Cause:** `InverseBoolConverter` returns `bool`, NOT `Visibility` (ignores `ConverterParameter=visibility`).
- **Impact:** XAML runtime binding error; empty state does not toggle properly.

### BUG-UI-02: `ScanResult` Does Not Implement `INotifyPropertyChanged`
- **Location:** `Models/ScanResult.cs`, `ViewModels/CleanerViewModel.cs` (lines 112–113, 281–285)
- **Root Cause:** `ScanResult.IsSelected` is a plain auto-property.
- **Impact:** Clicking `Select All`, `Select None`, or switching profiles (`Safe`/`Deep`/`Custom`) does not update checkboxes in the UI; toggling a checkbox does not recalculate `TotalFoundSize`, `TotalFoundFiles`, or `CanClean` (`CLEAN SELECTED` button enabled state).

### BUG-UI-03: `CleanerView.xaml` `CANCEL` Button Hidden During Cleaning
- **Location:** `Views/CleanerView.xaml` (line 188)
- **Root Cause:** `Visibility="{Binding IsScanning, Converter={StaticResource BoolToVisibilityConverter}}"` omits `IsCleaning`.
- **Impact:** Users cannot cancel an active cleaning session from the UI.

### BUG-UI-04: `CleanerView.xaml` Hides Progress During Scanning & Never Shows Logs or Report Summary
- **Location:** `Views/CleanerView.xaml` (lines 134–169), `ViewModels/CleanerViewModel.cs` (lines 47–48, 79, 221–225)
- **Root Cause:** Progress panel visibility is bound only to `IsCleaning`; `LogMessages`, `CurrentItem`, `TaskProgress`, and `ShowReport` are never rendered in XAML; `UniformGrid Columns="5"` only has 4 children.
- **Impact:** No feedback while scanning; live cleaning logs and final report summary are invisible to the user.

### BUG-UI-05: `AdvancedToolsView.xaml` Status Banner Permanently Broken
- **Location:** `Views/AdvancedToolsView.xaml` (line 24)
- **Root Cause:** Uses `RelativeSource={RelativeSource Self}` (binding to `Border.AdvancedStatus` instead of ViewModel), passes a `string` to `BoolToVisibilityConverter` (expects `bool`), and lacks `BoolToVisibilityConverter` in `UserControl.Resources` / `App.xaml`.
- **Impact:** Status messages in Advanced Tools can never be seen (and can cause `StaticResource` resolution failure).

### BUG-UI-06: `SettingsView.xaml` `DefaultProfile` ComboBox Type Mismatch
- **Location:** `Views/SettingsView.xaml` (lines 19–20), `ViewModels/SupportViewModels.cs` (line 139)
- **Root Cause:** `ItemsSource="{Binding Profiles}"` is `string[]`, while `SelectedItem="{Binding Settings.DefaultProfile}"` is `CleaningProfileType` enum.
- **Impact:** ComboBox appears empty and cannot save `DefaultProfile`.

### BUG-UI-07: `SettingsView.xaml` Unwired Settings & Overlapping Controls
- **Location:** `Views/SettingsView.xaml` (lines 14–100), `ViewModels/SupportViewModels.cs` (lines 123–175)
- **Root Cause:** `Theme`, `ConfirmMediumRiskTasks`, `SkipHighRiskTasks`, `EnableAdvancedTools`, `KeepCleaningHistory`, `EnableDetailedLogs` have no runtime effect; `ExcludedFiles` & `ExcludedExtensions` have no UI; `Add` button overlaps the `ExclusionInput` TextBox; dark-theme ComboBox popup renders unreadable white-on-white; `SaveCommand` shows no confirmation message.
- **Impact:** Almost all Settings controls appear to work visually but do nothing.

### BUG-UI-08: `CleaningEngine` Progress Race Condition & False Success Logging
- **Location:** `Services/CleaningEngine.cs` (lines 52, 70, 89, 91)
- **Root Cause:** Reuses a single mutable `CleaningProgress` instance across async `Progress<T>` notifications; logs `_logger.Success` even when `result.Success == false`.
- **Impact:** Stale/jumping progress numbers and misleading success entries in log files.

### BUG-UI-09: `ScanService` Swallows Cancellation State
- **Location:** `Services/ScanService.cs` (lines 45–49)
- **Root Cause:** Catches `OperationCanceledException` and breaks instead of rethrowing, so `CleanerViewModel` treats a cancelled scan as `"Scan complete"`.
- **Impact:** Cancelled scans display misleading completion status.

### BUG-UI-10: Cross-ViewModel State Never Refreshes (`Dashboard`, `History`, `Settings`)
- **Location:** `ViewModels/AppViewModel.cs`, `CleanerViewModel.cs`, `SupportViewModels.cs`
- **Root Cause:** Finishing a clean does not refresh `DashboardViewModel` or `HistoryViewModel`; scanning never calls `DashboardViewModel.UpdateJunkFound`; `HistoryView` has no button for `ExportReportAsync` and no confirmation on `ClearHistoryCommand`.
- **Impact:** Dashboard and History display stale data until app restart; history can be wiped accidentally.

### BUG-UI-11: `MainViewModel` Legacy Bugs & Unit-Test NRE on `Application.Current`
- **Location:** `ViewModels/MainViewModel.cs` (lines 79–82, 110–125, 166, 176), `ViewModels/CleanerViewModel.cs` (lines 140, 149, 163, 198, 213, 231)
- **Root Cause:** Direct calls to `Application.Current.Dispatcher.Invoke` throw `NullReferenceException` when `Application.Current` is null (e.g., unit tests); `MainViewModel` uses `async () => await ...` inside sync `RelayCommand`, runs only 8 of 9 tasks while dividing progress by `9.0`, and never resets `CleanerService` counters on re-run.
- **Impact:** Untestable ViewModels, inaccurate progress, double-counted stats on second run.

### BUG-UI-12: `MainWindow` Active Nav Highlight Unused, Hardcoded OS Label, Unsafe `DragMove`
- **Location:** `Views/MainWindow.xaml` (lines 50, 81–124), `Views/MainWindow.xaml.cs` (line 21)
- **Root Cause:** Hardcoded `"Windows 11 x64"`; `NavButtonActive` never triggered via `ActiveNav`; `DragMove()` called without checking `e.LeftButton == MouseButtonState.Pressed` or double-click maximize.
- **Impact:** No visual active-tab indicator; wrong OS text on Windows 10; potential `DragMove` exception on double-click.

---

## Severity 4 — LOW (Polish, Dead Code & Documentation)

### BUG-LOW-01: `MainWindow` & `App.xaml.cs` Sync Startup Settings Load & Hardcoded `detailedLogs: false`
- **Location:** `App.xaml.cs` (lines 55, 81)
- **Impact:** Detailed logging setting never activates; potential UI synchronization context deadlock.

### BUG-LOW-02: `UpdateService` Unwired & Invalid Default GitHub API URL
- **Location:** `Models/AppSettings.cs` (line 39), `Services/UpdateService.cs`
- **Impact:** Update check feature exists in code but is unreachable and pointed at a malformed GitHub API URL.

### BUG-LOW-03: `UnitTest1.cs` Empty Boilerplate & Unused NuGet Package
- **Location:** `ExtremeUltraDeepCleaner.Tests/UnitTest1.cs`, `ExtremeUltraDeepCleaner.csproj` (`Microsoft.Extensions.Logging.Abstractions`)
- **Impact:** Clutter in test suite and build graph.

### BUG-LOW-04: `WindowsIdentity.GetCurrent()` Not Disposed in `AdminService`
- **Location:** `Services/AdminService.cs` (line 17)
- **Impact:** Minor handle leak on repeated admin checks.

### BUG-LOW-05: `app.manifest` Version Still `1.0.0.0`
- **Location:** `ExtremeUltraDeepCleaner/app.manifest` (line 3)
- **Impact:** Out of sync with `2.0.0.0` in `.csproj`.

### BUG-LOW-06: Documentation Out of Sync with Source Code
- **Location:** `README.md`, `MASTER_GUIDE.md`, `DISTRIBUTION.md`, `EXPORT/*.txt`
- **Impact:** Claims `.NET 8`, `1.0.0`, and "100% Complete / All 18 tasks functional" when reality is `.NET 10`, `2.0.0`, and multiple broken/missing operations.
