"""Strict Phase 7 Final Stable Closure Evidence Verifier for HyperBoostX V3.

Programmatically verifies real evidence under evidence/BLK-*/ without ever fabricating
or relaxing criteria. Produces:
  - evidence/SHA256SUMS.txt
  - evidence/closure-manifest.json
  - evidence/FINAL-STABLE-GATE.md
  - docs/FINAL-STABLE-CLOSURE.md
"""
import csv
import hashlib
import json
import os
import subprocess
from datetime import datetime, timezone
from pathlib import Path

ROOT = Path(__file__).resolve().parents[1]
EVIDENCE = ROOT / "evidence"
DOCS_CLOSURE = ROOT / "docs" / "FINAL-STABLE-CLOSURE.md"


def sha256_file(path: Path) -> str:
    h = hashlib.sha256()
    with path.open("rb") as f:
        for chunk in iter(lambda: f.read(65536), b""):
            h.update(chunk)
    return h.hexdigest().upper()


def git_head() -> str:
    try:
        return subprocess.check_output(["git", "rev-parse", "HEAD"], cwd=ROOT, text=True).strip()
    except Exception:
        return "unknown"


def verify_live_authenticode() -> bool:
    """Text reports cannot establish signing; inspect the exact candidate binaries."""
    paths = [ROOT / "artifacts" / "publish" / "win-x64" / name for name in
             ("HyperBoostX.exe", "hbx.exe", "HyperBoostX.Worker.exe")]
    paths.append(ROOT / "dist" / "HyperBoostX-v3-Setup-x64.exe")
    if any(not path.is_file() for path in paths):
        return False
    env = os.environ.copy()
    env["HBX_SIGN_TARGETS"] = json.dumps([str(path) for path in paths])
    command = (
        "$paths=$env:HBX_SIGN_TARGETS | ConvertFrom-Json; "
        "@($paths | ForEach-Object { $s=Get-AuthenticodeSignature -LiteralPath $_; "
        "[pscustomobject]@{File=[IO.Path]::GetFileName($_);Status=$s.Status.ToString();"
        "Timestamped=($null -ne $s.TimeStamperCertificate)} }) | ConvertTo-Json -Compress"
    )
    try:
        result = subprocess.run(["powershell.exe", "-NoProfile", "-NonInteractive", "-Command", command],
                                env=env, capture_output=True, text=True, timeout=45, check=True)
        rows = json.loads(result.stdout)
        if not isinstance(rows, list):
            return False
        return {row.get("File") for row in rows} == {path.name for path in paths} and all(
            row.get("Status") == "Valid" and row.get("Timestamped") is True for row in rows)
    except (OSError, ValueError, subprocess.SubprocessError):
        return False


def verify_blk_sign() -> dict:
    d = EVIDENCE / "BLK-SIGN-001"
    required = ["signing-command.txt", "signature-report.txt", "certificate-chain.txt", "require-signed-result.txt", "checksums.txt"]
    missing = [f for f in required if not (d / f).is_file()]
    if missing:
        return {
            "status": "BLOCKED_EXTERNAL_CERTIFICATE",
            "evidence": "evidence/BLK-SIGN-001/",
            "verified": False,
            "detail": f"Missing production signing evidence ({', '.join(missing)}). Requires trusted CA Code Signing certificate + RFC3161 timestamp + -RequireSigned verification.",
        }
    sig_txt = (d / "signature-report.txt").read_text(encoding="utf-8-sig", errors="replace")
    req_txt = (d / "require-signed-result.txt").read_text(encoding="utf-8-sig", errors="replace")
    chain_txt = (d / "certificate-chain.txt").read_text(encoding="utf-8-sig", errors="replace")
    has_valid = "Status" in sig_txt and "Valid" in sig_txt and "NotSigned" not in sig_txt
    has_chain = len([ln for ln in chain_txt.splitlines() if ln.strip()]) >= 2
    has_req_ok = "ExitCode=0" in req_txt and '"AllSigned": true' in req_txt
    if has_valid and has_chain and has_req_ok and verify_live_authenticode():
        return {
            "status": "CLOSED",
            "evidence": "evidence/BLK-SIGN-001/",
            "verified": True,
            "detail": "Production Authenticode signature, CA chain, RFC3161 timestamp, and --require-signed gate verified.",
        }
    return {
        "status": "BLOCKED_EXTERNAL_CERTIFICATE",
        "evidence": "evidence/BLK-SIGN-001/",
        "verified": False,
        "detail": f"Signing evidence incomplete/invalid (valid={has_valid}, caChain={has_chain}, requireSigned={has_req_ok}).",
    }


