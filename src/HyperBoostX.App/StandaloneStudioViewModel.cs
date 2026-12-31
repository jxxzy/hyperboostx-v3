using System.Globalization;
using System.IO;
using System.Text;
using System.Windows;
using System.Windows.Input;
using HyperBoostX.Core;
using HyperBoostX.Windows;
using Microsoft.Win32;

namespace HyperBoostX.App;

public sealed partial class ShellViewModel
{
    private readonly FrameTimingProvider _frameTimingProvider = new();
    private readonly MediaCaptureProvider _mediaCaptureProvider = new();
    private readonly NativeBenchmarkProvider _nativeBenchmarkProvider = new();
    private FrameTimingCaptureResult? _latestFrameLabCapture;
    private string _djStudioStatus = "DJ Studio ready (NAudio MIT). Analyze a WAV/MP3 track to populate Deck A/B BPM, Key, and Beat Grid.";
    private string? _djDeckATrackId;
    private string? _djDeckBTrackId;
    private double _djCrossfader;

    public bool IsStreamingCenter => Title == "Streaming Center";
    public bool IsStorageCenter => Title == "Storage Center";
    public string DjStudioStatus { get => _djStudioStatus; private set { _djStudioStatus = value; Notify(); } }
    public double DjCrossfader
    {
        get => _djCrossfader;
        set
        {
            var clamped = Math.Clamp(value, -1.0, 1.0);
            if (Math.Abs(_djCrossfader - clamped) < 0.001) return;
            _djCrossfader = clamped;
            Notify();
        }
    }

    public ICommand CaptureNativeFrameLabCommand { get; private set; } = null!;
    public ICommand ExportFrameLabHtmlCommand { get; private set; } = null!;
    public ICommand InspectStreamingStudioCommand { get; private set; } = null!;
    public ICommand CaptureNativeScreenCommand { get; private set; } = null!;
    public ICommand ExportStreamingProfilesCommand { get; private set; } = null!;
    public ICommand ScanAudioMidiStudioCommand { get; private set; } = null!;
    public ICommand AnalyzeDjTrackCommand { get; private set; } = null!;
    public ICommand GenerateSpeakerTestToneCommand { get; private set; } = null!;
    public ICommand ScanDawVst3Command { get; private set; } = null!;
    public ICommand RenderDjMixCommand { get; private set; } = null!;
    public ICommand RunRepeatableCpuBenchmarkCommand { get; private set; } = null!;
    public ICommand RunRepeatableMemoryBenchmarkCommand { get; private set; } = null!;
    public ICommand RunNativeStabilityBenchmarkCommand { get; private set; } = null!;
    public ICommand SuspendSelectedProcessCommand { get; private set; } = null!;
    public ICommand ResumeSelectedProcessCommand { get; private set; } = null!;
    public ICommand RunTracerouteCommand { get; private set; } = null!;
    public ICommand RunTcpProbeCommand { get; private set; } = null!;
    public ICommand InspectNetworkMtuRoutesCommand { get; private set; } = null!;
    public ICommand AnalyzeNativeStorageFolderCommand { get; private set; } = null!;
    public ICommand RecordLoopbackTestCommand { get; private set; } = null!;
    public ICommand SyncDjDecksCommand { get; private set; } = null!;
    public ICommand ListCaptureWindowsCommand { get; private set; } = null!;

