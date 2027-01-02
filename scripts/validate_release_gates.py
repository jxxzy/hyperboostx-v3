import hashlib
import json
import re
import struct
import subprocess
import sys
from datetime import datetime, timezone
from pathlib import Path
from release_provenance import check_candidate, load_json, sha256
import verify_closure_evidence as closure_verifier

ROOT = Path(__file__).resolve().parents[1]
BLOCKERS_JSON = ROOT / "docs" / "registry" / "release-blockers.json"
SBOM = ROOT / "dist" / "SBOM.cdx.json"
MANIFEST = ROOT / "dist" / "release-manifest.json"
FEATURE_CONTRACTS = ROOT / "docs" / "registry" / "feature-contracts.json"
ROUTE_FEATURE_CONTRACT = ROOT / "docs" / "registry" / "route-feature-contract.json"
ROUTE_ACTION_COVERAGE = ROOT / "docs" / "registry" / "route-action-coverage.json"
READ_ONLY_REMEDIATION = ROOT / "docs" / "registry" / "read-only-route-remediation.json"
ACTION_ROLLBACK_COVERAGE = ROOT / "docs" / "registry" / "action-rollback-coverage.json"
SCRIPT_MANIFEST = ROOT / "docs" / "registry" / "script-backend-manifest.json"
SCRIPT_FEATURE_MATRIX = ROOT / "docs" / "registry" / "script-feature-matrix.json"
LIMITED_CLOSURE = ROOT / "docs" / "registry" / "limited-subfeature-closure.json"
UI_ACTION_COVERAGE = ROOT / "docs" / "registry" / "ui-action-coverage.json"
LIGHTWEIGHT_PERF = ROOT / "docs" / "evidence" / "lightweight-performance.json"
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
    ok = (rt_actions == 114 and tr_actions == 114 and tr_tools == 21)
    return ok, f"runtime.json actions={rt_actions}, traceability actions={tr_actions}, external tools={tr_tools}"


def check_route_domain_contract():
    if not ROUTE_FEATURE_CONTRACT.is_file() or not ROUTE_ACTION_COVERAGE.is_file() or not RUNTIME_JSON.is_file():
        return False, "route-feature-contract, route-action-coverage, or runtime registry missing"
    contract = json.loads(ROUTE_FEATURE_CONTRACT.read_text(encoding="utf-8-sig"))
    coverage = json.loads(ROUTE_ACTION_COVERAGE.read_text(encoding="utf-8-sig"))
    runtime = json.loads(RUNTIME_JSON.read_text(encoding="utf-8-sig"))
    routes = contract.get("routes", [])
    by_name = {r.get("routeName"): r for r in routes}
    action_ids = {a["Id"] for a in runtime.get("Actions", [])}
    errors = []
    if len(routes) != 73 or len(by_name) != 73 or contract.get("routeActionSpecCount") != 73:
        errors.append("expected 73 distinct explicitly audited routes")
    domains = {}
    for row in coverage.get("routes", []):
        name = row.get("RouteName")
        audited = by_name.get(name)
        if audited is None:
            errors.append(f"{name}: route action audit missing")
            continue
        action_id = audited.get("primaryActionId") or ""
        scope = audited.get("actionScope")
        if action_id != row.get("PrimaryActionId"):
            errors.append(f"{name}: declared/covered primary ActionId mismatch")
        if action_id not in action_ids and not action_id.startswith(("local.", "diagnostic.")):
            errors.append(f"{name}: no registered provider for {action_id}")
        if scope not in {"SCOPED_SUBFEATURE", "LOCAL_STATE", "DIAGNOSTIC_EVIDENCE"}:
            errors.append(f"{name}: missing honest primary-action scope")
        if not audited.get("actionDomain") or not audited.get("actionLimitation"):
            errors.append(f"{name}: missing domain or limitation")
        if not audited.get("provider") or not audited.get("handler"):
            errors.append(f"{name}: missing provider/handler")
        if scope in {"SCOPED_SUBFEATURE", "LOCAL_STATE"} and not (audited.get("supportsVerification") and audited.get("supportsRollback")):
            errors.append(f"{name}: mutation lacks read-back or rollback")
        if scope == "DIAGNOSTIC_EVIDENCE" and audited.get("evidenceExportCommand") != "ExportCurrentRouteEvidenceCommand":
            errors.append(f"{name}: diagnostic lacks evidence export")
        if len(audited.get("sharedActionRoutes", [])) > 1 and not audited.get("sharedActionJustification"):
            errors.append(f"{name}: duplicate ActionId lacks shared-scope justification")
        if action_id in domains and domains[action_id] != audited.get("actionDomain"):
            errors.append(f"{name}: duplicate ActionId crosses domains")
        domains[action_id] = audited.get("actionDomain")
    if errors:
        return False, f"{len(errors)} route-domain violation(s): " + "; ".join(errors[:5])
    return True, "73/73 explicit route-action audits; scoped actions, provider IDs, diagnostic export, and shared-domain reuse validated"


def check_fresh_release_verification():
    uat_path = ROOT / "docs" / "evidence" / "uat-full-report.json"
    if not all(path.is_file() for path in (MANIFEST, UI_ACTION_COVERAGE, uat_path)):
        return False, "release manifest or full UI/UAT action evidence missing"
    try:
        manifest = load_json(MANIFEST)
        ui = load_json(UI_ACTION_COVERAGE)
        uat = load_json(uat_path)
        head = subprocess.check_output(["git", "rev-parse", "HEAD"], cwd=ROOT, text=True, timeout=5).strip()
        reasons = check_candidate(ROOT, head, manifest, ui, uat)
    except (OSError, ValueError, KeyError, TypeError, AttributeError, subprocess.CalledProcessError, subprocess.TimeoutExpired) as exc:
        return False, f"cannot validate release provenance: {type(exc).__name__}"
    # A dirty source tree always requires a fresh build and UI qualification, even
    # when the commit hash happens to match a previously packaged source.
    try:
        dirty_lines = subprocess.check_output(
            ["git", "status", "--porcelain", "--untracked-files=all", "--", "src", "tests", "docs/registry", "scripts", "packaging"],
            cwd=ROOT, text=True, timeout=5).splitlines()
        # This single tracked JSON is a generated observation from the strict
        # smoke itself. Its bytes are independently validated above.
        dirty = [line for line in dirty_lines if not (
            line[3:].replace("\\", "/") == "docs/registry/ui-action-coverage.json" or
            "/__pycache__/" in "/" + line[3:].replace("\\", "/") or
            line[3:].endswith(".pyc")
        )]
        if dirty:
            reasons.append("implementation, tests, or canonical registries have uncommitted changes")
    except (OSError, subprocess.CalledProcessError, subprocess.TimeoutExpired):
        reasons.append("cannot inspect current source changes")
    if reasons:
        return False, "; ".join(reasons)
    return True, "artifact/payload hashes and strict UI/UAT evidence match this clean package and commit"


