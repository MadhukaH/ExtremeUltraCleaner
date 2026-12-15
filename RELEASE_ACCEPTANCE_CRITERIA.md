# Release Acceptance Criteria

**Project:** Extreme Ultra Deep Cleaner PRO `v2.0.0`  
**Effective Date:** 2026-12-15

An application build may be promoted to **Public Release** ONLY when every mandatory criterion below is satisfied (or explicitly waived/completed by the human release owner for environment-blocked external criteria).

---

## 1. Build & Code Quality Gates (Mandatory — Automated)

1. `dotnet clean -c Release` and `dotnet build -c Release --no-incremental` complete with **0 errors and 0 warnings**.
2. Zero unused NuGet packages bundled into the application output.
3. No placeholder methods, no fake success paths, no swallowed critical exceptions, and no disconnected UI buttons/commands.
4. Target framework is a supported LTS release (`net10.0-windows`, .NET 10 LTS through Nov 2028).

## 2. Automated & Windows Validation Gates (Mandatory — Automated)

5. **100% of automated unit, security, reliability, UI/DPI, and integration tests pass** in `Release` configuration (`0 failed`, `0 skipped`).
6. **Security boundary verification:**
   - Leaf AND intermediate ancestor directory junctions/symlinks inside cleaning targets are NEVER traversed or deleted (fail-closed on unreadable attributes).
   - Every file deletion re-validates containment inside the intended target root + `SafePathValidator` immediately prior to deletion (TOCTOU mitigation).
   - Paths >260 characters (`\\?\` extended paths), Unicode filenames, NTFS ACL access-denied entries, locked files, and read-only files are handled accurately without false deletion counts or crashes.
   - All built-in Windows system executables (`ipconfig.exe`, `powercfg.exe`, `vssadmin.exe`, `cleanmgr.exe`, `cmd.exe`, `SystemPropertiesProtection.exe`, `SystemPropertiesPerformance.exe`) resolve explicitly to canonical `%SystemRoot%\System32\...` paths.
7. **Data safety verification:**
   - Browser Cache Cleaner supports Chrome, Edge, Firefox, Brave, Opera, and Opera GX across all profiles and preserves 100% of passwords, cookies, bookmarks, history, extensions, and profile roots.
   - Windows Installer Cache (`C:\Windows\Installer` & `$PatchCache$`) is strictly read-only inspected and NEVER deleted.
   - `Windows.old` is NEVER manually deleted via `Directory.Delete`.
   - Pagefile configuration is preserved without ever invoking obsolete `wmic`.
   - Shadow Copies / Restore Points are protected by default during normal cleaning.
8. **Reliability verification:**
   - `SettingsService` and `CleaningHistoryService` perform atomic temp-file writes with `.bak` backup and recover cleanly from truncated/corrupted JSON files.
   - `LoggingService` enforces size-based log file rotation so daily logs cannot grow unboundedly.
   - Concurrent save/clean invocations cannot corrupt state or double-execute.

## 3. UI, Resolution, DPI & Performance Gates (Mandatory — Automated)

9. Complete workflow (`Launch → Scan → Review → Select → Confirm → Clean → View Report → History → Export`) verified end-to-end.
10. All 6 views + `MainWindow` instantiate, measure, and arrange without clipping, negative layout metrics, or runtime binding exceptions across:
    - Resolutions: `1280×720`, `1366×768`, `1920×1080`, `2560×1440`, `3840×2160`
    - Windows DPI scales: `100%`, `125%`, `150%`, `175%`, `200%`
    - Both **Dark** and **Light** themes.
11. Performance measured and recorded for startup, memory footprint, large-directory scanning (2,500+ files), and cleaning; zero unnecessary startup disk scans.

## 4. Packaging & Distribution Gates

12. Reproducible `BUILD_RELEASE.ps1` script builds verified self-contained single-file `win-x64` Portable EXE with correct `2.0.0.0` version metadata and custom `app.ico` icon.
13. Windows Installer project/package created with Start Menu shortcut, optional Desktop shortcut, install directory selection, upgrade support, and clean uninstall (no invented publisher identity or contact details).
14. `SHA256SUMS.txt` generated directly from the final built artifacts in `EXPORT/`.
15. Unsigned status clearly disclosed unless signed with a trusted Authenticode certificate.

## 5. External Human / VM Sign-Off Gates (Required Before Public Release)

16. **Elevated Windows 10 & Windows 11 Disposable VM Testing:** UAC approval/denial, live `wuauserv`/`bits` stop & restart, live `SHEmptyRecycleBinW`, live `powercfg /h off|on`, live `vssadmin`, live `cleanmgr.exe`, clean-VM execution without pre-installed .NET runtime, and installer fresh-install/upgrade/uninstall/reinstall verification.
17. **Code Signing (Recommended for Public Distribution):** Authenticode signing with a valid OV/EV certificate and verified publisher metadata.
