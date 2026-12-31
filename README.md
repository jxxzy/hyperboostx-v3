# HyperBoostX V3

<p align="center">
  <img src="docs/assets/hyperboostx-readme-banner.svg" alt="HyperBoostX V3 animated banner" width="100%">
</p>

<p align="center">
  <strong>Native Windows diagnostics, performance control, gaming telemetry, and reversible recovery.</strong><br>
  <sub>Measure · Preview · Apply · Verify · Recover</sub>
</p>

<p align="center">
  <a href="https://github.com/jxxzy/hyperboostx-v3/actions/workflows/ci-windows.yml"><img src="https://github.com/jxxzy/hyperboostx-v3/actions/workflows/ci-windows.yml/badge.svg" alt="Windows CI"></a>
  <a href="https://github.com/jxxzy/hyperboostx-v3/releases"><img src="https://img.shields.io/badge/releases-35%20migrated-0fe4ff?style=flat-square" alt="35 migrated releases"></a>
  <img src="https://img.shields.io/badge/platform-Windows%2010%20%7C%2011-0078D4?style=flat-square" alt="Windows 10 and Windows 11">
  <img src="https://img.shields.io/badge/.NET-10-512BD4?style=flat-square" alt=".NET 10">
  <img src="https://img.shields.io/badge/features-free-16A34A?style=flat-square" alt="Free features">
  <img src="https://img.shields.io/badge/build-unsigned%20development-F59E0B?style=flat-square" alt="Unsigned development build">
</p>

<p align="center">
  <a href="#quick-start">Quick start</a> ·
  <a href="#feature-map">Feature map</a> ·
  <a href="#safety-model">Safety model</a> ·
  <a href="#build-from-source">Build</a> ·
  <a href="#release-archive">Releases</a> ·
  <a href="#documentation">Documentation</a>
</p>

> [!IMPORTANT]
> **Public verdict:** <code>CORE FUNCTIONALLY COMPLETE — ENVIRONMENT QUALIFICATION PENDING</code>.
> The functional product gate passes, but this repository is **not** claiming <code>FINAL STABLE — READY TO PUBLISH</code>. It is an unsigned development build until the remaining physical, elevation, soak, and publisher-signing gates are closed. Read [RELEASE_STATUS.md](RELEASE_STATUS.md) and the [release blocker matrix](docs/RELEASE_BLOCKER_MATRIX.md) before distributing an installer.

## Animated product overview

<p align="center">
  <img src="docs/assets/hyperboostx-readme-telemetry.svg" alt="Animated HyperBoostX V3 telemetry dashboard" width="100%">
</p>

<p align="center">
  <img src="docs/assets/hyperboostx-readme-pipeline.svg" alt="Animated HyperBoostX V3 safety pipeline" width="100%">
</p>

The visuals above are repository-owned SVG assets. They remain readable as static artwork when a Markdown renderer disables SVG animation.

## Quick start

