# GITHUB RELEASE STRATEGY — EXTREME ULTRA DEEP CLEANER PRO

## 1. Core Repository Policy

- **Git Branch (`main`):** Source code only (`< 1 MB` total tracked payload) — C#/WPF source, XAML styles, icons (`app.ico`, `app.png`), xUnit test suite, WiX v5 installer definitions (`Installer/`), release build script (`BUILD_RELEASE.ps1`), and Markdown documentation.
- **GitHub Releases:** All compiled binaries, archives, installers, and generated checksums are attached exclusively as **GitHub Release assets** — NEVER committed to Git branches.
- **Reproducibility:** Any developer or CI runner can regenerate every distribution artifact cleanly at any time by running `.\BUILD_RELEASE.ps1`.

---

## 2. Release Assets Inventory (Generated Locally in `EXPORT/`)

| Release Asset | Local Path | Approx. Size | Purpose |
|---|---|---:|---|
| **Portable Executable** | `EXPORT\Portable\ExtremeUltraDeepCleaner.exe` | `149.54 MB` | Direct single-file self-contained `win-x64` executable (`.NET 10 LTS`, zero runtime prerequisites) |
| **Portable Archive** | `EXPORT\ExtremeUltraDeepCleaner-v2.0.0-win-x64-portable.zip` | `61.17 MB` | Compressed portable distribution containing `ExtremeUltraDeepCleaner.exe` + `README.txt` |
| **Windows Installer (MSI)** | `EXPORT\Installer\ExtremeUltraDeepCleaner-v2.0.0-win-x64-Setup.msi` | `48.68 MB` | WiX v5 per-machine 64-bit MSI with custom folder, Start Menu shortcut, optional Desktop shortcut, Uninstall, and `MajorUpgrade` |
| **SHA-256 Checksums** | `EXPORT\SHA256SUMS.txt` | `~510 B` | Official SHA-256 hashes for verifying downloaded binaries |
| **Release Notes** | `RELEASE_NOTES.md` | `~4.3 KB` | Changelog summary, safety changes, signature notice, and known limitations |

> **Note on File Sizes in GitHub Releases:** Unlike Git commits (which enforce a strict 100 MB hard file limit), GitHub Releases supports individual release assets up to **2 GB** per file — easily accommodating the `149.54 MB` Portable EXE, `61.17 MB` ZIP, and `48.68 MB` MSI.

---

## 3. Step-by-Step Release Publishing Workflow (Human Authorized Only)

> **Do NOT publish publicly** until `BLK-01` (disposable Windows 10/11 VM verification) and `BLK-02` (Authenticode signing) in [FINAL_RELEASE_CHECKLIST.md](FINAL_RELEASE_CHECKLIST.md) are completed, unless explicitly marking the GitHub Release as a **Pre-release (Unsigned)**.

### Step A — Regenerate (and Optionally Sign) Clean Artifacts
```powershell
# Unsigned draft / pre-release build:
powershell -ExecutionPolicy Bypass -File .\BUILD_RELEASE.ps1 -Version "2.0.0"

# Signed production release build:
powershell -ExecutionPolicy Bypass -File .\BUILD_RELEASE.ps1 `
    -Version "2.0.0" `
    -CertificatePath "C:\Path\To\CodeSigningCert.pfx" `
    -CertificatePassword "<password>" `
    -TimestampServer "http://timestamp.digicert.com"
```

### Step B — Verify Checksums Locally
```powershell
Get-Content .\EXPORT\SHA256SUMS.txt
```

### Step C — Create a Draft GitHub Release (Using GitHub CLI `gh` or Web UI)

**Option 1: GitHub CLI (Draft Release — Safe Review Before Publishing):**
```powershell
gh release create v2.0.0 `
    --draft `
    --title "Extreme Ultra Deep Cleaner PRO v2.0.0" `
    --notes-file .\RELEASE_NOTES.md `
    .\EXPORT\Portable\ExtremeUltraDeepCleaner.exe `
    .\EXPORT\ExtremeUltraDeepCleaner-v2.0.0-win-x64-portable.zip `
    .\EXPORT\Installer\ExtremeUltraDeepCleaner-v2.0.0-win-x64-Setup.msi `
    .\EXPORT\SHA256SUMS.txt
```

**Option 2: GitHub Web UI:**
1. Open the repository on GitHub → **Releases** → **Draft a new release**.
2. Choose or create tag `v2.0.0` pointing to the cleaned `main` commit.
3. Paste the contents of [RELEASE_NOTES.md](RELEASE_NOTES.md) into the release body.
4. Drag and drop the 4 files from `EXPORT\` (`ExtremeUltraDeepCleaner.exe`, `ExtremeUltraDeepCleaner-v2.0.0-win-x64-portable.zip`, `ExtremeUltraDeepCleaner-v2.0.0-win-x64-Setup.msi`, `SHA256SUMS.txt`).
5. Save as Draft, verify downloads and SHA-256 hashes, then publish only when authorized.
