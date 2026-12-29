using System.IO;
using System.Text;
using HyperBoostX.Core;
using HyperBoostX.Windows;
using Xunit;

namespace HyperBoostX.Tests;

public sealed class EmbeddedSdkProvidersTests : IDisposable
{
    private readonly string _tempDir = Path.Combine(Path.GetTempPath(), "hbx-sdk-tests-" + Guid.NewGuid().ToString("N")[..8]);

    public EmbeddedSdkProvidersTests() => Directory.CreateDirectory(_tempDir);

    public void Dispose()
    {
        try { if (Directory.Exists(_tempDir)) Directory.Delete(_tempDir, true); } catch { }
    }

    [Fact]
    public async Task NvidiaNvmlAndAmdAdlxReportRealTelemetryOrHonestHardwareUnavailable()
    {
        var nvml = await new NvidiaNvmlProvider().QueryAsync(CancellationToken.None);
        Assert.NotEmpty(nvml.Facts);
        Assert.True(nvml.Status is CapabilityStatus.EmbeddedSdkReady or CapabilityStatus.HardwareUnavailable);
        if (nvml.Status == CapabilityStatus.EmbeddedSdkReady)
        {
            Assert.NotNull(nvml.Data);
            Assert.NotEmpty(nvml.Data!);
            Assert.False(string.IsNullOrWhiteSpace(nvml.Data![0].Name));
            Assert.False(string.IsNullOrWhiteSpace(nvml.Data![0].DriverVersion));
        }

        var adlx = await new AmdAdlxProvider().QueryAsync(CancellationToken.None);
        Assert.NotEmpty(adlx.Facts);
        Assert.True(adlx.Status is CapabilityStatus.EmbeddedSdkReady or CapabilityStatus.HardwareUnavailable);
    }

    [Fact]
    public async Task HardwareSensorProviderUsesLibreHardwareMonitorWithoutFabricatingValues()
    {
        var result = await new HardwareSensorProvider().SampleAsync(CancellationToken.None);
        Assert.NotNull(result.Data);
        Assert.NotEmpty(result.Facts);
        Assert.True(result.Status is CapabilityStatus.EmbeddedSdkReady or CapabilityStatus.PermissionRequired or CapabilityStatus.HardwareUnavailable);
        foreach (var sensor in result.Data!.Sensors)
        {
            if (sensor.Value.HasValue)
            {
                Assert.False(double.IsNaN(sensor.Value.Value));
                Assert.False(double.IsInfinity(sensor.Value.Value));
            }
        }
    }

    [Fact]
    public async Task EtwPresentMonAndFrameTimingProvidersReportRealGuidAndCaptureOrHonestStatus()
    {
        Assert.Equal(new Guid("CA11C036-0102-4A2D-A6AD-F03CFED5D3C9"), EtwTraceProvider.MicrosoftWindowsDxgiProviderGuid);

        var etw = await new EtwTraceProvider().ProbeDxgiEtwAsync(CancellationToken.None);
        Assert.NotNull(etw.Data);
        Assert.Equal(EtwTraceProvider.MicrosoftWindowsDxgiProviderGuid, etw.Data!.ProviderGuid);
        Assert.True(etw.Status is CapabilityStatus.EmbeddedSdkReady or CapabilityStatus.PermissionRequired);

        var csvPath = Path.Combine(_tempDir, "framelab.csv");
        var ft = await new FrameTimingProvider().CaptureBestAvailableAsync(0, "DesktopCompositor", TimeSpan.FromMilliseconds(500), csvPath, CancellationToken.None);
        Assert.NotNull(ft.Data);
        Assert.NotEmpty(ft.Facts);
        if (ft.IsReady)
        {
            Assert.True(ft.Data!.SampleCount >= 2);
            Assert.True(ft.Data.AverageFps > 0);
            Assert.True(File.Exists(csvPath));
            var csv = File.ReadAllText(csvPath);
            Assert.Contains("MsBetweenPresents", csv);
            var html = FrameTimingProvider.ExportHtmlReport(ft.Data);
            Assert.Contains("HyperBoostX FrameLab Report", html);
            var cmp = FrameTimingProvider.CompareBeforeAfter(ft.Data, ft.Data);
            Assert.Contains("Avg FPS", cmp.Value);
        }
    }

