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
                    try { path = Find(roots, definition.ExecutableNames, ct); }
                    catch (OperationCanceledException) when (!token.IsCancellationRequested) { path = null; }
                }

                if (path is null)
                {
                    var missingStatus = string.Equals(definition.LicenseStatus, "License Required", StringComparison.OrdinalIgnoreCase)
                        ? "License Required"
                        : "Missing";
                    observations.Add(new(definition.ToolId, definition.Name, definition.Publisher, missingStatus,
                        "", "", "", definition.LicenseStatus, definition.Capabilities, definition.SupportedFormats,
                        definition.OfficialUrl, DateTimeOffset.UtcNow, "Allowlisted local executable detection", "Not applicable",
                        definition.PrivacyNotice, definition.FallbackNativeFeature, definition.MenuGroups, removed));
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
                observations.Add(new(definition.ToolId, definition.Name, definition.Publisher, status,
                    path, version, hash, definition.LicenseStatus, definition.Capabilities, definition.SupportedFormats,
                    definition.OfficialUrl, DateTimeOffset.UtcNow, "Allowlisted local executable detection", sigStatus,
                    definition.PrivacyNotice, definition.FallbackNativeFeature, definition.MenuGroups, removed));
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

        // Add top-level Uninstall InstallLocation entries (read-only, bounded)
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

    private static string? Find(IReadOnlyList<string> roots, IReadOnlyList<string> names, CancellationToken token)
    {
        foreach (var root in roots)
        {
            token.ThrowIfCancellationRequested();
            if (!Directory.Exists(root)) continue;
            foreach (var name in names)
            {
                var candidate = Path.Combine(root, name);
                if (!File.Exists(candidate)) continue;
                try
                {
                    return SafePaths.Local(candidate);
                }
                catch (HbxException) { }
            }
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
