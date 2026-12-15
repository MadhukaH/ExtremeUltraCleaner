# CHANGELOG — EXTREME ULTRA DEEP CLEANER PRO

All notable changes to this project are documented in this file.

## [2.0.0] — 2026-12-15

### Added
- **Complete 18-Operation Engine:** Full scan-before-clean and safe maintenance coverage across all 18 operations (User Temp, Windows Temp, Prefetch, Windows Update Cache, Delivery Optimization, Error Reports, Recycle Bin via Shell APIs, Thumbnail Cache, Disposable Logs, Internet/Edge Cache, 6-Browser Cache Cleaner, DNS Flush, Windows.old Maintenance, Installer Cache Read-Only Inspector, Shadow Copies Management, Hibernation Management, Pagefile Inspector, and Windows Disk Cleanup Integration).
- **Least-Privilege Elevation Workflow:** `app.manifest` updated to `asInvoker` with an on-demand **🛡 Run as Admin** title-bar command (`AppViewModel.RestartAsAdminCommand`, `AdminService.TryRequestElevation`) and smooth single-instance mutex handoff in `App.xaml.cs`.
- **Crash-Safe Atomic Persistence (`AtomicFileHelper.cs`):** Temp-file + `FileOptions.WriteThrough` + native `File.Replace` `.bak` backups and automatic `.corrupted` preservation/recovery for `SettingsService` and `CleaningHistoryService`.
- **Bounded Log Rotation (`LoggingService.cs`):** Automatic 10 MB per-file rotation (up to 5 rotated files per day) with cached directory initialization.
- **Native Windows Installer (`Installer/`):** WiX Toolset v5 `.msi` package (`WixUI_FeatureTree`, custom install folder, Start Menu shortcut, optional Desktop shortcut, Add/Remove Programs uninstall, `MajorUpgrade`, 64-bit Windows 10/11 launch check).
- **Reproducible Release Pipeline (`BUILD_RELEASE.ps1`):** Automates clean Release build, full test suite gate, Portable single-file publish, MSI compilation, optional Authenticode signing, `EXPORT/` packaging, and `SHA256SUMS.txt` generation.
- **Comprehensive Automated Test Suite:** Expanded to **121 automated xUnit tests** covering unit logic, security/TOCTOU boundaries, real NTFS long paths/Unicode/ACLs/junctions, multi-resolution/DPI WPF layouts, live theme switching, crash recovery, concurrency, and E2E workflows.

### Changed
- **Directory Scanning Performance (`FileSystemHelper.cs`):** Replaced dual enumeration + triple per-file Win32 attribute lookups with single-pass `FileSystemEnumerable`, achieving a **10.46× speedup** (`399.64 ms` → `38.22 ms` for 5,000 files).
- **Live Theme Switching (`ThemeManager.cs`, `DarkTheme.xaml`, all 7 XAML views):** Replaced silent no-op mutation of frozen BAML `SolidColorBrush` instances with frozen brush replacement and `{DynamicResource}` references across all views and styles.
- **Startup Performance (`AppViewModel.cs`, `BrowserCleanerViewModel`):** Deferred browser disk scanning until first navigation to the Browser Cleaner tab.
- **Safe System Maintenance Defaults:** Protected Windows Installer cache, Shadow Copies, Hibernation, Pagefile, and `Windows.old` from destructive automatic deletion while preserving safe supported alternatives.

### Fixed
- Fixed silent failure of Light/Dark theme switching caused by frozen WPF BAML `SolidColorBrush` resources.
- Fixed concurrent `HistoryViewModel.LoadAsync` race condition that could duplicate session entries on rapid refresh.
- Fixed double-counting of Temp and WER files between `SystemLogCleaningRule` and Ops 01/02/06 in Deep Clean scans.
- Fixed `UpdateService` falsely reporting "up to date" when network/endpoint was unreachable.
- Fixed `SafePathValidator` exclusion cache not invalidating when an exclusion list was replaced with a new list of identical length.
- Fixed `FileSystemHelper.SafeDeleteFileWithResult` not restoring `FileAttributes.ReadOnly` when `File.Delete` failed on locked files.
- Fixed `DispatcherHelper.Invoke` hang/crash edge case during WPF dispatcher shutdown.
- Fixed narrow-viewport & high-DPI button/layout overflow and taskbar-aware window maximize bounds (`MainWindow.xaml.cs`).
- Fixed loose `app.manifest` leaking into Portable publish output (`ExtremeUltraDeepCleaner.csproj`).
- Removed unused `Microsoft.Extensions.Logging.Abstractions` NuGet dependency.

### Security
- Hardened scan-to-delete boundary with root containment checks (`IsContainedWithinRoot`), fail-closed ancestor reparse-point traversal detection (`HasReparsePointInPath`), and parent-junction blocking on direct file deletes.
- Blocked raw Windows device namespaces (`\\.\`, `\\?\GLOBALROOT`, `\\?\Volume`) and NTFS Alternate Data Streams (`:stream`) in `SafePathValidator.TryNormalizePath`.
- Resolved built-in Windows executables explicitly to canonical `%SystemRoot%\System32\*.exe` in `ProcessRunner`.
- Capped detailed error lists (`MaxDetailedErrors = 200`) and live UI logs (`1,000` entries) to prevent unbounded memory growth.

## [1.0.0] — Legacy Baseline
- Initial single-window utility with legacy `CleanerService` prototype and exported v1.0.0 binary.
