# HyperBoostX V3 — Feature Implementation Plan & Qualification Roadmap

## Completed Maturation Stages (Tahap 1 – Tahap 5)

1. **Tahap 1 — Canonical Source of Truth**: Replaced generic `FeatureContractRegistry` with explicit contracts for all **73 routes** and **371 subfeatures** (**444 navigation items**), exported to `docs/registry/feature-contracts.json`, validated via reflection against `ShellViewModel` and `Runtime.Engine.Actions` (**69 ActionIds** across 60 current-user + 9 elevated-only Worker actions, plus 61 allowlisted PowerShell 5.1 scripts), and synchronized counts across all registries and documentation (`69` ActionIds, `21` external tools).
2. **Tahap 2 — Granular Subfeature Wiring**: Added dedicated `RouteDiagnostics` providers for 8 routes previously using generic center scans (`Streaming Center`, `Audio & DJ Performance`, `Webcam Diagnostics`, `Laptop & Battery`, `Smart Memory Guard`, `CPU Optimization`, `Privacy Center`, `Game Boost Engine`), added FiveM/Roblox local client discovery in `GameDiscovery`, and verified existing subfeatures with focused behavioral tests (`FeatureContractRegistryTests`).
3. **Tahap 3 — 12 Limited Route Vertical Slices + 21 Specialized Tool Adapters**:
   - Hardened `PresentMonCapture` (PID/start-time validation, target-exit tracking, empty/corrupt CSV fail-closed handling, stop timeout/cancellation, DPAPI `frame-capture-history`, and restart-mid-capture recovery).
   - Added Repair DISM/SFC exit-code interpreters and bounded 64 KiB `CBS.log` tail correlation.
   - Separated Windows Update WUA pending channels (Software/Defender/Driver), QFE hotfixes, Store disclosures, and 3-source pending-restart indicators (`CBS`, `WindowsUpdate`, `PendingFileRenameOperations`).
   - Added Debloat metadata dependency/impact preview (`BuildUninstallPreview`) alongside `ms-settings:appsfeatures` handoff.
   - Added Activity & Notifications filter reset (`ClearNotificationFiltersCommand`) and behavioral verification.
   - Added Trust Center offline revocation disclosure, plugin fail-closed policy, SBOM `docs/SBOM.cdx.json` verification, and data-sharing boundary.
   - Replaced generic compatibility parsing with **21/21 specialized external tool adapters** (including `TaskManagerAdapter`, `CpuZAdapter`, `GpuZAdapter`, `CrystalDiskInfoAdapter`, `OcctAdapter`, `LatencyMonAdapter`, `StorageScannerAdapter`, `FanControlAdapter`, `MemTest86Adapter`, `MsiAfterburnerAdapter`) and enhanced `ExternalToolDetection` with `App Paths`, `DisplayIcon`, and bounded depth-2 search.
4. **Tahap 4 — Complete Release Pipeline**: Upgraded `scripts/package.ps1` with automated test gate, NuGet vulnerability audit, CycloneDX SBOM generation (`dist/SBOM.cdx.json` + packaged `docs/SBOM.cdx.json`), full compliance docs copy, 3-entry `dist/SHA256SUMS.txt`, Authenticode verification, automated portable ZIP smoke, optional clean-runner installer smoke, and `dist/release-manifest.json`.
5. **Tahap 5 — Canonical Root CI/CD**: Added `.github/workflows/ci-windows.yml` and manual `.github/workflows/package-release-draft.yml`.

## Open External Qualification Blockers (Tahap 6 — Required Before Final Stable)

- Disposable Windows 10/11 VM for elevated UAC cross-elevation worker IPC, Services/Tasks/DNS mutation & rollback, and crash/power-loss reboot recovery.
- Clean-environment installer lifecycle qualification (fresh install, same-version repair, cross-version upgrade, silent uninstall).
- Live `PresentMon.exe` qualification against real running games/processes.
- Multi-hardware matrix (Intel/AMD CPUs, NVIDIA/AMD/Intel GPUs, laptops/desktops, NVMe/SATA/HDD).
- Multi-DPI (100/125/150/200%) visual & screen-reader accessibility qualification.
- 24–72 hour soak/stability qualification.
- Production Authenticode code-signing certificate (builds remain honestly `NotSigned`).
- Owner actual measurement dataset (`HyperBoostX_Dataset_Aktual.xlsx`/`.csv`) delivery and 365 technical reference validations.