    [Fact]
    public async Task MediaCaptureAndStreamingProvidersWorkWithoutObsGplSource()
    {
        var media = new MediaCaptureProvider();
        var cap = await media.CapturePrimaryScreenAsync(_tempDir, CancellationToken.None);
        Assert.NotEmpty(cap.Facts);
        Assert.True(cap.Status is CapabilityStatus.EmbeddedNativeReady or CapabilityStatus.HardwareUnavailable);
        if (cap.Status == CapabilityStatus.EmbeddedNativeReady)
        {
            Assert.NotNull(cap.Data?.OutputImagePath);
            Assert.True(File.Exists(cap.Data!.OutputImagePath!));
            var header = File.ReadAllBytes(cap.Data.OutputImagePath!).Take(2).ToArray();
            Assert.Equal((byte)'B', header[0]);
            Assert.Equal((byte)'M', header[1]);
            Assert.Equal(64, cap.Data.Sha256.Length);
        }

        var runtime = new Runtime(_tempDir);
        var streaming = new StreamingProvider(runtime.Documents);
        var readiness = await streaming.InspectReadinessAsync(CancellationToken.None);
        Assert.Equal(CapabilityStatus.EmbeddedNativeReady, readiness.Status);
        Assert.True(readiness.Data!.GplComponentsExcluded);
        Assert.NotEmpty(readiness.Data.AvailableEncoders);

        var custom = new StreamingProfile("custom-1080p", "Custom 1080p", "Main", "Primary Display", "WASAPI", "CPU Software", 5500, 160, 60, 1920, 1080, "mp4", DateTimeOffset.UtcNow);
        streaming.SaveProfile(custom);
        Assert.Contains(streaming.ListProfiles(), p => p.Id == "custom-1080p");
        Assert.Contains("custom-1080p", streaming.ExportProfilesJson());
    }

    [Fact]
    public async Task AudioMidiProviderEnumeratesWasapiAsioMidiAndGeneratesTestTone()
    {
        var result = await new AudioMidiProvider().EnumerateAsync(CancellationToken.None);
        Assert.Equal(CapabilityStatus.EmbeddedSdkReady, result.Status);
        Assert.NotNull(result.Data);
        Assert.Contains(result.Facts, f => f.Name.Contains("NAudio", StringComparison.OrdinalIgnoreCase));

        var tonePath = Path.Combine(_tempDir, "speaker-test.wav");
        AudioMidiProvider.GenerateSpeakerTestWav(tonePath, 440.0, 0.25);
        Assert.True(File.Exists(tonePath));
        var wav = WavPcmCodec.ReadWav(tonePath);
        Assert.Equal(44100, wav.SampleRate);
        Assert.Equal(2, wav.Channels);
        Assert.True(wav.DurationSeconds >= 0.24 && wav.DurationSeconds <= 0.26);
    }

    [Fact]
    public void DjStudioEngineAndPlaybackProviderAnalyzeBpmKeyWaveformCuesSyncAndRenderMix()
    {
        var runtime = new Runtime(_tempDir);
        // Generate a real 4-second 120 BPM pulsed A-major-ish WAV file (beats every 0.500s)
        var trackAPath = Path.Combine(_tempDir, "track-120bpm.wav");
        var trackBPath = Path.Combine(_tempDir, "track-128bpm.wav");
        WriteBeatWav(trackAPath, bpm: 120.0, durationSeconds: 4.0, baseFreq: 440.0);
        WriteBeatWav(trackBPath, bpm: 128.0, durationSeconds: 4.0, baseFreq: 261.63);

        using var dj = new DjPlaybackProvider(runtime.Documents);
        var scanned = dj.Engine.ScanMusicFolder(_tempDir);
        Assert.Equal(2, scanned.Count);

        var a = dj.AnalyzeAudioFile(trackAPath);
        var b = dj.AnalyzeAudioFile(trackBPath);
        Assert.InRange(a.Bpm, 114.0, 126.0);
        Assert.False(string.IsNullOrWhiteSpace(a.MusicalKey));
        Assert.Equal(128, a.WaveformPeaks.Count);
        Assert.NotEmpty(a.BeatGridSeconds);

        var updatedA = dj.Engine.SetHotCue(a.TrackId, 1, 1.0, "Drop");
        Assert.Single(updatedA.HotCues);
        Assert.Throws<HbxException>(() => dj.Engine.SetHotCue(a.TrackId, 9, 1.0));

        var pl = dj.Engine.SavePlaylist("Warmup Set", [a.TrackId, b.TrackId]);
        Assert.Equal(2, pl.TrackIds.Count);

        dj.Engine.LoadTrackToDeck("DeckA", a.TrackId);
        dj.Engine.LoadTrackToDeck("DeckB", b.TrackId);
        dj.Engine.SetDeckEqAndGain("DeckA", 1.0, 1.0, 1.0, 1.0);
        dj.Engine.SetCrossfader(0.0);
        var synced = dj.Engine.SyncDeckBToDeckA();
        Assert.True(synced.DeckB.SyncEnabled);
        Assert.InRange(synced.DeckB.EffectiveBpm, synced.DeckA.EffectiveBpm - 0.5, synced.DeckA.EffectiveBpm + 0.5);

        var mixPath = Path.Combine(_tempDir, "dj-mix.wav");
        var (outPath, mixDur) = dj.RenderTwoDeckMixWav(mixPath, 1.0);
        Assert.True(File.Exists(outPath));
        Assert.True(mixDur >= 0.95);

        // Library JSON export/import into fresh engine
        var exported = dj.Engine.ExportLibraryJson();
        var fresh = new DjStudioEngine();
        Assert.Equal(2, fresh.ImportLibraryJson(exported));
    }

