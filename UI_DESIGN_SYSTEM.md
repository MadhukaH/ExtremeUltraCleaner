# UI DESIGN SYSTEM — EXTREME ULTRA DEEP CLEANER PRO v2.0.0

**Phase:** 02 — Professional Windows 11 Fluent Design System  
**Implementation Files:** `Resources/Themes/DesignTokens.xaml`, `Resources/Icons/Icons.xaml`, `Resources/Styles/DarkTheme.xaml`, `Helpers/ThemeManager.cs`

---

## 1. Design Philosophy

- **Modern Windows 11 Fluent Craft:** Clean neutral slate surfaces (Dark) and crisp porcelain surfaces (Light) anchored by official Windows 11 Fluent blue (`#4CC2FF` Dark / `#0067C0` Light).
- **Minimal & Trustworthy:** Zero garish neon gradients, zero heavy drop shadows, zero decorative animations, and zero visual clutter. Visual weight focuses user attention on scan totals, risk badges, safety guarantees, and explicit confirmation prompts.
- **Single Source of Truth:** All colors, fonts, spacing, corner radii, control heights, and icon dimensions are centralized in `DesignTokens.xaml` and swapped live via frozen `SolidColorBrush` instances in `ThemeManager.cs` using `{DynamicResource ...}`.

---

## 2. Semantic Color Tokens (WCAG 2.1 AA+ Verified)

| Semantic Token | Dark Theme | Light Theme | Usage |
|---|---|---|---|
| `BackgroundBrush` | `#0F1117` | `#F5F7FA` | Main content canvas |
| `SidebarBrush` | `#141720` | `#EDF1F7` | Navigation sidebar & title bar chrome |
| `SurfaceBrush` | `#191D28` | `#FFFFFF` | Primary cards, list containers, dialogs |
| `Surface2Brush` | `#212635` | `#F0F3F8` | Elevated cards, summary toolbars, log containers |
| `Surface3Brush` | `#2B3144` | `#E3E8F0` | Secondary button fills, input resting fills |
| `BorderBrush` | `#2C3347` | `#DCE2EC` | Hairline 1px card & divider borders |
| `BorderStrongBrush` | `#3E4761` | `#B8C3D4` | Input, checkbox, and combo control outlines |
| `TextBrush` | `#F3F5F9` | `#111827` | Primary headings and body copy (`> 15:1` contrast) |
| `TextSecondaryBrush` | `#9BA5BC` | `#4B5565` | Subtitles, descriptions, metadata (`> 6.8:1` contrast) |
| `DisabledTextBrush` | `#5E677E` | `#9CA3AF` | Disabled button/label states |
| `PrimaryBrush` | `#4CC2FF` | `#0067C0` | Active icons, highlights, numerical KPIs (`> 5.7:1`) |
| `PrimaryButtonBgBrush` | `#0078D4` | `#0067C0` | Primary CTA fills (paired with `#FFFFFF` text) |
| `AccentSoftBrush` | `#1C2C42` | `#E5F1FB` | Active navigation pill background & icon badge fills |
| `FocusBrush` | `#60CDFF` | `#005FB8` | Visible 2px keyboard focus ring (`FocusVisualStyle`) |
| `SuccessBrush` / `SuccessSurfaceBrush` | `#34D399` / `#132B24` | `#15803D` / `#ECFDF5` | Safe risk badge, recovered space, success banners |
| `WarningBrush` / `WarningSurfaceBrush` | `#FBBF24` / `#2D2314` | `#B45309` / `#FFFBEB` | Medium risk badge, running-browser & caution callouts |
| `ErrorBrush` / `ErrorSurfaceBrush` | `#F87171` / `#30181D` | `#C5221F` / `#FEF2F2` | High risk badge, error banners, running browser alert (`> 5.1:1`) |
| `DangerButtonBgBrush` | `#C5221F` | `#C5221F` | Destructive actions (`Cancel`, `Disable`, `Delete Oldest`, `Clear History`) |
| `InfoBrush` / `InfoSurfaceBrush` | `#60A5FA` / `#15253B` | `#0369A1` / `#F0F9FF` | Read-only / informational badges and info log icons |

---

## 3. Typography, Spacing & Sizing Tokens

- **UI Font:** `Segoe UI Variable Text, Segoe UI, Arial` (`AppFontFamily`)
- **Display Headings:** `Segoe UI Variable Display, Segoe UI, Arial` (`AppDisplayFontFamily`)
- **Monospace Logs / Paths:** `Cascadia Mono, Consolas, Courier New` (`AppMonoFontFamily`)
- **Type Scale:** Page Title `24px Bold`, Stat Value `22px Bold`, Subheader `15px SemiBold`, Card Title `14px SemiBold`, Body `13px Regular`, Body Small `12px Regular`, Caption / Section Eyebrow `11px SemiBold`.
- **Corner Radii:** Small `4px`, Controls `6px`, Cards `10px`, Badges/Pills `12px`, Window `8px`.
- **Control Heights:** Standard Buttons `36px`, Compact Buttons `30px`, Icon Buttons `32px`, Title Bar `44px`.
- **Icon Scale:** Small `15px`, Standard / Nav `18px`, Feature Cards `20–24px`, Empty States `42px`.
