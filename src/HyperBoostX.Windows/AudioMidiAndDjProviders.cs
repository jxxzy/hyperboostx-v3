using System.Globalization;
using HyperBoostX.Core;
using NAudio.CoreAudioApi;
using NAudio.Midi;
using NAudio.Wave;
using NAudio.Wave.SampleProviders;

namespace HyperBoostX.Windows;

/// <summary>
/// Native Audio & MIDI Studio provider powered by NAudio 3.4.0 (MIT).
/// Provides real WASAPI render/capture enumeration, ASIO driver inventory, MIDI In/Out device
/// enumeration, explicit-consent speaker test tone WAV synthesis, and safe audio diagnostics
/// without depending on Voicemeeter, Ableton, FL Studio, Rekordbox, or Serato.
/// </summary>
public sealed class AudioMidiProvider : IAudioMidiProvider
{
    public Task<CapabilityResult<AudioMidiInventory>> EnumerateAsync(CancellationToken token) =>
        Task.Run(() => EnumerateSync(token), token);

    public static CapabilityResult<AudioMidiInventory> EnumerateSync(CancellationToken token = default)
    {
        token.ThrowIfCancellationRequested();
        var renders = new List<AudioDeviceSummary>();
        var captures = new List<AudioDeviceSummary>();
        var asioDrivers = new List<string>();
        var midiIns = new List<MidiDeviceSummary>();
        var midiOuts = new List<MidiDeviceSummary>();
        var diagnostics = new List<string>();
        var renderAvailable = true;
        var asioAvailable = true;
        var midiAvailable = true;

        try
        {
            using var enumerator = new MMDeviceEnumerator();
            string? defaultRenderId = null;
            string? defaultCaptureId = null;
            try { defaultRenderId = enumerator.GetDefaultAudioEndpoint(DataFlow.Render, Role.Multimedia).ID; }
            catch (Exception ex) when (ex is System.Runtime.InteropServices.COMException or InvalidOperationException)
            {
                diagnostics.Add($"Default render endpoint: {ex.GetType().Name}: {ex.Message}");
                System.Diagnostics.Trace.TraceWarning($"[HyperBoostX] {diagnostics[^1]}");
            }
            try { defaultCaptureId = enumerator.GetDefaultAudioEndpoint(DataFlow.Capture, Role.Multimedia).ID; }
            catch (Exception ex) when (ex is System.Runtime.InteropServices.COMException or InvalidOperationException)
            {
                diagnostics.Add($"Default capture endpoint: {ex.GetType().Name}: {ex.Message}");
                System.Diagnostics.Trace.TraceWarning($"[HyperBoostX] {diagnostics[^1]}");
            }

            foreach (var dev in enumerator.EnumerateAudioEndPoints(DataFlow.Render, DeviceState.Active))
            {
                token.ThrowIfCancellationRequested();
                renders.Add(ToSummary(dev, "Render", dev.ID == defaultRenderId, diagnostics));
                dev.Dispose();
            }
            foreach (var dev in enumerator.EnumerateAudioEndPoints(DataFlow.Capture, DeviceState.Active))
            {
                token.ThrowIfCancellationRequested();
                captures.Add(ToSummary(dev, "Capture", dev.ID == defaultCaptureId, diagnostics));
                dev.Dispose();
            }
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            renderAvailable = false;
            diagnostics.Add($"WASAPI enumeration failed: {ex.GetType().Name}: {ex.Message}");
            System.Diagnostics.Trace.TraceWarning($"[HyperBoostX] {diagnostics[^1]}");
        }

        try
        {
            using var asioKey = Microsoft.Win32.Registry.LocalMachine.OpenSubKey(@"SOFTWARE\ASIO");
            if (asioKey is not null)
                asioDrivers.AddRange(asioKey.GetSubKeyNames().Where(n => !string.IsNullOrWhiteSpace(n)));
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or System.Security.SecurityException or IOException)
        {
            asioAvailable = false;
            diagnostics.Add($"ASIO registry inspection failed: {ex.GetType().Name}: {ex.Message}");
            System.Diagnostics.Trace.TraceWarning($"[HyperBoostX] {diagnostics[^1]}");
        }

        try
        {
            for (var i = 0; i < MidiIn.NumberOfDevices; i++)
            {
                var caps = MidiIn.DeviceInfo(i);
                midiIns.Add(new MidiDeviceSummary(i, "Input", caps.ProductName, (int)caps.Manufacturer, caps.ProductId));
            }
            for (var i = 0; i < MidiOut.NumberOfDevices; i++)
            {
                var caps = MidiOut.DeviceInfo(i);
                midiOuts.Add(new MidiDeviceSummary(i, "Output", caps.ProductName, (int)caps.Manufacturer, caps.ProductId));
            }
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            midiAvailable = false;
            diagnostics.Add($"MIDI WinMM enumeration failed: {ex.GetType().Name}: {ex.Message}");
            System.Diagnostics.Trace.TraceWarning($"[HyperBoostX] {diagnostics[^1]}");
        }

        var inventory = new AudioMidiInventory(renders, captures, asioDrivers, midiIns, midiOuts);
        var facts = new List<Fact>
        {
            new("NAudio engine", "NAudio 3.4.0 (MIT) native WASAPI/ASIO/MIDI engine active (zero external DAW/DJ dependency)", "AudioMidiProvider", "Direct", "Available"),
            new("WASAPI render endpoints", !renderAvailable ? "Provider unavailable" : renders.Count == 0 ? "0 active render devices" : $"{renders.Count} active: " + string.Join("; ", renders.Take(5).Select(d => $"{d.Name} ({d.SampleRateHz} Hz/{d.Channels}ch{(d.IsDefault ? ", Default" : "")})")), "NAudio MMDeviceEnumerator", "Direct", renderAvailable ? "Available" : "Unavailable"),
            new("WASAPI capture endpoints", !renderAvailable ? "Provider unavailable" : captures.Count == 0 ? "0 active capture devices" : $"{captures.Count} active: " + string.Join("; ", captures.Take(5).Select(d => $"{d.Name} ({d.SampleRateHz} Hz/{d.Channels}ch{(d.IsDefault ? ", Default" : "")})")), "NAudio MMDeviceEnumerator", "Direct", renderAvailable ? "Available" : "Unavailable"),
            new("ASIO drivers (NAudio)", !asioAvailable ? "Provider unavailable" : asioDrivers.Count == 0 ? "0 ASIO drivers installed" : $"{asioDrivers.Count}: " + string.Join(", ", asioDrivers.Take(8)), "NAudio AsioOut", "Direct", asioAvailable ? "Available" : "Unavailable"),
            new("MIDI controllers (In / Out)", !midiAvailable ? "Provider unavailable" : $"{midiIns.Count} input(s), {midiOuts.Count} output(s)" + (midiIns.Count > 0 ? ": " + string.Join(", ", midiIns.Take(4).Select(m => m.ProductName)) : ""), "NAudio WinMM MIDI", "Direct", midiAvailable ? "Available" : "Unavailable"),
            DjStudioEngine.ControllerProtocolBoundaryFact()
        };
        if (diagnostics.Count > 0)
            facts.Add(new("Audio/MIDI provider diagnostics", string.Join(" | ", diagnostics.Select(ReportExport.Redact)), "AudioMidiProvider", "Diagnostic", "Limited"));

        return new CapabilityResult<AudioMidiInventory>(
            "AudioMidiProvider (NAudio)",
            renderAvailable ? CapabilityStatus.EmbeddedSdkReady : CapabilityStatus.HardwareUnavailable,
            $"NAudio enumerated {renders.Count} render, {captures.Count} capture, {asioDrivers.Count} ASIO, and {midiIns.Count + midiOuts.Count} MIDI device(s)." + (diagnostics.Count > 0 ? $" ({diagnostics.Count} warning(s))" : ""),
            inventory,
            facts,
            diagnostics.Count > 0 ? string.Join(" | ", diagnostics.Select(ReportExport.Redact)) : null);
    }

