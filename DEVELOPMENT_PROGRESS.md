# HyperBoostX V3 development checkpoint

Updated: 2026-11-16 (Asia/Jakarta). Active requirements: `docs/MASTER_DEVELOPMENT_TASK.md`.

Latest continuation: implemented and UI-smoke-verified per-user single-instance activation: a second launch against the same isolated data directory restores the existing minimized window, while a distinct data directory runs an independent instance. Added a narrow shutdown-race guard to activation dispatch. The supplied technical reference matrix is checked into `docs/registry/technical-reference-matrix.json`; the canonical generator registers all 365 assignments across 73 menus and 158 distinct URLs (109 source-tagged web-confirmed; 49 candidate-direct-link). All 49 candidate URLs received limited source-level checks; five supplied URLs returned 404, with alternatives identified for three, and one vendor page returned 403. These checks do not establish API/license/platform compatibility. Added `docs/SECURITY_THREAT_MODEL.md`, a source-grounded description of the current asInvoker/in-process boundary, threats, required broker protocol, and isolated test gates. It does not claim that a privileged worker, authenticated IPC, or security audit exists. The generator now records the threat-model document as verified, privilege separation as partial, and privileged IPC as unsupported. Current matrix: 4,039 requirements; 4,022 mandatory items remain unverified. Stable remains blocked. The persistent ordered backlog is `docs/registry/development-backlog.json`.

## Objective and scope

Migrate supported V1–V2.10 capabilities into working native V3 features, verify mutation/rollback, complete UI, test and package. No public deployment or destructive host testing is authorized. Stable is blocked until the full master gate is met. Unsupported hardware/permissions must be reported accurately.

## Workspace

- Active source: `v3 stable final` (.NET 8, WPF, native Windows providers, SQLite/DPAPI, NSIS).
- `V1` contains latest legacy V2.10 Python/WPF source despite its directory name.
- Git tags contain V1.0–V2.10. V3 beta is another prototype, not a proven complete implementation.
- Root Git had hundreds of deleted old paths and untracked version directories before this work. Do not restore or discard those user changes.

## Completed and verified previously

90 tests passed, including session restore cancellation/retry, Game Library import, runtime-action registry parity, per-process CPU calculations and grouped-navigation/sidebar persistence. The host has exercised 17 diagnostic centers; the native shell now exposes all 73 reference routes, with route-by-route limitation states and verified bindings to existing native panels. This is navigation parity, not implementation of all 73 feature sets. Recovery, report history, export redaction, selection, startup refresh, packaging and CI repairs are described in `docs/AUDIT_FIX_2026-11-16.md`. The local unsigned installer and portable archive have been rebuilt from the 73-route source; installer lifecycle testing is still pending.

## Current work in progress

- Added encrypted `DocumentStore` for domain data.
- Added native GameLibrary: validated executable registration, duplicate checks, profile persistence, remove/export, exact executable process matching.
- Added GameSessions: approved preview batch, durable session status, engine-backed apply/rollback, partial failure compensation, crash-recovery lookup, external drift protection.
- Added UI launch/watch/restore lifecycle. Auto-restore operates while app remains open; direct game executables are required, not short-lived launcher processes. Close warns about outstanding session.
- Added Benchmark Lab: validated manual measurements, transactional CSV import, 200-entry history, before/after comparison and export through reports. Input remains labelled user-reported, never measured automatically.
- Added GameLibraryPanel and BenchmarkPanel plus native WPF commands. Game Library JSON import now validates every local executable/profile before atomically merging, reassigns IDs, skips duplicate paths, and caps import size; export includes usable executable paths only after an explicit privacy warning.
- Updated the runtime action catalog from six to seven registered actions to include the real temporary-file quarantine provider; a runtime test now checks the full typed catalog against executable handlers.
- Processes diagnostics now samples per-process CPU over two observations, normalizes against logical processors, reports unavailable processes, and labels the value as an interval average rather than cumulative time or continuous telemetry.
- A canceled session restore now propagates cancellation while persisting `RecoveryRequired`, so remaining changes can be retried rather than presented as a completed restore.
- Reworked the WPF shell to the NEXORAID dark/light palette with grouped, searchable, collapsible navigation; a compact sidebar; breadcrumb and header actions; persisted theme, sidebar and last-page choices; and responsive dashboard telemetry cards. The readiness score is explicitly unmeasured, CPU chart waits for a second sample, and GPU sensors remain unavailable rather than displaying prototype values.
- Embedded the reference `navigation.json` with all 73 routes, stable `FeatureId` values, complete route-to-native-surface bindings and explicit Implemented/Limited/Unsupported disclosures. A route only exposes registered native actions for its bound surface; unsupported routes cannot scan, apply or launch mapped Windows tools. Existing feature IDs remain the only mutation IDs.
- Expanded `scripts/ui-smoke.ps1` to select all 73 reference routes through desktop UI Automation and verify each page heading actually changes. Latest run passed 73/73, and captured dark/light dashboard, compact sidebar, Game Boost Engine, Game Library and Settings states in `artifacts/ui-73-route-smoke-1182fead3a014658ad3112b1f98b5d37`.
- `RenderTests` rendered every reference route and detected no WPF binding errors. `ShellTests` checks 73 unique route names/IDs, complete route mappings, command availability, and that every registered executable action is reachable from a native route.
- `dotnet build HyperBoostX.sln -c Release --no-restore` succeeds with 0 warnings/errors. Latest `dotnet test HyperBoostX.sln -c Release --no-restore` passes 103 tests, 0 failures, including 73-route rendering and action binding coverage.
- `scripts/package.ps1` passed the 90-test gate and rebuilt self-contained win-x64 publish, NSIS installer and portable ZIP. UI Automation against the published `artifacts/publish/win-x64/HyperBoostX.exe` passed all 73 route selections and page-heading checks; evidence is in `artifacts/published-ui-73-smoke-76d51cf0f4f441108b3d14752c4fda38`. Both package SHA-256 values were independently checked against `dist/SHA256SUMS.txt`; portable contents include the desktop app and CLI. Installer signature status is `NotSigned`; it was not run.
- Current-host CLI smoke: `hbx scan Processes --data-dir <isolated temp>` returned 141 sampled process rows and an explicit approximately 500 ms interval methodology; the isolated data directory was removed.

