# Architecture and decisions

`HyperBoostX.App` is the WPF presentation/MVVM layer. `FeatureContractRegistry` now provides a conservative contract inventory for all 73 routes and their navigation subfeatures; it records required provider/command/evidence fields without treating route rendering as feature completion. `HyperBoostX.Core` owns typed state, feature contract records, the mandatory action lifecycle, safety, journaling, redaction and file boundaries. `HyperBoostX.Windows` owns native power APIs, Registry adapters, WMI/COM/Event Log and known Windows-tool handoffs. `HyperBoostX.Cli` reuses the runtime and recovery engine without WPF. Tests include failure injection plus an isolated Windows Registry round trip.

The app's architecture remains separate from V1 and V3 beta; reviewed behaviors are ported individually against the typed native providers. No Flask process, listening HTTP server, beta service, secret directory, or unsigned third-party optimizer binary was copied.

Decisions:

- Full .NET avoids the old Python/HTTP lifecycle. The source targets .NET 10 WPF with SDK 10.0.405; this does not by itself qualify a new installer or Stable release.
- WPF enables a native offline Windows application. Software rendering is selected because the observed hardware-rendering path produced a white window during QA.
- SQLite provides transactional metadata. OS writes cannot share a SQLite transaction, so a durable encrypted intent record is written separately before mutation.
- DPAPI CurrentUser restricts recovery material to the current Windows user; the record additionally binds machine/user identity by hash.
- Fixed action instances expose no user-supplied Registry paths, arbitrary commands or plugin execution. Safety applies in all UI modes and CLI recovery.
- System diagnostics deliberately accept partial provider availability.

The repository now contains a separate typed worker and authenticated named-pipe protocol (`HyperBoostX.Worker`, `PrivilegedBootstrap`, `PrivilegedPipeEndpoint`, and `PrivilegedWorkerClient`). The worker accepts only bounded, versioned lifecycle requests and delegates registered `ActionId` operations to the journaled engine; it does not expose arbitrary commands or scripts. Cross-elevation mutation, UAC denial/recovery, and disposable-VM qualification remain release blockers, so the application must continue to report those capabilities as limited until that evidence exists.

## External Tools & Integrations Architecture

See [EXTERNAL_TOOLS_ARCHITECTURE.md](EXTERNAL_TOOLS_ARCHITECTURE.md) for the complete 21-tool compatibility matrix (`ExternalToolRegistry`, `ExternalToolPolicy`, `ExternalToolConfigStore`, `ExternalToolAdapterRegistry`, `EvidenceImportService`/`ExternalEvidenceImporter`, `EvidenceComparisonService`, `ExternalToolDetection`, `ExternalToolLauncher`, Settings/Trust Center panel, and contextual route integrations across FPS, Hardware, Startup, Process, Repair, Storage, and Memory).
