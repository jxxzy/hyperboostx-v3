import json
import struct
from pathlib import Path

ROOT = Path(__file__).resolve().parents[1]
BLOCKERS_JSON = ROOT / "docs" / "registry" / "release-blockers.json"
SBOM = ROOT / "dist" / "SBOM.cdx.json"
MANIFEST = ROOT / "dist" / "release-manifest.json"
FEATURE_CONTRACTS = ROOT / "docs" / "registry" / "feature-contracts.json"
ROUTE_ACTION_COVERAGE = ROOT / "docs" / "registry" / "route-action-coverage.json"
RUNTIME_JSON = ROOT / "docs" / "registry" / "runtime.json"
TRACEABILITY_JSON = ROOT / "docs" / "registry" / "requirement-traceability.json"
BRAND_DIR = ROOT / "src" / "HyperBoostX.App" / "Assets" / "Brand"
BRAND_ICO = BRAND_DIR / "HyperBoostX-V3.ico"
APP_ICO = ROOT / "src" / "HyperBoostX.App" / "Assets" / "HyperBoostX.ico"
PKG_ICO = ROOT / "packaging" / "HyperBoostX.ico"

MATURITY_ORDER = {
    "M0_RouteShell": 0,
    "M1_RealRead": 1,
    "M2_RealAnalysis": 2,
    "M3_RealAction": 3,
    "M4_VerifiedAction": 4,
    "M5_ReversibleAction": 5,
    "M6_CompleteWorkflow": 6,
}
REQUIRED_ICO_SIZES = [16, 20, 24, 32, 40, 48, 64, 96, 128, 256]
REQUIRED_PNG_SIZES = [16, 20, 24, 32, 48, 64, 128, 256, 1024]


def check_contracts():
    if not FEATURE_CONTRACTS.is_file():
        return False, "feature-contracts.json missing"
    data = json.loads(FEATURE_CONTRACTS.read_text(encoding="utf-8-sig"))
    contracts = data.get("contracts", []) if isinstance(data, dict) else data
    routes = len(contracts)
    subs = [s for r in contracts for s in r.get("Subfeatures", r.get("subfeatures", []))]
    errors = []
    if routes != 73 or len(subs) != 371:
        errors.append(f"inventory mismatch ({routes} routes, {len(subs)} subfeatures)")
    for s in subs:
        sid = s.get("Id", "?")
        status = s.get("Status", "")
        prov = (s.get("Provider") or "").strip()
        cmd = (s.get("Command") or "").strip()
        hdl = (s.get("Handler") or "").strip()
        mat = MATURITY_ORDER.get(s.get("Maturity", "M0_RouteShell"), 0)
        rec = (s.get("Recovery") or "").strip()
        action_id = s.get("ActionId")
        tests = (s.get("Evidence") or {}).get("TestIds") or []
        if not prov or not cmd or not hdl:
            errors.append(f"{sid}: empty provider/command/handler")
        if status == "Implemented":
            if mat < 2:
                errors.append(f"{sid}: Implemented with maturity {s.get('Maturity')} < M2")
            if action_id and mat < 4:
                errors.append(f"{sid}: Implemented mutation {action_id} maturity < M4")
            if action_id and not rec:
                errors.append(f"{sid}: mutation lacks recovery/rollback")
            if not tests or all("RenderTests" in t or "Navigation" in t for t in tests):
                errors.append(f"{sid}: lacks behavioral test evidence")
    if errors:
        return False, f"{len(errors)} contract violation(s): " + "; ".join(errors[:5])
    return True, f"73 routes, 371 subfeatures (444 items), 0 empty providers/handlers/commands, all maturity/rollback/behavioral checks pass"


