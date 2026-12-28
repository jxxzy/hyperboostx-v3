import hashlib
import json
from datetime import datetime, timezone
from pathlib import Path


ROOT = Path(__file__).resolve().parents[1]
OUT = ROOT / "dist" / "SBOM.cdx.json"


def main():
    components = {}
    for lock_path in sorted((ROOT / "src").glob("*/packages.lock.json")):
        project = lock_path.parent.name
        data = json.loads(lock_path.read_text(encoding="utf-8-sig"))
        for framework, pkgs in data.get("dependencies", {}).items():
            for name, meta in pkgs.items():
                if meta.get("type") == "Project":
                    continue
                version = meta.get("resolved") or meta.get("requested") or "unknown"
                key = (name, version)
                entry = components.setdefault(
                    key,
                    {
                        "type": "library",
                        "name": name,
                        "version": version,
                        "purl": f"pkg:nuget/{name}@{version}",
                        "hashes": [],
                        "properties": [{"name": "hbx:projects", "value": project}],
                    },
                )
                content_hash = meta.get("contentHash")
                if content_hash and not entry["hashes"]:
                    entry["hashes"].append({"alg": "SHA-512", "content": content_hash})
                projects = set(entry["properties"][0]["value"].split(","))
                projects.add(project)
                entry["properties"][0]["value"] = ",".join(sorted(projects))

    sbom = {
        "bomFormat": "CycloneDX",
        "specVersion": "1.5",
        "version": 1,
        "metadata": {
            "timestamp": datetime.now(timezone.utc).isoformat(),
            "component": {
                "type": "application",
                "name": "HyperBoostX",
                "version": "3.0.0",
                "description": "HyperBoostX V3 Windows Desktop Application (x64)",
            },
            "tools": [{"vendor": "HyperBoostX", "name": "scripts/generate_sbom.py", "version": "1.0"}],
        },
        "components": [components[k] for k in sorted(components)],
    }

    OUT.parent.mkdir(parents=True, exist_ok=True)
    OUT.write_text(json.dumps(sbom, indent=2, ensure_ascii=False) + "\n", encoding="utf-8")
    digest = hashlib.sha256(OUT.read_bytes()).hexdigest().upper()
    print(f"Generated {OUT} with {len(sbom['components'])} NuGet components (SHA-256: {digest}).")


if __name__ == "__main__":
    main()
