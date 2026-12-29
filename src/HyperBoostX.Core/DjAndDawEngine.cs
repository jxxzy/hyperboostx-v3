using System.Buffers.Binary;
using System.Globalization;
using System.Text;

namespace HyperBoostX.Core;

// =========================================================================
// Clean-Room PCM WAV I/O + DSP Analysis for HyperBoostX DJ Studio & DAW Lite
// Zero external binaries required.
// =========================================================================

public sealed record WavAudioData(
    int SampleRate,
    int Channels,
    int BitsPerSample,
    float[] InterleavedSamples)
{
    public int FrameCount => Channels > 0 ? InterleavedSamples.Length / Channels : 0;
    public double DurationSeconds => SampleRate > 0 ? FrameCount / (double)SampleRate : 0d;

    public float[] ToMono()
    {
        if (Channels <= 1) return (float[])InterleavedSamples.Clone();
        var frames = FrameCount;
        var mono = new float[frames];
        for (var i = 0; i < frames; i++)
        {
            var sum = 0f;
            var offset = i * Channels;
            for (var c = 0; c < Channels; c++) sum += InterleavedSamples[offset + c];
            mono[i] = sum / Channels;
        }
        return mono;
    }
}

public static class WavPcmCodec
{
    public static WavAudioData ReadWav(string path)
    {
        if (string.IsNullOrWhiteSpace(path) || !File.Exists(path))
            throw new HbxException("HBX-AUDIO-0001: WAV file does not exist.");
        var info = new FileInfo(path);
        if (info.Length < 44 || info.Length > 256L * 1024 * 1024)
            throw new HbxException("HBX-AUDIO-0002: WAV file size is invalid or exceeds 256 MiB safety bound.");

        using var fs = File.OpenRead(path);
        using var br = new BinaryReader(fs, Encoding.ASCII, leaveOpen: false);
        var riff = new string(br.ReadChars(4));
        _ = br.ReadInt32();
        var wave = new string(br.ReadChars(4));
        if (riff != "RIFF" || wave != "WAVE")
            throw new HbxException("HBX-AUDIO-0003: File is not a valid RIFF/WAVE header.");

        short audioFormat = 0;
        short channels = 0;
        int sampleRate = 0;
        short bitsPerSample = 0;
        byte[]? dataBytes = null;

        while (fs.Position + 8 <= fs.Length)
        {
            var chunkId = new string(br.ReadChars(4));
            var chunkSize = br.ReadInt32();
            if (chunkSize < 0 || fs.Position + chunkSize > fs.Length)
                throw new HbxException("HBX-AUDIO-0004: Corrupt WAV chunk size.");

            if (chunkId == "fmt ")
            {
                var start = fs.Position;
                audioFormat = br.ReadInt16();
                channels = br.ReadInt16();
                sampleRate = br.ReadInt32();
                _ = br.ReadInt32(); // byte rate
                _ = br.ReadInt16(); // block align
                bitsPerSample = br.ReadInt16();
                fs.Position = start + chunkSize + (chunkSize & 1);
            }
            else if (chunkId == "data")
            {
                dataBytes = br.ReadBytes(chunkSize);
                if ((chunkSize & 1) == 1 && fs.Position < fs.Length) fs.Position++;
            }
            else
            {
                fs.Position += chunkSize + (chunkSize & 1);
            }
        }

        if (dataBytes is null || channels <= 0 || sampleRate <= 0)
            throw new HbxException("HBX-AUDIO-0005: WAV file missing fmt or data chunk.");

        float[] samples;
        if (audioFormat == 1 && bitsPerSample == 16)
        {
            var count = dataBytes.Length / 2;
            samples = new float[count];
            for (var i = 0; i < count; i++)
                samples[i] = BinaryPrimitives.ReadInt16LittleEndian(dataBytes.AsSpan(i * 2, 2)) / 32768f;
        }
        else if (audioFormat == 1 && bitsPerSample == 24)
        {
            var count = dataBytes.Length / 3;
            samples = new float[count];
            for (var i = 0; i < count; i++)
            {
                var b0 = dataBytes[i * 3];
                var b1 = dataBytes[i * 3 + 1];
                var b2 = dataBytes[i * 3 + 2];
                var raw = b0 | (b1 << 8) | (b2 << 16);
                if ((raw & 0x800000) != 0) raw |= unchecked((int)0xFF000000);
                samples[i] = raw / 8388608f;
            }
        }
        else if (audioFormat == 3 && bitsPerSample == 32)
        {
            var count = dataBytes.Length / 4;
            samples = new float[count];
            for (var i = 0; i < count; i++)
                samples[i] = BitConverter.Int32BitsToSingle(BinaryPrimitives.ReadInt32LittleEndian(dataBytes.AsSpan(i * 4, 4)));
        }
        else
        {
            throw new HbxException($"HBX-AUDIO-0006: Unsupported WAV format={audioFormat}, bits={bitsPerSample}. Supported: PCM 16/24-bit and IEEE float 32-bit.");
        }

        return new WavAudioData(sampleRate, channels, bitsPerSample, samples);
    }

