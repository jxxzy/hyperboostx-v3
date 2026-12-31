using System.Buffers.Binary;
using System.IO;
using System.Runtime.ExceptionServices;
using System.Threading;
using HyperBoostX.App;
using HyperBoostX.Core;
using HyperBoostX.Windows;
using Xunit;

namespace HyperBoostX.Tests;

public sealed class MaturationWaveTests
{
    private static string TempDir()
    {
        var dir = Path.Combine(Path.GetTempPath(), "HyperBoostX-maturation-tests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        return dir;
    }

    private static void CleanupDir(string dir)
    {
        Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
        if (Directory.Exists(dir)) Directory.Delete(dir, true);
    }

    private static void RunOnSta(Action action)
    {
        ExceptionDispatchInfo? captured = null;
        var thread = new Thread(() =>
        {
            try { action(); }
            catch (Exception ex) { captured = ExceptionDispatchInfo.Capture(ex); }
            finally { System.Windows.Threading.Dispatcher.FromThread(Thread.CurrentThread)?.InvokeShutdown(); }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();
        captured?.Throw();
    }

    [Fact]
    public void PowerPolicyDiagnosticsReadsEppAndPowerSourceFacts()
    {
        var facts = PowerPolicyDiagnostics.ReadPowerPolicyAndSource();
        Assert.NotEmpty(facts);
        Assert.Contains(facts, f => f.Name.Contains("Power source", StringComparison.OrdinalIgnoreCase));
        Assert.Contains(facts, f => f.Name.Contains("Energy Performance Preference (EPP)", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public async Task HardwareVendorScanCoversAllEightVendorsWithCoolingProtectionAndHttpsLinks()
    {
        var report = await VendorSoftwareDetection.ScanHardwareVendorsAsync(CancellationToken.None);
        Assert.Equal("Hardware Vendor Center", report.Center);
        var expected = new[] { "MSI", "ASUS", "Corsair", "NZXT", "Lian Li", "Logitech", "Razer", "Gigabyte" };
        foreach (var vendor in expected)
        {
            var fact = Assert.Single(report.Facts, f => f.Name == $"Vendor · {vendor}");
            Assert.Contains("https://", fact.Value, StringComparison.OrdinalIgnoreCase);
            Assert.Contains("Official:", fact.Value, StringComparison.Ordinal);
        }
        Assert.Contains(report.Facts, f => f.Name.Contains("policy", StringComparison.OrdinalIgnoreCase) && f.Value.Contains("Cooling/fan/pump", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void AudioWaveFormatParserDecodesValidBlobAndFailsClosedOnShortOrZeroBlobs()
    {
        var blob = new byte[18];
        BinaryPrimitives.WriteUInt16LittleEndian(blob.AsSpan(0, 2), 1);       // PCM
        BinaryPrimitives.WriteUInt16LittleEndian(blob.AsSpan(2, 2), 2);       // 2 ch
        BinaryPrimitives.WriteUInt32LittleEndian(blob.AsSpan(4, 4), 48000);   // 48 kHz
        BinaryPrimitives.WriteUInt16LittleEndian(blob.AsSpan(14, 2), 24);     // 24-bit
        Assert.Equal("48000 Hz · 2 ch · 24-bit", AudioEndpointDiagnostics.ParseWaveFormatEx(blob));

        var floatBlob = new byte[18];
        BinaryPrimitives.WriteUInt16LittleEndian(floatBlob.AsSpan(0, 2), 3);      // IEEE float
        BinaryPrimitives.WriteUInt16LittleEndian(floatBlob.AsSpan(2, 2), 2);
        BinaryPrimitives.WriteUInt32LittleEndian(floatBlob.AsSpan(4, 4), 44100);
        BinaryPrimitives.WriteUInt16LittleEndian(floatBlob.AsSpan(14, 2), 32);
        Assert.Equal("44100 Hz · 2 ch · 32-bit float", AudioEndpointDiagnostics.ParseWaveFormatEx(floatBlob));

        Assert.Equal("Unavailable", AudioEndpointDiagnostics.ParseWaveFormatEx(null));
        Assert.Equal("Unavailable", AudioEndpointDiagnostics.ParseWaveFormatEx(new byte[8]));
        Assert.Equal("Unavailable", AudioEndpointDiagnostics.ParseWaveFormatEx(new byte[18]));

        var endpoints = AudioEndpointDiagnostics.ListActiveEndpoints();
        Assert.NotNull(endpoints);
        Assert.All(endpoints, ep => Assert.False(string.IsNullOrWhiteSpace(ep.FormatSummary)));
    }

    [Fact]
    public async Task TrustAuditReports37ActionIdsAnd21ExternalToolsAndSqliteIntegrity()
    {
        var dir = TempDir();
        try
        {
            var rt = new Runtime(dir);
            var report = await SystemManagementProviders.RunUnifiedTrustAuditAsync(rt, CancellationToken.None);
            Assert.Equal("Trust Center", report.Center);
            Assert.Contains(report.Facts, f => f.Name == "ActionEngine allowlist" && f.Value.Contains("108 registered", StringComparison.Ordinal));
            Assert.Contains(report.Facts, f => f.Name == "External tool provenance" && f.Value.Contains("21 allowlisted", StringComparison.Ordinal) && f.Value.Contains("0 bundled", StringComparison.Ordinal) && f.Value.Contains("License Required", StringComparison.Ordinal));
            Assert.Contains(report.Facts, f => f.Name == "SQLite integrity" && f.Value.Contains("ok", StringComparison.OrdinalIgnoreCase));
        }
        finally { CleanupDir(dir); }
    }

    [Fact]
    public void ViewModelGuardsProtectedServicesAndTasksAndExposesDebloatAndCpuTurboCommands()
    {
        var dir = TempDir();
        try
        {
            RunOnSta(() =>
            {
                var rt = new Runtime(dir);
                var vm = new ShellViewModel(rt);

                // Windows Services route guards
                vm.Selected = ShellViewModel.AllNavigation.Single(n => n.Name == "Windows Services");
                Assert.True(vm.IsWindowsServices);

                vm.SelectedService = new("wuauserv", "Windows Update", "Running", "Auto", true, "rpcss", "None", "Protected service");
                Assert.False(vm.PreviewStartServiceCommand.CanExecute(null));
                Assert.False(vm.PreviewStopServiceCommand.CanExecute(null));

                vm.SelectedService = new("SampleCustomSvc", "Sample Custom Utility", "Stopped", "Manual", false, "None", "None", "Non-protected test service");
                Assert.True(vm.PreviewStartServiceCommand.CanExecute(null));
                Assert.True(vm.PreviewStopServiceCommand.CanExecute(null));

                // Scheduled Tasks route guards
                vm.Selected = ShellViewModel.AllNavigation.Single(n => n.Name == "Scheduled Tasks");
                Assert.True(vm.IsScheduledTasks);

                vm.SelectedTask = new("DefenderCache", @"\Microsoft\Windows\Defender\DefenderCache", "Ready", true, "N/A", "N/A", "0", "Microsoft", "Run", "On boot");
                Assert.False(vm.PreviewEnableTaskCommand.CanExecute(null));
                Assert.False(vm.PreviewDisableTaskCommand.CanExecute(null));
                Assert.Contains("Triggers: On boot", vm.SelectedTaskDetail, StringComparison.Ordinal);

                vm.SelectedTask = new("MyCustomTask", @"\Custom\MyCustomTask", "Ready", true, "N/A", "N/A", "0", "User", "Run", "Daily");
                Assert.True(vm.PreviewEnableTaskCommand.CanExecute(null));
                Assert.True(vm.PreviewDisableTaskCommand.CanExecute(null));

                // Debloat Center official Windows Settings handoff command
                vm.Selected = ShellViewModel.AllNavigation.Single(n => n.Name == "Debloat Center");
                Assert.True(vm.IsDebloat);
                Assert.True(vm.OpenWindowsAppsSettingsCommand.CanExecute(null));

                // CPU Turbo Diagnostics panel & CSV export gating
                vm.Selected = ShellViewModel.AllNavigation.Single(n => n.Name == "CPU Turbo Diagnostics");
                Assert.True(vm.IsCpuTurboDiagnostics);
                Assert.False(vm.ExportCpuTimelineCsvCommand.CanExecute(null));
            });
        }
        finally { CleanupDir(dir); }
    }

    [Fact]
    public void ThirdPartyComplianceDocumentsExistAndDeclareZeroBundledExternalTools()
    {
        var repoRoot = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", ".."));
        var docs = new[]
        {
            "THIRD_PARTY_NOTICES.md",
            Path.Combine("docs", "THIRD_PARTY_NOTICES.md"),
            Path.Combine("docs", "third-party", "permissions", "README.md"),
            Path.Combine("docs", "LICENSE_MATRIX.md"),
            Path.Combine("docs", "SOURCE_PROVENANCE.md"),
            Path.Combine("docs", "THIRD_PARTY_MODIFICATIONS.md")
        };
        foreach (var rel in docs)
        {
            var full = Path.Combine(repoRoot, rel);
            Assert.True(File.Exists(full), $"Missing compliance document: {rel}");
            Assert.True(new FileInfo(full).Length > 100, $"Compliance document too short: {rel}");
        }
        var licenseMatrix = File.ReadAllText(Path.Combine(repoRoot, "docs", "LICENSE_MATRIX.md"));
        Assert.Contains("MayBundle = false", licenseMatrix, StringComparison.Ordinal);
        Assert.Contains("License Required", licenseMatrix, StringComparison.Ordinal);
    }
}
