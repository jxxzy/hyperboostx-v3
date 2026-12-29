# HyperBoostX V3 — Embedded Integration Matrix & Native Equivalents

External applications are **never mandatory dependencies** of HyperBoostX V3. Every registered tool is strictly an optional evidence importer, reference format, or user-consented official handoff (`MayBundle = false`, `0` bundled third-party binaries).

| ToolId | Tool Name | Publisher | Adapter Class | Coverage | License Boundary | Menu Groups | Native HyperBoostX Equivalent |
|---|---|---|---|---|---|---|---|
| `presentmon` | Intel PresentMon | Intel | `PresentMonAdapter` | `AdapterAvailable` | Review MIT notice before bundling | FPS | `PresentMonCapture` session controller + `FrameTimeAnalysis` CSV analyzer |
| `capframex` | CapFrameX | CXWorld | `CapFrameXAdapter` | `AdapterAvailable` | External application; do not bundle | FPS | `FrameTimeAnalysis` (Average FPS, 1%/0.1% lows, P95/P99/P99.9, stutter spikes) |
| `ocat` | AMD OCAT | AMD GPUOpen | `OcatAdapter` | `AdapterAvailable` | External application; do not bundle | FPS | `FrameTimeAnalysis` CSV import + native `GPU Center` |
| `frameview` | NVIDIA FrameView | NVIDIA | `FrameViewAdapter` | `AdapterAvailable` | External application; do not bundle | FPS | `GpuTelemetryProvider` (`nvidia-smi`) + `FrameTimeAnalysis` |
| `msi-afterburner` | MSI Afterburner / RTSS | MSI / Guru3D | `MsiAfterburnerAdapter` | `AdapterAvailable` | External application; do not bundle | FPS | `OverlaySoftwareDetection` + read-only `GPU Center` (zero OC/injection) |
| `hwinfo-sdk` | HWiNFO SDK | REALiX | `HWiNFOAdapter` | `LicenseBlocked` | **License Required** | Hardware | Native WMI Hardware Inventory, `GpuDxgiDiagnostics`, `nvidia-smi` |
| `cpu-z` | CPU-Z | CPUID | `CpuZAdapter` | `AdapterAvailable` | External application; do not bundle | Hardware | Native `Win32_Processor`, `Win32_PhysicalMemory`, `Win32_BaseBoard`, `Win32_BIOS` |
| `gpu-z` | GPU-Z | TechPowerUp | `GpuZAdapter` | `AdapterAvailable` | External application; do not bundle | Hardware | Native `GpuDxgiDiagnostics` (DXGI 1.4) + `GpuTelemetryProvider` |
| `crystaldiskinfo` | CrystalDiskInfo | Crystal Dew World | `CrystalDiskInfoAdapter` | `AdapterAvailable` | External application; do not bundle | Hardware | Native `DriveDiagnostics` (`MSFT_PhysicalDisk`, `MSFT_StorageReliabilityCounter`) |
| `fancontrol` | FanControl | Rem0o | `FanControlAdapter` | `AdapterAvailable` | External application; do not bundle | Hardware | `LcdPerformanceDetection` cooling/fan/pump protection policy (read-only) |
| `autoruns` | Autoruns | Microsoft Sysinternals | `AutorunsAdapter` | `AdapterAvailable` | External application; do not bundle | Startup | Native `Startup Manager` (`StartupDisableAction`, `StartupFolderDisableAction`) + `BootDiagnostics` |
| `process-explorer` | Process Explorer | Microsoft Sysinternals | `ProcessExplorerAdapter` | `AdapterAvailable` | External application; do not bundle | Process | Native `Process & Task Manager` (`ProcessPriorityAction`, `ProcessAffinityAction`, `SafetyGuard`) |
| `windows-task-manager` | Windows Task Manager | Microsoft | `TaskManagerAdapter` | `AdapterAvailable` | Windows component | Process | Native `Process & Task Manager` + `Telemetry.Sample` live dashboard |
| `wpr` | Windows Performance Recorder | Microsoft | `WprAdapter` | `AdapterAvailable` | Windows component | Repair | Native Event Log diagnostics, `CBS.log` correlation, allowlisted DISM/SFC probes |
| `wpa` | Windows Performance Analyzer | Microsoft | `WprAdapter` | `AdapterAvailable` | Windows SDK component | Repair | Native `BootDiagnostics` (Event 100–110) + `SystemManagementProviders` |
| `latencymon` | LatencyMon | Resplendence | `LatencyMonAdapter` | `AdapterAvailable` | External application; do not bundle | Repair | Native `Driver Health` (`Win32_PnPSignedDriver`) + `AudioEndpointDiagnostics` (WASAPI) |
| `wiztree` | WizTree | Antibody Software | `StorageScannerAdapter` | `AdapterAvailable` | External application; do not bundle | Storage | Native `FileAnalysis` (SHA-256 duplicates + large files) + `Storage Center` |
| `treesize` | TreeSize | JAM Software | `StorageScannerAdapter` | `AdapterAvailable` | External application; do not bundle | Storage | Native `FileAnalysis` + `TempCleanupAction` read-only cache preview |
| `everything` | Everything | voidtools | `StorageScannerAdapter` | `AdapterAvailable` | External application; do not bundle | Storage | Native bounded local folder scanner (`FileAnalysis.ScanAsync`) |
| `memtest86` | MemTest86 / MemTest86+ | PassMark | `MemTest86Adapter` | `AdapterAvailable` | External application; do not bundle | Memory | Native `Smart Memory Guard` + `LocalBenchmarks.MemoryAsync` (`HBX-MEM-1`) |
| `occt` | OCCT | OCBASE | `OcctAdapter` | `AdapterAvailable` | External application; do not bundle | Memory | Native bounded CPU/Memory/Storage benchmarks (`LocalBenchmarks`) |

## Additional Native Ecosystem Integrations (Detection / Discovery Only — Zero Mandatory Dependency)

- **Hardware Vendor Suites**: `VendorSoftwareDetection.ScanHardwareVendorsAsync` covers MSI, ASUS, Corsair, NZXT, Lian Li, Logitech, Razer, Gigabyte (plus SignalRGB/OpenRGB via `ScanRgbAsync`) with strict cooling/fan/pump exclusions and official HTTPS links.
- **Game Launchers & Clients**: `GameDiscovery.DiscoverAsync` discovers Steam, Epic Games, GOG, Rockstar Games, Xbox (`\XboxGames`), FiveM (`%LOCALAPPDATA%\FiveM`), and Roblox (`%LOCALAPPDATA%\Roblox\Versions`) strictly read-only.
- **Creator & Audio Software**: `RouteDiagnostics.ScanStreamingCenterAsync`, `ScanAudioDjAsync`, and `ScanWebcamDiagnosticsAsync` cover OBS, Streamlabs, NVENC/AMF/Quick Sync runtime presence, Rekordbox, Ableton, FL Studio, Serato, Core Audio WASAPI endpoints + USB enumerators, and read-only mic/webcam ConsentStore policies.
