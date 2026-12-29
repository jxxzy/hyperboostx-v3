# Source Provenance — HyperBoostX V3

This file documents where HyperBoostX V3 implementations originate so every native provider, NuGet package, and clean-room parser can be audited cleanly.

## 1. First-Party Native V3 Implementation

- **Solution:** `HyperBoostX.sln` targeting `net10.0-windows` (SDK `10.0.405`), `win-x64` self-contained deployment.
- **Projects:**
  - `src/HyperBoostX.Core` — Domain models, ActionEngine, SafetyGuard, SQLite journal, DPAPI wrapper, profiles, snapshots, research reports, `ExternalTools.cs`, `ExternalToolAdapters.cs`, `EmbeddedCapabilityFacades.cs`, `DjAndDawEngine.cs` (clean-room WAV PCM codec, BPM autocorrelation, Krumhansl-Schmuckler key detection, waveform/beat-grid, multitrack DAW Lite DSP & read-only VST3 scanner, two-gate release blocker catalog).
  - `src/HyperBoostX.Windows` — Native Win32/COM/WMI/DXGI/WASAPI/PowrProf/EventLog/WUA/Task Scheduler/PDH/DWM/WLAN providers plus official SDK adapters:
    - `HardwareSensorProvider.cs` (`LibreHardwareMonitorLib 0.9.6`, MPL-2.0)
    - `NvidiaNvmlProvider.cs` (dynamic `nvml.dll` from user driver; ABI verified against `gpu-monitoring-tools-master.zip`)
    - `AmdAdlxProvider.cs` (dynamic `amdadlx64.dll` from user driver; ABI verified against `ADLX-main.zip`, MIT)
    - `EtwAndPresentMonProviders.cs` (`Microsoft.Diagnostics.Tracing.TraceEvent 4.0.2`, MIT + `Microsoft-Windows-DXGI` GUID verified against `PresentMon-main.zip`, MIT + native `dwmapi.dll` DWM fallback)
    - `MediaAndStreamingProviders.cs` (`Windows.Graphics.Capture` probe + Win32 `BitBlt` + Media Foundation + optional LGPL-only GStreamer/FFmpeg check; OBS GPL-2.0 strictly excluded)
    - `AudioMidiAndDjProviders.cs` (`NAudio 3.4.0`, MIT — WASAPI/ASIO/MIDI enumeration, two-deck playback, crossfaded WAV mixdown, test-tone synthesis)
    - `NativeBenchmarkProvider.cs` (repeatable multi-run Mean/Median/P95/P99/StdDev benchmarks)
    - `ProcessControlGuard.cs` (PID/start-time/session/SafetyGuard protected suspend/resume/terminate)
  - `src/HyperBoostX.App` — WPF MVVM shell, 73 navigation routes, 6 localization packs, `FeatureContractRegistry` (444 explicit items), `ExternalToolsPanel`, contextual route panels.
  - `src/HyperBoostX.Worker` — Elevated worker with authenticated named-pipe IPC and strict ActionId allowlist.
  - `src/HyperBoostX.Cli` — `hbx.exe` native CLI (30+ commands covering diagnostics, sensors, NVML, ADLX, ETW, FrameLab, MediaCapture, Streaming, Audio/MIDI, DJ analyze, DAW VST3, repeatable benchmarks, blockers, backup, verify, and rollback).
- **Legacy Behavior Provenance:** Behavior parity references HyperBoostX legacy tags `v1.0.0`–`v2.10.0` (owner repository `jxxzy/HyperBoostX`); Python/Flask runtime dependencies were **not** carried into V3. See [`LEGACY_SOURCE_PROVENANCE.md`](LEGACY_SOURCE_PROVENANCE.md).

## 2. Official Reference Archives Verified (SHA-256)

Downloaded from owner's official source folder into gitignored `artifacts/drive-sources/zips/` and verified against `SHA256SUMS.txt` (7/7 exact SHA-256 matches), with verbatim upstream LICENSE/NOTICE texts extracted to [`packaging/licenses/embedded-sources/`](../packaging/licenses/embedded-sources/):

1. `LibreHardwareMonitor-master.zip` (`70555E676B23B8115E8935B385F80368AE5DAB163DF9231A72EE62B674FF5CF4`, MPL-2.0) -> consumed cleanly via official NuGet `LibreHardwareMonitorLib 0.9.6`.
2. `NAudio-main.zip` (`3B375ED8C03AB90F4748B54FA9ADCE0D09E1DE48802070C15C77E0DA1256D085`, MIT) -> consumed cleanly via official NuGet `NAudio 3.4.0`.
3. `PresentMon-main.zip` (`F2D1A9DC3CFE784FDA00838C8F3F903882E1DA2E64A331F1FCEB2A0B596670E6`, MIT) -> `Microsoft_Windows_DXGI.h` GUID/event IDs verified; integrated with official NuGet `Microsoft.Diagnostics.Tracing.TraceEvent 4.0.2`.
4. `ADLX-main.zip` (`12B3B85388F4DC61DF02DFB571EC0DD262F736370C89AD3E1EA989E6DFDA1064`, MIT) -> `ADLXHelper.h` dynamic-load ABI verified.
5. `gpu-monitoring-tools-master.zip` (`19C7FB7F5530DAB9676226B9AFE149C0809385B2E422063FBA865EC9BD7F1759`, Apache-2.0/NVIDIA) -> `nvml.h` dynamic-load ABI verified.
6. `ETW-main.zip` (`918CE7DB60E23A9090DD303F450811A27E06A2624463E3E4958B2B4DDC191B6D`, MIT) -> ETW capture reference.
7. `portaudio-master.zip` (`459531EE0CEAB93178546FD59DCD01B164024AB03BB7D63ABCABD4B96308B1B8`, PortAudio Permissive) -> low-level audio architecture reference.
8. `obs-studio-master.zip` (**GPL-2.0-or-later**) -> **intentionally NOT downloaded/embedded/linked** per license policy.

## 3. Clean-Room External Format Compatibility

All 21 external-tool parsers in `src/HyperBoostX.Core/ExternalToolAdapters.cs` are **clean-room C# implementations** authored for HyperBoostX V3 based solely on documented output formats (CSV/JSON/TXT/ETL metadata) and official vendor/Microsoft documentation.

## 4. Verification Provenance

No synthetic telemetry, fabricated FPS counters, fake temperatures, bundled proprietary drivers, GPL-contaminated code, or unarchived redistribution claims are included.
