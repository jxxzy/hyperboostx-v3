# Feature contract inventory

`HyperBoostX.App.FeatureContractRegistry` is the canonical, machine-readable contract layer between the 73-route navigation catalog (`src/HyperBoostX.App/Assets/navigation.json`), the 70 registered reversible `ActionId`s (`docs/registry/runtime.json`: 61 current-user + 9 elevated-only Worker actions), the 61 allowlisted PowerShell 5.1 backend scripts (`docs/registry/script-backend-manifest.json`, mapped 61/61 in `docs/registry/script-feature-matrix.json`), and verified behavioral tests.

## Canonical export & enforcement

- Machine-readable snapshots:
  - `docs/registry/feature-contracts.json` (verified byte-for-byte against `FeatureContractRegistry.ExportJson()` by `FeatureContractRegistryTests.ExportedFeatureContractsJsonMatchesLiveRegistry`)
  - `docs/registry/route-action-coverage.json` (8 action-only Primary Workspace routes + 42 actionable / 31 submodule classification)
  - `docs/registry/read-only-route-remediation.json` (73-route disposition: 42 `ACTIONABLE`, 27 `DIAGNOSTIC_SUBMODULE`, 1 `OFFICIAL_HANDOFF`, 3 `EXTERNAL_QUALIFICATION`)
  - `docs/registry/action-rollback-coverage.json` (42/42 actionable routes with rollback: 37 `ActionEngine` + 5 `LocalStateUndo`, 0 zero-rollback routes)
  - `docs/registry/script-feature-matrix.json` (61/61 PS1 scripts mapped to Route/Command/UI Button/Provider/`[Fact] TestId`/Evidence/Rollback)
  - `docs/registry/limited-subfeature-closure.json` (62/62 Limited subfeatures honestly closed: 31 `Diagnostic Submodule`, 16 `External Qualification`, 9 `Reversible Workflow`, 5 `Official Handoff`, 1 `NotImplemented_ByDesign_BYOKOnly`)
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
