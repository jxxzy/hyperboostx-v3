# HyperBoostX V3 — Traceability Gap Classification (3,275 Remaining Mandatory Items)

Generated from `docs/registry/requirement-traceability.json` (total **4,052** requirements; **777** `IMPLEMENTED_VERIFIED`, **3,275** remaining). Activity & Notifications was reclassified from route-level verified to `UI_BOUND_NOT_FEATURE_VERIFIED` because its four granular subfeatures are not fully accepted. No requirement has been deleted or weakened; `scripts/validate_stable_gate.py` enforces all 4,052 entries strictly.

## Exact Classification by Root Cause

| Category | Count | Source(s) | Evidence & Concrete Disposition |
|---|---:|---|---|
| **1. Duplicate / Prose-Extracted Spec Paragraphs** | **2,395** | `Pasted text #1.txt` (1,480), `MASTER_DEVELOPMENT_TASK.md` (709), `MASTER_DEVELOPMENT_TASK_ADDENDUM.md` (199), `CODEX-HANDOFF.md` (5), `README.md` (2) | Paragraph-level lines auto-extracted by `generate_traceability.py`. They restate or duplicate canonical feature, architecture, safety, and release requirements already tracked under `proto.*`, `legacy.*`, `implementation.*`, and `docs/registry/runtime.json`. |
| **2. External Technical Reference Matrix** | **365** | `HYPERBOOSTX-V3-REFERENCE-MATRIX.json` (365 assignments across 158 distinct URLs) | All 158 URLs underwent source-level checks (5 returned 404, 1 returned 403). Full per-API signature, license, and multi-OS compatibility sign-off requires external documentation/legal review (`BLOCKED_EXTERNAL`). |
| **3. Remaining Prototype Subfeature Granular Items** | **237** | `navigation.json` (225 `proto.subfeature.*` + 12 `Limited` `proto.route.*`) | Core native routes are 61 `Implemented` / 12 `Limited`. These routes and subfeatures include technical work still possible locally, including Activity & Notifications system notices and granular UI qualification, alongside platform/safety boundaries. |
| **4. Browser Prototype DOM / Gallery Inventory** | **205** | `index.html` (123), `gallery.html` (81), `CODEX-UI-IMPLEMENTATION.md` (1 `SOURCE_MISSING`) | Static HTML/JS prototype DOM elements, modal call sites, and reference gallery screenshots. Native WPF equivalents are verified by `RenderTests` (73 routes × 5 viewports) and `scripts/ui-smoke.ps1` (73/73 UI Automation); `CODEX-UI-IMPLEMENTATION.md` was never supplied in the prototype folder. |
| **5. Unsafe / Elevated Legacy Actions (`PARTIAL_VERIFIED`)** | **66** | `V1/wpf/Data/ui_action_map_v2_10.json` (66 of 606; 540 are `IMPLEMENTED_VERIFIED`) | Legacy endpoints requesting camera face-tracking, third-party silent app/driver installers, elevated SFC/DISM execution, bulk silent uninstall, or unverified service/BIOS mutations. Safely replaced with read-only diagnostics, CBS/Event Log inspector, uninstall preview, and official Windows handoffs (`REPLACE_UNSAFE_IMPLEMENTATION`). |
| **6. Native App Self-Check Explicit Boundaries** | **7** | `V3 native application` (3 `PARTIAL_VERIFIED`, 2 `UNSUPPORTED`, 2 `SKIPPED`) | Explicit honest disclosures: no detached background worker queue, no signed integrity manifest (`NotSigned`), no automated self-repair handler, and opt-in AI/Webhook connection tests skipped without explicit user trigger. |

## Separation: Remaining Technical Work vs External Blockers

### Technical Work Still Technically Possible (Independent of External Blockers)
- Granular per-subfeature automated UI/unit bindings for the remaining non-blocked `proto.subfeature.*` entries across implemented routes.
- Optional cross-reference mapping of the 2,395 prose spec paragraphs to canonical verified requirement IDs (preserving every ID without deletion).

### External Blockers (Cannot Be Resolved Locally Without External Assets/Environments)
1. **Production Authenticode EV/OV Code-Signing Certificate** (Owner / Publisher) — all binaries and installer are currently `NotSigned`.
2. **Disposable Windows VM Qualification** (QA / Owner) — cross-elevation UAC attack tests, live elevated DNS/service/SFC/DISM mutations, crash/reboot interruption recovery, multi-hardware matrix (AMD/Intel GPU, laptop battery, HDD/SATA), and 24–72h soak test.
3. **Owner Actual Dataset File** (Owner) — `HyperBoostX_Dataset_Aktual.xlsx` / `.csv` not present in workspace (CSV & XLSX importer/exporter is implemented and tested in Research Mode).
4. **Physical Multi-DPI (125%/150%/200%) & Screen-Reader Accessibility Qualification** (QA / Hardware).
