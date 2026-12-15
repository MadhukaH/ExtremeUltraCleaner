# UI SOURCE AUDIT — EXTREME ULTRA DEEP CLEANER PRO v2.0.0

**Phase:** 01 — Complete Existing UI Source Audit (Pre-Redesign Baseline)  
**Audit Scope:** Full read of every XAML file, code-behind, resource dictionary, converter, ViewModel, model display property, and confirmation dialog, supplemented by actual rendered Light & Dark screenshots and baseline UI performance profiling (`UiCapture`).

---

## 1. Audited UI Source Files

- Application & Shell: `App.xaml`, `App.xaml.cs`, `Views/MainWindow.xaml`, `Views/MainWindow.xaml.cs`
- Views (6 pages): `DashboardView.xaml(.cs)`, `CleanerView.xaml(.cs)`, `BrowserCleanerView.xaml(.cs)`, `AdvancedToolsView.xaml(.cs)`, `HistoryView.xaml(.cs)`, `SettingsView.xaml(.cs)`
- Styles & Theme Engine: `Resources/Styles/DarkTheme.xaml`, `Helpers/ThemeManager.cs`
- ViewModels & Dialogs: `AppViewModel.cs`, `CleanerViewModel.cs`, `SupportViewModels.cs` (`DashboardViewModel`, `HistoryViewModel`, `SettingsViewModel`, `AdvancedToolsViewModel`, `BrowserCleanerViewModel`), `MainViewModel.cs`, `Services/SystemAbstractions.cs` (`WpfConfirmationService`)
- Presentation Models & Assets: `Models/ScanResult.cs`, `Models/LogEntry.cs`, `Models/RiskLevel.cs`, `Models/CleaningSession.cs`, `Services/BrowserDetectionService.cs` (`BrowserInfo`), `app.ico`, `app.png`

---

## 2. Verified Visual, Layout, Accessibility & Performance Defects Found

### A. Critical Visual & Theme Defects (Confirmed in Rendered Screenshots)
1. **Invisible CheckBox Checkmarks on Dark Theme (`DarkTheme.xaml`, `CleanerView`, `BrowserCleanerView`, `SettingsView`):** `CheckBox` lacks a `ControlTemplate`; WPF renders a near-black checkmark inside a transparent box against `#12121a` surfaces — checked vs. unchecked items are almost indistinguishable in Dark mode.
2. **Classic Windows 95 ScrollBars Glaring on Dark Theme (`DarkTheme.xaml`):** `Style TargetType="ScrollBar"` only sets `Background` and `Width="6"` with no `ControlTemplate`, causing bright white legacy scrollbar tracks and squished up/down arrow buttons to appear across `CleanerView`, `AdvancedToolsView`, and `SettingsView`.
3. **Classic Windows 95 RadioButtons (`CleanerView.xaml`):** `RadioButton` lacks a modern template, rendering bright white system circles in Dark mode.
4. **Invisible Info Log Bullet on Light Theme (`Models/LogEntry.cs`, `CleanerView.xaml`):** `LogEntry.LevelColor` returns hardcoded `"#FFFFFF"` for `LogLevel.Info`, making the info bullet completely invisible against Light theme `#E9ECF3` log backgrounds.
5. **Invisible Empty-State Emoji Icon on Dark Theme (`HistoryView.xaml`):** The clipboard glyph `📋` renders near-black against the dark `#12121a` card surface.
6. **Horizontal Text Clipping in Warning Banner (`AdvancedToolsView.xaml` line 33):** Warning banner wraps its icon and `TextBlock` in `<StackPanel Orientation="Horizontal">`, giving infinite horizontal layout width and clipping the warning sentence off the right edge (`"...They never run duri"`).
7. **Unthemed Win32 `MessageBox` Dialogs (`WpfConfirmationService`, `App.xaml.cs`):** All confirmation, warning, info, and error dialogs use raw Win32 `MessageBox.Show`, flashing bright white unbranded system popups over the Dark theme.
8. **Unthemed Popups (`ToolTip`, `ContextMenu`):** Neither `ToolTip` nor `ContextMenu` has theme styles in `DarkTheme.xaml`, rendering bright white system popups in Dark mode.
9. **Hardcoded Button & Accent Colors:** `CleanerView.xaml` hardcodes `Background="#1a6b1a"` on `CLEAN SELECTED`; `DarkTheme.xaml` uses a dated neon cyan-to-purple gradient (`#00D9FF → #9C27B0`) on primary CTAs; `AdvancedToolsView.xaml` uses hardcoded hex strings from `AdvancedStatusColor`.
10. **Weak Light Theme Sidebar Active Indicator (`MainWindow.xaml`):** Active navigation item (`#E9ECF3` on `#E4E8F1`) has nearly zero visual contrast and no left active accent bar.

### B. Icon System Defects
1. **Inconsistent Monochrome Emoji / Unicode Symbols Throughout:** `⚡`, `⊡`, `🗑`, `🌐`, `⚙`, `📋`, `⚙️`, `🔍`, `🛡`, `⚠`, `─`, `□`, `✕`, `▾` — inconsistent stroke weights, baselines, and font rendering across Windows builds.
2. **Duplicate Sidebar Icons (`MainWindow.xaml` lines 141 & 177):** Both `Advanced Tools` (`⚙`) and `Settings` (`⚙️`) display nearly identical gear symbols.
3. **Zero Operation Icons for the 18 Cleaning Operations:** `CleanerView` rows and `AdvancedToolsView` cards lack distinct semantic vector icons, making scanning and visual triage slower.

### C. Window Chrome & Native Behavior Defects
1. **`AllowsTransparency="True"` Software Compositing (`MainWindow.xaml` line 8):** Disables native Windows 11 Aero Snap, 8-edge window resizing, native window drop shadow, Alt+Space system menu, and forces a dated dotted `<ResizeGrip>` in the bottom-right corner. Replacing with WPF `WindowChrome` restores full native Windows 11 window management and hardware acceleration.

### D. Typography, Spacing & Control Polish Defects
1. **Sharp-Cornered Unstyled TextBoxes (`SettingsView.xaml`):** Lack rounded corners, hover borders, focus accent rings, and comfortable vertical alignment.
2. **Inconsistent Button Heights & Padding:** Action buttons vary across `30,12`, `28,12`, `26,12`, `24,12`, `20,10`, `14,8`, `12,6`, `10,5` with no standardized height tokens or pressed states.
3. **Missing Keyboard Focus Indicators & Screen Reader Metadata:** No custom `FocusVisualStyle` on buttons, checkboxes, radios, or navigation items; missing `AutomationProperties.Name` on icon-only window controls and interactive lists.
4. **Cramped 4-Column Stat Grid at High DPI (`DashboardView.xaml`):** Fixed `UniformGrid Columns="4"` forces narrow text wrapping on `1280×720` at `150%–200%` DPI.

### E. Measured Baseline UI Performance Bottleneck (Phase 13 Target)
- **Measured Unvirtualized Large-List Render Freeze (`UiCapture -- before`):**
  - Adding `400` scan results + `950` log entries to `CleanerView` took **`3,672.47 ms` (3.67 seconds!)** and spiked working set to **`329 MB`** because both `ScanResults` and `LogMessages` use unvirtualized `<ScrollViewer><ItemsControl>` instead of virtualized `ListBox` (`VirtualizingPanel.IsVirtualizing="True"`, `VirtualizationMode="Recycling"`).
  - Baseline first render: `1,158.82 ms`; average navigation render: `57.65 ms`; average theme switch: `47.30 ms`.
