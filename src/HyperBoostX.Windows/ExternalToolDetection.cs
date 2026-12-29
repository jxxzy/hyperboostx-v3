using System.Diagnostics;
using System.Security;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using Microsoft.Win32;
using HyperBoostX.Core;

namespace HyperBoostX.Windows;

public static class ExternalToolDetection
{
    public static Task<IReadOnlyList<ExternalToolObservation>> DetectAsync(CancellationToken token) =>
        DetectAsync(null, token);

    public static Task<IReadOnlyList<ExternalToolObservation>> DetectAsync(
        IReadOnlySet<string>? removedToolIds,
        CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        return Task.Run(() =>
        {
            using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(token);
            timeoutCts.CancelAfter(ExternalToolPolicy.DefaultDetectionTimeout);
            var ct = timeoutCts.Token;

            var roots = BuildAllowlistedSearchRoots();
            var observations = new List<ExternalToolObservation>();
            foreach (var definition in ExternalToolRegistry.Definitions)
            {
                token.ThrowIfCancellationRequested();
                var removed = removedToolIds is not null && removedToolIds.Contains(definition.ToolId);
                if (!OperatingSystem.IsWindows())
                {
                    observations.Add(new(definition.ToolId, definition.Name, definition.Publisher, "Unsupported",
                        "", "", "", definition.LicenseStatus, definition.Capabilities, definition.SupportedFormats,
                        definition.OfficialUrl, DateTimeOffset.UtcNow, "Platform check", "Unavailable",
                        definition.PrivacyNotice, definition.FallbackNativeFeature, definition.MenuGroups, removed));
                    continue;
                }

                string? path = null;
                if (!ct.IsCancellationRequested)
                {
                    try { path = FindAppPath(definition.ExecutableNames) ?? Find(roots, definition.ExecutableNames, ct); }
                    catch (OperationCanceledException) when (!token.IsCancellationRequested) { path = null; }
                }

                if (path is null)
                {
                    var missingStatus = string.Equals(definition.LicenseStatus, "License Required", StringComparison.OrdinalIgnoreCase)
                        ? "License Required"
                        : "Missing";
                    var integrationStatus = string.Equals(definition.LicenseStatus, "License Required", StringComparison.OrdinalIgnoreCase)
                        ? "DetectedButLicenseRequired"
                        : "ImportedEvidenceOnly";
                    observations.Add(new(definition.ToolId, definition.Name, definition.Publisher, missingStatus,
                        "", "", "", definition.LicenseStatus, definition.Capabilities, definition.SupportedFormats,
                        definition.OfficialUrl, DateTimeOffset.UtcNow, "Allowlisted local executable detection", "Not applicable",
                        definition.PrivacyNotice, definition.FallbackNativeFeature, definition.MenuGroups, removed, integrationStatus));
                    continue;
                }

                string version = "Unknown";
                string hash = "";
                string sigStatus = "Not checked";
                try
                {
                    var info = FileVersionInfo.GetVersionInfo(path);
                    version = string.IsNullOrWhiteSpace(info.FileVersion) ? "Unknown" : info.FileVersion;
                    hash = ComputeSha256Bounded(path);
                    sigStatus = CheckSignatureAndPublisher(path, definition, info.CompanyName);
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or SecurityException or HbxException)
                {
                    sigStatus = $"Unavailable ({ex.GetType().Name})";
                }

                var status = string.Equals(definition.LicenseStatus, "License Required", StringComparison.OrdinalIgnoreCase)
                    ? "License Required"
                    : "Detected";
                var detailedIntegration = string.Equals(definition.LicenseStatus, "License Required", StringComparison.OrdinalIgnoreCase)
                    ? "DetectedButLicenseRequired"
                    : sigStatus.Contains("publisher mismatch", StringComparison.OrdinalIgnoreCase)
                        ? "PublisherMismatch"
                        : sigStatus.StartsWith("NotSigned", StringComparison.OrdinalIgnoreCase)
                            ? "Unsigned"
                            : definition.ToolId == "presentmon"
                                ? "LiveProviderReady"
                                : "Detected";
                observations.Add(new(definition.ToolId, definition.Name, definition.Publisher, status,
                    path, version, hash, definition.LicenseStatus, definition.Capabilities, definition.SupportedFormats,
                    definition.OfficialUrl, DateTimeOffset.UtcNow, "Allowlisted local executable detection", sigStatus,
                    definition.PrivacyNotice, definition.FallbackNativeFeature, definition.MenuGroups, removed, detailedIntegration));
            }
            return (IReadOnlyList<ExternalToolObservation>)observations;
        }, token);
    }