    private void InitializeStandaloneStudio()
    {
        CaptureNativeFrameLabCommand = new Command(() => Run(async token =>
        {
            var csvDir = SafePaths.Under(Runtime.Journal.Root, "FrameLab");
            Directory.CreateDirectory(csvDir);
            var csvPath = SafePaths.Under(csvDir, $"framelab-{DateTime.UtcNow:yyyyMMdd-HHmmss}.csv");
            var pid = SelectedCaptureProcess?.Pid ?? 0;
            var procName = SelectedCaptureProcess?.Name ?? "DesktopCompositor";
            var res = await _frameTimingProvider.CaptureBestAvailableAsync(pid, procName, TimeSpan.FromSeconds(Math.Clamp(FrameLabDurationSeconds, 1, 10)), csvPath, token);
            _latestFrameLabCapture = res.Data;
            if (res.Data is not null)
            {
                _ = FrameLabSessionStore.AddSession(Runtime.Documents, res.Data);
                RefreshFrameLabSessions();
            }
            var report = new DiagnosticReport("HyperBoostX FrameLab (Native)", DateTimeOffset.UtcNow, res.Facts, []);
            Runtime.Journal.SaveReport(report);
            Show(report);
            CaptureStatus = res.Summary;
            Status = res.Summary;
            CommandManager.InvalidateRequerySuggested();
        }), () => !Busy && ShowFrameCapturePanel);

        ExportFrameLabHtmlCommand = new Command(() =>
        {
            if (_latestFrameLabCapture is null) return;
            var dialog = new SaveFileDialog
            {
                Title = "Export FrameLab HTML report",
                Filter = "HTML (*.html)|*.html",
                FileName = $"hyperboostx-framelab-{DateTime.Now:yyyyMMdd-HHmm}.html"
            };
            if (dialog.ShowDialog() != true) return;
            File.WriteAllText(dialog.FileName, FrameTimingProvider.ExportHtmlReport(_latestFrameLabCapture), new UTF8Encoding(false));
            Status = $"FrameLab HTML report exported to {dialog.FileName}";
        }, () => !Busy && _latestFrameLabCapture is not null);

        InspectStreamingStudioCommand = new Command(() => Run(async token =>
        {
            var streaming = new StreamingProvider(Runtime.Documents);
            var res = await streaming.InspectReadinessAsync(token);
            var report = new DiagnosticReport("HyperBoostX Creator Studio", DateTimeOffset.UtcNow, res.Facts, []);
            Runtime.Journal.SaveReport(report);
            Show(report);
            Status = res.Summary;
        }), () => !Busy && IsStreamingCenter);

        CaptureNativeScreenCommand = new Command(() => Run(async token =>
        {
            var outDir = SafePaths.Under(Runtime.Journal.Root, "Captures");
            var res = await _mediaCaptureProvider.CapturePrimaryScreenAsync(outDir, token);
            var report = new DiagnosticReport("Native Screen Capture (Win32/WGC)", DateTimeOffset.UtcNow, res.Facts, []);
            Runtime.Journal.SaveReport(report);
            Show(report);
            Status = res.Summary;
        }), () => !Busy && IsStreamingCenter);

        ExportStreamingProfilesCommand = new Command(() =>
        {
            var dialog = new SaveFileDialog
            {
                Title = "Export Creator Studio profiles JSON",
                Filter = "JSON (*.json)|*.json",
                FileName = "hyperboostx-streaming-profiles.json"
            };
            if (dialog.ShowDialog() != true) return;
            var streaming = new StreamingProvider(Runtime.Documents);
            File.WriteAllText(dialog.FileName, streaming.ExportProfilesJson(), new UTF8Encoding(false));
            Status = $"Creator Studio profiles exported to {dialog.FileName}";
        }, () => !Busy && IsStreamingCenter);

        ScanAudioMidiStudioCommand = new Command(() => Run(async token =>
        {
            var res = await new AudioMidiProvider().EnumerateAsync(token);
            var report = new DiagnosticReport("HyperBoostX Audio & MIDI Studio (NAudio)", DateTimeOffset.UtcNow, res.Facts, []);
            Runtime.Journal.SaveReport(report);
            Show(report);
            Status = res.Summary;
        }), () => !Busy && IsAudioDjRoute);

        AnalyzeDjTrackCommand = new Command(() =>
        {
            var dialog = new OpenFileDialog
            {
                Title = "Select audio track for DJ Studio BPM / Key / Waveform analysis",
                Filter = "Audio files (*.wav;*.mp3;*.aiff;*.flac)|*.wav;*.mp3;*.aiff;*.flac|All files (*.*)|*.*"
            };
            if (dialog.ShowDialog() != true) return;
            Run(async token =>
            {
                var track = await Task.Run(() =>
                {
                    token.ThrowIfCancellationRequested();
                    using var dj = new DjPlaybackProvider(Runtime.Documents);
                    return dj.AnalyzeAudioFile(dialog.FileName);
                }, token);

                if (_djDeckATrackId is null) _djDeckATrackId = track.TrackId;
                else _djDeckBTrackId = track.TrackId;

                DjStudioStatus = string.Create(CultureInfo.InvariantCulture,
                    $"Loaded '{track.Title}' · {track.Bpm:F2} BPM · Key: {track.MusicalKey} · {track.DurationSeconds:F1}s · {track.BeatGridSeconds.Count} beats · DeckA={(_djDeckATrackId is not null ? "Ready" : "Empty")}, DeckB={(_djDeckBTrackId is not null ? "Ready" : "Empty")}");
                var facts = new List<Fact>
                {
                    new("DJ Track", track.Title, track.FilePath, "Direct", "Available"),
                    new("Detected BPM", string.Create(CultureInfo.InvariantCulture, $"{track.Bpm:F2} BPM"), "DjStudioEngine (Autocorrelation)", "Measured", "Available"),
                    new("Detected Musical Key", track.MusicalKey, "DjStudioEngine (Krumhansl-Schmuckler)", "Measured", "Available"),
                    new("Format & Duration", string.Create(CultureInfo.InvariantCulture, $"{track.SampleRate} Hz · {track.Channels} ch · {track.DurationSeconds:F2} s"), "WavPcmCodec / NAudio", "Direct", "Available"),
                    new("Waveform & Beat Grid", $"{track.WaveformPeaks.Count} peak buckets · {track.BeatGridSeconds.Count} beat markers", "DjStudioEngine", "Derived", "Available")
                };
                var report = new DiagnosticReport("HyperBoostX DJ Studio Analysis", DateTimeOffset.UtcNow, facts, []);
                Runtime.Journal.SaveReport(report);
                Show(report);
                Status = DjStudioStatus;
                CommandManager.InvalidateRequerySuggested();
            });
        }, () => !Busy && IsAudioDjRoute);

        GenerateSpeakerTestToneCommand = new Command(() => Run(async token =>
        {
            var outDir = SafePaths.Under(Runtime.Journal.Root, "AudioTests");
            var wavPath = SafePaths.Under(outDir, $"speaker-test-440hz-{DateTime.UtcNow:yyyyMMdd-HHmmss}.wav");
            await Task.Run(() =>
            {
                token.ThrowIfCancellationRequested();
                AudioMidiProvider.GenerateSpeakerTestWav(wavPath, 440.0, 1.5, 44100);
            }, token);
            var report = new DiagnosticReport("Audio Speaker Test Tone (NAudio)", DateTimeOffset.UtcNow,
            [
                new("Generated Test WAV", wavPath, "NAudio SignalGenerator (440 Hz stereo, 1.5s)", "Direct", "Available")
            ], []);
            Runtime.Journal.SaveReport(report);
            Show(report);
            Status = $"440 Hz stereo speaker test WAV generated at {wavPath}";
        }), () => !Busy && IsAudioDjRoute);

        ScanDawVst3Command = new Command(() => Run(async token =>
        {
            var plugins = await Task.Run(() =>
            {
                token.ThrowIfCancellationRequested();
                return DawLiteEngine.DiscoverVst3PluginsReadOnly();
            }, token);
            var facts = new List<Fact>
            {
                new("DAW Lite VST3 Discovery (Read-Only)", $"{plugins.Count} VST3 bundle(s) found. Third-party plugin binaries are never loaded or executed automatically.", "DawLiteEngine", "Direct", "Available")
            };
            foreach (var p in plugins.Take(40))
                facts.Add(new($"VST3 · {p.Name}", $"{p.Path} ({(p.IsDirectoryBundle ? "Bundle" : $"{p.SizeBytes} B")})", "Read-only filesystem scan", "Direct", "Available"));
            var report = new DiagnosticReport("HyperBoostX DAW Lite · VST3 Inventory", DateTimeOffset.UtcNow, facts, []);
            Runtime.Journal.SaveReport(report);
            Show(report);
            Status = $"DAW Lite discovered {plugins.Count} VST3 bundle(s) read-only.";
        }), () => !Busy && IsAudioDjRoute);

        RenderDjMixCommand = new Command(() => Run(async token =>
        {
            var outDir = SafePaths.Under(Runtime.Journal.Root, "DjMixes");
            var outWav = SafePaths.Under(outDir, $"dj-mix-{DateTime.UtcNow:yyyyMMdd-HHmmss}.wav");
            var (path, dur) = await Task.Run(() =>
            {
                token.ThrowIfCancellationRequested();
                using var dj = new DjPlaybackProvider(Runtime.Documents);
                if (_djDeckATrackId is not null) dj.Engine.LoadTrackToDeck("DeckA", _djDeckATrackId);
                if (_djDeckBTrackId is not null) dj.Engine.LoadTrackToDeck("DeckB", _djDeckBTrackId);
                dj.Engine.SetCrossfader(DjCrossfader);
                return dj.RenderTwoDeckMixWav(outWav, 10.0);
            }, token);
            var report = new DiagnosticReport("HyperBoostX DJ Studio Mixdown", DateTimeOffset.UtcNow,
            [
                new("Rendered 2-Deck Mix WAV", string.Create(CultureInfo.InvariantCulture, $"{path} ({dur:F2} s · crossfader {DjCrossfader:F2})"), "DjPlaybackProvider (NAudio MixingSampleProvider)", "Measured", "Available")
            ], []);
            Runtime.Journal.SaveReport(report);
            Show(report);
            Status = $"Rendered 2-deck DJ mixdown ({dur:F2} s) to {path}";
        }), () => !Busy && IsAudioDjRoute && (_djDeckATrackId is not null || _djDeckBTrackId is not null));

        RunRepeatableCpuBenchmarkCommand = new Command(() => Run(async token =>
        {
            var res = await _nativeBenchmarkProvider.RunRepeatableCpuAsync(3, token);
            var report = new DiagnosticReport("Repeatable CPU Benchmark (3x)", DateTimeOffset.UtcNow, res.Facts, []);
            Runtime.Journal.SaveReport(report);
            Show(report);
            Status = res.Summary;
        }), () => !Busy && IsBenchmark);

        RunRepeatableMemoryBenchmarkCommand = new Command(() => Run(async token =>
        {
            var res = await _nativeBenchmarkProvider.RunRepeatableMemoryAsync(3, token);
            var report = new DiagnosticReport("Repeatable Memory Benchmark (3x)", DateTimeOffset.UtcNow, res.Facts, []);
            Runtime.Journal.SaveReport(report);
            Show(report);
            Status = res.Summary;
        }), () => !Busy && IsBenchmark);

        RunNativeStabilityBenchmarkCommand = new Command(() => Run(async token =>
        {
            var report = await NativePerformanceProviders.RunBoundedStabilityCheckAsync(token);
            Runtime.Journal.SaveReport(report);
            Show(report);
            Status = "Bounded 16 MiB RAM pattern & SHA-256 compute stability verification completed.";
        }), () => !Busy && IsBenchmark);

        SuspendSelectedProcessCommand = new Command(() => ExecuteGuardedProcessControl(ProcessControlOperation.Suspend), () => !Busy && IsProcesses && SelectedSafeProcess is not null);
        ResumeSelectedProcessCommand = new Command(() => ExecuteGuardedProcessControl(ProcessControlOperation.Resume), () => !Busy && IsProcesses && SelectedSafeProcess is not null);

        RunTracerouteCommand = new Command(() => Run(async token =>
        {
            var report = await NativeNetworkSuite.TraceRouteAsync(Host.Trim(), 10, token);
            Runtime.Journal.SaveReport(report);
            Show(report);
            Status = "Native ICMP traceroute completed (read-only).";
        }), () => !Busy && IsNetwork);

        RunTcpProbeCommand = new Command(() => Run(async token =>
        {
            var report = await NativeNetworkSuite.ProbeTcpPortAsync(Host.Trim(), 443, token);
            Runtime.Journal.SaveReport(report);
            Show(report);
            Status = "Native TCP port 443 reachability probe completed.";
        }), () => !Busy && IsNetwork);

        InspectNetworkMtuRoutesCommand = new Command(() => Run(async token =>
        {
            var report = await Task.Run(() =>
            {
                token.ThrowIfCancellationRequested();
                var baseRep = NativeNetworkSuite.ReadAdapterMtuAndRoutes();
                var wifi = NativeNetworkSuite.ReadWifiStatus();
                return baseRep with { Facts = baseRep.Facts.Concat(wifi).ToList() };
            }, token);
            Runtime.Journal.SaveReport(report);
            Show(report);
            Status = "Active adapter MTU, gateways, DNS, and Wi-Fi telemetry refreshed.";
        }), () => !Busy && IsNetwork);

        AnalyzeNativeStorageFolderCommand = new Command(() =>
        {
            var dialog = new OpenFolderDialog { Title = "Select folder for Native Storage Analyzer (read-only)", Multiselect = false };
            if (dialog.ShowDialog() != true) return;
            Run(async token =>
            {
                var res = await NativeStorageAnalyzer.AnalyzeFolderAsync(dialog.FolderName, null, token);
                var report = NativeStorageAnalyzer.ToReport(res);
                Runtime.Journal.SaveReport(report);
                Show(report);
                Status = $"Analyzed {res.FilesExamined} file(s) in {res.RootPath} (read-only).";
            });
        }, () => !Busy && IsStorageCenter);

        RecordLoopbackTestCommand = new Command(() => Run(async token =>
        {
            var outDir = SafePaths.Under(Runtime.Journal.Root, "AudioTests");
            var wavPath = SafePaths.Under(outDir, $"loopback-{DateTime.UtcNow:yyyyMMdd-HHmmss}.wav");
            var res = await AudioMidiProvider.RecordLoopbackWavAsync(wavPath, TimeSpan.FromSeconds(2), token);
            var report = new DiagnosticReport("WASAPI Loopback Recording (NAudio)", DateTimeOffset.UtcNow, res.Facts, []);
            Runtime.Journal.SaveReport(report);
            Show(report);
            Status = res.Summary;
        }), () => !Busy && IsAudioDjRoute);

        SyncDjDecksCommand = new Command(() =>
        {
            using var dj = new DjPlaybackProvider(Runtime.Documents);
            if (_djDeckATrackId is null || _djDeckBTrackId is null) return;
            dj.Engine.LoadTrackToDeck("DeckA", _djDeckATrackId);
            dj.Engine.LoadTrackToDeck("DeckB", _djDeckBTrackId);
            var synced = dj.Engine.SyncDeckBToDeckA();
            DjStudioStatus = string.Create(CultureInfo.InvariantCulture,
                $"BPM Sync active: DeckA {synced.DeckA.EffectiveBpm:F2} BPM · DeckB synced to {synced.DeckB.EffectiveBpm:F2} BPM (pitch {synced.DeckB.PitchRatio:F4}x)");
            Status = DjStudioStatus;
        }, () => !Busy && IsAudioDjRoute && _djDeckATrackId is not null && _djDeckBTrackId is not null);

        ListCaptureWindowsCommand = new Command(() => Run(async token =>
        {
            var wins = await Task.Run(() => { token.ThrowIfCancellationRequested(); return _mediaCaptureProvider.ListVisibleWindows(); }, token);
            var facts = new List<Fact> { new("Visible desktop windows", $"{wins.Count} window(s) enumerated via Win32 EnumWindows (ready for window capture)", "MediaCaptureProvider", "Direct", "Available") };
            foreach (var w in wins.Take(30))
                facts.Add(new("Window", w.Title, $"HWND 0x{w.Handle.ToInt64():X}", "Direct", "Available"));
            var report = new DiagnosticReport("Creator Studio · Window Sources", DateTimeOffset.UtcNow, facts, []);
            Runtime.Journal.SaveReport(report);
            Show(report);
            Status = $"Enumerated {wins.Count} visible window source(s).";
        }), () => !Busy && IsStreamingCenter);
    }