## Latest continuation (2026-11-16)

- Added a real DNS-resolution action to the native DNS & Latency route. It validates host/IP input, uses the Windows system resolver, records measured elapsed time and returned addresses, explicitly reports resolver failures, and makes no network configuration changes. IP input is identified as not requiring a DNS query.
- Added localized control/input/status labels for all six language packs. Added regression coverage for localhost resolution, IP inputs, URL rejection, cancellation, and route-specific command availability.
- Ported the read-only Windows boot Event 100 measurement concept from the later V3 beta into Startup diagnostics. Boot, main-path, and post-boot times are reported only when the event provides valid non-negative durations; otherwise each value is explicitly unavailable. No boot changes are applied.
- Ported the safe part of V1 StartupService coverage by enumerating automatic Windows services and scheduled tasks through read-only WMI; the Windows Services and Scheduled Tasks pages now expose bounded read-only inventories through the same provider. V1's suggested startup impact scores and enable/disable methods were not ported because the scores were heuristics and those methods did not mutate Windows.
- Added a native observation filter that searches diagnostic name, value, source, quality and availability fields; selecting a row shows its details in the active language, and changing routes clears stale selection/filter state.
- Integrated a localized Windows system-tray menu using the executable's embedded icon, with Show and Exit actions; window close still honors active-operation and game-session recovery prompts.
- `dotnet test HyperBoostX.sln -c Release --no-restore` passed 98/98. The latest self-contained published UI smoke passed all 73 routes, resolved `localhost`, scanned and filtered Windows service/task inventories, selected rows, verified visible item details, and exited cleanly with the tray icon initialized/disposed.
- Compared the DNS route with the referenced NEXORAID browser prototype. Resolver comparison/selection and DNS mutation were not copied: they require provider disclosure/consent, elevated write authorization, backup, rollback and verified recovery that this build does not provide. DNS provider selection and changes remain explicitly unsupported.

## Next priority

- The P0 elevated worker and authenticated, allowlisted IPC are not implemented. Do not expose a generic command runner or add elevated mutations until request validation, identity/consent, durable backups, verification, rollback, and isolated Windows tests are designed and exercised.
- No disposable Windows VM is available in this session; privileged service/task/DNS mutation, crash/reboot recovery, installer lifecycle, hardware compatibility, and soak tests remain NOT RUN.
- Next unblocked task: open the 109 source-tagged web-confirmed URLs not yet individually reviewed and continue API, license, Windows support, dependency, provider-limit, and acceptance checks across all 158 sources. The P0 privileged-worker implementation is blocked until a disposable Windows environment is available. See `docs/registry/development-backlog.json`.

## Outstanding

Historical 606-action mapping to verified handler/test equivalence; implementation of most of the 73 route feature sets; full Indonesian/English localization; supported external monitor; process controls and full sensor coverage (GPU/VRAM/temperature/vendor providers are not available); cleanup beyond the bounded old-.tmp quarantine; supported privileged workflows; rule scheduling, plugin isolation, signed updater and compatibility packaging; installed-runtime/VM/hardware testing; remaining release evidence. CPU/RAM/network sampling and per-process interval CPU estimates exist but do not satisfy the broader master requirements.

## Test constraints and next verification

Use isolated local fixtures for mutations. Real user power/startup/cleanup settings must not be changed by tests. Computer Use runtime is unavailable in this session; WPF offscreen rendering and component tests are available. Record interactive UI, reboot, hardware matrix, installer lifecycle, live credentials/provider tests as NOT RUN until actually performed.

Run `dotnet test HyperBoostX.sln -c Release` after feature tests and use the isolated UI smoke for WPF navigation/rendering. Continue implementation; update this checkpoint before context handoff. Do not label these additions Stable from compilation alone.