    /// <summary>
    /// Generates a real 440 Hz stereo sine test WAV using NAudio SignalGenerator (explicit user action).
    /// </summary>
    public static string GenerateSpeakerTestWav(string outputPath, double frequencyHz = 440.0, double durationSeconds = 1.0, int sampleRate = 44100)
    {
        var dir = Path.GetDirectoryName(outputPath);
        if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
        var gen = new SignalGenerator(sampleRate, 2)
        {
            Gain = 0.25,
            Frequency = Math.Clamp(frequencyHz, 60.0, 4000.0),
            Type = SignalGeneratorType.Sin
        };
        var provider = gen.Take(TimeSpan.FromSeconds(Math.Clamp(durationSeconds, 0.1, 10.0)));
        WaveFileWriter.CreateWaveFile16(outputPath, provider);
        return outputPath;
    }

    /// <summary>
    /// Explicit user-triggered WASAPI system-audio loopback capture to WAV (never invoked passively).
    /// </summary>
    public static async Task<CapabilityResult<string>> RecordLoopbackWavAsync(string outputWavPath, TimeSpan duration, CancellationToken token)
    {
        var dir = Path.GetDirectoryName(outputWavPath);
        if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
        var bounded = TimeSpan.FromMilliseconds(Math.Clamp(duration.TotalMilliseconds, 300, 15000));
        try
        {
            using var enumerator = new MMDeviceEnumerator();
            using var renderDevice = enumerator.GetDefaultAudioEndpoint(DataFlow.Render, Role.Multimedia);
            using var capture = new WasapiRecorderBuilder()
                .WithDevice(renderDevice)
                .WithLoopbackCapture()
                .WithSharedMode()
                .Build();
            using var writer = new WaveFileWriter(outputWavPath, capture.WaveFormat);
            var bytesRecorded = 0L;
            var tcs = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            capture.DataAvailable += (ReadOnlySpan<byte> data, AudioClientBufferFlags _, long _, long _) =>
            {
                if (!data.IsEmpty)
                {
                    var tmp = data.ToArray();
                    writer.Write(tmp, 0, tmp.Length);
                    bytesRecorded += tmp.Length;
                }
            };
            capture.RecordingStopped += (_, _) => tcs.TrySetResult(true);
            capture.StartRecording();
            try { await Task.Delay(bounded, token).ConfigureAwait(false); }
            finally { capture.StopRecording(); }
            await tcs.Task.WaitAsync(TimeSpan.FromSeconds(3), CancellationToken.None).ConfigureAwait(false);
            writer.Flush();
            return new CapabilityResult<string>(
                "AudioMidiProvider (WASAPI Loopback)",
                CapabilityStatus.EmbeddedSdkReady,
                $"Recorded {bytesRecorded} bytes of WASAPI loopback audio to {outputWavPath}.",
                outputWavPath,
                [new("WASAPI loopback recording", $"{outputWavPath} ({bytesRecorded} bytes · {capture.WaveFormat.SampleRate} Hz/{capture.WaveFormat.Channels}ch)", "NAudio WasapiRecorder (Loopback)", "Measured", "Available")]);
        }
        catch (Exception e) when (e is not OperationCanceledException)
        {
            return new CapabilityResult<string>(
                "AudioMidiProvider (WASAPI Loopback)",
                CapabilityStatus.HardwareUnavailable,
                $"WASAPI loopback unavailable: {e.Message}",
                null,
                [new("WASAPI loopback recording", $"Unavailable: {e.Message}", "NAudio WasapiLoopbackCapture", "Unavailable", "Unavailable")],
                e.Message);
        }
    }

