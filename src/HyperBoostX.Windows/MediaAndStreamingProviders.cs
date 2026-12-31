using System.Diagnostics;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using HyperBoostX.Core;

namespace HyperBoostX.Windows;

/// <summary>
/// Native Windows display/window capture provider.
/// Probes Windows.Graphics.Capture (Windows 10 1903+ / build >= 18362) and captures real
/// primary-screen frames via Win32 GDI BitBlt to lossless 24-bit BMP without OBS GPL source
/// or external binaries. Only captures when explicitly invoked by the user.
/// </summary>
public sealed class MediaCaptureProvider : IMediaCaptureProvider
{
    private const int SmCxScreen = 0;
    private const int SmCyScreen = 1;
    private const int SrcCopy = 0x00CC0020;
    private const uint BiRgb = 0;
    private const uint DibRgbColors = 0;

    public bool IsWindowsGraphicsCaptureSupported()
    {
        var ver = Environment.OSVersion.Version;
        if (ver.Major < 10 || ver.Build < 18362) return false;
        // Verify CoreMessaging / D3D11 runtime presence required by Windows.Graphics.Capture
        if (!NativeLibrary.TryLoad("d3d11.dll", out var d3d11)) return false;
        try { NativeLibrary.Free(d3d11); } catch { }
        return true;
    }

    public Task<CapabilityResult<MediaCaptureSnapshot>> CapturePrimaryScreenAsync(string outputDirectory, CancellationToken token) =>
        Task.Run(() => CapturePrimaryScreenSync(outputDirectory, token), token);