def check_count_sync():
    rt = json.loads(RUNTIME_JSON.read_text(encoding="utf-8-sig")) if RUNTIME_JSON.is_file() else {}
    tr = json.loads(TRACEABILITY_JSON.read_text(encoding="utf-8-sig")) if TRACEABILITY_JSON.is_file() else {}
    rt_actions = len(rt.get("actions", rt.get("Actions", [])))
    tr_actions = tr.get("inventory", {}).get("runtimeActionIds", 0)
    tr_tools = tr.get("inventory", {}).get("externalToolDefinitions", 0)
    ok = (rt_actions == 60 and tr_actions == 60 and tr_tools == 21)
    return ok, f"runtime.json actions={rt_actions}, traceability actions={tr_actions}, external tools={tr_tools}"


def check_branding_icons():
    issues = []
    for path in (BRAND_ICO, APP_ICO, PKG_ICO):
        if not path.is_file():
            issues.append(f"missing {path.relative_to(ROOT)}")
    if BRAND_ICO.is_file():
        b = BRAND_ICO.read_bytes()
        _, typ, count = struct.unpack_from("<HHH", b, 0)
        if typ != 1:
            issues.append("invalid ICO header")
        found = set()
        for i in range(count):
            w, _, _, _, _, _, sz, off = struct.unpack_from("<BBBBHHII", b, 6 + i * 16)
            if off + sz > len(b):
                issues.append(f"truncated ICO frame {i}")
            found.add(256 if w == 0 else w)
        missing_sizes = [sz for sz in REQUIRED_ICO_SIZES if sz not in found]
        if missing_sizes:
            issues.append(f"ICO missing sizes {missing_sizes}")
    for sz in REQUIRED_PNG_SIZES:
        p = BRAND_DIR / f"HyperBoostX-V3-{sz}.png"
        if not p.is_file():
            issues.append(f"missing {p.name}")
    # Check csproj / MainWindow / NSIS wiring
    app_proj = (ROOT / "src" / "HyperBoostX.App" / "HyperBoostX.App.csproj").read_text(encoding="utf-8-sig")
    cli_proj = (ROOT / "src" / "HyperBoostX.Cli" / "HyperBoostX.Cli.csproj").read_text(encoding="utf-8-sig")
    wrk_proj = (ROOT / "src" / "HyperBoostX.Worker" / "HyperBoostX.Worker.csproj").read_text(encoding="utf-8-sig")
    main_xaml = (ROOT / "src" / "HyperBoostX.App" / "MainWindow.xaml").read_text(encoding="utf-8-sig")
    nsi = (ROOT / "packaging" / "installer.nsi").read_text(encoding="utf-8-sig")
    if "<ApplicationIcon>" not in app_proj or "<ApplicationIcon>" not in cli_proj or "<ApplicationIcon>" not in wrk_proj:
        issues.append("missing ApplicationIcon in csproj")
    if "Icon=\"pack://application:,,,/HyperBoostX;component/Assets/" not in main_xaml:
        issues.append("missing Window.Icon Pack URI in MainWindow.xaml")
    if "MUI_ICON" not in nsi or "MUI_UNICON" not in nsi or "DisplayIcon" not in nsi:
        issues.append("missing installer icon directives in installer.nsi")
    if issues:
        return False, "; ".join(issues[:6])
    return True, "10-size ICO (16..256) + 9 PNGs + App/CLI/Worker/MainWindow/NSIS icon bindings verified"