def check_environment_qualification(head: str, blockers: list[dict]) -> tuple[bool, str]:
    required = ("BLK-SIGN-001", "BLK-ETW-002", "BLK-VM-003", "BLK-HW-004", "BLK-SOAK-005")
    ledger = {b.get("blockerId"): b for b in blockers}
    if any(ledger.get(bid, {}).get("actualStatus") != "Closed" for bid in required):
        return False, "five required blockers are not all Closed in the registry"
    closure_path = ROOT / "evidence" / "closure-manifest.json"
    sums_path = ROOT / "evidence" / "SHA256SUMS.txt"
    if not closure_path.is_file() or not sums_path.is_file() or not MANIFEST.is_file():
        return False, "closure manifest, evidence checksums, or package manifest missing"
    try:
        closure = load_json(closure_path)
        package = load_json(MANIFEST)
        signed = {item.get("file"): item for item in package.get("signatures", [])}
        for name in ("HyperBoostX.exe", "hbx.exe", "HyperBoostX.Worker.exe", "HyperBoostX-v3-Setup-x64.exe"):
            if signed.get(name, {}).get("status") != "Valid" or not signed.get(name, {}).get("timestamper"):
                return False, f"package signature/timestamp missing: {name}"
        if closure.get("gitCommit") != head or closure.get("externalQualificationComplete") is not True:
            return False, "closure manifest is stale or external qualification incomplete"
        if datetime.fromisoformat(closure["generatedAtUtc"]) < datetime.fromisoformat(package["generatedAtUtc"]):
            return False, "closure verification predates package"
        for bid, verifier in (("BLK-SIGN-001", closure_verifier.verify_blk_sign),
                              ("BLK-ETW-002", closure_verifier.verify_blk_etw),
                              ("BLK-VM-003", closure_verifier.verify_blk_vm),
                              ("BLK-HW-004", closure_verifier.verify_blk_hw),
                              ("BLK-SOAK-005", closure_verifier.verify_blk_soak)):
            recorded = closure.get(bid, {})
            actual = verifier()
            if recorded.get("status") != "CLOSED" or recorded.get("verified") is not True or actual.get("status") != "CLOSED" or actual.get("verified") is not True:
                return False, f"{bid} closure is not verified against current evidence"
        expected = {}
        for line in sums_path.read_text(encoding="ascii").splitlines():
            digest, relative = line.split(None, 1)
            relative = relative.strip()
            if relative in expected or not re.fullmatch(r"[A-Fa-f0-9]{64}", digest):
                return False, "invalid or duplicate evidence checksum"
            expected[relative] = digest.upper()
        files = {
            p.relative_to(ROOT / "evidence").as_posix(): p
            for p in (ROOT / "evidence").rglob("*")
            if p.is_file() and p != sums_path and not p.relative_to(ROOT / "evidence").as_posix().startswith("release-candidate/")
        }
        if set(expected) != set(files) or any(sha256(files[name]) != expected[name] for name in files):
            return False, "evidence checksums missing, extra, or mismatched"
        stable = subprocess.run([sys.executable, str(ROOT / "scripts" / "validate_stable_gate.py")], cwd=ROOT, capture_output=True, text=True, timeout=120)
        if stable.returncode != 0:
            return False, "canonical Stable gate failed"
    except (OSError, ValueError, TypeError, KeyError, AttributeError, subprocess.TimeoutExpired) as exc:
        return False, f"cannot validate environment evidence: {type(exc).__name__}"
    return True, "five blocker artifacts reverified, hashes current, canonical Stable gate passed"


def check_canonical_stable_gate() -> tuple[bool, str]:
    try:
        result = subprocess.run([sys.executable, str(ROOT / "scripts" / "validate_stable_gate.py")],
                                cwd=ROOT, capture_output=True, text=True, timeout=120)
        first = (result.stdout or result.stderr).splitlines()
        return result.returncode == 0, first[0] if first else f"exit {result.returncode}"
    except (OSError, subprocess.TimeoutExpired) as exc:
        return False, f"cannot run canonical gate: {type(exc).__name__}"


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
    s = data.get("summary", {})
    if s.get("primaryRoutesWithoutAction", 0) != 0 or s.get("primaryRoutesWithoutRollback", 0) != 0:
        errors.append("primary sidebar route lacks action or rollback")
    if s.get("actionableRoutesWithoutRollback", 0) != 0:
        errors.append(f"{s.get('actionableRoutesWithoutRollback')} actionable routes lack rollback")
    if errors:
        return False, "; ".join(errors[:5])
    return True, f"8 workspaces ({s.get('primaryNavigationRoutes', 8)} action-only primary routes), 73 routes ({s.get('routesWithExecutableActions', 0)} actionable, {s.get('routesWithRollback', 0)} with rollback, {s.get('routesReadOnlyDiagnostic', 0)} diagnostic/handoff/qualification)"


