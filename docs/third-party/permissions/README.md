# Third-Party Permissions Evidence Directory

This directory stores written license or redistribution permissions from third-party copyright holders before any third-party source code or binary may be copied into or bundled with HyperBoostX V3.

## Current Status (Verified on Disk)

- **Bundled third-party tool binaries:** `0`
- **Copied third-party tool source files:** `0`
- **Written redistribution permissions currently archived in repository:** `None`

All **21 external tool integrations** declared in [`src/HyperBoostX.Core/ExternalTools.cs`](../../src/HyperBoostX.Core/ExternalTools.cs) enforce `MayBundle = false` and operate strictly as:

1. Local allowlisted executable detection (`ExternalToolDetection`),
2. Consented evidence file import with SHA-256 provenance and redaction (`ExternalEvidenceImporter` + `ExternalToolAdapters`),
3. Official HTTPS website link or explicitly consented external application launch (`ExternalToolLauncher`).

## Gate for Any Future Bundling

Before placing third-party source under `third_party/` or bundling a binary in `dist/`, archive written permission evidence in this folder documenting:

- Copyright owner and repository/source URL,
- Exact commit hash or version,
- License text and scope of grant (modification, derivative work, source redistribution, binary redistribution, commercial/member use, trademark/logo use),
- Required attribution and notice files,
- Verification tests executed after integration.

No permission record may be fabricated or inferred from marketing pages or informal notes.
