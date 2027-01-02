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
import collect_subfeature_evidence as sub_collector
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

    def _write_sample_trx(self, finish_utc: datetime, outcomes: dict[str, str]) -> Path:
        trx = self.root / "sample.trx"
        defs = []
        results = []
        for idx, (method, outcome) in enumerate(outcomes.items(), 1):
            tid = f"00000000-0000-0000-0000-{idx:012d}"
            cls, _, mname = method.rpartition(".")
            defs.append(
                f'<UnitTest name="{mname}" id="{tid}"><TestMethod className="HyperBoostX.Tests.{cls}" name="{mname}" /></UnitTest>'
            )
            results.append(
                f'<UnitTestResult testId="{tid}" testName="HyperBoostX.Tests.{method}" outcome="{outcome}" '
                f'duration="00:00:00.010" startTime="{finish_utc.isoformat()}" endTime="{finish_utc.isoformat()}" />'
            )
        xml = (
            '<?xml version="1.0" encoding="utf-8"?>'
            '<TestRun xmlns="http://microsoft.com/schemas/VisualStudio/TeamTest/2010">'
            f'<Times finish="{finish_utc.isoformat()}" />'
            f'<TestDefinitions>{"".join(defs)}</TestDefinitions>'
            f'<Results>{"".join(results)}</Results>'
            '</TestRun>'
        )
        trx.write_text(xml, encoding="utf-8")
        return trx

    def _write_371_contracts(self, test_id: str) -> None:
        contracts = {
            "contracts": [
                {
                    "RouteName": f"Route{i}",
                    "Subfeatures": [
                        {
                            "Id": f"feature.{i:03d}",
                            "Name": f"Sub {i}",
                            "Provider": "NativeProvider",
                            "Command": "ScanCommand",
                            "Handler": "Handler",
                            "ActionId": None,
                            "HonestStatus": "REAL_ANALYSIS",
                            "Maturity": "M2_RealAnalysis",
                            "Evidence": {"TestIds": [test_id]},
                        }
                    ],
                }
                for i in range(371)
            ]
        }
        (self.root / "docs" / "registry" / "feature-contracts.json").write_text(
            json.dumps(contracts), encoding="utf-8"
        )

    def test_subfeature_collector_fails_closed_on_failed_missing_or_stale_trx(self):
        self._write_371_contracts("FixtureTests.VerifyBehavior")
        built_at = datetime.fromisoformat(self.manifest["generatedAtUtc"])

        # 1. Failed test in TRX must be rejected
        failed_trx = self._write_sample_trx(built_at + timedelta(seconds=30), {"FixtureTests.VerifyBehavior": "Failed"})
        with self.assertRaises(ValueError):
            sub_collector.collect_subfeature_evidence(self.root, failed_trx, git_commit=self.head)

        # 2. Missing declared TestId must be rejected
        missing_trx = self._write_sample_trx(built_at + timedelta(seconds=30), {"FixtureTests.OtherTest": "Passed"})
        with self.assertRaises(ValueError):
            sub_collector.collect_subfeature_evidence(self.root, missing_trx, git_commit=self.head)

        # 3. Stale TRX predating release-manifest must be rejected
        stale_trx = self._write_sample_trx(built_at - timedelta(minutes=5), {"FixtureTests.VerifyBehavior": "Passed"})
        with self.assertRaises(ValueError):
            sub_collector.collect_subfeature_evidence(self.root, stale_trx, git_commit=self.head)

        # 4. Valid post-package TRX produces ledger that passes check_candidate cleanly
        valid_trx = self._write_sample_trx(built_at + timedelta(seconds=30), {"FixtureTests.VerifyBehavior": "Passed"})
        ledger_path = sub_collector.collect_subfeature_evidence(self.root, valid_trx, git_commit=self.head)
        self.assertTrue(ledger_path.is_file())
        self.assertEqual([], self.errors())

    def test_stale_commit_or_tampered_subfeature_observation_is_rejected(self):
        manifest_hash = self.ui["provenance"]["releaseManifestSha256"]
        ledger_path = self.root / "evidence" / "release-candidate" / manifest_hash / "subfeature-verification.json"
        ledger = json.loads(ledger_path.read_text(encoding="utf-8"))
        # Tamper first observation JSON
        obs_path = self.root / ledger["subfeatures"][0]["evidenceRelativePath"]
        obs_path.write_text(json.dumps({"featureId": "forged", "result": "PASS"}), encoding="utf-8")
        self.assertIn("subfeature evidence file/hash missing or mismatched", " ".join(self.errors()))
        # Wrong sourceCommit in ledger
        ledger["subfeatures"][0]["sourceCommit"] = "b" * 40
        ledger_path.write_text(json.dumps(ledger), encoding="utf-8")
        self.assertIn("stale, incomplete, duplicated, or not package-bound", " ".join(self.errors()))

    def test_local_and_elevation_tx_ids_accepted_and_invalid_tx_rejected(self):
        manifest_hash = self.ui["provenance"]["releaseManifestSha256"]
        archive_dir = self.root / "evidence" / "release-candidate" / manifest_hash / "ui"
        for idx, tx in ((0, "local-a1b2c3d4e5f607"), (1, "elev-a1b2c3d4e5f6078")):
            archive = archive_dir / f"{tx}.json"
            archive.write_text(json.dumps({"txId": tx}), encoding="utf-8")
            self.ui["routeChecks"][idx]["txId"] = tx
            self.ui["routeChecks"][idx]["archivedEvidence"] = archive.relative_to(self.root).as_posix()
            self.ui["routeChecks"][idx]["archivedSha256"] = sha256(archive)
        self.assertEqual([], self.errors())

        self.ui["routeChecks"][2]["txId"] = "../escape"
        self.ui["routeChecks"][2]["archivedEvidence"] = (
            f"evidence/release-candidate/{manifest_hash}/ui/../escape.json"
        )
        self.assertIn("per-route evidence archive path invalid", " ".join(self.errors()))


if __name__ == "__main__":
    unittest.main()
