using System.Diagnostics;
using System.IO;
using System.Runtime.ExceptionServices;
using HyperBoostX.App;
using HyperBoostX.Core;
using HyperBoostX.Windows;
using Xunit;

namespace HyperBoostX.Tests;

public sealed class EnhancementsTests
{
    private sealed class FakeStateProtector : IStateProtector
    {
        public byte[] Protect(byte[] data) => data.ToArray();
        public byte[] Unprotect(byte[] data) => data.ToArray();
    }

    private sealed class InMemoryAction(string id, string initial, string desired, bool failWrite = false) : ISystemAction
    {
        public string Value { get; set; } = initial;
        public ActionInfo Info { get; } = new(id, id, "Optimize", "Test action", "Test", "Low", "None", "Memory");
        public void Validate(string target) { }
        public Task<State> ReadAsync(string target, CancellationToken token) => Task.FromResult(new State(true, "String", Value));
        public State Desired(string target, State before) => new(true, "String", desired);
        public Task WriteAsync(string target, State state, CancellationToken token)
        {
            if (failWrite && state.Value == desired) throw new HbxException("HBX-TEST-FAIL: Simulated write failure.");
            Value = state.Value;
            return Task.CompletedTask;
        }
    }

    private static string TempRoot() => Path.Combine(Path.GetTempPath(), "HyperBoostX-tests", Guid.NewGuid().ToString("N"));
    private static void Cleanup(string root)
    {
        var parent = Path.GetFullPath(Path.Combine(Path.GetTempPath(), "HyperBoostX-tests")) + Path.DirectorySeparatorChar;
        if (Path.GetFullPath(root).StartsWith(parent, StringComparison.OrdinalIgnoreCase) && Directory.Exists(root))
            Directory.Delete(root, true);
    }

    [Fact]
    public async Task BatchApplyVerifiesAndRollsBackEntireSession()
    {
        var root = TempRoot();
        try
        {
            var journal = new Journal(root, new FakeStateProtector());
            var a1 = new InMemoryAction("test.one", "0", "1");
            var a2 = new InMemoryAction("test.two", "off", "on");
            var engine = new ActionEngine([a1, a2], journal, new SafetyGuard(() => null), "owner");

            var p1 = await engine.PreviewAsync("test.one", "", default);
            var p2 = await engine.PreviewAsync("test.two", "", default);
            var batch = await engine.ApplyBatchAsync([p1, p2], true, null, default);

            Assert.True(batch.AllVerified);
            Assert.Equal("1", a1.Value);
            Assert.Equal("on", a2.Value);

            var rollback = await engine.RollbackSessionAsync(batch.SessionId, true, default);
            Assert.Equal(2, rollback.RolledBack);
            Assert.Equal(0, rollback.Conflicts);
            Assert.Equal(0, rollback.Failed);
            Assert.Equal("0", a1.Value);
            Assert.Equal("off", a2.Value);
        }
        finally { Cleanup(root); }
    }

    [Fact]
    public async Task BatchApplyCompensatesAppliedActionsWhenLaterActionFails()
    {
        var root = TempRoot();
        try
        {
            var journal = new Journal(root, new FakeStateProtector());
            var a1 = new InMemoryAction("test.one", "0", "1");
            var a2 = new InMemoryAction("test.two", "off", "on", failWrite: true);
            var engine = new ActionEngine([a1, a2], journal, new SafetyGuard(() => null), "owner");

            var p1 = await engine.PreviewAsync("test.one", "", default);
            var p2 = await engine.PreviewAsync("test.two", "", default);
            var batch = await engine.ApplyBatchAsync([p1, p2], true, null, default);

            Assert.False(batch.AllVerified);
            Assert.True(batch.Compensated);
            Assert.Equal("0", a1.Value);
            Assert.Equal("off", a2.Value);
        }
        finally { Cleanup(root); }
    }

