# INSTALLATION GUIDE — EXTREME ULTRA DEEP CLEANER PRO v2.0.0

## System Requirements

| Requirement | Specification |
|---|---|
| **Operating System** | Windows 10 (Version 1809 or newer) or Windows 11 — **64-bit (`x64`) only** |
| **Runtime** | None required (self-contained `.NET 10.0 LTS` runtime embedded) |
| **Disk Space** | ~160 MB free for Portable EXE or installed application |
| **Privileges** | Launches as **Standard User** (`asInvoker`). Administrator privileges are optional and requested only on demand via **Run as Admin** for system-wide maintenance operations (and required for per-machine MSI installation into `Program Files`). |

---

## Signature & Checksum Verification (Recommended Before Installing)

> **Unsigned Release Notice:** This v2.0.0 build is distributed **UNSIGNED** because no commercial Authenticode certificate was supplied at build time. Windows SmartScreen may display an *"Unknown publisher"* prompt. Always verify the SHA-256 hash against [SHA256SUMS.txt](SHA256SUMS.txt) before running.

```powershell
Get-FileHash .\ExtremeUltraDeepCleaner-v2.0.0-win-x64-Setup.msi -Algorithm SHA256
Get-FileHash .\ExtremeUltraDeepCleaner-v2.0.0-win-x64-portable.zip -Algorithm SHA256
```

Compare the output hash against `SHA256SUMS.txt`.

---

## Option 1: Windows Installer (`.msi`) — Recommended for Standard Installation

File: `EXPORT\Installer\ExtremeUltraDeepCleaner-v2.0.0-win-x64-Setup.msi`

### Interactive Installation
1. Double-click `ExtremeUltraDeepCleaner-v2.0.0-win-x64-Setup.msi`.
2. Review the software notice and safety disclosure.
3. On the **Custom Setup** screen:
   - Keep or customize the installation directory (default: `C:\Program Files\Extreme Ultra Deep Cleaner PRO`).
   - Optionally enable or disable **Desktop Shortcut** (enabled by default).
4. Click **Install** and approve the Windows UAC prompt (required for per-machine `Program Files` installation).
5. Launch **Extreme Ultra Deep Cleaner PRO** from the **Start Menu** (or Desktop shortcut).

### Silent / Unattended Installation (IT / Deployment)
```powershell
# Full install (with Desktop Shortcut)
msiexec /i ExtremeUltraDeepCleaner-v2.0.0-win-x64-Setup.msi /qn

# Install WITHOUT Desktop Shortcut
msiexec /i ExtremeUltraDeepCleaner-v2.0.0-win-x64-Setup.msi ADDLOCAL=MainApplication /qn

# Custom installation folder
msiexec /i ExtremeUltraDeepCleaner-v2.0.0-win-x64-Setup.msi INSTALLFOLDER="D:\Tools\ExtremeUltraDeepCleaner" /qn
```

### Upgrading
- Future versions (`> 2.0.0.0`) built with the same `UpgradeCode` automatically perform a Windows Installer `MajorUpgrade` cleanly replacing the prior installation while preserving user settings and history in `%APPDATA%\ExtremeUltraDeepCleaner`.
- Attempting to install an older version over a newer version is blocked safely by Windows Installer downgrade protection.

### Uninstalling
- Open **Windows Settings → Apps → Installed apps** (or **Control Panel → Programs and Features**), select **Extreme Ultra Deep Cleaner PRO**, and click **Uninstall**.
- Or run via command line:
  ```powershell
  msiexec /x ExtremeUltraDeepCleaner-v2.0.0-win-x64-Setup.msi /qn
  ```
- Uninstallation removes the program binaries, Start Menu folder, and Desktop shortcut cleanly. User configuration/history in `%APPDATA%\ExtremeUltraDeepCleaner` is preserved unless manually deleted.

---

## Option 2: Portable Version (No Installation Required)

File: `EXPORT\ExtremeUltraDeepCleaner-v2.0.0-win-x64-portable.zip` (contains `ExtremeUltraDeepCleaner.exe` and `README.txt`)

1. Extract `ExtremeUltraDeepCleaner-v2.0.0-win-x64-portable.zip` to any folder (e.g., `D:\Tools\ExtremeUltraDeepCleaner\` or a USB drive).
2. Double-click `ExtremeUltraDeepCleaner.exe`.
   - No `.NET` runtime installation is required.
   - No registry entries or `Program Files` changes are made.
3. To remove the Portable version, simply delete the extracted folder (and optionally `%APPDATA%\ExtremeUltraDeepCleaner`).

---

## Standard User vs. Administrator Elevation

- By default, the application opens as a **Standard User** so you can safely scan your PC, clean User Temp, Browser Caches (all 6 browsers), Recycle Bin, Thumbnail Cache, Internet Cache, review History, adjust Settings, and inspect system configuration without triggering unnecessary UAC prompts.
- To clean system-wide targets (`Windows\Temp`, `Prefetch`, `Windows Update Cache`, `Delivery Optimization`, `DNS Cache Flush`, `Disposable System Logs`, or elevated Shadow Copy / Hibernation commands), click **🛡 Run as Admin** in the application title bar and approve the Windows UAC prompt.