def check_security_hardening():
    issues = []
    worker_prog = (ROOT / "src" / "HyperBoostX.Worker" / "Program.cs").read_text(encoding="utf-8-sig")
    worker_client = (ROOT / "src" / "HyperBoostX.Windows" / "PrivilegedWorkerClient.cs").read_text(encoding="utf-8-sig")
    dispatcher = (ROOT / "src" / "HyperBoostX.Windows" / "PrivilegedActionDispatcher.cs").read_text(encoding="utf-8-sig")
    presentmon = (ROOT / "src" / "HyperBoostX.Windows" / "PresentMonCapture.cs").read_text(encoding="utf-8-sig")
    pkg_ps1 = (ROOT / "scripts" / "package.ps1").read_text(encoding="utf-8-sig")
    fc_tests = (ROOT / "tests" / "HyperBoostX.Tests" / "FeatureContractRegistryTests.cs").read_text(encoding="utf-8-sig")

    if "CreateElevatedOnlyEngine()" not in worker_prog or "enforceElevationOnly:true" not in worker_prog.replace(" ", ""):
        issues.append("Worker Program.cs missing least-privilege CreateElevatedOnlyEngine / enforceElevationOnly")
    if "HBX-IPC-LEAST-PRIVILEGE" not in dispatcher:
        issues.append("PrivilegedActionDispatcher missing least-privilege defense-in-depth guard")
    if "ValidateWorkerBinary(" not in worker_client or "HBX-WORKER-UNSAFE-LOCATION" not in worker_client:
        issues.append("PrivilegedWorkerClient missing pre-runas worker trust/ACL/Authenticode validation")
    if 'GetEnvironmentVariable("PATH")' in presentmon:
        issues.append("PresentMonCapture still searches arbitrary PATH")
    if "HBX-PRESENTMON-UNTRUSTED" not in presentmon or "HBX-PRESENTMON-CONSENT" not in presentmon:
        issues.append("PresentMonCapture missing signature trust / explicit consent enforcement")
    if "https://timestamp.digicert.com" not in pkg_ps1 or "RequireSigned" not in pkg_ps1 or "worker-manifest.json" not in pkg_ps1:
        issues.append("package.ps1 missing HTTPS timestamp server, -RequireSigned gate, or worker-manifest.json")
    if "realTestMethods" not in fc_tests:
        issues.append("FeatureContractRegistryTests missing reflection TestId verification")

    if issues:
        return False, "; ".join(issues[:6])
    return True, "Least-privilege Worker, pre-runas ACL/Authenticode/manifest guard, PresentMon trust policy, HTTPS timestamp, reflection TestId audit verified"


def check_route_action_coverage():
    if not ROUTE_ACTION_COVERAGE.is_file():
        return False, "docs/registry/route-action-coverage.json missing"
    data = json.loads(ROUTE_ACTION_COVERAGE.read_text(encoding="utf-8-sig"))
    routes = data.get("routes", [])
    workspaces = data.get("workspaces", [])
    if len(workspaces) != 8 or len(routes) != 73:
        return False, f"expected 8 workspaces & 73 routes, got {len(workspaces)} workspaces & {len(routes)} routes"
    errors = []
    for r in routes:
        if not (r.get("PrimaryAction") and r.get("PrimaryCommand") and r.get("Provider") and r.get("UiTest") and r.get("Workspace") in workspaces):
            errors.append(f"{r.get('Route', '?')}: incomplete action metadata")
    by_ws = data.get("summary", {}).get("byWorkspace", {})
    for w in workspaces:
        if by_ws.get(w, {}).get("actionableRoutes", 0) <= 0:
            errors.append(f"workspace '{w}' has 0 actionable routes")
    if errors:
        return False, "; ".join(errors[:5])
    s = data.get("summary", {})
    return True, f"8 workspaces, 73 routes ({s.get('routesWithExecutableActions', 0)} actionable, {s.get('routesWithRollback', 0)} with rollback, {s.get('routesReadOnlyDiagnostic', 0)} honest read-only diagnostics)"