def check_script_backend():
    if not SCRIPT_MANIFEST.is_file():
        return False, "docs/registry/script-backend-manifest.json missing"
    data = json.loads(SCRIPT_MANIFEST.read_text(encoding="utf-8-sig"))
    scripts = data.get("scripts", [])
    if len(scripts) != 61:
        return False, f"expected 61 allowlisted scripts, found {len(scripts)}"
    common_p = ROOT / "scripts" / "backend" / "_common.ps1"
    if not common_p.is_file():
        return False, "scripts/backend/_common.ps1 missing"
    actual_common = hashlib.sha256(common_p.read_bytes()).hexdigest().upper()
    if actual_common != (data.get("helperSha256") or data.get("HelperSha256") or "").upper():
        return False, "common _common.ps1 SHA-256 mismatch vs manifest"
    issues = []
    forbidden = re.compile(r"\b(?:Invoke-Expression|iex)\b|-EncodedCommand", re.IGNORECASE)
    for s in scripts:
        rel = s["relativePath"].lstrip("/\\")
        p = ROOT / "scripts" / "backend" / rel if not (ROOT / rel).is_file() else ROOT / rel
        if not p.is_file():
            issues.append(f"missing {s['relativePath']}")
            continue
        actual_sha = hashlib.sha256(p.read_bytes()).hexdigest().upper()
        if actual_sha != (s.get("sha256") or "").upper():
            issues.append(f"sha mismatch {s['actionId']}")
        txt = p.read_text(encoding="utf-8-sig", errors="replace")
        if forbidden.search(txt):
            issues.append(f"forbidden pattern in {s['relativePath']}")
    if issues:
        return False, "; ".join(issues[:5])
    return True, "61 PS1 scripts + _common.ps1 SHA-256 verified against manifest, 0 dynamic-eval patterns"


def check_script_security():
    runner = ROOT / "src" / "HyperBoostX.Windows" / "SecureScriptRunner.cs"
    contract = ROOT / "src" / "HyperBoostX.Core" / "SecureScriptContract.cs"
    if not runner.is_file() or not contract.is_file():
        return False, "SecureScriptRunner.cs or SecureScriptContract.cs missing"
    txt = runner.read_text(encoding="utf-8-sig")
    reqs = ("ValidateManifestIntegrity", "ArgumentList", "PSModulePath", "ReportExport.Redact", "ScriptAllowlistCatalog.Find")
    missing = [r for r in reqs if r not in txt]
    if "-Command" in txt and "NoArbitraryCommand" not in txt and '"-Command"' in txt:
        missing.append("unexpected -Command flag reference")
    if missing:
        return False, f"SecureScriptRunner missing checks: {', '.join(missing)}"
    return True, "Allowlist lookup, SHA-256 verification, ArgumentList isolation, PSModulePath reset, and redacted evidence logging verified"


def check_script_rollback():
    if not ACTION_ROLLBACK_COVERAGE.is_file() or not READ_ONLY_REMEDIATION.is_file():
        return False, "action-rollback-coverage.json or read-only-route-remediation.json missing"
    rb = json.loads(ACTION_ROLLBACK_COVERAGE.read_text(encoding="utf-8-sig"))
    rm = json.loads(READ_ONLY_REMEDIATION.read_text(encoding="utf-8-sig"))
    rb_sum = rb.get("summary", {})
    rm_sum = rm.get("summary", {})
    if rb_sum.get("zeroRollbackRoutes", 1) != 0:
        return False, f"{rb_sum.get('zeroRollbackRoutes')} actionable route(s) without rollback"
    if rm_sum.get("totalRoutes", 0) != 73:
        return False, f"remediation ledger covers {rm_sum.get('totalRoutes')} routes instead of 73"
    return True, f"{rb_sum.get('actionableRoutes', 0)} actionable routes ({rb_sum.get('actionEngineRoutes', 0)} ActionEngine + {rb_sum.get('localStateUndoRoutes', 0)} LocalStateUndo), 0 zero-rollback routes; 73 remediation entries"


def check_ui_action_flow():
    if not UI_ACTION_COVERAGE.is_file():
        return False, "docs/registry/ui-action-coverage.json missing (run scripts/ui-smoke.ps1)"
    data = json.loads(UI_ACTION_COVERAGE.read_text(encoding="utf-8-sig"))
    total = data.get("actionChecksTotal", 0)
    passed = data.get("actionChecksPassed", 0)
    routes = data.get("routesSelected", 0)
    ok = routes == 73 and total >= 5 and passed == total
    return ok, f"{routes}/73 routes, {passed}/{total} live UI action workflows verified"


def check_localization_parity():
    loc_dir = ROOT / "src" / "HyperBoostX.App" / "Assets" / "Localization"
    packs = sorted(loc_dir.glob("*.json"))
    if len(packs) != 6:
        return False, f"expected 6 localization packs, found {len(packs)}"
    loaded = {p.name: json.loads(p.read_text(encoding="utf-8-sig")) for p in packs}
    base_keys = set(loaded["en-US.json"].keys())
    issues = []
    ph = re.compile(r"\{\d+(?::[^}]*)?\}")
    for name, d in loaded.items():
        if set(d.keys()) != base_keys:
            issues.append(f"{name} key mismatch")
            continue
        for k, v in d.items():
            if not str(v).strip():
                issues.append(f"{name}:{k} empty")
            if sorted(ph.findall(str(loaded["en-US.json"][k]))) != sorted(ph.findall(str(v))):
                issues.append(f"{name}:{k} placeholder mismatch")
    routes_dir = loc_dir / "Routes"
    r_packs = sorted(routes_dir.glob("routes-*.json")) if routes_dir.is_dir() else []
    if len(r_packs) != 6:
        issues.append(f"expected 6 route localization packs, found {len(r_packs)}")
    else:
        r_loaded = {p.stem.replace("routes-", ""): json.loads(p.read_text(encoding="utf-8-sig")) for p in r_packs}
        r_en = r_loaded["en-US"]
        if len(r_en["groups"]) != 14 or len(r_en["routes"]) != 73:
            issues.append(f"route base mismatch groups={len(r_en['groups'])} routes={len(r_en['routes'])}")
        for lang, rd in r_loaded.items():
            if set(rd["groups"]) != set(r_en["groups"]) or set(rd["routes"]) != set(r_en["routes"]) or set(rd["features"]) != set(r_en["features"]):
                issues.append(f"routes-{lang} key mismatch")
                continue
            if lang != "en-US":
                same_desc = sum(1 for rn, rv in rd["routes"].items() if rv["description"] == r_en["routes"][rn]["description"])
                same_det = sum(1 for rn, rv in rd["routes"].items() if rv["detail"] == r_en["routes"][rn]["detail"])
                if same_desc > 0 or same_det > 0:
                    issues.append(f"routes-{lang} English fallback (desc={same_desc}, det={same_det})")
    if issues:
        return False, "; ".join(issues[:5])
    return True, f"6 packs x {len(base_keys)} UI keys + 6 route packs (14 groups, 73 routes, {len(r_en['features'])} chips, 0 description/detail fallback)"


