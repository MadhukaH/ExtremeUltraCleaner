# REPOSITORY OPTIMIZATION PLAN — EXTREME ULTRA CLEANER

**Date:** 2026-12-15  
**Repository:** `d:\GitHub_Project\ExtremeUltraCleaner` (`main`, 3 commits ahead of `origin/main`)  
**Status:** Step 02 Plan — Completed prior to modifying `.gitignore` or Git tracking.

---

## 1. Pre-Optimization Audit Baseline

| Measurement | Size | Details |
|---|---:|---|
| **Working Directory (excluding `.git/`)** | `1,378.43 MB` | `1,445,393,805 bytes` across `2,304` files |
| **Git Repository (`.git/`)** | `368.89 MB` | `386,813,109 bytes` (`218` loose objects + `1` packfile) |
| **Total On Disk** | `1,747.33 MB` | `1,832,206,914 bytes` |
| **Currently Tracked Index (`git ls-files`)** | `409.70 MB` | `111` tracked files (`429,602,419 bytes`) |
| **Legitimate Source / Tests / Installer Sources / Docs / Icons** | **`0.85 MB`** | `102` files (`888,522 bytes`) — **0.21% of tracked size!** |
| **Tracked Generated Release/Publish Artifacts** | **`408.85 MB`** | `9` files (`428,713,897 bytes`) — **99.79% of tracked size!** |
| **Sensitive Files Found in Working Tree / Index** | `0` | No `.pfx`, `.p12`, `.snk`, `.key`, `.pem`, `.env`, or VM images found |

### GitHub File Size Limit Violations Found in Git History

| Size | Path | GitHub Limit | Commit(s) | Scope |
|---:|---|---|---|---|
| **`149.54 MB`** | `EXPORT/Portable/ExtremeUltraDeepCleaner.exe` | **EXCEEDS 100 MB HARD LIMIT (Push Blocked)** | `f74ff4a` | Unpushed local commit (`origin/main..HEAD`) |
| **`149.36 MB`** | `ExtremeUltraDeepCleaner/publish/ExtremeUltraDeepCleaner.exe` | **EXCEEDS 100 MB HARD LIMIT (Push Blocked)** | `ad480b4` | Unpushed local commit (`origin/main..HEAD`) |
| `68.45 MB` | `EXPORT/ExtremeUltraDeepCleaner.exe` | Exceeds 50 MB warning | `367dfac` | Already pushed on `origin/main` (`v1.0.0`) |
| `63.10 MB` | `EXPORT/ExtremeUltraDeepCleaner-v1.0.0.zip` | Exceeds 50 MB warning | `367dfac` | Already pushed on `origin/main` (`v1.0.0`) |
| `61.17 MB` | `EXPORT/ExtremeUltraDeepCleaner-v2.0.0-win-x64-portable.zip` | Exceeds 50 MB warning | `f74ff4a` | Unpushed local commit (`origin/main..HEAD`) |
| `48.68 MB` | `EXPORT/Installer/ExtremeUltraDeepCleaner-v2.0.0-win-x64-Setup.msi` | Near 50 MB warning | `f74ff4a` | Unpushed local commit (`origin/main..HEAD`) |

---

## 2. File & Directory Optimization Plan Matrix