    private static AudioDeviceSummary ToSummary(MMDevice dev, string flow, bool isDefault, List<string> diagnostics)
    {
        var sr = 0;
        var ch = 0;
        var bits = 0;
        try
        {
            using var ac = dev.CreateAudioClient();
            var fmt = ac.MixFormat;
            if (fmt is not null)
            {
                sr = fmt.SampleRate;
                ch = fmt.Channels;
                bits = fmt.BitsPerSample;
            }
        }
        catch (Exception ex) when (ex is System.Runtime.InteropServices.COMException or InvalidOperationException or NotSupportedException)
        {
            diagnostics.Add($"MixFormat ({dev.FriendlyName}): {ex.GetType().Name}");
            System.Diagnostics.Trace.TraceWarning($"[HyperBoostX] MixFormat unavailable for {dev.FriendlyName}: {ex.Message}");
        }
        return new AudioDeviceSummary(dev.ID, dev.FriendlyName, flow, dev.State.ToString(), sr, ch, bits, isDefault);
    }
}

/// <summary>
/// Standalone HyperBoostX DJ Playback Provider backed by NAudio 3.4.0 (MIT) + DjStudioEngine.
/// Supports real two-deck WAV/MP3/AIFF decoding via AudioFileReader, equal-power crossfader mixing,
/// BPM sync, and offline/live mix recording to 16-bit WAV without Rekordbox or Serato.
/// </summary>
public sealed class DjPlaybackProvider : IDisposable
{
    public DjStudioEngine Engine { get; }
    private WaveOut? _output;
    private AudioFileReader? _deckAReader;
    private AudioFileReader? _deckBReader;
    private VolumeSampleProvider? _deckAVol;
    private VolumeSampleProvider? _deckBVol;

