# HyperBoostX V3 — Workflow Action & Rollback Coverage Ledger

Generated directly from [`docs/registry/route-action-coverage.json`](registry/route-action-coverage.json) and [`docs/registry/action-rollback-coverage.json`](registry/action-rollback-coverage.json).

## Executive Coverage Summary
- **Total Routes:** 73
- **Action-Only Primary Sidebar Routes:** 8 (`0` without action, `0` without rollback)
- **Routes With Executable Actions:** 65 (`ActionEngine`: 59, `LocalStateUndo`: 6)
- **Routes With Verified Rollback:** 65 (**`0` zero-rollback mismatch routes**)
- **Diagnostic / Handoff / Qualification Submodule Routes:** 8
- **Total Typed ActionIds (`runtime.json`):** 108

## Workspace Action Coverage (8 Primary Workspaces)

| Workspace | Total Routes | Actionable Routes | Rollback-Supported Routes |
|---|---:|---:|---:|
| Dashboard | 5 | 5 | 5 |
| Optimize | 13 | 13 | 13 |
| Gaming & Frame Time | 7 | 7 | 7 |
| Hardware | 8 | 8 | 8 |
| Network | 3 | 3 | 3 |
| Storage & Cleanup | 4 | 4 | 4 |
| Privacy, Startup & System | 14 | 14 | 14 |
| Creator, Recovery & Settings | 19 | 11 | 11 |

## Actionable Routes Rollback Contract