    [Fact]
    public void BuiltInProfilesUseRegisteredNonConflictingActionsAndCustomProfilesValidate()
    {
        var root = TempRoot();
        try
        {
            var runtime = new Runtime(root);
            var registeredIds = runtime.Engine.Actions.Select(a => a.Id).ToHashSet(StringComparer.Ordinal);
            Assert.True(PerformanceProfiles.BuiltIn.Count >= 12);
            foreach (var profile in PerformanceProfiles.BuiltIn)
            {
                Assert.Empty(PerformanceProfiles.DetectConflicts(profile.ActionIds));
                Assert.All(profile.ActionIds, id => Assert.Contains(id, registeredIds));
            }
            Assert.NotEmpty(PerformanceProfiles.DetectConflicts(["windows.visual.transparency.disable", "windows.visual.transparency.enable"]));

            var saved = runtime.Profiles.SaveCustom("My Safe Profile", "Custom test", ["windows.gamemode.enable"], runtime.Engine.Actions);
            Assert.Contains(runtime.Profiles.Custom(), p => p.Id == saved.Id);
            Assert.Throws<HbxException>(() => runtime.Profiles.SaveCustom("Bad", "Conflict", ["windows.gamemode.enable", "windows.gamemode.disable"], runtime.Engine.Actions));
            Assert.Throws<HbxException>(() => runtime.Profiles.SaveCustom("Unreg", "Unknown", ["shell.exec"], runtime.Engine.Actions));
            runtime.Profiles.RemoveCustom(saved.Id);
            Assert.Empty(runtime.Profiles.Custom());
        }
        finally { Cleanup(root); }
    }

    [Fact]
    public void SafetyGuardProtectsCriticalSecurityAndCoolingProcesses()
    {
        Assert.True(SafetyGuard.ProtectedProcess("lsass"));
        Assert.True(SafetyGuard.ProtectedProcess("MsMpEng"));
        Assert.True(SafetyGuard.ProtectedProcess("vgc"));
        Assert.True(SafetyGuard.ProtectedProcess("EasyAntiCheat"));
        Assert.True(SafetyGuard.ProtectedProcess("iCUE"));
        Assert.True(SafetyGuard.ProtectedProcess("HyperBoostX"));
        Assert.True(SafetyGuard.ProtectedProcess("notepad", @"C:\Windows\System32\notepad.exe"));
        Assert.False(SafetyGuard.ProtectedProcess("CustomGameApp", @"D:\Games\CustomGameApp\game.exe"));
    }

    [Fact]
    public async Task ProcessPriorityActionVerifiesAndRollsBackSafeChildProcessAndRejectsPidReuse()
    {
        if (!OperatingSystem.IsWindows()) return;
        var tempExe = Path.Combine(Path.GetTempPath(), $"hbx-prio-test-{Guid.NewGuid():N}.exe");
        var sourceExe = Path.Combine(AppContext.BaseDirectory, "HyperBoostX.Worker.exe");
        if (!File.Exists(sourceExe)) return;
        File.Copy(sourceExe, tempExe, true);
        // Copy a non-protected benign executable? Note: HyperBoostX.Worker exits fast without args, so use dotnet.exe or wait — use a benign copy of cmd/timeout?
        // Actually dotnet.exe is in C:\Program Files\dotnet\dotnet.exe (not under C:\Windows) and not protected!
        File.Delete(tempExe);
        var dotnetPath = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "dotnet", "dotnet.exe");
        if (!File.Exists(dotnetPath)) return;

