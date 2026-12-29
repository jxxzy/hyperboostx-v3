# Changelog — HyperBoostX V3

## Unreleased — development incomplete (2026-12-29 Maturation Wave)

- **`PowerPolicyDiagnostics.cs`**: Added `PERFEPP` (`36687f9e-e3a5-4dbf-b1dc-15eb381c50ef`) AC/DC Energy Performance Preference readback; added dedicated `CPU Turbo Diagnostics` panel (`IsCpuTurboDiagnostics`) and CSV export (`ExportCpuTimelineCsvCommand`).
- **`VendorSoftwareDetection.cs` & `ShellViewModel.cs`**: Added dedicated 8-vendor `ScanHardwareVendorsAsync` (`MSI`, `ASUS`, `Corsair`, `NZXT`, `Lian Li`, `Logitech`, `Razer`, `Gigabyte`) across hardware/apps/processes/services/drivers with cooling exclusions, multi-suite conflict finding, and official HTTPS support links.
- **`AudioEndpointDiagnostics.cs` & `MainWindow.xaml`**: Added read-only `PKEY_AudioEngine_DeviceFormat` (`ParseWaveFormatEx`) and `PKEY_Device_EnumeratorName` USB detection via `IPropertyStore(STGM_READ)`, fixed 64-bit `PROPVARIANT` union layout (`lpwstrVal`/`blobSize` at offset 8, `blobPtr` at offset 16), and added `Format` & `USB` columns on `AudioEndpointsGrid`.
- **`SystemManagementProviders.cs` & `EnhancementsViewModel.cs`**: Added Scheduled Task `TriggerSummary`, `InstallDate`/`InstallLocation` fields on `InstalledAppRow`, UAC preview/consent Start/Stop commands for non-protected Windows Services (`windows.service.start`/`stop`) and Enable/Disable commands for non-protected Scheduled Tasks (`windows.task.enable`/`disable`) with protected-target guards, Debloat `OpenWindowsAppsSettingsCommand` (`ms-settings:appsfeatures`), and Trust Center provenance reporting (37 ActionIds, 21 external tools, `SBOM.cdx.json` SHA-256).
- **Third-Party Compliance & Provenance**: Added `docs/third-party/permissions/README.md`, `docs/THIRD_PARTY_NOTICES.md` (synced with root `THIRD_PARTY_NOTICES.md`), `docs/LICENSE_MATRIX.md`, `docs/SOURCE_PROVENANCE.md`, and `docs/THIRD_PARTY_MODIFICATIONS.md` (`0` bundled external tools, `MayBundle = false`).
- **Localization & Tests**: Expanded all 6 language packs to **231 keys** (**0 diffs**); added `tests/HyperBoostX.Tests/MaturationWaveTests.cs`.
- **Verification**: **0 Warning(s), 0 Error(s)**, **274/274 tests PASS**, **0 vulnerable NuGet packages**, `scripts/package.ps1` **PASS**, portable ZIP smoke **PASS** (live EPP + 4 USB audio devices / 11 endpoints), and `scripts/ui-smoke.ps1` **PASS 73/73 routes** (`artifacts/ui-smoke-20261229-maturation`, exit 0). Verdict remains **`DEVELOPMENT INCOMPLETE`** (3,275 mandatory traceability items open; binaries `NotSigned`).

## Unreleased — development incomplete (2026-12-29 External Tools & Integrations)

