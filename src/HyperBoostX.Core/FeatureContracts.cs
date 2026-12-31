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

public enum HonestFeatureStatus
{
    NOT_IMPLEMENTED,
    ROUTE_SHELL_ONLY,
    REAL_READ_ONLY,
    REAL_ANALYSIS,
    REAL_ACTION,
    REVERSIBLE_WORKFLOW,
    IMPORTED_EVIDENCE_ONLY,
    OFFICIAL_HANDOFF_ONLY,
    LICENSE_REQUIRED,
    CONFIGURATION_REQUIRED,
    HARDWARE_UNAVAILABLE,
    EXTERNAL_QUALIFICATION_REQUIRED,
    COMPLETE_WORKFLOW
}

public enum ActiveWorkflowClass
{
    ACTIVE_MUTATION_WORKFLOW,
    ACTIVE_DIAGNOSTIC_WORKFLOW,
    ACTIVE_HANDOFF_WORKFLOW
}

public enum ToolIntegrationTier
{
    EMBEDDED_NATIVE,
    CONTROLLED_LOCAL_EXECUTION,
    VERIFIED_IMPORTER,
    OFFICIAL_HANDOFF,
    LICENSE_REQUIRED,
    MISSING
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
    FeatureMaturityLevel Maturity = FeatureMaturityLevel.M2_RealAnalysis,
    HonestFeatureStatus HonestStatus = HonestFeatureStatus.REAL_ANALYSIS);

public sealed record FeatureContract(
    string FeatureId,
    string RouteName,
    string WorkspaceType,
    FeatureSupport Support,
    IReadOnlyList<SubfeatureContract> Subfeatures,
    string Limitation,
    FeatureEvidence Evidence,
    FeatureMaturityLevel Maturity = FeatureMaturityLevel.M2_RealAnalysis,
    HonestFeatureStatus HonestStatus = HonestFeatureStatus.REAL_ANALYSIS,
    bool HasLimitedSubfeatures = false,
    ActiveWorkflowClass ActiveWorkflowClass = ActiveWorkflowClass.ACTIVE_DIAGNOSTIC_WORKFLOW);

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
    string PrivacyBoundary,
    ToolIntegrationTier IntegrationTier = ToolIntegrationTier.VERIFIED_IMPORTER,
    string DisplayRoleLabel = "External evidence importer");

public enum HostCapabilityStatus
{
    Ready,
    RequiresElevation,
    RequiresReboot,
    RequiresHardware,
    MissingOptionalProvider,
    UnsupportedByWindowsVersion,
    FailedWithRecovery
}

public enum RouteWorkflowState
{
    Ready,
    Preview,
    Apply,
    Verifying,
    Applied,
    Rollback,
    RequiresElevation,
    RequiresReboot,
    HardwareUnavailable,
    Failed
}

public enum ProviderKind
{
    NativeApi,
    ComApi,
    ElevatedWorker,
    AllowlistedPowerShell,
    AllowlistedCmd,
    ExternalToolAdapter
}

public sealed record CapabilityRouteDecision(
    string RouteId,
    string RouteName,
    string ProviderId,
    ProviderKind ProviderKind,
    HostCapabilityStatus Status,
    string PrerequisiteSummary,
    string PrerequisiteResolution,
    string? ResolutionCommandName,
    bool RequiresElevation,
    bool RequiresHardware,
    bool RequiresReboot);

public sealed record RouteActionMetadata(
    string Route,
    string RouteName,
    string Workspace,
    string PrimaryAction,
    string PrimaryCommand,
    int ActionCount,
    string Provider,
    bool SupportsPreview,
    bool SupportsVerification,
    bool SupportsRollback,
    string UiTest,
    HonestFeatureStatus HonestStatus,
    string? PrimaryActionId = null,
    string RollbackClassification = "None",
    string RemediationCategory = "DIAGNOSTIC_SUBMODULE",
    bool IsPrimaryNavigation = false,
    string RouteId = "",
    string DisplayName = "",
    string Description = "",
    string ProviderId = "",
    string CapabilityRequirements = "",
    bool RequiresElevation = false,
    bool RequiresHardware = false,
    bool RequiresReboot = false,
    bool SupportsApply = true,
    string EvidenceType = "JSON",
    string UiPanel = "",
    string IntegrationTest = "",
    string SecurityPolicy = "SafetyGuard + DPAPI",
    string WorkflowKind = "ActiveDiagnosticWorkflow",
    ActiveWorkflowClass ActiveWorkflowClass = ActiveWorkflowClass.ACTIVE_DIAGNOSTIC_WORKFLOW,
    string ActionDomain = "");

public sealed record ReadOnlyRouteRemediationEntry(
    string Route,
    string RouteName,
    string Workspace,
    string RemediationCategory,
    string TargetSubmodule,
    string PrimaryCommand,
    string? ActionId,
    string Provider,
    string Justification);

public sealed record ActionRollbackCoverageEntry(
    string Route,
    string RouteName,
    int ActionCount,
    string PrimaryCommand,
    string? PrimaryActionId,
    bool SupportsRollback,
    string RollbackClassification,
    string RollbackMechanism);

public sealed record LimitedSubfeatureClosureEntry(
    string Id,
    string RouteName,
    string SubfeatureName,
    string ClosureCategory,
    string? ActionId,
    string Command,
    string Provider,
    string? BlockerId,
    string Limitation,
    string Recovery);