    public static void WritePcm16Wav(string path, WavAudioData audio)
    {
        if (audio.Channels <= 0 || audio.SampleRate <= 0)
            throw new HbxException("HBX-AUDIO-0007: Invalid audio format parameters.");
        var dir = Path.GetDirectoryName(path);
        if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);

        var dataBytes = audio.InterleavedSamples.Length * 2;
        using var fs = File.Create(path);
        using var bw = new BinaryWriter(fs, Encoding.ASCII, leaveOpen: false);
        bw.Write("RIFF".ToCharArray());
        bw.Write(36 + dataBytes);
        bw.Write("WAVE".ToCharArray());
        bw.Write("fmt ".ToCharArray());
        bw.Write(16);
        bw.Write((short)1); // PCM
        bw.Write((short)audio.Channels);
        bw.Write(audio.SampleRate);
        bw.Write(audio.SampleRate * audio.Channels * 2);
        bw.Write((short)(audio.Channels * 2));
        bw.Write((short)16);
        bw.Write("data".ToCharArray());
        bw.Write(dataBytes);
        for (var i = 0; i < audio.InterleavedSamples.Length; i++)
        {
            var clamped = Math.Clamp(audio.InterleavedSamples[i], -1f, 1f);
            bw.Write((short)Math.Round(clamped * 32767f));
        }
    }
}

// =========================================================================
// HyperBoostX DJ Studio Core Engine
// =========================================================================

public sealed record DjCuePoint(int Slot, string Label, double PositionSeconds);

public sealed record DjTrackAnalysis(
    string TrackId,
    string FilePath,
    string Title,
    string Artist,
    double DurationSeconds,
    int SampleRate,
    int Channels,
    double Bpm,
    string MusicalKey,
    IReadOnlyList<float> WaveformPeaks,
    IReadOnlyList<double> BeatGridSeconds,
    IReadOnlyList<DjCuePoint> HotCues);

public sealed record DjPlaylist(string Id, string Name, IReadOnlyList<string> TrackIds, DateTimeOffset UpdatedUtc);

public sealed record DjMidiMapping(
    string ControllerName,
    int MidiChannel,
    int ControlOrNoteNumber,
    string MessageType,
    string TargetDeck,
    string TargetParameter);

public sealed record DjDeckState(
    string DeckId,
    string? LoadedTrackId,
    string? LoadedTrackPath,
    bool IsPlaying,
    double PositionSeconds,
    double TrackBpm,
    double PitchRatio,
    double Gain,
    double EqLow,
    double EqMid,
    double EqHigh,
    bool SyncEnabled)
{
    public double EffectiveBpm => TrackBpm * PitchRatio;
}

public sealed record DjMixerState(
    DjDeckState DeckA,
    DjDeckState DeckB,
    double Crossfader, // -1.0 = full A, 0.0 = center, +1.0 = full B
    double MasterGain,
    bool IsRecording,
    string? RecordingOutputPath);

public sealed record DjLibraryDocument(
    IReadOnlyList<DjTrackAnalysis> Tracks,
    IReadOnlyList<DjPlaylist> Playlists,
    IReadOnlyList<DjMidiMapping> MidiMappings);