def check_lightweight_perf():
    if not LIGHTWEIGHT_PERF.is_file():
        return False, "docs/evidence/lightweight-performance.json missing (run scripts/measure-lightweight-perf.ps1)"
    d = json.loads(LIGHTWEIGHT_PERF.read_text(encoding="utf-8-sig"))
    ok = d.get("startupWindowReadyMs", 99999) < 3000 and d.get("defaultLivePollingEnabled") is False and d.get("activeBackgroundTimerCountIdle", 1) == 0
    return ok, f"startup={d.get('startupWindowReadyMs')}ms, idleWS={d.get('idleWorkingSetMiB')}MiB, idleCPU={d.get('idleCpuPercent')}%, idleTimers={d.get('activeBackgroundTimerCountIdle')}, cycled={d.get('primaryRoutesCycled')} primary routes"


def check_no_placeholder_commands():
    bad = []
    for cs in (ROOT / "src" / "HyperBoostX.App").glob("*ViewModel.cs"):
        txt = cs.read_text(encoding="utf-8-sig", errors="replace")
        if re.search(r"new Command\(\(\)\s*=>\s*\{\s*\}", txt):
            bad.append(cs.name)
    if bad:
        return False, f"empty placeholder Command found in: {', '.join(bad)}"
    return True, "0 empty placeholder Command stubs across all ViewModels"


def check_40_route_action_smoke():
    if not UI_ACTION_COVERAGE.is_file():
        return False, "docs/registry/ui-action-coverage.json missing (run scripts/ui-smoke.ps1)"
    d = json.loads(UI_ACTION_COVERAGE.read_text(encoding="utf-8-sig"))
    routes_sel = d.get("routesSelected", 0)
    total = d.get("actionableRoutesTotal", 0)
    passed = d.get("actionableRoutesPassed", 0)
    checks = d.get("routeChecks", [])
    issues = []
    if routes_sel != 73:
        issues.append(f"routesSelected={routes_sel} != 73")
    if total < 40 or passed != total or len(checks) != total:
        issues.append(f"actionable route smoke {passed}/{total} (rows={len(checks)})")
    for c in checks:
        rn = c.get("route", "?")
        if not c.get("txId") or not c.get("evidenceExists") or not c.get("verifyPassed"):
            issues.append(f"{rn}: missing txId/evidence/verify")
        if not (c.get("restoredVerified") or c.get("elevationBoundaryOnly") or c.get("alreadyDesiredState")):
            issues.append(f"{rn}: missing rollback or honest boundary")
    if issues:
        return False, "; ".join(issues[:5])
    return True, f"{passed}/{total} actionable routes verified from UI (rollback={d.get('fullRollbackRoutesPassed',0)}, alreadyDesired={d.get('alreadyDesiredRoutesPassed',0)}, elevBoundary={d.get('elevationBoundaryRoutesPassed',0)})"


def check_script_ui_mapping():
    if not SCRIPT_FEATURE_MATRIX.is_file():
        return False, "docs/registry/script-feature-matrix.json missing"
    d = json.loads(SCRIPT_FEATURE_MATRIX.read_text(encoding="utf-8-sig"))
    s = d.get("summary", {})
    scripts = d.get("scripts", [])
    issues = []
    if s.get("totalScripts") != 61 or s.get("mappedScripts") != 61 or s.get("unmappedScripts") != 0 or len(scripts) != 61:
        issues.append(f"expected 61/61 mapped scripts, got {s}")
    req_fields = ("ActionId", "RouteName", "CommandName", "UiButtonId", "ProviderName", "TestId", "EvidencePattern")
    for e in scripts:
        for k in req_fields:
            if not str(e.get(k) or "").strip():
                issues.append(f"{e.get('ActionId','?')}: missing {k}")
    if issues:
        return False, "; ".join(issues[:5])
    return True, f"61/61 scripts mapped to Route/Command/UiButtonId/Provider/TestId/Evidence (0 unmapped)"


def check_no_unused_scripts():
    backend_dir = ROOT / "scripts" / "backend"
    if not backend_dir.is_dir() or not SCRIPT_FEATURE_MATRIX.is_file() or not SCRIPT_MANIFEST.is_file():
        return False, "scripts/backend or manifest/matrix missing"
    disk = sorted(p.name for p in backend_dir.glob("*.ps1") if p.name.lower() != "_common.ps1")
    mat = sorted(e.get("RelativePath", "") for e in json.loads(SCRIPT_FEATURE_MATRIX.read_text(encoding="utf-8-sig")).get("scripts", []))
    man = sorted(e.get("relativePath", "") for e in json.loads(SCRIPT_MANIFEST.read_text(encoding="utf-8-sig")).get("scripts", []))
    if disk != mat or disk != man:
        return False, f"drift disk={len(disk)} vs matrix={len(mat)} vs manifest={len(man)}"
    return True, f"{len(disk)}/{len(disk)} PS1 scripts on disk match matrix & manifest 1-to-1 (0 orphan/unused)"


def check_limited_subfeature_closure():
    if not LIMITED_CLOSURE.is_file() or not FEATURE_CONTRACTS.is_file() or not BLOCKERS_JSON.is_file():
        return False, "limited-subfeature-closure.json / feature-contracts.json / release-blockers.json missing"
    cl = json.loads(LIMITED_CLOSURE.read_text(encoding="utf-8-sig"))
    fc = json.loads(FEATURE_CONTRACTS.read_text(encoding="utf-8-sig"))
    fc_limited = fc.get("summary", {}).get("limitedSubfeatures", -1)
    fc_limited_routes = fc.get("summary", {}).get("limitedRoutes", -1)
    cl_sum = cl.get("summary", {})
    subs = cl.get("subfeatures", [])
    issues = []
    if cl_sum.get("totalLimitedSubfeatures") != 0 or len(subs) != 0 or fc_limited != 0 or fc_limited_routes != 0:
        issues.append(f"limited remaining closure={len(subs)} fcSub={fc_limited} fcRoute={fc_limited_routes}")
    if cl_sum.get("remediatedFromBaseline", 0) != 62:
        issues.append(f"expected remediatedFromBaseline=62, got {cl_sum.get('remediatedFromBaseline')}")
    if cl_sum.get("diagnosticSubmodulesLabeledComplete", 1) != 0:
        issues.append("diagnostic submodule mislabeled Complete")
    if issues:
        return False, "; ".join(issues[:5])
    return True, "0/371 Limited subfeatures remaining (62/62 remediated from baseline; 73/73 routes Implemented)"