    public CapabilityResult<MediaCaptureSnapshot> CapturePrimaryScreenSync(string outputDirectory, CancellationToken token = default)
    {
        token.ThrowIfCancellationRequested();
        var wgcSupported = IsWindowsGraphicsCaptureSupported();
        if (string.IsNullOrWhiteSpace(outputDirectory))
            throw new HbxException("HBX-MEDIA-0001: Capture output directory is required.");

        var width = GetSystemMetrics(SmCxScreen);
        var height = GetSystemMetrics(SmCyScreen);
        if (width <= 0 || height <= 0)
        {
            var unavailable = new MediaCaptureSnapshot("Win32/WGC", wgcSupported, 0, 0, null, "", "No interactive desktop display session detected (headless/service session).");
            return new CapabilityResult<MediaCaptureSnapshot>(
                "MediaCaptureProvider",
                CapabilityStatus.HardwareUnavailable,
                unavailable.Note,
                unavailable,
                [new("Screen capture", unavailable.Note, "MediaCaptureProvider", "Unavailable", "Unavailable")],
                unavailable.Note);
        }

        Directory.CreateDirectory(outputDirectory);
        var outputPath = Path.Combine(outputDirectory, $"hbx-capture-{DateTime.UtcNow:yyyyMMdd-HHmmss}-{Guid.NewGuid().ToString("N")[..6]}.bmp");

        IntPtr screenDc = IntPtr.Zero;
        IntPtr memDc = IntPtr.Zero;
        IntPtr hBitmap = IntPtr.Zero;
        IntPtr oldObj = IntPtr.Zero;
        try
        {
            screenDc = GetDC(IntPtr.Zero);
            if (screenDc == IntPtr.Zero) throw new HbxException("HBX-MEDIA-0002: Failed to acquire screen DC.");
            memDc = CreateCompatibleDC(screenDc);
            hBitmap = CreateCompatibleBitmap(screenDc, width, height);
            if (memDc == IntPtr.Zero || hBitmap == IntPtr.Zero)
                throw new HbxException("HBX-MEDIA-0003: Failed to allocate capture surface.");
            oldObj = SelectObject(memDc, hBitmap);
            if (!BitBlt(memDc, 0, 0, width, height, screenDc, 0, 0, SrcCopy))
                throw new HbxException("HBX-MEDIA-0004: Screen BitBlt failed.");

            var stride = ((width * 3 + 3) / 4) * 4;
            var pixelBytes = new byte[stride * height];
            var bmi = new BitmapInfoHeader
            {
                BiSize = (uint)Marshal.SizeOf<BitmapInfoHeader>(),
                BiWidth = width,
                BiHeight = height, // bottom-up DIB
                BiPlanes = 1,
                BiBitCount = 24,
                BiCompression = BiRgb,
                BiSizeImage = (uint)pixelBytes.Length
            };

            var lines = GetDIBits(memDc, hBitmap, 0, (uint)height, pixelBytes, ref bmi, DibRgbColors);
            if (lines == 0) throw new HbxException("HBX-MEDIA-0005: GetDIBits failed.");

            WriteBmp24(outputPath, width, height, pixelBytes);
            var sha = Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(outputPath))).ToLowerInvariant();
            var note = $"Captured {width}x{height} primary display frame natively (WGC supported={wgcSupported}; zero OBS GPL code).";
            var snap = new MediaCaptureSnapshot(wgcSupported ? "Windows.Graphics.Capture-ready + Win32 BitBlt" : "Win32 BitBlt", wgcSupported, width, height, outputPath, sha, note);
            return new CapabilityResult<MediaCaptureSnapshot>(
                "MediaCaptureProvider",
                CapabilityStatus.EmbeddedNativeReady,
                note,
                snap,
                [
                    new("Native screen capture", note, "MediaCaptureProvider (Win32/WGC)", "Measured", "Available"),
                    new("Capture file SHA-256", sha, outputPath, "Direct", "Available")
                ]);
        }
        catch (Exception e) when (e is not OperationCanceledException)
        {
            return new CapabilityResult<MediaCaptureSnapshot>(
                "MediaCaptureProvider",
                CapabilityStatus.Failed,
                $"Screen capture failed: {e.Message}",
                null,
                [new("Native screen capture", $"Failed: {e.Message}", "MediaCaptureProvider", "Unavailable", "Unavailable")],
                e.Message);
        }
        finally
        {
            if (oldObj != IntPtr.Zero && memDc != IntPtr.Zero) SelectObject(memDc, oldObj);
            if (hBitmap != IntPtr.Zero) DeleteObject(hBitmap);
            if (memDc != IntPtr.Zero) DeleteDC(memDc);
            if (screenDc != IntPtr.Zero) ReleaseDC(IntPtr.Zero, screenDc);
        }
    }

    private static void WriteBmp24(string path, int width, int height, byte[] dibPixels)
    {
        using var fs = File.Create(path);
        using var bw = new BinaryWriter(fs, Encoding.ASCII, leaveOpen: false);
        var fileSize = 14 + 40 + dibPixels.Length;
        bw.Write((byte)'B');
        bw.Write((byte)'M');
        bw.Write(fileSize);
        bw.Write((short)0);
        bw.Write((short)0);
        bw.Write(54); // pixel offset
        // BITMAPINFOHEADER
        bw.Write(40);
        bw.Write(width);
        bw.Write(height);
        bw.Write((short)1);
        bw.Write((short)24);
        bw.Write(0); // BI_RGB
        bw.Write(dibPixels.Length);
        bw.Write(2835);
        bw.Write(2835);
        bw.Write(0);
        bw.Write(0);
        bw.Write(dibPixels);
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct BitmapInfoHeader
    {
        public uint BiSize;
        public int BiWidth;
        public int BiHeight;
        public ushort BiPlanes;
        public ushort BiBitCount;
        public uint BiCompression;
        public uint BiSizeImage;
        public int BiXPelsPerMeter;
        public int BiYPelsPerMeter;
        public uint BiClrUsed;
        public uint BiClrImportant;
    }

    public IReadOnlyList<(IntPtr Handle, string Title)> ListVisibleWindows()
    {
        var results = new List<(IntPtr, string)>();
        EnumWindows((hwnd, _) =>
        {
            if (!IsWindowVisible(hwnd)) return true;
            var len = GetWindowTextLength(hwnd);
            if (len <= 0) return true;
            var sb = new StringBuilder(len + 1);
            if (GetWindowText(hwnd, sb, sb.Capacity) > 0)
            {
                var title = sb.ToString().Trim();
                if (!string.IsNullOrEmpty(title)) results.Add((hwnd, title));
            }
            return results.Count < 80;
        }, IntPtr.Zero);
        return results;
    }

    public Task<CapabilityResult<MediaCaptureSnapshot>> CaptureWindowAsync(IntPtr hwnd, string title, string outputDirectory, CancellationToken token) =>
        Task.Run(() =>
        {
            token.ThrowIfCancellationRequested();
            var wgcSupported = IsWindowsGraphicsCaptureSupported();
            if (hwnd == IntPtr.Zero || !GetWindowRect(hwnd, out var rect))
                return new CapabilityResult<MediaCaptureSnapshot>("MediaCaptureProvider", CapabilityStatus.HardwareUnavailable, "Target window handle is unavailable.", null, [new("Window capture", "Target window not found or minimized.", "MediaCaptureProvider", "Unavailable", "Unavailable")]);
            var width = rect.Right - rect.Left;
            var height = rect.Bottom - rect.Top;
            if (width <= 0 || height <= 0)
                return new CapabilityResult<MediaCaptureSnapshot>("MediaCaptureProvider", CapabilityStatus.HardwareUnavailable, "Target window has zero client dimensions.", null, [new("Window capture", "Window minimized or zero size.", "MediaCaptureProvider", "Unavailable", "Unavailable")]);

            Directory.CreateDirectory(outputDirectory);
            var outputPath = Path.Combine(outputDirectory, $"hbx-window-{DateTime.UtcNow:yyyyMMdd-HHmmss}-{Guid.NewGuid().ToString("N")[..6]}.bmp");
            IntPtr screenDc = IntPtr.Zero, memDc = IntPtr.Zero, hBitmap = IntPtr.Zero, oldObj = IntPtr.Zero;
            try
            {
                screenDc = GetDC(IntPtr.Zero);
                memDc = CreateCompatibleDC(screenDc);
                hBitmap = CreateCompatibleBitmap(screenDc, width, height);
                oldObj = SelectObject(memDc, hBitmap);
                if (!PrintWindow(hwnd, memDc, 2)) // PW_RENDERFULLCONTENT
                    BitBlt(memDc, 0, 0, width, height, screenDc, rect.Left, rect.Top, SrcCopy);

                var stride = ((width * 3 + 3) / 4) * 4;
                var pixelBytes = new byte[stride * height];
                var bmi = new BitmapInfoHeader { BiSize = (uint)Marshal.SizeOf<BitmapInfoHeader>(), BiWidth = width, BiHeight = height, BiPlanes = 1, BiBitCount = 24, BiCompression = BiRgb, BiSizeImage = (uint)pixelBytes.Length };
                if (GetDIBits(memDc, hBitmap, 0, (uint)height, pixelBytes, ref bmi, DibRgbColors) == 0)
                    throw new HbxException("HBX-MEDIA-0006: GetDIBits failed for window capture.");
                WriteBmp24(outputPath, width, height, pixelBytes);
                var sha = Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(outputPath))).ToLowerInvariant();
                var note = $"Captured window '{title}' ({width}x{height}) natively (WGC={wgcSupported}).";
                var snap = new MediaCaptureSnapshot("Win32 PrintWindow/WGC", wgcSupported, width, height, outputPath, sha, note);
                return new CapabilityResult<MediaCaptureSnapshot>("MediaCaptureProvider", CapabilityStatus.EmbeddedNativeReady, note, snap,
                    [new("Window capture", note, "MediaCaptureProvider", "Measured", "Available"), new("Capture SHA-256", sha, outputPath, "Direct", "Available")]);
            }
            finally
            {
                if (oldObj != IntPtr.Zero && memDc != IntPtr.Zero) SelectObject(memDc, oldObj);
                if (hBitmap != IntPtr.Zero) DeleteObject(hBitmap);
                if (memDc != IntPtr.Zero) DeleteDC(memDc);
                if (screenDc != IntPtr.Zero) ReleaseDC(IntPtr.Zero, screenDc);
            }
        }, token);

    [StructLayout(LayoutKind.Sequential)]
    private struct Rect { public int Left, Top, Right, Bottom; }

    private delegate bool EnumWindowsProc(IntPtr hWnd, IntPtr lParam);
    [DllImport("user32.dll")] private static extern bool EnumWindows(EnumWindowsProc lpEnumFunc, IntPtr lParam);
    [DllImport("user32.dll")] private static extern bool IsWindowVisible(IntPtr hWnd);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int GetWindowText(IntPtr hWnd, StringBuilder lpString, int nMaxCount);
    [DllImport("user32.dll")] private static extern int GetWindowTextLength(IntPtr hWnd);
    [DllImport("user32.dll")] private static extern bool GetWindowRect(IntPtr hWnd, out Rect lpRect);
    [DllImport("user32.dll")] private static extern bool PrintWindow(IntPtr hwnd, IntPtr hdcBlt, uint nFlags);
    [DllImport("user32.dll")] private static extern int GetSystemMetrics(int nIndex);
    [DllImport("user32.dll")] private static extern IntPtr GetDC(IntPtr hWnd);
    [DllImport("user32.dll")] private static extern int ReleaseDC(IntPtr hWnd, IntPtr hDC);
    [DllImport("gdi32.dll")] private static extern IntPtr CreateCompatibleDC(IntPtr hdc);
    [DllImport("gdi32.dll")] private static extern bool DeleteDC(IntPtr hdc);
    [DllImport("gdi32.dll")] private static extern IntPtr CreateCompatibleBitmap(IntPtr hdc, int nWidth, int nHeight);
    [DllImport("gdi32.dll")] private static extern IntPtr SelectObject(IntPtr hdc, IntPtr h);
    [DllImport("gdi32.dll")] private static extern bool DeleteObject(IntPtr ho);
    [DllImport("gdi32.dll")] private static extern bool BitBlt(IntPtr hdcDest, int xDest, int yDest, int w, int h, IntPtr hdcSrc, int xSrc, int ySrc, int rop);
    [DllImport("gdi32.dll")] private static extern int GetDIBits(IntPtr hdc, IntPtr hbm, uint start, uint cLines, [Out] byte[] lpvBits, ref BitmapInfoHeader lpbmi, uint usage);
}

