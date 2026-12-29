namespace HyperBoostX.Core;

public enum FeatureSupport
{
    Implemented,
    Limited,
    Unsupported
}

public enum FeatureMaturityLevel
{
    M0_RouteShell = 0,
    M1_RealRead = 1,
    M2_RealAnalysis = 2,
    M3_RealAction = 3,
    M4_VerifiedAction = 4,
    M5_ReversibleAction = 5,
    M6_CompleteWorkflow = 6
}

public enum CapabilityStatus
{
    EmbeddedNativeReady,
    EmbeddedSdkReady,
    EmbeddedReadOnly,
    EmbeddedMutationReady,
    EmbeddedWithRollback,
    LiveProviderReady,
    EvidenceImporterReady,
    ImportedEvidenceOnly,
    HandoffOnly,
    PermissionRequired,
    HardwareUnavailable,
    WindowsUnsupported,
    LicenseRequired,
    PublisherMismatch,
    Unsigned,
    InvalidEvidence,
    Failed,
    NotImplemented
}

public enum AdapterCoverageStatus
{
    AdapterAvailable,
    DetectionOnly,
    HandoffOnly,
    LicenseBlocked,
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
    FeatureSupport Status,
    string Handler = "",
    string? Limitation = null,
    CapabilityStatus Capability = CapabilityStatus.EmbeddedReadOnly,
    FeatureMaturityLevel Maturity = FeatureMaturityLevel.M2_RealAnalysis);

public sealed record FeatureContract(
    string FeatureId,
    string RouteName,
    string WorkspaceType,
    FeatureSupport Support,
    IReadOnlyList<SubfeatureContract> Subfeatures,
    string Limitation,
    FeatureEvidence Evidence,
    FeatureMaturityLevel Maturity = FeatureMaturityLevel.M2_RealAnalysis);

public sealed record IntegrationContract(
    string ToolId,
    string Name,
    string Publisher,
    string LicenseStatus,
    AdapterCoverageStatus AdapterCoverage,
    string AdapterType,
    string NativeEmbeddedEquivalent,
    IReadOnlyList<string> SupportedFormats,
    IReadOnlyList<string> MenuGroups,
    string OfficialUrl,
    bool MayBundle,
    string PrivacyBoundary);