    public DjPlaybackProvider(DocumentStore? documents = null)
    {
        Engine = new DjStudioEngine(documents);
    }

    public DjTrackAnalysis AnalyzeAudioFile(string path)
    {
        if (Path.GetExtension(path).Equals(".wav", StringComparison.OrdinalIgnoreCase))
            return Engine.AnalyzeWavTrack(path);

        // Decode MP3/AIFF/etc. through NAudio AudioFileReader into PCM floats for BPM/Key/Waveform
        using var reader = new AudioFileReader(path);
        ISampleProvider sampleProvider = reader;
        var sr = reader.WaveFormat.SampleRate;
        var ch = reader.WaveFormat.Channels;
        var maxFloats = sr * ch * 60; // cap analysis buffer at 60 seconds for safety
        var list = new List<float>(Math.Min(maxFloats, sr * ch * 10));
        var buf = new float[sr * ch];
        int read;
        while ((read = sampleProvider.Read(buf.AsSpan())) > 0 && list.Count < maxFloats)
        {
            var take = Math.Min(read, maxFloats - list.Count);
            for (var i = 0; i < take; i++) list.Add(buf[i]);
        }
        var wav = new WavAudioData(sr, ch, 32, list.ToArray());
        return Engine.AnalyzePcmSamples(path, Path.GetFileNameWithoutExtension(path), "NAudio Decoded", wav);
    }

    /// <summary>
    /// Renders a real crossfaded two-deck mix of loaded DeckA + DeckB tracks into a 16-bit stereo WAV
    /// using NAudio's MixingSampleProvider (works deterministically in both interactive and headless tests).
    /// </summary>
    public (string OutputPath, double DurationSeconds) RenderTwoDeckMixWav(string outputWavPath, double maxDurationSeconds = 5.0)
    {
        var deckAPath = Engine.Mixer.DeckA.LoadedTrackPath;
        var deckBPath = Engine.Mixer.DeckB.LoadedTrackPath;
        if (string.IsNullOrEmpty(deckAPath) && string.IsNullOrEmpty(deckBPath))
            throw new HbxException("HBX-DJ-0010: Load at least one audio track to DeckA or DeckB before rendering mix.");

        var dir = Path.GetDirectoryName(outputWavPath);
        if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);

        var (gainA, gainB) = Engine.ComputeCrossfaderGains();
        var targetFormat = WaveFormat.CreateIeeeFloatWaveFormat(44100, 2);
        var mixer = new MixingSampleProvider(targetFormat) { ReadFully = false };
        var disposables = new List<IDisposable>();

