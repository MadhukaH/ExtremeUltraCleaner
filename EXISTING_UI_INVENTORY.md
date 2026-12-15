# EXISTING UI INVENTORY — EXTREME ULTRA DEEP CLEANER PRO v2.0.0

**Phase:** 01 — Complete Existing UI Source Discovery  
Every existing Window, Page, Control, Command, Binding, Converter, Dialog, and Interactive Element discovered directly from source code.

---

## 1. Application Shell (`Views/MainWindow.xaml` → `AppViewModel`)

| Element | Control / Binding | Command / Handler | Purpose |
|---|---|---|---|
| Window Shell | `Window` (`Title="Extreme Ultra Deep Cleaner - PRO 2.0"`) | `ApplyWorkAreaConstraints`, `StateChanged` | Main host window (`MinWidth=720`, `MinHeight=480`) |
| Brand Lockup | Title bar left (`ULTRA CLEANER PRO`) | Drag / double-click maximize (`TitleBar_MouseLeftButtonDown`) | Application branding & drag bar |
| Metadata Strip | `AppVersion`, `OsDisplayName`, `PrivilegeLabel` | One-time display | Version, OS build, Standard User / Administrator status |
| Run as Admin Button | `Button` (`Visibility` bound to `IsAdministrator` via `InverseBoolToVisibilityConverter`) | `RestartAsAdminCommand` | On-demand UAC elevation handoff |
| Window Caption Controls | Minimize, Maximize/Restore, Close buttons | `MinimizeButton_Click`, `MaximizeButton_Click`, `CloseButton_Click` | Standard window lifecycle controls |
| Sidebar Nav (6 items) | `Dashboard`, `Cleaner`, `Browser`, `Advanced`, `History`, `Settings` (`ActiveNav` trigger) | `NavCommand` + `CommandParameter` | Switches `CurrentPage` via `DataTemplate` |
| Sidebar Footer | Product name + `AppVersion` | One-time display | Footer branding |
| Content Host | `ContentControl Content="{Binding CurrentPage}"` | 6 typed `DataTemplate` mappings | Hosts active page |

---

## 2. Page 1 — Dashboard (`Views/DashboardView.xaml` → `DashboardViewModel`)

- **4 Stat Cards:** `SystemStatus`, `JunkFound`, `LastClean`, `TotalRecovered` + `TotalSessions`
- **Quick Actions Card:** Description + `SCAN SYSTEM` button (`DataContext.NavCommand` with parameter `"Cleaner"`)
- **Safety Guarantee Card:** Explains scan-before-clean, Advanced Tools isolation, and protected Windows Installer cache.

---

## 3. Page 2 — System Cleaner (`Views/CleanerView.xaml` → `CleanerViewModel`)

- **Profile Radio Selector (3 options):** `Safe Clean`, `Deep Clean`, `Custom` bound two-way to `SelectedProfile` (`ProfileEnumEqualsConverter`, `IsEnabled="{Binding IsIdle}"`)
- **Summary Bar (`HasScanResults`):** `TotalFoundSize`, `TotalFoundFiles`, `Select All` (`SelectAllCommand`), `Select None` (`SelectNoneCommand`)
- **Empty State (`InverseBoolToVisibilityConverter` on `HasScanResults`):** Prompt to run read-only scan
- **Scan Results List (`ScanResults`):** Per-item `CheckBox` (`IsSelected`), `CategoryName`, `Description`, `StatusNote` (`NonEmptyStringToVisibilityConverter`), `FormattedSize`, `FormattedFileCount`, Risk Badge (`RiskText`, `RiskColor`) — covers Ops 01–14 + 18
- **Progress, Report & Live Log Panel (`ShowProgressPanel`):** `CurrentTask`, `CurrentItem`, `OverallProgress` (`ProgressBar` + `%`), 4 KPI counters (`FilesDeleted`, `FilesSkipped`, `Errors`, `SpaceRecovered`), Live Log (`LogMessages`, visible when `HasLogs`: `FormattedTime`, `LevelIcon`, `LevelColor`, `Message`)
- **Action Bar:** `SCAN SYSTEM` (`ScanCommand`), `CLEAN SELECTED` (`CleanSelectedCommand`), `CANCEL` (`CancelCommand`, visible when `IsBusy`)

---

## 4. Page 3 — Browser Cleaner (`Views/BrowserCleanerView.xaml` → `BrowserCleanerViewModel`)

- **Status Card:** `Status`
- **Detected Browsers List (`Browsers`):** Per-browser `CheckBox` (`IsSelected`), `Name`, `ProfileSummary`, `FormattedSize`, `RUNNING` badge (`IsRunning`) — supports Chrome, Edge, Firefox, Brave, Opera, Opera GX
- **Space Recovered Card:** `SpaceRecovered`
- **Action Buttons:** `Refresh & Scan` (`RefreshCommand`), `CLEAN SELECTED BROWSERS` (`CleanCommand`), `Cancel` (`CancelCommand`, visible when `IsBusy`)
- **Safety Callout Card:** Approved cache-only protection notice

