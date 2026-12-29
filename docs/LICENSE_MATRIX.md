# License Matrix — HyperBoostX V3

Last verified against [`src/HyperBoostX.Core/ExternalTools.cs`](../src/HyperBoostX.Core/ExternalTools.cs), [`src/HyperBoostX.Windows/HyperBoostX.Windows.csproj`](../src/HyperBoostX.Windows/HyperBoostX.Windows.csproj), and [`dist/SBOM.cdx.json`](../dist/SBOM.cdx.json).

## 1. Bundled Dependencies (Official NuGet & Self-Contained Runtime)

| Package / Runtime | Version | License | Source Copied | Binary Bundled | Attribution / License File |
|---|---|---|---|---|---|
| .NET 10 Runtime / WPF | 10.0.405 SDK (`net10.0-windows`) | MIT | No | Yes (self-contained publish) | `THIRD_PARTY_NOTICES.md` |
| `LibreHardwareMonitorLib` | `0.9.6` | MPL-2.0 | No (unmodified NuGet) | Yes (NuGet package) | `packaging/licenses/embedded-sources/LibreHardwareMonitor-master-LICENSE` + `LibreHardwareMonitor-master-THIRD-PARTY-NOTICES.txt` |
| `Microsoft.Diagnostics.Tracing.TraceEvent` | `4.0.2` | MIT | No (unmodified NuGet) | Yes (NuGet package) | `THIRD_PARTY_NOTICES.md` |
| `NAudio` | `3.4.0` | MIT | No (unmodified NuGet) | Yes (NuGet package) | `packaging/licenses/embedded-sources/NAudio-main-LICENSE` |
| `Microsoft.Data.Sqlite` / `.Core` | `8.0.28` | MIT | No | Yes (NuGet package) | `THIRD_PARTY_NOTICES.md` |
| `SQLitePCLRaw.*` | `2.1.13` | Apache-2.0 | No | Yes (NuGet package) | `THIRD_PARTY_NOTICES.md` |
| Native `e_sqlite3` | via SQLitePCLRaw `2.1.13` | Public Domain | No | Yes (NuGet runtime asset) | `THIRD_PARTY_NOTICES.md` |
| `System.CodeDom` | `8.0.0` | MIT | No | Yes (NuGet package) | `THIRD_PARTY_NOTICES.md` |
| `System.Diagnostics.EventLog` | `8.0.1` | MIT | No | Yes (NuGet package) | `THIRD_PARTY_NOTICES.md` |
| `System.Management` | `10.0.2` | MIT | No | Yes (NuGet package) | `THIRD_PARTY_NOTICES.md` |
| `System.Security.Cryptography.ProtectedData` | `8.0.0` | MIT | No | Yes (NuGet package) | `THIRD_PARTY_NOTICES.md` |
| NSIS | Build host compiler (3.x) | zlib/libpng (stubs) | No | Build tool only | `THIRD_PARTY_NOTICES.md` |

## 2. Official Reference Source Pack & Dynamic-Load SDK Boundaries

Verified against owner-supplied official archive pack (`SOURCE_MANIFEST.csv` + `SHA256SUMS.txt` verified 7/7 SHA-256 match):

| Reference Archive | Verified Archive SHA-256 | License | HyperBoostX Integration Mode | GPL / Proprietary Boundary |
|---|---|---|---|---|
| `LibreHardwareMonitor-master.zip` | `70555E676B23B8115E8935B385F80368AE5DAB163DF9231A72EE62B674FF5CF4` | MPL-2.0 | Consumed unmodified via official NuGet `LibreHardwareMonitorLib 0.9.6` (`HardwareSensorProvider`) | MPL-2.0 file-level compliance preserved; 0 upstream files modified |
| `NAudio-main.zip` | `3B375ED8C03AB90F4748B54FA9ADCE0D09E1DE48802070C15C77E0DA1256D085` | MIT | Consumed unmodified via official NuGet `NAudio 3.4.0` (`AudioMidiProvider`, `DjPlaybackProvider`) | Permissive MIT; full attribution included |
| `PresentMon-main.zip` | `F2D1A9DC3CFE784FDA00838C8F3F903882E1DA2E64A331F1FCEB2A0B596670E6` | MIT | Verified `Microsoft-Windows-DXGI` GUID (`{CA11C036-0102-4A2D-A6AD-F03CFED5D3C9}`) & event IDs (`0x002a`/`0x002b`/`0x0037`/`0x0038`) + dynamic `PresentMonAPI2` probe (`EtwTraceProvider`, `PresentMonNativeProvider`) | No `PresentMon.exe` bundled or required |
| `ADLX-main.zip` | `12B3B85388F4DC61DF02DFB571EC0DD262F736370C89AD3E1EA989E6DFDA1064` | MIT | Dynamic load of user-installed `amdadlx64.dll` (`AmdAdlxProvider`) | Zero AMD drivers bundled; honest `HardwareUnavailable` on non-AMD hosts |
| `gpu-monitoring-tools-master.zip` | `19C7FB7F5530DAB9676226B9AFE149C0809385B2E422063FBA865EC9BD7F1759` | Apache-2.0 / NVIDIA | Dynamic load of user-installed `nvml.dll` (`NvidiaNvmlProvider`) | Zero NVIDIA drivers bundled; live-verified on host RTX 3090 Ti |
| `ETW-main.zip` | `918CE7DB60E23A9090DD303F450811A27E06A2624463E3E4958B2B4DDC191B6D` | MIT | ETW trace reference combined with NuGet `Microsoft.Diagnostics.Tracing.TraceEvent 4.0.2` (`EtwTraceProvider`) | Permissive MIT |
| `portaudio-master.zip` | `459531EE0CEAB93178546FD59DCD01B164024AB03BB7D63ABCABD4B96308B1B8` | PortAudio Permissive | Reference for audio device routing; runtime audio uses NAudio WASAPI/WinMM/ASIO | Permissive license archived |
| `obs-studio-master.zip` | **EXCLUDED (Not Integrated)** | **GPL-2.0-or-later** | **PROHIBITED / EXCLUDED** — never linked, copied, or bundled | Replaced by native `Windows.Graphics.Capture` / Win32 `BitBlt`, Media Foundation, and optional LGPL-only GStreamer/FFmpeg check |

