using System.IO;
using System.Reflection;
using System.Runtime.ExceptionServices;
using System.Threading;
using HyperBoostX.App;
using HyperBoostX.Core;
using HyperBoostX.Windows;
using Xunit;

namespace HyperBoostX.Tests;

public sealed class FeatureContractRegistryTests
{
    private static string TempDir()
    {
        var dir = Path.Combine(Path.GetTempPath(), "HyperBoostX-contract-tests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        return dir;
    }

    private static void CleanupDir(string dir)
    {
        Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
        if (Directory.Exists(dir)) Directory.Delete(dir, true);
    }

    [Fact]
    public void RegistryCoversAll444NavigationItemsWithConcreteProvidersCommandsHandlersAndValidActionIds()
    {
        var dir = TempDir();
        try
        {
            var rt = new Runtime(dir);
            var validActionIds = rt.Engine.Actions.Select(a => a.Id).ToHashSet(StringComparer.Ordinal);
            Assert.Equal(114, validActionIds.Count);

            var contracts = FeatureContractRegistry.All;
            Assert.Equal(73, contracts.Count);
            Assert.Equal(73, contracts.Count(c => c.Support == FeatureSupport.Implemented));
            Assert.Equal(0, contracts.Count(c => c.Support == FeatureSupport.Limited));
            Assert.Equal(0, contracts.Count(c => c.Support == FeatureSupport.Unsupported));

            var allSubfeatures = contracts.SelectMany(c => c.Subfeatures).ToArray();
            Assert.Equal(371, allSubfeatures.Length);
            Assert.Equal(444, contracts.Count + allSubfeatures.Length);
            Assert.Equal(allSubfeatures.Length, allSubfeatures.Select(s => s.Id).Distinct(StringComparer.Ordinal).Count());

            var vmProperties = typeof(ShellViewModel)
                .GetProperties(BindingFlags.Public | BindingFlags.Instance)
                .Select(p => p.Name)
                .ToHashSet(StringComparer.Ordinal);

            var genericRenderOnly = new HashSet<string>(StringComparer.Ordinal)
            {
                "RenderTests.AllPagesRenderWithoutBindingErrors",
                "ShellTests.EveryNavigationPageHasItsExpectedCommands"
            };

            // Reflection index of ALL real [Fact]/[Theory] methods in HyperBoostX.Tests so no phantom TestId can slip through
            var realTestMethods = typeof(FeatureContractRegistryTests).Assembly
                .GetTypes()
                .Where(t => t.IsClass && t.Namespace == "HyperBoostX.Tests")
                .SelectMany(t => t.GetMethods(BindingFlags.Public | BindingFlags.Instance | BindingFlags.Static)
                    .Where(m => m.GetCustomAttributes(typeof(FactAttribute), inherit: true).Length > 0)
                    .Select(m => $"{t.Name}.{m.Name}"))
                .ToHashSet(StringComparer.Ordinal);
            Assert.True(realTestMethods.Count >= 100, $"Expected >=100 real xUnit test methods, found {realTestMethods.Count}");

            foreach (var contract in contracts)
            {
                foreach (var sub in contract.Subfeatures)
                {
                    Assert.False(string.IsNullOrWhiteSpace(sub.Provider), $"Missing provider on {sub.Id}");
                    Assert.False(string.IsNullOrWhiteSpace(sub.Command), $"Missing command on {sub.Id}");
                    Assert.False(string.IsNullOrWhiteSpace(sub.Handler), $"Missing handler on {sub.Id}");
                    Assert.False(string.IsNullOrWhiteSpace(sub.Verification), $"Missing verification on {sub.Id}");
                    Assert.False(string.IsNullOrWhiteSpace(sub.Recovery), $"Missing recovery on {sub.Id}");
                    Assert.False(string.IsNullOrWhiteSpace(sub.Evidence.EvidencePath), $"Missing evidence path on {sub.Id}");

                    // Every listed command/property must exist on ShellViewModel
                    var cmdParts = sub.Command.Split('/', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
                    Assert.NotEmpty(cmdParts);
                    foreach (var cmd in cmdParts)
                        Assert.True(vmProperties.Contains(cmd), $"ShellViewModel property '{cmd}' referenced by {sub.Id} does not exist.");

                    // Every non-null ActionId must be one of the 70 registered actions
                    if (sub.ActionId is not null)
                        Assert.True(validActionIds.Contains(sub.ActionId), $"ActionId '{sub.ActionId}' on {sub.Id} is not registered in Runtime.Engine.");

                    // Every referenced TestId must actually exist in HyperBoostX.Tests assembly
                    foreach (var tid in sub.Evidence.TestIds)
                        Assert.True(realTestMethods.Contains(tid), $"TestId '{tid}' referenced by {sub.Id} does not exist in HyperBoostX.Tests.");

                    // Implemented subfeatures must have real behavioral test IDs (not generic render-only)
                    if (sub.Status == FeatureSupport.Implemented)
                    {
                        Assert.NotEmpty(sub.Evidence.TestIds);
                        Assert.Contains(sub.Evidence.TestIds, t => !genericRenderOnly.Contains(t));
                    }
                }

                if (contract.Support == FeatureSupport.Limited)
                {
                    Assert.NotEmpty(FeatureContractRegistry.GapsFor(contract.RouteName));
                    Assert.All(contract.Subfeatures, s => Assert.NotEqual(FeatureSupport.Implemented, s.Status));
                }
            }
        }
        finally { CleanupDir(dir); }
    }

    [Fact]
    public void ExportedFeatureContractsJsonMatchesLiveRegistry()
    {
        var repoRoot = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", ".."));
        var jsonPath = Path.Combine(repoRoot, "docs", "registry", "feature-contracts.json");
        var expected = FeatureContractRegistry.ExportJson().Replace("\r\n", "\n");
        if (string.Equals(Environment.GetEnvironmentVariable("HBX_SYNC_CONTRACTS"), "1", StringComparison.Ordinal))
            File.WriteAllText(jsonPath, expected, new System.Text.UTF8Encoding(false));
        Assert.True(File.Exists(jsonPath), $"Expected canonical contract export at {jsonPath}");
        var actual = File.ReadAllText(jsonPath).Replace("\r\n", "\n");
        Assert.Equal(expected, actual);

        var covPath = Path.Combine(repoRoot, "docs", "registry", "route-action-coverage.json");
        var expectedCov = FeatureContractRegistry.ExportRouteActionCoverageJson().Replace("\r\n", "\n");
        if (string.Equals(Environment.GetEnvironmentVariable("HBX_SYNC_CONTRACTS"), "1", StringComparison.Ordinal))
            File.WriteAllText(covPath, expectedCov, new System.Text.UTF8Encoding(false));
        Assert.True(File.Exists(covPath), $"Expected canonical route action coverage at {covPath}");
        var actualCov = File.ReadAllText(covPath).Replace("\r\n", "\n");
        Assert.Equal(expectedCov, actualCov);

        var remPath = Path.Combine(repoRoot, "docs", "registry", "read-only-route-remediation.json");
        var expectedRem = FeatureContractRegistry.ExportReadOnlyRouteRemediationJson().Replace("\r\n", "\n");
        if (string.Equals(Environment.GetEnvironmentVariable("HBX_SYNC_CONTRACTS"), "1", StringComparison.Ordinal))
            File.WriteAllText(remPath, expectedRem, new System.Text.UTF8Encoding(false));
        Assert.True(File.Exists(remPath), $"Expected canonical read-only route remediation at {remPath}");
        Assert.Equal(expectedRem, File.ReadAllText(remPath).Replace("\r\n", "\n"));

        var sync = string.Equals(Environment.GetEnvironmentVariable("HBX_SYNC_CONTRACTS"), "1", StringComparison.Ordinal);
        var rbPath = Path.Combine(repoRoot, "docs", "registry", "action-rollback-coverage.json");
        var expectedRb = FeatureContractRegistry.ExportActionRollbackCoverageJson().Replace("\r\n", "\n");
        if (string.Equals(Environment.GetEnvironmentVariable("HBX_SYNC_CONTRACTS"), "1", StringComparison.Ordinal))
            File.WriteAllText(rbPath, expectedRb, new System.Text.UTF8Encoding(false));
        Assert.True(File.Exists(rbPath), $"Expected canonical action rollback coverage at {rbPath}");
        Assert.Equal(expectedRb, File.ReadAllText(rbPath).Replace("\r\n", "\n"));

        var routeFeaturePath = Path.Combine(repoRoot, "docs", "registry", "route-feature-contract.json");
        var expectedRouteFeature = FeatureContractRegistry.ExportRouteFeatureContractJson().Replace("\r\n", "\n");
        if (sync) File.WriteAllText(routeFeaturePath, expectedRouteFeature, new System.Text.UTF8Encoding(false));
        Assert.True(File.Exists(routeFeaturePath), $"Expected canonical route-feature contract at {routeFeaturePath}");
        Assert.Equal(expectedRouteFeature, File.ReadAllText(routeFeaturePath).Replace("\r\n", "\n"));

        var closurePath = Path.Combine(repoRoot, "docs", "registry", "limited-subfeature-closure.json");
        var expectedClosure = FeatureContractRegistry.ExportLimitedSubfeatureClosureJson().Replace("\r\n", "\n");
        if (string.Equals(Environment.GetEnvironmentVariable("HBX_SYNC_CONTRACTS"), "1", StringComparison.Ordinal))
            File.WriteAllText(closurePath, expectedClosure, new System.Text.UTF8Encoding(false));
        Assert.True(File.Exists(closurePath), $"Expected canonical limited subfeature closure at {closurePath}");
        Assert.Equal(expectedClosure, File.ReadAllText(closurePath).Replace("\r\n", "\n"));

        (string FileName, string Content)[] extraRegistries =
        [
            ("provider-registry.json", FeatureContractRegistry.ExportProviderRegistryJson()),
            ("capability-matrix.json", FeatureContractRegistry.ExportCapabilityMatrixJson()),
            ("evidence-schema.json", FeatureContractRegistry.ExportEvidenceSchemaJson()),
            ("rollback-schema.json", FeatureContractRegistry.ExportRollbackSchemaJson())
        ];
        foreach (var (fileName, content) in extraRegistries)
        {
            var path = Path.Combine(repoRoot, "docs", "registry", fileName);
            var normalized = content.Replace("\r\n", "\n");
            if (sync) File.WriteAllText(path, normalized, new System.Text.UTF8Encoding(false));
            Assert.True(File.Exists(path), $"Expected canonical registry export at {path}");
            Assert.Equal(normalized, File.ReadAllText(path).Replace("\r\n", "\n"));
        }

        var vmType = typeof(ShellViewModel);
        Assert.All(FeatureContractRegistry.RouteActionCoverageAll.Where(r => r.IsPrimaryNavigation),
            r => { Assert.True(r.ActionCount > 0, $"Primary route {r.RouteName} must have ActionCount > 0"); Assert.True(r.SupportsRollback, $"Primary route {r.RouteName} must support rollback"); });
        Assert.All(FeatureContractRegistry.RouteActionCoverageAll.Where(r => r.ActionCount > 0),
            r =>
            {
                Assert.True(r.SupportsRollback, $"Actionable route {r.RouteName} must support rollback");
                var prop = vmType.GetProperty(r.PrimaryCommand, BindingFlags.Public | BindingFlags.Instance);
                Assert.NotNull(prop);
                Assert.True(typeof(System.Windows.Input.ICommand).IsAssignableFrom(prop!.PropertyType),
                    $"Actionable route '{r.RouteName}' PrimaryCommand '{r.PrimaryCommand}' must be an ICommand (was {prop.PropertyType.Name}).");
            });
        Assert.All(FeatureContractRegistry.LimitedClosureAll,
            e => Assert.False(e.ClosureCategory.Contains("Complete", StringComparison.OrdinalIgnoreCase) && e.Limitation.Contains("read-only", StringComparison.OrdinalIgnoreCase),
                $"Read-only Limited subfeature {e.Id} must not be labeled Complete."));

        using var runtimeRegistry = System.Text.Json.JsonDocument.Parse(File.ReadAllText(Path.Combine(repoRoot, "docs", "registry", "runtime.json")));
        var validRouteActionIds = runtimeRegistry.RootElement.GetProperty("Actions").EnumerateArray()
            .Select(action => action.GetProperty("Id").GetString()!)
            .ToHashSet(StringComparer.Ordinal);
        var expectedPrimaryActions = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["AI Assistant"] = "ai.recommendation.generate",
            ["GPU AI Assistant"] = "gpu.performance.policy.apply",
            ["Hardware Vendor Center"] = "gpu.vendor.profile.apply",
            ["Driver Health"] = "gpu.driver.health.scan",
            ["Startup Manager"] = "startup.autorun.scan",
            ["Boot Optimizer"] = "boot.timeline.analyze",
            ["Repair & Troubleshooting"] = "repair.system.diagnose",
            ["Network Center"] = "network.diagnostics.scan",
            ["Restore & Rollback"] = "restore.transaction.select",
            ["Before / After Report"] = "report.before_after.compare"
        };
        foreach (var routeExpected in expectedPrimaryActions)
        {
            var meta = FeatureContractRegistry.ActionMetadataFor(routeExpected.Key);
            Assert.Equal(routeExpected.Value, meta.PrimaryActionId);
            Assert.True(meta.PrimaryActionId is not null && validRouteActionIds.Contains(meta.PrimaryActionId), $"Route action {meta.PrimaryActionId} is not registered.");
            Assert.NotEqual("power.pcie_aspm.set", meta.PrimaryActionId);
            Assert.NotEqual("hardware.driver_inventory.backup", meta.PrimaryActionId);
            Assert.NotEqual("startup.folder.disable", meta.PrimaryActionId);
            Assert.NotEqual("network.dns.flush_cache", meta.PrimaryActionId);
            Assert.NotEqual("windows.visual.transparency.disable", meta.PrimaryActionId);
            Assert.NotEqual("score.optimize_profile", meta.PrimaryActionId);
        }

        var domainConflicts = FeatureContractRegistry.RouteActionCoverageAll
            .Where(r => !string.IsNullOrWhiteSpace(r.ActionDomain))
            .GroupBy(r => r.PrimaryActionId, StringComparer.Ordinal)
            .Where(group => group.Select(r => r.ActionDomain).Distinct(StringComparer.Ordinal).Count() > 1)
            .ToArray();
        Assert.Empty(domainConflicts);
    }

    [Fact]
    public void EveryRouteHasExplicitDomainAuditAndHonestPrimaryActionScope()
    {
        using var document = System.Text.Json.JsonDocument.Parse(FeatureContractRegistry.ExportRouteFeatureContractJson());
        var root = document.RootElement;
        Assert.Equal(73, root.GetProperty("routeCount").GetInt32());
        Assert.Equal(73, root.GetProperty("routeActionSpecCount").GetInt32());
        Assert.Equal(14, root.GetProperty("routeImplementationOverrideCount").GetInt32());

        var routes = root.GetProperty("routes").EnumerateArray().ToArray();
        Assert.Equal(73, routes.Length);
        Assert.Equal(73, routes.Select(r => r.GetProperty("routeName").GetString()).Distinct(StringComparer.Ordinal).Count());
        var validIds = Json.Read<System.Text.Json.JsonElement>(File.ReadAllText(Path.Combine(
            AppContext.BaseDirectory, "docs", "registry", "runtime.json"))).GetProperty("Actions")
            .EnumerateArray().Select(a => a.GetProperty("Id").GetString()).ToHashSet(StringComparer.Ordinal);

        foreach (var route in routes)
        {
            var name = route.GetProperty("routeName").GetString()!;
            var id = route.GetProperty("primaryActionId").GetString()!;
            var scope = route.GetProperty("actionScope").GetString()!;
            Assert.Equal("EXPLICIT_AUDITED_ROUTE_ACTION", route.GetProperty("actionRole").GetString());
            Assert.Contains(scope, new[] { "SCOPED_SUBFEATURE", "DIAGNOSTIC_EVIDENCE", "LOCAL_STATE" });
            Assert.False(route.GetProperty("primaryActionClaimsWholeRoute").GetBoolean());
            Assert.False(string.IsNullOrWhiteSpace(route.GetProperty("actionDomain").GetString()));
            Assert.False(string.IsNullOrWhiteSpace(route.GetProperty("actionLimitation").GetString()));
            Assert.False(string.IsNullOrWhiteSpace(route.GetProperty("provider").GetString()));
            Assert.False(string.IsNullOrWhiteSpace(route.GetProperty("handler").GetString()));
            Assert.True(validIds.Contains(id) || id.StartsWith("local.", StringComparison.Ordinal) || id.StartsWith("diagnostic.", StringComparison.Ordinal), $"{name}: undeclared primary action {id}");
            Assert.True(route.GetProperty("supportsVerification").GetBoolean(), $"{name}: missing read-back/verification");
            if (scope == "SCOPED_SUBFEATURE" || scope == "LOCAL_STATE")
                Assert.True(route.GetProperty("supportsRollback").GetBoolean(), $"{name}: mutation without rollback");
            if (scope == "DIAGNOSTIC_EVIDENCE")
                Assert.Equal("ExportCurrentRouteEvidenceCommand", route.GetProperty("evidenceExportCommand").GetString());
            if (route.GetProperty("sharedActionRoutes").GetArrayLength() > 1)
                Assert.False(string.IsNullOrWhiteSpace(route.GetProperty("sharedActionJustification").GetString()));
        }
    }

    [Fact]
    public void AiAssistantOfflineAdvisorDiagnosesExplainsAndSuggestsOnlyRegisteredActions()
    {
        var dir = TempDir();
        try
        {
            var rt = new Runtime(dir);
            var validIds = rt.Engine.Actions.Select(a => a.Id).ToHashSet(StringComparer.Ordinal);
            var report = new DiagnosticReport("Smart Scan", DateTimeOffset.UtcNow,
            [
                new("RAM", "14.2 / 16.0 GiB in use · 1.8 GiB available", "GlobalMemoryStatusEx", "Measured", "Available"),
                new("Disable transparency", "1 (Enabled)", "HKCU Registry", "Direct", "Available")
            ],
            [
                new("Disable transparency", "Enabled", "Optional visual preference", "Direct", "windows.visual.transparency.disable")
            ]);

            var advice = NvidiaProvider.Offline(report);
            Assert.False(string.IsNullOrWhiteSpace(advice.Source));
            Assert.False(string.IsNullOrWhiteSpace(advice.Explanation));
            Assert.All(advice.ActionIds, id => Assert.Contains(id, validIds));
            Assert.Contains("windows.visual.transparency.disable", advice.ActionIds);
        }
        finally { CleanupDir(dir); }
    }

    [Fact]
    public void GameDiscoveryFindsLocalFiveMAndRobloxClientsSafely()
    {
        var dir = TempDir();
        try
        {
            var fiveMDir = Path.Combine(dir, "FiveM");
            Directory.CreateDirectory(fiveMDir);
            File.WriteAllText(Path.Combine(fiveMDir, "FiveM.exe"), "stub");

            var robloxDir = Path.Combine(dir, "Roblox", "Versions", "version-test123");
            Directory.CreateDirectory(robloxDir);
            File.WriteAllText(Path.Combine(robloxDir, "RobloxPlayerBeta.exe"), "stub");

            var found = GameDiscovery.DiscoverLocalClients(dir);
            Assert.Equal(2, found.Count);
            Assert.Contains(found, g => g.Name == "FiveM" && g.Launcher == "FiveM" && g.Executable.EndsWith("FiveM.exe", StringComparison.OrdinalIgnoreCase));
            Assert.Contains(found, g => g.Name == "Roblox" && g.Launcher == "Roblox" && g.Executable.EndsWith("RobloxPlayerBeta.exe", StringComparison.OrdinalIgnoreCase));
        }
        finally { CleanupDir(dir); }
    }

    [Fact]
    public async Task ExistingImplementedProvidersProduceRealObservations()
    {
        var dir = TempDir();
        try
        {
            var rt = new Runtime(dir);

            var streaming = await RouteDiagnostics.ScanStreamingCenterAsync(CancellationToken.None);
            Assert.Equal("Streaming Center", streaming.Center);
            Assert.Contains(streaming.Facts, f => f.Name.Contains("OBS", StringComparison.OrdinalIgnoreCase));
            Assert.Contains(streaming.Facts, f => f.Name.Contains("NVENC", StringComparison.OrdinalIgnoreCase));

            var audio = await RouteDiagnostics.ScanAudioDjAsync(CancellationToken.None);
            Assert.Equal("Audio & DJ Performance", audio.Center);
            Assert.Contains(audio.Facts, f => f.Name.Contains("Audio privacy", StringComparison.OrdinalIgnoreCase));

            var webcam = await RouteDiagnostics.ScanWebcamDiagnosticsAsync(CancellationToken.None);
            Assert.Equal("Webcam Diagnostics", webcam.Center);
            Assert.Contains(webcam.Facts, f => f.Name.Contains("Capture device safety", StringComparison.OrdinalIgnoreCase));

            var battery = await RouteDiagnostics.ScanLaptopBatteryAsync(CancellationToken.None);
            Assert.Equal("Laptop & Battery", battery.Center);
            Assert.Contains(battery.Facts, f => f.Name.Contains("Power source", StringComparison.OrdinalIgnoreCase));

            var memGuard = await RouteDiagnostics.ScanSmartMemoryGuardAsync(CancellationToken.None);
            Assert.Equal("Smart Memory Guard", memGuard.Center);
            Assert.Contains(memGuard.Facts, f => f.Name == "Commit charge");

            var cpuOpt = await RouteDiagnostics.ScanCpuOptimizationAsync(CancellationToken.None);
            Assert.Equal("CPU Optimization", cpuOpt.Center);
            Assert.Contains(cpuOpt.Facts, f => f.Name == "Eligible non-protected processes");

            var privacy = await RouteDiagnostics.ScanPrivacyCenterAsync(CancellationToken.None);
            Assert.Equal("Privacy Center", privacy.Center);
            Assert.Contains(privacy.Facts, f => f.Name == "Local-first privacy boundary");

            var gameBoost = await RouteDiagnostics.ScanGameBoostEngineAsync(rt, CancellationToken.None);
            Assert.Equal("Game Boost Engine", gameBoost.Center);
            Assert.Contains(gameBoost.Facts, f => f.Name == "Active gaming session");

            var gpuAdv = await AdvancedDiagnostics.ScanGpuWorkloadAdvisoryAsync(CancellationToken.None);
            Assert.Equal("GPU AI Assistant", gpuAdv.Center);
            Assert.NotEmpty(gpuAdv.Facts);

            var drv = await AdvancedDiagnostics.ScanDriverHealthAsync(CancellationToken.None);
            Assert.Equal("Driver Health", drv.Center);
            Assert.Contains(drv.Facts, f => f.Name == "Driver health summary");

            var dev = await AdvancedDiagnostics.ScanDeviceManagerAsync(CancellationToken.None);
            Assert.Equal("Device Manager", dev.Center);
            Assert.Contains(dev.Facts, f => f.Name == "PnP device summary");
        }
        finally { CleanupDir(dir); }
    }
}
