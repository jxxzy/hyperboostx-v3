# Third-Party Notices — HyperBoostX V3

This document lists the runtime, open-source NuGet packages, verified reference ABIs, and unbundled external-tool boundaries used by HyperBoostX V3 (Windows x64, `net10.0-windows`).

## 1. Runtime & NuGet Dependencies (Bundled via Self-Contained Publish)

Versions below match [`dist/SBOM.cdx.json`](../dist/SBOM.cdx.json) (CycloneDX 1.5).

| Component | Version | License | Role |
|---|---|---|---|
| Microsoft .NET 10 Runtime & WPF | SDK `10.0.405` (`net10.0-windows`) | MIT | Desktop runtime & UI framework |
| `LibreHardwareMonitorLib` | `0.9.6` | MPL-2.0 | Native read-only hardware sensor telemetry (`HardwareSensorProvider`) |
| `Microsoft.Diagnostics.Tracing.TraceEvent` | `4.0.2` | MIT | Native Windows ETW DXGI Present capture (`EtwTraceProvider`) |
| `NAudio` | `3.4.0` | MIT | Native WASAPI/ASIO/MIDI enumeration, DJ playback & WAV recording (`AudioMidiProvider`, `DjPlaybackProvider`) |
| `Microsoft.Data.Sqlite` / `.Core` | `8.0.28` | MIT | Action journal, notifications, snapshots, report store |
| `SQLitePCLRaw.*` + `e_sqlite3` | `2.1.13` | Apache-2.0 / Public Domain | Native SQLite 3 database engine |
| `System.CodeDom` | `8.0.0` | MIT | Transitive dependency for `System.Management` |
| `System.Diagnostics.EventLog` | `8.0.1` | MIT | Windows Event Log diagnostics |
| `System.Management` | `10.0.2` | MIT | WMI/CIM read-only providers & scoped service actions |
| `System.Security.Cryptography.ProtectedData` | `8.0.0` | MIT | DPAPI encryption for backups & snapshots |
| NSIS (build tool only) | Local compiler (3.x) | zlib/libpng | Installer `.exe` packaging (not shipped as runtime library) |

Runtime `LICENSE` and `ThirdPartyNotices` files emitted by the .NET SDK self-contained publish plus archived upstream license texts in [`packaging/licenses/embedded-sources/`](../packaging/licenses/embedded-sources/) remain intact in the distribution payload.

## 2. Dynamic-Load Vendor ABIs & Excluded Licenses

- **NVIDIA NVML (`NvidiaNvmlProvider`):** Dynamic load of user-installed `nvml.dll`; zero NVIDIA drivers bundled.
- **AMD ADLX (`AmdAdlxProvider`):** Dynamic load of user-installed `amdadlx64.dll`; zero AMD drivers bundled.
- **Intel PresentMon / `PresentData` (`EtwTraceProvider`, `PresentMonNativeProvider`):** MIT-verified `Microsoft-Windows-DXGI` GUID `{CA11C036-0102-4A2D-A6AD-F03CFED5D3C9}` & event IDs; `PresentMon.exe` is NOT bundled or required.
- **GStreamer / FFmpeg:** Optional LGPL-only detection (`StreamingProvider`); GPL builds (`--enable-gpl`) are rejected.
- **OBS Studio (GPL-2.0):** Strictly **excluded** (never copied, linked, or bundled).
- **HWiNFO SDK (`License Required`):** **Not bundled or linked**; optional read-only CSV importer only.

## 3. External Tool Integrations (21 Tools — All `MayBundle = false`, Non-Mandatory)

See [`LICENSE_MATRIX.md`](LICENSE_MATRIX.md), [`SOURCE_PROVENANCE.md`](SOURCE_PROVENANCE.md), [`THIRD_PARTY_MODIFICATIONS.md`](THIRD_PARTY_MODIFICATIONS.md), and [`third-party/permissions/README.md`](third-party/permissions/README.md).