public sealed class DjStudioEngine
{
    private static readonly string[] NoteNames = ["C", "C#", "D", "D#", "E", "F", "F#", "G", "G#", "A", "A#", "B"];
    // Krumhansl-Schmuckler tonal profiles for real key estimation
    private static readonly double[] MajorProfile = [6.35, 2.23, 3.48, 2.33, 4.38, 4.09, 2.52, 5.19, 2.39, 3.66, 2.29, 2.88];
    private static readonly double[] MinorProfile = [6.33, 2.68, 3.52, 5.38, 2.60, 3.53, 2.54, 4.75, 3.98, 2.69, 3.34, 3.17];
    private static readonly HashSet<string> SupportedAudioExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".wav", ".mp3", ".flac", ".m4a", ".ogg", ".aiff"
    };

    private readonly DocumentStore? _documents;
    private readonly List<DjTrackAnalysis> _tracks = [];
    private readonly List<DjPlaylist> _playlists = [];
    private readonly List<DjMidiMapping> _midiMappings = [];

    public DjMixerState Mixer { get; private set; } = new(
        new DjDeckState("DeckA", null, null, false, 0, 0, 1.0, 1.0, 1.0, 1.0, 1.0, false),
        new DjDeckState("DeckB", null, null, false, 0, 0, 1.0, 1.0, 1.0, 1.0, 1.0, false),
        0.0,
        1.0,
        false,
        null);

    public IReadOnlyList<DjTrackAnalysis> Tracks => _tracks;
    public IReadOnlyList<DjPlaylist> Playlists => _playlists;
    public IReadOnlyList<DjMidiMapping> MidiMappings => _midiMappings;

    public DjStudioEngine(DocumentStore? documents = null)
    {
        _documents = documents;
        if (_documents is not null)
        {
            var saved = _documents.Read("dj-library", new DjLibraryDocument([], [], []));
            _tracks.AddRange(saved.Tracks);
            _playlists.AddRange(saved.Playlists);
            _midiMappings.AddRange(saved.MidiMappings);
        }
        if (_midiMappings.Count == 0)
            _midiMappings.AddRange(CreateDefaultStandardMidiMappings());
    }

    public static IReadOnlyList<DjMidiMapping> CreateDefaultStandardMidiMappings() =>
    [
        new("Generic USB-MIDI Controller (incl. standard MIDI mode)", 1, 7, "CC", "DeckA", "ChannelVolume"),
        new("Generic USB-MIDI Controller (incl. standard MIDI mode)", 2, 7, "CC", "DeckB", "ChannelVolume"),
        new("Generic USB-MIDI Controller (incl. standard MIDI mode)", 1, 8, "CC", "Master", "Crossfader"),
        new("Generic USB-MIDI Controller (incl. standard MIDI mode)", 1, 11, "NoteOn", "DeckA", "PlayPause"),
        new("Generic USB-MIDI Controller (incl. standard MIDI mode)", 2, 11, "NoteOn", "DeckB", "PlayPause"),
        new("Generic USB-MIDI Controller (incl. standard MIDI mode)", 1, 12, "NoteOn", "DeckA", "Cue"),
        new("Generic USB-MIDI Controller (incl. standard MIDI mode)", 2, 12, "NoteOn", "DeckB", "Cue")
    ];

    public static Fact ControllerProtocolBoundaryFact() => new(
        "DJ Controller / DDJ-FLX10 protocol boundary",
        "Standard USB-MIDI CC/Note controller mapping is natively embedded via NAudio MIDI. Proprietary Pioneer/AlphaTheta DDJ-FLX10 HID/jog-display protocols are NOT bundled without an official SDK license.",
        "DjStudioEngine",
        "Guidance",
        "Available");

    public IReadOnlyList<string> ScanMusicFolder(string folderPath, int maxFiles = 500)
    {
        if (string.IsNullOrWhiteSpace(folderPath) || !Directory.Exists(folderPath))
            return [];
        var found = new List<string>();
        foreach (var file in Directory.EnumerateFiles(folderPath, "*.*", SearchOption.AllDirectories))
        {
            if (SupportedAudioExtensions.Contains(Path.GetExtension(file)))
            {
                found.Add(file);
                if (found.Count >= maxFiles) break;
            }
        }
        return found;
    }

    public DjTrackAnalysis AnalyzeWavTrack(string wavPath)
    {
        var wav = WavPcmCodec.ReadWav(wavPath);
        return AnalyzePcmSamples(wavPath, Path.GetFileNameWithoutExtension(wavPath), "Local Audio", wav);
    }

    public DjTrackAnalysis AnalyzePcmSamples(string filePath, string title, string artist, WavAudioData wav)
    {
        var mono = wav.ToMono();
        var bpm = EstimateBpm(mono, wav.SampleRate);
        var key = EstimateKey(mono, wav.SampleRate);
        var waveform = ComputeWaveformPeaks(mono, 128);
        var beatGrid = BuildBeatGrid(wav.DurationSeconds, bpm);
        var trackId = HashString(filePath);

        var analysis = new DjTrackAnalysis(
            trackId,
            filePath,
            string.IsNullOrWhiteSpace(title) ? Path.GetFileNameWithoutExtension(filePath) : title,
            artist,
            Math.Round(wav.DurationSeconds, 3),
            wav.SampleRate,
            wav.Channels,
            Math.Round(bpm, 2),
            key,
            waveform,
            beatGrid,
            []);

        var existingIndex = _tracks.FindIndex(t => string.Equals(t.TrackId, trackId, StringComparison.OrdinalIgnoreCase));
        if (existingIndex >= 0) _tracks[existingIndex] = analysis;
        else _tracks.Add(analysis);
        Save();
        return analysis;
    }

    public DjTrackAnalysis SetHotCue(string trackId, int slot, double positionSeconds, string? label = null)
    {
        if (slot < 1 || slot > 8) throw new HbxException("HBX-DJ-0001: Hot cue slot must be between 1 and 8.");
        var idx = _tracks.FindIndex(t => t.TrackId == trackId);
        if (idx < 0) throw new HbxException("HBX-DJ-0002: Track not found in DJ library.");
        var track = _tracks[idx];
        var clamped = Math.Clamp(positionSeconds, 0d, track.DurationSeconds);
        var cues = track.HotCues.Where(c => c.Slot != slot).Append(new DjCuePoint(slot, label ?? $"Cue {slot}", Math.Round(clamped, 3))).OrderBy(c => c.Slot).ToList();
        var updated = track with { HotCues = cues };
        _tracks[idx] = updated;
        Save();
        return updated;
    }

    public DjPlaylist SavePlaylist(string name, IReadOnlyList<string> trackIds)
    {
        if (string.IsNullOrWhiteSpace(name)) throw new HbxException("HBX-DJ-0003: Playlist name is required.");
        var existing = _playlists.FindIndex(p => string.Equals(p.Name, name.Trim(), StringComparison.OrdinalIgnoreCase));
        var pl = new DjPlaylist(existing >= 0 ? _playlists[existing].Id : Guid.NewGuid().ToString("N")[..12], name.Trim(), trackIds.Distinct().ToList(), DateTimeOffset.UtcNow);
        if (existing >= 0) _playlists[existing] = pl;
        else _playlists.Add(pl);
        Save();
        return pl;
    }

    public DjMixerState LoadTrackToDeck(string deckId, string trackId)
    {
        var track = _tracks.FirstOrDefault(t => t.TrackId == trackId)
            ?? throw new HbxException("HBX-DJ-0004: Track not found in DJ library.");
        if (string.Equals(deckId, "DeckA", StringComparison.OrdinalIgnoreCase))
        {
            Mixer = Mixer with { DeckA = Mixer.DeckA with { LoadedTrackId = track.TrackId, LoadedTrackPath = track.FilePath, TrackBpm = track.Bpm, PositionSeconds = 0, PitchRatio = 1.0 } };
        }
        else if (string.Equals(deckId, "DeckB", StringComparison.OrdinalIgnoreCase))
        {
            Mixer = Mixer with { DeckB = Mixer.DeckB with { LoadedTrackId = track.TrackId, LoadedTrackPath = track.FilePath, TrackBpm = track.Bpm, PositionSeconds = 0, PitchRatio = 1.0 } };
        }
        else
        {
            throw new HbxException("HBX-DJ-0005: Deck must be DeckA or DeckB.");
        }
        return Mixer;
    }

    public DjMixerState SetCrossfader(double position)
    {
        Mixer = Mixer with { Crossfader = Math.Clamp(position, -1.0, 1.0) };
        return Mixer;
    }

    public DjMixerState SetDeckEqAndGain(string deckId, double gain, double eqLow, double eqMid, double eqHigh)
    {
        var g = Math.Clamp(gain, 0.0, 2.0);
        var l = Math.Clamp(eqLow, 0.0, 2.0);
        var m = Math.Clamp(eqMid, 0.0, 2.0);
        var h = Math.Clamp(eqHigh, 0.0, 2.0);
        if (string.Equals(deckId, "DeckA", StringComparison.OrdinalIgnoreCase))
            Mixer = Mixer with { DeckA = Mixer.DeckA with { Gain = g, EqLow = l, EqMid = m, EqHigh = h } };
        else if (string.Equals(deckId, "DeckB", StringComparison.OrdinalIgnoreCase))
            Mixer = Mixer with { DeckB = Mixer.DeckB with { Gain = g, EqLow = l, EqMid = m, EqHigh = h } };
        else
            throw new HbxException("HBX-DJ-0005: Deck must be DeckA or DeckB.");
        return Mixer;
    }

    public DjMixerState SyncDeckBToDeckA()
    {
        if (Mixer.DeckA.EffectiveBpm <= 0 || Mixer.DeckB.TrackBpm <= 0)
            throw new HbxException("HBX-DJ-0006: Both decks must have valid BPM values before sync.");
        var ratio = Math.Clamp(Mixer.DeckA.EffectiveBpm / Mixer.DeckB.TrackBpm, 0.5, 2.0);
        Mixer = Mixer with { DeckB = Mixer.DeckB with { PitchRatio = Math.Round(ratio, 4), SyncEnabled = true } };
        return Mixer;
    }

    public (float GainA, float GainB) ComputeCrossfaderGains()
    {
        // Equal-power crossfade curve
        var norm = (Mixer.Crossfader + 1.0) * 0.5; // 0 = A, 1 = B
        var gainA = (float)(Math.Cos(norm * Math.PI * 0.5) * Mixer.DeckA.Gain * Mixer.MasterGain);
        var gainB = (float)(Math.Sin(norm * Math.PI * 0.5) * Mixer.DeckB.Gain * Mixer.MasterGain);
        return (gainA, gainB);
    }

    public string ExportLibraryJson() => Json.Write(new DjLibraryDocument(_tracks, _playlists, _midiMappings));

    public int ImportLibraryJson(string json)
    {
        var doc = Json.Read<DjLibraryDocument>(json)
            ?? throw new HbxException("HBX-DJ-0007: Invalid DJ library JSON.");
        var added = 0;
        foreach (var t in doc.Tracks)
        {
            if (_tracks.All(x => x.TrackId != t.TrackId)) { _tracks.Add(t); added++; }
        }
        foreach (var p in doc.Playlists)
        {
            if (_playlists.All(x => x.Id != p.Id)) _playlists.Add(p);
        }
        Save();
        return added;
    }

    private void Save()
    {
        var doc = new DjLibraryDocument(_tracks, _playlists, _midiMappings);
        _documents?.Update("dj-library", doc, _ => doc);
    }

    public static double EstimateBpm(float[] monoSamples, int sampleRate)
    {
        if (monoSamples.Length < sampleRate || sampleRate <= 0) return 0d;
        // Compute onset energy envelope at ~100 frames/sec (hop = sampleRate / 100)
        var hop = Math.Max(64, sampleRate / 100);
        var frameCount = monoSamples.Length / hop;
        if (frameCount < 40) return 0d;

        var energy = new double[frameCount];
        for (var f = 0; f < frameCount; f++)
        {
            double sum = 0;
            var start = f * hop;
            var end = Math.Min(monoSamples.Length, start + hop);
            for (var i = start; i < end; i++) sum += monoSamples[i] * monoSamples[i];
            energy[f] = Math.Sqrt(sum / Math.Max(1, end - start));
        }

        // Half-wave rectified first-order difference (onset strength)
        var onset = new double[frameCount];
        for (var f = 1; f < frameCount; f++)
            onset[f] = Math.Max(0, energy[f] - energy[f - 1]);

        var envRate = sampleRate / (double)hop;
        var minLag = Math.Max(1, (int)Math.Round(envRate * 60.0 / 190.0)); // 190 BPM max
        var maxLag = Math.Min(frameCount / 2, (int)Math.Round(envRate * 60.0 / 65.0)); // 65 BPM min
        if (maxLag <= minLag) return 0d;

        var bestLag = minLag;
        var bestScore = double.NegativeInfinity;
        for (var lag = minLag; lag <= maxLag; lag++)
        {
            double corr = 0;
            var n = frameCount - lag;
            for (var i = 0; i < n; i++) corr += onset[i] * onset[i + lag];
            corr /= Math.Max(1, n);
            if (corr > bestScore)
            {
                bestScore = corr;
                bestLag = lag;
            }
        }

        if (bestScore <= 1e-9) return 0d;
        var bpm = 60.0 * envRate / bestLag;
        // Fold into standard DJ range 70..175 BPM
        while (bpm < 70.0) bpm *= 2.0;
        while (bpm > 175.0) bpm /= 2.0;
        return bpm;
    }

    public static string EstimateKey(float[] monoSamples, int sampleRate)
    {
        if (monoSamples.Length < 1024 || sampleRate <= 0) return "Unknown";
        // Analyze up to 3 seconds using Goertzel power across MIDI pitches 48 (C3) to 83 (B5)
        var maxSamples = Math.Min(monoSamples.Length, sampleRate * 3);
        var chroma = new double[12];
        for (var midi = 48; midi <= 83; midi++)
        {
            var freq = 440.0 * Math.Pow(2.0, (midi - 69) / 12.0);
            var power = GoertzelMagnitudeSquared(monoSamples, maxSamples, sampleRate, freq);
            chroma[midi % 12] += power;
        }
        var total = chroma.Sum();
        if (total <= 1e-12) return "Unknown";

        var bestKey = "C Major";
        var bestCorr = double.NegativeInfinity;
        for (var root = 0; root < 12; root++)
        {
            var maj = PearsonRotation(chroma, MajorProfile, root);
            if (maj > bestCorr) { bestCorr = maj; bestKey = $"{NoteNames[root]} Major"; }
            var min = PearsonRotation(chroma, MinorProfile, root);
            if (min > bestCorr) { bestCorr = min; bestKey = $"{NoteNames[root]} Minor"; }
        }
        return bestKey;
    }

    private static double GoertzelMagnitudeSquared(float[] samples, int count, int sampleRate, double targetFreq)
    {
        var omega = 2.0 * Math.PI * targetFreq / sampleRate;
        var coeff = 2.0 * Math.Cos(omega);
        double sPrev = 0, sPrev2 = 0;
        for (var i = 0; i < count; i++)
        {
            var s = samples[i] + coeff * sPrev - sPrev2;
            sPrev2 = sPrev;
            sPrev = s;
        }
        return sPrev2 * sPrev2 + sPrev * sPrev - coeff * sPrev * sPrev2;
    }

    private static double PearsonRotation(double[] chroma, double[] profile, int root)
    {
        double meanC = 0, meanP = 0;
        for (var i = 0; i < 12; i++) { meanC += chroma[(i + root) % 12]; meanP += profile[i]; }
        meanC /= 12.0; meanP /= 12.0;
        double num = 0, denC = 0, denP = 0;
        for (var i = 0; i < 12; i++)
        {
            var dc = chroma[(i + root) % 12] - meanC;
            var dp = profile[i] - meanP;
            num += dc * dp;
            denC += dc * dc;
            denP += dp * dp;
        }
        var denom = Math.Sqrt(denC * denP);
        return denom > 1e-12 ? num / denom : 0d;
    }

    public static IReadOnlyList<float> ComputeWaveformPeaks(float[] monoSamples, int buckets)
    {
        if (monoSamples.Length == 0 || buckets <= 0) return [];
        var result = new float[buckets];
        var step = Math.Max(1, monoSamples.Length / buckets);
        for (var b = 0; b < buckets; b++)
        {
            var start = b * step;
            var end = Math.Min(monoSamples.Length, start + step);
            var peak = 0f;
            for (var i = start; i < end; i++)
            {
                var abs = Math.Abs(monoSamples[i]);
                if (abs > peak) peak = abs;
            }
            result[b] = (float)Math.Round(peak, 4);
        }
        return result;
    }

    public static IReadOnlyList<double> BuildBeatGrid(double durationSeconds, double bpm)
    {
        if (durationSeconds <= 0 || bpm <= 0) return [];
        var beatInterval = 60.0 / bpm;
        var grid = new List<double>();
        for (var t = 0.0; t < durationSeconds && grid.Count < 4096; t += beatInterval)
            grid.Add(Math.Round(t, 4));
        return grid;
    }

    private static string HashString(string text)
    {
        var hash = System.Security.Cryptography.SHA256.HashData(Encoding.UTF8.GetBytes(text.ToLowerInvariant()));
        return Convert.ToHexString(hash)[..16];
    }
}

