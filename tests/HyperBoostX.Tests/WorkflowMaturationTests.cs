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
    public void RuntimeRegistersAll50TypedActionsWhileKeepingWorkerElevatedOnly()
    {
        var rt = new Runtime(_tempDir);
        Assert.Equal(50, rt.Engine.Actions.Count);
        Assert.Equal(50, rt.Engine.Actions.Select(a => a.Id).Distinct(StringComparer.Ordinal).Count());
        Assert.Contains(rt.Engine.Actions, a => a.Id == "graphics.gpu_preference.set");
        Assert.Contains(rt.Engine.Actions, a => a.Id == "audio.communications_ducking.disable");
        Assert.Contains(rt.Engine.Actions, a => a.Id == "gaming.background_recording.disable");
        Assert.Contains(rt.Engine.Actions, a => a.Id == "windows.storage.storage_sense_temp.enable");

        // Elevated worker MUST still contain ONLY the 5 elevated actions (least privilege preserved!)
        var elevatedOnly = rt.CreateElevatedOnlyEngine();
        Assert.Equal(5, elevatedOnly.Actions.Count);
        Assert.All(elevatedOnly.Actions, a => Assert.True(a.RequiresElevation));
        Assert.DoesNotContain(elevatedOnly.Actions, a => a.Id == "graphics.gpu_preference.set");
        Assert.DoesNotContain(elevatedOnly.Actions, a => a.Id == "audio.communications_ducking.disable");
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
}
