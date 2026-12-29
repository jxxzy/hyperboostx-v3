# HyperBoostX V3

<p align="center">
  <img src="docs/assets/hyperboostx-readme-banner.svg" alt="HyperBoostX V3 — Native Windows Performance Control" width="100%">
</p>

<p align="center">
  <strong>Native Windows diagnostics, safe performance control, evidence, and recovery.</strong><br>
  Measure · Preview · Apply · Verify · Recover
</p>

<p align="center">
  <a href="https://github.com/jxxzy/hyperboostx-v3/actions/workflows/ci-windows.yml"><img src="https://github.com/jxxzy/hyperboostx-v3/actions/workflows/ci-windows.yml/badge.svg" alt="Windows CI"></a>
  <img src="https://img.shields.io/badge/platform-Windows%2010%20%7C%2011-0078D4.svg" alt="Windows 10 and Windows 11">
  <img src="https://img.shields.io/badge/.NET-10-512BD4.svg" alt=".NET 10">
  <img src="https://img.shields.io/badge/features-free-16A34A.svg" alt="Free features">
  <img src="https://img.shields.io/badge/release-environment%20qualification%20pending-F59E0B.svg" alt="Environment qualification pending">
</p>

> [!IMPORTANT]
> **Current public source verdict:** <code>CORE FUNCTIONALLY COMPLETE — ENVIRONMENT QUALIFICATION PENDING</code>.
> The functional product gate passes, but this repository is **not** claiming <code>FINAL STABLE — READY TO PUBLISH</code> yet. The current <code>main</code> snapshot is commit [<code>55457f6</code>](https://github.com/jxxzy/hyperboostx-v3/commit/55457f633378393fe1a39050bd9dc668a75b5cfb), an unsigned development build. Read the [release blockers](docs/RELEASE_BLOCKER_MATRIX.md) before distributing an installer.

HyperBoostX V3 is a Windows desktop application for evidence-based diagnostics, performance profiling, reversible configuration changes, gaming and creator workflows, report export, and recovery. It is designed to remain useful without cloud connectivity and to report <code>Limited</code>, <code>Unsupported</code>, or <code>Permission Required</code> when a provider, device, permission, or environment cannot prove a result.

All product features remain free. There are no Free/Pro/VIP tiers, paywalls, fabricated activation checks, or subscription locks.

## Animated public banner

The banner above is a repository-owned SVG with a moving scan beam, pulsing status lights, rotating telemetry rings, and a cyan/orange performance shield. The source is [docs/assets/hyperboostx-readme-banner.svg](docs/assets/hyperboostx-readme-banner.svg). If a Markdown renderer disables SVG animation, the same asset remains readable as a static banner.

## Public snapshot

| Item | Current verified state |
|---|---|
| Canonical repository | [jxxzy/hyperboostx-v3](https://github.com/jxxzy/hyperboostx-v3) |
| Branch / commit | [main / 55457f6](https://github.com/jxxzy/hyperboostx-v3/tree/main) |
| Product edition | HyperBoostX V3 — Complete Standalone Edition |
| Target | Windows 10/11 x64 |
| Runtime | .NET 10, <code>net10.0-windows</code>, SDK <code>10.0.405</code> |
| Product functional gate | **PASS (7/7 strict automated checks)** |
| Environment qualification gate | **PENDING — 5 open physical/external blockers** |
| Build | Release build: **0 warnings, 0 errors** |
| Automated tests | **313/313 passed**, 0 failed, 0 skipped |
| NuGet vulnerability audit | **0 vulnerable packages** |
| Navigation contract | **444 items**: 73 routes + 371 subfeatures |
| Route maturity | **61 Implemented / 12 Limited / 0 Unsupported** |
| UI smoke | **73/73 routes passed** on the published executable |
| Accessibility evidence | **98/98 interactive controls named**, 0 unnamed, 125 keyboard-focusable controls |
| Localization | **231 keys × 6 language packs**, 0 key diffs |
| Typed mutation surface | **37 registered ActionIds** |
| External evidence registry | **21/21 dedicated adapters**, 0 bundled tools, <code>MayBundle = false</code> |
| Technical reference sign-off | **365/365 assignments signed off**, 0 deleted |

The authoritative details are maintained in [RELEASE_STATUS.md](RELEASE_STATUS.md), [DEVELOPMENT_PROGRESS.md](DEVELOPMENT_PROGRESS.md), and [docs/registry/release-blockers.json](docs/registry/release-blockers.json).

## Product scope

HyperBoostX combines native Windows diagnostics, performance and gaming analysis, safe reversible configuration, hardware/network/storage diagnostics, repair probes, reports, and recovery evidence.

### Diagnostics and hardware evidence

- Dashboard telemetry for CPU, memory, storage, network, process activity, uptime, and Windows state when the relevant provider is available.
- Native PDH counters for CPU, DPC/ISR, disk, memory, and pagefile observations.
- Hardware inventory through WMI/CIM, Win32, LibreHardwareMonitorLib (MPL-2.0), DXGI, dynamic NVIDIA NVML, and dynamic AMD ADLX providers.
- GPU evidence separates adapter information and DXGI video-memory budget from values that cannot be proven on the current host.
- Read-only motherboard, BIOS, battery, device, driver, signed/unsigned state, SMART/NVMe, Event Log, CBS, Windows Update, Defender, Firewall, UAC, Secure Boot, and pending-restart diagnostics where Windows exposes the data.
- WASAPI playback/capture endpoint inventory without opening microphones or audio streams during inventory.
- Camera and microphone privacy-policy inspection without starting capture.

### Smart Scan and performance workflows

- Full, quick, gaming, hardware, privacy, driver, storage, and network scan scopes.
- One Click Boost and safe performance profiles with preview, compatibility checks, DPAPI backup, explicit approval, apply, read-back verification, evidence, history, and rollback/recovery state.
- Balanced, Gaming, Competitive Gaming, Streaming, Content Creation, Office, Low Specification PC, Laptop Battery, Quiet, Custom, and Windows Default Restore profile surfaces.
- Process priority and CPU-affinity controls with PID, start-time, session, and protected-target validation.
- Game registration and read-only discovery for Steam, Epic, GOG, Rockstar, Xbox, FiveM, and Roblox paths when present.
- Opt-in gaming session state, profile restoration, and manual recovery after restart; no anti-cheat bypass or game-integrity modification.

### Storage and network diagnostics

- HDD, SATA SSD, NVMe, free-space, storage-health, TRIM-capability, and bottleneck observations when supported by Windows.
- Bounded read-only folder analysis for largest directories/files, extension distribution, duplicate candidates, and local filename search.
- Cleanup preview and SHA-256 verified temporary-file quarantine with restore; personal files are not silently deleted.
- ICMP ping, jitter/loss sample, bounded traceroute, TCP reachability/RTT, Wi-Fi telemetry, MTU/routes, and read-only DNS benchmarking.
- DNS profile changes are limited to explicitly selected adapters/presets, require consent, create a backup, read back state, and support rollback. No ISP or server latency improvement is promised.

### Windows, repair, and recovery

- Read-only Windows configuration, services, scheduled tasks, startup, power, update-channel, and boot-event evidence.
- Allowlisted SFC/DISM probes, CBS correlation, Windows Update/QFE/WSUS inspection, and post-action verification surfaces.
- Protected service/task actions use typed ActionIds, preview/approval, elevation boundary, protected-target rejection, journal evidence, and recovery semantics.
- SQLite integrity checks, encrypted configuration snapshots, live-state diff, transaction journal reconciliation, database backup, emergency recovery, and report history.
- Action states include <code>Ready</code>, <code>Running</code>, <code>Success</code>, <code>Already Applied</code>, <code>Failed</code>, <code>Verification Failed</code>, <code>Unsupported</code>, <code>Blocked by Safety Guard</code>, <code>Permission Required</code>, <code>Restart Required</code>, and <code>Rolled Back</code>.

### Gaming, FPS, creator, audio, and DJ/DAW surfaces

- Process-bound PresentMon capture with PID/start-time validation, allowlisted executable detection, managed CSV evidence, provenance, frame-time parsing, percentile analysis, and fail-closed handling for missing/empty/corrupt output.
- Native DWM compositor and optional DXGI ETW frame-timing paths; the non-elevated DWM path is available, while elevated live DirectX ETW qualification remains open.
- Creator readiness for Windows Graphics Capture, window/display sources, NVENC/AMF/Quick Sync, OBS/Streamlabs detection, WASAPI, ASIO, and profile export.
- Native NAudio WASAPI, ASIO, and MIDI enumeration; DJ track BPM/key/waveform/beat-grid analysis; deck sync; two-deck rendering; speaker test tone; loopback test; and read-only VST3 discovery.
- No GPL OBS/FFmpeg runtime is bundled, no plugin assembly is executed automatically, and no anti-cheat or game-integrity mechanism is modified.

### Reports, trust, and external evidence

- Redacted JSON, Markdown, CSV, and HTML report export.
- Before/After report comparison, benchmark session history, activity/notification history, and privacy-aware support evidence.
- Trust Center checks Authenticode state, SBOM/package evidence, SQLite integrity, registered ActionIds, external-tool provenance, and offline limitations.
- Twenty-one typed external-tool/reference adapters cover FPS, hardware, startup, process, repair, storage, and memory evidence. Tools are detected/imported only when explicitly available; the application does not silently download or install them.

## Route maturity and honest limitations

The navigation contract covers 73 routes and 371 subfeatures. A route is only marked <code>Implemented</code> when it has a concrete provider, UI command, evidence behavior, capability state, and relevant behavioral/UI coverage. A visible panel alone does not promote a route.

| Status | Count | Meaning |
|---|---:|---|
| Implemented | 61 | Provider-backed behavior verified within the declared scope |
| Limited | 12 | Real behavior exists, but a provider, permission, hardware, or qualification boundary remains |
| Unsupported | 0 | No route is disguised as complete when it has no safe provider |

### Twelve Limited routes

- Activity & Notifications
- Advanced Tweaks
- CPU Turbo Diagnostics
- Hardware Tuner
- FPS & Frame Time
- Debloat Center
- Windows Update
- Repair & Troubleshooting
- Trust Center
- Hardware Vendor Center
- Windows Services
- Scheduled Tasks

Limitations are surfaced in the UI and reports. HyperBoostX never substitutes fabricated telemetry, fake benchmark numbers, fake optimization success, or silent failure for missing evidence.

## Safety model

Every system mutation follows the same typed lifecycle:

~~~text
Read current state
        ↓
Validate capability, target, permission, and conflicts
        ↓
Preview exact change
        ↓
Explicit user consent
        ↓
DPAPI-encrypted backup
        ↓
Apply through the bounded provider/worker
        ↓
Read-back verification
        ↓
Evidence + SQLite journal + history
        ↓
Rollback or recovery when supported
~~~

The safety boundary includes:

- Only compiled, typed ActionIds may mutate state; arbitrary shell, PowerShell, registry-write, task-XML, script-runner, plugin, or AI execution is not exposed.
- The GUI and CLI run as the invoking user by default. Elevation is requested only for a specific allowlisted action and is not silently assumed.
- Protected processes include system/security, anti-cheat, cross-session, PID ≤ 4, self-process, and cooling/fan/pump targets.
- Protected boot, login, security, networking, accessibility, driver, recovery, and anti-cheat services/tasks are rejected.
- Automatic BIOS changes, overclocking, voltage changes, firmware changes, Defender/Windows Update disabling, unsafe boot changes, untrusted driver installation, and critical-file deletion are blocked.
- PID reuse is guarded with process start-time/session validation. Partial failures are recorded and rollback is attempted only when a valid recovery path exists.

The detailed model is in [docs/SECURITY_MODEL.md](docs/SECURITY_MODEL.md), [docs/SAFETY_CONTRACT.md](docs/SAFETY_CONTRACT.md), and [docs/SECURITY_THREAT_MODEL.md](docs/SECURITY_THREAT_MODEL.md).

## Privacy and data handling

- Core operation is local-first. The default build does not enable cloud sync, analytics, automatic update downloads, AI requests, or Discord uploads.
- Diagnostic scans can read hardware names, process names, installed applications, startup commands, network addresses, and event metadata. Review any export before sharing it.
- Reports, action records, snapshots, and recovery metadata remain under the current user's <code>%LOCALAPPDATA%\\HyperBoostX\\v3</code> directory and use Windows DPAPI where applicable.
- Export sanitization masks common profile paths, IPv4 addresses, and token-like strings. Redaction is best-effort; device, application, or IPv6 identifiers may still be identifying.
- Ping sends ICMP only when requested. Camera and microphone capture are not started by inventory scans.
- Optional webhooks or external providers require explicit configuration and consent. Credentials remain in the protected local store and are not written to source code or public reports.

See [PRIVACY.md](PRIVACY.md) and [THIRD_PARTY_NOTICES.md](THIRD_PARTY_NOTICES.md).

## Architecture

~~~mermaid
flowchart LR
    UI[WPF UI / ViewModels] --> Contract[Feature Contract Registry]
    Contract --> Provider[Typed Feature Provider]
    Provider --> Native[Native Windows API / Licensed Component]
    Provider --> Engine[ActionEngine / Safety Guard]
    Engine --> Worker[Bounded Worker / UAC Boundary]
    Engine --> Store[SQLite + DPAPI + Journal + Snapshots]
    Store --> Verify[Verification + Reports + Recovery Evidence]
    CLI[hbx.exe CLI] --> Provider
    CLI --> Engine
~~~

| Project | Responsibility |
|---|---|
| [src/HyperBoostX.Core/](src/HyperBoostX.Core/) | Contracts, ActionIds, reports, storage, profiles, safety, journal, and recovery |
| [src/HyperBoostX.Windows/](src/HyperBoostX.Windows/) | WMI/CIM, Win32, PDH, DXGI, WASAPI, ETW, PresentMon, storage, network, repair, and hardware providers |
| [src/HyperBoostX.App/](src/HyperBoostX.App/) | WPF shell, route panels, view-models, localization, accessibility, and UI automation surfaces |
| [src/HyperBoostX.Worker/](src/HyperBoostX.Worker/) | Bounded authenticated worker/elevation boundary |
| [src/HyperBoostX.Cli/](src/HyperBoostX.Cli/) | Read-only diagnostics, benchmark, report, history, verification, rollback, and recovery commands |
| [tests/HyperBoostX.Tests/](tests/HyperBoostX.Tests/) | Focused behavior, provider, safety, registry, maturity, and recovery tests |

## Native CLI and recovery tool

The CLI shares the native providers, Safety Guard, journal, and recovery engine with the GUI. Run the help command to see the exact surface for the current build:

~~~powershell
dotnet run --project src/HyperBoostX.Cli/HyperBoostX.Cli.csproj -- help
~~~

Available command groups include:

~~~text
hbx scan [Center]
hbx smart-scan [Full|Quick|Gaming|Hardware|Privacy|Drivers|Storage|Network]
hbx health | telemetry | pdh | sensors | nvml | adlx | etw-check
hbx frame-timing [--capture]
hbx media-capture <outDir>
hbx streaming | creator | audio-midi | daw-vst3
hbx dj-analyze <audioFile>
hbx benchmark-repeat [cpu|memory]
hbx benchmark cpu|memory|stability|storage --yes
hbx process-tree | storage-analyze <dir> [filter]
hbx ping <host> | traceroute <host> [maxHops] | tcp-probe <host> <port> | wifi
hbx dns-benchmark [host]
hbx drivers | devices | services | tasks | updates | repair | vendors
hbx trust-audit | blockers | actions | registry
hbx reports | games | games-discover | profiles | gaming-session
hbx gaming-restore --yes | cleanup-scan | history | self-check | backup
hbx verify <change-id>
hbx rollback <change-id> --yes
hbx rollback-session <session-id> --yes
hbx report <output.json>
hbx export <Center> <output.json|md|csv|html>
~~~

Use <code>--data-dir &lt;path&gt;</code> to run an isolated local data directory. Treat raw history and reports as potentially private. <code>--yes</code> is an explicit command-line consent flag; it does not bypass ActionId allowlists or protected-target guards.

## Build from source

### Requirements

- Windows 10 or Windows 11 x64.
- [.NET SDK 10.0.405](https://dotnet.microsoft.com/download/dotnet/10.0), or a compatible .NET 10 feature band accepted by [global.json](global.json).
- NSIS 3 is required only for packaging the Windows installer.
- Optional hardware/external tools are not required to build or run the core application.

### Restore, build, test, and run

~~~powershell
git clone https://github.com/jxxzy/hyperboostx-v3.git
Set-Location hyperboostx-v3

dotnet restore HyperBoostX.sln
dotnet build HyperBoostX.sln -c Release --no-restore --nologo
dotnet test HyperBoostX.sln -c Release --no-restore --nologo

# GUI
dotnet run --project src/HyperBoostX.App/HyperBoostX.App.csproj -c Release

# CLI
dotnet run --project src/HyperBoostX.Cli/HyperBoostX.Cli.csproj -c Release -- help
~~~

### Package locally

The package script publishes self-contained <code>win-x64</code> application/worker/CLI outputs, creates the NSIS installer and portable ZIP, generates checksums and SBOM evidence, runs the portable smoke test, and writes a release manifest:

~~~powershell
powershell -NoProfile -ExecutionPolicy Bypass -File scripts/package.ps1
~~~

For a real Authenticode package, supply an owner-controlled certificate thumbprint and timestamp server:

~~~powershell
powershell -NoProfile -ExecutionPolicy Bypass -File scripts/package.ps1 -CertificateThumbprint 'THUMBPRINT' -TimestampServer 'http://timestamp.digicert.com'
~~~

Generated <code>dist/</code>, <code>bin/</code>, <code>obj/</code>, <code>publish/</code>, and <code>artifacts/</code> outputs are local/CI artifacts and are intentionally excluded from the source commit. Branding assets and documented datasets are source-controlled inputs.

### UI smoke

After publishing a local executable, run the isolated UI smoke with absolute paths so file dialogs cannot change the working directory:

~~~powershell
powershell -NoProfile -ExecutionPolicy Bypass -File scripts/ui-smoke.ps1 -Executable 'ABSOLUTE_PATH\\artifacts\\publish\\win-x64\\HyperBoostX.exe' -DataDirectory 'ABSOLUTE_PATH\\artifacts\\ui-smoke-data' -OutputDirectory 'ABSOLUTE_PATH\\artifacts\\ui-smoke-evidence'
~~~

## Release qualification blockers

The functional gate is green, but these environment gates remain open:

| ID | Status | What is still required |
|---|---|---|
| <code>BLK-SIGN-001</code> | Publisher pending | Owner-provided OV/EV Authenticode certificate, signed package, timestamp, and signature verification |
| <code>BLK-ETW-002</code> | Permission required | Elevated live <code>Microsoft-Windows-DXGI</code>/PresentMon ETW capture against a real DirectX game process |
| <code>BLK-VM-003</code> | Environment pending | Disposable Windows 10/11 VM evidence for UAC, mutation, rollback, reboot, upgrade, repair, and uninstall lifecycle |
| <code>BLK-HW-004</code> | Hardware unavailable | Physical AMD, Intel, and laptop matrix; NVIDIA RTX 3090 Ti, 125/150/200% DPI, and UIA tree are already evidenced |
| <code>BLK-SOAK-005</code> | Environment pending | Dedicated 24–72 hour soak run; the bounded harness itself has a verified 30-second smoke |

Closed evidence includes the optional HWiNFO license decision (<code>BLK-LIC-006</code>) and the owner dataset plus 365 technical-reference sign-off (<code>BLK-DATA-007</code>). The strict master traceability validator still reports **2,815 open mandatory items**. Full 606-entry legacy functional parity is therefore not claimed.

Do not call this release Stable until the blockers are closed with reproducible evidence. A successful source build, navigation smoke, unsigned package, or passing unit suite alone is not Stable certification.

## External tools and licensing

The external-tool registry contains 21 allowlisted references/adapters:

- FPS/frame time: PresentMon, CapFrameX, AMD OCAT, NVIDIA FrameView, MSI Afterburner/RTSS.
- Hardware/sensors: HWiNFO SDK, CPU-Z, GPU-Z, CrystalDiskInfo, FanControl.
- Startup/process: Autoruns, Process Explorer, Windows Task Manager.
- Repair/diagnostics: WPR, WPA, LatencyMon.
- Storage: WizTree, TreeSize, Everything.
- Memory/stability: MemTest86, OCCT.

All are <code>MayBundle = false</code>; none is silently downloaded or bundled. HWiNFO SDK is explicitly <code>License Required</code>. Native and Windows-provided equivalents are used whenever available. See [docs/EXTERNAL_TOOLS.md](docs/EXTERNAL_TOOLS.md), [docs/LICENSE_MATRIX.md](docs/LICENSE_MATRIX.md), [docs/SOURCE_PROVENANCE.md](docs/SOURCE_PROVENANCE.md), and [packaging/licenses/](packaging/licenses/).

## Legacy migration and provenance

V3 source is canonical at the repository root. Historical V1–V2.10 material remains under [legacy/](legacy/) as provenance/reference content and is not loaded automatically by the V3 runtime.

- The complete old <code>main</code> snapshot is preserved at [legacy/original-main/](legacy/original-main/).
- Version snapshots are preserved at [legacy/v1/](legacy/v1/), [legacy/v1.1/](legacy/v1.1/), [legacy/v1.2/](legacy/v1.2/), [legacy/v1.3/](legacy/v1.3/), [legacy/v2.0/](legacy/v2.0/), and [legacy/v2.10/](legacy/v2.10/).
- Historical tags and releases are indexed in [docs/LEGACY_RELEASE_INDEX.md](docs/LEGACY_RELEASE_INDEX.md) and mapped in [docs/LEGACY_MIGRATION_MATRIX.md](docs/LEGACY_MIGRATION_MATRIX.md).
- The V3 implementation source remains [src/](src/); legacy code is not used as a hidden runtime dependency.

## Repository map

~~~text
src/                  Canonical .NET/WPF implementation
tests/                Focused automated tests
docs/                 Contracts, evidence, registries, security, release gates
scripts/              Build, package, smoke, qualification, and validation tools
packaging/            NSIS installer definition and third-party notices/licenses
legacy/               Historical V1–V2.10 source and migration provenance
.github/workflows/    Windows CI and manual package-release workflow
~~~

## Documentation index

- [Release status](RELEASE_STATUS.md)
- [Release blocker matrix](docs/RELEASE_BLOCKER_MATRIX.md)
- [Final acceptance](docs/FINAL_ACCEPTANCE.md)
- [Feature contracts](docs/FEATURE_CONTRACTS.md) and [docs/registry/feature-contracts.json](docs/registry/feature-contracts.json)
- [Feature catalog](docs/FEATURE_CATALOG.md)
- [Embedded feature audit](docs/EMBEDDED_FEATURE_AUDIT.md)
- [Embedded integration matrix](docs/EMBEDDED_INTEGRATION_MATRIX.md)
- [External tools and licensing](docs/EXTERNAL_TOOLS.md)
- [Technical reference sign-off](docs/TECHNICAL_REFERENCE_365_SIGNOFF.md)
- [Safety contract](docs/SAFETY_CONTRACT.md)
- [Security model](docs/SECURITY_MODEL.md) and [threat model](docs/SECURITY_THREAT_MODEL.md)
- [Privacy](PRIVACY.md)
- [Installation guide](docs/INSTALL_GUIDE.md)
- [Troubleshooting](docs/TROUBLESHOOTING.md)
- [Owner dataset provenance](docs/datasets/DATASET_PROVENANCE.md)
- [Third-party notices](THIRD_PARTY_NOTICES.md)

## Public verdict

This README documents the complete source snapshot currently on <code>main</code>, including the animated public presentation, native providers, tests, contracts, and release gates. The engineering result is strong enough to pass the strict product-functional gate, but public Stable distribution remains blocked by the five environment qualifications above. HyperBoostX reports those boundaries explicitly instead of converting missing hardware, certificates, elevation, or external providers into fabricated success.