    private static string ComputeSha256Bounded(string path)
    {
        var fi = new FileInfo(path);
        if (fi.Length > 256L * 1024 * 1024) return "Skipped (>256 MiB)";
        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
        return Convert.ToHexString(SHA256.HashData(stream));
    }

    private static string CheckSignatureAndPublisher(string path, ExternalToolDefinition definition, string? companyName)
    {
        var (trusted, detail) = ReleasePackageInspection.VerifyAuthenticode(path);
        string signer = "";
        try
        {
            using var cert = X509CertificateLoader.LoadCertificateFromFile(path);
            signer = cert.Subject ?? "";
        }
        catch (CryptographicException) { }

        if (trusted)
        {
            var publisherMatch = definition.ExpectedPublishers.Count == 0 ||
                definition.ExpectedPublishers.Any(p =>
                    signer.Contains(p, StringComparison.OrdinalIgnoreCase) ||
                    (companyName?.Contains(p, StringComparison.OrdinalIgnoreCase) ?? false));
            return publisherMatch
                ? $"Trusted · {Truncate(signer, 80)}"
                : $"Trusted (publisher mismatch) · {Truncate(signer, 60)}";
        }
        return string.IsNullOrWhiteSpace(signer) ? $"NotSigned ({detail})" : $"Untrusted ({detail}) · {Truncate(signer, 50)}";
    }

    private static string Truncate(string text, int max) => text.Length <= max ? text : text[..max] + "…";

    private static IReadOnlyList<string> BuildAllowlistedSearchRoots()
    {
        var roots = new List<string> { AppContext.BaseDirectory };
        if (OperatingSystem.IsWindows())
        {
            roots.Add(Environment.SystemDirectory);
            var localPrograms = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs");
            if (Directory.Exists(localPrograms)) roots.Add(localPrograms);
        }
        foreach (var variable in new[] { "ProgramFiles", "ProgramFiles(x86)", "ProgramW6432" })
        {
            var value = Environment.GetEnvironmentVariable(variable);
            if (!string.IsNullOrWhiteSpace(value) && Directory.Exists(value)) roots.Add(value);
        }
        var pathEnv = Environment.GetEnvironmentVariable("PATH") ?? "";
        roots.AddRange(pathEnv.Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries));

        // Add top-level Uninstall InstallLocation and DisplayIcon directories (read-only, bounded)
        if (OperatingSystem.IsWindows())
        {
            foreach (var hive in new[] { RegistryHive.LocalMachine, RegistryHive.CurrentUser })
            foreach (var view in new[] { RegistryView.Registry64, RegistryView.Registry32 })
            {
                try
                {
                    using var baseKey = RegistryKey.OpenBaseKey(hive, view);
                    using var key = baseKey.OpenSubKey(@"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall");
                    if (key is null) continue;
                    foreach (var subName in key.GetSubKeyNames().Take(400))
                    {
                        using var sub = key.OpenSubKey(subName);
                        if (sub?.GetValue("InstallLocation") is string loc && !string.IsNullOrWhiteSpace(loc) && Directory.Exists(loc))
                            roots.Add(loc);
                        if (sub?.GetValue("DisplayIcon") is string icon && ExtractDirectoryFromDisplayIcon(icon) is {} iconDir)
                            roots.Add(iconDir);
                    }
                }
                catch (Exception ex) when (ex is SecurityException or UnauthorizedAccessException or IOException) { }
            }
        }