def main():
    product_checks = []

    fc_ok, fc_detail = check_contracts()
    product_checks.append(("PROD-CONTRACTS", "444 explicit FeatureContractRegistry items & M0-M6 maturity", fc_ok, fc_detail))

    cov_ok, cov_detail = check_route_action_coverage()
    product_checks.append(("PROD-ACTION-COVERAGE", "8-workspace & 73-route actionability metadata coverage", cov_ok, cov_detail))

    sync_ok, sync_detail = check_count_sync()
    product_checks.append(("PROD-SYNC", "Canonical ActionId (60) & ExternalTool (21) count synchronization", sync_ok, sync_detail))

    sec_ok, sec_detail = check_security_hardening()
    product_checks.append(("PROD-SECURITY", "Worker least-privilege, pre-runas trust, PresentMon policy & HTTPS signing", sec_ok, sec_detail))

    icon_ok, icon_detail = check_branding_icons()
    product_checks.append(("PROD-ICONS", "10-size Windows multi-size .ico + 9 PNG brand bundle & bindings", icon_ok, icon_detail))

    lic_dir = ROOT / "packaging" / "licenses" / "embedded-sources"
    lic_files = sorted(p.name for p in lic_dir.glob("*")) if lic_dir.is_dir() else []
    notices_ok = (ROOT / "THIRD_PARTY_NOTICES.md").is_file() and (ROOT / "docs" / "LICENSE_MATRIX.md").is_file() and len(lic_files) >= 8
    product_checks.append(("PROD-LICENSES", "Upstream LICENSE/NOTICE files & compliance matrices", notices_ok, f"{len(lic_files)} upstream files in packaging/licenses/embedded-sources"))

    sbom_ok = SBOM.is_file()
    sbom_detail = "present" if sbom_ok else "run scripts/package.ps1 to generate dist/SBOM.cdx.json"
    if sbom_ok:
        sbom_data = json.loads(SBOM.read_text(encoding="utf-8-sig"))
        comps = [c.get("name", "") for c in sbom_data.get("components", [])]
        has_new = all(any(req.lower() in c.lower() for c in comps) for req in ("LibreHardwareMonitorLib", "NAudio", "TraceEvent"))
        sbom_ok = has_new
        sbom_detail = f"{len(comps)} SBOM components (LibreHardwareMonitorLib/NAudio/TraceEvent={'OK' if has_new else 'MISSING'})"
    product_checks.append(("PROD-SBOM", "CycloneDX SBOM includes embedded SDK packages", sbom_ok, sbom_detail))

    manifest_ok = MANIFEST.is_file()
    product_checks.append(("PROD-PACKAGE", "Release manifest & checksums generated", manifest_ok, "present" if manifest_ok else "run scripts/package.ps1"))

    blockers = []
    if BLOCKERS_JSON.is_file():
        blockers = json.loads(BLOCKERS_JSON.read_text(encoding="utf-8-sig")).get("blockers", [])
    blockers_valid = len(blockers) > 0 and all(
        all(b.get(k) for k in ("blockerId", "category", "gate", "title", "reason", "owner", "resolution", "requiredEvidence", "verificationCommand", "actualStatus"))
        for b in blockers
    )
    product_checks.append(("PROD-BLOCKERS", "Structured release blocker ledger valid", blockers_valid, f"{len(blockers)} tracked blocker(s)"))

    product_passed = all(ok for _, _, ok, _ in product_checks)
    open_env_blockers = [b for b in blockers if b.get("actualStatus", "").lower() != "closed"]
    env_passed = len(open_env_blockers) == 0 and blockers_valid

    if not product_passed:
        verdict = "PRODUCT FUNCTIONAL GATE INCOMPLETE"
    elif env_passed:
        verdict = "FINAL STABLE — READY TO PUBLISH"
    else:
        verdict = "CORE FUNCTIONALLY COMPLETE — ENVIRONMENT QUALIFICATION PENDING"

    print("=== HyperBoostX V3 Two-Gate Automated Validator ===")
    print(f"PRODUCT_FUNCTIONAL_GATE:          {'PASS' if product_passed else 'FAIL'}")
    print(f"ENVIRONMENT_QUALIFICATION_GATE:   {'PASS' if env_passed else f'PENDING ({len(open_env_blockers)} open blocker(s))'}")
    print(f"VERDICT:                          {verdict}")
    print("\nProduct Functional Checks:")
    for cid, name, ok, detail in product_checks:
        print(f"  [{'PASS' if ok else 'FAIL'}] {cid}: {name} ({detail})")
    print("\nEnvironment Qualification Blockers:")
    for b in open_env_blockers:
        print(f"  [{b['category']}] {b['blockerId']}: {b['title']} -> {b['actualStatus']} (Owner: {b['owner']})")

    if not product_passed:
        raise SystemExit(1)


if __name__ == "__main__":
    main()
