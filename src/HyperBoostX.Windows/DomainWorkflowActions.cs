using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using HyperBoostX.Core;

namespace HyperBoostX.Windows;

/// <summary>
/// Reuses an already verified typed action under a domain-specific ActionId.
/// The wrapper does not widen the target grammar or bypass the inner validator.
/// </summary>
public sealed class AliasedSystemAction : ISystemAction
{
    private readonly ISystemAction _inner;

    public AliasedSystemAction(ISystemAction inner, ActionInfo info)
    {
        _inner = inner ?? throw new ArgumentNullException(nameof(inner));
        Info = info ?? throw new ArgumentNullException(nameof(info));
        if (!info.Reversible || !inner.Info.Reversible)
            throw new ArgumentException("Domain aliases must preserve a reversible action.", nameof(info));
    }

    public ActionInfo Info { get; }
    public void Validate(string target) => _inner.Validate(target);
    public void ValidateRestore(string target, State before) => _inner.ValidateRestore(target, before);
    public Task<State> ReadAsync(string target, CancellationToken token) => _inner.ReadAsync(target, token);
    public State Desired(string target, State before) => _inner.Desired(target, before);
    public Task WriteAsync(string target, State state, CancellationToken token) => _inner.WriteAsync(target, state, token);
}

/// <summary>
/// Applies only the action selected in the already generated AI recommendation.
/// AI never supplies a command, path, script, or arbitrary registry operation.
/// Target format: &lt;registered-action-id&gt;::&lt;typed-action-target&gt;.
/// </summary>
public sealed class AiRecommendationApplySelectedAction(Func<string, ISystemAction?> resolveAction) : ISystemAction
{
    private const string Separator = "::";
    private readonly Func<string, ISystemAction?> _resolveAction = resolveAction ?? throw new ArgumentNullException(nameof(resolveAction));

    public ActionInfo Info { get; } = new(
        "ai.recommendation.apply_selected",
        "Apply the user-selected AI recommendation",
        "AI Center",
        "Delegates only to the explicitly selected, registered, non-elevated reversible ActionId after the normal preview and consent flow. AI cannot execute commands or choose an unregistered target.",
        "Current user · selected registered ActionId",
        "Low · delegated reversible action",
        "Inherited from selected action",
        "ActionEngine allowlist + selected typed action",
        Reversible: true,
        RequiresElevation: false);

    private (ISystemAction Action, string InnerTarget) Parse(string target)
    {
        if (string.IsNullOrWhiteSpace(target))
            throw new HbxException("HBX-AI-ACTION-0001: Select a registered recommendation before applying it.");
        var separator = target.IndexOf(Separator, StringComparison.Ordinal);
        if (separator <= 0)
            throw new HbxException("HBX-AI-ACTION-0002: Target must be '<registered-action-id>::<typed-target>'.");

        var actionId = target[..separator];
        var innerTarget = target[(separator + Separator.Length)..];
        if (actionId.StartsWith("ai.", StringComparison.OrdinalIgnoreCase))
            throw new HbxException("HBX-AI-ACTION-0003: AI orchestration actions cannot be recursively delegated.");

        var action = _resolveAction(actionId)
            ?? throw new HbxException($"HBX-AI-ACTION-0004: Action '{actionId}' is not registered.");
        if (action.Info.RequiresElevation)
            throw new HbxException("HBX-AI-ACTION-0005: AI cannot delegate elevated actions. Review the action in its own protected workflow.");
        if (!action.Info.Reversible)
            throw new HbxException("HBX-AI-ACTION-0006: Selected action has no verified rollback strategy.");
        action.Validate(innerTarget);
        return (action, innerTarget);
    }

    public void Validate(string target) => _ = Parse(target);

    public void ValidateRestore(string target, State before)
    {
        var parsed = Parse(target);
        parsed.Action.ValidateRestore(parsed.InnerTarget, before);
    }

    public async Task<State> ReadAsync(string target, CancellationToken token)
    {
        var parsed = Parse(target);
        return await parsed.Action.ReadAsync(parsed.InnerTarget, token).ConfigureAwait(false);
    }

    public State Desired(string target, State before)
    {
        var parsed = Parse(target);
        return parsed.Action.Desired(parsed.InnerTarget, before);
    }