        try
        {
            if (!string.IsNullOrEmpty(deckAPath) && File.Exists(deckAPath))
            {
                var rA = new AudioFileReader(deckAPath);
                disposables.Add(rA);
                ISampleProvider spA = rA;
                if (spA.WaveFormat.SampleRate != 44100) spA = new WdlResamplingSampleProvider(spA, 44100);
                if (spA.WaveFormat.Channels == 1) spA = new MonoToStereoSampleProvider(spA);
                mixer.AddMixerInput(new VolumeSampleProvider(spA) { Volume = gainA });
            }
            if (!string.IsNullOrEmpty(deckBPath) && File.Exists(deckBPath))
            {
                var rB = new AudioFileReader(deckBPath);
                disposables.Add(rB);
                ISampleProvider spB = rB;
                if (spB.WaveFormat.SampleRate != 44100) spB = new WdlResamplingSampleProvider(spB, 44100);
                if (spB.WaveFormat.Channels == 1) spB = new MonoToStereoSampleProvider(spB);
                mixer.AddMixerInput(new VolumeSampleProvider(spB) { Volume = gainB });
            }

            var limited = mixer.Take(TimeSpan.FromSeconds(Math.Clamp(maxDurationSeconds, 0.1, 60.0)));
            WaveFileWriter.CreateWaveFile16(outputWavPath, limited);
            var info = WavPcmCodec.ReadWav(outputWavPath);
            return (outputWavPath, Math.Round(info.DurationSeconds, 3));
        }
        finally
        {
            foreach (var d in disposables) d.Dispose();
        }
    }

    public void StartLivePlayback()
    {
        StopLivePlayback();
        var targetFormat = WaveFormat.CreateIeeeFloatWaveFormat(44100, 2);
        var mixer = new MixingSampleProvider(targetFormat) { ReadFully = true };
        var (gainA, gainB) = Engine.ComputeCrossfaderGains();

        if (!string.IsNullOrEmpty(Engine.Mixer.DeckA.LoadedTrackPath) && File.Exists(Engine.Mixer.DeckA.LoadedTrackPath))
        {
            _deckAReader = new AudioFileReader(Engine.Mixer.DeckA.LoadedTrackPath);
            ISampleProvider sp = _deckAReader;
            if (sp.WaveFormat.SampleRate != 44100) sp = new WdlResamplingSampleProvider(sp, 44100);
            if (sp.WaveFormat.Channels == 1) sp = new MonoToStereoSampleProvider(sp);
            _deckAVol = new VolumeSampleProvider(sp) { Volume = gainA };
            mixer.AddMixerInput(_deckAVol);
        }
        if (!string.IsNullOrEmpty(Engine.Mixer.DeckB.LoadedTrackPath) && File.Exists(Engine.Mixer.DeckB.LoadedTrackPath))
        {
            _deckBReader = new AudioFileReader(Engine.Mixer.DeckB.LoadedTrackPath);
            ISampleProvider sp = _deckBReader;
            if (sp.WaveFormat.SampleRate != 44100) sp = new WdlResamplingSampleProvider(sp, 44100);
            if (sp.WaveFormat.Channels == 1) sp = new MonoToStereoSampleProvider(sp);
            _deckBVol = new VolumeSampleProvider(sp) { Volume = gainB };
            mixer.AddMixerInput(_deckBVol);
        }

        _output = new WaveOut();
        _output.Init(mixer);
        _output.Play();
    }

    public void UpdateLiveCrossfader(double position)
    {
        Engine.SetCrossfader(position);
        var (gainA, gainB) = Engine.ComputeCrossfaderGains();
        if (_deckAVol is not null) _deckAVol.Volume = gainA;
        if (_deckBVol is not null) _deckBVol.Volume = gainB;
    }

    public string? LastStopDiagnostic { get; private set; }

    public void StopLivePlayback()
    {
        LastStopDiagnostic = null;
        try { _output?.Stop(); }
        catch (Exception ex) when (ex is InvalidOperationException or System.Runtime.InteropServices.COMException or NAudio.MmException)
        {
            LastStopDiagnostic = ReportExport.Redact($"{ex.GetType().Name}: {ex.Message}");
            System.Diagnostics.Trace.TraceWarning($"[HyperBoostX] DJ WaveOut stop warning: {LastStopDiagnostic}");
        }
        _output?.Dispose(); _output = null;
        _deckAReader?.Dispose(); _deckAReader = null;
        _deckBReader?.Dispose(); _deckBReader = null;
        _deckAVol = null;
        _deckBVol = null;
    }

    public void Dispose() => StopLivePlayback();
}