| File or Directory Path | Current Size | Purpose | Required Source Code? | Can Be Regenerated? | Recommended Action | Reason for Ignoring or Retaining |
|---|---:|---|---|---|---|---|
| `EXPORT/` (including `Portable/ExtremeUltraDeepCleaner.exe`, `ExtremeUltraDeepCleaner-v2.0.0-win-x64-portable.zip`, `Installer/ExtremeUltraDeepCleaner-v2.0.0-win-x64-Setup.msi`, `Portable/README.txt`, `RELEASE_INFO.txt`, `SHA256SUMS.txt`) | `259.38 MB` (`6` tracked files) | Compiled v2.0.0 Portable EXE, ZIP, MSI installer, and release manifests | **No** | **Yes** (`.\BUILD_RELEASE.ps1`) | **Ignore in `.gitignore` + `git rm -r --cached EXPORT` (KEEP local files intact)** | Contains 149.54 MB EXE (>100 MB GitHub limit), 61.17 MB ZIP, and 48.68 MB MSI; belongs in GitHub Releases, not Git commits. |
| `ExtremeUltraDeepCleaner/publish/` (`ExtremeUltraDeepCleaner.exe`, `app.manifest`, `ExtremeUltraDeepCleaner.pdb`) | `149.43 MB` (`2` tracked + `1` ignored file) | Legacy/local single-file publish output folder | **No** | **Yes** (`dotnet publish` / `BUILD_RELEASE.ps1`) | **Ignore `publish/` in `.gitignore` + `git rm -r --cached ExtremeUltraDeepCleaner/publish` (KEEP local files intact)** | Contains stale 149.36 MB EXE (>100 MB GitHub limit) and copied `app.manifest` / `.pdb`. |
| `SHA256SUMS.txt` (root) | `510 B` (`1` tracked file) | Generated release artifact SHA-256 checksums | **No** | **Yes** (`.\BUILD_RELEASE.ps1`) | **Ignore in `.gitignore` + `git rm --cached SHA256SUMS.txt` (KEEP local file intact)** | Generated release checksum file; attaches directly to GitHub Releases alongside compiled binaries. |
| `ExtremeUltraDeepCleaner/bin/` | `660.12 MB` (untracked) | Compiled Debug/Release `.NET 8`/`.NET 10` DLLs, EXEs, and `publish_release/` | **No** | **Yes** (`dotnet build` / `dotnet publish`) | **Keep ignored in `.gitignore`** | Generated compiler & publish outputs; never committed to Git. |
| `ExtremeUltraDeepCleaner/obj/` | `146.64 MB` (untracked) | MSBuild intermediate artifacts, XAML BAML, ReadyToRun (`R2R`) images | **No** | **Yes** (`dotnet build`) | **Keep ignored in `.gitignore`** | Generated intermediate build cache. |
| `Installer/bin/` & `Installer/obj/` | `146.83 MB` (untracked) | Compiled `.msi` outputs (`49.15 MB`) and `#cab1.cab` / WiX intermediates (`97.68 MB`) | **No** | **Yes** (`dotnet build Installer/...wixproj`) | **Keep ignored in `.gitignore`** | Generated WiX v5 outputs; MSI belongs in GitHub Releases. |
| `ExtremeUltraDeepCleaner.Tests/bin/` & `obj/` | `13.18 MB` (untracked) | Test assemblies, xUnit runtime DLLs, intermediate build files | **No** | **Yes** (`dotnet test`) | **Keep ignored in `.gitignore`** | Generated test build outputs. |
| `IconConverter/bin/` & `obj/` | `0.35 MB` (untracked) | Utility build outputs | **No** | **Yes** (`dotnet build`) | **Keep ignored in `.gitignore`** | Generated utility build outputs. |
| `.vs/` | `1.67 MB` (untracked) | Visual Studio IDE caches, SQLite index, Copilot workspace index | **No** | **Yes** (recreated by Visual Studio) | **Keep ignored in `.gitignore`** | Machine-specific IDE state; never committed. |
| Generated binaries/archives/installers (`*.exe`, `*.dll`, `*.pdb`, `*.msi`, `*.cab`, `*.zip`, `*.7z`, `*.nupkg`, `*.snupkg`) | Variable | Compiled outputs, NuGet packages, release archives | **No** | **Yes** | **Ignore in `.gitignore`** | Prevents accidental commits of compiled binaries or archives anywhere in repo. |
| Test results, coverage, benchmarks, logs, temp files, local app data (`TestResults/`, `coverage/`, `BenchmarkDotNet.Artifacts/`, `*.trx`, `*.coverage`, `*.log`, `*.tmp`, `*.bak`, `*.corrupted`, `AppData/`) | `0 B` currently | Test runs, benchmark outputs, runtime logs, local app settings/history | **No** | **Yes** | **Ignore in `.gitignore`** | Prevents runtime/test artifacts from polluting Git history. |
| Security & secret patterns (`*.pfx`, `*.p12`, `*.snk`, `*.key`, `*.pem`, `*.cer`, `*.crt`, `.env`, `.env.*`, `*.secrets`, VM images `*.vhd*`, `*.vmdk`, `*.vdi`, `*.iso`, `*.ova`) | `0 B` currently | Signing certificates, private keys, environment secrets, disposable VMs | **No** | **No** (user-managed outside Git) | **Ignore in `.gitignore`** | Prevents accidental credential/certificate or multi-GB VM image leaks. |
| `ExtremeUltraDeepCleaner/` source (`*.cs`, `*.xaml`, `*.csproj`, `app.manifest`, `app.ico`, `app.png`, `Resources/Styles/DarkTheme.xaml`) | `0.42 MB` (`60` files) | Core WPF application source code, manifest, styles, icons | **Yes** | **No** | **Retain & track in Git** | Required application source code and embedded UI/icon assets (`app.ico` = 41 KB, `app.png` = 65 KB). |
| `ExtremeUltraDeepCleaner.Tests/` source (`*.cs`, `*.csproj`) | `0.13 MB` (`10` files) | Automated xUnit test suite (121 tests) | **Yes** | **No** | **Retain & track in Git** | Required automated verification suite. |
| `Installer/` source (`ExtremeUltraDeepCleaner.Installer.wixproj`, `Package.wxs`, `License.rtf`) | `6.8 KB` (`3` files) | WiX v5 MSI installer definition & license text | **Yes** | **No** | **Retain & track in Git** | Required to reproducibly compile the `.msi` installer via `BUILD_RELEASE.ps1`. |
| `IconConverter/` source (`IconConverter.csproj`, `Program.cs`) | `643 B` (`2` files) | Helper utility that generates `app.ico` from `app.png` | **Yes** | **No** | **Retain & track in Git** | Small existing utility source preserved intact. |
| `BUILD_RELEASE.ps1` | `12.3 KB` (`1` file) | Automated build, test, publish, MSI compile, sign, and hash script | **Yes** | **No** | **Retain & track in Git** | Required for reproducible GitHub Release generation. |
| Root documentation & audit reports (`README.md`, `CHANGELOG.md`, `RELEASE_NOTES.md`, `DISTRIBUTION.md`, `INSTALLATION_GUIDE.md`, `SIGNING.md`, Stage 01–17 reports) | `0.28 MB` (`25` files) | Project docs, user guides, release notes, audit/verification reports | **Yes** | **No** | **Retain & track in Git** | Documentation, release notes, and audit trail. |
| `.gitignore` & future `.github/workflows/` / `packages.lock.json` | `1–4 KB` | Git ignore rules, CI/CD workflows, dependency lock files | **Yes** | **No** | **Retain & track in Git** | Explicitly preserved via `.gitignore` rules. |

---

## 3. Safety & Preservation Guarantees

1. **Zero Local Deletion:** `EXPORT/` (`ExtremeUltraDeepCleaner.exe`, `ExtremeUltraDeepCleaner-v2.0.0-win-x64-portable.zip`, `ExtremeUltraDeepCleaner-v2.0.0-win-x64-Setup.msi`, `SHA256SUMS.txt`), `ExtremeUltraDeepCleaner/publish/`, and root `SHA256SUMS.txt` will ONLY be untracked from Git (`git rm --cached`) — **100% of local files remain untouched on disk**.
2. **Zero History Rewriting or Force-Push:** Existing commits (`367dfac`, `ad480b4`, `f74ff4a`) will NOT be rewritten automatically; a safe, step-by-step Git history cleanup plan will be provided separately for user approval.
3. **Zero Application Code Changes:** No C#, XAML, manifest, or UI functionality will be modified during repository optimization.
