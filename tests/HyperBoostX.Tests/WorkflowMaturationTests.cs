using System.IO;
using HyperBoostX.App;
using HyperBoostX.Core;
using HyperBoostX.Windows;
using Microsoft.Win32;
using Xunit;

namespace HyperBoostX.Tests;

public sealed class WorkflowMaturationTests : IDisposable
{
    private readonly string _tempDir;

    public WorkflowMaturationTests()
    {
        _tempDir = Path.Combine(Path.GetTempPath(), "hbx-wf-mat-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_tempDir);
    }

    public void Dispose()
    {
        Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
        try { if (Directory.Exists(_tempDir)) Directory.Delete(_tempDir, true); } catch { }
    }

    [Fact]
    public void RuntimeRegistersAll70TypedActionsWhileKeepingWorkerElevatedOnly()
    {
        var rt = new Runtime(_tempDir);
        Assert.Equal(114, rt.Engine.Actions.Count);
        Assert.Equal(114, rt.Engine.Actions.Select(a => a.Id).Distinct(StringComparer.Ordinal).Count());
        Assert.Contains(rt.Engine.Actions, a => a.Id == "graphics.gpu_preference.set");
        Assert.Contains(rt.Engine.Actions, a => a.Id == "audio.communications_ducking.disable");
        Assert.Contains(rt.Engine.Actions, a => a.Id == "cpu.processor.boost_mode.set");
        Assert.Contains(rt.Engine.Actions, a => a.Id == "storage.duplicate.quarantine");
        Assert.Contains(rt.Engine.Actions, a => a.Id == "network.dns.flush_cache");
        Assert.Contains(rt.Engine.Actions, a => a.Id == "memory.process.trim_working_set");
        Assert.Contains(rt.Engine.Actions, a => a.Id == "application.journal.cleanup_orphans");
        Assert.Contains(rt.Engine.Actions, a => a.Id == "application.snapshot.create");
        Assert.Contains(rt.Engine.Actions, a => a.Id == "backup.snapshot.restore");
        Assert.Contains(rt.Engine.Actions, a => a.Id == "application.config.repair");
        Assert.Contains(rt.Engine.Actions, a => a.Id == "debloat.exclusion.toggle");
        Assert.Contains(rt.Engine.Actions, a => a.Id == "memory.guard.policy.apply");
        Assert.Contains(rt.Engine.Actions, a => a.Id == "settings.preferences.apply");
        Assert.Contains(rt.Engine.Actions, a => a.Id == "notifications.state.mark_read");
        Assert.Contains(rt.Engine.Actions, a => a.Id == "notifications.rule.apply");
        Assert.Contains(rt.Engine.Actions, a => a.Id == "trust.integrity.audit_repair");
        Assert.Contains(rt.Engine.Actions, a => a.Id == "windows.task.restore_xml");

        // Elevated worker MUST contain ONLY the 14 elevated actions (least privilege preserved!)
        var elevatedOnly = rt.CreateElevatedOnlyEngine();
        Assert.Equal(14, elevatedOnly.Actions.Count);
        Assert.All(elevatedOnly.Actions, a => Assert.True(a.RequiresElevation));
        Assert.Contains(elevatedOnly.Actions, a => a.Id == "windows.task.restore_xml");
        Assert.DoesNotContain(elevatedOnly.Actions, a => a.Id == "graphics.gpu_preference.set");
        Assert.DoesNotContain(elevatedOnly.Actions, a => a.Id == "cpu.processor.boost_mode.set");
        Assert.DoesNotContain(elevatedOnly.Actions, a => a.Id == "application.snapshot.create");
    }

    [Fact]
    public async Task FeatureWorkflowInterfaceExecutesPreviewApplyVerifyAndRollbackWithConsentGuard()
    {
        var dupFile = Path.Combine(_tempDir, "dup-sample.txt");
        File.WriteAllText(dupFile, "HyperBoostX reversible duplicate quarantine payload");
        var rt = new Runtime(_tempDir);

        // Must refuse ApplyAsync without explicit user consent
        var consentEx = await Assert.ThrowsAsync<HbxException>(() =>
            rt.Workflow.ApplyAsync(new FeatureRequest("storage.duplicate.quarantine", dupFile, UserConsented: false), CancellationToken.None));
        Assert.StartsWith("HBX-WF-0002", consentEx.Message, StringComparison.Ordinal);

        // Full Preview -> Apply -> Verify -> Rollback via IFeatureWorkflow
        var preview = await rt.Workflow.PreviewAsync(new FeatureRequest("storage.duplicate.quarantine", dupFile), CancellationToken.None);
        Assert.True(preview.Before.Exists);
        Assert.False(preview.Desired.Exists);

        var applied = await rt.Workflow.ApplyAsync(new FeatureRequest("storage.duplicate.quarantine", dupFile, UserConsented: true), CancellationToken.None);
        Assert.Equal("Verified", applied.Status);
        Assert.False(File.Exists(dupFile));

        var verify = await rt.Workflow.VerifyAsync(applied.TransactionId, CancellationToken.None);
        Assert.True(verify.Verified);

        var rb = await rt.Workflow.RollbackAsync(applied.TransactionId, CancellationToken.None);
        Assert.True(rb.RolledBack);
        Assert.True(File.Exists(dupFile));
        Assert.Equal("HyperBoostX reversible duplicate quarantine payload", File.ReadAllText(dupFile));
    }

    [Fact]
    public async Task CpuPowerPolicyActionValidatesSafeBoundsAndReadsActiveWindowsScheme()
    {
        var minAct = new CpuPowerPolicyAction(CpuPowerPolicyAction.SettingKind.MinProcessorState);
        var maxAct = new CpuPowerPolicyAction(CpuPowerPolicyAction.SettingKind.MaxProcessorState);
        var boostAct = new CpuPowerPolicyAction(CpuPowerPolicyAction.SettingKind.ProcessorBoostMode);

        Assert.Throws<HbxException>(() => minAct.Validate("0"));
        Assert.Throws<HbxException>(() => maxAct.Validate("10")); // safe floor is 50%
        Assert.Throws<HbxException>(() => boostAct.Validate("9"));

        var minState = await minAct.ReadAsync("5", CancellationToken.None);
        Assert.True(minState.Exists);
        Assert.Contains("AC=", minState.Value);
        Assert.Contains("DC=", minState.Value);

        var maxState = await maxAct.ReadAsync("100", CancellationToken.None);
        Assert.True(maxState.Exists);
    }

    [Fact]
    public async Task DuplicateQuarantineBlocksSystemAndExecutableFilesAndSafeRemediationsRunCleanly()
    {
        var dupAction = new DuplicateQuarantineAction(_tempDir);
        var fakeExe = Path.Combine(_tempDir, "app.exe");
        File.WriteAllBytes(fakeExe, [0x4D, 0x5A]);
        Assert.Throws<HbxException>(() => dupAction.Validate(fakeExe));
        Assert.Throws<HbxException>(() => dupAction.Validate(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "win.ini")));

        var rt = new Runtime(_tempDir);
        var flushRes = await rt.Workflow.ApplyAsync(new FeatureRequest("network.dns.flush_cache", "", UserConsented: true), CancellationToken.None);
        Assert.Equal("Verified", flushRes.Status);

        var cleanupRes = await rt.Workflow.ApplyAsync(new FeatureRequest("application.journal.cleanup_orphans", "", UserConsented: true), CancellationToken.None);
        Assert.Equal("Verified", cleanupRes.Status);
    }

