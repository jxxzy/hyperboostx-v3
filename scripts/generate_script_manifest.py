import json
import hashlib
import pathlib
from datetime import datetime, timezone

ROOT = pathlib.Path(__file__).resolve().parents[1]
BACKEND_DIR = ROOT / "scripts" / "backend"
CONTRACT_CS = ROOT / "src" / "HyperBoostX.Core" / "SecureScriptContract.cs"
OUT_MANIFEST = ROOT / "docs" / "registry" / "script-backend-manifest.json"


def sha256_file(path: pathlib.Path) -> str:
    h = hashlib.sha256()
    with path.open("rb") as f:
        for chunk in iter(lambda: f.read(65536), b""):
            h.update(chunk)
    return h.hexdigest().upper()


def main():
    import re
    txt = CONTRACT_CS.read_text(encoding="utf-8-sig")
    # Parse new("script.xxx", "Domain", "file.ps1", "desc", mutates, elevated, rollback, timeout, [...])
    pattern = re.compile(
        r'new\("(script\.[^"]+)",\s*"[^"]+",\s*"([^"]+\.ps1)",\s*"[^"]+",\s*(true|false),\s*(true|false),\s*(true|false),',
        re.MULTILINE
    )
    entries = []
    for m in pattern.finditer(txt):
        action_id, rel_path, mut_s, elev_s, rb_s = m.groups()
        fp = BACKEND_DIR / rel_path
        if not fp.is_file():
            raise FileNotFoundError(f"Missing allowlisted script: {fp}")
        entries.append({
            "actionId": action_id,
            "relativePath": rel_path,
            "sha256": sha256_file(fp),
            "requiresElevation": elev_s == "true",
            "mutatesSystem": mut_s == "true",
            "supportsRollback": rb_s == "true",
        })

    common_path = BACKEND_DIR / "_common.ps1"
    if not common_path.is_file():
        raise FileNotFoundError(f"Missing helper script: {common_path}")

    manifest = {
        "schemaVersion": 1,
        "generatedAtUtc": datetime.now(timezone.utc).isoformat().replace("+00:00", "Z"),
        "helperRelativePath": "_common.ps1",
        "helperSha256": sha256_file(common_path),
        "scripts": entries,
    }
    OUT_MANIFEST.parent.mkdir(parents=True, exist_ok=True)
    OUT_MANIFEST.write_text(json.dumps(manifest, indent=2) + "\n", encoding="utf-8")
    print(f"Generated {OUT_MANIFEST} with helper + {len(entries)} scripts.")


if __name__ == "__main__":
    main()
