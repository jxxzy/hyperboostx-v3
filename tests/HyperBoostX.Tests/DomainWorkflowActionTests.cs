using System.IO;
using HyperBoostX.Core;
using HyperBoostX.Windows;
using Xunit;

namespace HyperBoostX.Tests;

public sealed class DomainWorkflowActionTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "hbx-domain-action-" + Guid.NewGuid().ToString("N"));

    public DomainWorkflowActionTests() => Directory.CreateDirectory(_root);

    public void Dispose()
    {
        Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
        try { if (Directory.Exists(_root)) Directory.Delete(_root, true); } catch { }
    }

    [Fact]
    public async Task ReportComparisonEvidenceUsesFullLifecycleAndRollsBackEvidence()
    {
        var runtime = new Runtime(_root);
        var preview = await runtime.Workflow.PreviewAsync(new FeatureRequest("report.before_after.compare", ""), CancellationToken.None);
        var applied = await runtime.Workflow.ApplyAsync(new FeatureRequest("report.before_after.compare", "", UserConsented: true), CancellationToken.None);

        Assert.Equal("Verified", applied.Status);
        Assert.NotEmpty(runtime.Journal.Reports());

        var rolledBack = await runtime.Workflow.RollbackAsync(applied.TransactionId, CancellationToken.None);
        Assert.Equal("RolledBack", rolledBack.Status);
        Assert.Empty(runtime.Journal.Reports());
        Assert.NotEqual(preview.Before, applied.Observed);
    }

    [Fact]
    public async Task EvidenceActionRejectsCustomMutationTarget()
    {
        var runtime = new Runtime(_root);
        var error = await Assert.ThrowsAsync<HbxException>(() =>
            runtime.Workflow.PreviewAsync(new FeatureRequest("network.diagnostics.scan", "cmd.exe /c whoami"), CancellationToken.None));

        Assert.StartsWith("HBX-EVIDENCE-0001", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task TamperedEvidenceFailsReadBackInsteadOfReportingSuccess()
    {
        var journal = new Journal(_root, new WindowsProtector());
        var action = new DiagnosticEvidenceAction(journal,
            new ActionInfo("fixture.evidence.scan", "Fixture evidence", "Fixture", "Fixture-only diagnostic evidence.",
                "Local fixture", "Low", "Immediate", "Test fixture"),
            _ => Task.FromResult(new DiagnosticReport("Fixture", DateTimeOffset.UtcNow,
                [new Fact("Measured", "1", "Fixture")], [])));
        var before = await action.ReadAsync("", CancellationToken.None);
        await action.WriteAsync("", action.Desired("", before), CancellationToken.None);
        var root = Path.Combine(_root, "RouteActionEvidence");
        var path = Directory.EnumerateFiles(root, "*.json", SearchOption.AllDirectories).Single();
        File.AppendAllText(path, "tampered");

        var error = await Assert.ThrowsAsync<HbxException>(() => action.ReadAsync("", CancellationToken.None));
        Assert.StartsWith("HBX-EVIDENCE-0005", error.Message, StringComparison.Ordinal);
        Assert.True(File.Exists(path));
    }

    [Fact]
    public async Task AiDelegationRejectsUnregisteredAndElevatedTargets()
    {
        var runtime = new Runtime(_root);

        var unknown = await Assert.ThrowsAsync<HbxException>(() =>
            runtime.Workflow.PreviewAsync(new FeatureRequest("ai.recommendation.apply_selected", "not.registered::"), CancellationToken.None));
        Assert.StartsWith("HBX-AI-ACTION-0004", unknown.Message, StringComparison.Ordinal);

        var elevated = await Assert.ThrowsAsync<HbxException>(() =>
            runtime.Workflow.PreviewAsync(new FeatureRequest("ai.recommendation.apply_selected", "windows.service.start::Spooler"), CancellationToken.None));
        Assert.StartsWith("HBX-AI-ACTION-0005", elevated.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task GpuPolicyAliasPreservesRealProviderValidationErrors()
    {
        var runtime = new Runtime(_root);
        var error = await Assert.ThrowsAsync<HbxException>(() =>
            runtime.Workflow.PreviewAsync(new FeatureRequest("gpu.performance.policy.apply", Path.Combine(_root, "missing.exe") + "|HighPerformance"), CancellationToken.None));

        Assert.StartsWith("HBX-GPU-PREF-0005", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task VendorProfileStateReadbackCanBeRestored()
    {
        var action = new VendorProfileAction(new Journal(_root, new WindowsProtector()));
        var before = await action.ReadAsync("NVIDIA|Performance", CancellationToken.None);
        var desired = action.Desired("NVIDIA|Performance", before);
        await action.WriteAsync("NVIDIA|Performance", desired, CancellationToken.None);
        var applied = await action.ReadAsync("NVIDIA|Performance", CancellationToken.None);
        Assert.Equal("Performance", applied.Value);

        await action.WriteAsync("NVIDIA|Performance", before, CancellationToken.None);
        var restored = await action.ReadAsync("NVIDIA|Performance", CancellationToken.None);
        Assert.Equal(before, restored);
    }
}