// =========================================================================
// HyperBoostX DAW Lite Core Engine (Multitrack, Clip DSP, Undo/Redo, Autosave, VST3 Safe Discovery)
// =========================================================================

public sealed record DawClip(
    string ClipId,
    string Name,
    string SourceWavPath,
    double StartTimeSeconds,
    double TrimStartSeconds,
    double TrimEndSeconds,
    double FadeInSeconds,
    double FadeOutSeconds,
    double Gain,
    bool Normalize,
    double LowPassCutoffHz = 0);

public sealed record DawTrack(
    string TrackId,
    string Name,
    double Volume,
    double Pan, // -1.0 left .. +1.0 right
    bool Mute,
    bool Solo,
    IReadOnlyList<DawClip> Clips);

public sealed record DawProject(
    string ProjectId,
    string Name,
    int SampleRate,
    double TempoBpm,
    IReadOnlyList<DawTrack> Tracks,
    DateTimeOffset UpdatedUtc);

public sealed record Vst3PluginDescriptor(
    string Name,
    string Path,
    bool IsDirectoryBundle,
    long SizeBytes,
    string SafetyNotice);

public sealed class DawLiteEngine
{
    private readonly DocumentStore? _documents;
    private readonly Stack<DawProject> _undoStack = new();
    private readonly Stack<DawProject> _redoStack = new();