        using var proc = Process.Start(new ProcessStartInfo(dotnetPath, "fsi")
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true
        });
        if (proc is null) return;
        var root = TempRoot();
        try
        {
            var ticks = proc.StartTime.ToUniversalTime().Ticks;
            var session = proc.SessionId;
            var action = new ProcessPriorityAction();
            var target = ProcessPriorityAction.Target(proc.Id, ticks, session, "BelowNormal");

            var before = await action.ReadAsync(target, default);
            Assert.Equal("ProcessPriorityClass", before.Kind);

            var journal = new Journal(root, new FakeStateProtector());
            var engine = new ActionEngine([action], journal, new SafetyGuard(() => null), "owner");
            var preview = await engine.PreviewAsync(action.Info.Id, target, default);
            var applied = await engine.ApplyAsync(preview.Token, true, null, default);
            Assert.Equal("Verified", applied.Status);
            proc.Refresh();
            Assert.Equal(ProcessPriorityClass.BelowNormal, proc.PriorityClass);

            var restored = await engine.RollbackAsync(applied.Id, true, default);
            Assert.Equal("RolledBack", restored.Status);
            proc.Refresh();
            Assert.Equal(before.Value, proc.PriorityClass.ToString());

            // Reject mismatched start-time ticks (PID reuse protection)
            var badTarget = ProcessPriorityAction.Target(proc.Id, ticks + 1000, session, "BelowNormal");
            await Assert.ThrowsAsync<HbxException>(() => action.ReadAsync(badTarget, default));
        }
        finally
        {
            try { if (!proc.HasExited) proc.Kill(true); } catch { }
            Cleanup(root);
        }
    }

    [Fact]
    public void GpuTelemetryClassifiesVendorsAndParsesNvidiaSmiWithoutFabrication()
    {
        Assert.Equal("NVIDIA", GpuTelemetryProvider.ClassifyVendor("GeForce RTX 4070", @"PCI\VEN_10DE&DEV_2786"));
        Assert.Equal("AMD", GpuTelemetryProvider.ClassifyVendor("Radeon RX 7800 XT", @"PCI\VEN_1002&DEV_747E"));
        Assert.Equal("Intel", GpuTelemetryProvider.ClassifyVendor("Arc A770", @"PCI\VEN_8086&DEV_56A0"));

        var parsed = GpuTelemetryProvider.ParseNvidiaSmiCsv("NVIDIA GeForce RTX 4070, 34, 2048, 12288, 1920, 52, 566.14\nNVIDIA Quadro, [N/A], 512, 4096, [N/A], [N/A], 550.0");
        Assert.Equal(2, parsed.Count);
        Assert.Equal(34d, parsed[0].UtilizationPercent);
        Assert.Equal(2048d, parsed[0].VramUsedMiB);
        Assert.Equal(12288d, parsed[0].VramTotalMiB);
        Assert.Equal(1920d, parsed[0].ClockMHz);
        Assert.Equal(52d, parsed[0].TemperatureC);
        Assert.Null(parsed[1].UtilizationPercent);
        Assert.Null(parsed[1].TemperatureC);
    }

    [Fact]
    public void GameDiscoveryParsersHandleSteamAndEpicFormats()
    {
        var vdf = "\"libraryfolders\" { \"0\" { \"path\" \"C:\\\\Program Files (x86)\\\\Steam\" } \"1\" { \"path\" \"D:\\\\SteamLibrary\" } }";
        var libs = GameDiscovery.ParseSteamLibraryFolders(vdf);
        Assert.Equal(2, libs.Count);
        Assert.Contains(@"D:\SteamLibrary", libs);

        var acf = "\"AppState\" { \"name\" \"Grand Theft Auto V\" \"installdir\" \"Grand Theft Auto V\" }";
        var (name, dir) = GameDiscovery.ParseSteamAppManifest(acf);
        Assert.Equal("Grand Theft Auto V", name);
        Assert.Equal("Grand Theft Auto V", dir);

        var epicJson = """{"DisplayName":"Rocket League","InstallLocation":"D:\\Epic\\RocketLeague","LaunchExecutable":"Binaries/Win64/RocketLeague.exe"}""";
        var epic = GameDiscovery.ParseEpicManifest(epicJson);
        Assert.NotNull(epic);
        Assert.Equal("Rocket League", epic!.Name);
        Assert.Equal("Epic Games", epic.Launcher);
        Assert.EndsWith("RocketLeague.exe", epic.Executable);
        Assert.Null(GameDiscovery.ParseEpicManifest("{bad json"));
    }

    [Fact]
    public void DnsBenchmarkBuildsValidRfc1035QueryAndRejectsUnsafeInput()
    {
        var packet = DnsBenchmark.BuildQueryPacket("example.com", 0x1234);
        Assert.True(packet.Length > 12);
        Assert.Equal(0x12, packet[0]);
        Assert.Equal(0x34, packet[1]);
        Assert.True(DnsBenchmark.IsValidResponse([0x12, 0x34, 0x81, 0x80, 0, 1, 0, 1, 0, 0, 0, 0], 0x1234));
        Assert.False(DnsBenchmark.IsValidResponse([0x12, 0x35, 0x81, 0x80, 0, 1, 0, 1, 0, 0, 0, 0], 0x1234));
        Assert.Throws<HbxException>(() => DnsBenchmark.BuildQueryPacket("https://example.com/cmd", 1));
        Assert.Throws<HbxException>(() => DnsBenchmark.BuildQueryPacket("bad host; calc", 1));
    }

    [Fact]
    public async Task MemoryBenchmarkProducesMeasuredThroughput()
    {
        var report = await LocalBenchmarks.MemoryAsync(default);
        Assert.Equal("Memory benchmark", report.Center);
        var throughput = report.Facts.Single(f => f.Name == "Copy throughput");
        Assert.Equal("Measured", throughput.Quality);
        Assert.Contains("MiB/s", throughput.Value);
    }

    [Fact]
    public void ResearchReportCalculatesMedianP95AndStandardDeviation()
    {
        var root = TempRoot();
        try
        {
            var store = new DocumentStore(new Journal(root, new FakeStateProtector()), new FakeStateProtector());
            var research = new ResearchExperiments(store);
            research.Add("ExpStats", "Test", "A", "FPS", 100, "FPS", "");
            research.Add("ExpStats", "Test", "A", "FPS", 110, "FPS", "");
            research.Add("ExpStats", "Test", "A", "FPS", 120, "FPS", "");
            research.Add("ExpStats", "Test", "B", "FPS", 130, "FPS", "");
            var report = research.Report("ExpStats");
            var aFact = report.Facts.Single(f => f.Name == "FPS · variant A");
            Assert.Contains("median 110", aFact.Value);
            Assert.Contains("P95", aFact.Value);
            Assert.Contains("σ 10", aFact.Value);
            var bFact = report.Facts.Single(f => f.Name == "FPS · variant B");
            Assert.Contains("Δ vs A +20", bFact.Value);
        }
        finally { Cleanup(root); }
    }

    [Fact]
    public void AutomationDetectsRuleConflictsAndSupportsAlertActions()
    {
        var root = TempRoot();
        try
        {
            var store = new DocumentStore(new Journal(root, new FakeStateProtector()), new FakeStateProtector());
            var rules = new AutomationRules(store);
            rules.Add("Memory alert", "MemoryPressureAlert", "Always", 5, 10);
            Assert.Throws<HbxException>(() => rules.Add("Duplicate memory alert", "MemoryPressureAlert", "Always", 15, 20));
            rules.Add("Thermal alert", "ThermalAlert", "OnAcPower", 5, 10);
            Assert.Equal(2, rules.List().Count);
            Assert.Empty(rules.DetectConflicts());
        }
        finally { Cleanup(root); }
    }

    [Fact]
    public void DebloatPolicyProtectsEssentialPackagesAndPersistsExclusions()
    {
        var root = TempRoot();
        try
        {
            var store = new DocumentStore(new Journal(root, new FakeStateProtector()), new FakeStateProtector());
            var policy = new DebloatPolicy(store);
            Assert.True(DebloatPolicy.IsEssential("Microsoft Visual C++ 2022 Redistributable"));
            Assert.True(DebloatPolicy.IsEssential("Windows Security"));
            Assert.True(DebloatPolicy.IsEssential("NVIDIA Graphics Driver"));
            Assert.False(DebloatPolicy.IsEssential("Sample Optional App", "Contoso"));
            policy.AddExclusion("Sample Optional App");
            Assert.Equal("User Excluded", policy.Classify("Sample Optional App", "Contoso"));
            policy.RemoveExclusion("Sample Optional App");
            Assert.StartsWith("Optional", policy.Classify("Sample Optional App", "Contoso"));
        }
        finally { Cleanup(root); }
    }

    [Fact]
    public void ServiceAndScheduledTaskActionsRequireElevationAndProtectCriticalTargets()
    {
        var start = new WindowsServiceAction(true);
        var stop = new WindowsServiceAction(false);
        var enable = new WindowsScheduledTaskAction(true);
        var disable = new WindowsScheduledTaskAction(false);
        Assert.True(start.Info.RequiresElevation); Assert.True(stop.Info.RequiresElevation);
        Assert.True(enable.Info.RequiresElevation); Assert.True(disable.Info.RequiresElevation);
        Assert.Equal("windows.service.start", start.Info.Id); Assert.Equal("windows.task.disable", disable.Info.Id);
        Assert.True(SystemManagementProviders.IsProtectedService("wuauserv", "Windows Update"));
        Assert.True(SystemManagementProviders.IsProtectedService("vgc", "Vanguard Anti-Cheat"));
        Assert.True(SystemManagementProviders.IsProtectedScheduledTask(@"\Microsoft\Windows\UpdateOrchestrator", "Schedule Scan"));
        Assert.True(SystemManagementProviders.IsProtectedScheduledTask(@"\Microsoft\Windows\RecoveryEnvironment", "VerifyWinRE"));
        Assert.Throws<HbxException>(() => WindowsScheduledTaskAction.ParseTarget("relative-task"));
        Assert.Throws<HbxException>(() => WindowsScheduledTaskAction.ParseTarget(@"\Folder\..\Task"));
    }

    [Fact]
    public async Task ExternalToolRegistryIsAllowlistedAndLicenseAware()
    {
        Assert.Equal(21, ExternalToolRegistry.Definitions.Count);
        Assert.Equal(21, ExternalToolRegistry.Definitions.Select(definition => definition.ToolId).Distinct(StringComparer.Ordinal).Count());
        Assert.Contains(ExternalToolRegistry.Definitions, definition => definition.ToolId == "presentmon" && !definition.MayBundle);
        Assert.Contains(ExternalToolRegistry.Definitions, definition => definition.ToolId == "hwinfo-sdk" && definition.LicenseStatus == "License Required");
        var observations = await ExternalToolDetection.DetectAsync(CancellationToken.None);
        Assert.Equal(21, observations.Count);
        Assert.All(observations, observation =>
        {
            Assert.Contains(observation.Status, new[] { "Detected", "Missing", "Unsupported", "License Required" });
            Assert.NotEmpty(observation.OfficialUrl);
            if (observation.Status == "Detected") Assert.NotEmpty(observation.Sha256);
        });
    }

    [Fact]
    public void PresentMonCsvHeaderAndProcessDiscoveryRemainRealAndBounded()
    {
        var rows = "MsBetweenPresents,Application,ProcessID\n16.6,fixture,1\n16.7,fixture,1\n16.5,fixture,1\n16.8,fixture,1\n16.6,fixture,1\n16.7,fixture,1\n16.5,fixture,1\n16.8,fixture,1\n16.6,fixture,1\n16.7,fixture,1\n";
        var report = FrameTimeAnalysis.AnalyzeCsv(rows, "PresentMon-fixture.csv");
        Assert.Contains(report.Facts, fact => fact.Name == "Average FPS");
        Assert.InRange(PresentMonCapture.ListCaptureProcesses(Environment.ProcessId).Count, 0, 300);
    }

    [Fact]
    public void ExternalEvidenceImporterHashesAndRejectsMalformedOrUnsupportedEvidence()
    {
        var root = Path.Combine(Path.GetTempPath(), "HyperBoostX-tests", Guid.NewGuid().ToString("N")); Directory.CreateDirectory(root);
        try
        {
            var csv = Path.Combine(root, "capture.csv");
            File.WriteAllText(csv, "MsBetweenPresents,ProcessID\n16.6,1\n16.7,1\n16.5,1\n16.8,1\n16.6,1\n16.7,1\n16.5,1\n16.8,1\n16.6,1\n16.7,1\n");
            var imported = ExternalEvidenceImporter.Import("presentmon", csv);
            Assert.Equal("CSV", imported.Format); Assert.NotEmpty(imported.Sha256); Assert.Contains(imported.Report.Facts, fact => fact.Name == "Average FPS");
            var malformed = Path.Combine(root, "malformed.json"); File.WriteAllText(malformed, "{not-json");
            Assert.ThrowsAny<System.Text.Json.JsonException>(() => ExternalEvidenceImporter.Import("capframex", malformed));
            var etl = Path.Combine(root, "capture.etl"); File.WriteAllBytes(etl, [0x45, 0x54, 0x4C, 0x31]);
            var etlImport = ExternalEvidenceImporter.Import("presentmon", etl);
            Assert.Equal("ETL metadata", etlImport.Format);
            Assert.Contains(etlImport.Report.Facts, fact => fact.Name == "ETL import");
            var unsupportedEtl = Assert.Throws<HbxException>(() => ExternalEvidenceImporter.Import("capframex", etl));
            Assert.Contains("HBX-TOOL-0005", unsupportedEtl.Message, StringComparison.Ordinal);
        }
        finally { if (Directory.Exists(root)) Directory.Delete(root, true); }
    }

    [Fact]
    public void ReportComparisonIdentifiesChangedAndUnchangedObservations()
    {
        var r1 = new DiagnosticReport("Smart Scan", DateTimeOffset.UtcNow.AddMinutes(-5),
            [new("RAM", "8 GiB", "Test"), new("OS", "Windows 11", "Test")], []);
        var r2 = new DiagnosticReport("Smart Scan", DateTimeOffset.UtcNow,
            [new("RAM", "6 GiB", "Test"), new("OS", "Windows 11", "Test")], []);
        var diff = ReportExport.Compare(r1, r2);
        Assert.Equal("Before / After Report", diff.Center);
        Assert.Contains(diff.Facts, f => f.Name == "Summary" && f.Value.Contains("1 changed"));
        Assert.Contains(diff.Facts, f => f.Name == "Changed · RAM" && f.Value.Contains("8 GiB → After: 6 GiB"));
    }

    [Fact]
    public void AllSixLanguagePacksHaveExactKeyParityAndNonEmptyValues()
    {
        var reference = new LocalizationService("en-US");
        var newKeys = new[]
        {
            "ProfilesBatchTitle", "ProfilesBatchIntro", "PreviewApplyProfile",
            "DebloatExclusionsTitle", "DebloatExclusionsIntro", "AddExclusion", "RemoveExclusion",
            "CompareReportsTitle", "CompareReportsIntro", "CompareReports",
            "RefreshProcesses", "BenchmarkDns", "RollbackSession", "CommandPalette", "OpenSelectedRoute"
        };
        foreach (var lang in LocalizationService.Languages)
        {
            var loc = new LocalizationService(lang.Code);
            foreach (var key in newKeys)
            {
                var value = loc[key];
                Assert.False(string.IsNullOrWhiteSpace(value), $"{lang.Code} missing {key}");
                Assert.DoesNotContain($"[{key}]", value);
            }
        }
    }

    [Fact]
    public void ShellExposesCommandPaletteProfilesAndNewRouteWorkflows()
    {
        Exception? error = null;
        var root = TempRoot();
        var thread = new Thread(() =>
        {
            try
            {
                var vm = new ShellViewModel(new Runtime(root));
                vm.OpenCommandPaletteCommand.Execute(null);
                Assert.True(vm.IsCommandPaletteOpen);
                vm.CommandPaletteQuery = "One Click Boost";
                Assert.Contains(vm.CommandPaletteResults, r => r.Name == "One Click Boost");
                vm.SelectedPaletteRoute = vm.CommandPaletteResults.First(r => r.Name == "One Click Boost");
                vm.ExecuteCommandPaletteSelectionCommand.Execute(null);
                Assert.False(vm.IsCommandPaletteOpen);
                Assert.Equal("One Click Boost", vm.Title);
                Assert.True(vm.IsProfilesPanel);
                Assert.NotEmpty(vm.AvailableProfiles);
                Assert.True(vm.PreviewAndApplyProfileCommand.CanExecute(null));

                vm.MemoryGuardThreshold = 50;
                Assert.Equal(60, vm.MemoryGuardThreshold);
                vm.MemoryGuardThreshold = 99;
                Assert.Equal(98, vm.MemoryGuardThreshold);

                vm.Navigate("DNS & Latency");
                Assert.True(vm.BenchmarkDnsCommand.CanExecute(null));
                vm.Navigate("Debloat Center");
                Assert.True(vm.IsDebloat);
                vm.NewDebloatExclusion = "MyApp";
                vm.AddDebloatExclusionCommand.Execute(null);
                Assert.Contains("MyApp", vm.DebloatExclusions);
            }
            catch (Exception e) { error = e; }
            finally { System.Windows.Threading.Dispatcher.FromThread(Thread.CurrentThread)?.InvokeShutdown(); }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        Assert.True(thread.Join(TimeSpan.FromSeconds(30)));
        Cleanup(root);
        if (error != null) ExceptionDispatchInfo.Capture(error).Throw();
    }
}