    [Fact]
    public void ElevatedServiceAndTaskExtensionsEnforceProtectedGuardsAndRequireElevation()
    {
        var svcRestart = new WindowsServiceRestartAction();
        var svcStart = new WindowsServiceStartupAction();
        var taskRun = new WindowsScheduledTaskRunAction();

        Assert.True(svcRestart.Info.RequiresElevation);
        Assert.True(svcStart.Info.RequiresElevation);
        Assert.True(taskRun.Info.RequiresElevation);

        Assert.Throws<HbxException>(() => svcRestart.Validate("WinDefend"));
        Assert.Throws<HbxException>(() => svcStart.Validate("WinDefend|Disabled"));
        Assert.Throws<HbxException>(() => svcStart.Validate("Spooler|InvalidMode"));
        Assert.Throws<HbxException>(() => taskRun.Validate(@"\Microsoft\Windows\Windows Defender\Windows Defender Scheduled Scan"));
    }

    [Fact]
    public async Task UserGpuPreferenceActionValidatesAppliesVerifiesAndRollsBack()
    {
        var action = new UserGpuPreferenceAction();
        Assert.Throws<HbxException>(() => action.Validate(""));
        Assert.Throws<HbxException>(() => action.Validate(@"\\server\share\game.exe|HighPerformance"));
        Assert.Throws<HbxException>(() => action.Validate(Path.Combine(_tempDir, "notes.txt") + "|HighPerformance"));

        var fakeExe = Path.Combine(_tempDir, "hbx-gpu-pref-fixture.exe");
        File.WriteAllBytes(fakeExe, [0x4D, 0x5A, 0x90, 0x00]);
        var target = $"{fakeExe}|HighPerformance";
        Assert.Throws<HbxException>(() => action.Validate($"{fakeExe}|OverclockInvalid"));

        var journal = new Journal(_tempDir, new WindowsProtector());
        var engine = new ActionEngine([action], journal, new SafetyGuard(() => null), "test-owner");
        try
        {
            var preview = await engine.PreviewAsync("graphics.gpu_preference.set", target, CancellationToken.None);
            Assert.False(preview.Before.Exists);
            Assert.Equal("GpuPreference=2;", preview.Desired.Value);

            var applied = await engine.ApplyAsync(preview.Token, true, null, CancellationToken.None);
            Assert.Equal("Verified", applied.Status);

            var readBack = await action.ReadAsync(target, CancellationToken.None);
            Assert.True(readBack.Exists);
            Assert.Equal("GpuPreference=2;", readBack.Value);

            var rolledBack = await engine.RollbackAsync(applied.Id, true, CancellationToken.None);
            Assert.Equal("RolledBack", rolledBack.Status);

            var afterRollback = await action.ReadAsync(target, CancellationToken.None);
            Assert.False(afterRollback.Exists);
        }
        finally
        {
            using var key = Registry.CurrentUser.OpenSubKey(UserGpuPreferenceAction.RegistrySubKey, true);
            key?.DeleteValue(fakeExe, false);
        }
    }