def check_rollback_coverage_gate():
    if not ACTION_ROLLBACK_COVERAGE.is_file():
        return False, "action-rollback-coverage.json missing"
    rb = json.loads(ACTION_ROLLBACK_COVERAGE.read_text(encoding="utf-8-sig"))
    s = rb.get("summary", {})
    routes = rb.get("routes", [])
    if s.get("actionableRoutes", 0) < 65 or s.get("routesWithRollback", 0) != s.get("actionableRoutes", -1) or s.get("zeroRollbackRoutes", 1) != 0:
        return False, f"rollback coverage incomplete: {s}"
    missing_mech = [r.get("RouteName") for r in routes if not str(r.get("RollbackMechanism") or "").strip()]
    if missing_mech:
        return False, f"missing RollbackMechanism on {missing_mech[:5]}"
    return True, f"{s.get('routesWithRollback')}/{s.get('actionableRoutes')} actionable routes covered with verified rollback (0 zero-rollback)"


UAT_REPORT = ROOT / "docs" / "evidence" / "uat-full-report.json"


def check_no_dead_menu():
    if not UI_ACTION_COVERAGE.is_file():
        return False, "docs/registry/ui-action-coverage.json missing"
    d = json.loads(UI_ACTION_COVERAGE.read_text(encoding="utf-8-sig"))
    dead = d.get("deadMenuCount", -1)
    tot = d.get("allRouteWorkflowsTotal", 0)
    passed = d.get("allRouteWorkflowsPassed", 0)
    ok = (dead == 0 and tot == 73 and passed == 73)
    return ok, f"deadMenuCount={dead}, allRouteWorkflows={passed}/{tot}"


def check_primary_action_coverage():
    if not ROUTE_ACTION_COVERAGE.is_file():
        return False, "route-action-coverage.json missing"
    d = json.loads(ROUTE_ACTION_COVERAGE.read_text(encoding="utf-8-sig"))
    routes = d.get("routes", [])
    missing = [r.get("RouteName") for r in routes if not (r.get("PrimaryActionId") and r.get("PrimaryAction"))]
    ok = (len(routes) == 73 and len(missing) == 0)
    return ok, f"{len(routes) - len(missing)}/73 routes with non-null PrimaryActionId"


def check_provider_coverage():
    prov_p = ROOT / "docs" / "registry" / "provider-registry.json"
    if not prov_p.is_file() or not ROUTE_ACTION_COVERAGE.is_file():
        return False, "provider-registry.json or route-action-coverage.json missing"
    routes = json.loads(ROUTE_ACTION_COVERAGE.read_text(encoding="utf-8-sig")).get("routes", [])
    missing = [r.get("RouteName") for r in routes if not str(r.get("ProviderId") or "").strip()]
    pc = json.loads(prov_p.read_text(encoding="utf-8-sig")).get("providerCount", 0)
    ok = (len(routes) == 73 and len(missing) == 0 and pc >= 20)
    return ok, f"{len(routes) - len(missing)}/73 routes mapped across {pc} unique concrete providers"


def check_workflow_lifecycle():
    if not ROUTE_ACTION_COVERAGE.is_file():
        return False, "route-action-coverage.json missing"
    routes = json.loads(ROUTE_ACTION_COVERAGE.read_text(encoding="utf-8-sig")).get("routes", [])
    ok_cnt = sum(1 for r in routes if r.get("SupportsPreview") and r.get("SupportsApply") and r.get("SupportsVerification"))
    ok = (len(routes) == 73 and ok_cnt == 73)
    return ok, f"{ok_cnt}/73 routes declare Preview + Apply + Verify lifecycle"


def check_readback_verification():
    if not UI_ACTION_COVERAGE.is_file():
        return False, "ui-action-coverage.json missing"
    d = json.loads(UI_ACTION_COVERAGE.read_text(encoding="utf-8-sig"))
    all_checks = d.get("allRouteChecks", [])
    unverified = [c.get("route") for c in all_checks if not c.get("verifyPassed") or not c.get("evidenceExists")]
    ok = (len(all_checks) == 73 and len(unverified) == 0)
    return ok, f"{len(all_checks) - len(unverified)}/73 routes passed live read-back verification + evidence file check"


def check_script_allowlist():
    broker = ROOT / "src" / "HyperBoostX.Windows" / "AllowlistedCommandBroker.cs"
    if not broker.is_file():
        return False, "AllowlistedCommandBroker.cs missing"
    txt = broker.read_text(encoding="utf-8-sig")
    code_lines = "\n".join(line for line in txt.splitlines() if not line.lstrip().startswith("//"))
    bad = ("cmd.exe /c" in code_lines.lower() or "UseShellExecute = true" in code_lines)
    reqs = ("ArgumentList", "AllowedOptionalFeatures", "ComputeFileSha256", "SystemDirectory")
    missing = [r for r in reqs if r not in txt]
    ok = (not bad and len(missing) == 0)
    return ok, f"Closed AllowlistedCommandBroker verified (0 arbitrary shell, ArgumentList + SHA-256 + SystemDirectory guard)"


def check_no_fake_telemetry():
    src = ROOT / "src"
    bad_hits = []
    stub_re = re.compile(r"\b(?:TODO|FIXME)\b|NotImplementedException|Coming Soon", re.IGNORECASE)
    for f in src.rglob("*.cs"):
        if "\\bin\\" in str(f) or "\\obj\\" in str(f):
            continue
        t = f.read_text(encoding="utf-8-sig", errors="replace")
        if stub_re.search(t):
            bad_hits.append(f.name)
    ok = len(bad_hits) == 0
    return ok, f"{len(bad_hits)} stub/TODO/NotImplementedException hits across src/"


def check_ui_actionability():
    src = ROOT / "src" / "HyperBoostX.App"
    bare = []
    btn_re = re.compile(r"<Button(?:\s|>)(?![^>]*(?:Command=|Click=))[^>]*>", re.DOTALL)
    for x in src.glob("*.xaml"):
        t = x.read_text(encoding="utf-8-sig", errors="replace")
        if btn_re.search(t):
            bare.append(x.name)
    ok = len(bare) == 0
    return ok, f"{len(bare)} bare <Button> controls without Command/Click across App XAML"