    public async Task WriteAsync(string target, State state, CancellationToken token)
    {
        var parsed = Parse(target);
        await parsed.Action.WriteAsync(parsed.InnerTarget, state, token).ConfigureAwait(false);
    }
}

/// <summary>
/// Stores a vendor profile selection locally. It is intentionally not a claim of
/// proprietary fan, voltage, firmware, or vendor-driver control.
/// </summary>
public sealed class VendorProfileAction(Journal journal) : ISystemAction
{
    private static readonly string[] Vendors =
        ["NVIDIA", "AMD", "Intel", "MSI", "ASUS", "Corsair", "NZXT", "Lian Li", "Logitech", "Razer", "Gigabyte"];
    private static readonly string[] Profiles = ["Balanced", "Performance", "Silent", "VendorDefault"];

    public ActionInfo Info { get; } = new(
        "gpu.vendor.profile.apply",
        "Apply local GPU vendor profile intent",
        "GPU",
        "Persists a reversible vendor/profile selection for provider-aware workflows. It does not change proprietary fan, voltage, firmware, or driver controls when no official provider is available.",
        "Current user · protected local configuration",
        "Low · reversible local state",
        "Immediate",
        "HyperBoostX Journal settings + VendorSoftwareDetection",
        Reversible: true,
        RequiresElevation: false);

    private static (string Vendor, string Profile) Parse(string target)
    {
        var parts = (target ?? string.Empty).Split('|', StringSplitOptions.TrimEntries);
        if (parts.Length != 2 || !Vendors.Contains(parts[0], StringComparer.Ordinal) || !Profiles.Contains(parts[1], StringComparer.Ordinal))
            throw new HbxException("HBX-GPU-VENDOR-0001: Target must be '<known-vendor>|<Balanced|Performance|Silent|VendorDefault>'.");
        return (parts[0], parts[1]);
    }

    private static string Key(string vendor) => "gpu-vendor-profile-" + vendor.ToLowerInvariant().Replace(' ', '-');

    public void Validate(string target) => _ = Parse(target);

    public Task<State> ReadAsync(string target, CancellationToken token)
    {
        var (vendor, _) = Parse(target);
        token.ThrowIfCancellationRequested();
        return Task.FromResult(new State(true, "VendorProfile", journal.GetSetting(Key(vendor), "VendorDefault")));
    }

    public State Desired(string target, State before)
    {
        var (_, profile) = Parse(target);
        return new State(true, "VendorProfile", profile);
    }

    public Task WriteAsync(string target, State state, CancellationToken token)
    {
        var (vendor, _) = Parse(target);
        token.ThrowIfCancellationRequested();
        if (!state.Exists || state.Kind != "VendorProfile" || !Profiles.Contains(state.Value, StringComparer.Ordinal))
            throw new HbxException("HBX-GPU-VENDOR-0002: Invalid vendor profile state.");
        journal.SetSetting(Key(vendor), state.Value);
        return Task.CompletedTask;
    }
}

/// <summary>
/// Turns a real provider scan into a journaled, hash-addressed evidence action.
/// The action changes only local evidence/report state and removes that evidence
/// on rollback; it never presents a diagnostic scan as a Windows mutation.
/// </summary>
public sealed class DiagnosticEvidenceAction : ISystemAction
{
    private readonly Journal _journal;
    private readonly Func<CancellationToken, Task<DiagnosticReport>> _scan;
    private readonly string _evidenceDirectory;

