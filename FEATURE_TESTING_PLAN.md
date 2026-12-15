# Feature Testing Plan

**Project:** Extreme Ultra Deep Cleaner PRO  
**Testing Framework:** xUnit (`ExtremeUltraDeepCleaner.Tests`, `net10.0-windows`)  
**Safety Mandate:** NEVER run destructive tests against real Windows system directories (`C:\Windows`, `%TEMP%`, real browser profiles, real Recycle Bin, real Shadow Copies, real Pagefile, or real Hibernation state). All file-deletion tests MUST run in freshly created isolated temporary test directories (`Path.Combine(Path.GetTempPath(), "EUDC_Tests_" + Guid.NewGuid())`) and clean up after themselves.

---

## 1. Test Categories & Isolation Strategy

| Layer | Strategy | Verification Scope |
|---|---|---|
| **Core FileSystem & Path Safety** | Isolated temp directories + real Windows junctions (`mklink /J` / `Directory.CreateSymbolicLink`) + open `FileStream(..., FileShare.None)` locked files + `FileAttributes.ReadOnly` | Size calculation, file counts, skipped counts, error lists, `SafeDeleteFileAsync`, reparse-point non-traversal, exclusion rules, invalid paths, cancellation |
| **Cleaning Operations 01–12** | Isolated directory fixtures + fake `IServiceManager`, `IRecycleBinApi`, `IProcessRunner` | Target detection, scanning, size/count estimation, execution, locked files, permissions, cancellation, post-verification, zero sensitive data loss |
| **Cleaning Operations 13–18** | Isolated fixtures + fake `IProcessRunner`, `ISystemInfoProvider`, `IConfirmationService` | Safe Windows.old workflow (no manual delete), read-only Installer Cache inspection (0 deletes), Shadow Copies protection & confirmed management, Hibernation state detection & toggle, Pagefile detection (0 WMIC), Disk Cleanup exit-code verification |
| **Engine, Services & Persistence** | Isolated AppData folders for `SettingsService`, `CleaningHistoryService`, `LoggingService`, `ScanService`, `CleaningEngine`, `CleanerService` | Progress monotonicity & immutability, cancellation propagation, truthful error logging, JSON round-trip, retention policies |
| **ViewModels & WPF UI (STA)** | `[StaFact]` / STA thread tests + headless ViewModel tests with fake `IConfirmationService` | `INotifyPropertyChanged` on `ScanResult`, profile switching, `SelectAll`/`SelectNone`, concurrency lock (`CanExecute`), confirmation blocking/allowing, XAML resource & converter resolution, all 6 Views + `MainWindow` instantiation without exceptions |
| **Non-Destructive Live Windows Verification** | Read-only OS queries on actual Windows 11 host | Real `SHQueryRecycleBinW` query, real `Registry` pagefile & hibernation status read, real `GlobalMemoryStatusEx`, real `BrowserDetectionService` detection, real `AdminService` check, real `ipconfig /flushdns` execution |

---

## 2. Per-Feature Test Matrix

