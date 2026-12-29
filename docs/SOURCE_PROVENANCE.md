# Source Provenance — HyperBoostX V3

This file documents where HyperBoostX V3 implementations originate so every feature can be audited cleanly.

## 1. First-Party Native V3 Implementation

- **Solution:** `HyperBoostX.sln` targeting `net10.0-windows` (SDK `10.0.405`), `win-x64` self-contained deployment.
- **Projects:**
  - `src/HyperBoostX.Core` — Domain models, ActionEngine, SafetyGuard, SQLite journal, DPAPI wrapper, profiles, snapshots, research reports, `ExternalTools.cs`, `ExternalToolAdapters.cs`.
  - `src/HyperBoostX.Windows` — Native Win32/COM/WMI/DXGI/WASAPI/PowrProf/EventLog/WUA/Task Scheduler providers, `VendorSoftwareDetection.cs`, `ExternalToolDetection.cs`, `WindowsServiceAction.cs`, `WindowsScheduledTaskAction.cs`.
  - `src/HyperBoostX.App` — WPF MVVM shell, 73 navigation routes, 6 localization packs, `ExternalToolsPanel`, contextual route panels.
  - `src/HyperBoostX.Worker` — Elevated worker with authenticated named-pipe IPC and strict ActionId allowlist.
  - `src/HyperBoostX.Cli` — `hbx.exe` recovery, self-check, history, verify, rollback, and scan CLI.
- **Legacy Behavior Provenance:** Behavior parity references HyperBoostX legacy tags `v1.0.0`–`v2.10.0` (owner repository `jxxzy/HyperBoostX`); Python/Flask runtime dependencies were **not** carried into V3. See [`LEGACY_SOURCE_PROVENANCE.md`](LEGACY_SOURCE_PROVENANCE.md).

## 2. Clean-Room External Format Compatibility

All 21 external-tool parsers in `src/HyperBoostX.Core/ExternalToolAdapters.cs` are **clean-room C# implementations** authored for HyperBoostX V3 based solely on documented output formats (CSV/JSON/TXT/ETL metadata) and official vendor/Microsoft documentation. No source files were copied from external repositories, and no `third_party/` directory containing external tool source exists in this repository.

## 3. Official Windows API References Used

See [`IMPLEMENTATION_REFERENCE_CATALOG.md`](IMPLEMENTATION_REFERENCE_CATALOG.md) for the per-menu API catalog covering:

- `PowrProf` (`PowerGetActiveScheme`, `PowerReadACValueIndex`, `PowerReadDCValueIndex`, `PERFEPP` GUID `36687f9e-e3a5-4dbf-b1dc-15eb381c50ef`)
- `dxgi.dll` (`IDXGIAdapter3::QueryVideoMemoryInfo`)
- Core Audio WASAPI (`IMMDeviceEnumerator`, `IPropertyStore(STGM_READ)`, `PKEY_AudioEngine_DeviceFormat`, `PKEY_Device_EnumeratorName`)
- Task Scheduler 2.0 COM (`Schedule.Service`), WMI/CIM (`Win32_Service`, `Win32_DependentService`, `Win32_OptionalFeature`, `SystemRestore`)
- Windows Update Agent COM (`IUpdateSearcher::QueryHistory`, `Search`)
- `dism.exe` / `sfc.exe` allowlisted `ArgumentList` execution
- `WinVerifyTrust` Authenticode inspection & CycloneDX SBOM (`dist/SBOM.cdx.json`)

## 4. Verification Provenance

No synthetic telemetry, fabricated FPS counters, fake vendor SDKs, or unarchived redistribution claims are included.