    public DiagnosticEvidenceAction(Journal journal, ActionInfo info, Func<CancellationToken, Task<DiagnosticReport>> scan)
    {
        _journal = journal ?? throw new ArgumentNullException(nameof(journal));
        Info = info ?? throw new ArgumentNullException(nameof(info));
        _scan = scan ?? throw new ArgumentNullException(nameof(scan));
        if (!info.Reversible)
            throw new ArgumentException("Diagnostic evidence must be removable for rollback.", nameof(info));
        var slug = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(info.Id)))[..16].ToLowerInvariant();
        _evidenceDirectory = SafePaths.Under(journal.Root, Path.Combine("RouteActionEvidence", slug));
    }

    public ActionInfo Info { get; }

    public void Validate(string target)
    {
        if (!string.IsNullOrEmpty(target))
            throw new HbxException($"HBX-EVIDENCE-0001: {Info.Id} does not accept a custom mutation target.");
    }

    public Task<State> ReadAsync(string target, CancellationToken token)
    {
        Validate(target);
        token.ThrowIfCancellationRequested();
        var files = Files();
        foreach (var file in files)
        {
            token.ThrowIfCancellationRequested();
            _ = ReadVerifiedEvidence(file);
        }
        return Task.FromResult(new State(true, "EvidenceCount", files.Count.ToString(CultureInfo.InvariantCulture)));
    }

    public State Desired(string target, State before)
    {
        Validate(target);
        var current = int.TryParse(before.Value, NumberStyles.Integer, CultureInfo.InvariantCulture, out var count) ? count : 0;
        return new State(true, "EvidenceCount", (current + 1).ToString(CultureInfo.InvariantCulture));
    }

    public async Task WriteAsync(string target, State state, CancellationToken token)
    {
        Validate(target);
        if (!int.TryParse(state.Value, NumberStyles.Integer, CultureInfo.InvariantCulture, out var desiredCount) || desiredCount < 0)
            throw new HbxException("HBX-EVIDENCE-0002: Invalid evidence count state.");

        var files = Files();
        if (desiredCount < files.Count)
        {
            foreach (var file in files.OrderByDescending(File.GetCreationTimeUtc).Take(files.Count - desiredCount))
            {
                DeleteEvidence(file);
            }
            return;
        }

        while (files.Count < desiredCount)
        {
            token.ThrowIfCancellationRequested();
            var report = await _scan(token).ConfigureAwait(false);
            if (report is null)
                throw new HbxException($"HBX-EVIDENCE-0003: Provider for {Info.Id} returned no report.");
            Directory.CreateDirectory(_evidenceDirectory);
            var payload = Json.Write(report);
            var hash = Json.Hash(payload);
            var path = SafePaths.Under(_evidenceDirectory, $"{DateTimeOffset.UtcNow:yyyyMMddHHmmssfff}-{hash[..16]}.json");
            var temporary = SafePaths.Under(_evidenceDirectory, $"{Guid.NewGuid():N}.writing");
            try
            {
                await File.WriteAllTextAsync(temporary, payload, new UTF8Encoding(false), token).ConfigureAwait(false);
                File.Move(temporary, path);
                try { _journal.SaveReport(report); }
                catch { File.Delete(path); throw; }
            }
            finally
            {
                if (File.Exists(temporary)) File.Delete(temporary);
            }
            files.Add(path);
        }
    }

    private List<string> Files()
    {
        if (!Directory.Exists(_evidenceDirectory)) return [];
        return Directory.EnumerateFiles(_evidenceDirectory, "*.json", SearchOption.TopDirectoryOnly)
            .OrderBy(File.GetCreationTimeUtc)
            .ToList();
    }

    private void DeleteEvidence(string path)
    {
        var report = ReadVerifiedEvidence(path);
        _journal.DeleteReportByObservedAt(report.ObservedAt);
        File.Delete(path);
    }

    private static DiagnosticReport ReadVerifiedEvidence(string path)
    {
        try
        {
            if ((File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0)
                throw new HbxException("HBX-EVIDENCE-0005: Reparse-point evidence is not trusted.");
            var payload = File.ReadAllText(path);
            var expectedHash = Path.GetFileNameWithoutExtension(path).Split('-').LastOrDefault();
            if (expectedHash is null || expectedHash.Length != 16 ||
                !string.Equals(expectedHash, Json.Hash(payload)[..16], StringComparison.OrdinalIgnoreCase))
                throw new HbxException("HBX-EVIDENCE-0005: Evidence SHA-256 does not match the saved filename.");
            var report = Json.Read<DiagnosticReport>(payload);
            if (string.IsNullOrWhiteSpace(report.Center) || report.Facts is null || report.Findings is null)
                throw new HbxException("HBX-EVIDENCE-0005: Evidence report is incomplete.");
            return report;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or InvalidDataException or System.Text.Json.JsonException)
        {
            throw new HbxException($"HBX-EVIDENCE-0005: Evidence integrity check failed ({error.GetType().Name}).");
        }
    }
}
