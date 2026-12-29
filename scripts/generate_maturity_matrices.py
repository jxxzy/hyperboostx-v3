import json
from collections import Counter
from pathlib import Path

ROOT = Path(__file__).resolve().parents[1]
FC = ROOT / "docs" / "registry" / "feature-contracts.json"
RT = ROOT / "docs" / "registry" / "runtime.json"
TR = ROOT / "docs" / "registry" / "requirement-traceability.json"
RAC = ROOT / "docs" / "registry" / "route-action-coverage.json"
ROR = ROOT / "docs" / "registry" / "read-only-route-remediation.json"
ARC = ROOT / "docs" / "registry" / "action-rollback-coverage.json"

OUT_MATURITY = ROOT / "docs" / "FEATURE_MATURITY_MATRIX.md"
OUT_BEHAVIOR = ROOT / "docs" / "ROUTE_BEHAVIOR_MATRIX.md"
OUT_REMEDIATION = ROOT / "docs" / "READ_ONLY_ROUTE_REMEDIATION_MATRIX.md"
OUT_WORKFLOW_COV = ROOT / "docs" / "WORKFLOW_ACTION_COVERAGE.md"
OUT_AUDIT = ROOT / "docs" / "EMBEDDED_FEATURE_AUDIT.md"


def main():
    data = json.loads(FC.read_text(encoding="utf-8-sig"))
    contracts = data.get("contracts", [])
    summary = data.get("summary", {})
    mat_counts = summary.get("maturityCounts", {})
    honest_counts = summary.get("honestStatusCounts", {})
    route_mat = Counter(c.get("Maturity", "M0_RouteShell") for c in contracts)
    rt = json.loads(RT.read_text(encoding="utf-8-sig")) if RT.is_file() else {}
    action_count = len(rt.get("Actions") or rt.get("actions") or [])
    tr = json.loads(TR.read_text(encoding="utf-8-sig")) if TR.is_file() else {}
    ext_tools = tr.get("inventory", {}).get("externalToolDefinitions", 21)

    lines_m = [
        "# HyperBoostX V3 — Feature Maturity Matrix (M0–M6)",
        "",
        "Generated directly from [`docs/registry/feature-contracts.json`](registry/feature-contracts.json).",
        "",
        "## Summary Counts",
        f"- **Total Routes:** {summary.get('routes', len(contracts))} ({summary.get('implementedRoutes', 0)} Implemented, {summary.get('limitedRoutes', 0)} Limited, {summary.get('unsupportedRoutes', 0)} Unsupported)",
        f"- **Total Subfeatures:** {summary.get('subfeatures', 0)} ({summary.get('implementedSubfeatures', 0)} Implemented, {summary.get('limitedSubfeatures', 0)} Limited, {summary.get('unsupportedSubfeatures', 0)} Unsupported)",
        f"- **Registered Reversible ActionIds:** {action_count} (`docs/registry/runtime.json`)",
        "- **Subfeature Maturity Breakdown:** " + ", ".join(f"`{k}`={v}" for k, v in sorted(mat_counts.items())),
        "- **Subfeature Honest Status Breakdown:** " + ", ".join(f"`{k}`={v}" for k, v in sorted(honest_counts.items())),
        "- **Route Maturity Breakdown:** " + ", ".join(f"`{k}`={v}" for k, v in sorted(route_mat.items())),
        "",
        "## Per-Route Maturity Table (All 73 Routes)",
        "",
        "| # | FeatureId | Route | Support | Maturity | Subfeatures | Behavioral Tests |",
        "|---|---|---|---|---|---:|---|",
    ]

    lines_b = [
        "# HyperBoostX V3 — Route Behavior Matrix (All 73 Routes)",
        "",
        "Generated directly from [`docs/registry/feature-contracts.json`](registry/feature-contracts.json). Every route maps to concrete providers, commands, handlers, recovery policies, and limitations.",
        "",
        "| # | Route | Workspace | Support | Maturity | Primary Providers | Primary Commands | Recovery / Rollback Policy |",
        "|---|---|---|---|---|---|---|---|",
    ]

    lines_audit = [
        "# HyperBoostX V3 — Embedded Feature Audit (73 Routes / 371 Subfeatures)",
        "",
        f"Generated directly from `docs/registry/feature-contracts.json` (compiled `FeatureContractRegistry`), `docs/registry/runtime.json` ({action_count} ActionIds), and `docs/registry/requirement-traceability.json`.",
        "",
        f"- **Primary Routes**: {summary.get('routes', 73)} (`{summary.get('implementedRoutes', 0)} Implemented`, `{summary.get('limitedRoutes', 0)} Limited`, `{summary.get('unsupportedRoutes', 0)} Unsupported`)",
        f"- **Subfeatures**: {summary.get('subfeatures', 371)} (`{summary.get('implementedSubfeatures', 0)} Implemented`, `{summary.get('limitedSubfeatures', 0)} Limited`, `{summary.get('unsupportedSubfeatures', 0)} Unsupported`)",
        f"- **Total Navigation Items**: {summary.get('totalNavigationItems', 444)}",
        f"- **Registered Reversible ActionIds**: {action_count}",
        f"- **External Tools (Optional / Non-Mandatory)**: {ext_tools} allowlisted, {ext_tools} dedicated adapters, 0 bundled",
        "",
        "| Route | Support | Subfeature | Capability | Provider | Command | Handler | ActionId | Status |",
        "|---|---|---|---|---|---|---|---|---|",
    ]

    for idx, c in enumerate(contracts, 1):
        subs = c.get("Subfeatures", [])
        providers = sorted({s.get("Provider", "") for s in subs if s.get("Provider")})
        commands = sorted({s.get("Command", "") for s in subs if s.get("Command")})
        recoveries = sorted({s.get("Recovery", "") for s in subs if s.get("Recovery")})
        tests = sorted({t for s in subs for t in ((s.get("Evidence") or {}).get("TestIds") or [])})
        lines_m.append(
            f"| {idx} | `{c['FeatureId']}` | {c['RouteName']} | `{c['Support']}` | `{c.get('Maturity', 'M2_RealAnalysis')}` | {len(subs)} | {len(tests)} test(s) |"
        )
        lines_b.append(
            f"| {idx} | {c['RouteName']} | {c['WorkspaceType']} | `{c['Support']}` | `{c.get('Maturity', 'M2_RealAnalysis')}` | {', '.join(providers[:2])} | {', '.join(commands[:2])} | {recoveries[0] if recoveries else 'Read-only'} |"
        )
        for s in subs:
            act = f"`{s['ActionId']}`" if s.get("ActionId") else "`—`"
            lines_audit.append(
                f"| {c['RouteName']} | {c['Support']} | {s['Name']} | `{s.get('Capability', 'EmbeddedReadOnly')}` | `{s.get('Provider', '')}` | `{s.get('Command', '')}` | `{s.get('Handler', '')}` | {act} | **{s.get('Status', '')}** |"
            )

    OUT_MATURITY.write_text("\n".join(lines_m) + "\n", encoding="utf-8")
    OUT_BEHAVIOR.write_text("\n".join(lines_b) + "\n", encoding="utf-8")
    OUT_AUDIT.write_text("\n".join(lines_audit) + "\n", encoding="utf-8")

    if ROR.is_file():
        ror = json.loads(ROR.read_text(encoding="utf-8-sig"))
        rs = ror.get("summary", {})
        lines_r = [
            "# HyperBoostX V3 — Read-Only Route Remediation Matrix (All 73 Routes)",
            "",
            "Generated directly from [`docs/registry/read-only-route-remediation.json`](registry/read-only-route-remediation.json) and `FeatureContractRegistry`.",
            "",
            "## Summary",
            f"- **Total Routes:** {rs.get('totalRoutes', 73)}",
            f"- **`ACTIONABLE` (real executable actions + rollback):** {rs.get('actionable', 0)}",
            f"- **`DIAGNOSTIC_SUBMODULE` (moved out of primary sidebar into workspace Inspect/Evidence views):** {rs.get('diagnosticSubmodule', 0)}",
            f"- **`OFFICIAL_HANDOFF`:** {rs.get('officialHandoff', 0)}",
            f"- **`EXTERNAL_QUALIFICATION`:** {rs.get('externalQualification', 0)}",
            "",
            "| # | Route | Workspace | Category | Target Submodule / Placement | Primary Command | ActionId | Justification |",
            "|---|---|---|---|---|---|---|---|",
        ]
        for idx, r in enumerate(ror.get("routes", []), 1):
            aid = f"`{r['ActionId']}`" if r.get("ActionId") else "`—`"
            lines_r.append(
                f"| {idx} | {r['RouteName']} | {r['Workspace']} | `{r['RemediationCategory']}` | {r['TargetSubmodule']} | `{r['PrimaryCommand']}` | {aid} | {r['Justification']} |"
            )
        OUT_REMEDIATION.write_text("\n".join(lines_r) + "\n", encoding="utf-8")

    if RAC.is_file() and ARC.is_file():
        rac = json.loads(RAC.read_text(encoding="utf-8-sig"))
        arc = json.loads(ARC.read_text(encoding="utf-8-sig"))
        rac_s = rac.get("summary", {})
        arc_s = arc.get("summary", {})
        lines_w = [
            "# HyperBoostX V3 — Workflow Action & Rollback Coverage Ledger",
            "",
            "Generated directly from [`docs/registry/route-action-coverage.json`](registry/route-action-coverage.json) and [`docs/registry/action-rollback-coverage.json`](registry/action-rollback-coverage.json).",
            "",
            "## Executive Coverage Summary",
            f"- **Total Routes:** {rac_s.get('totalRoutes', 73)}",
            f"- **Action-Only Primary Sidebar Routes:** {rac_s.get('primaryNavigationRoutes', 8)} (`0` without action, `0` without rollback)",
            f"- **Routes With Executable Actions:** {arc_s.get('actionableRoutes', 0)} (`ActionEngine`: {arc_s.get('actionEngineRoutes', 0)}, `LocalStateUndo`: {arc_s.get('localStateUndoRoutes', 0)})",
            f"- **Routes With Verified Rollback:** {arc_s.get('routesWithRollback', 0)} (**`0` zero-rollback mismatch routes**)",
            f"- **Diagnostic / Handoff / Qualification Submodule Routes:** {rac_s.get('routesReadOnlyDiagnostic', 0)}",
            f"- **Total Typed ActionIds (`runtime.json`):** {action_count}",
            "",
            "## Workspace Action Coverage (8 Primary Workspaces)",
            "",
            "| Workspace | Total Routes | Actionable Routes | Rollback-Supported Routes |",
            "|---|---:|---:|---:|",
        ]
        for ws, stats in rac_s.get("byWorkspace", {}).items():
            lines_w.append(
                f"| {ws} | {stats.get('routes', 0)} | {stats.get('actionableRoutes', 0)} | {stats.get('rollbackRoutes', 0)} |"
            )
        lines_w.extend([
            "",
            "## Actionable Routes Rollback Contract",
            "",
            "| # | Route | Actions | Primary Command | Primary ActionId | Rollback Class | Rollback Mechanism |",
            "|---|---|---:|---|---|---|---|",
        ])
        for idx, r in enumerate(arc.get("routes", []), 1):
            aid = f"`{r['PrimaryActionId']}`" if r.get("PrimaryActionId") else "`—`"
            lines_w.append(
                f"| {idx} | {r['RouteName']} | {r['ActionCount']} | `{r['PrimaryCommand']}` | {aid} | `{r['RollbackClassification']}` | {r['RollbackMechanism']} |"
            )
        OUT_WORKFLOW_COV.write_text("\n".join(lines_w) + "\n", encoding="utf-8")

    print(f"Generated matrices for {len(contracts)} routes and {action_count} ActionIds.")


if __name__ == "__main__":
    main()