    [Fact]
    public void DawLiteEngineSupportsMultitrackEditingMixdownUndoRedoAutosaveAndReadOnlyVst3Scan()
    {
        var runtime = new Runtime(_tempDir);
        var clipPath = Path.Combine(_tempDir, "vocal.wav");
        WriteBeatWav(clipPath, bpm: 120.0, durationSeconds: 2.0, baseFreq: 330.0);

        var daw = new DawLiteEngine(runtime.Documents, "Test Session");
        var t1 = daw.AddTrack("Lead", 0.9, -0.2);
        var t2 = daw.AddTrack("Backing", 0.7, 0.2);
        var leadClip = daw.AddClip(t1.TrackId, "Take 1", clipPath, startTimeSeconds: 0.0, trimStartSeconds: 0.2, trimEndSeconds: 1.4, fadeInSeconds: 0.1, fadeOutSeconds: 0.1, gain: 1.0, normalize: true, lowPassCutoffHz: 2000);
        daw.AddClip(t2.TrackId, "Harmony", clipPath, startTimeSeconds: 0.5, trimStartSeconds: 0.0, trimEndSeconds: 1.0, fadeInSeconds: 0.05, fadeOutSeconds: 0.05, gain: 0.8, normalize: false);
        var (left, right) = daw.SplitClip(t1.TrackId, leadClip.ClipId, 0.5);
        Assert.Equal(2, daw.CurrentProject.Tracks[0].Clips.Count);
        Assert.Contains("Part 1", left.Name);
        Assert.Contains("Part 2", right.Name);
        Assert.Equal(2, daw.CurrentProject.Tracks.Count);
        Assert.True(daw.CanUndo);

        var mixPath = Path.Combine(_tempDir, "daw-export.wav");
        var (outPath, dur, peak) = daw.ExportMixdownWav(mixPath);
        Assert.True(File.Exists(outPath));
        Assert.True(dur >= 1.45);
        Assert.True(peak > 0.05f && peak <= 1.0f);

        // Undo / Redo (reverses SplitClip cleanly)
        daw.Undo();
        Assert.Single(daw.CurrentProject.Tracks[0].Clips);
        Assert.True(daw.CanRedo);
        daw.Redo();
        Assert.Equal(2, daw.CurrentProject.Tracks[0].Clips.Count);

        // Project file save/load + DPAPI autosave recovery
        var projFile = Path.Combine(_tempDir, "session.hbxproj.json");
        daw.SaveProjectFile(projFile);
        var recovered = new DawLiteEngine(runtime.Documents);
        Assert.Equal("Test Session", recovered.CurrentProject.Name);
        Assert.Equal(2, recovered.CurrentProject.Tracks.Count);

        // Read-only VST3 discovery (never executes DLLs)
        var fakeVstRoot = Path.Combine(_tempDir, "VST3");
        Directory.CreateDirectory(Path.Combine(fakeVstRoot, "TestSynth.vst3"));
        var plugins = DawLiteEngine.DiscoverVst3PluginsReadOnly([fakeVstRoot]);
        Assert.Single(plugins);
        Assert.Equal("TestSynth", plugins[0].Name);
        Assert.Contains("NOT loaded", plugins[0].SafetyNotice);
    }