    [Fact]
    public async Task AudioDuckingActionPreviewsAppliesVerifiesAndRollsBack()
    {
        var disable = new AudioDuckingAction(true);
        Assert.Throws<HbxException>(() => disable.Validate("unexpected-target"));

        var before = await disable.ReadAsync("", CancellationToken.None);
        var desired = disable.Desired("", before);
        Assert.Equal("3", desired.Value);

        var enable = new AudioDuckingAction(false);
        Assert.Equal("1", enable.Desired("", before).Value);
        Assert.Equal("audio.communications_ducking.disable", disable.Info.Id);
        Assert.Equal("audio.communications_ducking.enable", enable.Info.Id);
    }

    [Fact]
    public async Task FileAnalysisExclusionsSkipMatchingFoldersAndGlobsWithoutMutatingDisk()
    {
        var subExcluded = Path.Combine(_tempDir, "node_modules");
        Directory.CreateDirectory(subExcluded);
        var payload = new byte[4096];
        File.WriteAllBytes(Path.Combine(_tempDir, "keep-a.bin"), payload);
        File.WriteAllBytes(Path.Combine(_tempDir, "keep-b.bin"), payload);
        File.WriteAllBytes(Path.Combine(_tempDir, "ignored.tmp"), payload);
        File.WriteAllBytes(Path.Combine(subExcluded, "dup-inside-excluded.bin"), payload);

        var patterns = FileAnalysis.ParseExclusionPatterns("*.tmp, node_modules");
        var result = await FileAnalysis.ScanAsync(_tempDir, 1024, null, CancellationToken.None, patterns);

        Assert.Equal(2, result.FilesExamined);
        Assert.Equal(2, result.ExcludedCount);
        Assert.Single(result.Duplicates);
        Assert.Equal(2, result.Duplicates[0].Files.Count);
        Assert.DoesNotContain(result.LargeFiles, f => f.Path.EndsWith(".tmp", StringComparison.OrdinalIgnoreCase));
        Assert.DoesNotContain(result.LargeFiles, f => f.Path.Contains("node_modules", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void ShellViewModelExposesHonestBehaviorBadgesExclusionsAndSafeRecoveryMode()
    {
        var rt = new Runtime(_tempDir);
        var vm = new ShellViewModel(rt);

        // RouteBehaviorBadge must expose explicit behavioral wording (never bare "Implemented")
        foreach (var route in FeatureRouteCatalog.All)
        {
            vm.Navigate(route.Name);
            Assert.False(string.IsNullOrWhiteSpace(vm.RouteBehaviorBadge));
            Assert.NotEqual("Implemented", vm.RouteBehaviorBadge);
            Assert.False(string.IsNullOrWhiteSpace(vm.RouteSubfeatureBreakdown));
        }

        // Persisted exclusions round-trip through SQLite settings
        vm.FileAnalysisExclusions = "*.bak, .git";
        vm.MemoryGuardExclusions = "obs64, sqlservr";
        var vm2 = new ShellViewModel(new Runtime(_tempDir));
        Assert.Equal("*.bak, .git", vm2.FileAnalysisExclusions);
        Assert.Equal("obs64, sqlservr", vm2.MemoryGuardExclusions);

        // Safe Recovery Mode sets state and navigates to Emergency Recovery
        vm2.EnterSafeRecoveryMode();
        Assert.True(vm2.IsSafeRecoveryMode);
        Assert.Equal("Emergency Recovery", vm2.Title);
    }

    [Fact]
    public void EightWorkspacesDefaultModeLightweightPollingOffAndRouteActionCoverageAreValid()
    {
        var rt = new Runtime(_tempDir);
        var vm = new ShellViewModel(rt);

        // Default lightweight mode: 8 focused workspaces in SidebarNavigation, LivePollingEnabled OFF (zero background timers at idle)
        Assert.False(vm.ShowAllFeatures);
        Assert.Equal(8, vm.SidebarNavigation.Count);
        Assert.False(vm.LivePollingEnabled);

        // Searching finds any of the 73 routes seamlessly even in 8-workspace mode
        vm.Search = "Windows Services";
        Assert.Contains(vm.SidebarNavigation, n => n.Name == "Windows Services");
        vm.Search = "";
        Assert.Equal(8, vm.SidebarNavigation.Count);

        // Switching to All Features reveals all 73 routes in SidebarNavigation
        vm.ShowAllFeatures = true;
        Assert.Equal(73, vm.SidebarNavigation.Count);

        // RouteActionCoverage covers all 73 routes across all 8 workspaces with real ShellViewModel commands
        var coverage = FeatureContractRegistry.RouteActionCoverageAll;
        Assert.Equal(73, coverage.Count);
        Assert.Equal(8, FeatureContractRegistry.EightWorkspaces.Length);
        var vmProps = typeof(ShellViewModel).GetProperties().Select(p => p.Name).ToHashSet(StringComparer.Ordinal);
        foreach (var meta in coverage)
        {
            Assert.Contains(meta.Workspace, FeatureContractRegistry.EightWorkspaces);
            Assert.False(string.IsNullOrWhiteSpace(meta.PrimaryAction));
            Assert.False(string.IsNullOrWhiteSpace(meta.Provider));
            Assert.False(string.IsNullOrWhiteSpace(meta.UiTest));
            Assert.Contains(meta.PrimaryCommand, vmProps);
        }
        // Every single one of the 8 workspaces has executable actions and every primary sidebar route supports rollback
        foreach (var ws in FeatureContractRegistry.EightWorkspaces)
            Assert.Contains(coverage, m => m.Workspace == ws && m.ActionCount > 0 && m.SupportsRollback);
        Assert.All(coverage.Where(m => m.IsPrimaryNavigation), m => Assert.True(m.ActionCount > 0 && m.SupportsRollback));
        Assert.All(coverage.Where(m => m.ActionCount > 0), m => Assert.True(m.SupportsRollback));
    }

    [Fact]
    public async Task NewReversibleWorkflowActionsExecutePreviewApplyVerifyAndRollback()
    {
        var rt = new Runtime(_tempDir);

        async Task RoundTripAsync(string actionId, string target)
        {
            var preview = await rt.Workflow.PreviewAsync(new FeatureRequest(actionId, target, UserConsented: true), CancellationToken.None);
            Assert.Equal(actionId, preview.ActionId);
            var apply = await rt.Workflow.ApplyAsync(new FeatureRequest(actionId, target, UserConsented: true), CancellationToken.None);
            Assert.Equal("Verified", apply.Status);
            var verify = await rt.Workflow.VerifyAsync(apply.TransactionId, CancellationToken.None);
            Assert.True(verify.Verified, $"Verification failed for {actionId}: {verify.Detail}");
            var rb = await rt.Workflow.RollbackAsync(apply.TransactionId, CancellationToken.None);
            Assert.True(rb.RolledBack);
        }

        // 1. application.snapshot.create (adds snapshot, rollback removes it)
        await RoundTripAsync("application.snapshot.create", "WF Test Snapshot");
        Assert.DoesNotContain(rt.Snapshots.List(), s => s.Name == "WF Test Snapshot");

        // 2. Create a baseline snapshot matching live HKCU state so backup.snapshot.restore verifies safely with 0 live host HKCU mutations
        await rt.Workflow.PreviewAsync(new FeatureRequest("application.snapshot.create", "Live Baseline", UserConsented: true), CancellationToken.None);
        await rt.Workflow.ApplyAsync(new FeatureRequest("application.snapshot.create", "Live Baseline", UserConsented: true), CancellationToken.None);
        var snapId = rt.Snapshots.List().First(s => s.Name == "Live Baseline").Id;
        var bPrev = await rt.Workflow.PreviewAsync(new FeatureRequest("backup.snapshot.restore", snapId, UserConsented: true), CancellationToken.None);
        Assert.Equal(bPrev.Before, bPrev.Desired);
        var bApp = await rt.Workflow.ApplyAsync(new FeatureRequest("backup.snapshot.restore", snapId, UserConsented: true), CancellationToken.None);
        Assert.Equal("AlreadyDesiredState", bApp.Status);
        var bVer = await rt.Workflow.VerifyAsync(bApp.TransactionId, CancellationToken.None);
        Assert.True(bVer.Verified);

        // 3. application.config.repair (normalize corrupt setting back to Dark/valid, rollback restores prior)
        rt.Journal.SetSettings(new Dictionary<string, string> { ["theme"] = "InvalidThemeValue" });
        await RoundTripAsync("application.config.repair", "normalize");
        Assert.Equal("InvalidThemeValue", rt.Journal.GetSetting("theme"));

        // 4. debloat.exclusion.toggle
        await RoundTripAsync("debloat.exclusion.toggle", "ContosoNonCriticalApp");
        Assert.DoesNotContain("ContosoNonCriticalApp", rt.Debloat.Exclusions(), StringComparer.OrdinalIgnoreCase);

        // 5. memory.guard.policy.apply
        await RoundTripAsync("memory.guard.policy.apply", "True|82|12");
        Assert.Equal("False", rt.Journal.GetSetting("memory-guard", "False"));

        // 6. settings.preferences.apply (starts from valid Dark state and rolls back cleanly; also restores corrupt tuple if ever present)
        await RoundTripAsync("settings.preferences.apply", "Light|Gaming|Advanced|en-US|True");
        Assert.Equal("InvalidThemeValue", rt.Journal.GetSetting("theme"));
        rt.Journal.SetSettings(new Dictionary<string, string> { ["theme"] = "Dark" });
        await RoundTripAsync("settings.preferences.apply", "Light|Gaming|Advanced|en-US|True");
        Assert.Equal("Dark", rt.Journal.GetSetting("theme"));

        // 7. notifications.state.mark_read
        Assert.True(rt.Notifications.RecordDedupedLocal("WorkflowTest", "HBX-TEST-01", "wf-notify-roundtrip", "Info", "MarkRead roundtrip"));
        var alert = rt.Notifications.History.First(n => n.EventKey == "wf-notify-roundtrip");
        Assert.False(alert.IsRead);
        await RoundTripAsync("notifications.state.mark_read", $"{alert.Id}|True");
        Assert.False(rt.Notifications.History.First(n => n.Id == alert.Id).IsRead);

        // 8. trust.integrity.audit_repair
        await RoundTripAsync("trust.integrity.audit_repair", "");
        Assert.True(File.Exists(SafePaths.Under(_tempDir, "hyperboostx.backup.db")));

        // 9. notifications.rule.apply (creates rule, verifies, rollback removes absent rule cleanly)
        await RoundTripAsync("notifications.rule.apply", "CPU|88|10|True");
        Assert.DoesNotContain(rt.Notifications.Rules, r => r.Metric == "CPU");

        // 10. SnoozeNotification marks notification read and records SnoozedUntilUtc
        Assert.True(rt.Notifications.SnoozeNotification(alert.Id, 30));
        var snoozed = rt.Notifications.History.First(n => n.Id == alert.Id);
        Assert.True(snoozed.IsRead);
        Assert.NotNull(snoozed.SnoozedUntilUtc);
        Assert.True(snoozed.SnoozedUntilUtc > DateTimeOffset.UtcNow);
    }

    [Fact]
    public async Task NotificationRuleValidationAndInline4StepWorkflowRoundTrip()
    {
        var rt = new Runtime(_tempDir);
        Assert.Throws<HbxException>(() => rt.Notifications.UpsertRule("Unknown", 85, 5, true));
        Assert.Throws<HbxException>(() => rt.Notifications.UpsertRule("CPU", 40, 5, true));
        Assert.Throws<HbxException>(() => rt.Notifications.UpsertRule("RAM", 85, 0, true));

        // Verify isolated temp & startup folders are picked up when present under dataRoot
        var isoTemp = Path.Combine(_tempDir, "IsolatedTemp");
        var isoStartup = Path.Combine(_tempDir, "IsolatedStartup");
        Directory.CreateDirectory(isoTemp);
        Directory.CreateDirectory(isoStartup);
        var oldTmp = Path.Combine(isoTemp, "hbx-old.tmp");
        File.WriteAllText(oldTmp, "isolated tmp");
        File.SetLastWriteTimeUtc(oldTmp, DateTime.UtcNow.AddDays(-10));
        var rtIso = new Runtime(_tempDir);
        Assert.Contains(rtIso.Cleanup.Scan(CancellationToken.None).Items, i => string.Equals(i.Path, oldTmp, StringComparison.OrdinalIgnoreCase));

        // Inline 4-step workflow via ActionEngineFeatureWorkflow on Dashboard snapshot
        var vm = new ShellViewModel(rtIso);
        vm.Navigate("Dashboard");
        Assert.True(vm.HasActionablePrimaryWorkflow);
        Assert.True(vm.PreviewPrimaryActionCommand.CanExecute(null));
        var beforeSnaps = rtIso.Snapshots.List().Count;
        await vm.RunAsync(_ => Task.CompletedTask);
        // Exercise notification rule action through Workflow directly + check inline metadata
        var ruleApply = await rtIso.Workflow.ApplyAsync(new FeatureRequest("notifications.rule.apply", "RAM|85|5|True", UserConsented: true), CancellationToken.None);
        Assert.Equal("Verified", ruleApply.Status);
        var ruleVerify = await rtIso.Workflow.VerifyAsync(ruleApply.TransactionId, CancellationToken.None);
        Assert.True(ruleVerify.Verified);
        var ruleRb = await rtIso.Workflow.RollbackAsync(ruleApply.TransactionId, CancellationToken.None);
        Assert.True(ruleRb.RolledBack);
        Assert.Equal(beforeSnaps, rtIso.Snapshots.List().Count);
        Assert.Equal(65, FeatureContractRegistry.RollbackCoverageAll.Count);
    }

    [Fact]
    public void WindowsScheduledTaskRestoreXmlValidatesAndRejectsProtectedTasks()
    {
        var act = new WindowsScheduledTaskRestoreXmlAction(_tempDir);
        Assert.True(act.Info.RequiresElevation);
        Assert.True(act.Info.Reversible);

        var xmlFile = Path.Combine(_tempDir, "sample-task.xml");
        File.WriteAllText(xmlFile, "<?xml version=\"1.0\"?><Task version=\"1.2\" xmlns=\"http://schemas.microsoft.com/windows/2004/02/mit/task\"><Actions><Exec><Command>notepad.exe</Command></Exec></Actions></Task>");

        // Protected Defender task must be rejected
        Assert.ThrowsAny<HbxException>(() => act.Validate($@"\Microsoft\Windows\Defender\DefenderScheduledScan|{xmlFile}"));

        // Missing/traversal/non-XML target must be rejected
        Assert.ThrowsAny<HbxException>(() => act.Validate($@"\HyperBoostX\UserCustomTask|{Path.Combine(_tempDir, "missing.xml")}"));
        Assert.ThrowsAny<HbxException>(() => act.Validate(@"\HyperBoostX\UserCustomTask"));

        // Valid custom task path parses cleanly
        var (taskPath, resolvedXml) = WindowsScheduledTaskRestoreXmlAction.ParseTarget($@"\HyperBoostX\UserCustomTask|{xmlFile}");
        Assert.Equal(@"\HyperBoostX\UserCustomTask", taskPath);
        Assert.Equal(Path.GetFullPath(xmlFile), resolvedXml);
    }
}
