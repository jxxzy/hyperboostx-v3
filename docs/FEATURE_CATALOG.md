# HyperBoostX V3 feature catalog

The authoritative route list is embedded in `src/HyperBoostX.App/Assets/navigation.json` and validated at runtime for **73 unique routes** and **371 subfeatures** (**444 navigation items**). Each route and subfeature has an explicit `FeatureContract` / `SubfeatureContract` in `FeatureContractRegistry` (exported to `docs/registry/feature-contracts.json`) with concrete provider, `ShellViewModel` command, handler, optional registered `ActionId` (out of **37**), behavioral test IDs, capability status, limitation, and recovery policy.

## Route groups

| Group | Routes | Contract source |
|---|---:|---|
| Command Center | 5 | `navigation.json` / `FeatureContractRegistry` |
| AI Intelligence | 3 | `navigation.json` / `FeatureContractRegistry` |
| Optimization | 8 | `navigation.json` / `FeatureContractRegistry` |
| Gaming | 7 | `navigation.json` / `FeatureContractRegistry` |
| Hardware | 10 | `navigation.json` / `FeatureContractRegistry` |
| Windows | 10 | `navigation.json` / `FeatureContractRegistry` |
| Storage | 4 | `navigation.json` / `FeatureContractRegistry` |
| Network | 3 | `navigation.json` / `FeatureContractRegistry` |
| Creator | 3 | `navigation.json` / `FeatureContractRegistry` |
| Privacy & Security | 4 | `navigation.json` / `FeatureContractRegistry` |
| Automation | 2 | `navigation.json` / `FeatureContractRegistry` |
| Backup & Recovery | 3 | `navigation.json` / `FeatureContractRegistry` |
| Reports & Tests | 7 | `navigation.json` / `FeatureContractRegistry` |
| Tools & Settings | 7 | `navigation.json` / `FeatureContractRegistry` |

## Completion rule

`Implemented` is valid only when the claimed subfeatures have a concrete provider, UI control, command/ActionId, availability/error state, behavioral test, evidence, and recovery behavior when mutation is involved. Route rendering alone never promotes a route or subfeature.

Current route status remains **61 Implemented / 12 Limited / 0 Unsupported**. See `docs/EMBEDDED_FEATURE_AUDIT.md`, `docs/MENU_AUDIT_AND_DEDUP_MATRIX.md`, `docs/FEATURE_ACCEPTANCE_MATRIX.md`, and `docs/TRACEABILITY_GAP_CLASSIFICATION.md` for full granular evidence and remaining gaps.
