# HyperBoostX V3 — External Tools & Integrations Architecture

HyperBoostX integrates with the Windows performance ecosystem strictly through **allowlisted local detection, typed read-only evidence adapters/importers, cross-provider comparison, and explicit-consent official handoffs**. HyperBoostX **never** silently downloads, bundles without license approval, injects DLLs into games, executes arbitrary commands, loads arbitrary DLLs, or presents third-party tools/overlays as HyperBoostX features.

## Core Components

- **`ExternalToolRegistry`** (`src/HyperBoostX.Core/ExternalTools.cs`): Allowlist of 21 official tools with `ToolId`, `Name`, `Publisher`, `ExecutableNames`, `LicenseStatus`, `Capabilities`, `SupportedFormats`, `OfficialUrl`, `MayBundle` (`false` for all 21), `MenuGroups`, `PrivacyNotice`, `FallbackNativeFeature`, and `ExpectedPublishers`.
- **`ExternalToolPolicy`** (`src/HyperBoostX.Core/ExternalTools.cs`): Enforces `NoSilentDownload`, `NoArbitraryCommand`, `NoArbitraryDllLoading`, `NoDllInjection`, `DefaultDetectionTimeout` (15s), exact registered HTTPS URL validation (`HBX-TOOL-0006`), consented `.exe`-only allowlisted launch validation (`HBX-TOOL-0010`–`0013`), and bundling license check.
- **`ExternalToolConfigStore`** (`src/HyperBoostX.Core/ExternalTools.cs`): Persists removed integrations and imported evidence history in DPAPI-encrypted `DocumentStore` (`external-tools-config`). Removing an integration never uninstalls software or deletes imported reports.
- **`ExternalToolAdapterRegistry` & Adapters** (`src/HyperBoostX.Core/ExternalToolAdapters.cs`):
  - `PresentMonAdapter` (CSV with FPS/lows/display latency/API duration, ETL metadata)
  - `CapFrameXAdapter` (CSV & JSON `Runs[].CaptureData.MsBetweenPresents` matching HyperBoostX formulas)
  - `OcatAdapter` (CSV with runtime tag & JSON summary)
  - `FrameViewAdapter` (CSV with power W, FPS/W, render/PC latency & JSON summary)
  - `HWiNFOAdapter` (CSV/TXT/JSON sensor logs + mandatory `License Required` disclosure)
  - `WprAdapter` (ETL header/size/SHA-256 metadata for WPR/WPA)
  - `AutorunsAdapter` (CSV/TXT startup counts, unsigned/missing entries, `CrossCheckStartup`)
  - `ProcessExplorerAdapter` (TXT/CSV process/DLL/handle reference counts)
  - `CompatibilityEvidenceAdapter` (CSV/JSON/TXT/LOG/HTML/XML/HML summaries for compatibility tools)
- **`ExternalEvidenceImporter` (`EvidenceImportService`)**: Enforces 64 MiB limit, allowlisted extensions (`.csv`, `.json`, `.txt`, `.log`, `.etl`, `.html`, `.xml`, `.hml`), tool format compatibility (`HBX-TOOL-0005`), SHA-256 hashing, timestamping, publisher/license metadata, and `ReportExport.Sanitize` redaction (`[USERPROFILE]`, `[IP]`, secrets).
- **`EvidenceComparisonService`**: Compares two imported reports (or imported vs native) without altering original reports, showing numeric deltas and both SHA-256 provenances.
- **`ExternalToolDetection` & `ExternalToolLauncher`** (`src/HyperBoostX.Windows/ExternalToolDetection.cs`): Read-only allowlisted detection across `AppContext.BaseDirectory`, `System32`, `ProgramFiles`, `ProgramFiles(x86)`, `ProgramW6432`, `%LocalAppData%\Programs`, `PATH`, and Uninstall `InstallLocation` (bounded, 15s timeout, `SafePaths.Local` reparse-point check, Authenticode & publisher check). Launches only allowlisted `.exe` with empty arguments after explicit user consent.
- **UI & Menu Integration** (`src/HyperBoostX.App/ExternalToolsPanel.xaml`, `ExternalToolsViewModel.cs`, `MainWindow.xaml`): Full management panel in **Settings** and **Trust Center** (`Detect`, `Import Report`, `Open Official Website`, `Open Application`, `Remove Integration`, `Restore Removed`, `Cross-Provider Comparison`, privacy/license/fallback cards) plus contextual **Related External Tools** strip on **FPS**, **Hardware**, **Startup**, **Process**, **Repair**, **Storage**, and **Memory** routes.

## Supported 21-Tool Compatibility Matrix