- Expanded **`ExternalToolRegistry`** to **21 allowlisted tools** (`presentmon`, `capframex`, `ocat`, `frameview`, `msi-afterburner`, `hwinfo-sdk`, `cpu-z`, `gpu-z`, `crystaldiskinfo`, `fancontrol`, `autoruns`, `process-explorer`, `windows-task-manager`, `wpr`, `wpa`, `latencymon`, `wiztree`, `treesize`, `everything`, `memtest86`, `occt`) with `MenuGroups`, `PrivacyNotice`, `FallbackNativeFeature`, `ExpectedPublishers`, and `MayBundle = false` for every tool.
- Added **`ExternalToolPolicy`**, **`ExternalToolConfigStore`** (DPAPI-persisted removal & import history), typed **`ExternalToolAdapterRegistry`** (`PresentMonAdapter`, `CapFrameXAdapter`, `OcatAdapter`, `FrameViewAdapter`, `HWiNFOAdapter`, `WprAdapter`, `AutorunsAdapter`, `ProcessExplorerAdapter`, `CompatibilityEvidenceAdapter`), **`ExternalEvidenceImporter`** (64 MiB cap, SHA-256, redaction), and **`EvidenceComparisonService`** (non-mutating cross-provider deltas).
- Upgraded **`ExternalToolDetection`** (15s timeout, System32/LocalPrograms/Uninstall `InstallLocation` read-only scan, Authenticode & expected-publisher verification, `License Required` gating for HWiNFO SDK) and added **`ExternalToolLauncher`** (consented allowlisted `.exe` only, exact registered HTTPS URLs).
- Completed **`ExternalToolsPanel.xaml`** + missing **`ExternalToolsPanel.xaml.cs`** code-behind (fixed runtime empty panel), **`ExternalToolsViewModel.cs`** (full buttons, detail/privacy/license/fallback cards, cross-provider comparison), and contextual **Related External Tools** card across **FPS**, **Hardware**, **Startup**, **Process**, **Repair**, **Storage**, and **Memory** routes.
- Updated all 6 localization packs to **223 keys** (100% parity), added `tests/HyperBoostX.Tests/ExternalToolsTests.cs`, documented `docs/EXTERNAL_TOOLS_ARCHITECTURE.md`, and verified **0 warnings / 0 errors**, **268/268 tests PASS**, **0 vulnerable NuGet packages**, **73/73 UI smoke PASS** (including live 21-row `ExternalToolsGrid` detection on Trust Center), and portable ZIP smoke **PASS**.

## Unreleased — development incomplete (2026-12-29 Wave 2)

- Implemented native **`GpuDxgiDiagnostics.cs`** (`dxgi.dll` `CreateDXGIFactory1` / `IDXGIAdapter3::QueryVideoMemoryInfo`) across NVIDIA/AMD/Intel adapters, explicitly separating per-process DXGI video memory budget from total system VRAM.
- Implemented native **`AudioEndpointDiagnostics.cs`** (Core Audio COM `MMDeviceEnumerator` / `IPropertyStore(STGM_READ)`) with dedicated `AudioEndpointsGrid` on `Audio & DJ Performance` (read-only; never opens microphones or streams).
- Implemented **`WindowsOperations.cs`**: allowlisted `dism.exe` `/CheckHealth` & `/ScanHealth` (`ProcessStartInfo.ArgumentList`, no `cmd.exe /c`, bounded 16 KiB output, timeout, explicit consent, honest `PermissionRequired` non-elevated), WSUS policy detection, and on-demand `IUpdateSearcher::Search` pending software update scan with dedicated UI controls.
- Added `Notifications.RecordDedupedLocal` for event-key deduplication persisting across restarts.
- Eliminated `SYSLIB0057` (`X509CertificateLoader.LoadCertificateFromFile`) and `CS9191` (`in adapter3Iid`) → **0 Warning(s), 0 Error(s)**.
- Expanded all 6 localization packs to **204 keys** (100% parity); verified **255/255** tests, **73/73** published UI smoke routes, and live DXGI + `nvidia-smi` + WASAPI portable smoke.

## Unreleased — development incomplete (2026-12-29)

