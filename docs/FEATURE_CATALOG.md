# HyperBoostX V3 feature catalog

The authoritative route list is embedded in `src/HyperBoostX.App/Assets/navigation.json` and validated at runtime for 73 unique routes. Each route has a conservative `FeatureContract` in `FeatureContractRegistry` with subfeature IDs, provider surface, command intent, permission scope, evidence path, recovery text, and current support status.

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

`Implemented` is valid only when the claimed subfeatures have a real provider, UI control, command/ActionId, availability/error state, test, evidence, and recovery behavior when mutation is involved. Route rendering alone never promotes a route.

Current status remains **61 Implemented / 12 Limited**. The 12 Limited routes and their known gaps are tracked in `docs/MENU_AUDIT_AND_DEDUP_MATRIX.md`, `docs/FEATURE_ACCEPTANCE_MATRIX.md`, and `docs/TRACEABILITY_GAP_CLASSIFICATION.md`.
