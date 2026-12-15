# SECURITY VERIFICATION REPORT — EXTREME ULTRA DEEP CLEANER PRO v2.0.0

**Stage:** 15 — Performance, Security and Reliability  
**Audit Scope:** Full scan-to-delete security boundary, path normalization, reparse point / junction / symlink protection, process execution, privilege model, and protected Windows subsystem boundaries.

---

## 1. Scan-to-Delete Security Boundary (TOCTOU Hardening)

Because a directory scanned at time `T0` could be altered by another process before deletion at time `T1`, every file and directory deletion re-validates all security invariants immediately prior to calling Win32 deletion APIs:

| Security Control | Implementation Location | Verification Evidence |
|---|---|---|
| **Path Normalization & Invalid Character Rejection** | `SafePathValidator.TryNormalizePath` | Rejects null/empty/whitespace, invalid path chars, wildcards (`*`, `?`), illegal characters (`<`, `>`, `\|`, `"`), and malformed roots. Verified by `CoreSafePathValidatorTests`. |
| **Windows Device Namespace & ADS Blocking** | `SafePathValidator.TryNormalizePath` | Explicitly rejects `\\.\*` (e.g., `\\.\PhysicalDrive0`), `\\?\GLOBALROOT\*`, `\\?\Volume{...}\*`, and NTFS Alternate Data Streams (`file.txt:stream`). Verified by `SafePathValidator_BlocksWindowsDeviceNamespacesAndAlternateDataStreams`. |
| **Root Containment Enforcement** | `SafePathValidator.IsContainedWithinRoot` + `FileSystemHelper.SafeDeleteFileWithResult` | Verifies every deleted child path strictly resides inside `expectedRootDirectory`, blocking `..` traversal or root-escape attacks. Verified by `Security_RootContainmentEscape_BlocksDeletionOutsideExpectedRoot`. |
| **Ancestor & Leaf Reparse-Point / Junction Detection (TOCTOU)** | `SafePathValidator.HasReparsePointInPath` + `IsReparsePointOrUnreadable` (fail-closed) | Immediately before entering each directory, deleting each file, and removing each empty subdirectory, walks every ancestor up to the clean root (or immediate parent on direct single-file deletes) and fails **closed** if ANY component is a reparse point (junction/symlink/mount point) or has unreadable attributes. Verified with real NTFS `mklink /J` junctions in `Security_ToctouAncestorJunctionSwap_IsBlockedBeforeDeletion` and `Security_DirectSingleFileDelete_BlocksFileInsideParentJunction`. |
| **Never Recursive Directory Deletion (`recursive: false`)** | `FileSystemHelper.SafeEmptyDirectoryWithResultAsync`, `SafeDeleteDirectoryWithResultAsync` | Subdirectories are removed bottom-up ONLY after re-checking `HasReparsePointInPath`, checking `Directory.EnumerateFileSystemEntries().Any() == false`, and calling `Directory.Delete(path, recursive: false)`. |
| **ReadOnly Attribute Restoration on Failed Delete** | `FileSystemHelper.SafeDeleteFileWithResult`, `SafeDeleteDirectoryWithResultAsync` | If `FileAttributes.ReadOnly` is cleared on a validated safe target and `File.Delete` subsequently fails (e.g., locked handle), the original `FileAttributes` are restored in the catch handler. Verified by `Security_FailedDeleteOnLockedReadOnlyFile_RestoresReadOnlyAttribute`. |

---

## 2. Protected Windows & User Paths

