using System.Management;
using HyperBoostX.Core;

namespace HyperBoostX.Windows;

/// <summary>
/// Safe reversible elevated Windows Optional Feature action backed by AllowlistedCommandBroker (DISM ArgumentList).
/// Strictly limited to non-critical optional features (TelnetClient, TFTP, WorkFolders-Client, Printing-PrintToPDFServices-Features).
/// Never touches Defender, Hyper-V, BitLocker, or boot features.
/// </summary>
public sealed class OptionalFeatureAction : ISystemAction
{
    private readonly bool _enable;
    private readonly string _evidenceRoot;

    public ActionInfo Info { get; }

    public OptionalFeatureAction(bool enable, string evidenceRoot)
    {
        _enable = enable;
        _evidenceRoot = evidenceRoot;
        Info = enable
            ? new("windows.optional_feature.enable", "Enable allowlisted Windows optional feature", "Windows",
                "Enable a strictly allowlisted non-critical Windows optional feature via AllowlistedCommandBroker (DISM /NoRestart) after Administrator approval. Reversible via disable/rollback.",
                "Administrator · allowlisted feature", "Medium · reversible", "May require restart (exit 3010)", "AllowlistedCommandBroker (DISM)", true, true)
            : new("windows.optional_feature.disable", "Disable allowlisted Windows optional feature", "Windows",
                "Disable a strictly allowlisted non-critical Windows optional feature via AllowlistedCommandBroker (DISM /NoRestart) after Administrator approval. Reversible via enable/rollback.",
                "Administrator · allowlisted feature", "Medium · reversible", "May require restart (exit 3010)", "AllowlistedCommandBroker (DISM)", true, true);
    }

    public static IReadOnlyList<string> SafeFeatures => AllowlistedCommandBroker.AllowedOptionalFeatures.OrderBy(x => x, StringComparer.OrdinalIgnoreCase).ToArray();

    public void Validate(string target)
    {
        var name = (target ?? "").Trim();
        if (!AllowlistedCommandBroker.AllowedOptionalFeatures.Contains(name))
            throw new HbxException($"HBX-OPTFEAT-0001: Feature '{name}' is not in the safe optional feature allowlist ({string.Join(", ", SafeFeatures)}).");
    }

    public Task<State> ReadAsync(string target, CancellationToken token)
    {
        Validate(target);
        token.ThrowIfCancellationRequested();
        var name = target.Trim();
        try
        {
            using var searcher = new ManagementObjectSearcher(@"root\cimv2", $"SELECT InstallState FROM Win32_OptionalFeature WHERE Name='{name.Replace("'", "''")}'");
            using var rows = searcher.Get();
            foreach (ManagementObject row in rows)
                using (row)
                {
                    var code = Convert.ToInt32(row["InstallState"] ?? 0);
                    return Task.FromResult(new State(true, "OptionalFeatureState", code == 1 ? "Enabled" : "Disabled"));
                }
        }
        catch (Exception ex) when (ex is ManagementException or UnauthorizedAccessException or System.Runtime.InteropServices.COMException)
        {
            throw new HbxException($"HBX-OPTFEAT-0002: Could not query feature '{name}': {ex.GetType().Name}");
        }
        return Task.FromResult(new State(false, "OptionalFeatureState", "Absent"));
    }

    public State Desired(string target, State before) =>
        new(true, "OptionalFeatureState", _enable ? "Enabled" : "Disabled");

    public async Task WriteAsync(string target, State state, CancellationToken token)
    {
        Validate(target);
        token.ThrowIfCancellationRequested();
        var wantEnable = string.Equals(state.Value, "Enabled", StringComparison.OrdinalIgnoreCase);
        var opId = wantEnable ? "script.optional_feature.enable" : "script.optional_feature.disable";
        var res = await AllowlistedCommandBroker.ExecuteAsync(opId, _evidenceRoot, token, validatedParameter: target.Trim(), userConsented: true).ConfigureAwait(false);
        if (res.PermissionDenied)
            throw new HbxException("HBX-OPTFEAT-0003: Administrator elevation required to change Windows Optional Features.");
        if (!res.Success)
            throw new HbxException($"HBX-OPTFEAT-0004: DISM failed ({res.ExitCode}): {res.ParsedSummary}");
    }
}