### Batch 01 — Core Infrastructure
- `SafePathValidatorTests`:
  - Blocks all protected Windows paths (dynamic `%WINDIR%`, `System32`, `WinSxS`, `Installer`, `ProgramFiles`, `Users`, drive roots, user personal folders).
  - Blocks null, empty, whitespace, and malformed paths (`"C:\\bad|path"`, `"<>:"`) without throwing.
  - Blocks ALL file symlinks and directory junctions — **including junctions located inside a `\temp\` or `\cache\` directory!**
  - Enforces `ExcludedFolders` (exact + nested), `ExcludedFiles`, and `ExcludedExtensions` (`.bak`, `bak`, `*.bak`, case-insensitive).
- `FileSystemHelperTests`:
  - `SafeDeleteFileAsync` returns exact byte size of deleted file; returns `0` (and `Deleted = false` with error message in `SafeDeleteFileWithResultAsync`) when file is locked or missing.
  - Clears `ReadOnly` attribute on safe files and deletes them accurately.
  - `ScanDirectoryAsync` & `GetDirectorySizeAsync` count nested files accurately, skip excluded items and reparse points, and do not abort on locked/inaccessible files.
  - `SafeEmptyDirectoryAsync` deletes regular files & empty subdirectories, leaves locked files and excluded files/folders untouched, NEVER deletes files inside a junction target directory, returns exact `(BytesFreed, FilesDeleted, FilesSkipped, Errors)`.
  - `CancellationToken` cancels scanning and emptying promptly.
- `CleaningEngineAndScanServiceTests`:
  - Progress reports are immutable snapshots with accurate weighted `OverallProgressPercent` reaching 100%.
  - Failed rule (`Success = false`) logs Warning/Error (not Success) and aggregates errors.
  - Cancellation stops remaining rules and sets `session.WasCancelled = true` (and cancels `ScanService` properly).
  - Exception in one rule is isolated and recorded without crashing subsequent rules.

### Batch 02 — Operations 01–06
- **01 User Temp:** Scan/clean isolated temp root with nested folders, read-only files, locked file, excluded file, junction to outside folder → verify exact bytes/count, outside junction target intact, post-scan confirms cleaned files gone.
- **02 Windows Temp:** Scan/clean isolated dir, verify `RequiresAdministrator == true`, verify accurate counts & locked skips.
- **03 Prefetch:** Isolated prefetch dir with `.pf` files, `Layout.ini`, `ReadyBoot\trace.etl` → verify ONLY `.pf` files are scanned & deleted, `Prefetch` directory & `ReadyBoot` remain intact, RiskLevel is `Medium`.
- **04 Windows Update Cache:** Isolated download dir + fake `IServiceManager`:
  - Case A: `wuauserv` and `bits` running → both stopped, files deleted, both restarted.
  - Case B: `wuauserv` already stopped → not unnecessarily started afterward.
  - Case C: `wuauserv` fails to stop → reports error/warning cleanly without silent fake success.
  - Case D: Cancelled mid-clean → previously running services STILL restored in `finally`.
- **05 Delivery Optimization:** Isolated multi-directory fixture (legacy + NetworkService cache) → both scanned & cleaned accurately with `DoSvc` state restoration.
- **06 Error Reports:** Isolated ProgramData + LocalAppData WER fixtures → both scanned & cleaned accurately; locked crash dump counted as skipped, not deleted.

### Batch 03 — Operations 07–12
- **07 Recycle Bin:** Fake `IRecycleBinApi` with multiple fixed & removable drives:
  - Scans total items & bytes accurately via `QueryRecycleBin`.
  - Cleans via `EmptyRecycleBin` (never touches filesystem directly).
  - Handles empty Recycle Bin (`0` items) gracefully.
  - Reports failure truthfully on non-zero HRESULT.
  - Live non-destructive Windows test: `WindowsRecycleBinApi.QueryDrive` succeeds on `C:\`.
- **08 Thumbnail Cache:** Isolated Explorer dir with unlocked `thumbcache_32.db`, locked `thumbcache_256.db`, and unrelated `other.dat`:
  - Unlocked thumbcache deleted & bytes counted.
  - Locked thumbcache counted in `FilesSkipped` (NOT `FilesDeleted`) with error/skip detail.
  - `other.dat` untouched.
- **09 Log Files:** Isolated log dirs with:
  - `old.log` (LastWriteTime = 10 days ago) → scanned & deleted.
  - `recent.log` (LastWriteTime = 1 day ago) → NOT scanned, NOT deleted.
  - `security.evtx` (10 days ago) → NOT scanned, NOT deleted.
  - `locked_old.log` (10 days ago, open handle) → scanned, skipped on clean (NOT counted as deleted).
  - Verify `System32\LogFiles` is NOT targeted.
- **10 Internet / Edge Cache:** Isolated INetCache dir with regular + hidden cache files + junction + locked file → hidden & regular cache files cleaned, junction target preserved, locked file skipped.
- **11 Browser Cache:** Isolated fake `%LOCALAPPDATA%` & `%APPDATA%` containing all 6 browsers (**Chrome, Edge, Firefox, Brave, Opera, Opera GX**) with multiple profiles (`Default`, `Profile 1`, `abc123.default-release`) containing:
  - Cache files (`Cache\Cache_Data`, `Code Cache`, `GPUCache`, Firefox `cache2`, Opera LocalAppData `Cache\Cache_Data`).
  - Sensitive user data (`Login Data`, `Cookies`, `History`, `Bookmarks`, `Web Data`, `Extensions\ext1.crx`, `places.sqlite`, `logins.json`, `cookies.sqlite`, `key4.db`).
  - Assert ALL cache files across all 6 browsers & all profiles are scanned and cleaned, while **100% of sensitive user files survive untouched!**
  - Assert running-browser detection flags `BrowserIsRunning = true`.
- **12 DNS Cache Flush:** Fake `IProcessRunner`:
  - Exit code 0 → `Success = true`, `FilesDeleted = 1`.
  - Exit code 1 / stderr error → `Success = false`, `FilesDeleted = 0`, error recorded.
  - Timeout / cancellation → handled accurately.
  - Live Windows test: real `ipconfig /flushdns` executes and returns exit code 0.

### Batch 04 — Operations 13–18
- **13 Windows.old:** Isolated fake `Windows.old` directory + fake `IProcessRunner`:
  - Scan calculates accurate size & file count.
  - Clean NEVER deletes files directly via `Directory.Delete`; invokes supported Windows cleanup command, verifies exit code, and re-scans to compute actual recovered bytes.
  - Non-existent `Windows.old` returns clean 0-byte result without invoking external tools.
- **14 Windows Installer Cache:** Isolated fake Installer dir with `.msi`, `.msp`, and `$PatchCache$` files:
  - Scan & Inspection return exact total size and `.msi`/`.msp` counts.
  - Executing `CleanAsync` / safe maintenance NEVER deletes a single file (all files still exist afterwards!).
- **15 Shadow Copies Management:**
  - Verify normal `CleanerViewModel` Safe/Deep profiles NEVER include shadow copy deletion.
  - Parse realistic `vssadmin list shadows` outputs (multiple shadows, no shadows, access denied).
  - Verify explicit confirmation required before any shadow copy cleanup; if user declines, `IProcessRunner` is NOT called.
  - Verify exit code checked when confirmed.
- **16 Hibernation Management:**
  - Fake `ISystemInfoProvider` + `IProcessRunner`: detects Enabled (with `hiberfil.sys` size), Disabled, Unavailable.
  - Disabling requires confirmation; declining leaves hibernation untouched; accepting runs `powercfg /h off`, checks exit code, and re-queries state.
  - Enabling runs `powercfg /h on`, checks exit code, and re-queries state.
  - Live non-destructive Windows test: reads real hibernation state without modifying it.
- **17 Pagefile Management:**
  - Parses Registry `PagingFiles` (`?:\\pagefile.sys` system-managed, `C:\pagefile.sys 4096 8192` custom, empty/disabled).
  - Verifies `wmic` is NEVER called and `pagefile.sys` is NEVER deleted.
  - Live non-destructive Windows test: reads real Registry pagefile config + `GlobalMemoryStatusEx`.
- **18 Windows Disk Cleanup Integration:**
  - Fake `IProcessRunner` + drive free space delta: exit code 0 reports success & freed bytes; non-zero exit code reports `Success = false` with exit code error; cancellation terminates cleanly.

### Batch 05 & 06 — UI, ViewModels, Converters & Integration
- `ConverterTests`: `BoolToVisibilityConverter`, `InverseBoolToVisibilityConverter`, `NonEmptyStringToVisibilityConverter`, `InverseBoolConverter`, `StringEqualsConverter`.
- `ViewModelTests`:
  - `CleanerViewModel`: `ScanResult.IsSelected` fires `PropertyChanged`, updates totals & `CanClean`, respects `ConfirmMediumRiskTasks` & `SkipHighRiskTasks`, prevents double-execution, cancels cleanly, writes history only when `KeepCleaningHistory == true`.
  - `BrowserCleanerViewModel`: refreshes, detects running browser warning, cleans selected browsers accurately.
  - `AdvancedToolsViewModel`: loads real Hibernation, Pagefile, Shadow Copies, Installer Cache, Windows.old statuses; enforces confirmations; surfaces errors in `AdvancedStatus`.
  - `HistoryViewModel`: loads, exports report file, requires confirmation on Clear.
  - `SettingsViewModel`: binds `CleaningProfileType` properly, adds/removes folder/file/extension exclusions, saves and raises settings-changed notification.
  - `MainViewModel` & `CleanerService`: all 18 methods accessible, accurate step reporting, counter reset on re-run, cancellation works.
- `WpfViewInstantiationTests` (run on STA thread):
  - Load `DarkTheme.xaml` + converters and instantiate `DashboardView`, `CleanerView`, `BrowserCleanerView`, `AdvancedToolsView`, `HistoryView`, `SettingsView`, and `MainWindow` with `AppViewModel` to verify 0 XAML parse or `StaticResource` errors!

---

## 3. Release Build & Final Verification Gate
1. `dotnet clean`
2. `dotnet build ExtremeUltraDeepCleaner/ExtremeUltraDeepCleaner.csproj -c Release` → 0 errors, 0 warnings.
3. `dotnet test ExtremeUltraDeepCleaner.Tests/ExtremeUltraDeepCleaner.Tests.csproj -c Release --verbosity normal` → 100% passed, 0 skipped, 0 fabricated.
4. Honest verification log distinguishing automated isolated tests, live non-destructive Windows checks, and any elevated-only runtime actions.
