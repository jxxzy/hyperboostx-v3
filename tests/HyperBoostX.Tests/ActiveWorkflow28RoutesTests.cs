using System.IO;
using HyperBoostX.App;
using HyperBoostX.Core;
using HyperBoostX.Windows;
using Xunit;

namespace HyperBoostX.Tests;

public sealed class ActiveWorkflow28RoutesTests : IDisposable
{
    private readonly string _tempRoot;

    public ActiveWorkflow28RoutesTests()
    {
        _tempRoot = Path.Combine(Path.GetTempPath(), "hbx-act28-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_tempRoot);
    }

    public void Dispose()
    {
        try { if (Directory.Exists(_tempRoot)) Directory.Delete(_tempRoot, true); } catch { }
    }

    [Fact]
    public async Task NewActiveActionsPreviewApplyVerifyAndRollback()
    {
        var rt = new Runtime(_tempRoot);
        var wf = rt.Workflow;

        // 1. AiProviderConfigAction (zero plaintext API key allowed, DPAPI/mode toggle + rollback)
        var aiPrev = await wf.PreviewAsync(new FeatureRequest("ai.provider.config.apply", "LocalLoopback|http://127.0.0.1:11434/v1/|True"), CancellationToken.None);
        Assert.NotEqual(aiPrev.Before, aiPrev.Desired);
        var aiApply = await wf.ApplyAsync(new FeatureRequest("ai.provider.config.apply", "LocalLoopback|http://127.0.0.1:11434/v1/|True", UserConsented: true), CancellationToken.None);
        Assert.Equal("Verified", aiApply.Status);
        var aiVer = await wf.VerifyAsync(aiApply.TransactionId, CancellationToken.None);
        Assert.True(aiVer.Verified);
        var aiRb = await wf.RollbackAsync(aiApply.TransactionId, CancellationToken.None);
        Assert.True(aiRb.RolledBack);

        // Reject plaintext API key in endpoint
        await Assert.ThrowsAsync<HbxException>(() =>
            wf.PreviewAsync(new FeatureRequest("ai.provider.config.apply", "ManagedProxy|https://example.com/nvapi-secret|False"), CancellationToken.None));

        // 2. HardwareInventorySnapshotAction (capture & rollback removes created file)
        var hwApply = await wf.ApplyAsync(new FeatureRequest("hardware.inventory.snapshot", "UnitTestHW", UserConsented: true), CancellationToken.None);
        Assert.Equal("Verified", hwApply.Status);
        Assert.Contains("1 snapshot available", HardwareInventorySnapshotAction.CompareLatestSnapshots(rt.Journal.Root));
        var hwRb = await wf.RollbackAsync(hwApply.TransactionId, CancellationToken.None);
        Assert.True(hwRb.RolledBack);

        // 3. RgbConflictPolicyAction (cooling exclusion enforced)
        await Assert.ThrowsAsync<HbxException>(() =>
            wf.PreviewAsync(new FeatureRequest("hardware.rgb.conflict_policy", "Auto|False|True"), CancellationToken.None));
        var rgbApply = await wf.ApplyAsync(new FeatureRequest("hardware.rgb.conflict_policy", "SignalRGB|True|False", UserConsented: true), CancellationToken.None);
        Assert.Equal("Verified", rgbApply.Status);
        Assert.True((await wf.RollbackAsync(rgbApply.TransactionId, CancellationToken.None)).RolledBack);

        // 4. LcdGuardPolicyAction
        var lcdApply = await wf.ApplyAsync(new FeatureRequest("lcd.guard.policy.apply", "75|256|False", UserConsented: true), CancellationToken.None);
        Assert.Equal("Verified", lcdApply.Status);
        Assert.True((await wf.RollbackAsync(lcdApply.TransactionId, CancellationToken.None)).RolledBack);

        // 5. WebcamPrivacyPolicyAction (never opens camera streams)
        await Assert.ThrowsAsync<HbxException>(() =>
            wf.PreviewAsync(new FeatureRequest("creator.webcam.privacy_policy", "ReadOnlyConsentCheck|False"), CancellationToken.None));
        var camApply = await wf.ApplyAsync(new FeatureRequest("creator.webcam.privacy_policy", "StrictPrivacyAudit|True", UserConsented: true), CancellationToken.None);
        Assert.Equal("Verified", camApply.Status);
        Assert.True((await wf.RollbackAsync(camApply.TransactionId, CancellationToken.None)).RolledBack);

        // 6. UpdateChannelPolicyAction (signed-manifest requirement cannot be disabled)
        await Assert.ThrowsAsync<HbxException>(() =>
            wf.PreviewAsync(new FeatureRequest("update.channel.policy.apply", "Stable|False"), CancellationToken.None));
        var updApply = await wf.ApplyAsync(new FeatureRequest("update.channel.policy.apply", "LocalAudit|True", UserConsented: true), CancellationToken.None);
        Assert.Equal("Verified", updApply.Status);
        Assert.True((await wf.RollbackAsync(updApply.TransactionId, CancellationToken.None)).RolledBack);

        // 7. HKCU-backed action contracts validate & reject unsafe targets cleanly (no host mutation in unit test)
        await Assert.ThrowsAsync<HbxException>(() => wf.PreviewAsync(new FeatureRequest("smart_scan.apply_recommended", "invalid_mode"), CancellationToken.None));
        await Assert.ThrowsAsync<HbxException>(() => wf.PreviewAsync(new FeatureRequest("score.optimize_profile", "invalid_mode"), CancellationToken.None));
        await Assert.ThrowsAsync<HbxException>(() => wf.PreviewAsync(new FeatureRequest("gaming.overlay.mitigate", "invalid_mode"), CancellationToken.None));
        await Assert.ThrowsAsync<HbxException>(() => wf.PreviewAsync(new FeatureRequest("hardware.msi.safe_preset", "overclock"), CancellationToken.None));
        await Assert.ThrowsAsync<HbxException>(() => wf.PreviewAsync(new FeatureRequest("security.safe_remediation.apply", "disable_defender"), CancellationToken.None));
    }

    [Fact]
    public void DeviceToggleProtectsCriticalClassesAndRequiresElevation()
    {
        var rt = new Runtime(_tempRoot);
        var elev = rt.CreateElevatedOnlyEngine();
        Assert.Contains(elev.Actions, a => a.Id == "device.pnp.toggle" && a.RequiresElevation);

        Assert.True(WindowsDeviceToggleAction.IsProtectedDevice(@"DISPLAY\NVDA\0001"));
        Assert.True(WindowsDeviceToggleAction.IsProtectedDevice(@"PCI\VEN_10DE&DEV_2203\0001"));
        Assert.True(WindowsDeviceToggleAction.IsProtectedDevice(@"SCSI\DISK&VEN_NVME\0001"));
        Assert.True(WindowsDeviceToggleAction.IsProtectedDevice(@"HID\VID_046D\0001"));
        Assert.True(WindowsDeviceToggleAction.IsProtectedDevice(@"ACPI\PNP0A08\0"));
        Assert.True(WindowsDeviceToggleAction.IsProtectedDevice(@"USB\ROOT_HUB30\4&1"));
        Assert.True(WindowsDeviceToggleAction.IsProtectedDevice(@"CUSTOM\ANY\1", "Net"));
        Assert.False(WindowsDeviceToggleAction.IsProtectedDevice(@"USB\VID_1234&PID_5678\DUMMY", "USBDevice"));

        var act = new WindowsDeviceToggleAction();
        Assert.Throws<HbxException>(() => act.Validate(@"DISPLAY\NVDA\0001|disable"));
        Assert.Throws<HbxException>(() => act.Validate(@"USB\VID_1234&PID_5678|format_c"));
    }

    [Fact]
    public void All73RoutesHaveActiveWorkflowClassAndNonPassiveCommands()
    {
        var meta = FeatureContractRegistry.RouteActionCoverageAll;
        Assert.Equal(73, meta.Count);
        Assert.Equal(64, meta.Count(m => m.ActiveWorkflowClass == ActiveWorkflowClass.ACTIVE_MUTATION_WORKFLOW));
        Assert.Equal(8, meta.Count(m => m.ActiveWorkflowClass == ActiveWorkflowClass.ACTIVE_DIAGNOSTIC_WORKFLOW));
        Assert.Equal(1, meta.Count(m => m.ActiveWorkflowClass == ActiveWorkflowClass.ACTIVE_HANDOFF_WORKFLOW));

        var vmType = typeof(ShellViewModel);
        var bannedPassive = new HashSet<string>(StringComparer.Ordinal) { "ScanCommand", "AboutCommand", "HelpCommand" };
        foreach (var m in meta)
        {
            Assert.False(string.IsNullOrWhiteSpace(m.PrimaryActionId), $"{m.RouteName} missing PrimaryActionId");
            Assert.False(string.IsNullOrWhiteSpace(m.PrimaryCommand), $"{m.RouteName} missing PrimaryCommand");
            Assert.DoesNotContain(m.PrimaryCommand, bannedPassive);
            Assert.NotNull(vmType.GetProperty(m.PrimaryCommand));
        }
    }

    [Fact]
    public void VirtualNetworkSensorFilterExcludesNdisAndWfpNoise()
    {
        var wfp = new HardwareSensorSample("Ethernet-WFP Native MAC Layer LightWeight Filter-0000", "Network", "Upload Speed", "Throughput", 10f, "B/s", "LibreHardwareMonitor");
        var qos = new HardwareSensorSample("Wi-Fi-QoS Packet Scheduler-0000", "Network", "Network Utilization", "Load", 0f, "%", "LibreHardwareMonitor");
        var dbg = new HardwareSensorSample("Ethernet (Kernel Debugger)", "Network", "Download Speed", "Throughput", 0f, "B/s", "LibreHardwareMonitor");
        var lac = new HardwareSensorSample("Local Area Connection* 8", "Network", "Data Uploaded", "Data", 0f, "GB", "LibreHardwareMonitor");
        var eth = new HardwareSensorSample("Ethernet", "Network", "Download Speed", "Throughput", 1250f, "B/s", "LibreHardwareMonitor");
        var gpu = new HardwareSensorSample("NVIDIA GeForce RTX 3090 Ti", "GpuNvidia", "GPU Core", "Temperature", 40f, "C", "LibreHardwareMonitor");

        Assert.True(ShellViewModel.IsVirtualNetworkFilterSensor(wfp));
        Assert.True(ShellViewModel.IsVirtualNetworkFilterSensor(qos));
        Assert.True(ShellViewModel.IsVirtualNetworkFilterSensor(dbg));
        Assert.True(ShellViewModel.IsVirtualNetworkFilterSensor(lac));
        Assert.False(ShellViewModel.IsVirtualNetworkFilterSensor(eth));
        Assert.False(ShellViewModel.IsVirtualNetworkFilterSensor(gpu));
    }

    [Fact]
    public async Task DashboardTelemetrySamplePopulatesGpuAndThermalProviders()
    {
        var thermal = await CpuTemperatureProvider.ReadAsync(CancellationToken.None);
        if (thermal.Available)
        {
            Assert.NotNull(thermal.Celsius);
            Assert.InRange(thermal.Celsius!.Value, 5.0, 125.0);
            if (!thermal.IsDirectCpuDie)
                Assert.Contains("ACPI", thermal.Source, StringComparison.OrdinalIgnoreCase);
            else
                Assert.Contains("CPU", thermal.Source, StringComparison.OrdinalIgnoreCase);
        }

        var vm = new ShellViewModel(new Runtime(_tempRoot));
        try
        {
            await vm.SampleOnceAsync(CancellationToken.None);
            Assert.EndsWith("%", vm.LiveCpu, StringComparison.Ordinal);
            Assert.Contains("GiB", vm.LiveMemory, StringComparison.Ordinal);
            Assert.EndsWith("%", vm.LiveStorageUsedDisplay, StringComparison.Ordinal);
            Assert.False(string.IsNullOrWhiteSpace(vm.LiveNetwork));

            if (NvidiaNvmlProvider.QuerySync().IsReady)
            {
                Assert.EndsWith("%", vm.LiveGpuValue, StringComparison.Ordinal);
                Assert.Contains("GB", vm.LiveVramDisplay, StringComparison.Ordinal);
                Assert.Contains("°C", vm.LiveGpuTempDisplay, StringComparison.Ordinal);
            }
        }
        finally
        {
            vm.StopTelemetry();
        }
    }
}
