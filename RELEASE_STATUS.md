# Release status — 3.0.0

**Development build, unsigned. Not the complete Stable release described by the supplied master prompt and addendum.**

The installable application implements a bounded, usable diagnostics and reversible-configuration scope. Packaging an EXE does not establish 100% legacy parity.

Audit update, 2026-11-16: recovery resilience, report history, WPF selection/rendering, target refresh, export redaction and packaging fixes are documented in `docs/AUDIT_FIX_2026-11-16.md`. The current suite has 96 passing tests; 17 diagnostic centers were exercised locally. A current-host Processes CLI smoke returned 141 sampled rows with interval methodology. The native shell embeds all 73 reference navigation routes with stable feature IDs and explicit implementation states. All 73 routes passed WPF render/binding checks and were selected through Windows UI Automation with their page headings verified on the freshly built self-contained executable; the latest UI smoke also invoked DNS resolution for localhost and verified a resolved result. Startup diagnostics now read the latest Windows Diagnostics-Performance Event 100 boot durations when available and show unavailable states otherwise. Six language packs (Indonesian, English, Spanish, Brazilian Portuguese, Japanese and Simplified Chinese) support persisted selection across shell/dashboard/settings and selected integration/telemetry surfaces; route-specific and remaining feature strings are not fully localized. Webhook setup now requires a valid HTTPS URL and explicit consent, reports failures without exposing the secret, and persists the send limit encrypted. CPU and network telemetry expose availability states, and pausing resets the sampling baseline. Network diagnostics now measure system-resolver timing for a user-entered hostname; DNS-provider comparison/selection and network profile changes remain unsupported. GPU utilization, VRAM and temperature remain unavailable without validated providers. These checks verify navigation, rendering and selected language bindings only, not implementation of every route's requested feature set, and do not clear the outstanding Stable blockers below.

## Implemented behavior

The feature and action registries are generated under `docs/registry`. Seven registered action IDs cover transparency enable/disable, game capture preference enable/disable, current-user Run entry disable, existing power-plan selection, and bounded old-temporary-file quarantine. The executable action registry is tested against the documented registry. Each mutation uses the shared preview, guard, durable backup, write, read-back and recovery engine. Registry availability is probed; absent settings are not invented. Verification proves the stored configuration, not a performance benefit or another application's behavior.

Diagnostics are snapshots. The dashboard separately samples local CPU, physical memory, and aggregate network traffic every two seconds while visible (or while the user-enabled Memory Guard is active); Processes reports interval-average per-process CPU over a short two-observation sample. Startup diagnostics include the latest Windows Diagnostics-Performance boot durations when the event is available. Network diagnostics support a six-probe ICMP sample and an explicit system-resolver lookup with elapsed time; resolver choice is not changed. GPU utilization, VRAM, temperatures, and vendor sensor telemetry remain unavailable. WMI properties retain provider limitations; unsupported sensors and permission failures are shown explicitly. Network packet-loss measurements are based on six ICMP probes and do not guarantee connection quality.

## Outstanding requirements — release blockers

- Full behavior reconciliation and implementation for 606 legacy action-map entries, historical XAML actions, and requirements 1–221. Raw inventories are included; full functional parity is **not** claimed.
- Most reference routes remain LIMITED or UNAVAILABLE; there is no 100% functional parity. Full localization across all routes, feature pages, messages and accessibility labels remains outstanding despite the initial six-language shell/dashboard/settings support. System tray and external monitor are also outstanding.
- Authenticated elevated broker and elevated mutation workflows (DNS, service changes, drivers, DISM/SFC repair, Windows Features).
- Automatic game/profile detection, overlay control, verified FPS/frametime provider, and workload automation. Game Library registration, profile import/export, and reversible session changes are implemented; auto-restore after the direct game executable exits requires HyperBoostX to remain open. After app restart, the outstanding session is presented for manual restore.
- Native mic meter/mixer, camera controls/tracking, complete creator/streaming profiles, RGB/vendor SDK integrations and hardware telemetry.
- Cleanup beyond bounded old `.tmp` quarantine, duplicate finder, and full startup-source mutations beyond selected HKCU Run entries.
- Signed updater, updater rollback, plugin isolation/revocation, cloud sync and optional AI provider integration.
- Hardware matrix, real reboot/crash power-loss tests, 24–72 hour soak, installed upgrade across previous release schemas, all DPI combinations, complete accessibility qualification.
- Production signing certificate, publisher signature and public distribution approval. No certificate or signature has been fabricated.

## Packaging policy

Per-user x64 installer, self-contained runtime, Start Menu/Desktop shortcuts, explicit file-list uninstall. Data is retained. The portable archive uses the same application and recovery CLI. No Windows optimization runs during install or first launch.

The old V1 and V3 beta directories are not overwritten. The new SQLite schema is separate; legacy restore metadata is not imported as trusted Windows state.

The local win-x64 publish, NSIS installer and portable archive were rebuilt after the latest code changes. Both dist SHA-256 hashes were independently verified against `dist/SHA256SUMS.txt`, and the portable archive was checked for the desktop executable, CLI and release status. The installer remains `NotSigned` and was not executed; fresh-install, upgrade, repair, uninstall and publisher-signature evidence remain absent. Latest published-executable UI smoke passed 73/73 routes. Missing evidence is a failed Stable gate, not an implied pass.
