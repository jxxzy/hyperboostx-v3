# HyperBoostX V3 — Final Stable Checklist

Baseline: `main @ 891fbf9` · Current verdict: **`CORE FUNCTIONALLY COMPLETE — ENVIRONMENT QUALIFICATION PENDING`**

## Jalur A — Local Engineering Phases
| Phase | Scope | Status | Commit | Evidence |
|---|---|---|---|---|
| **A1** | Per-Machine `Program Files` NSIS installer + non-admin Portable ZIP + `PROD-PER-MACHINE-INSTALLER` | `PASS` | `4da0c85` | `351/351` tests, NSIS `/WX`, Portable smoke PASS, `22/22` gates |
| **A2** | Two-phase VM runner (`PreReboot` / `PostReboot`), zero `MANUAL_VERIFICATION_REQUIRED` | `PASS` | `cfe3f87` | AST OK, `6/6` security tests, `23/23` gates |
| **A3** | Full 6-language localization (73 routes, descriptions, banners, chips, statuses) | `PASS` | `a94ba06` | `499×6` UI keys + `6` route packs (`14g/73r/317c`, `0` fallback), `43/43` tests |
| **A4** | Lazy WPF route `DataTemplate`s & deferred init (`startup < 2,500 ms`) | `PASS` | `d5873cb` | `1,098 ms` warm (`2,734 ms` cold), `63.86 MiB` RAM, `0.0%` CPU, `0` timers, `353/353` tests, `73/73` + `42/42` (`38/0/4`) |
| **A5** | Canonical traceability disposition ledger & strict `validate_stable_gate.py` | `PASS` | `A5 commit` | `4,052` accounted (`1,156` verified, `2,620` formally disposed, `276` `EXTERNAL_QUALIFICATION_REQUIRED`), `0` stale, `24/24` gates |

## Jalur B — External Qualification Blockers
| Blocker | Requirement | Status | Required Resource |
|---|---|---|---|
| **B1 (`BLK-SIGN-001`)** | Production CA Authenticode signing + RFC3161 timestamp (`AllSigned=true`) | `BLOCKED_EXTERNAL_CERTIFICATE` | OV/EV Code Signing cert (host has `0`) |
| **B2 (`BLK-VM-003`)** | Clean Windows 10/11 VM 2-phase qualification (`rebootVerified=true`) | `BLOCKED_EXTERNAL_VM` | Disposable VM (host has `HyperV=False`) |
| **B3 (`BLK-ETW-002`)** | Elevated live DirectX game DXGI ETW capture (`>=60` frames) | `BLOCKED_EXTERNAL_ELEVATION_AND_GAME` | Admin session (`IsAdmin=False`) + DirectX game |
| **B4 (`BLK-HW-004`)** | AMD Radeon + Intel Arc + Laptop AC/Battery + signed NVIDIA + DPI/Narrator/NVDA | `BLOCKED_EXTERNAL_HARDWARE` | Physical multi-vendor hardware |
| **B5 (`BLK-SOAK-005`)** | 72-hour continuous soak test on signed build (`Failures=0`) | `BLOCKED_EXTERNAL_SOAK_72H` | 72h wall-clock run on signed build |

## Jalur C — Final Release Gate
- [ ] `PRODUCT_FUNCTIONAL_GATE: PASS`
- [ ] `ENVIRONMENT_QUALIFICATION_GATE: PASS` (`0` open blockers)
- [ ] `evidence/closure-manifest.json` `"final_stable": true`
- [ ] `python scripts/validate_stable_gate.py` exits `0`
- [ ] Signed release tag `v3.0.0-final` & owner-authorized GitHub Release