    public DawProject CurrentProject { get; private set; }
    public bool CanUndo => _undoStack.Count > 0;
    public bool CanRedo => _redoStack.Count > 0;

    public DawLiteEngine(DocumentStore? documents = null, string projectName = "Untitled Project")
    {
        _documents = documents;
        var defaultProject = new DawProject(Guid.NewGuid().ToString("N")[..12], projectName, 44100, 120.0, [], DateTimeOffset.UtcNow);
        CurrentProject = _documents is not null
            ? _documents.Read("daw-autosave", defaultProject)
            : defaultProject;
    }

    private void CommitMutation(DawProject next)
    {
        _undoStack.Push(CurrentProject);
        _redoStack.Clear();
        CurrentProject = next with { UpdatedUtc = DateTimeOffset.UtcNow };
        Autosave();
    }

    public DawTrack AddTrack(string name, double volume = 1.0, double pan = 0.0)
    {
        var track = new DawTrack(Guid.NewGuid().ToString("N")[..10], string.IsNullOrWhiteSpace(name) ? $"Track {CurrentProject.Tracks.Count + 1}" : name.Trim(), Math.Clamp(volume, 0.0, 2.0), Math.Clamp(pan, -1.0, 1.0), false, false, []);
        CommitMutation(CurrentProject with { Tracks = CurrentProject.Tracks.Append(track).ToList() });
        return track;
    }

