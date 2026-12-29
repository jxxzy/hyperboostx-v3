# HyperBoostX V3 — Tool Capability Coverage

- **Total Registered External Tools**: **21** (`ExternalToolRegistry.Definitions`)
- **Dedicated Typed Evidence Adapters**: **21 / 21** (zero tools without an adapter; catch-all generic `CompatibilityEvidenceAdapter` retired and replaced with domain-specific parsers)
- **Bundled Third-Party Binaries**: **0** (`MayBundle = false` across all 21 definitions)
- **License-Blocked SDKs**: **1** (`hwinfo-sdk` — `License Required`; only user-exported read-only reports are parsed)
- **Detection Pipeline (`ExternalToolDetection.cs`)**:
  - Windows Registry `App Paths` lookup (`HKLM`/`HKCU`, 32/64-bit)
  - Uninstall `InstallLocation` and `DisplayIcon` parent directory extraction (UNC paths rejected)
  - Bounded recursive search (depth ≤ 2 inside install roots, depth ≤ 1 on broad roots, max 64 directories per root, reparse points skipped, 15s total timeout)
  - SHA-256 digest (bounded ≤ 256 MiB), WinVerifyTrust Authenticode check, publisher matching, and granular `IntegrationStatus` (`LiveProviderReady`, `Detected`, `DetectedButLicenseRequired`, `PublisherMismatch`, `Unsigned`, `ImportedEvidenceOnly`)
- **Security & Negative Verification (`ExternalToolAdapterMaturationTests.cs` & `ExternalToolsTests.cs`)**:
  - Valid domain-specific fixtures for all 21 tools
  - Empty file rejection (`HBX-TOOL-0008`), unsupported format rejection (`HBX-TOOL-0005`), unsafe extension rejection (`HBX-TOOL-0004`), UNC/traversal path rejection, 64 MiB limit (`HBX-TOOL-0003`), duplicate SHA-256 import tracking (`ExternalToolConfigStore.HasDuplicateImport`), and explicit user consent before launching any allowlisted `.exe` (`HBX-TOOL-0010`)