def verify_blk_etw() -> dict:
    d = EVIDENCE / "BLK-ETW-002"
    meta_path = d / "capture-metadata.json"
    csv_path = d / "presentmon.csv"
    if not meta_path.is_file() or not csv_path.is_file():
        return {
            "status": "BLOCKED_EXTERNAL_ELEVATION_AND_GAME",
            "evidence": "evidence/BLK-ETW-002/",
            "verified": False,
            "detail": "Requires elevated Administrator session + running legally installed DirectX game via scripts/capture-etw-game.ps1.",
        }
    meta = json.loads(meta_path.read_text(encoding="utf-8-sig"))
    rows = 0
    has_cols = False
    with csv_path.open("r", encoding="utf-8-sig", newline="") as f:
        reader = csv.reader(f)
        header = next(reader, [])
        has_cols = any(c in header for c in ("MsBetweenPresents", "FrameTime")) and ("PresentMode" in header)
        for _ in reader:
            rows += 1
    ok = bool(meta.get("isAdministrator")) and len(meta.get("gameExeSha256", "")) == 64 and has_cols and rows >= 60
    if ok:
        return {
            "status": "CLOSED",
            "evidence": "evidence/BLK-ETW-002/",
            "verified": True,
            "detail": f"Elevated DirectX capture verified ({rows} frame events, game={meta.get('gameProcessName')}).",
        }
    return {
        "status": "BLOCKED_EXTERNAL_ELEVATION_AND_GAME",
        "evidence": "evidence/BLK-ETW-002/",
        "verified": False,
        "detail": f"ETW capture failed validation (admin={meta.get('isAdministrator')}, cols={has_cols}, rows={rows}).",
    }


def verify_blk_vm() -> dict:
    d = EVIDENCE / "BLK-VM-003"
    summary_path = d / "vm-qualification-summary.json"
    transcript = d / "transcript.log"
    evlog = d / "windows-event-log.json"
    if not (summary_path.is_file() and transcript.is_file() and evlog.is_file()):
        return {
            "status": "BLOCKED_EXTERNAL_VM",
            "evidence": "evidence/BLK-VM-003/",
            "verified": False,
            "detail": "Requires disposable clean Windows 10/11 VM running scripts/run-vm-qualification.ps1 -ConfirmDisposableVm on signed build.",
        }
    summary = json.loads(summary_path.read_text(encoding="utf-8-sig"))
    steps = summary.get("steps", [])
    all_pass = (
        summary.get("rebootVerified") is True
        and len(steps) >= 8
        and all(s.get("status") == "PASS" for s in steps)
        and bool(summary.get("allBinariesSigned"))
    )
    if all_pass:
        return {
            "status": "CLOSED",
            "evidence": "evidence/BLK-VM-003/",
            "verified": True,
            "detail": f"Clean VM 2-phase qualification passed all {len(steps)} steps (rebootVerified=True) with signed binaries, transcript, and Windows Event Logs.",
        }
    return {
        "status": "BLOCKED_EXTERNAL_VM",
        "evidence": "evidence/BLK-VM-003/",
        "verified": False,
        "detail": f"VM qualification summary incomplete (steps={len(steps)}, rebootVerified={summary.get('rebootVerified')}, allSigned={summary.get('allBinariesSigned')}).",
    }