| # | Route | Actions | Primary Command | Primary ActionId | Rollback Class | Rollback Mechanism |
|---|---|---:|---|---|---|---|
| 1 | Dashboard | 1 | `CreateDashboardSnapshotCommand` | `application.snapshot.create` | `ActionEngine` | ActionEngine DPAPI backup + read-back verification + rollback (application.snapshot.create) |
| 2 | Smart Scan | 1 | `ApplySmartScanFixesCommand` | `smart_scan.apply_recommended` | `ActionEngine` | ActionEngine DPAPI backup + read-back verification + rollback (smart_scan.apply_recommended) |
| 3 | One Click Boost | 5 | `PreviewAndApplyProfileCommand` | `windows.visual.transparency.disable` | `ActionEngine` | ActionEngine DPAPI backup + read-back verification + rollback (windows.visual.transparency.disable) |
| 4 | HyperBoost Score | 1 | `OptimizeBasedOnScoreCommand` | `score.optimize_profile` | `ActionEngine` | ActionEngine DPAPI backup + read-back verification + rollback (score.optimize_profile) |
| 5 | Activity & Notifications | 1 | `AddNotificationRuleCommand` | `notifications.rule.apply` | `ActionEngine` | ActionEngine DPAPI backup + read-back verification + rollback (notifications.rule.apply) |
| 6 | AI Assistant | 1 | `ApplyRecommendedAiActionCommand` | `windows.gamemode.enable` | `ActionEngine` | ActionEngine DPAPI backup + read-back verification + rollback (windows.gamemode.enable) |
| 7 | AI Provider Center | 1 | `ApplyAiProviderConfigCommand` | `ai.provider.config.apply` | `ActionEngine` | ActionEngine DPAPI backup + read-back verification + rollback (ai.provider.config.apply) |
| 8 | GPU AI Assistant | 1 | `ApplyGpuAiOptimizationCommand` | `power.pcie_aspm.set` | `ActionEngine` | ActionEngine DPAPI backup + read-back verification + rollback (power.pcie_aspm.set) |
| 9 | Performance Profiles | 10 | `PreviewAndApplyProfileCommand` | `windows.visual.transparency.enable` | `ActionEngine` | ActionEngine DPAPI backup + read-back verification + rollback (windows.visual.transparency.enable) |
| 10 | Safe Tweak Library | 9 | `ApplyCommand` | `process.priority.set` | `ActionEngine` | ActionEngine DPAPI backup + read-back verification + rollback (process.priority.set) |
| 11 | Advanced Tweaks | 2 | `ApplySelectedAdvancedTweakCommand` | `windows.explorer.file_extensions.show` | `ActionEngine` | ActionEngine DPAPI backup + read-back verification + rollback (windows.explorer.file_extensions.show) |
| 12 | CPU Optimization | 2 | `RefreshSafeProcessesCommand` | `process.priority.set` | `ActionEngine` | ActionEngine DPAPI backup + read-back verification + rollback (process.priority.set) |
| 13 | CPU Turbo Diagnostics | 1 | `ApplyCpuBoostModeCommand` | `cpu.processor.boost_mode.set` | `ActionEngine` | ActionEngine DPAPI backup + read-back verification + rollback (cpu.processor.boost_mode.set) |
| 14 | Smart Memory Guard | 4 | `ApplyMemoryGuardPolicyCommand` | `memory.guard.policy.apply` | `ActionEngine` | ActionEngine DPAPI backup + read-back verification + rollback (memory.guard.policy.apply) |
| 15 | Power Optimization | 1 | `ApplyCommand` | `windows.power.set_plan` | `ActionEngine` | ActionEngine DPAPI backup + read-back verification + rollback (windows.power.set_plan) |
| 16 | Hardware Tuner | 3 | `ApplyCpuMinMaxStateCommand` | `cpu.processor.min_state.set` | `ActionEngine` | ActionEngine DPAPI backup + read-back verification + rollback (cpu.processor.min_state.set) |
| 17 | Game Boost Engine | 1 | `StartGameCommand` | `windows.gamemode.enable` | `ActionEngine` | ActionEngine DPAPI backup + read-back verification + rollback (windows.gamemode.enable) |
| 18 | Game Library | 1 | `AddGameCommand` | `local.game-library` | `LocalStateUndo` | GameLibrary.RemoveLastAdded + DPAPI DocumentStore (UndoLastGameLibraryChangeCommand) |
| 19 | Per-Game Profiles | 4 | `StartGameCommand` | `windows.power.set_plan` | `ActionEngine` | ActionEngine DPAPI backup + read-back verification + rollback (windows.power.set_plan) |
| 20 | Auto Gaming Mode | 1 | `RestoreGameCommand` | `gaming.capture.disable` | `ActionEngine` | ActionEngine DPAPI backup + read-back verification + rollback (gaming.capture.disable) |
| 21 | FPS & Frame Time | 1 | `CaptureNativeFrameLabCommand` | `local.fps-frame-time` | `LocalStateUndo` | FrameLabSessionStore.RemoveLastSession + DPAPI DocumentStore (RemoveLastFrameLabSessionCommand) |
| 22 | Stutter Analyzer | 1 | `ApplyStutterGamingProfileCommand` | `gaming.capture.disable` | `ActionEngine` | ActionEngine DPAPI backup + read-back verification + rollback (gaming.capture.disable) |
| 23 | Overlay Conflict Detector | 1 | `MitigateWindowsOverlayCommand` | `gaming.overlay.mitigate` | `ActionEngine` | ActionEngine DPAPI backup + read-back verification + rollback (gaming.overlay.mitigate) |
| 24 | Hardware Inventory | 1 | `CaptureHardwareSnapshotCommand` | `hardware.inventory.snapshot` | `ActionEngine` | ActionEngine DPAPI backup + read-back verification + rollback (hardware.inventory.snapshot) |
| 25 | GPU Center | 1 | `ApplyCommand` | `graphics.gpu_preference.set` | `ActionEngine` | ActionEngine DPAPI backup + read-back verification + rollback (graphics.gpu_preference.set) |
| 26 | Hardware Vendor Center | 1 | `BackupDriverInventoryCommand` | `hardware.driver_inventory.backup` | `ActionEngine` | ActionEngine DPAPI backup + read-back verification + rollback (hardware.driver_inventory.backup) |
| 27 | Driver Health | 1 | `BackupDriverHealthInventoryCommand` | `hardware.driver_inventory.backup` | `ActionEngine` | ActionEngine DPAPI backup + read-back verification + rollback (hardware.driver_inventory.backup) |
| 28 | Device Manager | 1 | `PreviewTogglePnpDeviceCommand` | `device.pnp.toggle` | `ActionEngine` | ActionEngine DPAPI backup + read-back verification + rollback (device.pnp.toggle) |
| 29 | RGB Software Detector | 1 | `ApplyRgbConflictPolicyCommand` | `hardware.rgb.conflict_policy` | `ActionEngine` | ActionEngine DPAPI backup + read-back verification + rollback (hardware.rgb.conflict_policy) |
| 30 | MSI Safe Optimizer | 1 | `ApplyMsiSafePresetCommand` | `hardware.msi.safe_preset` | `ActionEngine` | ActionEngine DPAPI backup + read-back verification + rollback (hardware.msi.safe_preset) |
| 31 | Laptop & Battery | 1 | `ApplyCommand` | `windows.power.set_plan` | `ActionEngine` | ActionEngine DPAPI backup + read-back verification + rollback (windows.power.set_plan) |
| 32 | Windows Optimization | 4 | `ApplyCommand` | `windows.visual.transparency.disable` | `ActionEngine` | ActionEngine DPAPI backup + read-back verification + rollback (windows.visual.transparency.disable) |
| 33 | Startup Manager | 3 | `ApplyCommand` | `startup.folder.disable` | `ActionEngine` | ActionEngine DPAPI backup + read-back verification + rollback (startup.folder.disable) |
| 34 | Boot Optimizer | 1 | `OptimizeSafeBootStartupCommand` | `startup.folder.disable` | `ActionEngine` | ActionEngine DPAPI backup + read-back verification + rollback (startup.folder.disable) |
| 35 | App Load Optimizer | 1 | `OptimizeSelectedAppLoadCommand` | `graphics.gpu_preference.set` | `ActionEngine` | ActionEngine DPAPI backup + read-back verification + rollback (graphics.gpu_preference.set) |
| 36 | Process & Task Manager | 1 | `RefreshSafeProcessesCommand` | `process.priority.set` | `ActionEngine` | ActionEngine DPAPI backup + read-back verification + rollback (process.priority.set) |
| 37 | Windows Services | 4 | `PreviewSetServiceStartupModeCommand` | `windows.service.set_startup` | `ActionEngine` | ActionEngine DPAPI backup + read-back verification + rollback (windows.service.set_startup) |
| 38 | Scheduled Tasks | 2 | `BackupSelectedTaskXmlCommand` | `windows.task.backup_xml` | `ActionEngine` | ActionEngine DPAPI backup + read-back verification + rollback (windows.task.backup_xml) |
| 39 | Debloat Center | 2 | `BackupAppMetadataCommand` | `debloat.appx.backup_manifest` | `ActionEngine` | ActionEngine DPAPI backup + read-back verification + rollback (debloat.appx.backup_manifest) |
| 40 | Windows Update | 2 | `PreviewActiveHoursCommand` | `windows.update.active_hours.set` | `ActionEngine` | ActionEngine DPAPI backup + read-back verification + rollback (windows.update.active_hours.set) |
| 41 | Repair & Troubleshooting | 1 | `RunBrokerFlushDnsCommand` | `network.dns.flush_cache` | `ActionEngine` | ActionEngine DPAPI backup + read-back verification + rollback (network.dns.flush_cache) |
| 42 | Storage Center | 1 | `ApplyCommand` | `windows.storage.storage_sense_temp.enable` | `ActionEngine` | ActionEngine DPAPI backup + read-back verification + rollback (windows.storage.storage_sense_temp.enable) |
| 43 | Cleanup Center | 1 | `ScanCleanupCommand` | `storage.temp.quarantine` | `ActionEngine` | ActionEngine DPAPI backup + read-back verification + rollback (storage.temp.quarantine) |
| 44 | Duplicate & Large Files | 2 | `RunFileAnalysisCommand` | `storage.duplicate.quarantine` | `ActionEngine` | ActionEngine DPAPI backup + read-back verification + rollback (storage.duplicate.quarantine) |
| 45 | Drive Optimization | 1 | `OptimizeSelectedDriveCommand` | `storage.drive.optimize` | `ActionEngine` | ActionEngine DPAPI backup + read-back verification + rollback (storage.drive.optimize) |
| 46 | Network Center | 1 | `FlushDnsCacheCommand` | `network.dns.flush_cache` | `ActionEngine` | ActionEngine DPAPI backup + read-back verification + rollback (network.dns.flush_cache) |
| 47 | DNS & Latency | 1 | `ApplyCommand` | `network.dns.set_profile` | `ActionEngine` | ActionEngine DPAPI backup + read-back verification + rollback (network.dns.set_profile) |
| 48 | Network Profiles | 2 | `ApplyCommand` | `network.dns.set_profile` | `ActionEngine` | ActionEngine DPAPI backup + read-back verification + rollback (network.dns.set_profile) |
| 49 | Audio & DJ Performance | 1 | `RefreshAudioEndpointsCommand` | `audio.communications_ducking.disable` | `ActionEngine` | ActionEngine DPAPI backup + read-back verification + rollback (audio.communications_ducking.disable) |
| 50 | Webcam Diagnostics | 1 | `ApplyWebcamPrivacyPolicyCommand` | `creator.webcam.privacy_policy` | `ActionEngine` | ActionEngine DPAPI backup + read-back verification + rollback (creator.webcam.privacy_policy) |
| 51 | Privacy Center | 2 | `ApplyCommand` | `windows.privacy.advertising_id.disable` | `ActionEngine` | ActionEngine DPAPI backup + read-back verification + rollback (windows.privacy.advertising_id.disable) |
| 52 | Security Health | 1 | `ApplySecurityRemediationCommand` | `security.safe_remediation.apply` | `ActionEngine` | ActionEngine DPAPI backup + read-back verification + rollback (security.safe_remediation.apply) |
| 53 | LCD Performance Guard | 1 | `ApplyLcdGuardPolicyCommand` | `lcd.guard.policy.apply` | `ActionEngine` | ActionEngine DPAPI backup + read-back verification + rollback (lcd.guard.policy.apply) |
| 54 | Trust Center | 1 | `RunTrustIntegrityRepairCommand` | `trust.integrity.audit_repair` | `ActionEngine` | ActionEngine DPAPI backup + read-back verification + rollback (trust.integrity.audit_repair) |
| 55 | Scheduled Automation | 5 | `AddAutomationRuleCommand` | `local.scheduled-automation` | `LocalStateUndo` | AutomationRules.RemoveLastRule + EmergencyStop + DPAPI DocumentStore (UndoLastAutomationChangeCommand) |
| 56 | Task & Rule System | 4 | `AddAutomationRuleCommand` | `local.task-rule-system` | `LocalStateUndo` | AutomationRules.RemoveLastRule + RemoveAutomationRule (UndoLastAutomationChangeCommand) |
| 57 | Backup Snapshot Center | 3 | `RestoreSnapshotCommand` | `backup.snapshot.restore` | `ActionEngine` | ActionEngine DPAPI backup + read-back verification + rollback (backup.snapshot.restore) |
| 58 | Restore & Rollback | 2 | `VerifyCommand` | `windows.visual.transparency.disable` | `ActionEngine` | ActionEngine DPAPI backup + read-back verification + rollback (windows.visual.transparency.disable) |
| 59 | Emergency Recovery | 3 | `RunEmergencyReconcileCommand` | `application.journal.cleanup_orphans` | `ActionEngine` | ActionEngine DPAPI backup + read-back verification + rollback (application.journal.cleanup_orphans) |
| 60 | Benchmark Center | 1 | `AddBenchmarkCommand` | `local.benchmark-center` | `LocalStateUndo` | Benchmarks.RemoveLastEntry + DPAPI DocumentStore (RemoveLastBenchmarkCommand) |
| 61 | Before / After Report | 1 | `CompareAndApplyBetterProfileCommand` | `score.optimize_profile` | `ActionEngine` | ActionEngine DPAPI backup + read-back verification + rollback (score.optimize_profile) |
| 62 | Research Mode | 4 | `AddResearchTrialCommand` | `local.research-mode` | `LocalStateUndo` | ResearchExperiments.RemoveLastTrial + DPAPI DocumentStore (RemoveLastResearchTrialCommand) |
| 63 | Application Health | 2 | `RepairAppConfigCommand` | `application.config.repair` | `ActionEngine` | ActionEngine DPAPI backup + read-back verification + rollback (application.config.repair) |
| 64 | Update Center | 1 | `ApplyUpdateChannelPolicyCommand` | `update.channel.policy.apply` | `ActionEngine` | ActionEngine DPAPI backup + read-back verification + rollback (update.channel.policy.apply) |
| 65 | Settings | 5 | `ApplyPrimaryActionCommand` | `settings.preferences.apply` | `ActionEngine` | ActionEngine DPAPI backup + read-back verification + rollback (settings.preferences.apply) |