| Goal | Open |
|---|---|
| Browse the canonical source | [jxxzy/hyperboostx-v3](https://github.com/jxxzy/hyperboostx-v3) |
| Download the migrated release archive | [GitHub Releases](https://github.com/jxxzy/hyperboostx-v3/releases) |
| Read the current engineering verdict | [RELEASE_STATUS.md](RELEASE_STATUS.md) |
| Check what still blocks Stable certification | [RELEASE_BLOCKER_MATRIX.md](docs/RELEASE_BLOCKER_MATRIX.md) |
| Inspect the full feature catalog | [FEATURE_CATALOG.md](docs/FEATURE_CATALOG.md) |
| Review safety boundaries | [SAFETY_CONTRACT.md](docs/SAFETY_CONTRACT.md) |
| Report a reproducible issue | [New issue](https://github.com/jxxzy/hyperboostx-v3/issues/new) |

All product features remain free. There are no Free/Pro/VIP tiers, paywalls, fabricated activation checks, or subscription locks.

## Verified snapshot

| Area | Current evidence |
|---|---|
| Product | HyperBoostX V3 — Complete Standalone Edition |
| Latest source update | **main** — Full Standalone **73/73 Action-First Architecture**, `CapabilityRouter`, `AllowlistedCommandBroker`, Prototype-exact UI/UX parity, `LanguageOption` UIA fix, `650×6` + `6` route localization packs, lazy WPF startup (`1,186 ms`, `67.94 MiB` idle Private RAM), full automated UAT (`scripts/uat-full-suite.ps1`), and **34/34** product gates |
| Target | Windows 10/11 x64 |
| Runtime | .NET 10, <code>net10.0-windows</code>, SDK <code>10.0.405</code> |
| Functional gate | **PASS — 34/34 strict automated checks** (incl. `PROD-NO-DEAD-MENU`, `PROD-PRIMARY-ACTION-COVERAGE`, `PROD-PROVIDER-COVERAGE`, `PROD-WORKFLOW-LIFECYCLE`, `PROD-READBACK-VERIFICATION`, `PROD-SCRIPT-ALLOWLIST`, `PROD-NO-FAKE-TELEMETRY`, `PROD-UI-ACTIONABILITY`, `PROD-PROTOTYPE-UI-PARITY`, `PROD-FULL-UAT-SUITE`, `PROD-PER-MACHINE-INSTALLER`, `PROD-VM-RUNNER-TWO-PHASE`, `PROD-TRACEABILITY-DISPOSITION`, `PROD-40-ROUTE-ACTION-SMOKE`, `PROD-SCRIPT-UI-MAPPING`, `PROD-NO-UNUSED-SCRIPTS`, `PROD-LIMITED-SUBFEATURE-CLOSURE`, `PROD-ROLLBACK-COVERAGE`, `PROD-LOCALIZATION-PARITY`, `PROD-LIGHTWEIGHT-PERFORMANCE` `< 3,000 ms`, `PROD-SECURITY`, `PROD-ICONS`, `PROD-LICENSES`, `PROD-SBOM`, `PROD-PACKAGE`, `PROD-BLOCKERS`) |
| Release build | **0 warnings, 0 errors** |
| Automated tests | **363/363 passed**, 0 failed, 0 skipped (incl. `FullStandaloneMaturationTests`, Per-Machine installer, 2-phase VM runner, 6-pack route localization, reflection `TestId`, `SecurityHardeningTests`, `WorkflowMaturationTests`, `ScriptBackendTests`, & `StaticRiskRemediationTests`) |
| Package audit | **0 vulnerable NuGet packages** |
| Workspace & route architecture | **8 Action-Only Primary Workspaces** by default (0 without action, 0 without rollback; toggleable `All 73 Features` + `Ctrl K` search + `FAVORITES` + floating Mini Monitor + sub-tabs `Workspace/Evidence/History/Help/Technical`) · **444 items** (73 routes + 371 subfeatures) |
| Honest route & rollback coverage | **73/73 routes** declare non-null `PrimaryActionId`, concrete `ProviderId` (**277** unique providers), and `Preview → Apply → Verify` lifecycle + evidence · **45 actionable routes** (**45/45** with rollback: 39 `ActionEngine` + 6 `LocalStateUndo`, **0** zero-rollback routes) · **28 active diagnostic/handoff routes** (`27 DIAGNOSTIC_SUBMODULE`, `1 OFFICIAL_HANDOFF`, `0 EXTERNAL_QUALIFICATION` — [route-action-coverage.json](docs/registry/route-action-coverage.json), [read-only-route-remediation.json](docs/registry/read-only-route-remediation.json), [action-rollback-coverage.json](docs/registry/action-rollback-coverage.json)) |
| Route & subfeature maturity | **Routes:** **73 Implemented / 0 Limited / 0 Unsupported** (UI displays honest behavioral badges + `CapabilityRouter` host state + 4-step inline Primary Action Bar on every route) · **Subfeatures:** `77 REVERSIBLE_WORKFLOW`, `33 COMPLETE_WORKFLOW`, `261 REAL_ANALYSIS` (`110 M6_CompleteWorkflow`, `0` routes with hidden Limited subfeatures; **62/62 baseline Limited subfeatures remediated** — [LIMITED_SUBFEATURE_CLOSURE.md](docs/LIMITED_SUBFEATURE_CLOSURE.md)) |
| Secure PowerShell & broker backend | **61/61 allowlisted PowerShell 5.1 scripts** + `_common.ps1` SHA-256 verified (`hbx script verify` exit 0), **61/61 mapped to UI/command/button/test/evidence/rollback** ([SCRIPT_FEATURE_MATRIX.md](docs/SCRIPT_FEATURE_MATRIX.md)) + **10 closed `AllowlistedCommandBroker` ops** (fixed System32 paths, `ArgumentList` only, zero arbitrary shell, SHA-256, timeout/cancel, [SCRIPT_BACKEND_SECURITY.md](docs/SCRIPT_BACKEND_SECURITY.md)) |
| Lightweight footprint (measured) | **67.94 MiB idle Private RAM** (`135.82 MiB` WS), **0% idle CPU**, **`1,186 ms` startup**, **536 handles / 16 threads**, **0 background polling timers** at idle, `8` primary routes cycled in `1,777 ms` (`postCycleDeltaPrivateMiB=2.19`, `LivePollingEnabled=false` default, [lightweight-performance.json](docs/evidence/lightweight-performance.json)) |
| Full automated UAT & UI smoke | **`scripts/uat-full-suite.ps1` PASS**: **73/73 routes + 73/73 ALL route workflows (`deadMenuCount=0`) + 45/45 actionable route workflows** (`rollback=41`, `alreadyDesired=0`, `elevBoundary=4`) + **7/7 legacy UI checks** + **4/4 live language switches** (`id-ID -> en-US -> ja-JP -> id-ID`) + **10/10 `hbx.exe` CLI verbs** + **0 stubs / 0 bare `<Button>`s** ([ui-action-coverage.json](docs/registry/ui-action-coverage.json), [UAT_AUTOMATION_REPORT.md](docs/UAT_AUTOMATION_REPORT.md)) |
| Accessibility | **98/98 interactive controls named**, 0 unnamed, 125 keyboard-focusable controls; `LanguageOption.ToString()` fixed for clean UIA/screen-reader names |
| Localization | **650 UI keys × 6 packs + 6 embedded route packs** (`14` groups, `73` routes, `317` subfeature chips; **0** English description/detail fallback across all 5 non-English languages) |
| Typed mutation surface | **82 registered ActionIds** (`IFeatureWorkflow`: **70** current-user reversible + **12** elevated-only Worker actions with pre-`runas` atomic ACL/Authenticode/SHA-256 guard) |
| External evidence | **21/21 dedicated adapters**, 0 bundled tools (PresentMon PATH search removed; Program Files + signature + consent enforced) |
| Technical sign-off | **365/365 assignments audited** (`213 RUNTIME_VERIFIED`, `92 IMPLEMENTED_CODE`, `60 LIMITED_WITH_GUARD`; 0 deleted) |
| Brand assets | **10-size Windows .ico + 9 RGBA PNGs** embedded across binaries, installer, and shortcuts |
| Current gate limitation | **5 physical/external blockers remain open** (`BLK-SIGN-001`, `BLK-ETW-002`, `BLK-VM-003`, `BLK-HW-004`, `BLK-SOAK-005`) gating **`201`** `EXTERNAL_QUALIFICATION_REQUIRED` traceability items (`1,230 IMPLEMENTED_VERIFIED`, `2,549 DUPLICATE_SPECIFICATION`, `66 VERIFIED_SAFE_REPLACEMENT`, `5 UNSAFE_BY_POLICY`, `1 SOURCE_NOT_PROVIDED`; **0** stale — [TRACEABILITY_DISPOSITION_LEDGER.md](docs/TRACEABILITY_DISPOSITION_LEDGER.md)) |

The authoritative status is maintained in [RELEASE_STATUS.md](RELEASE_STATUS.md), [DEVELOPMENT_PROGRESS.md](DEVELOPMENT_PROGRESS.md), and [docs/registry/release-blockers.json](docs/registry/release-blockers.json).

## Feature map

The complete navigation contract contains **14 groups, 73 routes, 371 subfeatures, and 444 navigation items**. Every route is connected to an explicit feature contract with a provider, command/handler, capability state, behavioral evidence, and recovery policy where mutation is involved.

| Group | Routes | Main surfaces |
|---|---:|---|
| Command Center | 5 | Dashboard, Smart Scan, telemetry, activity, notifications |
| AI Intelligence | 3 | AI assistant, provider configuration, model status |
| Optimization | 8 | One Click Boost, profiles, startup, debloat, advanced tweaks |
| Gaming | 7 | Gaming mode, game discovery, FPS/frame time, gaming restore |
| Hardware | 8 | CPU, GPU, memory, motherboard, sensors, devices, vendors |
| Windows | 10 | Services, tasks, updates, repair, boot, drivers, power |
| Storage | 4 | Health, analyzer, cleanup preview, duplicate candidates |
| Network | 3 | Ping, Wi-Fi, DNS benchmark, TCP/traceroute evidence |
| Creator | 3 | Streaming, media capture, audio/MIDI/DAW |
| Privacy & Security | 4 | Privacy, trust, firewall/UAC, credential boundaries |
| Automation | 2 | Scheduled workflows and bounded automation |
| Backup & Recovery | 3 | Snapshots, journal, emergency recovery |
| Reports & Tests | 6 | Reports, benchmarks, self-check, verification, history |
| Tools & Settings | 7 | Settings, localization, integrations, support evidence |

<details>
<summary><strong>Route maturity rules (73/73 Implemented, 0 Limited)</strong></summary>

A route is marked <code>Implemented</code> only when concrete provider behavior, UI control, command/ActionId, capability state, behavioral coverage, evidence, and recovery behavior are present. A visible panel alone never promotes a route.

All 12 formerly <code>Limited</code> routes (Activity &amp; Notifications, Advanced Tweaks, CPU Turbo Diagnostics, Hardware Tuner, FPS &amp; Frame Time, Debloat Center, Windows Update, Repair &amp; Troubleshooting, Trust Center, Hardware Vendor Center, Windows Services, and Scheduled Tasks) now execute real native Windows/COM/PDH/`AllowlistedCommandBroker` workflows with runtime <code>CapabilityRouter</code> state badges (`Ready`, `RequiresElevation`, `RequiresReboot`, `RequiresHardware`, `MissingOptionalProvider`, `UnsupportedByWindowsVersion`, `FailedWithRecovery`) and concrete prerequisite resolution actions. Hardware, elevation, signing, VM, and soak requirements are surfaced honestly per host rather than masked with fabricated telemetry.

<code>Limited = 0</code> and <code>Unsupported = 0</code> reflect complete software workflow implementation across all 73 routes; physical/external qualification remains explicitly tracked by the 5 open blockers in [release-blockers.json](docs/registry/release-blockers.json).

See [FEATURE_CATALOG.md](docs/FEATURE_CATALOG.md), [EMBEDDED_FEATURE_AUDIT.md](docs/EMBEDDED_FEATURE_AUDIT.md), [ROUTE_BEHAVIOR_MATRIX.md](docs/ROUTE_BEHAVIOR_MATRIX.md), and [FEATURE_ACCEPTANCE_MATRIX.md](docs/FEATURE_ACCEPTANCE_MATRIX.md).

</details>

## What HyperBoostX does

### Diagnostics and hardware evidence

- Dashboard telemetry for CPU, memory, storage, network, process activity, uptime, and Windows state when the provider is available.
- Native PDH counters for CPU, DPC/ISR, disk, memory, and pagefile observations.
- Hardware inventory through WMI/CIM, Win32, LibreHardwareMonitorLib, DXGI, dynamic NVIDIA NVML, and dynamic AMD ADLX providers.
- GPU evidence separates adapter information and DXGI video-memory budget from values that cannot be proven on the current host.
- Read-only motherboard, BIOS, battery, device, driver, SMART/NVMe, Event Log, CBS, Windows Update, Defender, Firewall, UAC, Secure Boot, and pending-restart diagnostics.
- WASAPI playback/capture endpoint inventory without opening microphones or audio streams during inventory.
- Camera and microphone privacy-policy inspection without starting capture.

### Smart Scan and performance workflows

- Full, Quick, Gaming, Hardware, Privacy, Drivers, Storage, and Network scan scopes.
- One Click Boost and safe performance profiles with preview, compatibility checks, DPAPI backup, explicit approval, apply, read-back verification, evidence, history, and rollback/recovery state.
- Balanced, Gaming, Competitive Gaming, Streaming, Content Creation, Office, Low Specification PC, Laptop Battery, Quiet, Custom, and Windows Default Restore profile surfaces.
- Process priority and CPU-affinity controls with PID, start-time, session, and protected-target validation.
- Game discovery for Steam, Epic, GOG, Rockstar, Xbox, FiveM, and Roblox paths when present.
- Opt-in gaming session state and profile restoration; no anti-cheat bypass or game-integrity modification.

### Storage and network diagnostics

- HDD, SATA SSD, NVMe, free-space, storage-health, TRIM-capability, and bottleneck observations when supported.
- Bounded read-only folder analysis for largest directories/files, extension distribution, duplicate candidates, and local filename search.
- Cleanup preview and SHA-256 verified temporary-file quarantine with restore; personal files are not silently deleted.
- ICMP ping, jitter/loss sample, bounded traceroute, TCP reachability/RTT, Wi-Fi telemetry, MTU/routes, and read-only DNS benchmarking.
- DNS profile changes are limited to explicitly selected adapters/presets, require consent, create a backup, read back state, and support rollback. No ISP or server latency improvement is promised.

### Windows, repair, and recovery

- Read-only Windows configuration, services, scheduled tasks, startup, power, update-channel, and boot-event evidence.
- Allowlisted SFC/DISM probes, CBS correlation, Windows Update/QFE/WSUS inspection, and post-action verification.
- Protected service/task actions use typed ActionIds, preview/approval, elevation boundary, protected-target rejection, journal evidence, and recovery semantics.
- SQLite integrity checks, encrypted configuration snapshots, live-state diff, transaction journal reconciliation, database backup, emergency recovery, and report history.
- Action states include <code>Ready</code>, <code>Running</code>, <code>Success</code>, <code>Already Applied</code>, <code>Failed</code>, <code>Verification Failed</code>, <code>Unsupported</code>, <code>Blocked by Safety Guard</code>, <code>Permission Required</code>, <code>Restart Required</code>, and <code>Rolled Back</code>.

### Gaming, FPS, creator, audio, and DJ/DAW

- Process-bound PresentMon capture with PID/start-time validation, allowlisted executable detection, managed CSV evidence, provenance, frame-time parsing, percentile analysis, and fail-closed handling for missing/empty/corrupt output.
- Native DWM compositor and optional DXGI ETW frame-timing paths; the non-elevated DWM path is available, while elevated live DirectX ETW qualification remains open.
- Creator readiness for Windows Graphics Capture, window/display sources, NVENC/AMF/Quick Sync, OBS/Streamlabs detection, WASAPI, ASIO, and profile export.
- Native NAudio WASAPI, ASIO, and MIDI enumeration; DJ track BPM/key/waveform/beat-grid analysis; deck sync; two-deck rendering; speaker test tone; loopback test; and read-only VST3 discovery.
- No GPL OBS/FFmpeg runtime is bundled, no plugin assembly is executed automatically, and no anti-cheat or game-integrity mechanism is modified.

### Reports, trust, and external evidence

- Redacted JSON, Markdown, CSV, and HTML report export.
- Before/After report comparison, benchmark session history, activity/notification history, and privacy-aware support evidence.
- Trust Center checks Authenticode state, SBOM/package evidence, SQLite integrity, registered ActionIds, external-tool provenance, and offline limitations.
- Twenty-one typed external-tool/reference adapters cover FPS, hardware, startup, process, repair, storage, and memory evidence.
- Tools are detected/imported only when explicitly available; the application does not silently download or install them.

## Safety model

Every system mutation follows the same lifecycle:

<p align="center">
  <img src="docs/assets/hyperboostx-readme-pipeline.svg" alt="Measure, preview, apply, verify, and recover pipeline" width="100%">
</p>

~~~text
Read current state
        ↓
Validate capability, target, permission, and conflicts
        ↓
Preview the exact change
        ↓
Receive explicit user consent
        ↓
Create a DPAPI-encrypted backup
        ↓
Apply through a bounded provider/worker
        ↓
Read back and verify the result
        ↓
Write evidence to SQLite journal and history
        ↓
Rollback or recover when supported
~~~

The safety boundary includes:

- Only compiled, typed ActionIds may mutate state; arbitrary shell, PowerShell, registry-write, task-XML, script-runner, plugin, or AI execution is not exposed.
- The GUI and CLI run as the invoking user by default. Elevation is requested only for a specific allowlisted action.
- Protected targets include system/security, anti-cheat, cross-session, PID ≤ 4, self-process, and cooling/fan/pump targets.
- Protected boot, login, security, networking, accessibility, driver, recovery, and anti-cheat services/tasks are rejected.
- Automatic BIOS changes, overclocking, voltage changes, firmware changes, Defender/Windows Update disabling, unsafe boot changes, untrusted driver installation, and critical-file deletion are blocked.
- PID reuse is guarded with process start-time/session validation. Partial failures are recorded and rollback is attempted only when a valid recovery path exists.

Read [SECURITY_MODEL.md](docs/SECURITY_MODEL.md), [SAFETY_CONTRACT.md](docs/SAFETY_CONTRACT.md), and [SECURITY_THREAT_MODEL.md](docs/SECURITY_THREAT_MODEL.md) for the complete contract.

## Privacy and data handling

- Core operation is local-first. The default build does not enable cloud sync, analytics, automatic update downloads, AI requests, or Discord uploads.
- Diagnostic scans can read hardware names, process names, installed applications, startup commands, network addresses, and event metadata. Review any export before sharing it.
- Reports, action records, snapshots, and recovery metadata remain under <code>%LOCALAPPDATA%\\HyperBoostX\\v3</code> and use Windows DPAPI where applicable.
- Export sanitization masks common profile paths, IPv4 addresses, and token-like strings. Redaction is best-effort; device, application, or IPv6 identifiers may still be identifying.
- Ping sends ICMP only when requested. Camera and microphone capture are not started by inventory scans.
- Optional webhooks or external providers require explicit configuration and consent. Credentials remain in the protected local store and are not written to source code or public reports.

See [PRIVACY.md](PRIVACY.md) and [THIRD_PARTY_NOTICES.md](THIRD_PARTY_NOTICES.md).

## Architecture

~~~mermaid
flowchart LR
    UI["WPF UI / ViewModels"] --> Contract["Feature Contract Registry"]
    Contract --> Provider["Typed Feature Provider"]
    Provider --> Native["Native Windows API / Licensed Component"]
    Provider --> Engine["ActionEngine / Safety Guard"]
    Engine --> Worker["Bounded Worker / UAC Boundary"]
    Engine --> Store["SQLite + DPAPI + Journal + Snapshots"]
    Store --> Verify["Verification + Reports + Recovery Evidence"]
    CLI["hbx.exe CLI"] --> Provider
    CLI --> Engine
~~~

| Project | Responsibility |
|---|---|
| [src/HyperBoostX.Core/](src/HyperBoostX.Core/) | Contracts, ActionIds, reports, storage, profiles, safety, journal, and recovery |
| [src/HyperBoostX.Windows/](src/HyperBoostX.Windows/) | WMI/CIM, Win32, PDH, DXGI, WASAPI, ETW, PresentMon, storage, network, repair, and hardware providers |
| [src/HyperBoostX.App/](src/HyperBoostX.App/) | WPF shell, route panels, view-models, localization, accessibility, and UI automation |
| [src/HyperBoostX.Worker/](src/HyperBoostX.Worker/) | Bounded authenticated worker/elevation boundary |
| [src/HyperBoostX.Cli/](src/HyperBoostX.Cli/) | Read-only diagnostics, benchmark, report, history, verification, rollback, and recovery commands |
| [tests/HyperBoostX.Tests/](tests/HyperBoostX.Tests/) | Focused behavior, provider, safety, registry, maturity, and recovery tests |

## CLI and recovery tool

The CLI shares the native providers, Safety Guard, journal, and recovery engine with the GUI.

~~~powershell
dotnet run --project src/HyperBoostX.Cli/HyperBoostX.Cli.csproj -- help
~~~

Command groups include:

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
hbx verify-signed --require-signed
hbx script list | verify | run
hbx rollback <change-id> --yes
hbx rollback-session <session-id> --yes
hbx report <output.json>
hbx export <Center> <output.json|md|csv|html>
~~~

Use <code>--data-dir &lt;path&gt;</code> to run an isolated local data directory. Treat raw history and reports as potentially private. <code>--yes</code> is explicit command-line consent; it does not bypass ActionId allowlists or protected-target guards.

## Build from source

### Requirements

- Windows 10 or Windows 11 x64.
- [.NET SDK 10.0.405](https://dotnet.microsoft.com/download/dotnet/10.0), or a compatible .NET 10 feature band accepted by [global.json](global.json).
- NSIS 3 is required only for packaging the Windows installer.
- Optional hardware and external tools are not required to build or run the core application.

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

The package script publishes self-contained <code>win-x64</code> application, worker, and CLI outputs; creates the NSIS installer and portable ZIP; generates checksums and SBOM evidence; runs the portable smoke test; and writes a release manifest.

~~~powershell
powershell -NoProfile -ExecutionPolicy Bypass -File scripts/package.ps1
~~~

For a real Authenticode package, supply an owner-controlled certificate thumbprint and timestamp server:

~~~powershell
powershell -NoProfile -ExecutionPolicy Bypass -File scripts/package.ps1 -CertificateThumbprint 'THUMBPRINT' -TimestampServer 'https://timestamp.digicert.com' -RequireSigned
~~~

Generated <code>dist/</code>, <code>bin/</code>, <code>obj/</code>, <code>publish/</code>, and <code>artifacts/</code> outputs are local/CI artifacts and are intentionally excluded from the source commit.

### UI smoke

After publishing a local executable, run the isolated UI smoke with absolute paths:

~~~powershell
powershell -NoProfile -ExecutionPolicy Bypass -File scripts/ui-smoke.ps1 -Executable 'ABSOLUTE_PATH\\artifacts\\publish\\win-x64\\HyperBoostX.exe' -DataDirectory 'ABSOLUTE_PATH\\artifacts\\ui-smoke-data' -OutputDirectory 'ABSOLUTE_PATH\\artifacts\\ui-smoke-evidence'
~~~

## Release archive

All historical V1–V2.10 release objects and assets have been migrated into this canonical repository.

| Link | Purpose |
|---|---|
| [All releases](https://github.com/jxxzy/hyperboostx-v3/releases) | Browse all 35 migrated releases and their assets |
| [Latest release page](https://github.com/jxxzy/hyperboostx-v3/releases/latest) | Open the repository's current GitHub latest-release pointer |
| [All tags](https://github.com/jxxzy/hyperboostx-v3/tags) | Inspect the migrated V3 and legacy tag history |
| [Legacy release index](docs/LEGACY_RELEASE_INDEX.md) | Read the migration/provenance index |

> [!WARNING]
> The release archive is preserved for provenance and download continuity. The repository's current public verdict remains an unsigned development build with environment qualification pending. Validate the release notes, checksum, signing state, and hardware scope before installing.

## Qualification blockers

The functional gate is green, but these environment gates remain open:

| ID | State | Required evidence |
|---|---|---|
| <code>BLK-SIGN-001</code> | Publisher pending | Owner-provided OV/EV Authenticode certificate, signed package, timestamp, and signature verification |
| <code>BLK-ETW-002</code> | Permission required | Elevated live <code>Microsoft-Windows-DXGI</code>/PresentMon ETW capture against a real DirectX game process |
| <code>BLK-VM-003</code> | Environment pending | Disposable Windows 10/11 VM evidence for UAC, mutation, rollback, reboot, upgrade, repair, and uninstall |
| <code>BLK-HW-004</code> | Hardware pending | Physical AMD, Intel, and laptop matrix; NVIDIA RTX 3090 Ti, 125/150/200% DPI, and UIA screen-reader tree are already evidenced on the current host |
| <code>BLK-SOAK-005</code> | Environment pending | Dedicated 24–72 hour soak run; the bounded harness has a verified 30-second smoke |
| <code>BLK-LIC-006</code> | Closed | Optional HWiNFO compatibility decision |
| <code>BLK-DATA-007</code> | Closed | Owner actual dataset and 365 technical-reference sign-off |

Strict master traceability still reports **2,902 open mandatory items** across 4,052 total requirements (`1,150 IMPLEMENTED_VERIFIED`, `293 PARTIAL_VERIFIED`). Full 606-entry legacy functional parity is therefore not claimed. Source-bound closure evidence is available in [`evidence/SHA256SUMS.txt`](evidence/SHA256SUMS.txt), [`evidence/closure-manifest.json`](evidence/closure-manifest.json), and [`evidence/FINAL-STABLE-GATE.md`](evidence/FINAL-STABLE-GATE.md). Package binaries and `dist/` remain CI/local outputs and are intentionally not committed to source.

Do not call this release Stable until the blockers are closed with reproducible evidence. A successful source build, navigation smoke, unsigned package, or passing unit suite alone is not Stable certification.

## External tools and licensing

The external-tool registry contains 21 allowlisted references/adapters:

- FPS/frame time: PresentMon, CapFrameX, AMD OCAT, NVIDIA FrameView, MSI Afterburner/RTSS.
- Hardware/sensors: HWiNFO SDK, CPU-Z, GPU-Z, CrystalDiskInfo, FanControl.
- Startup/process: Autoruns, Process Explorer, Windows Task Manager.
- Repair/diagnostics: WPR, WPA, LatencyMon.
- Storage: WizTree, TreeSize, Everything.
- Memory/stability: MemTest86, OCCT.

All are <code>MayBundle = false</code>; none is silently downloaded or bundled. HWiNFO SDK is explicitly <code>License Required</code>. Native and Windows-provided equivalents are used whenever available. See [EXTERNAL_TOOLS.md](docs/EXTERNAL_TOOLS.md), [LICENSE_MATRIX.md](docs/LICENSE_MATRIX.md), and [SOURCE_PROVENANCE.md](docs/SOURCE_PROVENANCE.md).

## Legacy migration and provenance

V3 source is canonical at the repository root. Historical V1–V2.10 material remains under [legacy/](legacy/) as provenance/reference content and is not loaded automatically by the V3 runtime.

- Complete old <code>main</code> snapshot: [legacy/original-main/](legacy/original-main/).
- Version snapshots: [legacy/v1/](legacy/v1/), [legacy/v1.1/](legacy/v1.1/), [legacy/v1.2/](legacy/v1.2/), [legacy/v1.3/](legacy/v1.3/), [legacy/v2.0/](legacy/v2.0/), and [legacy/v2.10/](legacy/v2.10/).
- Historical tags and releases: [LEGACY_RELEASE_INDEX.md](docs/LEGACY_RELEASE_INDEX.md) and [LEGACY_MIGRATION_MATRIX.md](docs/LEGACY_MIGRATION_MATRIX.md).
- V3 implementation source: [src/](src/); legacy code is not a hidden runtime dependency.

## Repository map

~~~text
src/                  Canonical .NET/WPF implementation
tests/                Focused automated tests
docs/                 Contracts, evidence, registries, security, and release gates
scripts/              Build, package, smoke, qualification, and validation tools
packaging/            NSIS installer definition and third-party notices/licenses
legacy/               Historical V1–V2.10 source and migration provenance
.github/workflows/    Windows CI and package/release workflows
~~~

## Documentation

- [Release status](RELEASE_STATUS.md)
- [Development progress](DEVELOPMENT_PROGRESS.md)
- [Release blocker matrix](docs/RELEASE_BLOCKER_MATRIX.md)
- [Final acceptance](docs/FINAL_ACCEPTANCE.md)
- [Feature contracts](docs/FEATURE_CONTRACTS.md) and [registry](docs/registry/feature-contracts.json)
- [Feature catalog](docs/FEATURE_CATALOG.md)
- [Embedded feature audit](docs/EMBEDDED_FEATURE_AUDIT.md)
- [Embedded integration matrix](docs/EMBEDDED_INTEGRATION_MATRIX.md)
- [Menu audit and dedup matrix](docs/MENU_AUDIT_AND_DEDUP_MATRIX.md)
- [Feature acceptance matrix](docs/FEATURE_ACCEPTANCE_MATRIX.md)
- [External tools and licensing](docs/EXTERNAL_TOOLS.md)
- [Technical reference sign-off](docs/TECHNICAL_REFERENCE_365_SIGNOFF.md)
- [Safety contract](docs/SAFETY_CONTRACT.md)
- [Security model](docs/SECURITY_MODEL.md) and [threat model](docs/SECURITY_THREAT_MODEL.md)
- [Privacy](PRIVACY.md)
- [Installation guide](docs/INSTALL_GUIDE.md)
- [Troubleshooting](docs/TROUBLESHOOTING.md)
- [Owner dataset provenance](docs/datasets/DATASET_PROVENANCE.md)
- [Third-party notices](THIRD_PARTY_NOTICES.md)

---

<p align="center">
  <strong>HyperBoostX V3</strong><br>
  <sub>NEXORAID · LOCAL-FIRST · ACTION-FIRST · REVERSIBLE · EVIDENCE-DRIVEN</sub><br><br>
  <a href="https://github.com/jxxzy/hyperboostx-v3/releases">Releases</a> ·
  <a href="https://github.com/jxxzy/hyperboostx-v3/issues">Issues</a> ·
  <a href="https://github.com/jxxzy/hyperboostx-v3">Repository</a>
</p>