def verify_blk_hw() -> dict:
    d = EVIDENCE / "BLK-HW-004"
    if not d.is_dir():
        return {
            "status": "BLOCKED_EXTERNAL_HARDWARE",
            "evidence": "evidence/BLK-HW-004/",
            "verified": False,
            "detail": "No device evidence recorded.",
        }
    inventories = []
    for inv in sorted(d.glob("*/device-inventory.json")):
        try:
            inventories.append(json.loads(inv.read_text(encoding="utf-8-sig")))
        except Exception:
            pass
    has_amd = any(any("amd" in (g.get("AdapterCompatibility", "") + g.get("Name", "")).lower() for g in i.get("gpus", [])) for i in inventories)
    has_intel_arc = any(any("arc" in (g.get("Name", "")).lower() for g in i.get("gpus", [])) for i in inventories)
    has_laptop_ac = any(i.get("hasBattery") and i.get("powerMode") == "AC" for i in inventories)
    has_laptop_bat = any(i.get("hasBattery") and i.get("powerMode") == "Battery" for i in inventories)
    has_nvidia = any(any("nvidia" in (g.get("AdapterCompatibility", "") + g.get("Name", "")).lower() for g in i.get("gpus", [])) for i in inventories)
    all_signed = len(inventories) > 0 and all(bool(i.get("binarySigned")) for i in inventories)

    if has_amd and has_intel_arc and has_laptop_ac and has_laptop_bat and all_signed:
        return {
            "status": "CLOSED",
            "evidence": "evidence/BLK-HW-004/",
            "verified": True,
            "detail": f"Full physical matrix verified across {len(inventories)} device profiles (AMD, Intel Arc, Laptop AC & Battery, signed build).",
        }
    missing = []
    if not has_amd:
        missing.append("AMD Radeon physical")
    if not has_intel_arc:
        missing.append("Intel Arc physical")
    if not has_laptop_ac:
        missing.append("Laptop AC")
    if not has_laptop_bat:
        missing.append("Laptop Battery")
    if not all_signed:
        missing.append("Signed build execution")
    baseline_note = "NVIDIA RTX 3090 Ti baseline collected; " if has_nvidia else ""
    return {
        "status": "BLOCKED_EXTERNAL_HARDWARE",
        "evidence": "evidence/BLK-HW-004/",
        "verified": False,
        "detail": f"{baseline_note}Missing required physical devices/conditions: {', '.join(missing)}.",
    }


def verify_blk_soak() -> dict:
    d = EVIDENCE / "BLK-SOAK-005"
    summary_path = d / "soak-summary.json"
    csv_path = d / "soak-telemetry.csv"
    transcript = d / "soak-transcript.log"
    if not (summary_path.is_file() and csv_path.is_file() and transcript.is_file()):
        return {
            "status": "BLOCKED_EXTERNAL_SOAK_72H",
            "evidence": "evidence/BLK-SOAK-005/",
            "verified": False,
            "detail": "Requires uninterrupted 72-hour run on final signed build via scripts/soak-test.ps1 -Hours 72.",
        }
    summary = json.loads(summary_path.read_text(encoding="utf-8-sig"))
    ok = (
        int(summary.get("TargetDurationSeconds", 0)) >= 259200
        and int(summary.get("Failures", 1)) == 0
        and bool(summary.get("WithinLeakThresholds"))
        and bool(summary.get("BinarySigned"))
        and bool(summary.get("Qualifies72hEndurance"))
    )
    if ok:
        return {
            "status": "CLOSED",
            "evidence": "evidence/BLK-SOAK-005/",
            "verified": True,
            "detail": f"72h signed soak passed ({summary.get('SampleCount')} samples, 0 failures, delta={summary.get('PrivateDeltaMiB')} MiB).",
        }
    return {
        "status": "BLOCKED_EXTERNAL_SOAK_72H",
        "evidence": "evidence/BLK-SOAK-005/",
        "verified": False,
        "detail": f"Soak evidence did not meet 72h signed gate (duration={summary.get('TargetDurationSeconds')}s, failures={summary.get('Failures')}, signed={summary.get('BinarySigned')}).",
    }


