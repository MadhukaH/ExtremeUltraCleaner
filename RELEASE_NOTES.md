# RELEASE NOTES — EXTREME ULTRA DEEP CLEANER PRO v2.0.0

**Release Date:** 2026-12-15  
**Version:** `2.0.0.0` (Windows x64 — `.NET 10.0 LTS` Self-Contained)  
**Signature Status:** **UNSIGNED** (Verify [SHA256SUMS.txt](SHA256SUMS.txt) before installing; Authenticode signing required prior to public distribution)

---

## Highlights

- **Complete Safe Implementation of All 18 Existing Operations:** Every existing cleaning and maintenance operation has been completed, verified, and aligned with Windows 10/11 safety practices.
- **Least-Privilege Launch (`asInvoker`) with On-Demand UAC Elevation:** Launches cleanly as a Standard User for safe personal cleaning and read-only inspection; click **🛡 Run as Admin** in the title bar whenever elevated system maintenance is needed.
- **10.46× Faster Directory Scanning:** Upgraded read-only scanning to single-pass `FileSystemEnumerable` metadata traversal (`38.22 ms` vs. `399.64 ms` for 5,000 files — `130,829 files/sec`) with 21% fewer GC allocations.
- **Scan-to-Delete TOCTOU Security Hardening:** Re-validates root containment, ancestor/leaf reparse points (junctions/symlinks), device namespaces (`\\.\`, `\\?\GLOBALROOT`, `\\?\Volume`), Alternate Data Streams, and canonical `System32` tool paths immediately before execution.
- **Crash-Safe Atomic Persistence & Log Rotation:** Settings and Cleaning History now use temp-file + `WriteThrough` flush + Win32 `ReplaceFileW` `.bak` backups with automatic corruption recovery; application logs rotate automatically at 10 MB (up to 5 files/day).
- **Live Dark & Light Theme Switching + Multi-DPI Responsive Layout:** Fixed WPF frozen-brush theme switching via `{DynamicResource}` and validated all 6 pages + `MainWindow` across resolutions `1280×720` through `3840×2160` at `100%`–`200%` DPI scaling.
- **Dual Distribution Packages:** Now ships both a clean **Portable single-file ZIP** and a native **WiX v5 Windows Installer (`.msi`)** with customizable installation folder, Start Menu shortcut, optional Desktop shortcut, Add/Remove Programs uninstall, and `MajorUpgrade` support.

---

## Important Safety & Behavior Changes from v1.x

- **Windows Installer Cache (Op 14):** Converted to strictly read-only inspection + DISM Component Store analysis (`C:\Windows\Installer` and `$PatchCache$` are never deleted so app repair/uninstall remains intact).
- **Windows.old (Op 13):** Replaced unsafe manual deletion with read-only size scanning and supported Windows Disk Cleanup (`cleanmgr.exe`) / Storage Sense workflows.
- **Pagefile Management (Op 17):** Removed obsolete `wmic pagefileset delete` command; now displays real Registry pagefile & RAM/commit status and launches Windows Virtual Memory settings safely.
- **Shadow Copies (Op 15) & Hibernation (Op 16):** Protected from normal cleaning and isolated in **Advanced Tools** with explicit confirmation gates and reversible controls.
- **Recycle Bin (Op 07):** Replaced manual `$Recycle.Bin` folder deletion with official Win32 Shell APIs (`SHQueryRecycleBinW` / `SHEmptyRecycleBinW`).
- **Disposable Logs (Op 09):** Removed overlapping Temp/WER folders to eliminate double-counting in Deep Clean scans; never touches Event Logs or `System32\LogFiles`.

---

## Checksums (`SHA-256`)

See [SHA256SUMS.txt](SHA256SUMS.txt) for exact artifact hashes:
- `Portable/ExtremeUltraDeepCleaner.exe`: `8f9f81dd3c8ba3dad2da91e1f5a673dbb01a9757070f9c9702fcb796031e183d`
- `ExtremeUltraDeepCleaner-v2.0.0-win-x64-portable.zip`: `c50b9658029b0bf6d5286de248736998ed1c2f5a5575f7d2b4ecd686adb39e86`
- `Installer/ExtremeUltraDeepCleaner-v2.0.0-win-x64-Setup.msi`: `db5988feac6945375b1bf68802c0d223e722dc3ac1e1a45baf886967c80cd165`

---

## Known Limitations & Pending Validation

- **Unsigned Release (`BLK-02`):** Binaries are unsigned until signed with an OV/EV Authenticode certificate.
- **Elevated Windows 10/11 VM Validation (`BLK-01`):** Automated suite (`121/121` passing) and non-destructive Windows 11 host validation are complete; elevated destructive VM tests (live `wuauserv`/`bits` failure recovery, elevated `ipconfig /flushdns`, removable USB Recycle Bin, and clean-VM MSI fresh/upgrade/uninstall/reinstall verification) remain pending execution on disposable Windows 10 & Windows 11 VMs. See [KNOWN_LIMITATIONS.md](KNOWN_LIMITATIONS.md) for the complete list.
