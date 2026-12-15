# UI TESTING PLAN — EXTREME ULTRA DEEP CLEANER PRO v2.0.0

**Phases:** 01 (Plan) → 12, 13, 14, 15, 16, 17 (Execution)

---

## 1. Automated Verification Matrix

1. **Existing Regression Suite (Mandatory — Zero Weakening):**
   - Execute all `121` existing xUnit Release tests after EVERY batch (`Batches 02–09`).
2. **XAML DataBinding Error Gate (New):**
   - Attach a custom `TraceListener` to `PresentationTraceSources.DataBindingSource` while instantiating `MainWindow` and navigating all 6 views with populated & empty ViewModels in both Dark & Light themes. Assert **zero binding errors**.
3. **18-Operation Vector Icon Completeness Gate (New):**
   - Verify every single `CategoryId` (Ops 01–14, 18) plus Ops 15–17 (`shadow-copies`, `hibernation`, `pagefile`) and all 6 supported browsers resolve via `CategoryIdToIconConverter` / `BrowserNameToIconConverter` to valid, non-empty, frozen `Geometry` instances — and that all 18 operation icons are distinct.
4. **Responsive Multi-Resolution × Multi-DPI Matrix (New + Expanded):**
   - Test all **6 resolutions** (`1280×720`, `1366×768`, `1600×900`, `1920×1080`, `2560×1440`, `3840×2160`) × **5 DPI scales** (`100%`, `125%`, `150%`, `175%`, `200%`) × **2 themes** (`Dark`, `Light`) = **60 viewport/theme combinations** across `MainWindow` and all 6 Views.
   - Also verify long strings, large storage sizes (`999.99 GB`), large file counts (`1,234,567`), long paths (`>260` chars), and empty states.
5. **Theme Contrast & Accessibility Gate (New):**
   - Programmatically compute WCAG 2.1 relative luminance contrast ratios across BOTH Dark and Light palettes verifying:
     - `TextBrush` on `BackgroundBrush` / `SurfaceBrush` / `Surface2Brush` ≥ `4.5:1` (WCAG AA normal text)
     - `TextSecondaryBrush` on `SurfaceBrush` ≥ `4.5:1`
     - `PrimaryBrush` / button foreground contrast ≥ `4.5:1`
   - Verify `AutomationProperties.Name` exists on window caption controls and navigation items, and verify keyboard `IsTabStop` / focusability.
6. **Confirmation Dialog Safety Gate (New):**
   - Verify `ConfirmationDialogWindow` renders cleanly in Dark & Light themes, preserves exact title & message, and sets `IsCancel="True"` / default safe `No` button when `isDangerous: true`.
7. **UI Performance Before-vs-After Benchmark (`UiCapture`):**
   - Compare real measured metrics (`APP_RESOURCES_MS`, `WINDOW_FIRST_RENDER_MS`, `THEME_SWITCH_AVG_MS`, `NAV_RENDER_AVG_MS`, `LARGE_LIST_400_PLUS_950_MS`, `WORKING_SET_MB`) against the Phase 01 baseline (`3,672.47 ms` large-list render, `329 MB` working set).

---

## 2. Real Visual Inspection (Before & After Screenshots)

- Capture real rendered `1160×740` PNG screenshots of all 6 pages (`Dashboard`, `Cleaner`, `Browser`, `Advanced`, `History`, `Settings`) in **both Dark and Light themes** (`12` BEFORE PNGs captured in Phase 01; `12` AFTER PNGs captured in Phase 15 into scratch storage outside Git).
- Visually inspect rendered AFTER screenshots across all pages and both themes to verify crisp vector icons, visible checkboxes/radios/scrollbars, zero clipped warning banners, balanced spacing, and premium typography before Phase 17 release packaging.

---

## 3. Functionality Preservation Diff Audit

- Review `git diff --stat` and `git diff --name-only` in Batch 08 to verify zero unintended changes to `CleaningRules/`, `Services/FileSystemHelper.cs`, `Services/CleanerService.cs`, `Services/CleaningEngine.cs`, `Services/ScanService.cs`, `Services/SystemMaintenanceService.cs`, `Helpers/SafePathValidator.cs`, `Services/SettingsService.cs`, `Services/CleaningHistoryService.cs`, `Services/LoggingService.cs`, and `Services/AtomicFileHelper.cs`.
