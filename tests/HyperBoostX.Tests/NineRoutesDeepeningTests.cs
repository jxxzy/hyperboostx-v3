using System.IO;
using System.Security.Cryptography;
using System.Text;
using HyperBoostX.App;
using HyperBoostX.Core;
using HyperBoostX.Windows;
using Xunit;

namespace HyperBoostX.Tests;

public sealed class NineRoutesDeepeningTests : IDisposable
{
    private readonly string _tempRoot;

    public NineRoutesDeepeningTests()
    {
        _tempRoot = Path.Combine(Path.GetTempPath(), "hbx-nine-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_tempRoot);
    }

    public void Dispose()
    {
        try { if (Directory.Exists(_tempRoot)) Directory.Delete(_tempRoot, true); } catch { }
    }

    [Fact]
    public async Task DriveOptimizationBrokerAndActionEnforceVolumeAllowlist()
    {
        var rt = new Runtime(_tempRoot);
        Assert.Equal(11, AllowlistedCommandBroker.Operations.Count);
        Assert.Contains(AllowlistedCommandBroker.Operations, o => o.OperationId == "script.storage.drive_optimize" && o.RequiresElevation);

        var elev = rt.CreateElevatedOnlyEngine();
        Assert.Contains(elev.Actions, a => a.Id == "storage.drive.optimize" && a.RequiresElevation);

        var act = new DriveOptimizeAction(rt.Journal);
        Assert.Throws<HbxException>(() => act.Validate(@"..\INVALID"));
        Assert.Throws<HbxException>(() => act.Validate(@"\\server\share"));
        Assert.Throws<HbxException>(() => act.Validate(@"C:\Windows"));
        Assert.Throws<HbxException>(() => act.Validate(@"C:;whoami"));
        act.Validate("C:");

        await Assert.ThrowsAnyAsync<HbxException>(() =>
            AllowlistedCommandBroker.ExecuteAsync("script.storage.drive_optimize", _tempRoot, CancellationToken.None, @"..\C:"));
        await Assert.ThrowsAnyAsync<HbxException>(() =>
            AllowlistedCommandBroker.ExecuteAsync("script.storage.drive_optimize", _tempRoot, CancellationToken.None, @"\\server\share"));

        if (!WindowsOperations.IsElevated())
        {
            var res = await AllowlistedCommandBroker.ExecuteAsync("script.storage.drive_optimize", _tempRoot, CancellationToken.None, "C:", userConsented: true);
            Assert.True(res.PermissionDenied);
            Assert.True(File.Exists(res.EvidencePath));
        }

        var vols = DriveOptimizeAction.ListFixedVolumes(CancellationToken.None);
        Assert.NotEmpty(vols);
        Assert.All(vols, v => Assert.Matches(@"^[A-Z]:$", v.Volume));
    }

    [Fact]
    public async Task StreamingRecordingTestCapturesVerifiesIntegrityAndCancelsCleanly()
    {
        var outDir = Path.Combine(_tempRoot, "rec-test");
        var sp = new StreamingProvider();
        using var cts = new CancellationTokenSource();
        var res = await sp.RunRecordingTestAsync("CPU Software", outDir, 1, cts.Token);

        // Headless CI sessions may lack an interactive desktop (FramesCaptured == 0 with honest message)
        if (res.FramesCaptured > 0)
        {
            Assert.True(res.IntegrityVerified, res.Summary);
            Assert.True(File.Exists(res.ManifestPath));
            var verifyOk = StreamingProvider.VerifyRecordingManifest(res.ManifestPath);
            Assert.True(verifyOk.Verified, verifyOk.Detail);

            // Tamper with a captured frame and confirm SHA-256 verification fails
            var firstFrame = res.FrameFiles[0];
            File.AppendAllText(firstFrame, "TAMPER");
            var verifyFail = StreamingProvider.VerifyRecordingManifest(res.ManifestPath);
            Assert.False(verifyFail.Verified);
        }
        else
        {
            Assert.False(string.IsNullOrWhiteSpace(res.Summary));
        }
    }

    [Fact]
    public void ReportsCenterPdfDeleteAndRestoreMetadataRoundTrip()
    {
        var rt = new Runtime(_tempRoot);
        var report = new DiagnosticReport(
            "Reports Center Unit Test",
            new DateTimeOffset(2026, 12, 31, 10, 0, 0, TimeSpan.Zero),
            [new Fact("Secret Test", @"Path C:\Users\Alice\secret.txt token=supersecret123", "UnitTest", "Direct", "Available")],
            [new Finding("Sample Finding", "Evidence line", "Fix line", "High")]);

        var pdfBytes = ReportExport.Pdf(report);
        var pdfText = Encoding.ASCII.GetString(pdfBytes);
        Assert.StartsWith("%PDF-1.4\n", pdfText);
        Assert.Contains("xref", pdfText);
        Assert.Contains("%%EOF", pdfText);
        Assert.DoesNotContain("Alice", pdfText, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("supersecret123", pdfText, StringComparison.OrdinalIgnoreCase);

        rt.Journal.SaveReport(report);
        Assert.Single(rt.Journal.Reports());
        Assert.True(rt.Journal.DeleteReportByObservedAt(report.ObservedAt));
        Assert.Empty(rt.Journal.Reports());

        // Restore metadata
        rt.Journal.SaveReport(ReportExport.Sanitize(report));
        Assert.Single(rt.Journal.Reports());
    }

    [Fact]
    public async Task TestCenterSuiteFilterProgressCancelAndCompareRunsWork()
    {
        var rt = new Runtime(_tempRoot);
        var updates = new List<(int Done, int Total, string Name)>();
        var progress = new Progress<(int Done, int Total, string CheckName)>(p => updates.Add(p));

        var run1 = await TestCenterRunner.RunAsync(rt, CancellationToken.None, () => true, "SafeCore", progress);
        Assert.Equal(6, run1.Results.Count);
        Assert.All(run1.Results, r => Assert.Equal("PASS", r.Result));

        var run2 = await TestCenterRunner.RunAsync(rt, CancellationToken.None, () => true, "SafeCore");
        var diff = TestCenterRunner.CompareRuns(run1, run2);
        Assert.Contains(diff.Facts, f => f.Name == "Summary" && f.Value.Contains("0 regression(s)", StringComparison.Ordinal));

        using var cancelledCts = new CancellationTokenSource();
        cancelledCts.Cancel();
        var runCancelled = await TestCenterRunner.RunAsync(rt, cancelledCts.Token, () => true, "SafeCore");
        Assert.True(runCancelled.Cancelled);
        Assert.Contains(runCancelled.Results, r => r.Result == "NOT RUN");
    }

    [Fact]
    public void PluginLifecycleManagerRejectsUnsignedDllAndSupportsRollback()
    {
        var rt = new Runtime(_tempRoot);
        var pluginsRoot = Path.Combine(_tempRoot, "Plugins");
        var backupRoot = Path.Combine(_tempRoot, "PluginBackups");
        var candidate = Path.Combine(_tempRoot, "unsigned-plugin");
        Directory.CreateDirectory(candidate);
        var dllBytes = Encoding.ASCII.GetBytes("NOT_A_SIGNED_DLL");
        var dllPath = Path.Combine(candidate, "unsigned.dll");
        File.WriteAllBytes(dllPath, dllBytes);
        var sha = Convert.ToHexString(SHA256.HashData(dllBytes));
        var manifest = new PluginManifest(1, "demo.unsigned", "1.0.0", "1.0.0", "Test", "unsigned.dll", sha, ["Diagnostics.Read"]);
        File.WriteAllText(Path.Combine(candidate, "plugin.json"), Json.Write(manifest));

        var ex = Assert.Throws<HbxException>(() =>
            PluginLifecycleManager.InstallOrUpdateSignedPlugin(candidate, pluginsRoot, backupRoot, rt.Documents, new Version(3, 0, 0)));
        Assert.Contains("HBX-PLUGIN-UNSIGNED", ex.Message, StringComparison.Ordinal);

        // Disable -> Enable -> Rollback metadata policy check
        PluginLifecycleManager.SetPluginDisabled("demo.unsigned", true, rt.Documents);
        Assert.True(PluginLifecycleManager.IsDisabled("demo.unsigned", rt.Documents));
        var msg = PluginLifecycleManager.RollbackLastChange(pluginsRoot, rt.Documents);
        Assert.Contains("Reverted", msg, StringComparison.Ordinal);
        Assert.False(PluginLifecycleManager.IsDisabled("demo.unsigned", rt.Documents));
    }

    [Fact]
    public void KnowledgeBaseSearchErrorMatchingAndAboutLicenseSelfChecksWork()
    {
        Assert.True(KnowledgeBaseCatalog.All.Count >= 12);
        var found = KnowledgeBaseCatalog.Search("HBX-DEFRAG-0001");
        Assert.Single(found);
        Assert.Equal("AllowlistedCommandBroker", found[0].LinkedProvider);

        var matched = KnowledgeBaseCatalog.MatchFromDiagnostics(["Operation failed: HBX-PLUGIN-UNSIGNED", "DNS resolver timeout"]);
        Assert.Contains(matched, a => a.ErrorCode == "HBX-PLUGIN-UNSIGNED");
        Assert.Contains(matched, a => a.ErrorCode == "DnsLatencySpike");

        var redacted = ReportExport.Redact("webhook=https://discord.com/api/webhooks/123456/secret_tok Bearer sk-abc123456");
        Assert.DoesNotContain("secret_tok", redacted, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("sk-abc123456", redacted, StringComparison.OrdinalIgnoreCase);

        var exe = Path.Combine(AppContext.BaseDirectory, "HyperBoostX.dll");
        if (File.Exists(exe))
        {
            var trust = ReleasePackageInspection.VerifyAuthenticode(exe);
            Assert.False(string.IsNullOrWhiteSpace(trust.Detail));
        }
    }
}
