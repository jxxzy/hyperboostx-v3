# HyperBoostX V3 — Final Stable Execution Plan

Baseline: `main @ 891fbf9` (`PRODUCT_FUNCTIONAL_GATE: PASS 21/21`, `ENVIRONMENT_QUALIFICATION_GATE: PENDING 5 open blockers`, `350/350` tests PASS, `481×6` localization, `3,450 ms` startup).

## Approved Architectural Decisions

1. **Primary installer is Per-Machine (`C:\Program Files\HyperBoostX-v3\`)** so elevated Worker and 61 allowlisted PowerShell 5.1 scripts always run from a protected, non-user-writable directory (`RequestExecutionLevel admin`, `SetShellVarContext all`, `HKLM` registration).
2. **Portable ZIP remains available** as a strictly non-admin option (current-user actions only; elevated Worker/scripts remain blocked outside protected directories).
3. **Two-phase VM qualification (`PreReboot` -> OS reboot -> `PostReboot`)** replaces hard-coded `MANUAL_VERIFICATION_REQUIRED` with real automated evidence (`PASS`, `FAIL`, or `BLOCKED_EXTERNAL`).
4. **Traceability disposition ledger** uses honest formal statuses (`VERIFIED_SAFE_REPLACEMENT`, `DUPLICATE_SPECIFICATION`, `UNSAFE_BY_POLICY`, `SOURCE_NOT_PROVIDED`, `EXTERNAL_QUALIFICATION_REQUIRED`) without deleting requirements or fabricating `IMPLEMENTED_VERIFIED`.
5. **No new menus/routes** and **no closing external blockers via JSON edits alone**.
6. **`FINAL STABLE — READY TO PUBLISH` is forbidden** until all 5 external blockers have verifiable real evidence and `closure-manifest.json` reports `"final_stable": true`.

## Sequence

### Jalur A — Local Engineering (On `main`)
- **A1**: Per-Machine `Program Files` NSIS installer (`packaging/installer.nsi`, `scripts/package.ps1`, `scripts/installer-smoke.ps1`, `SecurityHardeningTests`, `PROD-PER-MACHINE-INSTALLER`).
- **A2**: Two-phase pre-reboot / post-reboot VM qualification runner (`scripts/run-vm-qualification.ps1`, `scripts/verify_closure_evidence.py`, `PROD-VM-RUNNER-TWO-PHASE`).
- **A3**: Full 6-language localization across all 73 routes, descriptions, limitation banners, subfeature chips, error/status messages (`routes-*.json`, `LocalizationService.cs`, `ShellViewModel.cs`, `MainWindow.xaml`).
- **A4**: Lazy-loaded WPF route `DataTemplate`s & deferred non-Dashboard `ShellViewModel` init targeting startup `< 2,500 ms`, idle CPU ~0%, idle timers = 0 (`MainWindow.xaml`, ViewModels, `measure-lightweight-perf.ps1`, `ui-smoke.ps1`).
- **A5**: Canonical traceability mapping & honest disposition ledger (`scripts/generate_disposition_ledger.py`, `scripts/generate_traceability.py`, `scripts/validate_stable_gate.py`, `PROD-TRACEABILITY-DISPOSITION`, full verification + package + push).

### Jalur B — External Qualification (Strictly Ordered, Signed Build Required)
- **B1 (`BLK-SIGN-001`)**: Production OV/EV CA Authenticode certificate + RFC3161 timestamp (`-RequireSigned`).
- **B2 (`BLK-VM-003`)**: Disposable clean Windows 10/11 VM two-phase qualification (`PreReboot` -> reboot -> `PostReboot`).
- **B3 (`BLK-ETW-002`)**: Elevated live DirectX game ETW/PresentMon capture.
- **B4 (`BLK-HW-004`)**: Physical AMD Radeon, Intel Arc, Laptop AC/Battery, signed NVIDIA, DPI 125/150/200%, Narrator/NVDA.
- **B5 (`BLK-SOAK-005`)**: Continuous 72-hour soak test on final signed build.

### Jalur C — Final Gate Flip & GitHub Release
- Re-run `generate_traceability.py`, `verify_closure_evidence.py` (`final_stable: true`), `validate_release_gates.py` (`PRODUCT` + `ENVIRONMENT` PASS), and `validate_stable_gate.py` (`PASS`).
- Sync release docs, build signed installer + signed portable ZIP + SHA-256 + SBOM, tag `v3.0.0-final`, and publish GitHub Release only after owner authorization.
