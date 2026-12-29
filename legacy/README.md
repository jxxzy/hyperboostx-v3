# Legacy source archive

This directory preserves historical HyperBoostX source snapshots imported from the canonical legacy repository `https://github.com/jxxzy/HyperBoostX.git` using Git subtree imports without squashing history.

| Directory | Upstream tag |
|---|---|
| `legacy/v1/` | `v1.0.0` |
| `legacy/v1.1/` | `v1.1.0` |
| `legacy/v1.2/` | `v1.2.0` |
| `legacy/v1.3/` | `v1.3.0` |
| `legacy/v2.0/` | `v2.0.0` |
| `legacy/v2.10/` | `v2.10.0` |

The legacy archive is provenance/reference material. The V3 application remains at repository root under `src/`, with its own typed providers, ActionEngine, worker, tests, and release gates. Legacy code is not automatically loaded or executed by V3.

Before redistributing a release, run the repository secret, binary, license, and SBOM checks over both root V3 source and this archive.