    public DawClip AddClip(string trackId, string name, string sourceWavPath, double startTimeSeconds = 0, double trimStartSeconds = 0, double trimEndSeconds = 0, double fadeInSeconds = 0, double fadeOutSeconds = 0, double gain = 1.0, bool normalize = false, double lowPassCutoffHz = 0)
    {
        if (!File.Exists(sourceWavPath)) throw new HbxException("HBX-DAW-0001: Clip WAV file not found.");
        var idx = FindTrackIndex(trackId);
        var clip = new DawClip(Guid.NewGuid().ToString("N")[..10], name, sourceWavPath, Math.Max(0, startTimeSeconds), Math.Max(0, trimStartSeconds), Math.Max(0, trimEndSeconds), Math.Max(0, fadeInSeconds), Math.Max(0, fadeOutSeconds), Math.Clamp(gain, 0.0, 4.0), normalize, Math.Max(0, lowPassCutoffHz));
        var tracks = CurrentProject.Tracks.ToList();
        tracks[idx] = tracks[idx] with { Clips = tracks[idx].Clips.Append(clip).ToList() };
        CommitMutation(CurrentProject with { Tracks = tracks });
        return clip;
    }

    public (DawClip Left, DawClip Right) SplitClip(string trackId, string clipId, double splitOffsetSeconds)
    {
        if (splitOffsetSeconds <= 0.01) throw new HbxException("HBX-DAW-0005: Split offset must be greater than 0.01s.");
        var tIdx = FindTrackIndex(trackId);
        var track = CurrentProject.Tracks[tIdx];
        var cIdx = track.Clips.ToList().FindIndex(c => c.ClipId == clipId);
        if (cIdx < 0) throw new HbxException("HBX-DAW-0006: Clip not found on track.");
        var orig = track.Clips[cIdx];
        var wav = WavPcmCodec.ReadWav(orig.SourceWavPath);
        var effectiveEnd = orig.TrimEndSeconds > 0 ? Math.Min(orig.TrimEndSeconds, wav.DurationSeconds) : wav.DurationSeconds;
        var splitSourcePos = orig.TrimStartSeconds + splitOffsetSeconds;
        if (splitSourcePos >= effectiveEnd - 0.01)
            throw new HbxException("HBX-DAW-0007: Split point lies past the end of the clip.");

        var left = orig with { ClipId = Guid.NewGuid().ToString("N")[..10], Name = orig.Name + " (Part 1)", TrimEndSeconds = Math.Round(splitSourcePos, 4), FadeOutSeconds = 0 };
        var right = orig with { ClipId = Guid.NewGuid().ToString("N")[..10], Name = orig.Name + " (Part 2)", StartTimeSeconds = Math.Round(orig.StartTimeSeconds + splitOffsetSeconds, 4), TrimStartSeconds = Math.Round(splitSourcePos, 4), FadeInSeconds = 0 };
        var clips = track.Clips.ToList();
        clips.RemoveAt(cIdx);
        clips.Insert(cIdx, left);
        clips.Insert(cIdx + 1, right);
        var tracks = CurrentProject.Tracks.ToList();
        tracks[tIdx] = track with { Clips = clips };
        CommitMutation(CurrentProject with { Tracks = tracks });
        return (left, right);
    }

