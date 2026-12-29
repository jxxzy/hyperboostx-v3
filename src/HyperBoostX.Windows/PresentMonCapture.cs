using System.Diagnostics;
using HyperBoostX.Core;

namespace HyperBoostX.Windows;

public static class PresentMonCapture
{
    public static string? LocateExecutable()
    {
        var candidates = new List<string>();
        var appCandidate = Path.Combine(AppContext.BaseDirectory, "presentmon.exe");
        candidates.Add(appCandidate);
        var path = Environment.GetEnvironmentVariable("PATH") ?? string.Empty;
        candidates.AddRange(path.Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries)
            .Select(directory => Path.Combine(directory, "presentmon.exe")));
        return candidates.Select(Path.GetFullPath).Distinct(StringComparer.OrdinalIgnoreCase)
            .FirstOrDefault(File.Exists);
    }

    public static DiagnosticReport Inspect()
    {
        var executable = LocateExecutable();
        if (executable is null)
        {
            return new DiagnosticReport("FPS & Frame Time", DateTimeOffset.UtcNow,
            [
                new("Live capture provider", "Unavailable: PresentMon executable was not found in the packaged directory or PATH.", "PresentMon detection", "Unavailable", "Unavailable"),
                new("Fallback", "Import a validated frametime CSV. Imported capture is never labeled as live capture.", "FrameTimeAnalysis", "Guidance", "Available")
            ], []);
        }

        var version = FileVersionInfo.GetVersionInfo(executable).FileVersion ?? "Unknown";
        return new DiagnosticReport("FPS & Frame Time", DateTimeOffset.UtcNow,
        [
            new("Live capture provider", "PresentMon executable detected; process selection and capture session validation are still required before capture.", executable, "Direct", "Available"),
            new("PresentMon version", version, executable, "Direct", "Available"),
            new("Capture provenance", "A future capture session must preserve executable identity, timestamps, frame-time units, and session ID.", "HyperBoostX capture contract", "Guidance", "Available")
        ], []);
    }
}