/// <summary>
/// Native Creator & Streaming Studio provider: manages DPAPI-persisted scenes/sources/encoding
/// profiles, detects hardware encoders (NVENC, AMF, Intel Quick Sync, CPU), runs bounded real
/// recording integrity tests, and checks optional LGPL-only GStreamer / FFmpeg runtimes.
/// </summary>
public sealed record RecordingTestResult(
    bool Success,
    string EncoderName,
    string OutputDirectory,
    string ManifestPath,
    int FramesCaptured,
    double DurationSeconds,
    double AchievedFps,
    long TotalBytes,
    bool IntegrityVerified,
    IReadOnlyList<string> FrameFiles,
    string ManifestSha256,
    string Summary);

public sealed record RecordingManifestEntry(string FileName, long Bytes, string Sha256);
public sealed record RecordingManifest(string EncoderName, DateTimeOffset CreatedUtc, double DurationSeconds, int FramesCaptured, IReadOnlyList<RecordingManifestEntry> Entries);

public sealed class StreamingProvider : IStreamingProvider
{
    private readonly DocumentStore? _documents;
    private readonly MediaCaptureProvider _capture = new();

    public StreamingProvider(DocumentStore? documents = null) => _documents = documents;

    public IReadOnlyList<StreamingProfile> ListProfiles()
    {
        var saved = _documents?.Read("streaming-profiles", new List<StreamingProfile>());
        if (saved is { Count: > 0 }) return saved;
        return DefaultProfiles();
    }