    public DawProject Undo()
    {
        if (_undoStack.Count == 0) return CurrentProject;
        _redoStack.Push(CurrentProject);
        CurrentProject = _undoStack.Pop();
        Autosave();
        return CurrentProject;
    }

    public DawProject Redo()
    {
        if (_redoStack.Count == 0) return CurrentProject;
        _undoStack.Push(CurrentProject);
        CurrentProject = _redoStack.Pop();
        Autosave();
        return CurrentProject;
    }

    public void Autosave() => _documents?.Update("daw-autosave", CurrentProject, _ => CurrentProject);

    public void SaveProjectFile(string filePath)
    {
        var dir = Path.GetDirectoryName(filePath);
        if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
        File.WriteAllText(filePath, Json.Write(CurrentProject));
    }

    public DawProject LoadProjectFile(string filePath)
    {
        if (!File.Exists(filePath)) throw new HbxException("HBX-DAW-0002: DAW project file does not exist.");
        var loaded = Json.Read<DawProject>(File.ReadAllText(filePath))
            ?? throw new HbxException("HBX-DAW-0003: Invalid DAW project JSON.");
        CommitMutation(loaded);
        return CurrentProject;
    }

    /// <summary>
    /// Renders all unmuted tracks (honoring Solo, Volume, Pan, Clip Trim, Fade-In/Out, Normalize, Gain)
    /// into a stereo 16-bit PCM WAV file using clean-room DSP.
    /// </summary>
    public (string OutputPath, double DurationSeconds, float PeakAmplitude) ExportMixdownWav(string outputWavPath)
    {
        var sr = CurrentProject.SampleRate;
        var anySolo = CurrentProject.Tracks.Any(t => t.Solo);
        var activeTracks = CurrentProject.Tracks.Where(t => !t.Mute && (!anySolo || t.Solo)).ToList();

        var renderedClips = new List<(int StartFrame, float[] StereoSamples)>();
        var totalFrames = 0;

        foreach (var track in activeTracks)
        {
            var leftGain = (float)(track.Volume * Math.Cos((track.Pan + 1.0) * 0.25 * Math.PI));
            var rightGain = (float)(track.Volume * Math.Sin((track.Pan + 1.0) * 0.25 * Math.PI));

            foreach (var clip in track.Clips)
            {
                if (!File.Exists(clip.SourceWavPath)) continue;
                var wav = WavPcmCodec.ReadWav(clip.SourceWavPath);
                var mono = wav.ToMono();
                var startIdx = Math.Clamp((int)Math.Round(clip.TrimStartSeconds * wav.SampleRate), 0, mono.Length);
                var endIdx = clip.TrimEndSeconds > 0
                    ? Math.Clamp((int)Math.Round(clip.TrimEndSeconds * wav.SampleRate), startIdx, mono.Length)
                    : mono.Length;
                var len = Math.Max(0, endIdx - startIdx);
                if (len == 0) continue;

                // Slice + linear resample if needed
                var outLen = wav.SampleRate == sr ? len : Math.Max(1, (int)Math.Round(len * (sr / (double)wav.SampleRate)));
                var buffer = new float[outLen];
                if (wav.SampleRate == sr)
                {
                    Array.Copy(mono, startIdx, buffer, 0, outLen);
                }
                else
                {
                    var ratio = wav.SampleRate / (double)sr;
                    for (var i = 0; i < outLen; i++)
                    {
                        var pos = startIdx + i * ratio;
                        var i0 = Math.Clamp((int)pos, startIdx, endIdx - 1);
                        var i1 = Math.Clamp(i0 + 1, startIdx, endIdx - 1);
                        var frac = (float)(pos - Math.Floor(pos));
                        buffer[i] = mono[i0] * (1f - frac) + mono[i1] * frac;
                    }
                }

                // Normalize to -1 dBFS (~0.891) if requested
                if (clip.Normalize)
                {
                    var maxAbs = 0f;
                    for (var i = 0; i < buffer.Length; i++) maxAbs = Math.Max(maxAbs, Math.Abs(buffer[i]));
                    if (maxAbs > 1e-6f)
                    {
                        var normGain = 0.891f / maxAbs;
                        for (var i = 0; i < buffer.Length; i++) buffer[i] *= normGain;
                    }
                }

                // Optional basic 1-pole low-pass filter DSP effect when LowPassCutoffHz > 0
                if (clip.LowPassCutoffHz > 20 && clip.LowPassCutoffHz < sr * 0.45)
                {
                    var rc = 1.0 / (2.0 * Math.PI * clip.LowPassCutoffHz);
                    var dt = 1.0 / sr;
                    var alpha = (float)(dt / (rc + dt));
                    var prev = buffer[0];
                    for (var i = 1; i < buffer.Length; i++)
                    {
                        prev = prev + alpha * (buffer[i] - prev);
                        buffer[i] = prev;
                    }
                }

                // Clip gain + linear fade-in & fade-out
                var fadeInSamples = Math.Min(buffer.Length, (int)Math.Round(clip.FadeInSeconds * sr));
                var fadeOutSamples = Math.Min(buffer.Length, (int)Math.Round(clip.FadeOutSeconds * sr));
                var clipGain = (float)clip.Gain;
                for (var i = 0; i < buffer.Length; i++)
                {
                    var env = clipGain;
                    if (fadeInSamples > 0 && i < fadeInSamples) env *= i / (float)fadeInSamples;
                    if (fadeOutSamples > 0 && i >= buffer.Length - fadeOutSamples)
                        env *= (buffer.Length - i) / (float)fadeOutSamples;
                    buffer[i] *= env;
                }

                var stereo = new float[buffer.Length * 2];
                for (var i = 0; i < buffer.Length; i++)
                {
                    stereo[i * 2] = buffer[i] * leftGain;
                    stereo[i * 2 + 1] = buffer[i] * rightGain;
                }
                var startFrame = (int)Math.Round(clip.StartTimeSeconds * sr);
                renderedClips.Add((startFrame, stereo));
                totalFrames = Math.Max(totalFrames, startFrame + buffer.Length);
            }
        }

        if (totalFrames == 0) totalFrames = sr / 10; // 100ms silent frame when empty
        var mix = new float[totalFrames * 2];
        foreach (var (startFrame, stereo) in renderedClips)
        {
            var baseOffset = startFrame * 2;
            for (var i = 0; i < stereo.Length && baseOffset + i < mix.Length; i++)
                mix[baseOffset + i] += stereo[i];
        }

        // Soft limiter / clamp to prevent clipping
        var peak = 0f;
        for (var i = 0; i < mix.Length; i++)
        {
            mix[i] = Math.Clamp(mix[i], -1f, 1f);
            peak = Math.Max(peak, Math.Abs(mix[i]));
        }

        WavPcmCodec.WritePcm16Wav(outputWavPath, new WavAudioData(sr, 2, 16, mix));
        return (outputWavPath, Math.Round(totalFrames / (double)sr, 3), (float)Math.Round(peak, 4));
    }