---

## 5. Page 4 — Advanced System Tools (`Views/AdvancedToolsView.xaml` → `AdvancedToolsViewModel`)

- **Header Actions:** `Refresh Status` (`RefreshSystemInfoCommand`), `Cancel` (`CancelCommand`, visible when `IsBusy`)
- **Warning Banner:** System configuration isolation warning
- **Dynamic Status Banner:** `AdvancedStatus`, `AdvancedStatusColor` (visible when non-empty)
- **8 Tool Cards (Ops 12–18 + SFC/DISM):**
  1. **Hibernation Management (Op 16):** `HibernationStatusText`, `Enable` (`EnableHibernationCommand`), `Disable` (`DisableHibernationCommand`)
  2. **Pagefile & Virtual Memory (Op 17):** `PagefileStatusText`, `Virtual Memory UI` (`OpenVirtualMemoryCommand`)
  3. **Shadow Copies / Restore Points (Op 15):** `ShadowCopyStatusText`, `Inspect` (`RefreshShadowCopiesCommand`), `System Protection` (`OpenSystemProtectionCommand`), `Delete Oldest` (`DeleteOldestShadowCopyCommand`)
  4. **Windows Installer Cache Safe Inspector (Op 14):** `InstallerCacheStatusText`, `Inspect` (`InspectInstallerCacheCommand`), `Analyze WinSxS` (`LaunchDismAnalyzeCommand`)
  5. **Windows.old (Op 13):** `WindowsOldStatusText`, `Scan` (`ScanWindowsOldCommand`), `Disk Cleanup` (`CleanWindowsOldCommand`), `Storage Sense` (`OpenStorageSenseCommand`)
  6. **Windows Disk Cleanup (Op 18):** `Run Interactive` (`LaunchDiskCleanupCommand`), `Configure Preset` (`ConfigureDiskCleanupCommand`), `Run Preset` (`RunDiskCleanupPresetCommand`)
  7. **Flush DNS Cache (Op 12):** `Flush DNS` (`FlushDnsCommand`)
  8. **SFC & DISM Image Repair:** `Run SFC` (`LaunchSfcCommand`), `Run DISM` (`LaunchDismCommand`)

---

## 6. Page 5 — Cleaning History (`Views/HistoryView.xaml` → `HistoryViewModel`)

- **Status Feedback Banner:** `StatusMessage`
- **Empty State (`ZeroCountToVisibilityConverter` on `Sessions.Count`):** Empty history prompt
- **Sessions List (`Sessions`):** `FormattedStartTime`, `Profile`, `FormattedBytesRecovered`, `TotalFilesDeleted`, `TotalFilesSkipped`, `TotalErrors`, `FormattedDuration`, per-row `Export` (`ExportSessionCommand`)
- **Action Bar:** `Refresh` (`LoadCommand`), `Clear History` (`ClearHistoryCommand`)

---

## 7. Page 6 — Settings (`Views/SettingsView.xaml` → `SettingsViewModel`)

- **Save Status Banner:** `SaveStatus`
- **Cleaning Card:** `DefaultProfile` (`ComboBox` bound to `Profiles`), `ConfirmMediumRiskTasks`, `SkipHighRiskTasks`, `EnableAdvancedTools`
- **Interface Card:** `Theme` (`ComboBox` bound to `Themes`: `Dark`, `Light`, `System`)
- **History & Logging Card:** `KeepCleaningHistory`, `HistoryRetentionDays`, `EnableDetailedLogs`, `LogRetentionDays`
- **Exclusions Card:**
  - `ExcludedFolders` list + `RemoveFolderExclusionCommand`, `NewExclusion` + `AddFolderExclusionCommand`
  - `ExcludedFiles` list + `RemoveFileExclusionCommand`, `NewFileExclusion` + `AddFileExclusionCommand`
  - `ExcludedExtensions` list + `RemoveExtensionExclusionCommand`, `NewExtensionExclusion` + `AddExtensionExclusionCommand`
- **Updates Card:** `CheckForUpdatesOnStartup`, `Check for Updates Now` (`CheckUpdatesCommand`), `UpdateStatus`
- **Save Action:** `SAVE SETTINGS` (`SaveCommand`)

---

## 8. Dialogs, Converters & Shared Services

- **Dialogs (`WpfConfirmationService` & `App.xaml.cs`):** Medium/High-risk clean confirmation, Running Browsers warning, Hibernation disable confirmation, Shadow Copy oldest deletion confirmation, Windows.old Disk Cleanup confirmation, Clear History confirmation, Single-instance info, Unhandled error crash dialog, Update available info, `SaveFileDialog` report export.
- **Value Converters (`App.xaml` / `MainWindow.xaml.cs`):** `BoolToVisibilityConverter`, `InverseBoolToVisibilityConverter`, `NonEmptyStringToVisibilityConverter`, `ZeroCountToVisibilityConverter`, `InverseBoolConverter`, `ProgressConverter`, `ProgressWidthConverter`, `StringEqualsConverter`, `ProfileEnumEqualsConverter`.