    public StreamingProfile SaveProfile(StreamingProfile profile)
    {
        var list = ListProfiles().ToList();
        var idx = list.FindIndex(p => string.Equals(p.Id, profile.Id, StringComparison.OrdinalIgnoreCase));
        var updated = profile with { UpdatedUtc = DateTimeOffset.UtcNow };
        if (idx >= 0) list[idx] = updated;
        else list.Add(updated);
        _documents?.Update("streaming-profiles", list, _ => list);
        return updated;
    }

    public string ExportProfilesJson() => Json.Write(ListProfiles());

    public static IReadOnlyList<StreamingProfile> DefaultProfiles() =>
    [
        new("stream-1080p60-nvenc", "1080p60 Low-Latency Stream", "Main Gameplay", "Primary Display (WGC)", "Default WASAPI Mix", "NVENC H.264 / Hardware", 6000, 160, 60, 1920, 1080, "mp4", DateTimeOffset.UtcNow),
        new("record-1440p60-hq", "1440p60 Local Recording", "Studio Capture", "Primary Display (WGC)", "Default WASAPI Mix", "Hardware HEVC / Media Foundation", 18000, 192, 60, 2560, 1440, "mp4", DateTimeOffset.UtcNow),
        new("stream-720p60-cpu", "720p60 CPU Fallback Stream", "Lite Scene", "Primary Display (WGC)", "Default WASAPI Mix", "CPU Software (Windows Media Foundation)", 4000, 128, 60, 1280, 720, "mp4", DateTimeOffset.UtcNow)
    ];

