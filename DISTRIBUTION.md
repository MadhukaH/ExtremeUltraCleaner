# DISTRIBUTION GUIDE — EXTREME ULTRA DEEP CLEANER PRO v2.0.0

## Target Framework & LTS Evaluation

- **Target Framework:** `.NET 10.0` (`net10.0-windows`, WPF, `win-x64`)
- **LTS Status:** `.NET 10.0` is an official Microsoft **Long-Term Support (LTS)** release (supported through **November 2028**). No framework downgrade or migration is required.
- **Deployment Model:** Self-contained (`SelfContained=true`), ReadyToRun (`PublishReadyToRun=true`), single-file executable (`PublishSingleFile=true`, `IncludeNativeLibrariesForSelfExtract=true`). End users do **not** need any separate `.NET` runtime installed.

---

## Distribution Packages (`EXPORT/`)

| Package | Path | Size | Contents |
|---|---|---:|---|
| **Portable Executable** | `EXPORT\Portable\ExtremeUltraDeepCleaner.exe` | 149.54 MB | Single-file self-contained `win-x64` EXE (zero `.pdb` / `.manifest` / dev files) |
| **Portable ZIP Archive** | `EXPORT\ExtremeUltraDeepCleaner-v2.0.0-win-x64-portable.zip` | 61.17 MB | `ExtremeUltraDeepCleaner.exe` + `README.txt` |
| **Windows Installer (MSI)** | `EXPORT\Installer\ExtremeUltraDeepCleaner-v2.0.0-win-x64-Setup.msi` | 48.68 MB | WiX v5 64-bit per-machine installer (`WixUI_FeatureTree`: custom folder, Start Menu shortcut, optional Desktop shortcut, Add/Remove Programs uninstall, `MajorUpgrade`) |
| **SHA-256 Manifest** | `EXPORT\SHA256SUMS.txt` & `SHA256SUMS.txt` | — | Verified SHA-256 checksums for all distribution files |
| **Release Metadata** | `EXPORT\RELEASE_INFO.txt` | — | Exact version, publisher, target framework, signature status, file sizes |

### Package Metadata
- **Product Name:** `Extreme Ultra Deep Cleaner PRO`
- **Publisher / Manufacturer:** `ExtremeUltraDeepCleaner`
- **Version:** `2.0.0.0` (`2.0.0`)
- **Execution Level:** `asInvoker` (least-privilege launch; on-demand **Run as Admin** UAC handoff in title bar)
- **Installer Technology:** WiX Toolset v5 (`WixToolset.Sdk 5.0.2`, `WixToolset.UI.wixext 5.0.2`), compiled with **0 warnings, 0 errors** across all Microsoft MSI ICE validation checks.

---

## Reproducible Release Build (`BUILD_RELEASE.ps1`)

### Unsigned Build (Local / CI Verification)
```powershell
powershell -ExecutionPolicy Bypass -File .\BUILD_RELEASE.ps1
```

### Authenticode-Signed Release Build (Production Public Release)
```powershell
powershell -ExecutionPolicy Bypass -File .\BUILD_RELEASE.ps1 `
    -CertificatePath "C:\Path\To\CodeSigningCert.pfx" `
    -CertificatePassword "<password>" `
    -TimestampServer "http://timestamp.digicert.com"
