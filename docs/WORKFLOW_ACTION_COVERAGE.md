# HyperBoostX V3 — Workflow Action & Rollback Coverage Ledger

Generated directly from [`docs/registry/route-action-coverage.json`](registry/route-action-coverage.json) and [`docs/registry/action-rollback-coverage.json`](registry/action-rollback-coverage.json).

## Executive Coverage Summary
- **Total Routes:** 73
- **Action-Only Primary Sidebar Routes:** 8 (`0` without action, `0` without rollback)
- **Routes With Executable Actions:** 42 (`ActionEngine`: 37, `LocalStateUndo`: 5)
- **Routes With Verified Rollback:** 42 (**`0` zero-rollback mismatch routes**)
- **Diagnostic / Handoff / Qualification Submodule Routes:** 31
- **Total Typed ActionIds (`runtime.json`):** 70

## Workspace Action Coverage (8 Primary Workspaces)

| Workspace | Total Routes | Actionable Routes | Rollback-Supported Routes |
|---|---:|---:|---:|
| Dashboard | 5 | 3 | 3 |
| Optimize | 13 | 10 | 10 |
| Gaming & Frame Time | 7 | 4 | 4 |
| Hardware | 8 | 2 | 2 |
| Network | 3 | 3 | 3 |
| Storage & Cleanup | 4 | 3 | 3 |
| Privacy, Startup & System | 14 | 9 | 9 |
| Creator, Recovery & Settings | 19 | 8 | 8 |

## Actionable Routes Rollback Contract