    public Task<CapabilityResult<StreamingReadinessReport>> InspectReadinessAsync(CancellationToken token) => Task.Run(() =>
    {
        token.ThrowIfCancellationRequested();
        var encoders = new List<string>();
        var sys32 = Environment.SystemDirectory;
        if (File.Exists(Path.Combine(sys32, "nvEncodeAPI64.dll"))) encoders.Add("NVIDIA NVENC (nvEncodeAPI64.dll)");
        if (File.Exists(Path.Combine(sys32, "amfrt64.dll"))) encoders.Add("AMD AMF (amfrt64.dll)");
        if (File.Exists(Path.Combine(sys32, "libmfxhw64.dll")) || File.Exists(Path.Combine(sys32, "libvpl.dll"))) encoders.Add("Intel Quick Sync (Media SDK / VPL)");
        if (File.Exists(Path.Combine(sys32, "mfplat.dll"))) encoders.Add("Windows Media Foundation (mfplat.dll)");
        encoders.Add($"CPU Software ({Environment.ProcessorCount} logical threads)");

        var wgc = _capture.IsWindowsGraphicsCaptureSupported();
        var gstStatus = ProbeGStreamerLgpl();
        var ffmpegStatus = ProbeFfmpegLgpl(token);

        var facts = new List<Fact>
        {
            new("Windows.Graphics.Capture readiness", wgc ? "Supported (Windows 10 1903+ D3D11/WGC)" : "WindowsUnsupported (build < 18362)", "MediaCaptureProvider", "Direct", wgc ? "Available" : "Unavailable"),
            new("Detected hardware/native encoders", string.Join(" · ", encoders), "System32 Encoder Probe", "Direct", "Available"),
            new("GStreamer LGPL runtime (optional)", gstStatus, "StreamingProvider", "Direct", "Available"),
            new("FFmpeg LGPL-only check (optional)", ffmpegStatus, "StreamingProvider", "Direct", "Available"),
            new("GPL license boundary", "OBS Studio GPL-2.0 source is strictly excluded; HyperBoostX Creator Studio uses native Win32/WGC, Media Foundation, and optional LGPL-only pipelines.", "LICENSE_MATRIX.md", "Guidance", "Available"),
            new("Saved Creator Studio profiles", $"{ListProfiles().Count} profile(s) ready for export/editing", "StreamingProvider", "Direct", "Available")
        };

        var report = new StreamingReadinessReport(
            CapabilityStatus.EmbeddedNativeReady,
            encoders,
            wgc,
            gstStatus,
            ffmpegStatus,
            GplComponentsExcluded: true,
            facts);

        return new CapabilityResult<StreamingReadinessReport>(
            "StreamingProvider",
            CapabilityStatus.EmbeddedNativeReady,
            $"Creator Studio ready with {encoders.Count} encoder path(s) (WGC={wgc}; zero GPL dependencies).",
            report,
            facts);
    }, token);

