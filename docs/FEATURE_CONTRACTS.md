# Feature contract inventory

`HyperBoostX.App.FeatureContractRegistry` is the canonical, machine-readable contract layer between the 73-route navigation catalog (`src/HyperBoostX.App/Assets/navigation.json`), the 69 registered reversible `ActionId`s (`docs/registry/runtime.json`: 60 current-user + 9 elevated-only Worker actions), the 61 allowlisted PowerShell 5.1 backend scripts (`docs/registry/script-backend-manifest.json`), and verified behavioral tests.

## Canonical export & enforcement

- Machine-readable snapshots:
  - `docs/registry/feature-contracts.json` (verified byte-for-byte against `FeatureContractRegistry.ExportJson()` by `FeatureContractRegistryTests.ExportedFeatureContractsJsonMatchesLiveRegistry`)
  - `docs/registry/route-action-coverage.json` (8 action-only Primary Workspace routes + 40 actionable / 33 submodule classification)
  - `docs/registry/read-only-route-remediation.json` (73-route disposition: 40 `ACTIONABLE`, 27 `DIAGNOSTIC_SUBMODULE`, 1 `OFFICIAL_HANDOFF`, 5 `EXTERNAL_QUALIFICATION`)
  - `docs/registry/action-rollback-coverage.json` (40/40 actionable routes with rollback: 35 `ActionEngine` + 5 `LocalStateUndo`, 0 zero-rollback routes)
- Coverage: **73 unique routes** + **371 subfeatures** = **444 navigation items**.
- Every subfeature explicitly declares:
  - Concrete `Provider` (Windows API / native provider class — never `null` or surface-only placeholder)
  - Exact `Command` verified via reflection against `ShellViewModel`
  - Concrete `Handler` method
  - Exact `ActionId` (verified against `Runtime.Engine.Actions` when mutating; `null` when read-only)
  - Granular `CapabilityStatus` (`EmbeddedNativeReady`, `EmbeddedReadOnly`, `EmbeddedWithRollback`, `EvidenceImporterReady`, `HandoffOnly`, `PermissionRequired`, `HardwareUnavailable`, `Unsigned`, etc.)
  - Behavioral `TestIds` (rendering or navigation smoke alone never promotes a subfeature to `Implemented`)
  - Explicit `Limitation` and `Recovery` behavior

## Conservation rule

- All **12 Limited routes** (`Activity & Notifications`, `Advanced Tweaks`, `CPU Turbo Diagnostics`, `Hardware Tuner`, `FPS & Frame Time`, `Hardware Vendor Center`, `Windows Services`, `Scheduled Tasks`, `Debloat Center`, `Windows Update`, `Repair & Troubleshooting`, `Trust Center`) remain `FeatureSupport.Limited` and return non-empty `GapsFor(routeName)`.
- `scripts/generate_traceability.py` consumes `docs/registry/feature-contracts.json` directly so `docs/registry/requirement-traceability.json` and `docs/MENU_AUDIT_AND_DEDUP_MATRIX.md` stay synchronized with runtime truth.