def check_prototype_ui_parity():
    mx = (ROOT / "src" / "HyperBoostX.App" / "MainWindow.xaml").read_text(encoding="utf-8-sig")
    tokens = ("FavoriteRouteButton", "TabWorkspaceButton", "TabEvidenceButton", "TabHistoryButton", "TabHelpButton", "TabTechnicalButton", "MiniMonitorOverlay", "HostCapabilityBadge", "WorkflowStateBadge", "OpenCommandPaletteButton", "QuickGameBoostTile")
    missing = [t for t in tokens if t not in mx]
    ok = len(missing) == 0
    return ok, f"Prototype UX shell parity markers verified ({len(tokens) - len(missing)}/{len(tokens)})"


def check_active_workflow_coverage():
    if not ROUTE_ACTION_COVERAGE.is_file():
        return False, "route-action-coverage.json missing"
    d = json.loads(ROUTE_ACTION_COVERAGE.read_text(encoding="utf-8-sig"))
    routes = d.get("routes", [])
    valid = {"ACTIVE_MUTATION_WORKFLOW", "ACTIVE_DIAGNOSTIC_WORKFLOW", "ACTIVE_HANDOFF_WORKFLOW"}
    bad = [r.get("RouteName") for r in routes if r.get("ActiveWorkflowClass") not in valid]
    by_cls = d.get("summary", {}).get("byActiveWorkflowClass", {})
    ok = (len(routes) == 73 and len(bad) == 0 and by_cls.get("ACTIVE_MUTATION_WORKFLOW", 0) >= 65)
    return ok, f"73/73 active ({by_cls.get('ACTIVE_MUTATION_WORKFLOW', 0)} mutation, {by_cls.get('ACTIVE_DIAGNOSTIC_WORKFLOW', 0)} diagnostic, {by_cls.get('ACTIVE_HANDOFF_WORKFLOW', 0)} handoff)"


def check_no_text_only_route():
    if not ROUTE_ACTION_COVERAGE.is_file():
        return False, "route-action-coverage.json missing"
    routes = json.loads(ROUTE_ACTION_COVERAGE.read_text(encoding="utf-8-sig")).get("routes", [])
    banned = {"ScanCommand", "AboutCommand", "HelpCommand", ""}
    bad = [r.get("RouteName") for r in routes if r.get("PrimaryCommand", "") in banned]
    ok = (len(routes) == 73 and len(bad) == 0)
    return ok, f"{len(routes) - len(bad)}/73 routes wired to active non-passive commands (0 text-only/Scan/About/Help stubs)"


def check_no_diagnostic_without_action():
    if not ROUTE_ACTION_COVERAGE.is_file() or not UI_ACTION_COVERAGE.is_file():
        return False, "route-action-coverage.json or ui-action-coverage.json missing"
    routes = json.loads(ROUTE_ACTION_COVERAGE.read_text(encoding="utf-8-sig")).get("routes", [])
    all_ui = {c["route"]: c for c in json.loads(UI_ACTION_COVERAGE.read_text(encoding="utf-8-sig")).get("allRouteChecks", [])}
    diag = [r for r in routes if r.get("ActiveWorkflowClass") == "ACTIVE_DIAGNOSTIC_WORKFLOW"]
    bad = [r.get("RouteName") for r in diag if not r.get("PrimaryCommand") or not all_ui.get(r.get("RouteName"), {}).get("verifyPassed") or not all_ui.get(r.get("RouteName"), {}).get("evidenceExists")]
    ok = (len(diag) == 8 and len(bad) == 0)
    return ok, f"{len(diag) - len(bad)}/{len(diag)} active diagnostic routes verified with dedicated action + evidence"


def check_no_handoff_without_verification():
    if not ROUTE_ACTION_COVERAGE.is_file() or not UI_ACTION_COVERAGE.is_file():
        return False, "route-action-coverage.json or ui-action-coverage.json missing"
    routes = json.loads(ROUTE_ACTION_COVERAGE.read_text(encoding="utf-8-sig")).get("routes", [])
    all_ui = {c["route"]: c for c in json.loads(UI_ACTION_COVERAGE.read_text(encoding="utf-8-sig")).get("allRouteChecks", [])}
    ho = [r for r in routes if r.get("ActiveWorkflowClass") == "ACTIVE_HANDOFF_WORKFLOW"]
    if len(ho) == 0:
        return True, "0 handoff-only routes remaining (Drive Optimization upgraded to native allowlisted defrag.exe)"
    bad = [r.get("RouteName") for r in ho if not all_ui.get(r.get("RouteName"), {}).get("verifyPassed") or not all_ui.get(r.get("RouteName"), {}).get("evidenceExists")]
    ok = (len(bad) == 0)
    return ok, f"{len(ho) - len(bad)}/{len(ho)} handoff route(s) verified with preflight + official handoff + evidence"


def check_full_uat_suite():
    if not UAT_REPORT.is_file():
        return False, "docs/evidence/uat-full-report.json missing (run scripts/uat-full-suite.ps1)"
    d = json.loads(UAT_REPORT.read_text(encoding="utf-8-sig"))
    ok = bool(d.get("allPassed")) and d.get("cliUatPassed", 0) == d.get("cliUatTotal", -1) and d.get("uiSmoke", {}).get("deadMenuCount", 1) == 0
    return ok, f"UAT allPassed={d.get('allPassed')}, CLI={d.get('cliUatPassed')}/{d.get('cliUatTotal')}, UI={d.get('uiSmoke', {}).get('allRouteWorkflowsPassed')}/73"


def check_per_machine_installer():
    nsi_path = ROOT / "packaging" / "installer.nsi"
    pkg_path = ROOT / "scripts" / "package.ps1"
    if not nsi_path.is_file() or not pkg_path.is_file():
        return False, "packaging/installer.nsi or scripts/package.ps1 missing"
    nsi = nsi_path.read_text(encoding="utf-8-sig")
    pkg = pkg_path.read_text(encoding="utf-8-sig")
    required = [
        "RequestExecutionLevel admin",
        'InstallDir "$PROGRAMFILES64\\HyperBoostX-v3"',
        "SetShellVarContext all",
        'HKLM "Software\\Microsoft\\Windows\\CurrentVersion\\Uninstall\\HyperBoostX-v3"',
        "MUI_ICON",
    ]
    missing = [r for r in required if r not in nsi]
    if "$LOCALAPPDATA\\Programs\\HyperBoostX-v3" in nsi:
        missing.append("still references user-writable $LOCALAPPDATA")
    if "HyperBoostX-v3-Portable-x64.zip" not in pkg or "/DSIGNED_RELEASE" not in pkg:
        missing.append("package.ps1 missing Portable ZIP or /DSIGNED_RELEASE")
    if missing:
        return False, "; ".join(missing)
    return True, "Per-Machine Program Files ($PROGRAMFILES64), admin/HKLM, MUI_ICON, /DSIGNED_RELEASE, and non-admin Portable ZIP verified"


