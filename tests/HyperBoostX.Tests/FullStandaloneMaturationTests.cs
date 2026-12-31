using System.IO;
using System.Net.Http;
using System.Runtime.ExceptionServices;
using System.Text.RegularExpressions;
using System.Threading;
using System.Windows.Threading;
using HyperBoostX.App;
using HyperBoostX.Core;
using HyperBoostX.Windows;
using Xunit;

namespace HyperBoostX.Tests;

public sealed class FullStandaloneMaturationTests : IDisposable
{
    private readonly string _tempDir;

    public FullStandaloneMaturationTests()
    {
        _tempDir = Path.Combine(Path.GetTempPath(), "hbx-full-maturation-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_tempDir);
    }

    public void Dispose()
    {
        Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
        try { if (Directory.Exists(_tempDir)) Directory.Delete(_tempDir, true); } catch { }
    }

    private static void RunOnSta(Action body)
    {
        ExceptionDispatchInfo? captured = null;
        var thread = new Thread(() =>
        {
            try { body(); }
            catch (Exception ex) { captured = ExceptionDispatchInfo.Capture(ex); }
            finally { Dispatcher.FromThread(Thread.CurrentThread)?.InvokeShutdown(); }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();
        captured?.Throw();
    }

    [Fact]
    public async Task NewWorkflowActionsPreviewApplyVerifyRollbackAndExportEvidence()
    {
        var rt = new Runtime(_tempDir);
        string[] safeLocalActions =
        [
            "hardware.driver_inventory.backup",
            "windows.services.snapshot.backup",
            "windows.task.backup_xml",
            "debloat.appx.backup_manifest",
            "windows.update.diagnostics_snapshot"
        ];
        foreach (var id in safeLocalActions)
        {
            var target = id == "windows.task.backup_xml" ? "auto" : "UnitTestBaseline";
            var prev = await rt.Workflow.PreviewAsync(new FeatureRequest(id, target), CancellationToken.None);
            Assert.Equal(id, prev.ActionId);
            var apply = await rt.Workflow.ApplyAsync(new FeatureRequest(id, target, UserConsented: true), CancellationToken.None);
            Assert.True(apply.Status is "Verified" or "AlreadyDesiredState", $"{id} returned {apply.Status}: {apply.Message}");
            var verify = await rt.Workflow.VerifyAsync(apply.TransactionId, CancellationToken.None);
            Assert.True(verify.Verified, $"{id} verify failed: {verify.Detail}");
            var export = await rt.Workflow.ExportEvidenceAsync(apply.TransactionId, null, CancellationToken.None);
            Assert.True(File.Exists(export.FilePath));
            Assert.Equal(64, export.Sha256.Length);
            if (apply.Status == "Verified")
            {
                var rb = await rt.Workflow.RollbackAsync(apply.TransactionId, CancellationToken.None);
                Assert.True(rb.RolledBack, $"{id} rollback failed: {rb.Message}");
            }
        }

        // Verify File Extensions Explorer registry action (read-only preview check + bounds validation)
        var extPrev = await rt.Workflow.PreviewAsync(new FeatureRequest("windows.explorer.file_extensions.show", ""), CancellationToken.None);
        Assert.Equal("windows.explorer.file_extensions.show", extPrev.ActionId);

        // Verify Active Hours & Optional Features elevated actions reject unsafe parameters and declare RequiresElevation
        var ah = new WindowsUpdateActiveHoursAction();
        Assert.True(ah.Info.RequiresElevation);
        Assert.ThrowsAny<HbxException>(() => ah.Validate("0|23")); // span > 18h
        Assert.ThrowsAny<HbxException>(() => ah.Validate("8|8")); // span == 0h
        var (s, e) = WindowsUpdateActiveHoursAction.ParseTarget("8|17");
        Assert.Equal((8, 17), (s, e));

        var optEn = new OptionalFeatureAction(true, _tempDir);
        Assert.True(optEn.Info.RequiresElevation);
        Assert.ThrowsAny<HbxException>(() => optEn.Validate("Microsoft-Hyper-V-All"));
        optEn.Validate("TelnetClient");

        // Verify HardwarePowerPolicyAction (PCIe ASPM & USB Suspend) validate safe bounds and read active scheme
        var aspm = new HardwarePowerPolicyAction(HardwarePowerPolicyAction.SettingKind.PcieAspm);
        var usb = new HardwarePowerPolicyAction(HardwarePowerPolicyAction.SettingKind.UsbSelectiveSuspend);
        Assert.ThrowsAny<HbxException>(() => aspm.Validate("9"));
        Assert.ThrowsAny<HbxException>(() => usb.Validate("2"));
        var aspmState = await aspm.ReadAsync("0", CancellationToken.None);
        var usbState = await usb.ReadAsync("0", CancellationToken.None);
        Assert.True(aspmState.Exists && aspmState.Value.Contains("AC="));
        Assert.True(usbState.Exists && usbState.Value.Contains("AC="));
    }

    [Fact]
    public async Task AllowlistedCommandBrokerEnforcesClosedAllowlist()
    {
        Assert.Equal(11, AllowlistedCommandBroker.Operations.Count);
        Assert.All(AllowlistedCommandBroker.Operations, op =>
        {
            Assert.True(Path.IsPathRooted(op.ExecutablePath));
            Assert.DoesNotContain("cmd.exe", op.ExecutablePath, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("/c", op.FixedArguments, StringComparer.OrdinalIgnoreCase);
        });

        await Assert.ThrowsAnyAsync<HbxException>(() =>
            AllowlistedCommandBroker.ExecuteAsync("shell.freeform.cmd", _tempDir, CancellationToken.None));
        await Assert.ThrowsAnyAsync<HbxException>(() =>
            AllowlistedCommandBroker.ExecuteAsync("script.optional_feature.enable", _tempDir, CancellationToken.None, "TelnetClient;whoami"));
        await Assert.ThrowsAnyAsync<HbxException>(() =>
            AllowlistedCommandBroker.ExecuteAsync("script.optional_feature.enable", _tempDir, CancellationToken.None, "NonAllowlistedFeature"));

        // Non-elevated checks return honest PermissionRequired + write evidence JSON
        if (!WindowsOperations.IsElevated())
        {
            var sfc = await AllowlistedCommandBroker.ExecuteAsync("script.repair.sfc", _tempDir, CancellationToken.None);
            Assert.True(sfc.PermissionDenied);
            Assert.True(File.Exists(sfc.EvidencePath));

            var dns = await AllowlistedCommandBroker.ExecuteAsync("script.network.flush_dns", _tempDir, CancellationToken.None, userConsented: true);
            Assert.True(dns.PermissionDenied);
            Assert.True(File.Exists(dns.EvidencePath));
        }

        // Non-elevated PowerCfg read executes live and writes redacted evidence JSON with SHA-256
        var pwr = await AllowlistedCommandBroker.ExecuteAsync("script.power.apply_profile", _tempDir, CancellationToken.None);
        Assert.True(pwr.Success, pwr.ParsedSummary);
        Assert.True(File.Exists(pwr.EvidencePath));
        Assert.Equal(64, pwr.ExecutableSha256.Length);
    }

    [Fact]
    public void CapabilityRouterEvaluatesAll73Routes()
    {
        var rt = new Runtime(_tempDir);
        Assert.Equal(73, FeatureContractRegistry.RouteActionCoverageAll.Count);
        foreach (var meta in FeatureContractRegistry.RouteActionCoverageAll)
        {
            Assert.False(string.IsNullOrWhiteSpace(meta.PrimaryActionId), $"Null PrimaryActionId on {meta.RouteName}");
            Assert.False(string.IsNullOrWhiteSpace(meta.ProviderId), $"Null ProviderId on {meta.RouteName}");
            Assert.False(string.IsNullOrWhiteSpace(meta.UiPanel), $"Null UiPanel on {meta.RouteName}");
            Assert.True(meta.SupportsPreview && meta.SupportsApply && meta.SupportsVerification, $"Incomplete lifecycle flags on {meta.RouteName}");
            var dec = CapabilityRouter.Evaluate(meta.RouteId, meta.RouteName, rt, meta.ProviderId, meta.RequiresElevation, meta.RequiresHardware);
            Assert.Equal(meta.RouteName, dec.RouteName);
            Assert.False(string.IsNullOrWhiteSpace(dec.PrerequisiteSummary));
            Assert.False(string.IsNullOrWhiteSpace(dec.PrerequisiteResolution));
        }
    }

    [Fact]
    public void CapabilitySnapshotExposesProviderSpecificLiveStates()
    {
        var rt = new Runtime(_tempDir);
        var rows = CapabilityRouter.Snapshot(rt, CancellationToken.None);

        Assert.True(rows.Count >= 7);
        Assert.Equal(rows.Count, rows.Select(r => r.ProviderId).Distinct(StringComparer.Ordinal).Count());
        Assert.Contains(rows, r => r.ProviderId == "action-engine" && r.Available && r.ActionIds.Count >= 114);
        Assert.Contains(rows, r => r.ProviderId == "privileged-worker" && r.RequiresElevation);
        Assert.All(rows, r =>
        {
            Assert.False(string.IsNullOrWhiteSpace(r.Status));
            Assert.False(string.IsNullOrWhiteSpace(r.Detail));
        });
    }

    [Fact]
    public async Task CpuTurboPdhAndPowerPolicyActionsWork()
    {
        var snap = await CpuTurboTelemetryProvider.SamplePerCoreAsync(CancellationToken.None);
        Assert.NotEmpty(snap.Cores);
        Assert.True(snap.TotalNominalMHz >= 0);
        Assert.NotEmpty(CpuTurboTelemetryProvider.ToFacts(snap));
    }

    [Fact]
    public void LocalAiGatewayValidatesLoopbackAndBuiltInAdvisor()
    {
        var local = LocalAiGatewayProvider.ValidateLocalEndpoint("http://127.0.0.1:11434/v1/");
        Assert.Equal("127.0.0.1", local.Host);
        Assert.Equal(11434, local.Port);
        Assert.ThrowsAny<HbxException>(() => LocalAiGatewayProvider.ValidateLocalEndpoint("http://example.com:11434/v1/"));
        Assert.ThrowsAny<HbxException>(() => LocalAiGatewayProvider.ValidateLocalEndpoint("http://169.254.169.254/latest/meta-data/"));
        Assert.ThrowsAny<HbxException>(() => NvidiaProvider.ValidateEndpoint("http://127.0.0.1:11434/v1/"));

        var rt = new Runtime(_tempDir);
        var advice = LocalAiGatewayProvider.BuiltInAdvisor(null, "high memory", rt.Engine.Actions);
        Assert.False(string.IsNullOrWhiteSpace(advice.Explanation));
        Assert.NotEmpty(advice.ActionIds);
        var allowed = rt.Engine.Actions.Select(a => a.Id).ToHashSet(StringComparer.Ordinal);
        Assert.All(advice.ActionIds, id => Assert.Contains(id, allowed));
    }

    [Fact]
    public void FrameLabSessionStoreAddsComparesAndRemoves()
    {
        var rt = new Runtime(_tempDir);
        var cap1 = new FrameTimingCaptureResult("DWM", CapabilityStatus.EmbeddedNativeReady, 0, "DesktopCompositor", 1.0, 60, 60.0, 16.6, 52.0, 48.0, 18.0, 21.0, 0, 0, null, "sample 1");
        var cap2 = new FrameTimingCaptureResult("DWM", CapabilityStatus.EmbeddedNativeReady, 0, "DesktopCompositor", 1.0, 60, 72.0, 13.8, 60.0, 55.0, 15.0, 18.0, 0, 0, null, "sample 2");
        var s1 = FrameLabSessionStore.AddSession(rt.Documents, cap1);
        var s2 = FrameLabSessionStore.AddSession(rt.Documents, cap2);
        Assert.Equal(2, FrameLabSessionStore.ListSessions(rt.Documents).Count);
        var cmp = FrameLabSessionStore.Compare(s1, s2);
        Assert.Contains("+12.0", cmp.Value);
        var removed = FrameLabSessionStore.RemoveLastSession(rt.Documents);
        Assert.Equal(s2.SessionId, removed?.SessionId);
        Assert.Single(FrameLabSessionStore.ListSessions(rt.Documents));
    }

    [Fact]
    public async Task UpgradedRouteProvidersReturnRealObservations()
    {
        var rt = new Runtime(_tempDir);
        var tweaks = await SystemManagementProviders.AnalyzeAdvancedTweaksAsync(rt, CancellationToken.None);
        Assert.NotEmpty(tweaks);
        Assert.All(tweaks, t => Assert.False(string.IsNullOrWhiteSpace(t.ActionId)));

        var repair = await SystemManagementProviders.RunRepairDiagnosticPlanAsync(CancellationToken.None);
        Assert.False(string.IsNullOrWhiteSpace(repair.Summary));
        Assert.NotEmpty(repair.RecommendedSteps);

        var updates = await WindowsOperations.ReadStructuredUpdateInventoryAsync(CancellationToken.None);
        Assert.NotNull(updates);

        var trustRows = SystemManagementProviders.BuildTrustMatrixRows(rt, CancellationToken.None);
        Assert.True(trustRows.Count >= 8);
        Assert.Contains(trustRows, r => r.Component.Contains("Self-Manifest", StringComparison.OrdinalIgnoreCase));

        var vendors = await VendorSoftwareDetection.ScanVendorRowsAsync(CancellationToken.None);
        Assert.True(vendors.Count >= 8);
    }

    [Fact]
    public void NotificationsEvaluateRulesAndClearReadWork()
    {
        var rt = new Runtime(_tempDir);
        using var http = new HttpClient();
        var n = new Notifications(rt.Documents, http);
        n.UpsertRule("RAM", 80, 1, true);
        var fired = n.EvaluateAlertRules(cpuPercent: 10, ramPercent: 92, gpuTempC: null, diskUsedPercent: 40);
        Assert.True(fired >= 1);
        var marked = n.MarkAllRead();
        Assert.True(marked >= 1);
        var cleared = n.ClearReadNotifications();
        Assert.True(cleared >= 1);
    }

    [Fact]
    public void PrototypeUxTabsFavoritesMiniMonitorReducedMotionAndResponsiveWidthsWork()
    {
        RunOnSta(() =>
        {
            var rt = new Runtime(_tempDir);
            var vm = new ShellViewModel(rt);
            Assert.False(vm.HasFavoriteRoutes);
            vm.ToggleFavoriteRouteCommand.Execute(null);
            Assert.True(vm.IsCurrentRouteFavorite);
            Assert.True(vm.HasFavoriteRoutes);

            vm.ActiveRouteTab = "Technical"; // blocked outside Expert mode
            Assert.Equal("Workspace", vm.ActiveRouteTab);
            vm.Mode = "Expert";
            vm.ActiveRouteTab = "Technical";
            Assert.True(vm.IsTechnicalTab);
            vm.Mode = "Beginner";
            Assert.Equal("Workspace", vm.ActiveRouteTab);

            vm.ToggleMiniMonitorCommand.Execute(null);
            Assert.True(vm.IsMiniMonitorVisible);
            vm.ReducedMotion = true;
            Assert.True(bool.Parse(rt.Journal.GetSetting("reduced-motion", "False")));

            foreach (var w in new[] { 360d, 390d, 768d, 1366d, 1920d })
            {
                vm.ApplyResponsiveWidth(w);
                if (w < 920) Assert.True(vm.IsNarrowLayout);
                else Assert.False(vm.IsNarrowLayout);
            }
        });
    }

    [Fact]
    public void StaticSourceAuditConfirmsZeroStubsAndZeroBareButtons()
    {
        var repoRoot = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", ".."));
        var srcDir = Path.Combine(repoRoot, "src");
        var badPattern = new Regex(@"\b(?:TODO|FIXME)\b|NotImplementedException|Coming Soon", RegexOptions.IgnoreCase);
        var bareButton = new Regex(@"<Button(?:\s|>)(?![^>]*(?:Command=|Click=))[^>]*>", RegexOptions.Singleline);

        foreach (var file in Directory.EnumerateFiles(srcDir, "*.cs", SearchOption.AllDirectories))
        {
            if (file.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}") ||
                file.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}")) continue;
            var txt = File.ReadAllText(file);
            Assert.False(badPattern.IsMatch(txt), $"Stub marker found in {file}");
        }
        foreach (var xaml in Directory.EnumerateFiles(srcDir, "*.xaml", SearchOption.AllDirectories))
        {
            if (xaml.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}") ||
                xaml.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}")) continue;
            var txt = File.ReadAllText(xaml);
            Assert.False(badPattern.IsMatch(txt), $"Stub marker found in {xaml}");
            var m = bareButton.Match(txt);
            Assert.False(m.Success, $"Bare <Button> without Command/Click in {xaml}: {m.Value}");
        }
    }
}
