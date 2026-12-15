# KNOWN LIMITATIONS & EXTERNAL BLOCKERS — EXTREME ULTRA DEEP CLEANER PRO v2.0.0

## 1. External Environment Blockers (Pending Human Execution Before Public Launch)

| Blocker ID | Item | Status | Explanation & Required Resolution |
|---|---|---|---|
| **BLK-01** | **Elevated Disposable Windows 10 & Windows 11 VM Validation** | `Blocked by environment` / `Pending` | The build host has no hypervisor (`Hyper-V`, `VirtualBox`, `VMware`, `QEMU`, `Windows Sandbox` are all absent) and executes in a standard non-elevated shell. Per strict safety rules, destructive elevated system tests (real `%WINDIR%\Temp`, `Prefetch`, live `wuauserv`/`bits`/`dosvc` failure/recovery, destructive `SHEmptyRecycleBinW` + removable USB drive, live running-browser cleans, `Windows.old`, elevated `vssadmin`/`powercfg`, MSI install/upgrade/uninstall/reinstall, and clean-VM Portable launch without `.NET`) were not run on the live host and must be executed on disposable Windows 10/11 VMs prior to public release. |
| **BLK-02** | **Authenticode Code Signing** | `Blocked by environment` / `Pending` | No commercial code-signing certificate or `signtool.exe` exists on the build host. Distributed binaries (`ExtremeUltraDeepCleaner.exe` and `ExtremeUltraDeepCleaner-v2.0.0-win-x64-Setup.msi`) are currently **UNSIGNED** and will trigger Windows SmartScreen warnings until signed with an OV/EV certificate via `BUILD_RELEASE.ps1`. |

---

## 2. Intentional Safety Design Boundaries (Not Bugs)

1. **Windows Installer Cache (Op 14 — Read-Only by Design):** `C:\Windows\Installer` and `$PatchCache$` are inspected read-only and never deleted so installed Windows applications retain full repair, update, and uninstall integrity. Safe WinSxS analysis (`DISM /AnalyzeComponentStore`) is provided instead.
2. **Windows.old (Op 13 — Delegated to Windows):** Manual recursive deletion of `C:\Windows.old` is intentionally prohibited due to TrustedInstaller ACLs and hardlinks; cleanup delegates to official Windows Disk Cleanup (`cleanmgr.exe`) or Storage Sense.
3. **Pagefile Management (Op 17 — Virtual Memory Preserved):** Obsolete `wmic pagefileset delete` is permanently removed; the tool inspects and displays current pagefile and commit memory status and launches Windows Virtual Memory settings safely.
4. **Shadow Copies (Op 15) & Hibernation (Op 16):** Protected during normal cleaning and isolated inside **Advanced Tools** behind explicit confirmation dialogs (and the Settings Advanced Tools unlock toggle for Shadow Copy cleanup).
5. **Running Browsers & Locked System Files:** Files exclusively locked by running browsers, Windows Explorer (`thumbcache_*.db`), or system services are never force-unlocked or handle-terminated; they are skipped safely and reported accurately in the skipped count and bounded diagnostics log.
6. **Self-Contained Portable Binary Size:** Because `.NET 10.0` WPF and native desktop libraries are bundled with ReadyToRun AOT compilation for zero-prerequisite execution, the uncompressed single-file EXE is `149.54 MB` (`61.17 MB` zipped; `48.68 MB` MSI). First launch on a fresh user profile extracts native libraries once (`~2.5 s` cold; `~0.87 s` warm thereafter).
7. **Architecture Support:** Targets 64-bit Windows (`win-x64`, Windows 10 1809+ and Windows 11) only; 32-bit (`x86`) and `ARM64` native builds are not packaged in v2.0.0.
8. **Publisher Metadata:** Manufacturer/Company is set to `ExtremeUltraDeepCleaner` matching the existing project file; no external website, support email, or legal entity metadata was invented.
