"""Negative release-evidence tests using disposable files only."""

import json
import sys
import tempfile
import unittest
from datetime import datetime, timedelta, timezone
from pathlib import Path
from unittest.mock import patch

sys.path.insert(0, str(Path(__file__).resolve().parents[1] / "scripts"))
from release_provenance import ARTIFACTS, PAYLOAD, check_candidate, sha256
import validate_release_gates as gates
import verify_closure_evidence as closure_verifier


class ReleaseProvenanceTests(unittest.TestCase):
    def setUp(self):
        self.temp = tempfile.TemporaryDirectory()
        self.addCleanup(self.temp.cleanup)
        self.root = Path(self.temp.name)
        dist = self.root / "dist"
        publish = self.root / "artifacts" / "publish" / "win-x64"
        dist.mkdir(parents=True)
        publish.mkdir(parents=True)
        entries = []
        for name in ARTIFACTS:
            path = dist / name
            path.write_bytes(("artifact:" + name).encode())
            entries.append({"name": name, "sha256": sha256(path)})
        (dist / "SHA256SUMS.txt").write_text("".join(f"{item['sha256']}  {item['name']}\n" for item in entries), encoding="ascii")
        payload = {}
        for name in PAYLOAD:
            path = publish / name
            path.write_bytes(("payload:" + name).encode())
            payload[name] = sha256(path)
        self.head = "a" * 40
        now = datetime.now(timezone.utc)
        self.manifest = {"gitCommit": self.head, "generatedAtUtc": now.isoformat(), "artifacts": entries,
                         "sbom": {"sha256": entries[2]["sha256"]}, "payloadSha256": payload}
        manifest_path = dist / "release-manifest.json"
        manifest_path.write_text(json.dumps(self.manifest), encoding="utf-8")
        provenance = {"gitCommit": self.head, "releaseManifestSha256": sha256(manifest_path),
                      "executableSha256": payload["HyperBoostX.exe"]}
        archive_dir = self.root / "evidence" / "release-candidate" / provenance["releaseManifestSha256"] / "ui"
        archive_dir.mkdir(parents=True)
        sub_dir = archive_dir.parent / "subfeatures"
        sub_dir.mkdir()
        contract_routes = []
        sub_entries = []
        for number in range(371):
            feature_id = f"feature.{number:03d}"
            observation = sub_dir / f"{number:03d}.json"
            observation.write_text(json.dumps({"featureId": feature_id, "result": "PASS"}), encoding="utf-8")
            contract_routes.append({"Subfeatures": [{"Id": feature_id}]})
            sub_entries.append({"featureId": feature_id, "result": "PASS", "sourceCommit": self.head,
                                "releaseManifestSha256": provenance["releaseManifestSha256"],
                                "verifiedAtUtc": (now + timedelta(minutes=1)).isoformat(), "testIds": ["fixture.test"],
                                "evidenceRelativePath": observation.relative_to(self.root).as_posix(),
                                "evidenceSha256": sha256(observation)})
        contracts_dir = self.root / "docs" / "registry"
        contracts_dir.mkdir(parents=True)
        (contracts_dir / "feature-contracts.json").write_text(json.dumps({"contracts": contract_routes}), encoding="utf-8")
        (archive_dir.parent / "subfeature-verification.json").write_text(json.dumps({"subfeatures": sub_entries}), encoding="utf-8")
        route_checks = []
        for number in range(65):
            tx = f"{number:032x}"
            archive = archive_dir / f"{tx}.json"
            archive.write_text(json.dumps({"txId": tx}), encoding="utf-8")
            route_checks.append({"passed": True, "previewVerified": True, "verifyPassed": True,
                                 "evidenceExists": True, "rollbackExecuted": True, "restoredVerified": True,
                                 "txId": tx, "archivedEvidence": archive.relative_to(self.root).as_posix(),
                                 "archivedSha256": sha256(archive)})
        self.ui = {"measuredUtc": (now + timedelta(minutes=1)).isoformat(), "provenance": provenance.copy(),
                   "allRouteWorkflowsTotal": 73, "allRouteWorkflowsPassed": 73, "capabilityUnavailableCount": 0,
                   "actionableRoutesTotal": 65, "actionableRoutesPassed": 65,
                   "routeChecks": route_checks, "allRouteChecks": [{"passed": True, "evidenceExists": True,
                                                                       "verifyPassed": True} for _ in range(73)]}
        self.uat = {"completedUtc": (now + timedelta(minutes=2)).isoformat(), "provenance": provenance.copy(),
                    "allPassed": True, "uiSmoke": {"allRouteWorkflowsPassed": 73}, "cliUatTotal": 10,
                    "cliUatPassed": 10, "languageSwitchChecks": [{"selected": True} for _ in range(3)],
                    "staticAudit": {"stubMarkerCount": 0, "bareButtonCount": 0, "deadMenuCount": 0}}

    def errors(self):
        return check_candidate(self.root, self.head, self.manifest, self.ui, self.uat)

    def test_matching_candidate(self):
        self.assertEqual([], self.errors())

    def test_tampered_artifact_or_checksum_is_rejected(self):
        (self.root / "dist" / ARTIFACTS[0]).write_bytes(b"tampered")
        self.assertIn("artifact hash/manifest/checksum mismatch", " ".join(self.errors()))

    def test_old_or_unbound_ui_evidence_is_rejected(self):
        self.ui["measuredUtc"] = (datetime.now(timezone.utc) - timedelta(days=1)).isoformat()
        self.ui["provenance"]["releaseManifestSha256"] = "0" * 64
        self.assertIn("predates", " ".join(self.errors()))
        self.assertIn("not bound", " ".join(self.errors()))

    def test_different_executable_is_rejected(self):
        self.ui["provenance"]["executableSha256"] = "0" * 64
        self.assertIn("executable differs", " ".join(self.errors()))

    def test_incomplete_or_capability_unavailable_report_is_rejected(self):
        self.ui["capabilityUnavailableCount"] = 3
        self.ui["routeChecks"] = []
        self.uat["allPassed"] = False
        self.assertIn("strict 73-route", " ".join(self.errors()))
        self.assertIn("per-route", " ".join(self.errors()))
        self.assertIn("full UAT", " ".join(self.errors()))

    def test_incomplete_manifest_is_rejected(self):
        self.manifest.pop("payloadSha256")
        self.assertIn("published payload hash mismatch", " ".join(self.errors()))

    def test_missing_or_tampered_rollback_evidence_is_rejected(self):
        row = self.ui["routeChecks"][0]
        (self.root / row["archivedEvidence"]).write_text("{}", encoding="utf-8")
        row["restoredVerified"] = False
        self.assertIn("rollback", " ".join(self.errors()))
        self.assertIn("archive hash", " ".join(self.errors()))

    def test_missing_subfeature_evidence_is_rejected(self):
        ledger = self.root / "evidence" / "release-candidate" / self.ui["provenance"]["releaseManifestSha256"] / "subfeature-verification.json"
        ledger.unlink()
        self.assertIn("371-subfeature verification ledger missing", " ".join(self.errors()))

    def test_malformed_subfeature_ledger_is_rejected(self):
        ledger = self.root / "evidence" / "release-candidate" / self.ui["provenance"]["releaseManifestSha256"] / "subfeature-verification.json"
        ledger.write_text('{"subfeatures":"forged"}', encoding="utf-8")
        self.assertIn("371-subfeature", " ".join(self.errors()))

    def test_forged_closed_ledger_cannot_close_environment_gate(self):
        blockers = [{"blockerId": bid, "actualStatus": "Closed"} for bid in (
            "BLK-SIGN-001", "BLK-ETW-002", "BLK-VM-003", "BLK-HW-004", "BLK-SOAK-005")]
        with patch.object(gates, "ROOT", self.root), patch.object(gates, "MANIFEST", self.root / "dist" / "release-manifest.json"):
            passed, reason = gates.check_environment_qualification(self.head, blockers)
            self.assertFalse(passed)
            self.assertIn("closure manifest", reason)
            closure = self.root / "evidence" / "closure-manifest.json"
            closure.parent.mkdir(exist_ok=True)
            closure.write_text(json.dumps({"gitCommit": "old", "externalQualificationComplete": True}), encoding="utf-8")
            (closure.parent / "SHA256SUMS.txt").write_text("", encoding="ascii")
            self.manifest["signatures"] = [{"file": name, "status": "Valid", "timestamper": "fixture"} for name in
                                           ("HyperBoostX.exe", "hbx.exe", "HyperBoostX.Worker.exe", "HyperBoostX-v3-Setup-x64.exe")]
            (self.root / "dist" / "release-manifest.json").write_text(json.dumps(self.manifest), encoding="utf-8")
            passed, reason = gates.check_environment_qualification(self.head, blockers)
            self.assertFalse(passed)
            self.assertIn("stale", reason)

    def test_forged_signing_text_cannot_close_signing_blocker(self):
        signing = self.root / "evidence" / "BLK-SIGN-001"
        signing.mkdir(parents=True)
        for name in ("signing-command.txt", "signature-report.txt", "certificate-chain.txt",
                     "require-signed-result.txt", "checksums.txt"):
            (signing / name).write_text("Status Valid\nchain line\n\"AllSigned\": true\nExitCode=0\n", encoding="utf-8")
        with patch.object(closure_verifier, "EVIDENCE", self.root / "evidence"):
            self.assertFalse(closure_verifier.verify_blk_sign()["verified"])


if __name__ == "__main__":
    unittest.main()