- Wired `PowerPolicyDiagnostics.ReadPowerPolicyAndSource()` (Win32 `GetSystemPowerStatus`, `PowerGetActiveScheme`, `PowerReadACValueIndex`, `PowerReadDCValueIndex`) into `Dashboard`, `Power`, and `CPU Turbo Diagnostics` with explicit desktop no-battery reporting.
- Added dedicated **GPU Adapter Selector** (`GpuAdapterSelector` + `RefreshGpuAdaptersCommand`) bound strictly to matching NVIDIA adapter identity (`GPU Center` / `GPU AI Assistant`).
- Added searchable **Process & Task Manager DataGrid** (`SafeProcessesGrid` + `ProcessSearch` + `SelectedProcessDetail`) synced with safe priority/affinity controls.
- Exposed **Windows Optional Features** inspection button (`ScanOptionalFeaturesButton` on `Windows Optimization`) and **Activity & Notifications Export History JSON** (`ExportActivityHistoryCommand`).
- Expanded `docs/IMPLEMENTATION_REFERENCE_CATALOG.md` with R01–R40 official Microsoft/.NET/vendor API mappings and updated all 6 localization packs to **197 keys** (100% parity).
- Verified **254/254** Release tests on .NET 10 (`net10.0-windows` / SDK `10.0.405`), **0 vulnerable NuGet packages**, **73/73** published UI smoke routes, and portable ZIP smoke (`self-check`, `scan Power`, `scan GPU`).

## Unreleased — development incomplete (2026-12-28)

- Activity & Notifications now persists per-event read state, migrates older local events to stable IDs, supports search/unread filtering and mark-selected/all-read controls, shows bounded journal action history, reads CBS/Windows Update restart indicators, and displays bounded 24-hour Critical/Error System/Application Event Log notices on demand without changing Windows.
- Corrected .NET 10 locked restore by declaring the supported `win-x64` runtime identifier. The remaining feature and release gates are not represented as external-only blockers.

## 3.0.0-rc2 (2026-12-28)

### Added
- **27 Registered Safe Reversible Actions** (`docs/registry/runtime.json` 100% parity): added `windows.privacy.tailored_experiences.disable/enable`, `windows.privacy.app_launch_tracking.disable/enable`, `windows.privacy.online_speech.disable/enable`, `windows.notifications.tips.disable/enable`, `windows.gaming.gamebar_tips.disable/enable`, and `windows.storage.storage_sense.enable/disable`.
- **Smart Scan Scope Selector**: Choose between `Full`, `Quick`, `Gaming`, `Hardware`, `Privacy`, `Drivers`, `Storage`, and `Network` read-only diagnostic scopes directly in Smart Scan.
- **Custom Performance Profile CRUD & JSON Round-Trip**: Duplicate built-in or custom profiles, delete custom profiles, export profiles to JSON, and import validated profile JSON with contradiction checking.
- **Research Mode Actual Dataset Importer/Exporter (CSV & XLSX)**: Native `.csv` and `.xlsx` (`ZipArchive` + `XDocument`) import with preview, `ACTUAL USER MEASUREMENT` provenance tagging, repeat-run preservation, duplicate skipping, missing-value & empty-template rejection, hardware/OS metadata retention, and CSV/JSON round-trip export.
- **Controlled Changes Action Filter**: Live search/filter box for registered actions alongside 182-key parity across all 6 localization packs (`en-US`, `id-ID`, `es-ES`, `pt-BR`, `ja-JP`, `zh-CN`).

### Fixed
- **UI Automation Smoke Reliability (`scripts/ui-smoke.ps1`)**: `Invoke-ControlById` now waits up to 10 seconds for `IsEnabled` before invoking, eliminating transient `ElementNotEnabledException` races during route transitions.

## 3.0.0-rc (2026-12-27)

### Added
- **Batch Performance Profiles & One Click Boost**: 12 built-in profiles (`Safe Boost`, `Balanced`, `Maximum Safe Performance`, `Gaming`, `Competitive Gaming`, `Streaming`, `Content Creation`, `Office`, `Low Specification PC`, `Laptop Battery`, `Quiet Mode`, `Windows Default Restore`) plus encrypted custom profiles, conflict detection, batch preview/consent, partial-failure compensation, and full batch session rollback (`RollbackSessionAsync`).
- **Expanded Safe Reversible Action Catalog (15 typed ActionIds)**:
  - `windows.gamemode.enable` / `windows.gamemode.disable`
  - `windows.visual.taskbar_animations.enable` / `windows.visual.taskbar_animations.disable`
  - `windows.privacy.advertising_id.enable` / `windows.privacy.advertising_id.disable`
  - `process.priority.set` (reversible current-session non-protected process priority with PID, start-time, and session-ID validation plus Safety Guard process protection)