        return roots.Select(r => { try { return Path.GetFullPath(r); } catch { return ""; } })
            .Where(r => r.Length > 0 && !r.StartsWith(@"\\", StringComparison.Ordinal))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToArray();
    }

    public static string? ExtractDirectoryFromDisplayIcon(string? displayIcon)
    {
        if (string.IsNullOrWhiteSpace(displayIcon)) return null;
        var cleaned = displayIcon.Trim();
        var comma = cleaned.IndexOf(',');
        if (comma > 0) cleaned = cleaned[..comma];
        cleaned = cleaned.Trim().Trim('"');
        if (string.IsNullOrWhiteSpace(cleaned) || cleaned.StartsWith(@"\\", StringComparison.Ordinal)) return null;
        try
        {
            var dir = Path.GetDirectoryName(cleaned);
            return !string.IsNullOrWhiteSpace(dir) && Directory.Exists(dir) ? dir : null;
        }
        catch { return null; }
    }

    private static string? FindAppPath(IReadOnlyList<string> names)
    {
        if (!OperatingSystem.IsWindows()) return null;
        foreach (var hive in new[] { RegistryHive.LocalMachine, RegistryHive.CurrentUser })
        foreach (var view in new[] { RegistryView.Registry64, RegistryView.Registry32 })
        {
            try
            {
                using var baseKey = RegistryKey.OpenBaseKey(hive, view);
                foreach (var name in names)
                {
                    using var sub = baseKey.OpenSubKey($@"SOFTWARE\Microsoft\Windows\CurrentVersion\App Paths\{name}");
                    var raw = sub?.GetValue("")?.ToString()?.Trim().Trim('"');
                    if (string.IsNullOrWhiteSpace(raw) || !File.Exists(raw)) continue;
                    try { return SafePaths.Local(raw); } catch (HbxException) { }
                }
            }
            catch (Exception ex) when (ex is SecurityException or UnauthorizedAccessException or IOException) { }
        }
        return null;
    }

    public static string? Find(IReadOnlyList<string> roots, IReadOnlyList<string> names, CancellationToken token)
    {
        foreach (var root in roots)
        {
            token.ThrowIfCancellationRequested();
            if (!Directory.Exists(root)) continue;
            var hit = SearchBounded(root, names, maxDepth: IsBroadRoot(root) ? 1 : 2, token);
            if (hit is not null) return hit;
        }
        return null;
    }

    private static bool IsBroadRoot(string root)
    {
        var trimmed = root.TrimEnd('\\');
        if (trimmed.Length <= 2) return true; // drive root like C:
        var sys = Environment.SystemDirectory.TrimEnd('\\');
        return string.Equals(trimmed, sys, StringComparison.OrdinalIgnoreCase);
    }

    private static string? SearchBounded(string root, IReadOnlyList<string> names, int maxDepth, CancellationToken token)
    {
        var queue = new Queue<(string Dir, int Depth)>();
        queue.Enqueue((root, 0));
        var visitedDirs = 0;
        const int maxDirsPerRoot = 64;

        while (queue.Count > 0 && visitedDirs < maxDirsPerRoot)
        {
            token.ThrowIfCancellationRequested();
            var (dir, depth) = queue.Dequeue();
            visitedDirs++;

            foreach (var name in names)
            {
                var candidate = Path.Combine(dir, name);
                if (!File.Exists(candidate)) continue;
                try { return SafePaths.Local(candidate); }
                catch (HbxException) { }
            }

            if (depth >= maxDepth) continue;
            try
            {
                foreach (var sub in Directory.EnumerateDirectories(dir).Take(32))
                {
                    if (visitedDirs + queue.Count >= maxDirsPerRoot) break;
                    try
                    {
                        var attrs = File.GetAttributes(sub);
                        if ((attrs & FileAttributes.ReparsePoint) != 0) continue;
                        queue.Enqueue((sub, depth + 1));
                    }
                    catch { }
                }
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or SecurityException) { }
        }
        return null;
    }
}

public static class ExternalToolLauncher
{
    public static void OpenOfficialWebsite(string toolId)
    {
        var definition = ExternalToolRegistry.For(toolId);
        var url = ExternalToolPolicy.ValidateOfficialWebsite(definition.ToolId, definition.OfficialUrl);
        Process.Start(new ProcessStartInfo(url) { UseShellExecute = true });
    }

    public static void OpenApplication(ExternalToolObservation observation, bool userConsented)
    {
        ArgumentNullException.ThrowIfNull(observation);
        var validPath = ExternalToolPolicy.ValidateExecutableLaunch(observation.ToolId, observation.DetectedPath, userConsented);
        Process.Start(new ProcessStartInfo(validPath) { UseShellExecute = true });
    }
}
