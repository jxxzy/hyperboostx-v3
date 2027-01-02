"""Collect genuine, fail-closed, package-bound 371-subfeature verification evidence from an xUnit TRX run.

Never synthesizes PASS results from static labels or route-primary success.
Requires:
  1. A real xUnit TRX test log generated AFTER dist/release-manifest.json's generatedAtUtc.
  2. Zero failed or skipped tests in the TRX for any declared subfeature TestId.
  3. Exact 1-to-1 coverage of all 371 subfeatures in docs/registry/feature-contracts.json,
     with every declared TestId matched against actual Passed TRX execution records.
Writes:
  - evidence/release-candidate/<release-manifest-sha256>/subfeatures/<subfeature-id>.json (371 files)
  - evidence/release-candidate/<release-manifest-sha256>/subfeature-verification.json
"""

from __future__ import annotations

import argparse
import hashlib
import json
import subprocess
import sys
import xml.etree.ElementTree as ET
from datetime import datetime, timezone
from pathlib import Path

from release_provenance import sha256, utc


TRX_NS = "{http://microsoft.com/schemas/VisualStudio/TeamTest/2010}"


def parse_trx(trx_path: Path) -> tuple[dict[str, list[dict]], datetime, int]:
    """Parse an xUnit TRX XML file into normalized method -> execution records, finish UTC, and total failed count."""
    if not trx_path.is_file():
        raise ValueError(f"TRX test result file not found: {trx_path}")
    tree = ET.parse(trx_path)
    root = tree.getroot()
    times = root.find(f"{TRX_NS}Times")
    if times is None or not times.attrib.get("finish"):
        raise ValueError("TRX is missing Times/@finish timestamp.")
    finish_utc = utc(times.attrib["finish"])

    # Map testId -> fully qualified className.methodName from TestDefinitions
    defs: dict[str, str] = {}
    for unit in root.findall(f".//{TRX_NS}TestDefinitions/{TRX_NS}UnitTest"):
        tid = unit.attrib.get("id", "")
        tm = unit.find(f"{TRX_NS}TestMethod")
        if tid and tm is not None:
            cls = tm.attrib.get("className", "").split(",", 1)[0].strip()
            name = tm.attrib.get("name", "").strip()
            if cls and name:
                defs[tid] = f"{cls}.{name}"

    by_key: dict[str, list[dict]] = {}
    non_passed = 0
    for res in root.findall(f".//{TRX_NS}Results/{TRX_NS}UnitTestResult"):
        outcome = res.attrib.get("outcome", "")
        if outcome != "Passed":
            non_passed += 1
        raw_name = res.attrib.get("testName", "").strip()
        tid = res.attrib.get("testId", "")
        fqn = defs.get(tid) or raw_name
        base = fqn.split("(", 1)[0].strip()
        record = {
            "testName": raw_name,
            "method": base,
            "outcome": outcome,
            "duration": res.attrib.get("duration", ""),
            "startTime": res.attrib.get("startTime", ""),
            "endTime": res.attrib.get("endTime", ""),
        }
        keys = {base}
        if base.startswith("HyperBoostX.Tests."):
            keys.add(base[len("HyperBoostX.Tests."):])
        parts = base.split(".")
        if len(parts) >= 2:
            keys.add(".".join(parts[-2:]))
        for key in keys:
            by_key.setdefault(key, []).append(record)
    return by_key, finish_utc, non_passed


