# Automated & Windows Verification Test Results

**Execution Date:** 2026-12-15  
**Host OS:** Microsoft Windows 11 Pro (Version `10.0.26300`, 64-bit)  
**Runtime:** `.NET 10.0.12` (SDK `10.0.401`)  
**Test Framework:** xUnit `2.9.3` / VSTest Adapter `3.1.4`  
**Command Executed:**  
`dotnet test ExtremeUltraDeepCleaner.Tests/ExtremeUltraDeepCleaner.Tests.csproj -c Release --verbosity minimal --logger "console;verbosity=normal"`

---

## 1. Overall Results Summary

| Metric | Value |
|---|---|
| **Configuration** | `Release` |
| **Total Tests Executed** | **93** |
| **Passed** | **93** |
| **Failed** | **0** |
| **Skipped** | **0** |
| **Total Duration** | **7.08 seconds** |
| **Test Outcome** | **PASSED (100%)** |

---

## 2. Breakdown by Test Suite

| Test File | Test Class(es) | Tests | Status | Key Behaviors Verified |
|---|---|---|---|---|
| `CleanerTests.cs` | `ByteFormatterTests`, `SafePathValidatorTests`, `CleaningProfileTests`, `CleaningSessionTests`, `AppSettingsDefaultsTests`, `RiskLevelColorTests` | 34 | **34/34 Passed** | Byte formatting, protected Windows paths, exclusions, profile risk bounds, session formatting, risk badge colors |
| `CoreInfrastructureTests.cs` | `CoreSafePathValidatorTests`, `FileSystemHelperTests`, `EngineAndPersistenceTests` | 24 | **24/24 Passed** | Additional protected paths (drive roots, WinSxS, Boot, Fonts, Recovery), malformed path rejection, `*.bak`/`.bak`/`bak` exclusions, **real Windows directory junction (`mklink /J`) inside temp blocked & target untouched**, `SafeDeleteFileAsync` actual byte size, locked file skipped with error (never deleted), `ReadOnly` file deletion, cancellation token, `CleaningEngine` immutable progress snapshots & truthful failure logs, `ScanService` cancellation propagation, `AsyncRelayCommand` atomic double-execution guard, JSON persistence round-trip |
| `CleaningOperationsBatch02Tests.cs` | `CleaningOperationsBatch02Tests` | 7 | **7/7 Passed** | OP 01 User Temp (exclusions, ReadOnly, locked file, post-verify), OP 02 Windows Temp, OP 03 Prefetch (`*.pf` only, `Layout.ini` & `ReadyBoot` untouched), OP 04 Windows Update Cache (`wuauserv`/`bits` selective stop & restore + stop-failure handling), OP 05 Delivery Optimization (legacy + modern NetworkService paths + `DoSvc`), OP 06 Error Reports (ProgramData + LocalAppData WER) |
| `CleaningOperationsBatch03Tests.cs` | `CleaningOperationsBatch03Tests` | 10 | **10/10 Passed** | OP 04 service-restart failure reports `Success = false`; OP 07 Recycle Bin fixed + removable drives via `IRecycleBinApi`, failure HRESULT reporting, **Live Windows `SHQueryRecycleBinW`**, OP 08 Thumbnail Cache separates deleted vs locked `thumbcache*.db`, OP 09 Log Files deletes only old `.log` (>7d) preserving recent logs & `.evtx`, OP 10 Internet Cache handles hidden + locked files, OP 11 Browser Cache **all 6 browsers (Chrome, Edge, Firefox, Brave, Opera, Opera GX) multi-profile with 100% survival of passwords/cookies/bookmarks/history/extensions**, OP 12 DNS Flush exit-code check + **Live Windows `ipconfig /flushdns`** |
| `CleaningOperationsBatch04Tests.cs` | `CleaningOperationsBatch04Tests` | 11 | **11/11 Passed** | OP 13 Windows.old scans & invokes `cleanmgr.exe` without ever calling manual `Directory.Delete` + failure exit code test; OP 14 Windows Installer Cache read-only `.msi`/`.msp`/`$PatchCache$` inspection with **0 files deleted**; OP 15 Shadow Copies `vssadmin` output parser (multiple/none/access-denied) + confirmation refusal; OP 16 Hibernation detection, confirmation refusal, reversible disable/enable + **Live Windows Registry/`hiberfil.sys` check**; OP 17 Pagefile parser (system-managed & custom) + **Live Windows Registry/`GlobalMemoryStatusEx` check**; OP 18 Disk Cleanup exit-code verification & space-freed delta; Unified `CleanerService` reset & reporting |
| `ViewModelsAndUiIntegrationTests.cs` | `ViewModelsAndUiIntegrationTests` | 7 | **7/7 Passed** | All 5+ value converters; `CleanerViewModel` live `ScanResult.IsSelected` INPC totals, Medium confirmation block/approve, `SkipHighRiskTasks`, history saving; `BrowserCleanerViewModel` per-browser selective clean; `AdvancedToolsViewModel` live Hibernation/Pagefile init, `EnableAdvancedTools` gating & confirmation; `AppViewModel` cross-page nav + Settings→Logger/Cleaner propagation + History report export; `MainViewModel` safe sequential execution; **Real WPF STA instantiation & layout pass of all 6 UserControls + `MainWindow` + Dark/Light theme switching (0 XAML/resource errors)** |