## 3. External Tools & Reference Integrations (All `MayBundle = false`, Non-Mandatory)

| Tool ID | Name | Publisher | Native HyperBoostX Equivalent | External Mode | License / Redistribution Gate |
|---|---|---|---|---|---|
| `presentmon` | Intel PresentMon | Intel | `EtwTraceProvider` + `PresentMonNativeProvider` + `FrameTimingProvider` | Optional detector / CSV importer / handoff | MIT upstream; not required |
| `capframex` | CapFrameX | CXWorld / CapFrameX | `FrameTimingProvider` (1%/0.1% low, P95/P99, stutter/hitch) | Optional CSV+JSON importer / handoff | MIT upstream; not required |
| `ocat` | AMD OCAT | AMD | `FrameTimingProvider` | Optional CSV importer / handoff | MIT upstream; not required |
| `frameview` | NVIDIA FrameView | NVIDIA | `FrameTimingProvider` + `NvidiaNvmlProvider` | Optional CSV importer / handoff | Proprietary freeware; not required |
| `msi-afterburner` | MSI Afterburner / RTSS | MSI / Guru3D | `HardwareSensorProvider` + `NvidiaNvmlProvider` + `FrameTimingProvider` | Optional CSV/log importer / handoff | Proprietary freeware; no DLL/overlay injection |
| `hwinfo-sdk` | HWiNFO SDK | REALiX | `HardwareSensorProvider` (`LibreHardwareMonitorLib`) + `NvidiaNvmlProvider` + `AmdAdlxProvider` | Optional read-only CSV importer | **License Required** — no SDK bundled or linked |
| `cpu-z` | CPU-Z | CPUID | `HardwareSensorProvider` + `AdvancedDiagnostics` + `RouteDiagnostics` | Optional TXT/CSV/JSON importer / handoff | Proprietary freeware; not required |
| `gpu-z` | GPU-Z | TechPowerUp | `NvidiaNvmlProvider` + `AmdAdlxProvider` + `GpuDxgiDiagnostics` | Optional CSV/TXT/JSON importer / handoff | Proprietary freeware; not required |
| `crystaldiskinfo` | CrystalDiskInfo | Crystal Dew World | `DriveDiagnostics` + `HardwareSensorProvider` SMART/NVMe | Optional TXT/CSV/JSON importer / handoff | MIT upstream; not required |
| `fancontrol` | FanControl | Rem0o | `HardwareSensorProvider` (read-only fan RPM visibility; never mutates fans) | Optional JSON/log importer / handoff | Read-only cooling boundary |
| `autoruns` | Autoruns | Microsoft Sysinternals | `Diagnostics.StartupEntries` + `SystemManagementProviders` | Optional CSV/TXT importer / handoff | Sysinternals terms; no redistribution |
| `process-explorer` | Process Explorer | Microsoft Sysinternals | `NativeProcessInspector` + `ProcessControlGuard` | Optional TXT/CSV importer / handoff | Sysinternals terms; no redistribution |
| `windows-task-manager` | Windows Task Manager | Microsoft | `NativeProcessInspector` + `NativePerformanceProviders` | Optional CSV/TXT importer / OS handoff | OS component |
| `wpr` | Windows Performance Recorder | Microsoft | `EtwTraceProvider` + `NativePerformanceProviders` (DPC/ISR) | Optional ETL metadata importer / handoff | OS/WPT component |
| `wpa` | Windows Performance Analyzer | Microsoft | `EtwTraceProvider` + `SystemManagementProviders` | Optional ETL metadata importer / handoff | Windows ADK / Store component |
| `latencymon` | LatencyMon | Resplendence | `NativePerformanceProviders` (PDH `% DPC Time`, `% Interrupt Time`) | Optional TXT/CSV/log importer / handoff | Proprietary freeware; not required |
| `wiztree` | WizTree | Antibody Software | `NativeStorageAnalyzer` (folder tree, largest files, extensions) | Optional CSV importer / handoff | Proprietary license; not required |
| `treesize` | TreeSize | JAM Software | `NativeStorageAnalyzer` | Optional CSV/TXT importer / handoff | Proprietary license; not required |
| `everything` | Everything | voidtools | `NativeStorageAnalyzer` (substring search) | Optional CSV/TXT importer / handoff | Proprietary freeware; not required |
| `memtest86` | MemTest86 / MemTest86+ | PassMark / MemTest86+ | `NativePerformanceProviders.RunBoundedStabilityCheckAsync` | Optional Log/TXT/JSON importer / handoff | Commercial/GPL respectively; importer only |
| `occt` | OCCT | OCBASE | `NativeBenchmarkProvider` + `NativePerformanceProviders` | Optional CSV/JSON/log importer / handoff | Proprietary license; not required |

**Trademark Note:** Product and vendor names are used purely to identify user-installed tools, evidence formats, and official support links. No third-party trademark license is claimed.
