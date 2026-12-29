# License Matrix — HyperBoostX V3

Last verified against [`src/HyperBoostX.Core/ExternalTools.cs`](../src/HyperBoostX.Core/ExternalTools.cs) and [`dist/SBOM.cdx.json`](../dist/SBOM.cdx.json).

## 1. Bundled Dependencies

| Package / Runtime | Version | License | Source Copied | Binary Bundled |
|---|---|---|---|---|
| .NET 10 Runtime / WPF | 10.0.405 SDK (`net10.0-windows`) | MIT | No | Yes (self-contained publish) |
| `Microsoft.Data.Sqlite` / `.Core` | 8.0.28 | MIT | No | Yes (NuGet package) |
| `SQLitePCLRaw.*` | 2.1.13 | Apache-2.0 | No | Yes (NuGet package) |
| Native `e_sqlite3` | via SQLitePCLRaw 2.1.13 | Public Domain | No | Yes (NuGet runtime asset) |
| `System.CodeDom` | 8.0.0 | MIT | No | Yes (NuGet package) |
| `System.Diagnostics.EventLog` | 8.0.1 | MIT | No | Yes (NuGet package) |
| `System.Management` | 8.0.0 | MIT | No | Yes (NuGet package) |
| `System.Security.Cryptography.ProtectedData` | 8.0.0 | MIT | No | Yes (NuGet package) |
| NSIS | Build host compiler | zlib/libpng (stubs) | No | Build tool only |

## 2. External Tools & Reference Integrations (All `MayBundle = false`)

| Tool ID | Name | Publisher | Integration Mode | Source Taken | Binary Bundled | License / Redistribution Gate |
|---|---|---|---|---|---|---|
| `presentmon` | Intel PresentMon | Intel | Adapter / Detector / CSV importer / Handoff | No | No | MIT upstream; optional local user install only |
| `capframex` | CapFrameX | CXWorld / CapFrameX | Adapter / CSV+JSON importer / Handoff | No | No | MIT upstream; clean-room metric parsing |
| `ocat` | AMD OCAT | AMD | Adapter / CSV importer / Handoff | No | No | MIT upstream; optional local user install only |
| `frameview` | NVIDIA FrameView | NVIDIA | Adapter / CSV importer / Handoff | No | No | Proprietary freeware; importer/handoff only |
| `msi-afterburner` | MSI Afterburner / RTSS | MSI / Guru3D | CSV/log importer / Handoff | No | No | Proprietary freeware; no DLL/overlay injection |
| `hwinfo-sdk` | HWiNFO SDK | REALiX | CSV importer (read-only) | No | No | **License Required** — no SDK bundled or linked |
| `cpu-z` | CPU-Z | CPUID | TXT/CSV/JSON importer / Handoff | No | No | Proprietary freeware |
| `gpu-z` | GPU-Z | TechPowerUp | CSV/TXT/JSON importer / Handoff | No | No | Proprietary freeware |
| `crystaldiskinfo` | CrystalDiskInfo | Crystal Dew World | TXT/CSV/JSON importer / Handoff | No | No | MIT upstream; importer/handoff only |
| `fancontrol` | FanControl | Rem0o | JSON/log importer (read-only) / Handoff | No | No | Read-only cooling visibility; never mutates fans |
| `autoruns` | Autoruns | Microsoft Sysinternals | CSV/TXT importer + Startup cross-check / Handoff | No | No | Sysinternals terms; no redistribution |
| `process-explorer` | Process Explorer | Microsoft Sysinternals | TXT/CSV importer / Handoff | No | No | Sysinternals terms; no redistribution |
| `windows-task-manager` | Windows Task Manager | Microsoft | Built-in OS handoff | No | No | OS component |
| `wpr` | Windows Performance Recorder | Microsoft | ETL metadata importer / Handoff | No | No | OS/WPT component |
| `wpa` | Windows Performance Analyzer | Microsoft | ETL metadata importer / Handoff | No | No | Windows ADK / Store component |
| `latencymon` | LatencyMon | Resplendence | TXT/CSV/log importer / Handoff | No | No | Proprietary freeware |
| `wiztree` | WizTree | Antibody Software | CSV importer / Handoff | No | No | Proprietary license |
| `treesize` | TreeSize | JAM Software | CSV/TXT importer / Handoff | No | No | Proprietary license |
| `everything` | Everything | voidtools | CSV/TXT importer / Handoff | No | No | Proprietary freeware |
| `memtest86` | MemTest86 / MemTest86+ | PassMark / MemTest86+ | Log/TXT/JSON importer / Handoff | No | No | Commercial/GPL respectively; importer only |
| `occt` | OCCT | OCBASE | CSV/JSON/log importer / Handoff | No | No | Proprietary license |

**Trademark Note:** Product and vendor names are used purely to identify user-installed tools, evidence formats, and official support links. No third-party trademark license is claimed.