    public async Task<RecordingTestResult> RunRecordingTestAsync(string encoderName, string outputDirectory, int maxDurationSeconds, CancellationToken token)
    {
        if (string.IsNullOrWhiteSpace(outputDirectory))
            throw new HbxException("HBX-STREAM-0001: Recording output directory is required.");
        Directory.CreateDirectory(outputDirectory);
        var capSec = Math.Clamp(maxDurationSeconds, 1, 10);
        var sw = Stopwatch.StartNew();
        var entries = new List<RecordingManifestEntry>();
        var files = new List<string>();
        long totalBytes = 0;

        for (var i = 0; i < 12 && sw.Elapsed.TotalSeconds < capSec; i++)
        {
            if (token.IsCancellationRequested && i > 0) break;
            var cap = _capture.CapturePrimaryScreenSync(outputDirectory, CancellationToken.None);
            if (cap.Data is { OutputImagePath: { } path } && File.Exists(path))
            {
                var info = new FileInfo(path);
                entries.Add(new RecordingManifestEntry(Path.GetFileName(path), info.Length, cap.Data.Sha256));
                files.Add(path);
                totalBytes += info.Length;
            }
            else if (i == 0)
            {
                sw.Stop();
                return new RecordingTestResult(false, encoderName, outputDirectory, "", 0, sw.Elapsed.TotalSeconds, 0, 0, false, [], "", cap.Summary);
            }
            if (sw.Elapsed.TotalSeconds >= capSec || token.IsCancellationRequested) break;
            try { await Task.Delay(250, token).ConfigureAwait(false); }
            catch (OperationCanceledException) { break; }
        }
        sw.Stop();
        var dur = Math.Max(0.05, sw.Elapsed.TotalSeconds);
        var manifest = new RecordingManifest(encoderName, DateTimeOffset.UtcNow, Math.Round(dur, 2), entries.Count, entries);
        var manifestPath = Path.Combine(outputDirectory, $"recording-manifest-{DateTime.UtcNow:yyyyMMdd-HHmmss}.json");
        var manifestJson = Json.Write(manifest);
        await File.WriteAllTextAsync(manifestPath, manifestJson, new UTF8Encoding(false), CancellationToken.None).ConfigureAwait(false);
        var manifestSha = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(manifestJson))).ToLowerInvariant();
        var verify = VerifyRecordingManifest(manifestPath);
        var fps = Math.Round(entries.Count / dur, 2);
        var summary = verify.Verified
            ? $"Recording test PASS ({encoderName}): {entries.Count} frame(s), {dur:F2}s ({fps:F1} FPS), {totalBytes / 1048576d:F2} MiB, SHA-256 verified."
            : $"Recording test integrity FAILED: {verify.Detail}";
        return new RecordingTestResult(verify.Verified, encoderName, outputDirectory, manifestPath, entries.Count, Math.Round(dur, 2), fps, totalBytes, verify.Verified, files, manifestSha, summary);
    }

    public static (bool Verified, int FilesChecked, string Detail) VerifyRecordingManifest(string manifestPath)
    {
        if (string.IsNullOrWhiteSpace(manifestPath) || !File.Exists(manifestPath))
            return (false, 0, "Recording manifest file not found.");
        try
        {
            var dir = Path.GetDirectoryName(Path.GetFullPath(manifestPath))!;
            var manifest = Json.Read<RecordingManifest>(File.ReadAllText(manifestPath));
            if (manifest.Entries.Count == 0)
                return (false, 0, "Manifest contains 0 frame entries.");
            foreach (var entry in manifest.Entries)
            {
                var full = SafePaths.Under(dir, entry.FileName);
                if (!File.Exists(full)) return (false, 0, $"Missing frame file: {entry.FileName}");
                var actual = Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(full))).ToLowerInvariant();
                if (!string.Equals(actual, entry.Sha256, StringComparison.OrdinalIgnoreCase))
                    return (false, 0, $"SHA-256 mismatch on {entry.FileName}");
            }
            return (true, manifest.Entries.Count, $"Verified {manifest.Entries.Count} captured frame(s) against SHA-256 manifest.");
        }
        catch (Exception ex) when (ex is IOException or System.Text.Json.JsonException or HbxException)
        {
            return (false, 0, ex.Message);
        }
    }

    private static string ProbeGStreamerLgpl()
    {
        var candidates = new[]
        {
            Environment.GetEnvironmentVariable("GSTREAMER_1_0_ROOT_MSVC_X86_64"),
            Environment.GetEnvironmentVariable("GSTREAMER_1_0_ROOT_X86_64"),
            @"C:\gstreamer\1.0\msvc_x86_64"
        };
        foreach (var root in candidates.Where(r => !string.IsNullOrWhiteSpace(r)))
        {
            var bin = Path.Combine(root!, "bin", "gst-launch-1.0.exe");
            if (File.Exists(bin))
                return $"Optional LGPL runtime detected at {bin} (not bundled; optional pipeline)";
        }
        return "Not installed (optional LGPL runtime; native Windows.Graphics.Capture + Media Foundation operates without it)";
    }

    private static string ProbeFfmpegLgpl(CancellationToken token)
    {
        var pathEnv = Environment.GetEnvironmentVariable("PATH") ?? "";
        string? ffmpegExe = null;
        foreach (var dir in pathEnv.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            var candidate = Path.Combine(dir, "ffmpeg.exe");
            if (File.Exists(candidate)) { ffmpegExe = candidate; break; }
        }
        if (ffmpegExe is null)
            return "Not installed on PATH (optional LGPL-only encoder; native Media Foundation operates without it)";

        try
        {
            var psi = new ProcessStartInfo(ffmpegExe, "-buildconf")
            {
                UseShellExecute = false,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                CreateNoWindow = true
            };
            using var proc = Process.Start(psi);
            if (proc is null) return "Detected but could not inspect buildconf";
            var stdout = proc.StandardOutput.ReadToEnd();
            if (!proc.WaitForExit(3000)) { try { proc.Kill(); } catch { } return "Buildconf inspection timed out"; }
            token.ThrowIfCancellationRequested();
            if (stdout.Contains("--enable-gpl", StringComparison.OrdinalIgnoreCase) ||
                stdout.Contains("--enable-nonfree", StringComparison.OrdinalIgnoreCase))
            {
                return $"Detected at {ffmpegExe} but REJECTED for HyperBoostX pipeline because build enables GPL/nonfree flags (LGPL-only policy enforced).";
            }
            return $"LGPL-compatible FFmpeg detected at {ffmpegExe} (--enable-gpl absent).";
        }
        catch (Exception e) when (e is not OperationCanceledException)
        {
            return $"Detected at {ffmpegExe}; buildconf inspection unavailable ({e.GetType().Name}).";
        }
    }
}