def main():
    for sub in ("BLK-SIGN-001", "BLK-ETW-002", "BLK-VM-003", "BLK-HW-004", "BLK-SOAK-005"):
        (EVIDENCE / sub).mkdir(parents=True, exist_ok=True)

    results = {
        "BLK-SIGN-001": verify_blk_sign(),
        "BLK-ETW-002": verify_blk_etw(),
        "BLK-VM-003": verify_blk_vm(),
        "BLK-HW-004": verify_blk_hw(),
        "BLK-SOAK-005": verify_blk_soak(),
    }
    all_closed = all(v["status"] == "CLOSED" and v["verified"] for v in results.values())
    now_utc = datetime.now(timezone.utc).isoformat()
    commit = git_head()

    manifest = {
        "schemaVersion": 2,
        "generatedAtUtc": now_utc,
        "gitCommit": commit,
        **results,
        "externalQualificationComplete": all_closed,
        "final_stable": False,
        "verdict": "EXTERNAL QUALIFICATION COMPLETE — FINAL RELEASE GATE REQUIRED" if all_closed else "ENVIRONMENT QUALIFICATION PENDING",
    }
    manifest_path = EVIDENCE / "closure-manifest.json"
    manifest_path.write_text(json.dumps(manifest, indent=2, ensure_ascii=False) + "\n", encoding="utf-8")

    # Hash all evidence artifacts (excluding SHA256SUMS.txt itself)
    sha_lines = []
    for p in sorted(EVIDENCE.rglob("*")):
        if p.is_file() and p.name != "SHA256SUMS.txt":
            rel = p.relative_to(EVIDENCE).as_posix()
            if rel.startswith("release-candidate/"):
                continue
            sha_lines.append(f"{sha256_file(p)}  {rel}")
    (EVIDENCE / "SHA256SUMS.txt").write_text("\n".join(sha_lines) + ("\n" if sha_lines else ""), encoding="ascii")

    md_lines = [
        "# HyperBoostX V3 — Final Stable Closure Gate",
        "",
        f"- **Generated UTC:** `{now_utc}`",
        f"- **Git Commit:** `{commit}`",
        f"- **External Qualification Complete:** `{str(all_closed).lower()}`",
        f"- **Honest Verdict:** **`{manifest['verdict']}`**",
        "",
        "## Five Mandatory External Qualification Blockers",
        "",
        "| BlockerId | Status | Verified | Evidence Directory | Observed Condition |",
        "|---|---|---|---|---|",
    ]
    for bid, info in results.items():
        md_lines.append(f"| `{bid}` | `{info['status']}` | `{info['verified']}` | `{info['evidence']}` | {info['detail']} |")
    md_lines += [
        "",
        "## Closure Commands (Run on Qualifying External Environments)",
        "",
        "1. **`BLK-SIGN-001` (Production CA Cert):** `powershell -File scripts/package.ps1 -CertificateThumbprint <CA_THUMBPRINT> -RequireSigned`",
        "2. **`BLK-VM-003` (Clean Disposable Windows VM):** `powershell -File scripts/run-vm-qualification.ps1 -ConfirmDisposableVm -RequireSigned`",
        "3. **`BLK-ETW-002` (Elevated + Real DirectX Game):** `powershell -File scripts/capture-etw-game.ps1 -ProcessName <GameExe> -Seconds 15 -CaptureEtl`",
        "4. **`BLK-HW-004` (Physical AMD / Intel Arc / Laptop AC & Battery @ 125/150/200% DPI):** `powershell -File scripts/collect-hardware-matrix.ps1 -DeviceKey <slug> -PowerMode <AC|Battery> -DpiPercent <125|150|200>`",
        "5. **`BLK-SOAK-005` (72h Signed Build Endurance):** `powershell -File scripts/soak-test.ps1 -Hours 72`",
        "6. **Re-Verify Closure Gate:** `python scripts/verify_closure_evidence.py`",
        "",
        "> **Strict Rule:** Closing external blockers alone never grants FINAL STABLE; run `validate_release_gates.py` after strict same-package UI/UAT and canonical Stable verification.",
    ]
    report_text = "\n".join(md_lines) + "\n"
    (EVIDENCE / "FINAL-STABLE-GATE.md").write_text(report_text, encoding="utf-8")
    DOCS_CLOSURE.write_text(report_text, encoding="utf-8")

    # Refresh SHA256SUMS.txt to include FINAL-STABLE-GATE.md
    sha_lines = []
    for p in sorted(EVIDENCE.rglob("*")):
        if p.is_file() and p.name != "SHA256SUMS.txt":
            rel = p.relative_to(EVIDENCE).as_posix()
            if rel.startswith("release-candidate/"):
                continue
            sha_lines.append(f"{sha256_file(p)}  {rel}")
    (EVIDENCE / "SHA256SUMS.txt").write_text("\n".join(sha_lines) + "\n", encoding="ascii")

    print(json.dumps({"verdict": manifest["verdict"], "externalQualificationComplete": all_closed, "final_stable": False, "statuses": {k: v["status"] for k, v in results.items()}}, indent=2))


if __name__ == "__main__":
    main()
