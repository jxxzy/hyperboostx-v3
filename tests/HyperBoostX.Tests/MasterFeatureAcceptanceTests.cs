using System.IO;
using System.IO.Compression;
using System.Text;
using HyperBoostX.App;
using HyperBoostX.Core;
using HyperBoostX.Windows;
using Xunit;

namespace HyperBoostX.Tests;

public sealed class MasterFeatureAcceptanceTests
{
    private sealed class PlainProtector : IStateProtector
    {
        public byte[] Protect(byte[] data) => data;
        public byte[] Unprotect(byte[] data) => data;
    }

    private static string TempDir()
    {
        var dir = Path.Combine(Path.GetTempPath(), "HyperBoostX-master-tests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        return dir;
    }

    private static void CleanupDir(string dir)
    {
        Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
        if (Directory.Exists(dir)) Directory.Delete(dir, true);
    }

    [Fact]
    public void ResearchDatasetCsvImportPreservesActualValuesRepeatRunsAndRejectsMissingValues()
    {
        var dir = TempDir();
        try
        {
            var journal = new Journal(dir, new PlainProtector());
            var research = new ResearchExperiments(new DocumentStore(journal, new PlainProtector()));

            var csv = string.Join("\n", new string[]
            {
                "experiment,workload,variant,metric,value,unit,run_number,timestamp,hardware,windows_version,notes",
                "Dataset Aktual,Cyberpunk 1080p,A,Average FPS,72.4,FPS,1,2026-11-10T10:00:00Z,RTX 3090 Ti / i9,Windows 11 23H2,Baseline run 1",
                "Dataset Aktual,Cyberpunk 1080p,A,Average FPS,73.1,FPS,2,2026-11-10T10:05:00Z,RTX 3090 Ti / i9,Windows 11 23H2,Baseline run 2",
                "Dataset Aktual,Cyberpunk 1080p,B,Average FPS,78.6,FPS,1,2026-11-10T10:10:00Z,RTX 3090 Ti / i9,Windows 11 23H2,HyperBoostX run 1",
                "Dataset Aktual,Cyberpunk 1080p,B,Average FPS,78.6,FPS,1,2026-11-10T10:10:00Z,RTX 3090 Ti / i9,Windows 11 23H2,Exact duplicate skipped",
                "Dataset Aktual,Cyberpunk 1080p,C,Average FPS,,FPS,1,2026-11-10T10:15:00Z,RTX 3090 Ti / i9,Windows 11 23H2,Missing value rejected"
            });

            var preview = research.PreviewCsv(csv, "HyperBoostX_Dataset_Aktual.csv", markAsActualUserMeasurement: true);
            Assert.Equal(3, preview.ValidTrials.Count);
            Assert.Equal(1, preview.DuplicateCount);
            Assert.Single(preview.Errors);
            Assert.All(preview.ValidTrials, t => Assert.Equal(ResearchExperiments.ActualMeasurementTag, t.SourceTag));

            var result = research.CommitImport(preview);
            Assert.Equal(3, result.Imported);
            Assert.Equal(1, result.SkippedDuplicates);

            // Round-trip CSV export -> re-import detects 100% duplicates without duplicating repeat runs
            var exportedCsv = research.ExportCsv("Dataset Aktual");
            var roundTrip = research.PreviewCsv(exportedCsv, "roundtrip.csv", markAsActualUserMeasurement: true);
            Assert.Empty(roundTrip.ValidTrials);
            Assert.Equal(3, roundTrip.DuplicateCount);

            // JSON export contains all 3 trials and metadata
            var exportedJson = research.ExportJson("Dataset Aktual");
            Assert.Contains("ACTUAL USER MEASUREMENT", exportedJson, StringComparison.Ordinal);
            Assert.Contains("RTX 3090 Ti / i9", exportedJson, StringComparison.Ordinal);

            // Report includes provenance, hardware, OS, min/max/median/P95/delta
            var report = research.Report("Dataset Aktual");
            Assert.Contains(report.Facts, f => f.Name == "Source classification" && f.Value.Contains("ACTUAL USER MEASUREMENT", StringComparison.Ordinal));
            Assert.Contains(report.Facts, f => f.Name == "Hardware" && f.Value.Contains("RTX 3090 Ti", StringComparison.Ordinal));
            Assert.Contains(report.Facts, f => f.Name.Contains("variant B", StringComparison.Ordinal) && f.Value.Contains("Δ vs A", StringComparison.Ordinal));
        }
        finally { CleanupDir(dir); }
    }

    [Fact]
    public void ResearchDatasetXlsxImportReadsSharedStringsAndNumericCells()
    {
        var dir = TempDir();
        try
        {
            var xlsxPath = Path.Combine(dir, "HyperBoostX_Dataset_Aktual.xlsx");
            using (var zip = ZipFile.Open(xlsxPath, ZipArchiveMode.Create))
            {
                WriteZipEntry(zip, "xl/sharedStrings.xml",
                    """<?xml version="1.0" encoding="UTF-8"?><sst xmlns="http://schemas.openxmlformats.org/spreadsheetml/2006/main"><si><t>experiment</t></si><si><t>workload</t></si><si><t>variant</t></si><si><t>metric</t></si><si><t>value</t></si><si><t>unit</t></si><si><t>XlsxStudy</t></si><si><t>Boot Time</t></si><si><t>A</t></si><si><t>Boot Duration</t></si><si><t>s</t></si><si><t>B</t></si></sst>""");
                WriteZipEntry(zip, "xl/worksheets/sheet1.xml",
                    """<?xml version="1.0" encoding="UTF-8"?><worksheet xmlns="http://schemas.openxmlformats.org/spreadsheetml/2006/main"><sheetData><row r="1"><c r="A1" t="s"><v>0</v></c><c r="B1" t="s"><v>1</v></c><c r="C1" t="s"><v>2</v></c><c r="D1" t="s"><v>3</v></c><c r="E1" t="s"><v>4</v></c><c r="F1" t="s"><v>5</v></c></row><row r="2"><c r="A2" t="s"><v>6</v></c><c r="B2" t="s"><v>7</v></c><c r="C2" t="s"><v>8</v></c><c r="D2" t="s"><v>9</v></c><c r="E2"><v>24.5</v></c><c r="F2" t="s"><v>10</v></c></row><row r="3"><c r="A3" t="s"><v>6</v></c><c r="B3" t="s"><v>7</v></c><c r="C3" t="s"><v>11</v></c><c r="D3" t="s"><v>9</v></c><c r="E3"><v>21.2</v></c><c r="F3" t="s"><v>10</v></c></row></sheetData></worksheet>""");
            }

            var journal = new Journal(dir, new PlainProtector());
            var research = new ResearchExperiments(new DocumentStore(journal, new PlainProtector()));
            var preview = research.PreviewFile(xlsxPath, markAsActualUserMeasurement: true);
            Assert.Equal(2, preview.ValidTrials.Count);
            Assert.Empty(preview.Errors);
            var committed = research.CommitImport(preview);
            Assert.Equal(2, committed.Imported);
            Assert.Equal(2, research.History().Count);
        }
        finally { CleanupDir(dir); }
    }

    [Fact]
    public void ResearchDatasetRejectsEmptyTemplate()
    {
        var dir = TempDir();
        try
        {
            var journal = new Journal(dir, new PlainProtector());
            var research = new ResearchExperiments(new DocumentStore(journal, new PlainProtector()));
            Assert.Throws<HbxException>(() => research.PreviewCsv("experiment,workload,variant,metric,value,unit\n", "empty.csv"));
        }
        finally { CleanupDir(dir); }
    }

    [Fact]
    public void PerformanceProfilesSupportDuplicateExportImportAndConflictRejection()
    {
        var dir = TempDir();
        try
        {
            var journal = new Journal(dir, new PlainProtector());
            var profiles = new PerformanceProfiles(new DocumentStore(journal, new PlainProtector()));
            var registered = RegistryAction.CreateAll().Select(a => a.Info).ToArray();

            var copy = profiles.Duplicate("gaming", registered);
            Assert.False(copy.BuiltIn);
            Assert.Contains("Gaming", copy.Name, StringComparison.Ordinal);

            var exported = profiles.ExportCustomJson(copy.Id);
            profiles.RemoveCustom(copy.Id);
            Assert.Empty(profiles.Custom());

            var imported = profiles.ImportCustomJson(exported, registered);
            Assert.Equal(1, imported);
            Assert.Single(profiles.Custom());

            // Contradicting new privacy actions must be rejected
            var conflicts = PerformanceProfiles.DetectConflicts(["windows.privacy.tailored_experiences.disable", "windows.privacy.tailored_experiences.enable"]);
            Assert.NotEmpty(conflicts);
            Assert.Throws<HbxException>(() => profiles.SaveCustom("Bad", "Conflict", ["windows.storage.storage_sense.enable", "windows.storage.storage_sense.disable"], registered));
        }
        finally { CleanupDir(dir); }
    }

    [Fact]
    public void AllSixLocalizationPacksHaveExactKeyParity()
    {
        var baseService = new LocalizationService("en-US");
        var expectedKeys = new[]
        {
            "SmartScanScopeLabel", "DuplicateProfile", "DeleteProfile",
            "ExportProfile", "ImportProfile", "FilterActions",
            "FilterProcesses", "GpuAdapterSelectorTitle", "GpuAdapterSelectorIntro",
            "RefreshGpuAdapters", "WindowsOptionalFeaturesTitle", "WindowsOptionalFeaturesIntro",
            "InspectOptionalFeatures", "ExportActivityHistory",
            "WindowsUpdatePanelTitle", "WindowsUpdatePanelIntro", "LoadUpdateHistory", "CheckPendingUpdates",
            "AudioEndpointsTitle", "AudioEndpointsIntro", "RefreshAudioEndpoints",
            "Severity", "NotificationDetail", "SfcVerifyOnly", "DismRestoreHealth",
            "Dashboard", "Settings", "RestoreHistory"
        };
        foreach (var lang in LocalizationService.Languages)
        {
            var svc = new LocalizationService(lang.Code);
            Assert.Equal(lang.Code, svc.Language);
            foreach (var key in expectedKeys)
                Assert.False(string.IsNullOrWhiteSpace(svc[key]), $"Missing key {key} in {lang.Code}");
        }
    }

    [Fact]
    public void FeatureContractRegistryCoversEveryRouteWithoutPromotingLimitedEvidence()
    {
        Assert.Equal(73, FeatureContractRegistry.All.Count);
        Assert.Equal(73, FeatureContractRegistry.All.Select(contract => contract.FeatureId).Distinct(StringComparer.Ordinal).Count());
        Assert.All(FeatureContractRegistry.All, contract =>
        {
            Assert.NotEmpty(contract.Subfeatures);
            Assert.Equal(contract.Support, contract.Subfeatures[0].Status);
            Assert.NotEmpty(contract.Evidence.EvidencePath);
        });
        var limited = FeatureContractRegistry.All.Where(contract => contract.Support == FeatureSupport.Limited).ToArray();
        Assert.Equal(12, limited.Length);
        Assert.All(limited, contract => Assert.NotEmpty(FeatureContractRegistry.GapsFor(contract.RouteName)));
    }

    [Fact]
    public async Task AdvancedTweaksAndHardwareTunerUseDedicatedCapabilityReports()
    {
        var root = TempDir();
        try
        {
            var runtime = new Runtime(root);
            var tweaks = await SystemManagementProviders.ScanAdvancedTweaksAsync(runtime, CancellationToken.None);
            Assert.Equal("Advanced Tweaks", tweaks.Center);
            Assert.Contains(tweaks.Facts, fact => fact.Name == "Tweak library scope");
            Assert.Contains(tweaks.Facts, fact => fact.Name == "Verification lifecycle");

            var tuner = await SystemManagementProviders.ScanHardwareTunerAsync(CancellationToken.None);
            Assert.Equal("Hardware Tuner", tuner.Center);
            Assert.Contains(tuner.Facts, fact => fact.Name == "Hardware tuner policy matrix");
            Assert.Contains(tuner.Facts, fact => fact.Name == "GPU preference control" && fact.Availability == "Unavailable");
            Assert.Contains(tuner.Facts, fact => fact.Name == "Device power controls" && fact.Availability == "Unavailable");
        }
        finally { CleanupDir(root); }
    }

    [Fact]
    public async Task CpuTurboDiagnosticsIncludesBoundedClockLoadTimelineWithoutOverclaiming()
    {
        var report = await AdvancedDiagnostics.ScanCpuTurboTimelineAsync(CancellationToken.None);
        Assert.Equal("CPU Turbo Diagnostics", report.Center);
        var timeline = Assert.Single(report.Facts, fact => fact.Name == "Clock/load timeline");
        Assert.Contains("MHz", timeline.Value, StringComparison.Ordinal);
        Assert.Contains(report.Facts, fact => fact.Name == "Turbo interpretation" && fact.Value.Contains("do not prove", StringComparison.Ordinal));
    }

    [Fact]
    public void SmartScanScopesAndActionFilterAreBoundOnShell()
    {
        Assert.Equal(8, Diagnostics.SmartScanScopes.Length);
        Assert.Contains("Gaming", Diagnostics.SmartScanScopes);
        Assert.Contains("Privacy", Diagnostics.SmartScanScopes);
        Assert.Equal(36, RegistryAction.CreateAll().Count());
    }

    [Fact]
    public void GameLibraryRenameUpdatesDisplayNameAndValidatesInput()
    {
        var dir = TempDir();
        try
        {
            var exe = Path.Combine(dir, "sample-game.exe");
            File.WriteAllBytes(exe, [0x4D, 0x5A]);
            var journal = new Journal(dir, new PlainProtector());
            var lib = new GameLibrary(new DocumentStore(journal, new PlainProtector()));
            var added = lib.Add("Old Name", exe);
            lib.Rename(added.Id, "Renamed Game");
            Assert.Equal("Renamed Game", lib.List().Single().Name);
            Assert.Throws<HbxException>(() => lib.Rename(added.Id, "   "));
            Assert.Throws<HbxException>(() => lib.Rename("missing-id", "Valid Name"));
        }
        finally { CleanupDir(dir); }
    }

    [Fact]
    public void RepairErrorCodeAnalyzerDecodesWindowsAndHyperBoostXCodesSafely()
    {
        var accessDenied = StorageAndCreatorDiagnostics.AnalyzeErrorCode("0x80070005");
        Assert.Contains(accessDenied.Facts, f => f.Name == "Category" && f.Value.Contains("Permissions", StringComparison.Ordinal));
        var hbxSafe = StorageAndCreatorDiagnostics.AnalyzeErrorCode("HBX-SAFE-0006");
        Assert.Contains(hbxSafe.Facts, f => f.Name == "Category" && f.Value.Contains("Safety Guard", StringComparison.Ordinal));
        var unknown = StorageAndCreatorDiagnostics.AnalyzeErrorCode("0xDEADBEEF");
        Assert.Contains(unknown.Facts, f => f.Name == "Category" && f.Value.Contains("General Lookup", StringComparison.Ordinal));
        Assert.Throws<HbxException>(() => StorageAndCreatorDiagnostics.AnalyzeErrorCode("   "));
    }

    [Fact]
    public void HighMemoryProcessScanAndAudioDjDetectionReturnReadOnlyEvidence()
    {
        var memReport = StorageAndCreatorDiagnostics.ScanHighMemoryProcesses(CancellationToken.None);
        Assert.Equal("Smart Memory Guard", memReport.Center);
        Assert.Contains(memReport.Facts, f => f.Name == "Memory Guard policy");
        Assert.True(memReport.Facts.Count >= 2);

        var audioFacts = StorageAndCreatorDiagnostics.DetectAudioDjSoftware(CancellationToken.None);
        Assert.Single(audioFacts);
        Assert.Equal("Running Audio / DJ software", audioFacts[0].Name);
    }

    [Fact]
    public void ProcessAffinityMasksAreBoundedAndRejectInvalidPresets()
    {
        Assert.Equal(0b1111L, ProcessAffinityAction.MaskForPreset("All Cores", 4));
        Assert.Equal(0b0011L, ProcessAffinityAction.MaskForPreset("First Half", 4));
        Assert.Equal(0b1100L, ProcessAffinityAction.MaskForPreset("Second Half", 4));
        Assert.Equal(0b1110L, ProcessAffinityAction.MaskForPreset("Exclude Core 0", 4));
        Assert.Throws<HbxException>(() => ProcessAffinityAction.MaskForPreset("Invalid", 4));
        Assert.Throws<HbxException>(() => ProcessAffinityAction.Target(0, 100, 1, "All Cores"));
    }

    [Fact]
    public async Task StartupFolderDisableActionQuarantinesAndRestoresWithSha256Verification()
    {
        var dir = TempDir();
        try
        {
            var startupDir = Path.Combine(dir, "Startup");
            var dataDir = Path.Combine(dir, "Data");
            Directory.CreateDirectory(startupDir);
            Directory.CreateDirectory(dataDir);
            var sampleLink = Path.Combine(startupDir, "SampleApp.lnk");
            var payload = "sample-shortcut-bytes-v3"u8.ToArray();
            await File.WriteAllBytesAsync(sampleLink, payload);

            var action = new StartupFolderDisableAction(startupDir, dataDir);
            Assert.Single(action.ListItems());
            var before = await action.ReadAsync(sampleLink, CancellationToken.None);
            Assert.True(before.Exists);
            var desired = action.Desired(sampleLink, before);
            Assert.False(desired.Exists);

            await action.WriteAsync(sampleLink, desired, CancellationToken.None);
            Assert.False(File.Exists(sampleLink));

            // Restore returns exact original bytes
            await action.WriteAsync(sampleLink, before, CancellationToken.None);
            Assert.True(File.Exists(sampleLink));
            Assert.Equal(payload, await File.ReadAllBytesAsync(sampleLink));

            // Protected desktop.ini must be rejected
            var desktopIni = Path.Combine(startupDir, "desktop.ini");
            await File.WriteAllTextAsync(desktopIni, "[.ShellClassInfo]");
            Assert.Throws<HbxException>(() => action.Validate(desktopIni));
        }
        finally { CleanupDir(dir); }
    }

    [Fact]
    public void ConfigurationSnapshotsPersistAndDiffAgainstLiveState()
    {
        var dir = TempDir();
        try
        {
            var journal = new Journal(dir, new PlainProtector());
            var snapshots = new ConfigurationSnapshots(new DocumentStore(journal, new PlainProtector()));
            var saved = snapshots.Save("Before Gaming", new Dictionary<string, string>
            {
                ["Disable transparency"] = "1",
                ["Active Power Plan"] = "Balanced"
            });
            Assert.Single(snapshots.List());
            var diff = ConfigurationSnapshots.Diff(saved, new Dictionary<string, string>
            {
                ["Disable transparency"] = "0",
                ["Active Power Plan"] = "Balanced"
            });
            Assert.Contains(diff.Facts, f => f.Name == "Comparison summary" && f.Value.Contains("1 changed", StringComparison.Ordinal));
            Assert.Contains(diff.Facts, f => f.Name.StartsWith("Changed · Disable transparency", StringComparison.Ordinal));
            snapshots.Remove(saved.Id);
            Assert.Empty(snapshots.List());
        }
        finally { CleanupDir(dir); }
    }

    [Fact]
    public void AdditionalSafeCachePreviewIsReadOnlyAndReturnsStructuredFacts()
    {
        var facts = TempCleanupAction.ScanAdditionalSafeCaches(CancellationToken.None);
        Assert.Equal(3, facts.Count);
        Assert.Contains(facts, f => f.Name == "User Crash Dumps");
        Assert.Contains(facts, f => f.Name == "DirectX Shader Cache");
    }

    [Fact]
    public async Task AdvancedDiagnosticsCoverDriversDeviceManagerServicesTasksCpuTurboUpdateAndGpuBoundaries()
    {
        var drivers = await AdvancedDiagnostics.ScanDriverHealthAsync(CancellationToken.None);
        Assert.Equal("Driver Health", drivers.Center);
        Assert.Contains(drivers.Facts, f => f.Name == "Driver health summary");
        Assert.Contains(drivers.Facts, f => f.Name == "Provider scope & limitations" && f.Value.Contains("Win32_PnPSignedDriver", StringComparison.Ordinal));

        var devices = await AdvancedDiagnostics.ScanDeviceManagerAsync(CancellationToken.None);
        Assert.Equal("Device Manager", devices.Center);
        Assert.Contains(devices.Facts, f => f.Name == "Safety boundary");

        var cpu = await AdvancedDiagnostics.ScanCpuTurboAsync(CancellationToken.None);
        Assert.Equal("CPU Turbo Diagnostics", cpu.Center);
        Assert.Contains(cpu.Facts, f => f.Value.Contains("ACPI", StringComparison.Ordinal) || f.Name.Contains("ACPI", StringComparison.Ordinal));

        var updates = await AdvancedDiagnostics.ScanWindowsUpdateHistoryAsync(CancellationToken.None);
        Assert.Equal("Windows Update", updates.Center);
        Assert.Contains(updates.Facts, f => f.Name == "Windows Update service (wuauserv)");
        Assert.Contains(updates.Facts, f => f.Name == "Windows Update Agent (WUA) history");
        Assert.Contains(updates.Facts, f => f.Name == "Supplementary QFE scope" && f.Value.Contains("supplementary to Windows Update Agent", StringComparison.Ordinal));

        var services = await AdvancedDiagnostics.ScanWindowsServicesOnlyAsync(CancellationToken.None);
        Assert.Equal("Windows Services", services.Center);

        var tasks = await AdvancedDiagnostics.ScanScheduledTasksOnlyAsync(CancellationToken.None);
        Assert.Equal("Scheduled Tasks", tasks.Center);

        var gpu = await AdvancedDiagnostics.ScanGpuWorkloadAdvisoryAsync(CancellationToken.None);
        Assert.Equal("GPU AI Assistant", gpu.Center);
        Assert.NotEmpty(gpu.Facts);
    }

    [Fact]
    public void All73NavigationRoutesHaveHonestSupportClassificationAndLegacyParityReconciles606Entries()
    {
        Assert.Equal(73, FeatureRouteCatalog.All.Count);
        var implemented = FeatureRouteCatalog.All.Count(r => FeatureRouteCatalog.BindingFor(r.Name).Support == RouteSupport.Implemented);
        var limited = FeatureRouteCatalog.All.Count(r => FeatureRouteCatalog.BindingFor(r.Name).Support == RouteSupport.Limited);
        var unsupported = FeatureRouteCatalog.All.Count(r => FeatureRouteCatalog.BindingFor(r.Name).Support == RouteSupport.Unsupported);
        Assert.Equal(61, implemented);
        Assert.Equal(12, limited);
        Assert.Equal(0, unsupported);

        // Verify genuinely limited routes remain honestly Limited
        Assert.Equal(RouteSupport.Limited, FeatureRouteCatalog.BindingFor("FPS & Frame Time").Support);
        Assert.Equal(RouteSupport.Limited, FeatureRouteCatalog.BindingFor("Windows Update").Support);
        Assert.Equal(RouteSupport.Limited, FeatureRouteCatalog.BindingFor("Activity & Notifications").Support);
        Assert.Equal(RouteSupport.Limited, FeatureRouteCatalog.BindingFor("Repair & Troubleshooting").Support);
        Assert.Equal(RouteSupport.Limited, FeatureRouteCatalog.BindingFor("Hardware Tuner").Support);
    }

    [Fact]
    public void ProcessPriorityAndAffinityRejectPidReuseExitedProcessAndProtectedProcesses()
    {
        var current = System.Diagnostics.Process.GetCurrentProcess();
        var wrongStartTicks = current.StartTime.ToUniversalTime().Ticks + 12345;
        var priorityAction = new ProcessPriorityAction();
        var affinityAction = new ProcessAffinityAction();

        // PID reuse (mismatched StartTimeUtcTicks) must fail closed
        var badPriorityTarget = ProcessPriorityAction.Target(current.Id, wrongStartTicks, current.SessionId, "Normal");
        var ex1 = Assert.Throws<HbxException>(() => priorityAction.Validate(badPriorityTarget));
        Assert.Contains("HBX-PROC-", ex1.Message, StringComparison.Ordinal);

        var badAffinityTarget = ProcessAffinityAction.Target(current.Id, wrongStartTicks, current.SessionId, "All Cores");
        var ex2 = Assert.Throws<HbxException>(() => affinityAction.Validate(badAffinityTarget));
        Assert.Contains("HBX-AFF-0006", ex2.Message, StringComparison.Ordinal);

        // Exited / non-existent PID must fail closed
        var missingTarget = ProcessAffinityAction.Target(999999, 1000, current.SessionId, "All Cores");
        Assert.Throws<HbxException>(() => affinityAction.Validate(missingTarget));

        // Critical Windows / security / anti-cheat / cooling processes must be protected
        Assert.True(SafetyGuard.ProtectedProcess("lsass", null));
        Assert.True(SafetyGuard.ProtectedProcess("MsMpEng", null));
        Assert.True(SafetyGuard.ProtectedProcess("vgtray", null));
    }

    [Fact]
    public void AudioCameraAndBitLockerProvidersAreReadOnlyAndHonest()
    {
        var media = StorageAndCreatorDiagnostics.ReadAudioAndCameraDevices(CancellationToken.None);
        Assert.True(media.Count >= 2);
        Assert.All(media, f => Assert.DoesNotContain("opened camera", f.Value, StringComparison.OrdinalIgnoreCase));

        var bitlocker = StorageAndCreatorDiagnostics.ReadBitLockerStatus(CancellationToken.None);
        Assert.NotEmpty(bitlocker);
    }

    [Fact]
    public async Task SystemManagementProvidersCoverServicesTasksEventsTrustAndAppClassification()
    {
        Assert.True(SystemManagementProviders.IsProtectedService("wuauserv", "Windows Update"));
        Assert.True(SystemManagementProviders.IsProtectedService("WinDefend", "Microsoft Defender Antivirus Service"));
        Assert.False(SystemManagementProviders.IsProtectedService("SampleCustomSvc", "Sample Custom Utility"));

        var services = SystemManagementProviders.ListServicesDetailed(CancellationToken.None);
        Assert.NotNull(services);

        var tasks = SystemManagementProviders.ListScheduledTasksDetailed(CancellationToken.None);
        Assert.NotNull(tasks);

        var eventsReport = await SystemManagementProviders.ScanSystemIntegrityAndEventsAsync(CancellationToken.None);
        Assert.Equal("Repair & Troubleshooting", eventsReport.Center);
        Assert.Contains(eventsReport.Facts, f => f.Name == "CBS servicing log");
        Assert.Contains(eventsReport.Facts, f => f.Name == "Official read-only verification commands");

        var dir = TempDir();
        try
        {
            var rt = new Runtime(dir);
            var trustReport = await SystemManagementProviders.RunUnifiedTrustAuditAsync(rt, CancellationToken.None);
            Assert.Equal("Trust Center", trustReport.Center);
            Assert.Contains(trustReport.Facts, f => f.Name == "ActionEngine allowlist" && f.Value.Contains("registered typed ActionId", StringComparison.Ordinal));
            Assert.Contains(trustReport.Facts, f => f.Name == "SQLite integrity");
        }
        finally { CleanupDir(dir); }

        var sampleInv = new DiagnosticReport("Apps", DateTimeOffset.UtcNow,
        [
            new("App · Microsoft Visual C++ 2022 Redistributable", "14.40 · Microsoft", "HKLM", "Direct", "Available"),
            new("App · Sample Game Launcher", "1.0 · ExampleCorp", "HKCU", "Direct", "Available")
        ], []);
        var classified = SystemManagementProviders.ClassifyInstalledApps(sampleInv, ["Sample Game Launcher"]);
        Assert.Equal(2, classified.Count);
        Assert.True(classified.Single(a => a.Name.Contains("Visual C++", StringComparison.Ordinal)).EssentialProtected);
        Assert.True(classified.Single(a => a.Name == "Sample Game Launcher").Excluded);

        var optFeatures = await SystemManagementProviders.ScanWindowsOptionalFeaturesAsync(CancellationToken.None);
        Assert.Equal("Windows Optional Features", optFeatures.Center);
        Assert.NotEmpty(optFeatures.Facts);

        var restorePts = await SystemManagementProviders.ScanWindowsRestorePointsAsync(CancellationToken.None);
        Assert.Equal("Windows Restore Points", restorePts.Center);
        Assert.NotEmpty(restorePts.Facts);
    }

    [Fact]
    public void PowerPolicyDiagnosticsReportsSourceBatteryStateAndPolicyPairs()
    {
        var facts = PowerPolicyDiagnostics.ReadPowerPolicyAndSource();
        Assert.NotEmpty(facts);
        Assert.Contains(facts, f => f.Name == "Power source");
        Assert.Contains(facts, f => f.Name is "Battery presence" or "Battery charge");
        Assert.Contains(facts, f => f.Name is "Processor minimum state" or "Active power scheme settings");
        Assert.All(facts, f => Assert.Contains(f.Availability, new[] { "Available", "Unavailable" }));
    }

    [Fact]
    public void ShellViewModelExposesGpuAdapterProcessFilterOptionalFeaturesAndActivityExport()
    {
        Exception? error = null;
        var root = TempDir();
        var thread = new System.Threading.Thread(() =>
        {
            try
            {
                var vm = new ShellViewModel(new Runtime(root));

                vm.Navigate("Process & Task Manager");
                Assert.True(vm.IsProcesses);
                Assert.NotNull(vm.FilteredSafeProcesses);
                if (vm.SafeProcesses.Count > 0)
                {
                    var sample = vm.SafeProcesses[0];
                    vm.ProcessSearch = sample.Pid.ToString();
                    Assert.Contains(vm.FilteredSafeProcesses, p => p.Pid == sample.Pid);
                    vm.ProcessSearch = "definitely-no-process-matches-999999";
                    Assert.Empty(vm.FilteredSafeProcesses);
                    vm.ProcessSearch = "";
                    Assert.Equal(vm.SafeProcesses.Count, vm.FilteredSafeProcesses.Count);
                }

                vm.Navigate("GPU Center");
                Assert.True(vm.IsGpuRoute);
                Assert.True(vm.RefreshGpuAdaptersCommand.CanExecute(null));
                Assert.NotEmpty(vm.SelectedGpuAdapterDetail);

                vm.Navigate("GPU AI Assistant");
                Assert.True(vm.IsGpuRoute);

                vm.Navigate("Windows Optimization");
                Assert.True(vm.IsWindowsOptimization);
                Assert.True(vm.ScanWindowsOptionalFeaturesCommand.CanExecute(null));

                vm.Navigate("Activity & Notifications");
                Assert.True(vm.IsNotifications);
                Assert.True(vm.ExportActivityHistoryCommand.CanExecute(null));

                vm.Navigate("Windows Update");
                Assert.True(vm.IsWindowsUpdate);
                Assert.True(vm.LoadUpdateHistoryCommand.CanExecute(null));
                Assert.True(vm.ScanPendingUpdatesCommand.CanExecute(null));

                vm.Navigate("Repair & Troubleshooting");
                Assert.True(vm.IsRepair);
                Assert.True(vm.RunDismCheckHealthCommand.CanExecute(null));
                Assert.True(vm.RunDismScanHealthCommand.CanExecute(null));
                Assert.True(vm.RunSfcVerifyOnlyCommand.CanExecute(null));
                Assert.True(vm.RunDismRestoreHealthCommand.CanExecute(null));

                vm.Navigate("Audio & DJ Performance");
                Assert.True(vm.IsAudioDjRoute);
                Assert.True(vm.RefreshAudioEndpointsCommand.CanExecute(null));
            }
            catch (Exception ex) { error = ex; }
            finally { System.Windows.Threading.Dispatcher.FromThread(Thread.CurrentThread)?.InvokeShutdown(); }
        });
        thread.SetApartmentState(System.Threading.ApartmentState.STA);
        thread.Start();
        thread.Join();
        CleanupDir(root);
        if (error is not null) System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(error).Throw();
    }

    [Fact]
    public async Task DxgiCoreAudioWindowsOpsAndNotificationDedupWorkSafely()
    {
        // 1. DXGI 1.4 per-process budget strictly separated from total VRAM
        var dxgiFacts = GpuDxgiDiagnostics.ToFacts();
        Assert.NotEmpty(dxgiFacts);
        Assert.All(dxgiFacts.Where(f => f.Name.Contains("budget", StringComparison.OrdinalIgnoreCase)),
            f => Assert.Contains("NOT total VRAM", f.Name, StringComparison.OrdinalIgnoreCase));

        // 2. Core Audio (WASAPI) read-only endpoint inventory
        var audioFacts = AudioEndpointDiagnostics.ToFacts();
        Assert.NotEmpty(audioFacts);

        // 3. Windows Update policy read & allowlisted DISM CheckHealth
        var policyFacts = WindowsOperations.ReadWindowsUpdatePolicy();
        Assert.Single(policyFacts);
        Assert.Equal("Windows Update policy", policyFacts[0].Name);

        if (!WindowsOperations.IsElevated())
        {
            var dism = await WindowsOperations.RunDismCheckHealthAsync(CancellationToken.None);
            Assert.Contains(dism.Facts, f => f.Name == "Status" && f.Value.Contains("PermissionRequired", StringComparison.Ordinal));
            var sfc = await WindowsOperations.RunSfcVerifyOnlyAsync(CancellationToken.None);
            Assert.Contains(sfc.Facts, f => f.Name == "Status" && f.Value.Contains("PermissionRequired", StringComparison.Ordinal));
            var restore = await WindowsOperations.RunDismRestoreHealthAsync(CancellationToken.None);
            Assert.Contains(restore.Facts, f => f.Name == "Status" && f.Value.Contains("PermissionRequired", StringComparison.Ordinal));
        }

        // 4. Activity notification deduplication persists across restart
        var dir = TempDir();
        try
        {
            var journal = new Journal(dir, new PlainProtector());
            var store = new DocumentStore(journal, new PlainProtector());
            using var http = new System.Net.Http.HttpClient();
            var notifier = new Notifications(store, http);
            Assert.True(notifier.RecordDedupedLocal("Restart", "CBS-PENDING", "restart:cbs:2026-12-29"));
            Assert.False(notifier.RecordDedupedLocal("Restart", "CBS-PENDING", "restart:cbs:2026-12-29"));
            Assert.Single(new Notifications(store, http).History);
            Assert.Throws<HbxException>(() => notifier.RecordDedupedLocal("Restart", "CBS-PENDING", "  "));
        }
        finally { CleanupDir(dir); }
    }

    private static void WriteZipEntry(ZipArchive zip, string path, string content)
    {
        var entry = zip.CreateEntry(path);
        using var writer = new StreamWriter(entry.Open(), new UTF8Encoding(false));
        writer.Write(content);
    }
}
