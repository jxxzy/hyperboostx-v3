# HyperBoostX Legacy Source Provenance (V1.0.0 – V2.10.0)

Verified directly against local Git repository `G:\BOOSTER BY MR.4NONY` (`https://github.com/jxxzy/HyperBoostX.git`).

## Verified Legacy Tag Commit SHAs

| Tag | Verified Commit SHA (`^{commit}`) |
|---|---|
| `v1.0.0` | `da1042118ff3616ce9041a79b39b0b2af4df0dd2` |
| `v1.1.0` | `2c797bfbdf94d241850e893231bee5111d264b7b` |
| `v1.2.0` | `e7eb1cf85c3a9cd75e6d5809670155564af434eb` |
| `v1.3.0` | `85cc16010861f7ee68238825276fe91836ad6edd` |
| `v2.0.0` | `c30464639b8e5116f18a7a0aa09c9abf1c056a88` |
| `v2.10.0` | `cfc4fe685f72f9c909772c88cfc32b8beae33703` |

## Action Map Reconciliation (`v2.10.0` Tag vs V3 `legacy-parity.json`)

- **`v2.10.0` tag menus**: 72
- **`v2.10.0` tag unique action IDs**: 596
- **V3 `docs/registry/legacy-parity.json` entries**: 606
- **Exact ID matches**: 590
- **Tag-only IDs (6)**: `Default.apply.3`, `Default.export.5`, `Default.preview.2`, `Default.primary.1`, `Default.refresh.6`, `Default.restore.4`
- **V3-inventory-only IDs (16)**: `ActionHistory.apply.3`, `ActionHistory.export.5`, `ActionHistory.preview.2`, `ActionHistory.primary.1`, `ActionHistory.refresh.6`, `ActionHistory.restore.4`, `HardwareVendorCenter.apply.3`, `HardwareVendorCenter.audit.9`, `HardwareVendorCenter.export.5`, `HardwareVendorCenter.help.10`, `HardwareVendorCenter.log.7`, `HardwareVendorCenter.preview.2`, `HardwareVendorCenter.primary.1`, `HardwareVendorCenter.readiness.8`, `HardwareVendorCenter.refresh.6`, `HardwareVendorCenter.restore.4`

## Verified Legacy Implementation Files (`v2.10.0`)

- Python Flask API modules (`app/api/*.py`): **20**
- Python service modules (`app/services/**/*.py`): **23**
- Legacy WPF/XAML/C# files (`wpf/**/*`): **160**

### Key Legacy Python API Modules Audited

- `app/api/__init__.py`
- `app/api/boost.py`
- `app/api/booster.py`
- `app/api/contract_v21.py`
- `app/api/drivers.py`
- `app/api/hardware.py`
- `app/api/health.py`
- `app/api/jobs.py`
- `app/api/middleware.py`
- `app/api/monitoring.py`
- `app/api/network.py`
- `app/api/product_v14.py`
- `app/api/real_features_v210.py`
- `app/api/repair.py`
- `app/api/reports.py`
- `app/api/startup.py`
- `app/api/system_info.py`
- `app/api/system_reality_guard.py`
- `app/api/tweaks.py`
- `app/api/websocket.py`
