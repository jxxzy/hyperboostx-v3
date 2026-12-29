# Third-Party Notices — HyperBoostX V3

This document lists the runtime, library, packaging, and external-tool integration boundaries used by HyperBoostX V3 (Windows x64, `net10.0-windows`).

## 1. Runtime & First-Party / NuGet Dependencies (Bundled via Self-Contained Publish)

Versions below match [`dist/SBOM.cdx.json`](../dist/SBOM.cdx.json) (CycloneDX 1.5).

| Component | Version | License | Role |
|---|---|---|---|
| Microsoft .NET 10 Runtime & WPF | SDK 10.0.405 (`net10.0-windows`) | MIT | Desktop runtime & UI framework |
| `Microsoft.Data.Sqlite` | 8.0.28 | MIT | Action journal, notifications, snapshots, report store |
| `Microsoft.Data.Sqlite.Core` | 8.0.28 | MIT | Core SQLite ADO.NET provider |
| `SQLitePCLRaw.bundle_e_sqlite3` | 2.1.13 | Apache-2.0 | SQLite native binding bundle |
| `SQLitePCLRaw.core` | 2.1.13 | Apache-2.0 | SQLitePCLRaw core API |
| `SQLitePCLRaw.lib.e_sqlite3` | 2.1.13 | Apache-2.0 (native SQLite: Public Domain) | Embedded SQLite 3 native binary |
| `SQLitePCLRaw.provider.e_sqlite3` | 2.1.13 | Apache-2.0 | SQLitePCLRaw e_sqlite3 provider |
| `System.CodeDom` | 8.0.0 | MIT | Transitive dependency for `System.Management` |
| `System.Diagnostics.EventLog` | 8.0.1 | MIT | Windows Event Log diagnostics |
| `System.Management` | 8.0.0 | MIT | WMI/CIM read-only providers & scoped service actions |
| `System.Security.Cryptography.ProtectedData` | 8.0.0 | MIT | DPAPI encryption for backups & snapshots |
| NSIS (build tool only) | Local compiler | zlib/libpng (installer stubs) | Installer `.exe` packaging (not shipped as a runtime library) |

Runtime `LICENSE` and `ThirdPartyNotices` files emitted by the .NET SDK self-contained publish remain intact in the distribution payload.

## 2. External Tool Integrations (NOT Bundled)

HyperBoostX V3 declares **21** optional external tool integrations (`MayBundle = false` for all entries) in [`src/HyperBoostX.Core/ExternalTools.cs`](../src/HyperBoostX.Core/ExternalTools.cs):

- **FPS & Frame Time:** Intel PresentMon, CapFrameX, AMD OCAT, NVIDIA FrameView, MSI Afterburner / RTSS
- **Hardware & Sensors:** HWiNFO SDK (`License Required`), CPU-Z, GPU-Z, CrystalDiskInfo, FanControl
- **Startup & Process:** Microsoft Sysinternals Autoruns, Microsoft Sysinternals Process Explorer, Windows Task Manager
- **Repair & Trace:** Windows Performance Recorder (WPR), Windows Performance Analyzer (WPA), LatencyMon
- **Storage & Memory:** WizTree, TreeSize, Everything, MemTest86 / MemTest86+, OCCT

No binary or source code from these applications is bundled, copied, downloaded, or injected. See [`LICENSE_MATRIX.md`](LICENSE_MATRIX.md), [`SOURCE_PROVENANCE.md`](SOURCE_PROVENANCE.md), and [`third-party/permissions/README.md`](third-party/permissions/README.md).

## 3. Source & License References

- https://github.com/dotnet/runtime/blob/main/LICENSE.TXT
- https://github.com/dotnet/wpf/blob/main/LICENSE.TXT
- https://github.com/dotnet/efcore/blob/main/LICENSE.txt
- https://github.com/ericsink/SQLitePCL.raw/blob/master/LICENSE.TXT
- https://www.sqlite.org/copyright.html
- https://nsis.sourceforge.io/License

NVIDIA, AMD, Intel, Microsoft, MSI, ASUS, Corsair, NZXT, Lian Li, Logitech, Razer, Gigabyte, and other product/vendor names identify compatibility, installed hardware/software, or official support links only. No official endorsement or partnership is asserted.
