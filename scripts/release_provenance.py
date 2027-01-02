"""Fail-closed provenance checks for a packaged Windows release candidate."""

import hashlib
import json
import re
from datetime import datetime, timezone
from pathlib import Path


ARTIFACTS = ("HyperBoostX-v3-Setup-x64.exe", "HyperBoostX-v3-Portable-x64.zip", "SBOM.cdx.json")
PAYLOAD = ("HyperBoostX.exe", "hbx.exe", "HyperBoostX.Worker.exe")
TX_ID_PATTERN = re.compile(r"(?:[A-Fa-f0-9]{32}|local-[A-Fa-f0-9]{14}|elev-[A-Fa-f0-9]{15})")


def sha256(path: Path) -> str:
    h = hashlib.sha256()
    with path.open("rb") as stream:
        for block in iter(lambda: stream.read(1024 * 1024), b""):
            h.update(block)
    return h.hexdigest().upper()


def utc(value: str) -> datetime:
    parsed = datetime.fromisoformat(value)
    if parsed.tzinfo is None:
        raise ValueError("timestamp lacks UTC offset")
    return parsed.astimezone(timezone.utc)


def check_candidate(root: Path, head: str, manifest: dict, ui: dict, uat: dict) -> list[str]:
    """Return every provenance defect; no result is inferred from a PASS label alone."""
    reasons: list[str] = []
    if manifest.get("gitCommit") != head:
        reasons.append("package gitCommit does not match current HEAD")
    built_at = None
    try:
        built_at = utc(manifest["generatedAtUtc"])
        ui_at = utc(ui["measuredUtc"])
        uat_at = utc(uat["completedUtc"])
        if ui_at < built_at or uat_at < built_at:
            reasons.append("full UI/UAT evidence predates the package")
    except (KeyError, TypeError, ValueError):
        reasons.append("package/UI/UAT timestamp missing or invalid")

    entries = {item.get("name"): item for item in manifest.get("artifacts", []) if isinstance(item, dict)}
    sums_path = root / "dist" / "SHA256SUMS.txt"
    sums: dict[str, str] = {}
    if sums_path.is_file():
        for line in sums_path.read_text(encoding="ascii", errors="replace").splitlines():
            parts = line.split(None, 1)
            if len(parts) == 2 and parts[1].strip() not in sums:
                sums[parts[1].strip()] = parts[0].upper()
    for name in ARTIFACTS:
        path = root / "dist" / name
        if not path.is_file():
            reasons.append(f"artifact missing: {name}")
            continue
        actual = sha256(path)
        if entries.get(name, {}).get("sha256", "").upper() != actual or sums.get(name) != actual:
            reasons.append(f"artifact hash/manifest/checksum mismatch: {name}")
    if manifest.get("sbom", {}).get("sha256", "").upper() != entries.get("SBOM.cdx.json", {}).get("sha256", "").upper():
        reasons.append("SBOM hash disagrees with artifact manifest")

    payload = manifest.get("payloadSha256", {})
    for name in PAYLOAD:
        path = root / "artifacts" / "publish" / "win-x64" / name
        if not path.is_file() or payload.get(name, "").upper() != sha256(path):
            reasons.append(f"published payload hash mismatch: {name}")

    manifest_hash = sha256(root / "dist" / "release-manifest.json")
    for label, evidence in (("UI", ui), ("UAT", uat)):
        provenance = evidence.get("provenance", {})
        if provenance.get("gitCommit") != head:
            reasons.append(f"{label} evidence commit differs from package")
        if provenance.get("releaseManifestSha256", "").upper() != manifest_hash:
            reasons.append(f"{label} evidence is not bound to this release manifest")
        if provenance.get("executableSha256", "").upper() != payload.get("HyperBoostX.exe", "").upper():
            reasons.append(f"{label} executable differs from packaged payload")

    if ui.get("allRouteWorkflowsTotal") != 73 or ui.get("allRouteWorkflowsPassed") != 73 or ui.get("capabilityUnavailableCount", 0) != 0:
        reasons.append("strict 73-route workflow evidence incomplete")
    if ui.get("actionableRoutesTotal") != 65 or ui.get("actionableRoutesPassed") != 65:
        reasons.append("strict 65-action workflow evidence incomplete")
    route_checks = ui.get("routeChecks", [])
    if len(route_checks) != 65 or any(not row.get("passed") or not row.get("previewVerified") or
                                      not row.get("verifyPassed") or not row.get("evidenceExists") for row in route_checks):
        reasons.append("per-route apply/verify/rollback evidence incomplete")
    for row in route_checks:
        if not (row.get("rollbackExecuted") and row.get("restoredVerified")) and not (
            row.get("elevationBoundaryOnly") and row.get("protectedTargetBlocked")
        ) and not row.get("alreadyDesiredState"):
            reasons.append("per-route rollback or protected elevation proof missing")
            break
    expected_prefix = f"evidence/release-candidate/{manifest_hash}/ui/"
    for row in route_checks:
        tx = row.get("txId", "")
        relative = row.get("archivedEvidence", "")
        if not TX_ID_PATTERN.fullmatch(tx) or relative != expected_prefix + tx + ".json":
            reasons.append("per-route evidence archive path invalid")
            break
        archived = root / relative
        if not archived.is_file() or row.get("archivedSha256", "").upper() != sha256(archived):
            reasons.append("per-route evidence archive hash missing or mismatched")
            break
    all_checks = ui.get("allRouteChecks", [])
    if len(all_checks) != 73 or any(not row.get("passed") or not row.get("evidenceExists") or
                                     not row.get("verifyPassed") for row in all_checks):
        reasons.append("per-route diagnostic/action evidence incomplete")
    if not uat.get("allPassed") or uat.get("uiSmoke", {}).get("allRouteWorkflowsPassed") != 73:
        reasons.append("full UAT evidence incomplete")
    if uat.get("cliUatTotal", 0) < 10 or uat.get("cliUatPassed") != uat.get("cliUatTotal") or any(
        not row.get("selected") for row in uat.get("languageSwitchChecks", [])
    ) or len(uat.get("languageSwitchChecks", [])) < 3 or any(
        uat.get("staticAudit", {}).get(key) != 0 for key in ("stubMarkerCount", "bareButtonCount", "deadMenuCount")
    ):
        reasons.append("UAT CLI/language/static checks incomplete")
    reasons.extend(check_subfeature_evidence(root, head, manifest_hash, built_at))
    return reasons


