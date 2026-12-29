# Third-Party Notices

This build of **HyperBoostX V3** uses the following official, license-compatible libraries and runtimes distributed under their respective upstream license terms:

## 1. Bundled Open-Source NuGet Packages & Runtime

| Component | Version | License | Usage in HyperBoostX V3 | Upstream License / Reference |
|---|---|---|---|---|
| .NET 10 Runtime & WPF (`net10.0-windows`) | SDK `10.0.405` | MIT | Native Windows desktop shell, CLI, Worker | https://github.com/dotnet/runtime/blob/main/LICENSE.TXT |
| `LibreHardwareMonitorLib` | `0.9.6` | MPL-2.0 | Native read-only hardware sensor telemetry (`HardwareSensorProvider`) | [`packaging/licenses/embedded-sources/LibreHardwareMonitor-master-LICENSE`](packaging/licenses/embedded-sources/LibreHardwareMonitor-master-LICENSE) |
| `Microsoft.Diagnostics.Tracing.TraceEvent` | `4.0.2` | MIT | Native Windows ETW DXGI Present capture (`EtwTraceProvider`) | https://github.com/microsoft/perfview/blob/main/LICENSE.TXT |
| `NAudio` | `3.4.0` | MIT | Native WASAPI/ASIO/MIDI engine, DJ playback & WAV recording (`AudioMidiProvider`, `DjPlaybackProvider`) | [`packaging/licenses/embedded-sources/NAudio-main-LICENSE`](packaging/licenses/embedded-sources/NAudio-main-LICENSE) |
| `Microsoft.Data.Sqlite` / `.Core` | `8.0.28` | MIT | Encrypted local audit journal & recovery state | https://github.com/dotnet/efcore/blob/main/LICENSE.txt |
| `SQLitePCLRaw.*` + `e_sqlite3` | `2.1.13` | Apache-2.0 / Public Domain | Native SQLite database engine | https://github.com/ericsink/SQLitePCL.raw/blob/master/LICENSE.TXT |
| `System.Management` | `10.0.2` | MIT | WMI/CIM hardware & OS queries | https://github.com/dotnet/runtime/blob/main/LICENSE.TXT |
| `System.Diagnostics.EventLog` | `8.0.1` | MIT | Bounded Windows Event Log inspection | https://github.com/dotnet/runtime/blob/main/LICENSE.TXT |
| `System.Security.Cryptography.ProtectedData` | `8.0.0` | MIT | Windows DPAPI CurrentUser credential/state encryption | https://github.com/dotnet/runtime/blob/main/LICENSE.TXT |
| `System.CodeDom` | `8.0.0` | MIT | Runtime support dependency | https://github.com/dotnet/runtime/blob/main/LICENSE.TXT |
| NSIS (Build Host Tool Only) | 3.x | zlib/libpng | Installer compiler | https://nsis.sourceforge.io/License |

## 2. Verified Reference Sources & Dynamic-Load ABIs (Zero Proprietary Binaries Bundled)

| Source / SDK | License | Integration Boundary | Archived Upstream License Text |
|---|---|---|---|
| Intel PresentMon / `PresentData` (`Microsoft-Windows-DXGI` GUID `{CA11C036-0102-4A2D-A6AD-F03CFED5D3C9}`) | MIT | ETW provider GUID & Present event IDs (`0x002a`/`0x002b`/`0x0037`/`0x0038`) + dynamic optional `PresentMonAPI2` probe (`PresentMonNativeProvider`). `PresentMon.exe` is NOT bundled or required. | [`packaging/licenses/embedded-sources/PresentMon-main-LICENSE.txt`](packaging/licenses/embedded-sources/PresentMon-main-LICENSE.txt) |
| AMD `ADLX` (`ADLXHelper.h`) | MIT | Dynamic `NativeLibrary.TryLoad("amdadlx64.dll")` from user-installed AMD Adrenalin driver (`AmdAdlxProvider`). Zero AMD drivers bundled. | [`packaging/licenses/embedded-sources/ADLX-main-LICENSE`](packaging/licenses/embedded-sources/ADLX-main-LICENSE) |
| NVIDIA `NVML` (`gpu-monitoring-tools` / `nvml.h`) | Apache-2.0 / NVIDIA Header | Dynamic `NativeLibrary.TryLoad("nvml.dll")` from user-installed NVIDIA driver (`NvidiaNvmlProvider`). Zero NVIDIA drivers bundled. | [`packaging/licenses/embedded-sources/gpu-monitoring-tools-master-LICENSE`](packaging/licenses/embedded-sources/gpu-monitoring-tools-master-LICENSE) |
| Windows ETW Reference (`ETW-main`) | MIT | Reference for ETW session handling (`EtwTraceProvider`). | [`packaging/licenses/embedded-sources/ETW-main-LICENSE`](packaging/licenses/embedded-sources/ETW-main-LICENSE) |
| PortAudio (`portaudio-master`) | PortAudio Permissive (MIT-style) | Reference for low-latency audio device routing boundaries. | [`packaging/licenses/embedded-sources/portaudio-master-LICENSE.txt`](packaging/licenses/embedded-sources/portaudio-master-LICENSE.txt) |
| GStreamer / FFmpeg (LGPL-only policy) | LGPL-2.1+ | Optional local runtime probe only (`StreamingProvider`); GPL builds (`--enable-gpl`) are explicitly rejected. Zero binaries bundled. | `docs/LICENSE_MATRIX.md` |

## 3. Strictly Excluded / Unbundled Third-Party Software

- **OBS Studio (GPL-2.0-or-later):** Strictly **excluded** from HyperBoostX source and binaries. HyperBoostX Creator Studio uses native `Windows.Graphics.Capture` / Win32 `BitBlt`, Windows Media Foundation, and optional LGPL-only pipelines.
- **HWiNFO SDK:** **Not bundled or linked** (`License Required`). HyperBoostX provides native sensors via `LibreHardwareMonitorLib` (MPL-2.0), `NvidiaNvmlProvider`, `AmdAdlxProvider`, PDH, DXGI, and WMI; HWiNFO remains an optional read-only CSV/TXT/JSON evidence importer.
- **21 External Tool Integrations:** (`PresentMon`, `CapFrameX`, `AMD OCAT`, `NVIDIA FrameView`, `MSI Afterburner/RTSS`, `HWiNFO SDK`, `CPU-Z`, `GPU-Z`, `CrystalDiskInfo`, `FanControl`, `Autoruns`, `Process Explorer`, `Windows Task Manager`, `WPR`, `WPA`, `LatencyMon`, `WizTree`, `TreeSize`, `Everything`, `MemTest86`, `OCCT`) are all **`MayBundle = false`** and are **never mandatory dependencies**.

See [`dist/SBOM.cdx.json`](dist/SBOM.cdx.json), [`docs/LICENSE_MATRIX.md`](docs/LICENSE_MATRIX.md), [`docs/SOURCE_PROVENANCE.md`](docs/SOURCE_PROVENANCE.md), and [`docs/THIRD_PARTY_MODIFICATIONS.md`](docs/THIRD_PARTY_MODIFICATIONS.md).

NVIDIA, AMD, Intel, Microsoft, MSI, ASUS, Corsair, NZXT, Lian Li, Logitech, Razer, Gigabyte, Pioneer/AlphaTheta, and other detected vendor names identify compatibility or installed products. No official partnership is asserted.
