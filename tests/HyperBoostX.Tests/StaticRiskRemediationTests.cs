using System.IO;
using System.Text.Json;
using System.Text.RegularExpressions;
using HyperBoostX.App;
using HyperBoostX.Core;
using HyperBoostX.Windows;
using Xunit;

namespace HyperBoostX.Tests;

[Collection("WpfSta")]
public sealed class StaticRiskRemediationTests(WpfApplicationFixture wpf)
{
    private static string TempDir()
    {
        var dir = Path.Combine(Path.GetTempPath(), "HyperBoostX-static-risk", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        return dir;
    }

    private static void CleanupDir(string dir)
    {
        Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
        if (Directory.Exists(dir)) Directory.Delete(dir, true);
    }

    private static string RepoRoot =>
        Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", ".."));

    [Fact] // AUD-124
    public void DashboardScoreFailureSetsExplicitUnavailableStateAndDiagnosticEvidence()
    {
        wpf.Invoke(() =>
        {
            var dir = TempDir();
            try
            {
                var vm = new ShellViewModel(new Runtime(dir));
                vm.ApplyDashboardScoreFailure(new InvalidDataException("Synthetic WMI failure in C:\\Users\\owner\\secret"));
                Assert.Equal(vm.Localization["Unavailable"], vm.LiveScoreDisplay);
                Assert.Equal(vm.Localization["Limited"], vm.LiveScoreSubtitle);
                Assert.False(string.IsNullOrWhiteSpace(vm.DashboardScoreDiagnostic));
                Assert.Contains("HBX-SCORE-FAIL", vm.DashboardScoreDiagnostic, StringComparison.Ordinal);
                Assert.DoesNotContain("owner", vm.DashboardScoreDiagnostic, StringComparison.OrdinalIgnoreCase);
            }
            finally { CleanupDir(dir); }
        }, TimeSpan.FromSeconds(30));
    }

    [Fact] // AUD-125 & AUD-126
    public void ShellViewModelHasZeroAsyncVoidAndSupervisesRunAsyncFaults()
    {
        var shellAsyncVoid = typeof(ShellViewModel)
            .GetMethods(System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Static)
            .Where(m => m.ReturnType == typeof(void) && m.GetCustomAttributes(typeof(System.Runtime.CompilerServices.AsyncStateMachineAttribute), false).Length > 0)
            .Select(m => m.Name)
            .ToArray();
        Assert.Empty(shellAsyncVoid);

        wpf.Invoke(() =>
        {
            var dir = TempDir();
            try
            {
                var vm = new ShellViewModel(new Runtime(dir));
                vm.RunAsync(_ => throw new InvalidOperationException("HBX-TEST-FAULT: simulated command failure")).GetAwaiter().GetResult();
                Assert.Contains("HBX-TEST-FAULT", vm.Status, StringComparison.Ordinal);
            }
            finally { CleanupDir(dir); }
        }, TimeSpan.FromSeconds(30));
    }

    [Fact] // AUD-127
    public void AutomationEvaluationHasReentrancyGateCancellationAndZeroIdleTimers()
    {
        wpf.Invoke(() =>
        {
            var dir = TempDir();
            try
            {
                var vm = new ShellViewModel(new Runtime(dir));
                // Idle startup: zero automation or telemetry timers active
                Assert.False(vm.IsAutomationTimerActive);
                Assert.Equal(0, vm.ActiveBackgroundTimerCount);

                // Concurrent automation ticks cannot overlap (pump Dispatcher frames so STA continuations resume cleanly)
                var inside = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
                var release = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
                var first = vm.EvaluateAutomationGuardedAsync(async token =>
                {
                    inside.TrySetResult(true);
                    await release.Task.WaitAsync(token).ConfigureAwait(false);
                });
                while (!inside.Task.IsCompleted)
                    System.Windows.Threading.Dispatcher.CurrentDispatcher.Invoke(() => { }, System.Windows.Threading.DispatcherPriority.Background);
                var second = vm.EvaluateAutomationGuardedAsync(_ => Task.CompletedTask).ConfigureAwait(false).GetAwaiter().GetResult();
                Assert.False(second);
                release.TrySetResult(true);
                var frame = new System.Windows.Threading.DispatcherFrame();
                first.ContinueWith(_ => frame.Continue = false, TaskScheduler.Default);
                System.Windows.Threading.Dispatcher.PushFrame(frame);
                Assert.True(first.GetAwaiter().GetResult());
            }
            finally { CleanupDir(dir); }
        }, TimeSpan.FromSeconds(30));
    }

    [Fact] // AUD-128
    public void AudioMidiProviderReportsExplicitFactsWithoutSwallowingExceptions()
    {
        var result = AudioMidiProvider.EnumerateSync(CancellationToken.None);
        Assert.NotNull(result.Data);
        Assert.Contains(result.Facts, f => f.Name.StartsWith("WASAPI render endpoints", StringComparison.Ordinal));
        Assert.Contains(result.Facts, f => f.Name.StartsWith("ASIO drivers", StringComparison.Ordinal));
        Assert.Contains(result.Facts, f => f.Name.StartsWith("MIDI controllers", StringComparison.Ordinal));

        var src = File.ReadAllText(Path.Combine(RepoRoot, "src", "HyperBoostX.Windows", "AudioMidiAndDjProviders.cs"));
        Assert.DoesNotMatch(@"catch\s*\{\s*\}", src);
    }

    [Fact] // AUD-129
    public async Task PrivilegedWorkerClientVerifiesCleanShutdownAndExposesDiagnostics()
    {
        var dir = TempDir();
        try
        {
            var rt = new Runtime(dir);
            var workerExe = Path.Combine(AppContext.BaseDirectory, "HyperBoostX.Worker.exe");
            Assert.True(File.Exists(workerExe), "Worker binary missing in test output.");

            await using var client = await PrivilegedWorkerClient.StartAsync(
                workerExe,
                requestElevation: false,
                WorkerTrustPolicy.SameElevation(),
                CancellationToken.None);
            var health = await client.SendAsync("worker.health", "", "{}", CancellationToken.None);
            Assert.True(health.Success);
            await client.DisposeAsync();
            Assert.True(client.CleanShutdownVerified);
            Assert.Null(client.LastShutdownDiagnostic);

            var clientSrc = File.ReadAllText(Path.Combine(RepoRoot, "src", "HyperBoostX.Windows", "PrivilegedWorkerClient.cs"));
            Assert.DoesNotMatch(@"catch\s*\{\s*\}", clientSrc);
        }
        finally { CleanupDir(dir); }
    }

    [Fact] // AUD-130
    public void AppCrashLoggerActivatesFallbackChannelWhenPrimaryLogIsLockedOrReadOnly()
    {
        var dir = TempDir();
        try
        {
            var logPath = Path.Combine(dir, "application.log");
            using var lockStream = new FileStream(logPath, FileMode.Create, FileAccess.ReadWrite, FileShare.None);
            var wrotePrimary = HyperBoostX.App.App.WriteCrashLog(dir, new InvalidOperationException("HBX-CRASH-FALLBACK-TEST"), out var fallbackPath);
            Assert.False(wrotePrimary);
            Assert.True(HyperBoostX.App.App.CrashLogFallbackUsed);
            Assert.False(string.IsNullOrWhiteSpace(HyperBoostX.App.App.LastCrashLogError));
            Assert.False(string.IsNullOrWhiteSpace(fallbackPath));
            Assert.True(File.Exists(fallbackPath!));
            Assert.Contains("HBX-CRASH-FALLBACK-TEST", File.ReadAllText(fallbackPath!));
        }
        finally { CleanupDir(dir); }
    }

    [Fact] // AUD-131
    public void MainWindowXamlContainsZeroUnlocalizedProseAndAllSixPacksHaveFullKeyAndFormatParity()
    {
        var xamlPath = Path.Combine(RepoRoot, "src", "HyperBoostX.App", "MainWindow.xaml");
        var xaml = File.ReadAllText(xamlPath);
        var allowedInvariants = new HashSet<string>(StringComparer.Ordinal)
        {
            "· · ·", "☰", "HyperBoost", "X", " V3", "by NEXORAID",
            "◉", "?", "NEXORAID / SYSTEM LAB", "GlobalMemoryStatusEx", "%", "✕"
        };
        var matches = Regex.Matches(xaml, @"\b(?:Text|Content|Header)=""([^""{][^""]*)""");
        var unlocalized = matches
            .Select(m => m.Groups[1].Value)
            .Where(v => !allowedInvariants.Contains(v))
            .ToArray();
        Assert.Empty(unlocalized);

        var locDir = Path.Combine(RepoRoot, "src", "HyperBoostX.App", "Assets", "Localization");
        var files = Directory.GetFiles(locDir, "*.json").OrderBy(f => f).ToArray();
        Assert.Equal(6, files.Length);

        var packs = files.ToDictionary(
            f => Path.GetFileNameWithoutExtension(f),
            f => JsonSerializer.Deserialize<Dictionary<string, string>>(File.ReadAllText(f))!);
        var baseKeys = packs["en-US"].Keys.ToHashSet(StringComparer.Ordinal);
        foreach (var (lang, dict) in packs)
        {
            Assert.Equal(baseKeys.Count, dict.Count);
            Assert.Empty(baseKeys.Except(dict.Keys, StringComparer.Ordinal));
            Assert.Empty(dict.Keys.Except(baseKeys, StringComparer.Ordinal));
            foreach (var (k, v) in dict)
            {
                Assert.False(string.IsNullOrWhiteSpace(v), $"Empty value for key {k} in {lang}");
                // Validate format placeholders match en-US
                var expectedPlaceholders = Regex.Matches(packs["en-US"][k], @"\{\d+\}").Select(m => m.Value).OrderBy(x => x).ToArray();
                var actualPlaceholders = Regex.Matches(v, @"\{\d+\}").Select(m => m.Value).OrderBy(x => x).ToArray();
                Assert.Equal(expectedPlaceholders, actualPlaceholders);
            }
        }

        string[] localizedSampleKeys =
        [
            "PrimaryPreview", "PrimaryApply", "PrimaryVerify", "PrimaryRollback",
            "BadgeReversibleAction", "BadgeReadOnly", "ColTool",
            "AddNotificationRule", "HardwareVendorPanelTitle", "DriverHealthAudit"
        ];
        foreach (var lang in new[] { "es-ES", "pt-BR", "ja-JP", "zh-CN" })
        {
            foreach (var key in localizedSampleKeys)
            {
                Assert.NotEqual(packs["en-US"][key], packs[lang][key]);
            }
        }
    }

    [Fact]
    public void AllSixRouteLocalizationPacksCover73Routes14GroupsAndAllSubfeaturesNatively()
    {
        var routesDir = Path.Combine(RepoRoot, "src", "HyperBoostX.App", "Assets", "Localization", "Routes");
        var files = Directory.GetFiles(routesDir, "routes-*.json").OrderBy(f => f).ToArray();
        Assert.Equal(6, files.Length);

        var packs = files.ToDictionary(
            f => Path.GetFileNameWithoutExtension(f)["routes-".Length..],
            f => JsonSerializer.Deserialize<RouteLocalizationPack>(File.ReadAllText(f))!);
        var en = packs["en-US"];
        Assert.Equal(14, en.Groups.Count);
        Assert.Equal(73, en.Routes.Count);
        Assert.True(en.Features.Count >= 300);

        foreach (var (lang, pack) in packs)
        {
            Assert.Equal(en.Groups.Count, pack.Groups.Count);
            Assert.Equal(en.Routes.Count, pack.Routes.Count);
            Assert.Equal(en.Features.Count, pack.Features.Count);
            Assert.All(pack.Groups, kv => Assert.False(string.IsNullOrWhiteSpace(kv.Value), $"Empty group {kv.Key} in {lang}"));
            Assert.All(pack.Features, kv => Assert.False(string.IsNullOrWhiteSpace(kv.Value), $"Empty feature {kv.Key} in {lang}"));
            foreach (var (rName, enEntry) in en.Routes)
            {
                Assert.True(pack.Routes.TryGetValue(rName, out var entry), $"Missing route {rName} in {lang}");
                Assert.False(string.IsNullOrWhiteSpace(entry!.Title), $"Empty title {rName} in {lang}");
                Assert.False(string.IsNullOrWhiteSpace(entry.Description), $"Empty description {rName} in {lang}");
                Assert.False(string.IsNullOrWhiteSpace(entry.Detail), $"Empty detail {rName} in {lang}");
                if (lang != "en-US")
                {
                    Assert.NotEqual(enEntry.Description, entry.Description);
                    Assert.NotEqual(enEntry.Detail, entry.Detail);
                }
            }
        }
    }
}