| # | Route | Actions | Primary Command | Primary ActionId | Rollback Class | Rollback Mechanism |
|---|---|---:|---|---|---|---|
| 1 | Dashboard | 1 | `CreateDashboardSnapshotCommand` | `application.snapshot.create` | `ActionEngine` | ActionEngine DPAPI backup + read-back verification + rollback (application.snapshot.create) |
| 2 | One Click Boost | 5 | `PreviewAndApplyProfileCommand` | `windows.visual.transparency.disable` | `ActionEngine` | ActionEngine DPAPI backup + read-back verification + rollback (windows.visual.transparency.disable) |
| 3 | Activity & Notifications | 1 | `AddNotificationRuleCommand` | `notifications.rule.apply` | `ActionEngine` | ActionEngine DPAPI backup + read-back verification + rollback (notifications.rule.apply) |
| 4 | Performance Profiles | 10 | `PreviewAndApplyProfileCommand` | `windows.visual.transparency.enable` | `ActionEngine` | ActionEngine DPAPI backup + read-back verification + rollback (windows.visual.transparency.enable) |
| 5 | Safe Tweak Library | 7 | `ApplyCommand` | `process.priority.set` | `ActionEngine` | ActionEngine DPAPI backup + read-back verification + rollback (process.priority.set) |
| 6 | Advanced Tweaks | 2 | `ScanCommand` | `windows.visual.selection_shadow.disable` | `ActionEngine` | ActionEngine DPAPI backup + read-back verification + rollback (windows.visual.selection_shadow.disable) |
| 7 | CPU Optimization | 2 | `RefreshSafeProcessesCommand` | `process.priority.set` | `ActionEngine` | ActionEngine DPAPI backup + read-back verification + rollback (process.priority.set) |
| 8 | CPU Turbo Diagnostics | 1 | `ApplyCpuBoostModeCommand` | `cpu.processor.boost_mode.set` | `ActionEngine` | ActionEngine DPAPI backup + read-back verification + rollback (cpu.processor.boost_mode.set) |
| 9 | Smart Memory Guard | 4 | `ApplyMemoryGuardPolicyCommand` | `memory.guard.policy.apply` | `ActionEngine` | ActionEngine DPAPI backup + read-back verification + rollback (memory.guard.policy.apply) |
| 10 | Power Optimization | 1 | `ApplyCommand` | `windows.power.set_plan` | `ActionEngine` | ActionEngine DPAPI backup + read-back verification + rollback (windows.power.set_plan) |
| 11 | Hardware Tuner | 2 | `ApplyCpuMinMaxStateCommand` | `cpu.processor.min_state.set` | `ActionEngine` | ActionEngine DPAPI backup + read-back verification + rollback (cpu.processor.min_state.set) |
| 12 | Game Boost Engine | 1 | `StartGameCommand` | `windows.gamemode.enable` | `ActionEngine` | ActionEngine DPAPI backup + read-back verification + rollback (windows.gamemode.enable) |
| 13 | Game Library | 1 | `AddGameCommand` | `—` | `LocalStateUndo` | GameLibrary.RemoveLastAdded + DPAPI DocumentStore (UndoLastGameLibraryChangeCommand) |
| 14 | Per-Game Profiles | 4 | `StartGameCommand` | `windows.power.set_plan` | `ActionEngine` | ActionEngine DPAPI backup + read-back verification + rollback (windows.power.set_plan) |
| 15 | Auto Gaming Mode | 1 | `RestoreGameCommand` | `gaming.capture.disable` | `ActionEngine` | ActionEngine DPAPI backup + read-back verification + rollback (gaming.capture.disable) |
| 16 | GPU Center | 1 | `ApplyCommand` | `graphics.gpu_preference.set` | `ActionEngine` | ActionEngine DPAPI backup + read-back verification + rollback (graphics.gpu_preference.set) |
| 17 | Laptop & Battery | 1 | `ApplyCommand` | `windows.power.set_plan` | `ActionEngine` | ActionEngine DPAPI backup + read-back verification + rollback (windows.power.set_plan) |
| 18 | Windows Optimization | 4 | `ApplyCommand` | `windows.visual.transparency.disable` | `ActionEngine` | ActionEngine DPAPI backup + read-back verification + rollback (windows.visual.transparency.disable) |
| 19 | Startup Manager | 3 | `ApplyCommand` | `startup.folder.disable` | `ActionEngine` | ActionEngine DPAPI backup + read-back verification + rollback (startup.folder.disable) |
| 20 | Process & Task Manager | 1 | `RefreshSafeProcessesCommand` | `process.priority.set` | `ActionEngine` | ActionEngine DPAPI backup + read-back verification + rollback (process.priority.set) |
| 21 | Windows Services | 2 | `PreviewStartServiceCommand` | `windows.service.stop` | `ActionEngine` | ActionEngine DPAPI backup + read-back verification + rollback (windows.service.stop) |
| 22 | Scheduled Tasks | 2 | `PreviewDisableTaskCommand` | `windows.task.disable` | `ActionEngine` | ActionEngine DPAPI backup + read-back verification + rollback (windows.task.disable) |
| 23 | Debloat Center | 1 | `AddDebloatExclusionCommand` | `debloat.exclusion.toggle` | `ActionEngine` | ActionEngine DPAPI backup + read-back verification + rollback (debloat.exclusion.toggle) |
| 24 | Repair & Troubleshooting | 1 | `FlushDnsCacheCommand` | `network.dns.flush_cache` | `ActionEngine` | ActionEngine DPAPI backup + read-back verification + rollback (network.dns.flush_cache) |
| 25 | Storage Center | 1 | `ScanCommand` | `windows.storage.storage_sense_temp.enable` | `ActionEngine` | ActionEngine DPAPI backup + read-back verification + rollback (windows.storage.storage_sense_temp.enable) |
| 26 | Cleanup Center | 1 | `ScanCleanupCommand` | `storage.temp.quarantine` | `ActionEngine` | ActionEngine DPAPI backup + read-back verification + rollback (storage.temp.quarantine) |
| 27 | Duplicate & Large Files | 2 | `RunFileAnalysisCommand` | `storage.duplicate.quarantine` | `ActionEngine` | ActionEngine DPAPI backup + read-back verification + rollback (storage.duplicate.quarantine) |
| 28 | Network Center | 1 | `ScanCommand` | `network.dns.flush_cache` | `ActionEngine` | ActionEngine DPAPI backup + read-back verification + rollback (network.dns.flush_cache) |
| 29 | DNS & Latency | 1 | `ApplyCommand` | `network.dns.set_profile` | `ActionEngine` | ActionEngine DPAPI backup + read-back verification + rollback (network.dns.set_profile) |
| 30 | Network Profiles | 2 | `ScanCommand` | `network.dns.set_profile` | `ActionEngine` | ActionEngine DPAPI backup + read-back verification + rollback (network.dns.set_profile) |
| 31 | Audio & DJ Performance | 1 | `RefreshAudioEndpointsCommand` | `audio.communications_ducking.disable` | `ActionEngine` | ActionEngine DPAPI backup + read-back verification + rollback (audio.communications_ducking.disable) |
| 32 | Privacy Center | 2 | `ApplyCommand` | `windows.privacy.advertising_id.disable` | `ActionEngine` | ActionEngine DPAPI backup + read-back verification + rollback (windows.privacy.advertising_id.disable) |
| 33 | Trust Center | 1 | `RunTrustIntegrityRepairCommand` | `trust.integrity.audit_repair` | `ActionEngine` | ActionEngine DPAPI backup + read-back verification + rollback (trust.integrity.audit_repair) |
| 34 | Scheduled Automation | 5 | `AddAutomationRuleCommand` | `—` | `LocalStateUndo` | AutomationRules.RemoveLastRule + EmergencyStop + DPAPI DocumentStore (UndoLastAutomationChangeCommand) |
| 35 | Task & Rule System | 4 | `AddAutomationRuleCommand` | `—` | `LocalStateUndo` | AutomationRules.RemoveLastRule + RemoveAutomationRule (UndoLastAutomationChangeCommand) |
| 36 | Backup Snapshot Center | 3 | `RestoreSnapshotCommand` | `backup.snapshot.restore` | `ActionEngine` | ActionEngine DPAPI backup + read-back verification + rollback (backup.snapshot.restore) |
| 37 | Restore & Rollback | 2 | `VerifyCommand` | `windows.visual.transparency.disable` | `ActionEngine` | ActionEngine DPAPI backup + read-back verification + rollback (windows.visual.transparency.disable) |
| 38 | Emergency Recovery | 3 | `RunEmergencyReconcileCommand` | `application.journal.cleanup_orphans` | `ActionEngine` | ActionEngine DPAPI backup + read-back verification + rollback (application.journal.cleanup_orphans) |
| 39 | Benchmark Center | 1 | `AddBenchmarkCommand` | `—` | `LocalStateUndo` | Benchmarks.RemoveLastEntry + DPAPI DocumentStore (RemoveLastBenchmarkCommand) |
| 40 | Research Mode | 4 | `AddResearchTrialCommand` | `—` | `LocalStateUndo` | ResearchExperiments.RemoveLastTrial + DPAPI DocumentStore (RemoveLastResearchTrialCommand) |
| 41 | Application Health | 2 | `RepairAppConfigCommand` | `application.config.repair` | `ActionEngine` | ActionEngine DPAPI backup + read-back verification + rollback (application.config.repair) |
| 42 | Settings | 5 | `ApplyPrimaryActionCommand` | `settings.preferences.apply` | `ActionEngine` | ActionEngine DPAPI backup + read-back verification + rollback (settings.preferences.apply) |
