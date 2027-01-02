# HyperBoostX V3 — UI/UX Testing Report

2027-01-02 continuation: the current audit rerun passed 9/9 against the latest local packaged candidate. An earlier run exposed intermittent `ThemeSelection` popup timing; `scripts/run-uiux-audit.ps1` now handles an already-selected option and re-expands the popup. Navigation-only UI smoke passed 73/73. This is not strict 73/73 action/UAT evidence, nor complete 100–200% DPI and screen-reader qualification; those remain pending on a suitable Windows VM/hardware matrix.

- Generated: `2027-01-02T07:40:53.8227904+00:00`
- Live UI/UX Checks: **9/9 PASS**
- Evidence JSON: `docs/evidence/uiux-audit-report.json`

## Testing Report Table

| Module/Screen | Issue | Severity | Screenshot | Recommendation |
|---|---|---|---|---|
| Test Center / Notifications / Activity | Direct `DataGridColumn Header="{Binding ...}"` broke column headers in WPF visual tree | High (Fixed) | `artifacts/uiux-audit/uiux-dark-testcenter.png` | Replaced with `HeaderTemplate` + `RelativeSource AncestorType=DataGrid` + `MinWidth="160"` |
| Main Navigation | Active nav item gradient used Dark mint hex in Light mode | Medium (Fixed) | `artifacts/uiux-audit/uiux-light-dashboard.png` | Replaced with dynamic `NavActiveBackgroundBrush` tuned per theme |
| Navigation Shell | No Back/Forward navigation buttons or `Alt+Left`/`Alt+Right`/`F5` shortcuts | Medium (Fixed) | `artifacts/uiux-audit/uiux-dark-dashboard.png` | Added capped 50-entry Back/Forward stack, buttons beside eyebrow, and shortcuts |
| Global Shell / Taskbar | No indeterminate loading bar or `TaskbarItemInfo` progress indicator while `Busy` | Medium (Fixed) | — | Added 3px `GlobalLoadingProgress` bar (honoring `ReducedMotion`) and `TaskbarItemInfo` |
| Product Contract / Recent Events | Raw dotted `ActionId` / `FeatureId` exposed to Beginner users | Medium (Fixed) | `artifacts/uiux-audit/uiux-dark-restore.png` | Hide `FeatureId` outside Expert mode; humanize `ActionId` in Beginner/Advanced |
| Restore & Rollback / Route History | Journal tables lacked inline search filter | Low (Fixed) | `artifacts/uiux-audit/uiux-dark-restore.png` | Added `HistorySearchBox` and `RouteHistorySearchBox` + export button |
| Game Library / Benchmark | Mixed Indonesian/English intro copy | Low (Fixed) | — | Localized via 6-language resource keys |
| Window Position Memory | `RestoreBounds` lacked non-finite guard and off-screen clamping | Low (Fixed) | `artifacts/uiux-audit/uiux-compact-width.png` | Added `WindowBoundsHelper.TryRestoreBounds` with virtual-screen clamping |
| Portable Mode | Portable ZIP shared `%LOCALAPPDATA%\\HyperBoostX\\v3` with Installed mode | Medium (Fixed) | — | Added `portable.mode` staging marker isolating data to `.\\PortableData\\` |
| ReportExport.Redact | Bare Discord webhook URLs (`https://discord.com/api/webhooks/<id>/<token>`) were not redacted | High (Fixed) | — | Added `DiscordWebhookUrl()` regex in `ReportExport.Redact` (caught by `UiUxChecklistTests`) |
| Compact Topbar (780px) | Right-side icon buttons (`Settings`, `?`, `About`, `NX`) clipped off the right edge at 780px window width | Medium (Fixed) | `artifacts/uiux-audit/uiux-compact-width.png` | Raised `IsCompactTopbar` threshold to `< 980px`, collapsed brand text/`About`/`NX`, and narrowed selectors |
| Capability Cards / Help | `GlyphMiddleDot` lost surrounding whitespace in XAML (`Real AnalysisScan / Refresh`) | Low (Fixed) | `artifacts/uiux-audit/uiux-dark-testcenter.png` | Added `xml:space="preserve"` on `GlyphMiddleDot` resource |
| Dashboard / Switcher (English) | `WorkspaceModuleSwitcher` showed `Dasbor` and readiness ring showed `Belum dinilai` while language was English | Low (Fixed) | `artifacts/uiux-audit/uiux-dark-dashboard.png` | Notified `LiveScoreSubtitle` and refreshed `WorkspaceSubRoutes` on live `Language` change |
| DataGrid UIA Header Collision | Null `DataGridColumn.Header` caused WPF UIA `ItemsControlAutomationPeer` to repeat the last column header | High (Fixed) | `artifacts/uiux-audit/uiux-dark-testcenter.png` | Added distinct non-null `Header` keys (keeping localized `HeaderTemplate`) on all 6 DataGrids |
| Multi-Monitor / Narrator / 125-200% DPI | Physical multi-hardware, screen-reader, and multi-DPI manual validation pending | External | — | Close under `BLK-HW-004` on real hardware/DPI matrix |

## Live Automated Checks

| Category | Check | Result | Detail |
|---|---|---|---|
| Visual Design | Dark/Light theme toggle live | PASS | Switched Dark -> Light -> Dark and captured screenshots. |
| Usability | Keyboard shortcuts Ctrl+K / Ctrl+P / Esc | PASS | searchFocused=True, paletteOpen=True, paletteClosed=True |
| Visual Design | TestResultsGrid distinct localized headers | PASS | Headers=[TestId, Outcome, Duration, Evidence], unique=4 |
| Visual Design | Activity & Notification distinct headers | PASS | Activity=[Time, Action, Status] (u=3) | Notifications=[Read, Time, Severity, Category, Code, Delivery] (u=6) |
| Feedback | Restore journal search & distinct headers | PASS | HistorySearchBox=True, Headers=[Col1, Col2, Col3], unique=3 |
| Navigation | Back/Forward navigation buttons | PASS | afterBack='Activity & Notifications', afterFwd='Restore & Rollback' |
| Windows Experience | Minimize / Maximize / Restore | PASS | max=True, min=True, restoredToMax=True, normal=True |
| Windows Experience | Window position & size memory across restart | PASS | saved=(110,70,1240x740), restored=(110,70,1240x740) |
| Portable vs Installed | Portable ZIP isolates DB inside PortableData | PASS | portable.mode=True, PortableData\hyperboostx.db=True |

