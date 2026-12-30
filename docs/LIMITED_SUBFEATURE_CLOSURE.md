# HyperBoostX V3 — Limited Subfeature Closure Ledger (62/62 Subfeatures)

Generated directly from [`docs/registry/limited-subfeature-closure.json`](registry/limited-subfeature-closure.json) (`FeatureContractRegistry`). Diagnostic submodules are **never** labeled Complete Features.

## Summary
- **Total Limited Subfeatures:** 62
- **With External BlockerId:** 16
- **Diagnostic Submodules Labeled Complete:** 0
- **Category Breakdown:** `Diagnostic Submodule`=31, `External Qualification`=16, `NotImplemented_ByDesign_BYOKOnly`=1, `Official Handoff`=5, `Reversible Workflow`=9

| # | Route | Subfeature | Category | ActionId | BlockerId | Command | Limitation |
|---|---|---|---|---|---|---|---|
| 1 | Activity & Notifications | Action history | `Diagnostic Submodule` | `—` | `—` | `RefreshActivityCommand / ExportActivityHistoryCommand` | Full per-subfeature UI automation and universal Windows action correlation remain pending. |
| 2 | Activity & Notifications | Alerts | `Reversible Workflow` | `notifications.rule.apply` | `—` | `AddNotificationRuleCommand / SnoozeSelectedNotificationCommand / MarkNotificationReadCommand / MarkNotificationUnreadCommand / MarkAllNotificationsReadCommand / ClearNotificationFiltersCommand` | Route remains Limited pending broader notice sources and full UI qualification. |
| 3 | Activity & Notifications | Pending restart | `Diagnostic Submodule` | `—` | `—` | `RefreshActivityCommand` | Other OS/third-party reboot reasons outside CBS/WU keys may exist. |
| 4 | Activity & Notifications | System notices | `Diagnostic Submodule` | `—` | `—` | `RefreshActivityCommand` | Bounded metadata-only Event Log query; does not replace full Windows Notification Center. |
| 5 | AI Provider Center | Managed gateway | `NotImplemented_ByDesign_BYOKOnly` | `—` | `—` | `DiscoverModelsCommand / TestAiCommand` | No vendor-hosted managed cloud gateway is provisioned; BYOK HTTPS endpoint or offline rules are used. |
| 6 | Safe Tweak Library | Memory tweaks | `Diagnostic Submodule` | `—` | `—` | `ScanHighMemoryProcessesCommand / MemoryGuardThreshold` | Forced standby RAM purge and silent process termination are intentionally prohibited by Safety Contract. |
| 7 | Safe Tweak Library | Repair | `External Qualification` | `—` | `BLK-VM-003` | `RunDismCheckHealthCommand / RunSfcVerifyOnlyCommand / OpenToolCommand` | Automated elevated repair mutations require disposable Windows VM qualification. |
| 8 | Advanced Tweaks | Current values | `Diagnostic Submodule` | `—` | `—` | `ScanCommand` | Elevated kernel, BIOS, driver, and unsafe registry tweaks remain intentionally excluded. |
| 9 | Advanced Tweaks | Compatibility | `Diagnostic Submodule` | `—` | `—` | `ScanCommand` | Platform-dependent elevated tweaks require isolated VM qualification. |
| 10 | Advanced Tweaks | Conflicts | `Reversible Workflow` | `windows.visual.selection_shadow.disable` | `—` | `ScanCommand / ApplyCommand` | Limited to registered reversible user-scope actions. |
| 11 | Advanced Tweaks | Backups | `Reversible Workflow` | `application.snapshot.create` | `—` | `CreateDashboardSnapshotCommand / CreateSnapshotCommand / BackupCommand` | Elevated system-wide backup/restore requires isolated VM verification. |
| 12 | CPU Turbo Diagnostics | Clock telemetry | `Diagnostic Submodule` | `—` | `—` | `ScanCommand / ExportCpuTimelineCsvCommand` | WMI nominal clock samples do not prove per-core turbo residency or MSR multiplier state. |
| 13 | CPU Turbo Diagnostics | Power policy | `Reversible Workflow` | `cpu.processor.boost_mode.set` | `—` | `ApplyCpuBoostModeCommand / ApplyCpuMinMaxStateCommand / RestoreCpuPolicyScriptCommand / ScanCommand` | Safe PowrProf policy only; no unsafe MSR or BIOS power-limit override. |
| 14 | CPU Turbo Diagnostics | Thermal limits | `External Qualification` | `—` | `BLK-HW-004` | `ScanCommand` | Validated CPU die temperature sensors require a licensed/signed kernel sensor provider. |
| 15 | CPU Turbo Diagnostics | Turbo indicators | `Diagnostic Submodule` | `—` | `—` | `ScanCommand / ExportCpuTimelineCsvCommand` | No voltage, multiplier, or overclocking controls are claimed or offered. |
| 16 | Hardware Tuner | CPU policy | `Reversible Workflow` | `cpu.processor.min_state.set` | `—` | `ApplyCpuMinMaxStateCommand / ApplyCpuBoostModeCommand / ScanCommand` | No BIOS, voltage, multiplier, or automated overclocking controls are exposed. |
| 17 | Hardware Tuner | GPU preference | `Reversible Workflow` | `graphics.gpu_preference.set` | `—` | `ApplyPrimaryActionCommand / ScanCommand / OpenToolCommand` | Per-app HKCU preference only; generic hardware OC/voltage APIs are intentionally excluded. |
| 18 | Hardware Tuner | Device power | `Diagnostic Submodule` | `—` | `—` | `ScanCommand` | Device power state mutation is blocked by Safety Guard without a validated device-specific API. |
| 19 | Hardware Tuner | Thermal awareness | `External Qualification` | `—` | `BLK-HW-004` | `ScanCommand` | CPU die temperature and fan/pump control require validated vendor/hardware providers. |
| 20 | FPS & Frame Time | Average FPS | `External Qualification` | `—` | `BLK-ETW-002` | `SampleDwmFrameTimingCommand / InspectFrameCaptureCommand / StartFrameCaptureCommand / StopFrameCaptureCommand` | Live per-game qualification with PresentMon.exe and an active game process remains pending. |
| 21 | FPS & Frame Time | Frame time | `External Qualification` | `—` | `BLK-ETW-002` | `SampleDwmFrameTimingCommand / StartFrameCaptureCommand / StopFrameCaptureCommand` | Live per-game ETW/PresentMon capture requires host qualification with PresentMon.exe. |
| 22 | FPS & Frame Time | 1% low | `External Qualification` | `—` | `BLK-ETW-002` | `StartFrameCaptureCommand / StopFrameCaptureCommand` | Requires live PresentMon capture qualification or imported CSV evidence. |
| 23 | FPS & Frame Time | 0.1% low | `External Qualification` | `—` | `BLK-ETW-002` | `StartFrameCaptureCommand / StopFrameCaptureCommand` | Requires live PresentMon capture qualification or imported CSV evidence. |
| 24 | FPS & Frame Time | Session history | `Diagnostic Submodule` | `—` | `—` | `RefreshCaptureProcessesCommand / StopFrameCaptureCommand` | Live capture sessions remain pending external PresentMon.exe host testing. |
| 25 | Hardware Vendor Center | NVIDIA | `Diagnostic Submodule` | `—` | `—` | `ScanCommand` | Vendor SDK hardware/fan/RGB control is intentionally excluded pending licensing and safety qualification. |
| 26 | Hardware Vendor Center | AMD | `Diagnostic Submodule` | `—` | `—` | `ScanCommand` | No proprietary AMD SDK control bundled. |
| 27 | Hardware Vendor Center | Intel | `Diagnostic Submodule` | `—` | `—` | `ScanCommand` | No proprietary Intel tuning SDK bundled. |
| 28 | Hardware Vendor Center | MSI | `Diagnostic Submodule` | `—` | `—` | `ScanCommand` | Read-only vendor inventory; cooling/fan/pump services protected. |
| 29 | Hardware Vendor Center | ASUS | `Diagnostic Submodule` | `—` | `—` | `ScanCommand` | Read-only vendor inventory; no Aura SDK mutation. |
| 30 | Hardware Vendor Center | Other vendors | `Diagnostic Submodule` | `—` | `—` | `ScanCommand` | Read-only detection; multi-suite conflict finding without stopping vendor services. |
| 31 | Windows Services | Service inventory | `Diagnostic Submodule` | `—` | `—` | `LoadServicesDetailedCommand / ServiceSearch / ServiceStateFilter` | Elevated service lifecycle mutations require disposable Windows VM UAC qualification. |
| 32 | Windows Services | Startup types | `Diagnostic Submodule` | `—` | `—` | `LoadServicesDetailedCommand` | Dependency-aware start-type mutation is not enabled without VM qualification. |
| 33 | Windows Services | Dependencies | `Diagnostic Submodule` | `—` | `—` | `LoadServicesDetailedCommand` | Read-only dependency inspection. |
| 34 | Windows Services | Protection | `External Qualification` | `windows.service.stop` | `BLK-VM-003` | `PreviewStartServiceCommand / PreviewStopServiceCommand` | Live elevated UAC start/stop and denial tests require a disposable Windows VM. |
| 35 | Windows Services | Restore | `External Qualification` | `windows.service.start` | `BLK-VM-003` | `RollbackCommand / PreviewStartServiceCommand` | Elevated rollback requires disposable Windows VM verification. |
| 36 | Scheduled Tasks | Task inventory | `Diagnostic Submodule` | `—` | `—` | `LoadScheduledTasksDetailedCommand / TaskSearch / TaskStateFilter` | Elevated task enable/disable qualification requires disposable Windows VM. |
| 37 | Scheduled Tasks | Triggers | `Diagnostic Submodule` | `—` | `—` | `LoadScheduledTasksDetailedCommand` | WMI fallback reports Unavailable when COM Schedule.Service is restricted. |
| 38 | Scheduled Tasks | Last result | `Diagnostic Submodule` | `—` | `—` | `LoadScheduledTasksDetailedCommand` | Read-only inspection. |
| 39 | Scheduled Tasks | Backup | `External Qualification` | `windows.task.disable` | `BLK-VM-003` | `PreviewDisableTaskCommand / PreviewEnableTaskCommand` | Elevated UAC apply/denial testing requires a disposable Windows VM. |
| 40 | Scheduled Tasks | Restore | `External Qualification` | `windows.task.restore_xml` | `BLK-VM-003` | `RestoreSelectedTaskXmlCommand / RollbackCommand / PreviewEnableTaskCommand` | Elevated XML restore/rollback verification requires a disposable Windows VM. |
| 41 | Debloat Center | Win32 apps | `Diagnostic Submodule` | `—` | `—` | `LoadClassifiedAppsCommand` | Silent raw uninstall-string execution is intentionally blocked; use Windows Settings handoff. |
| 42 | Debloat Center | Store packages | `Diagnostic Submodule` | `—` | `—` | `LoadClassifiedAppsCommand` | Read-only inventory; no bulk Appx removal. |
| 43 | Debloat Center | Dependencies | `Diagnostic Submodule` | `—` | `—` | `PreviewSelectedAppUninstallCommand` | Full package-manager dependency graph is limited to registry/Appx metadata heuristics. |
| 44 | Debloat Center | Exclusions | `Reversible Workflow` | `debloat.exclusion.toggle` | `—` | `AddDebloatExclusionCommand / RemoveDebloatExclusionCommand / ExcludeSelectedAppCommand / ScanDebloatLeftoversCommand` | Preserves user exclusions cleanly. |
| 45 | Debloat Center | Uninstall preview | `Official Handoff` | `—` | `—` | `PreviewSelectedAppUninstallCommand / OpenWindowsAppsSettingsCommand` | Automated bulk uninstall is intentionally prohibited by safety policy. |
| 46 | Windows Update | Installed updates | `Diagnostic Submodule` | `—` | `—` | `ScanCommand / LoadUpdateHistoryCommand` | Store apps, Defender definitions, and driver update channels are disclosed explicitly; elevated update repair is unavailable. |
| 47 | Windows Update | Pending updates | `Diagnostic Submodule` | `—` | `—` | `ScanPendingUpdatesCommand` | Read-only search; never downloads or installs updates automatically. |
| 48 | Windows Update | Restart status | `Diagnostic Submodule` | `—` | `—` | `ScanCommand / ScanPendingUpdatesCommand` | Read-only registry indicator inspection. |
| 49 | Windows Update | Troubleshooting | `Official Handoff` | `—` | `—` | `OpenToolCommand / AnalyzeErrorCodeCommand` | Elevated Windows Update component reset requires disposable VM qualification. |
| 50 | Repair & Troubleshooting | SFC | `External Qualification` | `—` | `BLK-VM-003` | `RunSfcVerifyOnlyCommand` | Elevated SFC execution and CBS correlation require disposable Windows VM qualification. |
| 51 | Repair & Troubleshooting | DISM | `External Qualification` | `—` | `BLK-VM-003` | `RunDismCheckHealthCommand / RunDismScanHealthCommand / RunDismRestoreHealthCommand` | Elevated DISM repair execution requires disposable Windows VM qualification. |
| 52 | Repair & Troubleshooting | Disk diagnostics | `Official Handoff` | `—` | `—` | `OpenToolCommand / ScanSystemEventsCommand` | Offline chkdsk/repair mutations are intentionally deferred to official Windows tools. |
| 53 | Repair & Troubleshooting | Update diagnostics | `Reversible Workflow` | `network.dns.flush_cache` | `—` | `FlushDnsCacheCommand / AnalyzeErrorCodeCommand / RunNetworkResetPreviewCommand` | Read-only diagnostics and safe DNS cache flush available; elevated component store repair requires VM verification. |
| 54 | Repair & Troubleshooting | Event logs | `Diagnostic Submodule` | `—` | `—` | `ScanSystemEventsCommand` | Read-only event inspection. |
| 55 | Trust Center | Permissions | `Reversible Workflow` | `trust.integrity.audit_repair` | `—` | `RunTrustIntegrityRepairCommand / RunTrustAuditCommand / RunScriptVerifyHashesCommand` | Online revocation feeds and sandboxed plugin runtime isolation remain unavailable. |
| 56 | Trust Center | Signed components | `External Qualification` | `—` | `BLK-SIGN-001` | `RunTrustAuditCommand / InspectCurrentPackageCommand` | Current development builds are NotSigned pending production Authenticode certificate; online CRL/OCSP revocation is offline-only. |
| 57 | Trust Center | Integrations | `Diagnostic Submodule` | `—` | `—` | `DetectExternalToolsCommand / RunTrustAuditCommand` | External tool detection is local allowlisted read-only; no silent download or DLL injection. |
| 58 | Trust Center | Data sharing | `Diagnostic Submodule` | `—` | `—` | `RunTrustAuditCommand / ExportSettingsCommand` | No telemetry upload or cloud sync is enabled. |
| 59 | Test Center | AI | `Official Handoff` | `—` | `—` | `RunSafeTestsCommand / TestAiCommand` | No silent outbound AI network probe is made without explicit user consent. |
| 60 | Test Center | Webhook | `Official Handoff` | `—` | `—` | `RunSafeTestsCommand / TestWebhookCommand` | No silent outbound Discord webhook call is made without explicit user consent. |
| 61 | Application Health | Worker status | `External Qualification` | `—` | `BLK-VM-003` | `RunSafeTestsCommand` | Cross-elevation UAC worker IPC requires disposable Windows VM qualification. |
| 62 | Application Health | File integrity | `External Qualification` | `—` | `BLK-SIGN-001` | `RunSafeTestsCommand / InspectCurrentPackageCommand` | Production Authenticode signing certificate and signed manifest are required. |
