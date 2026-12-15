# SAFE GIT HISTORY CLEANUP PLAN — EXTREME ULTRA CLEANER

> **IMPORTANT:** No Git history has been rewritten and no `git push --force` has been executed. Review this plan and execute **only after creating a full local backup** and explicitly deciding between Option A and Option B.

---

## 1. Why History Cleanup Matters (Verified Audit Findings)

Although all generated binaries have been removed from the active Git tracking index (`git rm --cached`), **6 large binary blobs** remain inside `.git/objects` (`368.89 MB` total `.git/` size):

| Blob Size | Historical Path | Commit | Push Status | GitHub Limit Impact |
|---:|---|---|---|---|
| **`149.54 MB`** | `EXPORT/Portable/ExtremeUltraDeepCleaner.exe` | `f74ff4a` | **Unpushed local commit** (`origin/main..HEAD`) | **EXCEEDS 100 MB HARD LIMIT — GitHub WILL REJECT `git push`** |
| **`149.36 MB`** | `ExtremeUltraDeepCleaner/publish/ExtremeUltraDeepCleaner.exe` | `ad480b4` | **Unpushed local commit** (`origin/main..HEAD`) | **EXCEEDS 100 MB HARD LIMIT — GitHub WILL REJECT `git push`** |
| `61.17 MB` | `EXPORT/ExtremeUltraDeepCleaner-v2.0.0-win-x64-portable.zip` | `f74ff4a` | **Unpushed local commit** (`origin/main..HEAD`) | Exceeds 50 MB GitHub warning |
| `48.68 MB` | `EXPORT/Installer/ExtremeUltraDeepCleaner-v2.0.0-win-x64-Setup.msi` | `f74ff4a` | **Unpushed local commit** (`origin/main..HEAD`) | Near 50 MB warning |
| `68.45 MB` | `EXPORT/ExtremeUltraDeepCleaner.exe` | `367dfac` | **Already pushed** (`origin/main`, `v1.0.0`) | Exceeds 50 MB GitHub warning |
| `63.10 MB` | `EXPORT/ExtremeUltraDeepCleaner-v1.0.0.zip` | `367dfac` | **Already pushed** (`origin/main`, `v1.0.0`) | Exceeds 50 MB GitHub warning |

---

## 2. Mandatory Pre-Cleanup Backup (Do This First)

Before running either option below, create a safe read-only backup of BOTH the repository and your local `EXPORT/` folder outside the workspace:

```powershell
# 1. Full Git mirror backup
git clone --mirror "D:\GitHub_Project\ExtremeUltraCleaner" "D:\Backups\ExtremeUltraCleaner-git-backup.git"

# 2. Local release artifacts backup
Copy-Item -Path "D:\GitHub_Project\ExtremeUltraCleaner\EXPORT" -Destination "D:\Backups\ExtremeUltraCleaner-EXPORT-v2.0.0" -Recurse -Force
```

---

## 3. Option A — Clean ONLY Unpushed Local Commits (`origin/main..HEAD`) — **NO Force-Push Required (Recommended First)**

Because the two `> 100 MB` blobs (`149.54 MB` and `149.36 MB`) exist **only in the 3 unpushed local commits** (`ad480b4`, `129d373`, `f74ff4a`) ahead of `origin/main` (`7aae1d7`), you can cleanly rebuild the v2.0.0 commit directly on top of `origin/main` without ever touching pushed history or running `git push --force`:

```powershell
# Step 1: Commit your current untracking + .gitignore + docs changes locally first (optional safety snapshot)
git branch backup/local-v2-pre-clean

# Step 2: Reset branch pointer softly to origin/main (keeps EVERY file in your working tree & staging intact!)
git reset --soft origin/main

# Step 3: Ensure generated folders/files are NOT staged (double-check)
git status --short

# Step 4: Stage all legitimate source, tests, installer sources, scripts, .gitignore, and docs
git add .gitignore BUILD_RELEASE.ps1 README.md CHANGELOG.md RELEASE_NOTES.md DISTRIBUTION.md INSTALLATION_GUIDE.md SIGNING.md *.md ExtremeUltraDeepCleaner ExtremeUltraDeepCleaner.Tests Installer IconConverter

# Step 5: Verify NO large files (>1 MB) are staged before committing!
git diff --cached --stat
git ls-files | ForEach-Object { $f = Get-Item $_ -ErrorAction SilentlyContinue; if ($f -and $f.Length -gt 1MB) { "$($f.Length) $_" } }

# Step 6: Create clean v2.0.0 source-only commit and push normally (NO --force!)
git commit -m "Complete Extreme Ultra Deep Cleaner PRO v2.0.0 (source, tests, WiX installer, release scripts)"
git push origin main

# Step 7: Once verified on GitHub, delete local backup ref and garbage-collect local unreferenced blobs
git branch -D backup/local-v2-pre-clean
git reflog expire --expire=now --all
git gc --prune=now --aggressive
```

**Expected Result of Option A:**
- `git push origin main` succeeds cleanly with **zero force-push** and **zero GitHub 100 MB rejections**.
- Local `.git/` shrinks from `368.89 MB` down to `~130 MB` (retaining only the previously pushed `v1.0.0` history).

---

## 4. Option B — Full Git History Rewrite (`git filter-repo`) — Shrinks `.git/` to `< 2 MB` (Requires Force-Push Approval)

If you also want to purge the legacy `v1.0.0` binaries (`EXPORT/ExtremeUltraDeepCleaner.exe` `68.45 MB` and `EXPORT/ExtremeUltraDeepCleaner-v1.0.0.zip` `63.10 MB`) from commit `367dfac` so fresh `git clone` downloads `< 2 MB` total:

1. **First preserve v1.0.0 binaries** by uploading them to a GitHub Release for tag `v1.0.0` (if you still want v1.0.0 downloadable).
2. Install [`git-filter-repo`](https://github.com/newren/git-filter-repo) (`pip install git-filter-repo` or `winget install git-filter-repo`).
3. Run on a **fresh clone** (never on an unbacked working tree):

```powershell
git clone --no-local "D:\GitHub_Project\ExtremeUltraCleaner" "D:\Temp\ExtremeUltraCleaner-clean"
cd "D:\Temp\ExtremeUltraCleaner-clean"

# Remove all historical copies of EXPORT/, ExtremeUltraDeepCleaner/publish/, and root SHA256SUMS.txt
git filter-repo --invert-paths `
    --path EXPORT `
    --path ExtremeUltraDeepCleaner/publish `
    --path SHA256SUMS.txt

# Verify largest blobs remaining in history (should all be < 100 KB!)
git rev-list --objects --all | git cat-file --batch-check="%(objecttype) %(objectsize) %(rest)" | Where-Object { $_ -match '^blob' } | Sort-Object { [int64]($_ -split ' ')[1] } -Descending | Select-Object -First 15

# Verify repository size (expected < 2 MB!)
git count-objects -vH

# ONLY after verifying the rewritten repo builds and passes all 121 tests:
git remote add origin https://github.com/MadhukaH/ExtremeUltraCleaner.git
git push origin --force --all
git push origin --force --tags
```

4. **Post-Force-Push Notes:**
   - Any other collaborators or clones must re-clone cleanly (`git clone`) instead of pulling over rewritten history.
   - Notify GitHub Support or wait for GitHub's background GC to prune unreachable old objects on the remote.
