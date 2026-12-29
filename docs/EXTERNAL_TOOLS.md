# External Tools & Integrations

HyperBoostX treats third-party tools as optional evidence sources or official handoffs. It does not claim those tools are HyperBoostX features, download them silently, inject DLLs, load arbitrary plugins, or execute arbitrary commands.

## Registry and policy

`ExternalToolRegistry` currently describes **21 allowlisted tools** (`MayBundle = false`, 0 bundled):

- **FPS & Frame Time**: PresentMon, CapFrameX, AMD OCAT, NVIDIA FrameView, MSI Afterburner / RTSS
- **Hardware & Sensors**: HWiNFO SDK (`License Required`), CPU-Z, GPU-Z, CrystalDiskInfo, FanControl
- **Startup & Process**: Autoruns, Process Explorer, Windows Task Manager
- **Repair & Diagnostics**: Windows Performance Recorder (WPR), Windows Performance Analyzer (WPA), LatencyMon
- **Storage**: WizTree, TreeSize, Everything
- **Memory & Stability**: MemTest86, OCCT

Every tool in the registry has a dedicated typed evidence adapter (`21/21` coverage — zero generic-only gaps) plus a documented native HyperBoostX equivalent so external tools are never mandatory dependencies.

`ExternalToolDetection` searches only allowlisted executable names in the packaged directory, standard Program Files roots, and PATH. It records status, publisher, file version, SHA-256, timestamp, capabilities, supported report formats, and official URL. Missing tools remain `Missing`; HWiNFO remains `License Required` because its SDK/commercial embedding terms must be acquired and reviewed before integration or bundling.

## Official references and license boundaries

- PresentMon: [repository](https://github.com/GameTechDev/PresentMon), [service/SDK API](https://github.com/GameTechDev/PresentMon/blob/main/README-Service.md), [console capture options](https://github.com/GameTechDev/PresentMon/blob/main/README-ConsoleApplication.md). HyperBoostX may detect/import or use an explicitly consented installed provider; PresentMon MIT notices must be preserved if any future redistribution is authorized.
- CapFrameX: [repository](https://github.com/CXWorld/CapFrameX). HyperBoostX imports evidence and opens the official application; it does not bundle its overlay/service.
- OCAT: [GPUOpen documentation](https://gpuopen.com/manuals/ocat/) and [license documentation](https://gpuopen.com/manuals/ocat/licenses/). HyperBoostX treats OCAT as an external capture/import source.
- NVIDIA FrameView: [official page](https://www.nvidia.com/en-us/geforce/technologies/frameview/). HyperBoostX does not redistribute NVIDIA binaries.
- HWiNFO: [SDK](https://www.hwinfo.com/sdk/), [licenses](https://www.hwinfo.com/licenses/), [EULA](https://www.hwinfo.com/files/license.pdf). SDK/commercial embedding requires explicit license review; current status is `License Required`.
- WPR/WPA: [Windows Performance Recorder](https://learn.microsoft.com/en-us/windows-hardware/test/wpt/windows-performance-recorder) and [Windows Performance Analyzer](https://learn.microsoft.com/en-us/windows-hardware/test/wpt/windows-performance-analyzer). HyperBoostX records only metadata/import evidence and uses official handoff paths.
- Process Explorer: [Microsoft Sysinternals](https://learn.microsoft.com/en-us/sysinternals/downloads/process-explorer).
- Autoruns: [Microsoft Sysinternals](https://learn.microsoft.com/en-us/sysinternals/downloads/autoruns).

## UI surface

The External Tools & Integrations panel is shown in Settings and Trust Center. It supports detection and displays status, publisher, version, path, and official URL. Import, launch, and removal actions must remain explicit, allowlisted, consented, and evidence-producing before they are enabled for a specific tool.

## PresentMon live capture

FPS & Frame Time now exposes a process selector based on current local processes, validates PID plus UTC start-time before capture, starts the detected PresentMon console with `--process_id`, `--output_file`, and a unique `--session_name`, and stops the same session with `--terminate_existing_session`. Capture output is written under the managed DPAPI/journal evidence root, parsed as PresentMon CSV (`MsBetweenPresents` support), and saved as a provenance-bearing report. Missing provider, changed PID identity, empty output, timeout, or malformed CSV is surfaced as failure/unavailable; HyperBoostX never fabricates FPS.
