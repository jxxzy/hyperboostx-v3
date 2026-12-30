import json
from collections import Counter
from pathlib import Path


ROOT = Path(__file__).resolve().parents[1]
MATRIX = ROOT / "docs" / "registry" / "requirement-traceability.json"
LEDGER = ROOT / "docs" / "registry" / "traceability-disposition-ledger.json"
CLOSURE = ROOT / "evidence" / "closure-manifest.json"
COMPLETE = "IMPLEMENTED_VERIFIED"
ACCEPTED_DISPOSITIONS = {
    "VERIFIED_SAFE_REPLACEMENT",
    "DUPLICATE_SPECIFICATION",
    "UNSAFE_BY_POLICY",
    "SOURCE_NOT_PROVIDED",
}
REQUIRED_INVENTORY = {
    "primaryRoutes": 73,
    "prototypeSubfeatures": 371,
    "galleryImageReferences": 81,
    "legacyActionMapEntries": 606,
}


def main():
    if not MATRIX.is_file():
        raise SystemExit("Stable gate failed: requirement traceability matrix is missing.")
    matrix = json.loads(MATRIX.read_text(encoding="utf-8-sig"))
    mismatches = {
        name: (expected, matrix.get("inventory", {}).get(name))
        for name, expected in REQUIRED_INVENTORY.items()
        if matrix.get("inventory", {}).get(name) != expected
    }
    if mismatches:
        raise SystemExit(f"Stable gate failed: source inventories do not match required coverage: {mismatches}")

    requirements = matrix.get("requirements", [])
    trace_fields = {
        "requirementId", "featureId", "uiComponent", "command", "backendHandler",
        "provider", "verification", "test", "evidence", "status",
    }
    malformed = [
        item.get("requirementId", "<missing ID>")
        for item in requirements
        if not trace_fields.issubset(item) or not item.get("requirementId") or not item.get("featureId")
    ]
    if malformed:
        raise SystemExit(f"Stable gate failed: {len(malformed)} requirements lack traceability fields.")
    if len({item["requirementId"] for item in requirements}) != len(requirements):
        raise SystemExit("Stable gate failed: requirement IDs are not unique.")

    ledger_map = {}
    if LEDGER.is_file():
        ledger = json.loads(LEDGER.read_text(encoding="utf-8-sig"))
        for entry in ledger.get("entries", []):
            if all(entry.get(k) for k in ("requirementId", "dispositionStatus", "canonicalTarget", "rationale", "evidence")):
                ledger_map[entry["requirementId"]] = entry

    closed_blockers = set()
    if CLOSURE.is_file():
        closure = json.loads(CLOSURE.read_text(encoding="utf-8-sig"))
        for k, v in closure.items():
            if isinstance(v, dict) and v.get("status") == "CLOSED" and v.get("verified") is True:
                closed_blockers.add(k)

    incomplete = []
    disposed_ok = Counter()
    for item in requirements:
        if not item.get("mandatory", True):
            continue
        rid = item["requirementId"]
        status = item.get("status", "MISSING_STATUS")
        if status == COMPLETE:
            if any(item.get(f) in {None, "", "NOT_MAPPED", "NOT_VERIFIED", "NOT_RECORDED"}
                   for f in ("uiComponent", "command", "backendHandler", "provider", "verification", "test", "evidence")):
                incomplete.append((rid, "MISSING_COMPLETE_FIELDS", item.get("requirement", "")))
            continue
        if status in ACCEPTED_DISPOSITIONS:
            le = ledger_map.get(rid)
            if le is not None and le.get("dispositionStatus") == status:
                disposed_ok[status] += 1
                continue
            incomplete.append((rid, "UNBACKED_DISPOSITION", item.get("requirement", "")))
            continue
        if status == "EXTERNAL_QUALIFICATION_REQUIRED":
            blk = item.get("blockerId") or (ledger_map.get(rid) or {}).get("blockerId")
            if blk and blk in closed_blockers:
                disposed_ok[f"CLOSED_VIA_{blk}"] += 1
                continue
            incomplete.append((rid, f"EXTERNAL_QUALIFICATION_REQUIRED({blk or 'NO_BLOCKER'})", item.get("requirement", "")))
            continue
        incomplete.append((rid, status, item.get("requirement", "")))

    if incomplete:
        counts = Counter(st for _, st, _ in incomplete)
        print(f"Stable gate FAILED: {len(incomplete)} mandatory requirements remain open.")
        print("Open status counts: " + ", ".join(f"{key}={value}" for key, value in sorted(counts.items())))
        if disposed_ok:
            print("Accepted disposition counts: " + ", ".join(f"{key}={value}" for key, value in sorted(disposed_ok.items())))
        for rid, st, req in incomplete[:20]:
            print(f"- {rid}: {st} — {req[:140]}")
        raise SystemExit(1)

    print(
        f"Stable gate PASSED: all {len(requirements)} mandatory requirements verified or formally disposed "
        f"(dispositions={dict(sorted(disposed_ok.items()))})."
    )


if __name__ == "__main__":
    main()
