using System.Diagnostics;
using System.Security.Cryptography;
using HyperBoostX.Core;

namespace HyperBoostX.Windows;

public static class ExternalToolDetection
{
    public static Task<IReadOnlyList<ExternalToolObservation>> DetectAsync(CancellationToken token) => Task.Run(() =>
    {
        var observations = new List<ExternalToolObservation>();
        foreach (var definition in ExternalToolRegistry.Definitions)
        {
            token.ThrowIfCancellationRequested();
            var path = Find(definition.ExecutableNames);
            if (path is null)
            {
                observations.Add(new(definition.ToolId, definition.Name, definition.Publisher, definition.LicenseStatus == "License Required" ? "License Required" : "Missing", "", "", "", definition.LicenseStatus, definition.Capabilities, definition.SupportedFormats, definition.OfficialUrl, DateTimeOffset.UtcNow, "Allowlisted local executable detection"));
                continue;
            }
            var info = FileVersionInfo.GetVersionInfo(path);
            var hash = Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(path)));
            observations.Add(new(definition.ToolId, definition.Name, definition.Publisher, definition.LicenseStatus == "License Required" ? "License Required" : "Detected", path, info.FileVersion ?? "Unknown", hash, definition.LicenseStatus, definition.Capabilities, definition.SupportedFormats, definition.OfficialUrl, DateTimeOffset.UtcNow, "Allowlisted local executable detection"));
        }
        return (IReadOnlyList<ExternalToolObservation>)observations;
    }, token);

    private static string? Find(IReadOnlyList<string> names)
    {
        var roots = new List<string> { AppContext.BaseDirectory };
        foreach (var variable in new[] { "ProgramFiles", "ProgramFiles(x86)", "ProgramW6432" })
        {
            var value = Environment.GetEnvironmentVariable(variable);
            if (!string.IsNullOrWhiteSpace(value)) roots.Add(value);
        }
        var path = Environment.GetEnvironmentVariable("PATH") ?? "";
        roots.AddRange(path.Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries));
        foreach (var root in roots.Distinct(StringComparer.OrdinalIgnoreCase))
            foreach (var name in names)
            {
                var candidate = Path.Combine(root, name);
                if (File.Exists(candidate)) return Path.GetFullPath(candidate);
            }
        return null;
    }
}