- **GPU Telemetry & Shader Cache Diagnostics**: Explicit NVIDIA/AMD/Intel PCI vendor detection, read-only `nvidia-smi` live telemetry (utilization, VRAM, clock, temperature) when available, explicit `Unavailable` status when absent, read-only shader cache size inspection, and official vendor driver links.
- **Installed Game Discovery & Session Reports**: Read-only game discovery across Steam (`libraryfolders.vdf` / `appmanifest_*.acf`), Epic Games (`Manifests\*.item`), GOG Galaxy, Rockstar Games, and Xbox (`XboxGames`), plus verified launch identity and automatic Game Session Reports with short-launcher warnings.
- **DNS Benchmark (UDP/53 RFC-1035)**: Read-only multi-probe DNS latency benchmark comparing Cloudflare (`1.1.1.1`), Google (`8.8.8.8`), Quad9 (`9.9.9.9`), and Windows system resolver without mutating network settings.
- **Storage, Hardware & Creator Diagnostics**: Win32 `SHQueryRecycleBinW` inspection, `MSFT_StorageReliabilityCounter` SMART/NVMe counters when exposed, OBS/Streamlabs detection, derived NVENC/AMF/Quick Sync runtime presence, read-only microphone/webcam privacy consent-store inspection, read-only `Win32_BIOS`, and WMI battery wear health.
- **Benchmarks & Research Analytics**: Bounded 2-second 32 MiB memory copy throughput benchmark (`HBX-MEM-1`), Research Mode median / P95 / standard deviation (`σ`) calculations, and side-by-side Before / After Report comparison (`ReportExport.Compare`).
- **Automation & Debloat Guardrails**: Automation rule conflict detection, read-only `MemoryPressureAlert` and `ThermalAlert` rules, Debloat essential-app protection, and encrypted user exclusions.
- **UI/UX & Localization**: Command Palette (`Ctrl+P`), live Dashboard readiness ring and GPU card, configurable Memory Guard threshold (60–98%), responsive WPF layout tested across `360x800`, `390x844`, `768x1024`, `1366x768`, and `1920x1080`, and 100% key parity across all 6 language packs (`id-ID`, `en-US`, `es-ES`, `pt-BR`, `ja-JP`, `zh-CN`).
- **Supply Chain**: CycloneDX 1.5 SBOM (`dist/SBOM.cdx.json`), zero vulnerable NuGet dependencies, and updated SHA-256 checksums.

### Fixed
- **DnsProfileAction.Adapters()**: Filtered network adapter options to IP-enabled adapters (`Win32_NetworkAdapterConfiguration WHERE IPEnabled=TRUE`) so disconnected/non-IP adapters no longer trigger `HBX-DNS-0002` when read.
- **Diagnostics.StartupEntries()**: Hardened registry hive enumeration against `SecurityException`/`UnauthorizedAccessException` so restricted environments degrade cleanly instead of throwing.

### Known External Blockers (Not Claimed Resolved)
- **Authenticode Code Signing**: Executables and installer remain `NotSigned` (no production code-signing certificate is installed on this build host; Windows SmartScreen will display an unrecognized publisher warning until signed).
- **Disposable Windows VM Qualification**: Privileged cross-elevation UAC/ACL attack tests, reboot/power-loss interruption tests, multi-hardware matrix tests, and 24–72 hour soak tests require a disposable Windows VM and were not run on the owner's primary host.
- **Full 4,052-Item Stable Gate**: Legacy 606-action parity and 365 external reference compatibility validations remain open in `docs/registry/requirement-traceability.json`.
