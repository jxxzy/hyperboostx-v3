# Third-Party Modifications Log — HyperBoostX V3

## Summary

- **Modified third-party source files in repository:** `0`
- **Vendored third-party binary executables:** `0`
- **GPL-licensed source files in repository:** `0` (`obs-studio-master.zip` explicitly excluded)

All third-party NuGet libraries (`LibreHardwareMonitorLib 0.9.6` MPL-2.0, `NAudio 3.4.0` MIT, `Microsoft.Diagnostics.Tracing.TraceEvent 4.0.2` MIT, `Microsoft.Data.Sqlite 8.0.28`, `SQLitePCLRaw 2.1.13`, `System.Management 10.0.2`, etc.) are consumed **unmodified** from official NuGet feeds and tracked in [`dist/SBOM.cdx.json`](../dist/SBOM.cdx.json).

Verbatim upstream license and notice files extracted from the owner-verified official reference archives are preserved untouched in [`packaging/licenses/embedded-sources/`](../packaging/licenses/embedded-sources/):
- `ADLX-main-LICENSE`
- `ETW-main-LICENSE`
- `gpu-monitoring-tools-master-LICENSE`
- `LibreHardwareMonitor-master-LICENSE`
- `LibreHardwareMonitor-master-license.txt`
- `LibreHardwareMonitor-master-THIRD-PARTY-NOTICES.txt`
- `NAudio-main-LICENSE`
- `portaudio-master-LICENSE.txt`
- `PresentMon-main-LICENSE.txt`

## Recording Rule for Future Changes

If any upstream third-party source file is ever modified directly in this repository:
1. Record original repository URL, license, and exact commit/version,
2. Document destination path and summary of modifications,
3. Preserve all original copyright and license headers,
4. Reference integration test IDs verifying the behavior.
