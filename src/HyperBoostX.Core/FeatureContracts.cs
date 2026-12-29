namespace HyperBoostX.Core;

public enum FeatureSupport
{
    Implemented,
    Limited,
    Unsupported
}

public sealed record FeatureEvidence(
    string VerificationMethod,
    IReadOnlyList<string> TestIds,
    string EvidencePath,
    DateTimeOffset? VerifiedAt = null);

public sealed record SubfeatureContract(
    string Id,
    string Name,
    string Provider,
    string Command,
    bool ReadOnly,
    string? ActionId,
    string RequiredPermission,
    string SupportedWindows,
    string Verification,
    string Recovery,
    FeatureEvidence Evidence,
    FeatureSupport Status);

public sealed record FeatureContract(
    string FeatureId,
    string RouteName,
    string WorkspaceType,
    FeatureSupport Support,
    IReadOnlyList<SubfeatureContract> Subfeatures,
    string Limitation,
    FeatureEvidence Evidence);
