# HyperBoostX V3 — Workflow Action & Rollback Coverage Ledger

Generated directly from [`docs/registry/route-action-coverage.json`](registry/route-action-coverage.json) and [`docs/registry/action-rollback-coverage.json`](registry/action-rollback-coverage.json).

## Executive Coverage Summary
- **Total Routes:** 73
- **Action-Only Primary Sidebar Routes:** 8 (`0` without action, `0` without rollback)
- **Routes With Executable Actions:** 45 (`ActionEngine`: 39, `LocalStateUndo`: 6)
- **Routes With Verified Rollback:** 45 (**`0` zero-rollback mismatch routes**)
- **Diagnostic / Handoff / Qualification Submodule Routes:** 28
- **Total Typed ActionIds (`runtime.json`):** 82

## Workspace Action Coverage (8 Primary Workspaces)

| Workspace | Total Routes | Actionable Routes | Rollback-Supported Routes |
|---|---:|---:|---:|
| Dashboard | 5 | 3 | 3 |
| Optimize | 13 | 10 | 10 |
| Gaming & Frame Time | 7 | 5 | 5 |
| Hardware | 8 | 3 | 3 |
| Network | 3 | 3 | 3 |
| Storage & Cleanup | 4 | 3 | 3 |
| Privacy, Startup & System | 14 | 10 | 10 |
| Creator, Recovery & Settings | 19 | 8 | 8 |

## Actionable Routes Rollback Contract