def check_subfeature_evidence(root: Path, head: str, manifest_hash: str, built_at: datetime | None) -> list[str]:
    """Require an individually hashed, package-bound observation for every subfeature."""
    contracts_path = root / "docs" / "registry" / "feature-contracts.json"
    ledger_path = root / "evidence" / "release-candidate" / manifest_hash / "subfeature-verification.json"
    if not contracts_path.is_file() or not ledger_path.is_file():
        return ["package-bound 371-subfeature verification ledger missing"]
    try:
        contracts = load_json(contracts_path)
        ledger = load_json(ledger_path)
        ids = {sub["Id"] for route in contracts["contracts"] for sub in route["Subfeatures"]}
        entries = ledger["subfeatures"]
        if len(ids) != 371 or len(entries) != 371 or {item.get("featureId") for item in entries} != ids:
            return ["371-subfeature ledger inventory incomplete or duplicated"]
        base = f"evidence/release-candidate/{manifest_hash}/subfeatures/"
        paths = set()
        for item in entries:
            relative = item.get("evidenceRelativePath", "")
            if (item.get("result") != "PASS" or item.get("sourceCommit") != head or
                item.get("releaseManifestSha256", "").upper() != manifest_hash or
                not item.get("testIds") or not relative.startswith(base) or not relative.endswith(".json") or
                relative in paths or any(part in (".", "..") for part in Path(relative).parts) or
                built_at is None or utc(item["verifiedAtUtc"]) < built_at):
                return ["subfeature evidence is stale, incomplete, duplicated, or not package-bound"]
            paths.add(relative)
            path = root / relative
            if not path.is_file() or sha256(path) != item.get("evidenceSha256", "").upper():
                return ["subfeature evidence file/hash missing or mismatched"]
            observation = load_json(path)
            if observation.get("featureId") != item["featureId"] or observation.get("result") != "PASS":
                return ["subfeature observation does not match its contract"]
    except (OSError, ValueError, TypeError, KeyError, AttributeError):
        return ["371-subfeature evidence malformed"]
    return []


def load_json(path: Path) -> dict:
    return json.loads(path.read_text(encoding="utf-8-sig"))
