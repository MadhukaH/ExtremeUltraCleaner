# UI CHANGELOG — EXTREME ULTRA DEEP CLEANER PRO v2.0.0

## [2.0.0 — Fluent UI/UX Redesign] — 2026-12-15

### Added
- **Centralized Fluent Design Tokens (`Resources/Themes/DesignTokens.xaml`):** Standardized typography (`Segoe UI Variable`, `Cascadia Mono`), spacing, radii, control heights, icon scale, and 29 Dark/Light semantic color tokens.
- **Unified Native WPF Vector Icon System (`Resources/Icons/Icons.xaml` & `Helpers/UiIconConverters.cs`):** 45+ offline 24×24 monoline stroke geometries including 18 distinct icons for all 18 cleaning operations, 6 distinct navigation icons, 5 browser emblems, crisp window caption glyphs, and action/status/settings icons.
- **Themed Confirmation & Feedback Dialog (`Views/Dialogs/ConfirmationDialogWindow.xaml(.cs)`):** Fluent Light/Dark modal dialog wired into `WpfConfirmationService` and `App.xaml.cs`, preserving exact warning text and safe default-Cancel focus on destructive prompts.
- **UI Redesign Automated Regression Suite (`Phase15UiRedesignVerificationTests.cs`):** 7 new tests verifying all 18 operation icons, WCAG 2.1 AA+ contrast across both themes, zero WPF DataBinding errors, 60 responsive resolution×DPI×theme layouts, confirmation dialog safety defaults, and keyboard/screen-reader accessibility.

### Changed
- **MainWindow Shell (`Views/MainWindow.xaml(.cs)`):** Migrated from `AllowsTransparency="True"` + `<ResizeGrip>` to native WPF `WindowChrome` (Aero Snap, 8-edge resize, Alt+Space system menu, dynamic Maximize/Restore icon, hardware rendering), embedded `app.png` brand lockup + `PRO` pill, privilege badge + `Run as Admin` button, and Fluent 3px active navigation indicator.
- **Complete Fluent Control Library (`Resources/Styles/DarkTheme.xaml`):** Custom templates for CheckBox, RadioButton, SegmentedRadioButton, ComboBox, TextBox, slim ScrollBar, VirtualizedListBox, Primary/Success/Secondary/Outline/Danger/Icon buttons, ToolTip, ContextMenu, TabControl/TabItem, ListView, DataGrid, and ProgressBar with accessible `AppFocusVisual` focus rings.
- **Redesigned All 6 Application Pages:** `DashboardView`, `CleanerView`, `BrowserCleanerView`, `AdvancedToolsView`, `HistoryView`, and `SettingsView` updated with unified iconography, consistent spacing, live theme-aware badges, and UI virtualization (`34.9×` faster large-list rendering).
- **Theme Engine (`Helpers/ThemeManager.cs`):** Expanded to live-swap all 29 semantic Dark and Light frozen brushes via `{DynamicResource}` with WCAG AA+ verified contrast.

### Fixed
- Fixed nearly invisible dark-on-dark CheckBox checkmarks in Dark theme across `CleanerView`, `BrowserCleanerView`, and `SettingsView`.
- Fixed glaring bright-white classic Windows 95 scrollbars across all scrollable views in Dark theme.
- Fixed horizontal warning banner text clipping in `AdvancedToolsView` by replacing horizontal `StackPanel` with `Grid (Auto, *)`.
- Fixed invisible `#FFFFFF` Info log icon in `CleanerView` under Light theme.
- Fixed near-invisible dark empty-state clipboard glyph in `HistoryView` under Dark theme.
- Fixed duplicate gear icon shared between `Advanced Tools` and `Settings` in the sidebar.
- Fixed `3.67 s` UI render freeze on large scan/log collections via WPF list virtualization (`105 ms` after).
- Fixed Light theme `ErrorBrush` contrast on `ErrorSurfaceBrush` (`#DC2626` `4.42:1` → `#C5221F` `5.15:1` WCAG AA).
- Fixed parallel xUnit STA test contention on WPF `Application.Current` via `[Collection("WpfStaUi")]`.