```

`BUILD_RELEASE.ps1` automatically:
1. Builds the Release solution and executes the full automated xUnit test suite (aborts on any test failure).
2. Publishes a clean single-file self-contained `win-x64` EXE with symbols/dev artifacts stripped.
3. Authenticode-signs the EXE (if certificate supplied) **before** embedding it in the ZIP and MSI.
4. Builds and ICE-validates the WiX v5 `.msi` installer (and signs the `.msi` if certificate supplied).
5. Populates a clean `EXPORT/` folder and writes `SHA256SUMS.txt` and `RELEASE_INFO.txt`.

---

## Digital Signature Disclosure (`BLK-02`)

- **Current Release Status:** **UNSIGNED** (`Get-AuthenticodeSignature` status: `NotSigned`).
- No commercial code-signing certificate or `signtool.exe` is present on the build environment.
- Before public internet release, sign both `ExtremeUltraDeepCleaner.exe` and `ExtremeUltraDeepCleaner-v2.0.0-win-x64-Setup.msi` using an OV/EV Authenticode certificate via `BUILD_RELEASE.ps1` (see [SIGNING.md](SIGNING.md)) and regenerate `SHA256SUMS.txt`.

---

## Distribution Testing Status

| Test | Status | Evidence |
|---|---|---|
| Portable EXE launch & clean shutdown (Windows 11 host, Standard User) | **Verified** | Cold first-extract launch: `2,489 ms`; warm launch: `869 ms`; clean `CloseMainWindow` exit code `0` |
| MSI internal database, ICE validation & `msiexec /a` extraction hash match | **Verified** | WiX v5 ICE validation: `0W/0E`; `msiexec /a` exit code `0`; extracted EXE SHA-256 matches Portable EXE byte-for-byte |
| Fresh MSI installation + launch + upgrade + uninstall + reinstall on clean Windows 10/11 VMs | **Pending (`BLK-01`)** | Blocked by absence of hypervisor/disposable VM on host |
| Portable execution on clean Windows VM with zero `.NET` runtime installed | **Pending (`BLK-01`)** | Blocked by absence of disposable VM on host (self-contained packaging verified) |

---

## All 18 Operations Summary

1. **User Temp Cleaner** (`%TEMP%`)
2. **Windows Temp Cleaner** (`%WINDIR%\Temp`, Admin)
3. **Prefetch Cleaner** (`%WINDIR%\Prefetch\*.pf`, Admin, confirmation)
4. **Windows Update Cache** (`SoftwareDistribution\Download`, Admin, stops & restores `wuauserv`/`bits`)
5. **Delivery Optimization Cache** (Legacy + Win10/11 NetworkService cache, Admin)
6. **Windows Error Reports** (`ProgramData` + `LocalAppData` WER queues/archives)
7. **Recycle Bin Cleaner** (Official Windows Shell APIs `SHQueryRecycleBinW`/`SHEmptyRecycleBinW`)
8. **Thumbnail Cache Cleaner** (`thumbcache*` with accurate locked-file skipping)
9. **Disposable Log Files Cleaner** (Approved `.log` files older than 7 days only; never overlaps Temp/WER or touches Event Logs/`System32\LogFiles`)
10. **Internet / Windows Web Cache** (`INetCache` only; preserves `WebCache` DB, cookies, history)
11. **Browser Cache Cleaner** (Chrome, Edge, Firefox, Brave, Opera, Opera GX — strictly approved cache folders only; never touches passwords, cookies, history, bookmarks, or extensions)
12. **DNS Cache Flush** (`ipconfig /flushdns` via canonical `System32\ipconfig.exe`, Admin, verified exit code)
13. **Windows.old Maintenance** (Read-only scan + official Windows Disk Cleanup / Storage Sense workflow; never manually deletes `C:\Windows.old`)
14. **Windows Installer Cache Inspection** (Strictly read-only breakdown + DISM Component Store analysis; never deletes `C:\Windows\Installer` or `$PatchCache$`)
15. **Shadow Copies Management** (Protected by default; isolated in Advanced Tools with `vssadmin` inspection, System Protection UI, and confirmation-gated deletion)
16. **Hibernation Management** (Real Registry/`hiberfil.sys` detection; reversible user-initiated Enable/Disable in Advanced Tools with confirmation)
17. **Pagefile Management** (Read-only Registry & RAM/commit display + Windows Virtual Memory UI launcher; obsolete `wmic` completely removed)
18. **Windows Disk Cleanup Integration** (`cleanmgr.exe` Interactive / Configure Preset / Run Preset with completion wait, exit-code verification, and drive free-space delta)