def check_vm_runner_two_phase():
    runner = ROOT / "scripts" / "run-vm-qualification.ps1"
    if not runner.is_file():
        return False, "scripts/run-vm-qualification.ps1 missing"
    txt = runner.read_text(encoding="utf-8-sig")
    issues = []
    if "MANUAL_VERIFICATION_REQUIRED" in txt:
        issues.append("contains hard-coded MANUAL_VERIFICATION_REQUIRED")
    for token in ("'PreReboot'", "'PostReboot'", "LastBootUpTime", "rebootVerified", "HyperBoostX_VM_Qual_Phase2", "PerMachine-ProgramFiles"):
        if token not in txt:
            issues.append(f"missing {token}")
    if issues:
        return False, "; ".join(issues)
    return True, "2-phase PreReboot/PostReboot VM runner verified (0 MANUAL_VERIFICATION_REQUIRED, LastBootUpTime reboot proof)"


DISPOSITION_LEDGER = ROOT / "docs" / "registry" / "traceability-disposition-ledger.json"


def check_traceability_disposition():
    if not DISPOSITION_LEDGER.is_file() or not TRACEABILITY_JSON.is_file() or not BLOCKERS_JSON.is_file():
        return False, "traceability-disposition-ledger.json / requirement-traceability.json / release-blockers.json missing"
    tr = json.loads(TRACEABILITY_JSON.read_text(encoding="utf-8-sig"))
    bl = json.loads(BLOCKERS_JSON.read_text(encoding="utf-8-sig"))
    valid_blockers = {b.get("blockerId") for b in bl.get("blockers", [])}
    reqs = tr.get("requirements", [])
    stale_statuses = {"NOT_STARTED", "PARTIAL_VERIFIED", "UNSUPPORTED", "SKIPPED", "SOURCE_MISSING"}
    stale = [r["requirementId"] for r in reqs if r.get("status") in stale_statuses]
    bad_ext = [
        r["requirementId"] for r in reqs
        if r.get("status") == "EXTERNAL_QUALIFICATION_REQUIRED" and r.get("blockerId") not in valid_blockers
    ]
    if stale or bad_ext:
        return False, f"stale={len(stale)}, badExternalBlocker={len(bad_ext)}"
    counts = tr.get("summary", {}).get("statusCounts", {})
    return True, f"{len(reqs)} requirements cleanly reconciled ({counts})"


