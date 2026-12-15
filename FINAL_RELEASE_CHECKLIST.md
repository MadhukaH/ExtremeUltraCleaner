# FINAL RELEASE CHECKLIST — EXTREME ULTRA DEEP CLEANER PRO v2.0.0

## Section A — Automated Engineering, Security, Performance & Packaging Gates (Completed)

- [x] **Clean non-incremental Release build** succeeds with `0` warnings and `0` errors (`9.31 s`).
- [x] **Automated xUnit Release test suite** passes `121 / 121` (`0` failed, `0` skipped, `2 s`).
- [x] **All 18 existing operations** independently audited, completed, and tested without placeholder methods or unsafe legacy commands.
- [x] **Least-privilege manifest (`asInvoker`)** configured with tested on-demand **Run as Admin** UAC handoff.
- [x] **Scan-to-delete security boundary** hardened against TOCTOU ancestor/parent junctions, root escape, Windows device paths, Alternate Data Streams, and `PATH` executable hijacking.
- [x] **Crash-safe atomic persistence** (`.tmp` + `WriteThrough` + `ReplaceFileW` `.bak` + automatic `.corrupted` recovery) verified for `SettingsService` and `CleaningHistoryService`.
- [x] **Bounded log rotation (10 MB / 5 files)**, bounded UI logs (`1,000`), and bounded error lists (`200`) verified.
- [x] **Live Dark & Light themes** verified via `{DynamicResource}` across `MainWindow` and all 6 Views.
- [x] **Multi-resolution & Multi-DPI layout** verified across `1280×720`, `1366×768`, `1920×1080`, `2560×1440`, `3840×2160` at `100%`, `125%`, `150%`, `175%`, `200%` DPI.
- [x] **Full E2E user workflow** verified (`Launch → Scan → Review → Select → Confirm → Clean → Results → History → Export → Dashboard`).
- [x] **Performance benchmarks** measured before and after (`10.46×` scan speedup; `869 ms` warm Portable EXE startup).
- [x] **Target framework LTS check:** `.NET 10.0` confirmed LTS through Nov 2028; unused dependencies removed.
- [x] **Portable single-file `win-x64` EXE & ZIP** built cleanly with embedded `app.ico`, version `2.0.0.0`, zero stray dev files, and verified live launch + clean exit (`ExitCode 0`) on Windows 11.
- [x] **WiX v5 Windows Installer (`.msi`)** compiled with `0` warnings / `0` errors across Microsoft ICE checks and verified via non-destructive `msiexec /a` byte-for-byte SHA-256 parity.
- [x] **Release scripts & documentation complete:** `BUILD_RELEASE.ps1`, `INSTALLATION_GUIDE.md`, `DISTRIBUTION.md`, `RELEASE_NOTES.md`, `CHANGELOG.md`, `SHA256SUMS.txt`, and clean `EXPORT/` directory.
- [x] **No fabricated publisher info or test results:** Unsigned status explicitly disclosed everywhere.

---

## Section B — Pending External Human Sign-Off Gates Before Public Release

- [ ] **`BLK-01` — Disposable Windows 10 (`1809+` / `22H2`) x64 VM Validation:**
  - [ ] Fresh MSI install (custom directory + optional Desktop shortcut toggle) → launch → uninstall → reinstall.
  - [ ] MSI upgrade test from a lower simulated version (`1.9.0.0` → `2.0.0.0`) confirming `MajorUpgrade` preserves `%APPDATA%` settings/history.
  - [ ] Portable EXE execution on a clean Windows 10 VM with **no** `.NET` runtime installed.
  - [ ] Standard User launch → click **Run as Admin** → test both UAC Cancel (stays open) and UAC Approve (smooth single-instance handoff).
  - [ ] Elevated execution of Ops 01–18, including live `wuauserv`/`bits`/`dosvc` stop & recovery under cancellation/failure, elevated `ipconfig /flushdns`, removable USB drive Recycle Bin empty, running browsers preservation check, `Windows.old` Disk Cleanup workflow, and post-reboot verification.
- [ ] **`BLK-01` — Disposable Windows 11 (`23H2`/`24H2`) x64 VM Validation:**
  - [ ] Repeat the same clean-VM MSI lifecycle, Portable no-runtime check, UAC approve/cancel, elevated Ops 01–18 + service recovery, and post-reboot verification on Windows 11.
- [ ] **`BLK-02` — Production Authenticode Code Signing:**
  - [ ] Acquire commercial OV or EV code-signing certificate (`signtool.exe` / `.pfx`).
  - [ ] Run `.\BUILD_RELEASE.ps1 -CertificatePath <cert.pfx> -CertificatePassword <pwd> -TimestampServer http://timestamp.digicert.com`.
  - [ ] Confirm `Get-AuthenticodeSignature` reports `Status = Valid` on both `EXPORT\Portable\ExtremeUltraDeepCleaner.exe` and `EXPORT\Installer\ExtremeUltraDeepCleaner-v2.0.0-win-x64-Setup.msi`.
  - [ ] Publish final signed `EXPORT\` artifacts alongside the regenerated `SHA256SUMS.txt`.
