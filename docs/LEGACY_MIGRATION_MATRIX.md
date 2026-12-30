# Legacy migration matrix

## Canonical sources

| Source | Repository/tag | Destination | History |
|---|---|---|---|
| Legacy main snapshot | `jxxzy/HyperBoostX` `main` | `legacy/original-main/` | Imported with non-squashed subtree history |
| Legacy V1 | `v1.0.0` | `legacy/v1/` | Preserved subtree commit |
| Legacy V1.1 | `v1.1.0` | `legacy/v1.1/` | Preserved subtree commit |
| Legacy V1.2 | `v1.2.0` | `legacy/v1.2/` | Preserved subtree commit |
| Legacy V1.3 | `v1.3.0` | `legacy/v1.3/` | Preserved subtree commit |
| Legacy V2 | `v2.0.0` | `legacy/v2.0/` | Preserved subtree commit |
| Legacy V2.10 | `v2.10.0` | `legacy/v2.10/` | Preserved subtree commit |

## Disposition rules

Legacy source is reference/provenance material and is not loaded by the V3 runtime. A legacy capability is promoted only through a V3 vertical slice:

`legacy source → V3 FeatureContract → typed provider/service → UI command → ActionEngine/worker when needed → verification/recovery → tests/evidence`

| Legacy category | V3 disposition |
|---|---|
| Safe current-user preference | Reimplemented through registered reversible ActionId and ActionEngine |
| BIOS/overclock/voltage/fan/firmware | Diagnostic capability report or official handoff; no generic mutation |
| Bulk uninstall | Classification, exclusion, preview, and Windows Installed Apps handoff |
| Driver installer/update | Inventory, health evidence, and official vendor link; no untrusted auto-install |
| Critical service/task disable | Protected-target policy and blocked mutation |
| SFC/DISM | Fixed System32 allowlist, consent, timeout, output/exit evidence, and worker boundary |
| Camera/face tracking | Device/privacy diagnostics; no silent capture or tracking |
| Unsupported provider/hardware | Explicit `Unavailable`, `Unsupported`, `License Required`, or `Blocked External` state |

## Audit counts

- Legacy action registry: 606 entries (`540 IMPLEMENTED_VERIFIED`, `66 PARTIAL_VERIFIED` in the current registry evidence).
- V3 navigation: 73 unique routes (`61 Implemented`, `12 Limited`, `0 Unsupported`; 8 action-only primary workspaces, 42 actionable routes with rollback, 31 diagnostic/handoff/qualification submodules).
- Current typed ActionIds: **70** (`61` current-user + `9` elevated-only Worker actions; plus `61/61` mapped allowlisted PS1 backend scripts).
- Legacy snapshot tree: 2,451 tracked files under `legacy/original-main/`.

These counts are inventory/evidence references; they do not imply every legacy behavior is safe or fully reimplemented.