| # | Route | Actions | Primary Command | Primary ActionId | Rollback Class | Rollback Mechanism |
|---|---|---:|---|---|---|---|
| 1 | Dashboard | 1 | `CreateDashboardSnapshotCommand` | `application.snapshot.create` | `ActionEngine` | ActionEngine DPAPI backup + read-back verification + rollback (application.snapshot.create) |
| 2 | One Click Boost | 5 | `PreviewAndApplyProfileCommand` | `windows.visual.transparency.disable` | `ActionEngine` | ActionEngine DPAPI backup + read-back verification + rollback (windows.visual.transparency.disable) |
| 3 | Activity & Notifications | 1 | `AddNotificationRuleCommand` | `notifications.rule.apply` | `ActionEngine` | ActionEngine DPAPI backup + read-back verification + rollback (notifications.rule.apply) |
| 4 | Performance Profiles | 10 | `PreviewAndApplyProfileCommand` | `windows.visual.transparency.enable` | `ActionEngine` | ActionEngine DPAPI backup + read-back verification + rollback (windows.visual.transparency.enable) |
| 5 | Safe Tweak Library | 9 | `ApplyCommand` | `process.priority.set` | `ActionEngine` | ActionEngine DPAPI backup + read-back verification + rollback (process.priority.set) |
| 6 | Advanced Tweaks | 2 | `ApplySelectedAdvancedTweakCommand` | `windows.explorer.file_extensions.show` | `ActionEngine` | ActionEngine DPAPI backup + read-back verification + rollback (windows.explorer.file_extensions.show) |
| 7 | CPU Optimization | 2 | `RefreshSafeProcessesCommand` | `process.priority.set` | `ActionEngine` | ActionEngine DPAPI backup + read-back verification + rollback (process.priority.set) |
| 8 | CPU Turbo Diagnostics | 1 | `ApplyCpuBoostModeCommand` | `cpu.processor.boost_mode.set` | `ActionEngine` | ActionEngine DPAPI backup + read-back verification + rollback (cpu.processor.boost_mode.set) |
| 9 | Smart Memory Guard | 4 | `ApplyMemoryGuardPolicyCommand` | `memory.guard.policy.apply` | `ActionEngine` | ActionEngine DPAPI backup + read-back verification + rollback (memory.guard.policy.apply) |
| 10 | Power Optimization | 1 | `ApplyCommand` | `windows.power.set_plan` | `ActionEngine` | ActionEngine DPAPI backup + read-back verification + rollback (windows.power.set_plan) |
| 11 | Hardware Tuner | 3 | `ApplyCpuMinMaxStateCommand` | `cpu.processor.min_state.set` | `ActionEngine` | ActionEngine DPAPI backup + read-back verification + rollback (cpu.processor.min_state.set) |
| 12 | Game Boost Engine | 1 | `StartGameCommand` | `windows.gamemode.enable` | `ActionEngine` | ActionEngine DPAPI backup + read-back verification + rollback (windows.gamemode.enable) |
| 13 | Game Library | 1 | `AddGameCommand` | `local.game-library` | `LocalStateUndo` | GameLibrary.RemoveLastAdded + DPAPI DocumentStore (UndoLastGameLibraryChangeCommand) |
| 14 | Per-Game Profiles | 4 | `StartGameCommand` | `windows.power.set_plan` | `ActionEngine` | ActionEngine DPAPI backup + read-back verification + rollback (windows.power.set_plan) |
| 15 | Auto Gaming Mode | 1 | `RestoreGameCommand` | `gaming.capture.disable` | `ActionEngine` | ActionEngine DPAPI backup + read-back verification + rollback (gaming.capture.disable) |
| 16 | FPS & Frame Time | 1 | `CaptureNativeFrameLabCommand` | `local.fps-frame-time` | `LocalStateUndo` | FrameLabSessionStore.RemoveLastSession + DPAPI DocumentStore (RemoveLastFrameLabSessionCommand) |
| 17 | GPU Center | 1 | `ApplyCommand` | `graphics.gpu_preference.set` | `ActionEngine` | ActionEngine DPAPI backup + read-back verification + rollback (graphics.gpu_preference.set) |
| 18 | Hardware Vendor Center | 1 | `BackupDriverInventoryCommand` | `hardware.driver_inventory.backup` | `ActionEngine` | ActionEngine DPAPI backup + read-back verification + rollback (hardware.driver_inventory.backup) |
| 19 | Laptop & Battery | 1 | `ApplyCommand` | `windows.power.set_plan` | `ActionEngine` | ActionEngine DPAPI backup + read-back verification + rollback (windows.power.set_plan) |
| 20 | Windows Optimization | 4 | `ApplyCommand` | `windows.visual.transparency.disable` | `ActionEngine` | ActionEngine DPAPI backup + read-back verification + rollback (windows.visual.transparency.disable) |
| 21 | Startup Manager | 3 | `ApplyCommand` | `startup.folder.disable` | `ActionEngine` | ActionEngine DPAPI backup + read-back verification + rollback (startup.folder.disable) |
| 22 | Process & Task Manager | 1 | `RefreshSafeProcessesCommand` | `process.priority.set` | `ActionEngine` | ActionEngine DPAPI backup + read-back verification + rollback (process.priority.set) |
| 23 | Windows Services | 4 | `PreviewSetServiceStartupModeCommand` | `windows.service.set_startup` | `ActionEngine` | ActionEngine DPAPI backup + read-back verification + rollback (windows.service.set_startup) |
| 24 | Scheduled Tasks | 2 | `BackupSelectedTaskXmlCommand` | `windows.task.backup_xml` | `ActionEngine` | ActionEngine DPAPI backup + read-back verification + rollback (windows.task.backup_xml) |
| 25 | Debloat Center | 2 | `BackupAppMetadataCommand` | `debloat.appx.backup_manifest` | `ActionEngine` | ActionEngine DPAPI backup + read-back verification + rollback (debloat.appx.backup_manifest) |
| 26 | Windows Update | 2 | `PreviewActiveHoursCommand` | `windows.update.active_hours.set` | `ActionEngine` | ActionEngine DPAPI backup + read-back verification + rollback (windows.update.active_hours.set) |
| 27 | Repair & Troubleshooting | 1 | `RunBrokerFlushDnsCommand` | `network.dns.flush_cache` | `ActionEngine` | ActionEngine DPAPI backup + read-back verification + rollback (network.dns.flush_cache) |
| 28 | Storage Center | 1 | `ScanCommand` | `windows.storage.storage_sense_temp.enable` | `ActionEngine` | ActionEngine DPAPI backup + read-back verification + rollback (windows.storage.storage_sense_temp.enable) |
| 29 | Cleanup Center | 1 | `ScanCleanupCommand` | `storage.temp.quarantine` | `ActionEngine` | ActionEngine DPAPI backup + read-back verification + rollback (storage.temp.quarantine) |
| 30 | Duplicate & Large Files | 2 | `RunFileAnalysisCommand` | `storage.duplicate.quarantine` | `ActionEngine` | ActionEngine DPAPI backup + read-back verification + rollback (storage.duplicate.quarantine) |
| 31 | Network Center | 1 | `ScanCommand` | `network.dns.flush_cache` | `ActionEngine` | ActionEngine DPAPI backup + read-back verification + rollback (network.dns.flush_cache) |
| 32 | DNS & Latency | 1 | `ApplyCommand` | `network.dns.set_profile` | `ActionEngine` | ActionEngine DPAPI backup + read-back verification + rollback (network.dns.set_profile) |
| 33 | Network Profiles | 2 | `ScanCommand` | `network.dns.set_profile` | `ActionEngine` | ActionEngine DPAPI backup + read-back verification + rollback (network.dns.set_profile) |
| 34 | Audio & DJ Performance | 1 | `RefreshAudioEndpointsCommand` | `audio.communications_ducking.disable` | `ActionEngine` | ActionEngine DPAPI backup + read-back verification + rollback (audio.communications_ducking.disable) |
| 35 | Privacy Center | 2 | `ApplyCommand` | `windows.privacy.advertising_id.disable` | `ActionEngine` | ActionEngine DPAPI backup + read-back verification + rollback (windows.privacy.advertising_id.disable) |
| 36 | Trust Center | 1 | `RunTrustIntegrityRepairCommand` | `trust.integrity.audit_repair` | `ActionEngine` | ActionEngine DPAPI backup + read-back verification + rollback (trust.integrity.audit_repair) |
| 37 | Scheduled Automation | 5 | `AddAutomationRuleCommand` | `local.scheduled-automation` | `LocalStateUndo` | AutomationRules.RemoveLastRule + EmergencyStop + DPAPI DocumentStore (UndoLastAutomationChangeCommand) |
| 38 | Task & Rule System | 4 | `AddAutomationRuleCommand` | `local.task-rule-system` | `LocalStateUndo` | AutomationRules.RemoveLastRule + RemoveAutomationRule (UndoLastAutomationChangeCommand) |
| 39 | Backup Snapshot Center | 3 | `RestoreSnapshotCommand` | `backup.snapshot.restore` | `ActionEngine` | ActionEngine DPAPI backup + read-back verification + rollback (backup.snapshot.restore) |
| 40 | Restore & Rollback | 2 | `VerifyCommand` | `windows.visual.transparency.disable` | `ActionEngine` | ActionEngine DPAPI backup + read-back verification + rollback (windows.visual.transparency.disable) |
| 41 | Emergency Recovery | 3 | `RunEmergencyReconcileCommand` | `application.journal.cleanup_orphans` | `ActionEngine` | ActionEngine DPAPI backup + read-back verification + rollback (application.journal.cleanup_orphans) |
| 42 | Benchmark Center | 1 | `AddBenchmarkCommand` | `local.benchmark-center` | `LocalStateUndo` | Benchmarks.RemoveLastEntry + DPAPI DocumentStore (RemoveLastBenchmarkCommand) |
| 43 | Research Mode | 4 | `AddResearchTrialCommand` | `local.research-mode` | `LocalStateUndo` | ResearchExperiments.RemoveLastTrial + DPAPI DocumentStore (RemoveLastResearchTrialCommand) |
| 44 | Application Health | 2 | `RepairAppConfigCommand` | `application.config.repair` | `ActionEngine` | ActionEngine DPAPI backup + read-back verification + rollback (application.config.repair) |
| 45 | Settings | 5 | `ApplyPrimaryActionCommand` | `settings.preferences.apply` | `ActionEngine` | ActionEngine DPAPI backup + read-back verification + rollback (settings.preferences.apply) |