    private void ExecuteGuardedProcessControl(ProcessControlOperation op)
    {
        if (SelectedSafeProcess is not { } target) return;
        var confirm = MessageBox.Show(
            $"Konfirmasi {op} proses:\n\nNama: {target.Name}\nPID: {target.Pid}\nSession: {target.SessionId}\n\nSafetyGuard memblokir proses sistem, keamanan, anti-cheat, dan cooling. Lanjutkan?",
            $"Konfirmasi {op} Proses",
            MessageBoxButton.YesNo,
            MessageBoxImage.Warning);
        if (confirm != MessageBoxResult.Yes) return;

        var startUtc = DateTime.UtcNow;
        try
        {
            using var p = System.Diagnostics.Process.GetProcessById(target.Pid);
            startUtc = p.StartTime.ToUniversalTime();
        }
        catch (Exception ex) when (ex is ArgumentException or InvalidOperationException or System.ComponentModel.Win32Exception)
        {
            Status = $"Process identity check blocked ({ex.GetType().Name}): {ReportExport.Redact(ex.Message)}";
            return;
        }

        var outcome = ProcessControlGuard.Execute(
            new ProcessControlRequest(target.Pid, startUtc, op, ExplicitUserConfirmation: true),
            msg => Runtime.Notifications.RecordDedupedLocal($"proc-ctrl-{op}-{target.Pid}", "Process Control", msg, "Info"));
        Status = outcome.Message;
        var report = new DiagnosticReport($"Process Control ({op})", DateTimeOffset.UtcNow,
        [
            new("Target process", $"{outcome.ProcessName} (PID {outcome.Pid})", "ProcessControlGuard", "Direct", outcome.Succeeded ? "Available" : "Limited"),
            new("Outcome", $"{outcome.Status}: {outcome.Message}", "ProcessControlGuard", "Direct", outcome.Succeeded ? "Available" : "Limited")
        ], []);
        Show(report);
    }
}
