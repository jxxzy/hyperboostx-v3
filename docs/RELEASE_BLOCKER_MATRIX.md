# HyperBoostX V3 — Release Blocker Matrix

Canonical machine-readable source: [`docs/registry/release-blockers.json`](registry/release-blockers.json) · Validator: [`scripts/validate_release_gates.py`](../scripts/validate_release_gates.py).

## Two-Gate Summary
- **`PRODUCT_FUNCTIONAL_GATE`**: **PASS (21/21 strict automated checks)** (via [`scripts/validate_release_gates.py`](../scripts/validate_release_gates.py))
- **`ENVIRONMENT_QUALIFICATION_GATE`**: **PENDING — 5 open physical/external blockers, 2 closed with verified artifacts**
- **Current Verdict**: **`CORE FUNCTIONALLY COMPLETE — ENVIRONMENT QUALIFICATION PENDING`** (`FINAL STABLE — READY TO PUBLISH` is NOT claimed while any open blocker remains).

## Closed Blockers (Verified With Evidence)

| BlockerId | Status | Resolution & Verified Evidence |
|---|---|---|
| `BLK-LIC-006` | **`Closed`** | HWiNFO SDK reclassified as optional compatibility importer (`MayBundle = false`) per owner decision; native sensors fully delivered by `LibreHardwareMonitorLib 0.9.6` (MPL-2.0), dynamic `nvml.dll`, dynamic `amdadlx64.dll`, PDH, WMI, DXGI, and ETW. |
| `BLK-DATA-007` | **`Closed`** | Downloaded owner's actual dataset from Google Drive into [`docs/datasets/`](datasets/DATASET_PROVENANCE.md) with verified SHA-256 (`HyperBoostX_Dataset_Aktual.csv`: `76AF2E7DBC17F2367C4255962B20559E9CFF9383595FBCC0BE34484374A5581D`; `HyperBoostX_Dataset_Aktual.xlsx`: `C7885EE35578ACF5D290EE9D8EC9F2D08178EABD175A9BA8C6DF606B36F3161C`) and signed off all **365/365** technical reference assignments (`305 VERIFIED_NATIVE_IMPLEMENTED`, `60 VERIFIED_LIMITED_WITH_GUARD`, `0` deleted) in [`docs/registry/technical-reference-signoff.json`](registry/technical-reference-signoff.json) & [`docs/TECHNICAL_REFERENCE_365_SIGNOFF.md`](TECHNICAL_REFERENCE_365_SIGNOFF.md), verified by `EmbeddedSdkProvidersTests.OwnerActualDatasetAnd365ReferenceSignoffVerifySha256AndParseCleanly`. |

## Remaining 5 Open Physical / External Environment Blockers

| BlockerId | Category | Owner | Actual Status | Host Evidence Already Collected | Remaining Action & Verification Command |
|---|---|---|---|---|---|
| `BLK-SIGN-001` | `PublisherPending` | Release Owner / Publisher | `PublisherPending (NotSigned — 0 CodeSigning certs on host)` | Verified `Cert:\CurrentUser\My` & `Cert:\LocalMachine\My` empty | Install OV/EV Authenticode cert and run `powershell -File scripts/package.ps1 -CertificateThumbprint <THUMBPRINT>` |
| `BLK-ETW-002` | `PermissionRequired` | QA Engineer / Owner | `PermissionRequired (IsAdministrator=False on build host)` | Non-elevated native DWM FrameLab verified (`23 frames`, `docs/evidence/hardware-matrix-nvidia-rtx3090ti.json`) | Launch real DirectX game + run elevated `hbx.exe frame-timing --capture --pid <GAME_PID> --seconds 10` |
| `BLK-VM-003` | `EnvironmentPending` | Release QA / VM Runner | `EnvironmentPending (No VM hypervisor installed on host)` | Ready-to-run [`scripts/run-vm-qualification.ps1`](../scripts/run-vm-qualification.ps1) + host install `HKCU:\Software\HyperBoostX-v3` preserved | Execute `powershell -File scripts/run-vm-qualification.ps1 -ConfirmDisposableVm` on a clean disposable Windows 10/11 VM |
| `BLK-HW-004` | `HardwareUnavailable` | Hardware QA Matrix | `HardwareUnavailable (NVIDIA+DPI+100% UIA verified; AMD/Intel/Laptop pending physical hardware)` | **NVIDIA RTX 3090 Ti** (`docs/evidence/hardware-matrix-nvidia-rtx3090ti.json`), **Multi-DPI 125/150/200%**, and **UIA screen-reader tree** (**`98/98 = 100.0%`** interactive named, `0` unnamed, `125` focusable, `docs/evidence/dpi-accessibility-uia-audit.json`) | Run `hbx.exe sensors && hbx.exe nvml && hbx.exe adlx` + manual Narrator/NVDA voice check on physical AMD, Intel, and Laptop devices |
| `BLK-SOAK-005` | `EnvironmentPending` | QA Automation | `EnvironmentPending (Harness verified; 24-72h wall-clock run pending)` | Live 30s soak harness verified (`docs/evidence/soak-harness-smoke.json`, 0 failures) | Run `powershell -File scripts/soak-test.ps1 -Hours 24` (up to 72h) on a dedicated Windows test machine |