def main():
    product_checks = []

    fc_ok, fc_detail = check_contracts()
    product_checks.append(("PROD-CONTRACTS", "444 explicit FeatureContractRegistry items & M0-M6 maturity", fc_ok, fc_detail))

    domain_ok, domain_detail = check_route_domain_contract()
    product_checks.append(("PROD-ROUTE-DOMAIN", "73 explicit route-action domain and scope audits", domain_ok, domain_detail))

    cov_ok, cov_detail = check_route_action_coverage()
    product_checks.append(("PROD-ACTION-COVERAGE", "8-workspace & 73-route actionability metadata coverage", cov_ok, cov_detail))

    sync_ok, sync_detail = check_count_sync()
    product_checks.append(("PROD-SYNC", "Canonical ActionId (114) & ExternalTool (21) count synchronization", sync_ok, sync_detail))

    sb_ok, sb_detail = check_script_backend()
    product_checks.append(("PROD-SCRIPT-BACKEND", "61 allowlisted PowerShell 5.1 scripts + _common.ps1 SHA-256 manifest", sb_ok, sb_detail))

    ss_ok, ss_detail = check_script_security()
    product_checks.append(("PROD-SCRIPT-SECURITY", "SecureScriptRunner allowlist, ArgumentList & PSModulePath isolation", ss_ok, ss_detail))

    sr_ok, sr_detail = check_script_rollback()
    product_checks.append(("PROD-SCRIPT-ROLLBACK", "Zero-rollback route elimination & 73-route remediation ledger", sr_ok, sr_detail))

    smk40_ok, smk40_detail = check_40_route_action_smoke()
    product_checks.append(("PROD-40-ROUTE-ACTION-SMOKE", "Recorded UI Preview/Apply/Verify/Rollback evidence (freshness checked separately)", smk40_ok, smk40_detail))

    map_ok, map_detail = check_script_ui_mapping()
    product_checks.append(("PROD-SCRIPT-UI-MAPPING", "61/61 PS1 scripts mapped to Route/Command/Button/Test/Evidence", map_ok, map_detail))

    unused_ok, unused_detail = check_no_unused_scripts()
    product_checks.append(("PROD-NO-UNUSED-SCRIPTS", "0 orphan or unmapped PS1 scripts on disk vs manifest & matrix", unused_ok, unused_detail))

    lim_ok, lim_detail = check_limited_subfeature_closure()
    product_checks.append(("PROD-LIMITED-SUBFEATURE-CLOSURE", "0 remaining Limited subfeatures (62/62 remediated from baseline)", lim_ok, lim_detail))

    rbcov_ok, rbcov_detail = check_rollback_coverage_gate()
    product_checks.append(("PROD-ROLLBACK-COVERAGE", "65/65 actionable routes rollback mechanism coverage", rbcov_ok, rbcov_detail))

    awc_ok, awc_detail = check_active_workflow_coverage()
    product_checks.append(("PROD-ACTIVE-WORKFLOW-COVERAGE", "73/73 routes classified as active workflows (mutation/diagnostic/handoff)", awc_ok, awc_detail))

    ntr_ok, ntr_detail = check_no_text_only_route()
    product_checks.append(("PROD-NO-TEXT-ONLY-ROUTE", "Zero text-only or passive Scan/About/Help route commands", ntr_ok, ntr_detail))

    nda_ok, nda_detail = check_no_diagnostic_without_action()
    product_checks.append(("PROD-NO-DIAGNOSTIC-WITHOUT-ACTION", "8/8 active diagnostic routes execute dedicated action + evidence", nda_ok, nda_detail))

    nhv_ok, nhv_detail = check_no_handoff_without_verification()
    product_checks.append(("PROD-NO-HANDOFF-WITHOUT-VERIFICATION", "Active handoff routes verified with preflight + official tool + evidence", nhv_ok, nhv_detail))

    ndm_ok, ndm_detail = check_no_dead_menu()
    product_checks.append(("PROD-NO-DEAD-MENU", "Zero dead menus across all 73 routes", ndm_ok, ndm_detail))

    pac_ok, pac_detail = check_primary_action_coverage()
    product_checks.append(("PROD-PRIMARY-ACTION-COVERAGE", "73/73 routes declare non-null PrimaryActionId", pac_ok, pac_detail))

    pcov_ok, pcov_detail = check_provider_coverage()
    product_checks.append(("PROD-PROVIDER-COVERAGE", "73/73 routes mapped to concrete backend providers", pcov_ok, pcov_detail))

    wfl_ok, wfl_detail = check_workflow_lifecycle()
    product_checks.append(("PROD-WORKFLOW-LIFECYCLE", "73/73 routes declare Preview/Apply/Verify lifecycle", wfl_ok, wfl_detail))

    rbv_ok, rbv_detail = check_readback_verification()
    product_checks.append(("PROD-READBACK-VERIFICATION", "Recorded read-back verification + evidence files (freshness checked separately)", rbv_ok, rbv_detail))

    sa_ok, sa_detail = check_script_allowlist()
    product_checks.append(("PROD-SCRIPT-ALLOWLIST", "Closed AllowlistedCommandBroker (0 arbitrary shell)", sa_ok, sa_detail))

    nft_ok, nft_detail = check_no_fake_telemetry()
    product_checks.append(("PROD-NO-FAKE-TELEMETRY", "0 stub/TODO/NotImplementedException markers in src/", nft_ok, nft_detail))

    uia_ok, uia_detail = check_ui_actionability()
    product_checks.append(("PROD-UI-ACTIONABILITY", "0 bare <Button> controls without Command/Click", uia_ok, uia_detail))

    proto_ok, proto_detail = check_prototype_ui_parity()
    product_checks.append(("PROD-PROTOTYPE-UI-PARITY", "Prototype UX shell parity (tabs, favorites, mini-monitor, badges)", proto_ok, proto_detail))

    uat_ok, uat_detail = check_full_uat_suite()
    product_checks.append(("PROD-FULL-UAT-SUITE", "Recorded automated UAT suite (freshness checked separately)", uat_ok, uat_detail))

    ui_ok, ui_detail = check_ui_action_flow()
    product_checks.append(("PROD-UI-ACTION-FLOW", "Recorded UI Automation action workflows (freshness checked separately)", ui_ok, ui_detail))

    loc_ok, loc_detail = check_localization_parity()
    product_checks.append(("PROD-LOCALIZATION-PARITY", "6-language localization key & format-placeholder parity", loc_ok, loc_detail))

    perf_ok, perf_detail = check_lightweight_perf()
    product_checks.append(("PROD-LIGHTWEIGHT-PERFORMANCE", "Startup latency, idle CPU/RAM, zero idle timers & route-cycle delta", perf_ok, perf_detail))

    np_ok, np_detail = check_no_placeholder_commands()
    product_checks.append(("PROD-NO-PLACEHOLDER-COMMANDS", "Zero empty placeholder Command stubs in ViewModels", np_ok, np_detail))

    sec_ok, sec_detail = check_security_hardening()
    product_checks.append(("PROD-SECURITY", "Worker least-privilege, pre-runas trust, PresentMon policy & HTTPS signing", sec_ok, sec_detail))

    pm_ok, pm_detail = check_per_machine_installer()
    product_checks.append(("PROD-PER-MACHINE-INSTALLER", "Per-Machine Program Files NSIS installer & non-admin Portable ZIP", pm_ok, pm_detail))

    vm_ok, vm_detail = check_vm_runner_two_phase()
    product_checks.append(("PROD-VM-RUNNER-TWO-PHASE", "Two-phase PreReboot/PostReboot VM qualification runner", vm_ok, vm_detail))

    disp_ok, disp_detail = check_traceability_disposition()
    product_checks.append(("PROD-TRACEABILITY-DISPOSITION", "Canonical traceability disposition ledger & zero stale statuses", disp_ok, disp_detail))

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
    fresh_passed, fresh_detail = check_fresh_release_verification()
    open_env_blockers = [b for b in blockers if b.get("actualStatus", "").lower() != "closed"]
    head = subprocess.check_output(["git", "rev-parse", "HEAD"], cwd=ROOT, text=True, timeout=5).strip()
    env_passed, env_detail = check_environment_qualification(head, blockers) if blockers_valid else (False, "blocker registry invalid")
    canonical_passed, canonical_detail = check_canonical_stable_gate()

    if not product_passed:
        verdict = "PRODUCT FUNCTIONAL GATE INCOMPLETE"
    elif env_passed and fresh_passed and canonical_passed:
        verdict = "FINAL STABLE — READY TO PUBLISH"
    elif not fresh_passed:
        verdict = "CORE FUNCTIONAL GATE PASSED — FRESH RELEASE VERIFICATION PENDING"
    else:
        verdict = "CORE FUNCTIONALLY COMPLETE — ENVIRONMENT QUALIFICATION PENDING"

    print("=== HyperBoostX V3 Two-Gate Automated Validator ===")
    print(f"PRODUCT_FUNCTIONAL_GATE:          {'PASS' if product_passed else 'FAIL'}")
    print(f"FRESH_RELEASE_VERIFICATION_GATE:  {'PASS' if fresh_passed else 'PENDING'} ({fresh_detail})")
    print(f"ENVIRONMENT_QUALIFICATION_GATE:   {'PASS' if env_passed else f'PENDING ({len(open_env_blockers)} open blocker(s))'} ({env_detail})")
    print(f"CANONICAL_STABLE_GATE:           {'PASS' if canonical_passed else 'PENDING'} ({canonical_detail})")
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