    [Fact]
    public async Task NativeBenchmarkProviderComputesRealPercentilesAndStdDev()
    {
        var provider = new NativeBenchmarkProvider();
        var cpu = await provider.RunRepeatableCpuAsync(3, CancellationToken.None);
        Assert.Equal(CapabilityStatus.EmbeddedNativeReady, cpu.Status);
        Assert.Equal(3, cpu.Data!.Iterations);
        Assert.True(cpu.Data.Mean > 0 && cpu.Data.Median > 0 && cpu.Data.P95 >= cpu.Data.Min && cpu.Data.StandardDeviation >= 0);

        var mem = await provider.RunRepeatableMemoryAsync(2, CancellationToken.None);
        Assert.Equal(CapabilityStatus.EmbeddedNativeReady, mem.Status);
        Assert.True(mem.Data!.Mean > 0);

        var cmp = NativeBenchmarkProvider.CompareBeforeAfter(cpu.Data, cpu.Data);
        Assert.Contains("Mean", cmp.Value);
    }

    [Fact]
    public void ProcessControlGuardBlocksUnconfirmedAndProtectedTargets()
    {
        var unconfirmed = ProcessControlGuard.Execute(new ProcessControlRequest(Environment.ProcessId, DateTime.UtcNow, ProcessControlOperation.Suspend, ExplicitUserConfirmation: false));
        Assert.False(unconfirmed.Succeeded);
        Assert.Equal("ConfirmationRequired", unconfirmed.Status);

        var selfBlock = ProcessControlGuard.Execute(new ProcessControlRequest(Environment.ProcessId, DateTime.UtcNow, ProcessControlOperation.Terminate, ExplicitUserConfirmation: true));
        Assert.False(selfBlock.Succeeded);
        Assert.Equal("BlockedProtectedTarget", selfBlock.Status);

        var kernelBlock = ProcessControlGuard.Execute(new ProcessControlRequest(4, DateTime.UtcNow, ProcessControlOperation.Suspend, ExplicitUserConfirmation: true));
        Assert.False(kernelBlock.Succeeded);
        Assert.Equal("BlockedProtectedTarget", kernelBlock.Status);
    }