---

## 3. Bugs Caught & Fixed During Testing

1. **Live Windows 11 DNS Elevation Detection (`Op12_LiveWindows_DnsFlush_ExecutesAndVerifiesExitCode`):** Running real `ipconfig /flushdns` under a non-elevated Windows 11 session returned exit code `1` with `"The requested operation requires elevation"`. This proved our `ProcessRunner` catches real non-zero exit codes accurately and revealed that `DnsCacheCleaningRule.RequiresAdministrator` needed to be `true` (previously defaulted to `false`).
2. **WPF STA `Dispatcher` Shutdown Race (`WpfViews_AllViewsAndMainWindow_InstantiateAndMeasureWithoutErrors`):** Instantiating `App` on a background STA test thread left `Application.Current.Dispatcher` active after thread exit, stalling parallel tests invoking `DispatcherHelper.Invoke`. Fixed `DispatcherHelper.Invoke` to guard `HasShutdownStarted`, `HasShutdownFinished`, `Thread.IsAlive`, and `TaskCanceledException`, and cleanly shut down the STA dispatcher in `finally`.
3. **`BrowserCleanerViewModel` Constructor Refresh Race (`BrowserCleanerViewModel_ScansAndCleansSelectedBrowsersOnly`):** Fire-and-forget constructor `RefreshAsync` immediately set `IsBusy = true`, causing an immediate subsequent `ExecuteRefreshAsync` call to return early due to `CanExecute == false`. Fixed by storing `_initialRefreshTask` and awaiting it before executing follow-up commands.

---

## 4. Non-Destructive Live Host Verification vs Elevated VM Scope

- **Verified Live on Host Windows 11 Pro (Build 26300, non-elevated):**
  - `WindowsRecycleBinApi.QueryDrive(@"C:\")` (`SHQueryRecycleBinW` returned `S_OK`)
  - `WindowsSystemInfoProvider.GetHibernationStatus()` (read real Registry & `hiberfil.sys` without modification)
  - `WindowsSystemInfoProvider.GetPagefileConfig()` (read real Registry & `GlobalMemoryStatusEx` without modification)
  - `DnsCacheCleaningRule` live `ipconfig /flushdns` (verified truthful non-elevated error capture instead of false success)
  - Real Windows NTFS directory junction creation (`mklink /J`) & verified zero traversal in isolated temp directory
  - Real WPF STA rendering & measurement of `MainWindow` and all 6 views
- **Not Executed Destructively on Host OS (by design, per Stage 07 safety policy):**
  - Elevated deletion against live `C:\Windows\Temp`, `C:\Windows\Prefetch`, `C:\Windows\SoftwareDistribution\Download`
  - Elevated `wuauserv`/`bits` stop/restart on host Windows
  - Elevated `SHEmptyRecycleBinW` emptying the developer's Recycle Bin
  - Elevated `powercfg /h off`, `vssadmin delete shadows`, or interactive `cleanmgr.exe` removal of a real `C:\Windows.old`
  - All of these code paths are thoroughly tested via isolated fixtures and dependency-injected service/process abstractions and are ready for final interactive smoke testing in an elevated Windows 10/11 VM.