    /// <summary>
    /// Strictly read-only VST3 directory discovery. Never loads or executes third-party native DLLs.
    /// </summary>
    public static IReadOnlyList<Vst3PluginDescriptor> DiscoverVst3PluginsReadOnly(IEnumerable<string>? customRoots = null)
    {
        var roots = new List<string>();
        if (customRoots is not null) roots.AddRange(customRoots);
        else
        {
            var common = Environment.GetFolderPath(Environment.SpecialFolder.CommonProgramFiles);
            if (!string.IsNullOrWhiteSpace(common)) roots.Add(Path.Combine(common, "VST3"));
            var local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            if (!string.IsNullOrWhiteSpace(local)) roots.Add(Path.Combine(local, "Programs", "Common", "VST3"));
        }

        var results = new List<Vst3PluginDescriptor>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var root in roots.Where(Directory.Exists))
        {
            try
            {
                foreach (var entry in Directory.EnumerateFileSystemEntries(root, "*.vst3", SearchOption.AllDirectories).Take(250))
                {
                    if (!seen.Add(entry)) continue;
                    var isDir = Directory.Exists(entry);
                    long size = 0;
                    if (!isDir) { try { size = new FileInfo(entry).Length; } catch { } }
                    results.Add(new Vst3PluginDescriptor(
                        Path.GetFileNameWithoutExtension(entry),
                        entry,
                        isDir,
                        size,
                        "Discovered read-only; plugin binary is NOT loaded or executed by HyperBoostX."));
                }
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        }
        return results;
    }

    private int FindTrackIndex(string trackId)
    {
        var idx = CurrentProject.Tracks.ToList().FindIndex(t => t.TrackId == trackId);
        if (idx < 0) throw new HbxException("HBX-DAW-0004: Track not found in DAW project.");
        return idx;
    }
}