    [Fact]
    public void ExtendedGameAndEmulatorDiscoveryFindsInstalledEmulatorFixturesReadOnly()
    {
        var fakePf = Path.Combine(_tempDir, "PF");
        var fakeLocal = Path.Combine(_tempDir, "Local");
        var fakeApp = Path.Combine(_tempDir, "Roaming");
        Directory.CreateDirectory(Path.Combine(fakeApp, "RetroArch"));
        File.WriteAllText(Path.Combine(fakeApp, "RetroArch", "retroarch.exe"), "");

        var emus = GameDiscovery.DiscoverSafeEmulators(fakePf, fakeLocal, fakeApp);
        Assert.Single(emus);
        Assert.Equal("RetroArch", emus[0].Name);
        Assert.Equal("Emulator", emus[0].Launcher);

        var (_, facts) = GameDiscovery.DiscoverExtendedLaunchersAndEmulators(CancellationToken.None);
        Assert.Contains(facts, f => f.Name.Contains("Ubisoft", StringComparison.OrdinalIgnoreCase));
        Assert.Contains(facts, f => f.Name.Contains("EA App", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void TwoGateReleaseEvaluationSeparatesProductFunctionalFromExternalQualification()
    {
        var eval = ReleaseGateCatalog.Evaluate(
            buildClean: true,
            testsPassed: true,
            zeroVulnerabilities: true,
            sbomAndPackageValid: true,
            uiSmoke73Passed: true,
            nativeProvidersVerified: true);

        Assert.True(eval.ProductFunctionalGatePassed);
        Assert.False(eval.EnvironmentQualificationGatePassed);
        Assert.Equal(ReleaseGateCatalog.VerdictCoreCompleteEnvPending, eval.Verdict);
        Assert.Equal(5, eval.Blockers.Count);
        Assert.DoesNotContain(eval.Blockers, b => b.BlockerId == "BLK-LIC-006");
        Assert.All(eval.Blockers, b =>
        {
            Assert.False(string.IsNullOrWhiteSpace(b.BlockerId));
            Assert.False(string.IsNullOrWhiteSpace(b.Owner));
            Assert.False(string.IsNullOrWhiteSpace(b.Resolution));
            Assert.False(string.IsNullOrWhiteSpace(b.VerificationCommand));
        });
    }

    [Fact]
    public void OwnerActualDatasetAnd365ReferenceSignoffVerifySha256AndParseCleanly()
    {
        var repoRoot = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", ".."));
        var csvPath = Path.Combine(repoRoot, "docs", "datasets", "HyperBoostX_Dataset_Aktual.csv");
        var xlsxPath = Path.Combine(repoRoot, "docs", "datasets", "HyperBoostX_Dataset_Aktual.xlsx");
        var signoffPath = Path.Combine(repoRoot, "docs", "registry", "technical-reference-signoff.json");
        Assert.True(File.Exists(csvPath));
        Assert.True(File.Exists(xlsxPath));
        Assert.True(File.Exists(signoffPath));

        var csvHash = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(File.ReadAllBytes(csvPath)));
        var xlsxHash = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(File.ReadAllBytes(xlsxPath)));
        Assert.Equal("76AF2E7DBC17F2367C4255962B20559E9CFF9383595FBCC0BE34484374A5581D", csvHash);
        Assert.Equal("C7885EE35578ACF5D290EE9D8EC9F2D08178EABD175A9BA8C6DF606B36F3161C", xlsxHash);

        var lines = File.ReadAllLines(csvPath);
        Assert.Equal(9, lines.Length); // header + 8 A/B rows
        Assert.StartsWith("record_id,condition,metric,value,unit", lines[0]);

        using var doc = System.Text.Json.JsonDocument.Parse(File.ReadAllText(signoffPath));
        Assert.Equal(365, doc.RootElement.GetProperty("totalAssignments").GetInt32());
        Assert.Equal(0, doc.RootElement.GetProperty("deletedRequirements").GetInt32());
        Assert.Equal(73, doc.RootElement.GetProperty("menusCovered").GetInt32());
    }

    [Fact]
    public void MultiSizeWindowsIconAssetCoversAllTenStandardSizesAndBrandPngs()
    {
        var repoRoot = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", ".."));
        var brandDir = Path.Combine(repoRoot, "src", "HyperBoostX.App", "Assets", "Brand");
        var brandIco = Path.Combine(brandDir, "HyperBoostX-V3.ico");
        var appIco = Path.Combine(repoRoot, "src", "HyperBoostX.App", "Assets", "HyperBoostX.ico");
        var pkgIco = Path.Combine(repoRoot, "packaging", "HyperBoostX.ico");
        Assert.True(File.Exists(brandIco));
        Assert.True(File.Exists(appIco));
        Assert.True(File.Exists(pkgIco));

        var bytes = File.ReadAllBytes(brandIco);
        Assert.Equal(bytes, File.ReadAllBytes(appIco));
        Assert.Equal(bytes, File.ReadAllBytes(pkgIco));
        Assert.Equal(1, BitConverter.ToUInt16(bytes, 2)); // ICO type
        var count = BitConverter.ToUInt16(bytes, 4);
        Assert.True(count >= 10, $"Expected >=10 icon frames, found {count}");

        var sizes = new HashSet<int>();
        for (var i = 0; i < count; i++)
        {
            var w = bytes[6 + i * 16];
            sizes.Add(w == 0 ? 256 : w);
        }
        foreach (var req in new[] { 16, 20, 24, 32, 40, 48, 64, 96, 128, 256 })
            Assert.Contains(req, sizes);

        foreach (var pngSize in new[] { 16, 20, 24, 32, 48, 64, 128, 256, 1024 })
            Assert.True(File.Exists(Path.Combine(brandDir, $"HyperBoostX-V3-{pngSize}.png")), $"Missing HyperBoostX-V3-{pngSize}.png");

        Assert.Contains("Assets/Brand/HyperBoostX-V3.ico", File.ReadAllText(Path.Combine(repoRoot, "src", "HyperBoostX.App", "HyperBoostX.App.csproj")));
        Assert.Contains("HyperBoostX.ico", File.ReadAllText(Path.Combine(repoRoot, "src", "HyperBoostX.Cli", "HyperBoostX.Cli.csproj")));
        Assert.Contains("HyperBoostX.ico", File.ReadAllText(Path.Combine(repoRoot, "src", "HyperBoostX.Worker", "HyperBoostX.Worker.csproj")));
        Assert.Contains("Icon=\"pack://application:,,,/HyperBoostX;component/Assets/HyperBoostX.ico\"", File.ReadAllText(Path.Combine(repoRoot, "src", "HyperBoostX.App", "MainWindow.xaml")));

        var nsi = File.ReadAllText(Path.Combine(repoRoot, "packaging", "installer.nsi"));
        Assert.Contains("MUI_ICON", nsi);
        Assert.Contains("MUI_UNICON", nsi);
        Assert.Contains("DisplayIcon", nsi);
        Assert.Contains("CreateShortcut \"$DESKTOP\\HyperBoostX v3.lnk\" \"$INSTDIR\\HyperBoostX.exe\" \"\" \"$INSTDIR\\HyperBoostX.exe\" 0", nsi);
    }

    [Fact]
    public async Task NetworkMtuRoutesUdpProbeAndWindowListOperateReadOnly()
    {
        var mtuRep = NativeNetworkSuite.ReadAdapterMtuAndRoutes();
        Assert.NotEmpty(mtuRep.Facts);
        var udpRep = await NativeNetworkSuite.ProbeUdpPortAsync("127.0.0.1", 5353, CancellationToken.None);
        Assert.NotEmpty(udpRep.Facts);
        var windows = new MediaCaptureProvider().ListVisibleWindows();
        Assert.NotNull(windows);
    }

    [Fact]
    public void StandaloneStudioUiCommandsAreBoundOnShellViewModel()
    {
        var runtime = new Runtime(_tempDir);
        var vm = new HyperBoostX.App.ShellViewModel(runtime);
        Assert.NotNull(vm.CaptureNativeFrameLabCommand);
        Assert.NotNull(vm.ExportFrameLabHtmlCommand);
        Assert.NotNull(vm.InspectStreamingStudioCommand);
        Assert.NotNull(vm.CaptureNativeScreenCommand);
        Assert.NotNull(vm.ListCaptureWindowsCommand);
        Assert.NotNull(vm.ExportStreamingProfilesCommand);
        Assert.NotNull(vm.ScanAudioMidiStudioCommand);
        Assert.NotNull(vm.AnalyzeDjTrackCommand);
        Assert.NotNull(vm.SyncDjDecksCommand);
        Assert.NotNull(vm.GenerateSpeakerTestToneCommand);
        Assert.NotNull(vm.RecordLoopbackTestCommand);
        Assert.NotNull(vm.ScanDawVst3Command);
        Assert.NotNull(vm.RenderDjMixCommand);
        Assert.NotNull(vm.RunRepeatableCpuBenchmarkCommand);
        Assert.NotNull(vm.RunRepeatableMemoryBenchmarkCommand);
        Assert.NotNull(vm.RunNativeStabilityBenchmarkCommand);
        Assert.NotNull(vm.SuspendSelectedProcessCommand);
        Assert.NotNull(vm.ResumeSelectedProcessCommand);
        Assert.NotNull(vm.RunTracerouteCommand);
        Assert.NotNull(vm.RunTcpProbeCommand);
        Assert.NotNull(vm.InspectNetworkMtuRoutesCommand);
        Assert.NotNull(vm.AnalyzeNativeStorageFolderCommand);
    }

    private static void WriteBeatWav(string path, double bpm, double durationSeconds, double baseFreq)
    {
        const int sampleRate = 22050;
        var totalFrames = (int)(sampleRate * durationSeconds);
        var samples = new float[totalFrames];
        var beatPeriodSamples = sampleRate * 60.0 / bpm;
        for (var i = 0; i < totalFrames; i++)
        {
            var posInBeat = i % beatPeriodSamples;
            var env = posInBeat < sampleRate * 0.06 ? (float)Math.Exp(-posInBeat / (sampleRate * 0.015)) : 0.03f;
            var t = i / (double)sampleRate;
            var tone = (float)(0.6 * Math.Sin(2 * Math.PI * baseFreq * t) + 0.3 * Math.Sin(2 * Math.PI * (baseFreq * 1.25) * t));
            samples[i] = Math.Clamp(tone * env, -0.95f, 0.95f);
        }
        WavPcmCodec.WritePcm16Wav(path, new WavAudioData(sampleRate, 1, 16, samples));
    }
}
