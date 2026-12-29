using System.Globalization;
using System.Runtime.InteropServices;
using HyperBoostX.Core;

namespace HyperBoostX.Windows;

/// <summary>
/// Native Windows Desktop Window Manager (dwmapi.dll) compositor frame-timing telemetry.
/// Operates without administrator privileges and without any external executable.
/// Explicitly distinguishes DWM compositor pacing from per-game PresentMon DXGI ETW capture.
/// </summary>
public static class NativeFrameTimingProvider
{
    [StructLayout(LayoutKind.Sequential)]
    private struct UnsignedRatio
    {
        public uint Numerator;
        public uint Denominator;
    }

    [StructLayout(LayoutKind.Sequential, Pack = 1)]
    private struct DwmTimingInfo
    {
        public uint CbSize;
        public UnsignedRatio RateRefresh;
        public ulong QpcRefreshPeriod;
        public UnsignedRatio RateCompose;
        public ulong QpcVBlank;
        public ulong CRefresh;
        public uint CDxRefresh;
        public ulong QpcCompose;
        public ulong CFrame;
        public uint CDxPresent;
        public ulong CRefreshFrame;
        public ulong CFrameSubmitted;
        public uint CDxPresentSubmitted;
        public ulong CFrameConfirmed;
        public uint CDxPresentConfirmed;
        public ulong CRefreshConfirmed;
        public uint CDxRefreshConfirmed;
        public ulong CFramesLate;
        public uint CFramesOutstanding;
        public ulong CFrameDisplayed;
        public ulong QpcFrameDisplayed;
        public ulong CRefreshFrameDisplayed;
        public ulong CFrameComplete;
        public ulong QpcFrameComplete;
        public ulong CFramePending;
        public ulong QpcFramePending;
        public ulong CFramesDisplayed;
        public ulong CFramesComplete;
        public ulong CFramesPending;
        public ulong CFramesAvailable;
        public ulong CFramesDropped;
        public ulong CFramesMissed;
        public ulong CRefreshNextDisplayed;
        public ulong CRefreshNextPresented;
        public ulong CRefreshesDisplayed;
        public ulong CRefreshesPresented;
        public ulong CRefreshStarted;
        public ulong CPixelsReceived;
        public ulong CPixelsDrawn;
        public ulong CBuffersEmpty;
    }

    [DllImport("dwmapi.dll")]
    private static extern int DwmGetCompositionTimingInfo(IntPtr hwnd, ref DwmTimingInfo timingInfo);

    [DllImport("kernel32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool QueryPerformanceFrequency(out long frequency);

    public static Task<DiagnosticReport> SampleDwmTimingAsync(CancellationToken token) => Task.Run(async () =>
    {
        token.ThrowIfCancellationRequested();
        var facts = new List<Fact>();
        if (!OperatingSystem.IsWindows())
        {
            facts.Add(new("DWM compositor timing", "Unavailable on non-Windows OS", "dwmapi.dll", "Unavailable", "Unavailable"));
            return new DiagnosticReport("Native Frame Timing (DWM)", DateTimeOffset.UtcNow, facts, []);
        }

        if (!QueryPerformanceFrequency(out var qpcFreq) || qpcFreq <= 0)
        {
            facts.Add(new("DWM compositor timing", "Unavailable (QueryPerformanceFrequency failed)", "kernel32.dll", "Unavailable", "Unavailable"));
            return new DiagnosticReport("Native Frame Timing (DWM)", DateTimeOffset.UtcNow, facts, []);
        }

        var first = new DwmTimingInfo { CbSize = (uint)Marshal.SizeOf<DwmTimingInfo>() };
        var hr1 = DwmGetCompositionTimingInfo(IntPtr.Zero, ref first);
        if (hr1 != 0)
        {
            facts.Add(new("DWM compositor timing", $"Unavailable (DwmGetCompositionTimingInfo HRESULT 0x{hr1:X8}; desktop composition may be inactive)", "dwmapi.dll", "Unavailable", "Unavailable"));
            return new DiagnosticReport("Native Frame Timing (DWM)", DateTimeOffset.UtcNow, facts, []);
        }

        await Task.Delay(500, token).ConfigureAwait(false);

        var second = new DwmTimingInfo { CbSize = (uint)Marshal.SizeOf<DwmTimingInfo>() };
        var hr2 = DwmGetCompositionTimingInfo(IntPtr.Zero, ref second);
        if (hr2 != 0)
        {
            facts.Add(new("DWM compositor timing", $"Unavailable on second sample (HRESULT 0x{hr2:X8})", "dwmapi.dll", "Unavailable", "Unavailable"));
            return new DiagnosticReport("Native Frame Timing (DWM)", DateTimeOffset.UtcNow, facts, []);
        }

        var refreshHz = second.RateRefresh.Denominator > 0
            ? (double)second.RateRefresh.Numerator / second.RateRefresh.Denominator
            : (second.QpcRefreshPeriod > 0 ? (double)qpcFreq / second.QpcRefreshPeriod : 0);
        var refreshPeriodMs = second.QpcRefreshPeriod > 0 ? second.QpcRefreshPeriod * 1000d / qpcFreq : 0;
        var deltaDisplayed = second.CFramesDisplayed >= first.CFramesDisplayed ? second.CFramesDisplayed - first.CFramesDisplayed : 0;
        var deltaDropped = second.CFramesDropped >= first.CFramesDropped ? second.CFramesDropped - first.CFramesDropped : 0;
        var deltaMissed = second.CFramesMissed >= first.CFramesMissed ? second.CFramesMissed - first.CFramesMissed : 0;
        var deltaLate = second.CFramesLate >= first.CFramesLate ? second.CFramesLate - first.CFramesLate : 0;

        facts.Add(new("Display refresh rate (DWM)", refreshHz > 0 ? string.Create(CultureInfo.InvariantCulture, $"{refreshHz:F2} Hz ({refreshPeriodMs:F3} ms/refresh)") : "Unavailable", "dwmapi.dll DwmGetCompositionTimingInfo", "Measured", refreshHz > 0 ? "Available" : "Unavailable"));
        facts.Add(new("Compositor frames displayed (500 ms)", $"{deltaDisplayed:N0} frames", "dwmapi.dll", "Measured", "Available"));
        facts.Add(new("Compositor dropped / missed / late (500 ms)", $"dropped {deltaDropped:N0} · missed {deltaMissed:N0} · late {deltaLate:N0}", "dwmapi.dll", "Measured", "Available"));
        facts.Add(new("Pending frames", second.CFramesPending.ToString("N0"), "dwmapi.dll", "Direct", "Available"));
        facts.Add(new("Scope boundary",
            "Native DWM compositor frame pacing runs without external apps or admin privileges. Per-game DXGI present FPS requires PresentMon/ETW capture or imported frametime CSV.",
            "NativeFrameTimingProvider", "Guidance", "Available"));

        return new DiagnosticReport("Native Frame Timing (DWM)", DateTimeOffset.UtcNow, facts, []);
    }, token);
}
