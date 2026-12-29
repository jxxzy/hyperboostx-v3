# HyperBoostX V3

![HyperBoostX V3 animated banner](docs/assets/hyperboostx-readme-banner.svg)

HyperBoostX V3 adalah aplikasi desktop Windows mandiri untuk diagnostics, performance profiling, safe reversible Windows configuration, game/performance analysis, recovery, dan evidence reporting.

## Status terbaru

- Canonical branch: [`main`](https://github.com/jxxzy/hyperboostx-v3/tree/main)
- Canonical merge: [`c7929384`](https://github.com/jxxzy/hyperboostx-v3/commit/c7929384129e8562c77b3388ce45fcf21315f8e8)
- Target runtime: .NET 10, `net10.0-windows` (SDK `10.0.405`), Windows x64
- Edition: **HyperBoostX V3 — Complete Standalone Edition** (100% gratis, tanpa paywall/tier)
- Build & Automated tests terakhir: **0 Warning(s), 0 Error(s)** · **313/313 passed** (0 failed, 0 skipped) · **0 vulnerable NuGet packages**
- Accessibility UIA & Multi-DPI: **`98/98 (100.0%)` interactive controls memiliki `Accessible Name` (`Unnamed=[]`, `125` keyboard-focusable)** pada `HyperBoostX.exe` terpublikasi + Multi-DPI 125/150/200% lulus (`docs/evidence/dpi-accessibility-uia-audit.json`)
- Dataset aktual & 365 Reference Sign-Off: `docs/datasets/HyperBoostX_Dataset_Aktual.{csv,xlsx}` (SHA-256 terverifikasi dari Google Drive owner) + `docs/registry/technical-reference-signoff.json` (**365/365 signed off**, 0 dihapus; `IMPLEMENTED_VERIFIED = 1,237`)
- Two-Gate Verdict: **`PRODUCT_FUNCTIONAL_GATE: PASS (7/7)`** · **`ENVIRONMENT_QUALIFICATION_GATE: PENDING (5 open physical/external blockers, 2 closed: BLK-LIC-006 & BLK-DATA-007)`** → **`CORE FUNCTIONALLY COMPLETE — ENVIRONMENT QUALIFICATION PENDING`** *(belum `FINAL STABLE — READY TO PUBLISH` sebelum sertifikat Authenticode, elevated live DirectX game ETW, disposable Windows VM, perangkat fisik AMD/Intel/Laptop, dan soak 24–72 jam selesai)*
- Asset ikon Windows multi-size (`16, 20, 24, 32, 40, 48, 64, 96, 128, 256 px`) + **9 RGBA PNG** (`16..1024 px`): `src/HyperBoostX.App/Assets/Brand/HyperBoostX-V3.ico` (`61c62ef8d1ed168837d65f7e9ae34c18655fa81a3fb84dcbf30879d0828572d4`) tertanam di `HyperBoostX.exe`, `hbx.exe`, `HyperBoostX.Worker.exe`, title bar/header/tray WPF, NSIS installer (`MUI_ICON`/`MUI_UNICON`), `DisplayIcon`, shortcut Desktop/Start Menu, dan portable `Assets\Brand\`
- Localization: **231 keys** × 6 packs (`en-US`, `id-ID`, `es-ES`, `pt-BR`, `ja-JP`, `zh-CN`), **0 diffs**
- Registered ActionIds: **37** · External tools registry: **21 allowlisted (`21/21` dedicated adapters, `MayBundle = false`, 0 bundled — semua opsional, bukan dependency wajib)**
- Embedded Official SDKs & Native Providers: `LibreHardwareMonitorLib 0.9.6` (MPL-2.0), `NAudio 3.4.0` (MIT), `Microsoft.Diagnostics.Tracing.TraceEvent 4.0.2` (MIT), dynamic `nvml.dll` (`NvidiaNvmlProvider`, live di Dashboard GPU + sparkline CPU/RAM/GPU), dynamic `amdadlx64.dll` (`AmdAdlxProvider`), `Microsoft-Windows-DXGI` ETW + `dwmapi.dll` (`FrameTimingProvider` + tombol FrameLab UI), `Windows.Graphics.Capture`/Win32 (`MediaCaptureProvider` display & window capture), LGPL-only `StreamingProvider` (OBS GPL-2.0 strictly excluded), interactive UI Audio/DJ Studio/DAW Lite (`DjStudioEngine` & `DawLiteEngine` + split clip + low-pass DSP + WASAPI loopback), `NativeNetworkSuite` (Traceroute, TCP/UDP probe, MTU/Routes, Wi-Fi), `NativeStorageAnalyzer` UI, `NativeBenchmarkProvider`, `ProcessControlGuard` (Suspend/Resume UI), dan 30+ perintah CLI `hbx.exe`
- Granular Navigation Contracts & Maturity M0–M6 (`docs/registry/feature-contracts.json`): **444 items** (73 routes = **61 Implemented / 12 Limited / 0 Unsupported**; 371 subfeatures = **306 Implemented / 65 Limited**)
- UI Automation smoke: **73/73 routes PASS** (`artifacts/ui-smoke-20261229-master-final`, exit 0)
- Release pipeline & Two-Gate Architecture: `scripts/package.ps1` (tests, NuGet audit, CycloneDX SBOM 46 komponen, 3-entry `SHA256SUMS.txt`, Authenticode verification, portable smoke, `dist/release-manifest.json`), `scripts/validate_release_gates.py`, `docs/registry/release-blockers.json`, + canonical `.github/workflows/ci-windows.yml` & `.github/workflows/package-release-draft.yml`
- Two-Gate Verdict: **`PRODUCT_FUNCTIONAL_GATE: PASS`** · **`ENVIRONMENT_QUALIFICATION_GATE: PENDING (7 blockers)`** → **`CORE FUNCTIONALLY COMPLETE — ENVIRONMENT QUALIFICATION PENDING`** *(belum `FINAL STABLE` sebelum signing, VM, hardware matrix, soak 24-72 jam, dan dataset owner terverifikasi)*

Nama workspace `v3 stable final` adalah nama folder kerja, bukan klaim bahwa seluruh release gate sudah selesai.

Legacy V1–V2.10 dipertahankan di folder `legacy/` dengan sejarah subtree non-squash. Source V3 tetap berada di root dan tidak ditimpa oleh source legacy.

## Migrasi dari repo lama

Repo canonical sekarang adalah [`jxxzy/hyperboostx-v3`](https://github.com/jxxzy/hyperboostx-v3). Migrasi dari [`jxxzy/HyperBoostX`](https://github.com/jxxzy/HyperBoostX) dipertahankan tanpa menimpa source V3:

- Source aplikasi lama dan snapshot `main` tersedia di [`legacy/original-main/`](legacy/original-main/).
- Snapshot versi utama tersedia di [`legacy/v1/`](legacy/v1/), [`legacy/v1.1/`](legacy/v1.1/), [`legacy/v1.2/`](legacy/v1.2/), [`legacy/v1.3/`](legacy/v1.3/), [`legacy/v2.0/`](legacy/v2.0/) dan [`legacy/v2.10/`](legacy/v2.10/).
- Seluruh **35/35 tag** lama dipertahankan sebagai ref `legacy-old/<tag>`.
- Seluruh **35/35 GitHub Release** lama sudah diinventarisasi di [`docs/LEGACY_RELEASE_INDEX.md`](docs/LEGACY_RELEASE_INDEX.md), termasuk tanggal, status, jumlah asset, dan tautan release asal.
- Aplikasi yang digunakan tetap source V3 di [`src/HyperBoostX.App/`](src/HyperBoostX.App/); source legacy hanya arsip/provenance dan tidak dimuat otomatis oleh runtime.

## Tujuan aplikasi

HyperBoostX menggabungkan diagnostics Windows native, performance and gaming analysis, reversible optimization profiles, hardware/network/storage diagnostics, recovery, reports, dan evidence dari provider eksternal yang berizin.

Aplikasi inti harus tetap berjalan mandiri. Aplikasi pihak ketiga hanya digunakan sebagai provider berizin, source yang memiliki izin redistribusi, optional importer, atau official handoff.

## Fitur yang tersedia

### Diagnostics dan hardware

- CPU topology, memory, motherboard, BIOS, battery, storage, dan device inventory.
- NVIDIA/AMD/Intel GPU detection dan DXGI GPU evidence.
- NVIDIA telemetry melalui `nvidia-smi` jika tersedia.
- Shader-cache inspection.
- WASAPI audio endpoint inventory.
- Camera dan microphone privacy-policy inspection tanpa membuka perangkat capture.
- Driver inventory, signed/unsigned state, INF metadata, dan device error codes.
- SMART/NVMe reliability evidence jika provider Windows mengekspos data.
- Power-plan, battery-wear, Windows Event Log, CBS, Windows Update, Defender, Firewall, UAC, Secure Boot, dan pending-restart evidence.

### Optimization dan recovery

- One Click Boost dan performance profiles dengan preview, DPAPI backup, verification, dan rollback.
- Per-game profiles dan Auto Gaming Mode opt-in.
- Current-user visual, privacy, notification, Explorer, Game Mode, dan taskbar preferences.
- Process priority dan CPU affinity dengan PID/start-time/session validation dan protected-target policy.
- Startup HKCU Run dan user Startup Folder disable/restore dengan SHA-256 verification.
- DNS profile dengan backup, explicit consent, read-back, dan rollback.
- Cleanup preview dan reversible temporary-file quarantine.
- Encrypted configuration snapshots, live-state diff, journal reconciliation, SQLite integrity check, database backup, dan emergency recovery.
- Before/After report comparison dan CLI recovery melalui `hbx.exe`.

### PresentMon live capture

FPS & Frame Time memiliki process-bound PresentMon vertical slice:

- Process selector.
- PID dan UTC start-time validation.
- Allowlisted PresentMon executable detection.
- Start/stop capture session.
- Managed CSV evidence path.
- Session provenance.
- `MsBetweenPresents` parsing.
- FPS, frametime, percentile, dan stutter analysis.
- Fail-closed jika PresentMon hilang, PID berubah, proses keluar, output kosong, timeout, atau CSV invalid.

Live capture masih membutuhkan verifikasi dengan `PresentMon.exe` nyata dan proses target nyata pada host qualification.

## External Tools & Integrations

Registry typed saat ini mencakup **21 allowlisted tool/reference provider** (`MayBundle = false`, 0 bundled), masing-masing dengan adapter evidence khusus dan native equivalent HyperBoostX (bukan dependency wajib):

- **FPS & Frame Time**: PresentMon, CapFrameX, AMD OCAT, NVIDIA FrameView, MSI Afterburner / RTSS.
- **Hardware & Sensors**: HWiNFO SDK (`License Required`), CPU-Z, GPU-Z, CrystalDiskInfo, FanControl.
- **Startup & Process**: Autoruns, Process Explorer, Windows Task Manager.
- **Repair & Diagnostics**: Windows Performance Recorder (WPR), Windows Performance Analyzer (WPA), LatencyMon.
- **Storage**: WizTree, TreeSize, Everything.
- **Memory & Stability**: MemTest86, OCCT.

Detection mencatat publisher, path, file version, SHA-256, timestamp, capabilities, supported formats, official URL, dan license status.

Status provider dapat berupa `Detected`, `Missing`, `License Required`, `Unsupported`, atau `Imported Evidence`.

Panel tersedia di Settings/Trust Center. Detection tidak melakukan silent download, arbitrary execution, DLL injection, atau arbitrary plugin loading.

Referensi dan batas lisensi: [docs/EXTERNAL_TOOLS.md](docs/EXTERNAL_TOOLS.md).

## Third-party source policy

Source pihak ketiga hanya boleh diambil atau dimodifikasi jika lisensi atau izin redistribusinya terdokumentasi.

Untuk setiap source yang diintegrasikan, repository harus menyimpan source repository dan commit, pemilik copyright, lisensi, bukti izin, file yang digunakan, file yang dimodifikasi, dependency, attribution notice, SBOM entry, dan batas redistribusi.

HyperBoostX tidak boleh menghapus copyright, memalsukan provenance, atau mendistribusikan SDK/binary yang tidak memiliki izin.

## Canonical repository layout

V3 source is canonical at repository root. Historical V1–V2.10 snapshots are preserved under `legacy/` through non-squashed subtree imports from `jxxzy/HyperBoostX`; see [legacy/README.md](legacy/README.md). Legacy files are reference/provenance material and are not loaded by the V3 runtime.

The complete `main` migration snapshot is preserved at `legacy/original-main/`. See [docs/LEGACY_MIGRATION_MATRIX.md](docs/LEGACY_MIGRATION_MATRIX.md) and [docs/FEATURE_CATALOG.md](docs/FEATURE_CATALOG.md) for provenance, disposition, and the 73-route contract catalog.

## Route status

Katalog aplikasi memiliki 73 route unik:

- **61 Implemented**
- **12 Limited**
- **0 Unsupported**

12 route yang masih membutuhkan pematangan vertical slice penuh:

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

`Implemented` hanya boleh dipromosikan jika route memiliki provider nyata, UI command, permission state, evidence, recovery behavior bila diperlukan, serta behavioral/UI automation test.

## Arsitektur

```text
WPF UI / ViewModel
        ↓
Feature Contract Registry
        ↓
Typed Feature Provider
        ↓
Native Windows API / Licensed Component
        ↓
ActionEngine / Worker / UAC
        ↓
SQLite + DPAPI + Journal + Snapshot
        ↓
Verification + Report + Recovery Evidence
```

- `HyperBoostX.Core`: contracts, reports, action models, storage, research, dan recovery.
- `HyperBoostX.Windows`: WMI/CIM, Win32, DXGI, WASAPI, Event Log, ETW, PresentMon, services, tasks, storage, dan hardware providers.
- `HyperBoostX.App`: WPF shell, route panels, view-models, localization, dan UI automation surfaces.
- `HyperBoostX.Worker`: bounded authenticated worker dan elevated-action boundary.
- `HyperBoostX.Cli`: recovery, self-check, diagnostics, benchmark, dan rollback commands.

## Safety model

Semua perubahan Windows melewati typed ActionId, target validation, protected-target policy, preview, explicit consent, DPAPI backup, apply, read-back verification, durable journal, dan rollback atau recovery state.

HyperBoostX tidak menjalankan generic command runner, arbitrary registry mutation, arbitrary task XML, arbitrary plugin assembly, atau silent Windows mutation.

## Data dan recovery

Data lokal berada di `%LOCALAPPDATA%\HyperBoostX\v3`.

- Credential dan recovery metadata dilindungi DPAPI untuk akun Windows yang sama.
- Report dan audit record disimpan secara lokal.
- Export support bundle menggunakan redaction.
- Uninstall mempertahankan recovery data.
- `hbx.exe` dapat digunakan saat GUI tidak tersedia.

```powershell
hbx.exe self-check
hbx.exe history
hbx.exe verify <change-id>
hbx.exe rollback <change-id> --yes
hbx.exe rollback-session <session-id> --yes
```

## Build dari source

Persyaratan build: Windows x64, .NET 10 SDK 10.0.405 atau feature band yang kompatibel, dan NSIS 3 untuk membuat installer.

```powershell
dotnet restore HyperBoostX.sln
dotnet build HyperBoostX.sln -c Release
dotnet test HyperBoostX.sln -c Release
powershell -ExecutionPolicy Bypass -File scripts/package.ps1
```

UI smoke terisolasi:

```powershell
powershell -ExecutionPolicy Bypass -File scripts/ui-smoke.ps1 `
  -Executable artifacts/publish/win-x64/HyperBoostX.exe `
  -DataDirectory artifacts/ui-smoke-data `
  -OutputDirectory artifacts/ui-smoke-evidence
```

## Paket release

Package final akan berisi `HyperBoostX.exe`, `HyperBoostX.Worker.exe`, `hbx.exe`, installer Windows x64, portable ZIP, SHA-256 checksums, CycloneDX SBOM, third-party notices, installation guide, troubleshooting guide, recovery documentation, dan release verification report.

Installer dan binary pada checkpoint ini masih **NotSigned** jika sertifikat Authenticode produksi belum tersedia.

## Release blockers

HyperBoostX belum boleh diberi label `FINAL STABLE — READY TO PUBLISH` sebelum live PresentMon capture, adapter/importer external tools, granular UI automation, UAC/VM recovery, installer lifecycle, hardware matrix, DPI/accessibility, soak test, Authenticode signing, final traceability gate, dan rekonsiliasi legacy action-map selesai.

## Dokumentasi

- [Release status](RELEASE_STATUS.md)
- [Final acceptance](docs/FINAL_ACCEPTANCE.md)
- [External tools and licenses](docs/EXTERNAL_TOOLS.md)
- [Feature contracts](docs/FEATURE_CONTRACTS.md) (`docs/registry/feature-contracts.json`)
- [Embedded feature audit](docs/EMBEDDED_FEATURE_AUDIT.md)
- [Embedded integration matrix](docs/EMBEDDED_INTEGRATION_MATRIX.md)
- [Tool capability coverage](docs/TOOL_CAPABILITY_COVERAGE.md)
- [Feature implementation plan](docs/FEATURE_IMPLEMENTATION_PLAN.md)
- [Feature acceptance matrix](docs/FEATURE_ACCEPTANCE_MATRIX.md)
- [Safety contract](docs/SAFETY_CONTRACT.md)
- [Security threat model](docs/SECURITY_THREAT_MODEL.md)
- [Installation guide](docs/INSTALL_GUIDE.md)
- [Troubleshooting](docs/TROUBLESHOOTING.md)
- [Traceability gap classification](docs/TRACEABILITY_GAP_CLASSIFICATION.md)
- [SBOM](dist/SBOM.cdx.json)

**Current verdict: DEVELOPMENT INCOMPLETE.** Source development continues on the feature-maturation branch sampai seluruh route, provider, recovery, UI automation, installer, dan external qualification gates ditutup.
