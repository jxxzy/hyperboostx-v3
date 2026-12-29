import json
from collections import Counter
from pathlib import Path

ROOT = Path(__file__).resolve().parents[1]
FC = ROOT / "docs" / "registry" / "feature-contracts.json"
OUT_MATURITY = ROOT / "docs" / "FEATURE_MATURITY_MATRIX.md"
OUT_BEHAVIOR = ROOT / "docs" / "ROUTE_BEHAVIOR_MATRIX.md"


def main():
    data = json.loads(FC.read_text(encoding="utf-8-sig"))
    contracts = data.get("contracts", [])
    summary = data.get("summary", {})
    mat_counts = summary.get("maturityCounts", {})
    route_mat = Counter(c.get("Maturity", "M0_RouteShell") for c in contracts)

    lines_m = [
        "# HyperBoostX V3 — Feature Maturity Matrix (M0–M6)",
        "",
        "Generated directly from [`docs/registry/feature-contracts.json`](registry/feature-contracts.json).",
        "",
        "## Summary Counts",
        f"- **Total Routes:** {summary.get('routes', len(contracts))} ({summary.get('implementedRoutes', 0)} Implemented, {summary.get('limitedRoutes', 0)} Limited, {summary.get('unsupportedRoutes', 0)} Unsupported)",
        f"- **Total Subfeatures:** {summary.get('subfeatures', 0)} ({summary.get('implementedSubfeatures', 0)} Implemented, {summary.get('limitedSubfeatures', 0)} Limited)",
        "- **Subfeature Maturity Breakdown:** " + ", ".join(f"`{k}`={v}" for k, v in sorted(mat_counts.items())),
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

    OUT_MATURITY.write_text("\n".join(lines_m) + "\n", encoding="utf-8")
    OUT_BEHAVIOR.write_text("\n".join(lines_b) + "\n", encoding="utf-8")
    print(f"Generated {OUT_MATURITY.name} and {OUT_BEHAVIOR.name} for {len(contracts)} routes.")


if __name__ == "__main__":
    main()