def collect_subfeature_evidence(root: Path, trx_path: Path, git_commit: str | None = None) -> Path:
    manifest_path = root / "dist" / "release-manifest.json"
    contracts_path = root / "docs" / "registry" / "feature-contracts.json"
    if not manifest_path.is_file():
        raise ValueError(f"Release manifest missing: {manifest_path}")
    if not contracts_path.is_file():
        raise ValueError(f"Feature contracts missing: {contracts_path}")

    manifest = json.loads(manifest_path.read_text(encoding="utf-8-sig"))
    manifest_hash = sha256(manifest_path)
    built_at = utc(manifest["generatedAtUtc"])
    head = git_commit or subprocess.check_output(["git", "rev-parse", "HEAD"], cwd=root, text=True).strip()
    if manifest.get("gitCommit") != head:
        raise ValueError(f"Package gitCommit ({manifest.get('gitCommit')}) differs from HEAD ({head}).")

    exe_sha = manifest.get("payloadSha256", {}).get("HyperBoostX.exe", "").upper()
    if len(exe_sha) != 64:
        raise ValueError("Release manifest missing valid payloadSha256.HyperBoostX.exe.")

    trx_by_key, trx_finish_utc, non_passed = parse_trx(trx_path)
    if non_passed > 0:
        raise ValueError(f"TRX contains {non_passed} non-Passed test result(s); refusing to certify subfeatures.")
    if trx_finish_utc < built_at:
        raise ValueError(f"TRX finish time ({trx_finish_utc.isoformat()}) predates release package ({built_at.isoformat()}).")

    trx_sha = sha256(trx_path)
    contracts = json.loads(contracts_path.read_text(encoding="utf-8-sig"))
    sub_list = [
        (route.get("RouteName", ""), sub)
        for route in contracts.get("contracts", [])
        for sub in route.get("Subfeatures", [])
    ]
    if len(sub_list) != 371:
        raise ValueError(f"Expected 371 subfeatures in feature-contracts.json, found {len(sub_list)}.")

    # Fail-closed validation pass before writing any output files
    prepared: list[tuple[str, dict, list[str]]] = []
    seen_ids: set[str] = set()
    for route_name, sub in sub_list:
        fid = sub.get("Id", "").strip()
        if not fid or fid in seen_ids:
            raise ValueError(f"Missing or duplicate subfeature Id: '{fid}'")
        seen_ids.add(fid)
        declared_tids = list(sub.get("Evidence", {}).get("TestIds") or [])
        if not declared_tids:
            raise ValueError(f"Subfeature '{fid}' declares no behavioral TestIds.")
        observed_tests = []
        for tid in declared_tids:
            matches = trx_by_key.get(tid) or []
            if not matches:
                raise ValueError(f"Subfeature '{fid}' declared TestId '{tid}' did not execute in TRX.")
            failed_matches = [m for m in matches if m.get("outcome") != "Passed"]
            if failed_matches:
                raise ValueError(f"Subfeature '{fid}' TestId '{tid}' failed in TRX.")
            observed_tests.extend(matches)

        verified_utc = max(trx_finish_utc, built_at).isoformat()
        obs_payload = {
            "schemaVersion": 1,
            "featureId": fid,
            "routeName": route_name,
            "subfeatureName": sub.get("Name", ""),
            "provider": sub.get("Provider", ""),
            "command": sub.get("Command", ""),
            "handler": sub.get("Handler", ""),
            "actionId": sub.get("ActionId"),
            "honestStatus": sub.get("HonestStatus", ""),
            "maturity": sub.get("Maturity", ""),
            "result": "PASS",
            "sourceCommit": head,
            "releaseManifestSha256": manifest_hash,
            "executableSha256": exe_sha,
            "trxSha256": trx_sha,
            "verifiedAtUtc": verified_utc,
            "testIds": declared_tids,
            "observedTests": observed_tests,
        }
        prepared.append((fid, obs_payload, declared_tids))

    candidate_dir = root / "evidence" / "release-candidate" / manifest_hash
    sub_dir = candidate_dir / "subfeatures"
    sub_dir.mkdir(parents=True, exist_ok=True)

    ledger_entries = []
    for fid, obs_payload, declared_tids in prepared:
        safe_name = "".join(ch if (ch.isalnum() or ch in "._-") else "_" for ch in fid) + ".json"
        obs_path = sub_dir / safe_name
        obs_path.write_text(json.dumps(obs_payload, indent=2, ensure_ascii=False) + "\n", encoding="utf-8")
        rel = obs_path.relative_to(root).as_posix()
        ledger_entries.append({
            "featureId": fid,
            "routeName": obs_payload["routeName"],
            "result": "PASS",
            "sourceCommit": head,
            "releaseManifestSha256": manifest_hash,
            "verifiedAtUtc": obs_payload["verifiedAtUtc"],
            "testIds": declared_tids,
            "evidenceRelativePath": rel,
            "evidenceSha256": sha256(obs_path),
        })

    ledger_path = candidate_dir / "subfeature-verification.json"
    ledger_doc = {
        "schemaVersion": 1,
        "generatedBy": "scripts/collect_subfeature_evidence.py",
        "generatedAtUtc": datetime.now(timezone.utc).isoformat(),
        "sourceCommit": head,
        "releaseManifestSha256": manifest_hash,
        "executableSha256": exe_sha,
        "trxSha256": trx_sha,
        "trxFinishUtc": trx_finish_utc.isoformat(),
        "subfeatureCount": len(ledger_entries),
        "subfeatures": ledger_entries,
    }
    ledger_path.write_text(json.dumps(ledger_doc, indent=2, ensure_ascii=False) + "\n", encoding="utf-8")
    return ledger_path


def main() -> int:
    parser = argparse.ArgumentParser(description="Collect package-bound 371-subfeature TRX verification evidence.")
    parser.add_argument("--root", type=Path, default=Path(__file__).resolve().parents[1])
    parser.add_argument("--trx", type=Path, default=None)
    args = parser.parse_args()
    root = args.root.resolve()
    trx = (args.trx or (root / "artifacts" / "test-results" / "subfeature-verification.trx")).resolve()
    try:
        ledger_path = collect_subfeature_evidence(root, trx)
    except ValueError as exc:
        print(f"Subfeature evidence collection FAILED: {exc}", file=sys.stderr)
        return 1
    print(f"Subfeature evidence collected (371/371 PASS): {ledger_path}")
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