`SafePathValidator` permanently blocks deletion of:
- Drive roots (`C:\`, `D:\`, etc.)
- `C:\Windows`, `C:\Windows\System32`, `C:\Windows\SysWOW64`, `C:\Windows\WinSxS`, `C:\Windows\Installer` (and `$PatchCache$`), `C:\Windows\Boot`, `C:\Windows\Fonts`, `C:\Windows\servicing`, `C:\Windows\System32\drivers`
- `C:\Program Files`, `C:\Program Files (x86)`, `C:\ProgramData`, `C:\Users`, `C:\Users\Default`, `C:\Users\All Users`, `C:\Recovery`, `C:\System Volume Information`
- Current user profile root and personal libraries (`Desktop`, `Documents`, `Pictures`, `Videos`, `Music`, `Downloads`)
- All user-configured `ExcludedFolders`, `ExcludedFiles`, and `ExcludedExtensions` (with thread-safe reference+count cache invalidation verified by `SafePathValidator_RefreshesExclusionCacheWhenListReplacedWithSameCount`).

---

## 3. Process Execution & Privilege Hardening

| Check | Status | Details |
|---|---|---|
| **Canonical System32 Tool Resolution** | **Verified** | `ProcessRunner.ResolveTrustedSystemExecutable` resolves all built-in Windows executables (`ipconfig`, `powercfg`, `vssadmin`, `cleanmgr`, `cmd`, `sfc`, `dism`, `SystemPropertiesProtection.exe`, `SystemPropertiesPerformance.exe`) to explicit `%SystemRoot%\System32\*.exe` paths, preventing `PATH` / current-directory binary hijacking. Verified by `Security_ProcessRunner_ResolvesBuiltInWindowsToolsToCanonicalSystem32`. |
| **No `UseShellExecute` on CLI Runners** | **Verified** | `ProcessRunner.RunAsync` enforces `UseShellExecute = false` with redirected stdout/stderr and explicit exit-code verification. Interactive UAC/Shell tools (`LaunchShellTool`) are restricted to explicit user-clicked Advanced Tools actions (`ms-settings:storagesense`, `SystemPropertiesPerformance.exe`, `SystemPropertiesProtection.exe`, elevated `sfc`/`dism` consoles). |
| **Least-Privilege Application Manifest** | **Verified** | `app.manifest` requests `<requestedExecutionLevel level="asInvoker" uiAccess="false" />`. The app launches as standard user without forcing unnecessary UAC prompts on startup; elevation is only required for admin-level system operations and clearly surfaced when absent. |
| **No Legacy Unsafe Commands** | **Verified** | Zero occurrences of `wmic pagefileset delete`, raw `$Recycle.Bin` filesystem deletion, manual `Windows.old` recursive deletion, or `C:\Windows\Installer` deletion exist anywhere in the codebase. |
| **Browser User Data Protection** | **Verified** | `BrowserDetectionService` targets strictly allowlisted cache subdirectories (`Cache`, `Code Cache`, `GPUCache`, `DawnCache`, `DawnWebGPUCache`, `GrShaderCache`, `ShaderCache`, `Service Worker\CacheStorage`, `cache2`, `jumpListIcons*`). Personal databases (`Login Data`, `Cookies`, `History`, `Bookmarks`, `Web Data`, `Extensions`, `logins.json`, `places.sqlite`, `cookies.sqlite`) are never touched. Verified by `Op11_BrowserCache_CleansAllSixBrowsersApprovedCachesOnly_PreservesPasswordsCookiesHistoryBookmarksExtensions`. |
| **Windows Security & Permissions Preservation** | **Verified** | The application never weakens NTFS ACLs, never takes ownership (`takeown`/`icacls`), and never disables Defender, UAC, or Windows security features. |

---

## 4. Distribution & Code-Signing Disclosure

- **External Blocker (`BLK-02`):** No Authenticode code-signing certificate or `signtool.exe` is installed on the build host.
- `BUILD_RELEASE.ps1` includes full optional Authenticode signing support (`-CertificatePath`, `-CertificatePassword`, `-TimestampServer`) and generates verified `SHA256SUMS.txt` manifests.
- Until signed with a trusted EV/OV code-signing certificate, distributed binaries are explicitly labeled **UNSIGNED** and Windows SmartScreen may display an unknown publisher warning on fresh systems.
