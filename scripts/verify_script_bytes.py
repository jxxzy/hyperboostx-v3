"""Verify the exact script bytes used by the runtime integrity manifest."""
import hashlib
import json
from pathlib import Path
import re
import sys

ROOT = Path(__file__).resolve().parents[1]


def verify(root: Path) -> list[str]:
    manifest = json.loads((root / "docs/registry/script-backend-manifest.json").read_text(encoding="utf-8"))
    entries = [(manifest["helperRelativePath"], manifest["helperSha256"])]
    entries.extend((item["relativePath"], item["sha256"]) for item in manifest["scripts"])
    errors = []
    seen = set()
    for name, expected in entries:
        if not re.fullmatch(r"[A-Za-z0-9_.-]+\.ps1", name) or name in seen:
            errors.append(f"Invalid or duplicate script name: {name}")
            continue
        seen.add(name)
        path = root / "scripts/backend" / name
        if not path.is_file():
            errors.append(f"Missing script: {name}")
            continue
        data = path.read_bytes()
        if b"\r" in data:
            errors.append(f"Non-LF line ending: {name}")
        if hashlib.sha256(data).hexdigest().upper() != expected.upper():
            errors.append(f"SHA-256 mismatch: {name}")
    return errors


if __name__ == "__main__":
    problems = verify(ROOT)
    if problems:
        print("\n".join(problems), file=sys.stderr)
        sys.exit(1)
    print("Script byte integrity verified.")