| ToolId | Name | Publisher | Menu Group | License Status | May Bundle | Formats | Official URL | Native HyperBoostX Fallback |
|---|---|---|---|---|---|---|---|---|
| `presentmon` | Intel PresentMon | Intel | FPS | Review MIT notice before bundling | No | CSV, ETL | https://github.com/GameTechDev/PresentMon | Stutter Analyzer CSV & `PresentMonCapture` |
| `capframex` | CapFrameX | CXWorld | FPS | External application; do not bundle | No | CSV, JSON | https://github.com/CXWorld/CapFrameX | Stutter Analyzer CSV metrics |
| `ocat` | AMD OCAT | AMD GPUOpen | FPS | External application; do not bundle | No | CSV, JSON | https://gpuopen.com/ocat/ | Stutter Analyzer CSV & GPU Center |
| `frameview` | NVIDIA FrameView | NVIDIA | FPS | External application; do not bundle | No | CSV, JSON | https://www.nvidia.com/en-us/geforce/technologies/frameview/ | `nvidia-smi` telemetry & Stutter Analyzer |
| `msi-afterburner` | MSI Afterburner / RTSS | MSI / Guru3D | FPS | External application; do not bundle | No | CSV, HML, TXT, LOG | https://www.msi.com/Landing/afterburner/graphics-cards | Overlay Conflict Detector & GPU Center |
| `hwinfo-sdk` | HWiNFO SDK | REALiX | Hardware | **License Required** | No | CSV, TXT, JSON | https://www.hwinfo.com/sdk/ | WMI Hardware Inventory, DXGI 1.4 & `nvidia-smi` |
| `cpu-z` | CPU-Z | CPUID | Hardware | External application; do not bundle | No | TXT, HTML | https://www.cpuid.com/softwares/cpu-z.html | `Win32_Processor`/`PhysicalMemory`/`BaseBoard` |
| `gpu-z` | GPU-Z | TechPowerUp | Hardware | External application; do not bundle | No | TXT, CSV | https://www.techpowerup.com/gpuz/ | DXGI 1.4 adapter budget & `nvidia-smi` |
| `crystaldiskinfo` | CrystalDiskInfo | Crystal Dew World | Hardware | External application; do not bundle | No | TXT, CSV | https://crystalmark.info/en/software/crystaldiskinfo/ | `MSFT_PhysicalDisk` & `MSFT_StorageReliabilityCounter` |
| `fancontrol` | FanControl | Rem0o | Hardware | External application; do not bundle | No | JSON, CSV | https://github.com/Rem0o/FanControl.Releases | LCD Performance Guard (read-only cooling protection) |
| `autoruns` | Autoruns | Microsoft Sysinternals | Startup | External application; do not bundle | No | CSV, TXT | https://learn.microsoft.com/en-us/sysinternals/downloads/autoruns | Startup Manager & Boot Optimizer |
| `process-explorer` | Process Explorer | Microsoft Sysinternals | Process | External application; do not bundle | No | TXT, CSV | https://learn.microsoft.com/en-us/sysinternals/downloads/process-explorer | Process & Task Manager DataGrid |
| `windows-task-manager` | Windows Task Manager | Microsoft | Process | Windows component | No | Handoff only | https://learn.microsoft.com/en-us/windows-server/administration/windows-commands/taskmgr | Process & Task Manager & Dashboard |
| `wpr` | Windows Performance Recorder | Microsoft | Repair | Windows component | No | ETL | https://learn.microsoft.com/en-us/windows-hardware/test/wpt/windows-performance-recorder | Event Log, CBS.log & allowlisted DISM checks |
| `wpa` | Windows Performance Analyzer | Microsoft | Repair | Windows SDK component | No | ETL | https://learn.microsoft.com/en-us/windows-hardware/test/wpt/windows-performance-analyzer | Reliability & Boot Event 100–110 analyzer |
| `latencymon` | LatencyMon | Resplendence | Repair | External application; do not bundle | No | HTML, TXT | https://www.resplendence.com/latencymon | Driver Health & Core Audio WASAPI |
| `wiztree` | WizTree | Antibody Software | Storage | External application; do not bundle | No | CSV, XML | https://diskanalyzer.com/ | Duplicate & Large Files SHA-256 scanner |
| `treesize` | TreeSize | JAM Software | Storage | External application; do not bundle | No | CSV, XML | https://www.jam-software.com/treesize_free | Duplicate & Large Files & Cleanup Center |
| `everything` | Everything | voidtools | Storage | External application; do not bundle | No | CSV, TXT | https://www.voidtools.com/ | Bounded folder scanner |
| `memtest86` | MemTest86 / MemTest86+ | PassMark | Memory | External application; do not bundle | No | HTML, TXT, LOG | https://www.memtest86.com/ | Smart Memory Guard & 32 MiB memory benchmark |
| `occt` | OCCT | OCBASE | Memory | External application; do not bundle | No | CSV, HTML, JSON | https://www.ocbase.com/ | CPU/Memory/Storage bounded benchmarks |

## Security & Limitation Notes

- Third-party executables are **never** bundled, downloaded, or executed without explicit consent.
- `hwinfo-sdk` reports status `License Required` even when HWiNFO is installed locally, pending formal commercial/SDK licensing.
- `.etl` imports record size, header prefix, and SHA-256 metadata only; deep ETW decoding requires Windows Performance Analyzer (`wpa.exe`).
- Route statuses (`61 Implemented / 12 Limited / 0 Unsupported`) are intentionally **not** promoted purely by adding external-tool handoffs or importers.
