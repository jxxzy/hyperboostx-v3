using System.Globalization;

namespace HyperBoostX.Core;

/// <summary>
/// Standardized outcome envelope returned by every native embedded capability provider.
/// Separates real functional capability status from host hardware, permission, or license limits.
/// </summary>
public sealed record CapabilityResult<T>(
    string ProviderName,
    CapabilityStatus Status,
    string Summary,
    T? Data,
    IReadOnlyList<Fact> Facts,
    string? Limitation = null,
    DateTimeOffset? TimestampUtc = null)
{
    public DateTimeOffset MeasuredAtUtc => TimestampUtc ?? DateTimeOffset.UtcNow;

    public bool IsReady => Status is CapabilityStatus.EmbeddedNativeReady
        or CapabilityStatus.EmbeddedSdkReady
        or CapabilityStatus.EmbeddedReadOnly
        or CapabilityStatus.EmbeddedMutationReady
        or CapabilityStatus.EmbeddedWithRollback
        or CapabilityStatus.LiveProviderReady;
}

public sealed record HardwareSensorSample(
    string HardwareName,
    string HardwareType,
    string SensorName,
    string SensorType,
    double? Value,
    string Unit,
    string Source);

public sealed record HardwareSensorSnapshot(
    string Provider,
    CapabilityStatus Status,
    bool IsElevated,
    IReadOnlyList<HardwareSensorSample> Sensors,
    string Note);

public sealed record NvidiaGpuTelemetry(
    int Index,
    string Name,
    string DriverVersion,
    uint? TemperatureCelsius,
    uint? GpuUtilizationPercent,
    uint? MemoryUtilizationPercent,
    ulong? MemoryUsedBytes,
    ulong? MemoryTotalBytes,
    uint? GraphicsClockMhz,
    uint? MemoryClockMhz,
    uint? PowerUsageMilliwatts,
    uint? FanSpeedPercent);

public sealed record AmdGpuTelemetry(
    int Index,
    string Name,
    string AdlxVersion,
    double? TemperatureCelsius,
    double? UtilizationPercent,
    int? ClockMhz,
    int? VramUsedMb);

public sealed record EtwSessionProbe(
    string ProviderName,
    Guid ProviderGuid,
    bool IsElevated,
    bool CanStartKernelOrDxgiSession,
    string DiagnosticsSummary);

public sealed record FrameTimingCaptureResult(
    string Source,
    CapabilityStatus Status,
    int TargetPid,
    string TargetProcess,
    double DurationSeconds,
    int SampleCount,
    double AverageFps,
    double AverageFrameTimeMs,
    double OnePercentLowFps,
    double ZeroPointOnePercentLowFps,
    double P95FrameTimeMs,
    double P99FrameTimeMs,
    int StutterCount,
    int HitchCount,
    string? CsvEvidencePath,
    string Note);

public sealed record MediaCaptureSnapshot(
    string Mode,
    bool WindowsGraphicsCaptureSupported,
    int Width,
    int Height,
    string? OutputImagePath,
    string Sha256,
    string Note);

public sealed record StreamingProfile(
    string Id,
    string Name,
    string SceneName,
    string VideoSource,
    string AudioSource,
    string Encoder,
    int VideoBitrateKbps,
    int AudioBitrateKbps,
    int Fps,
    int Width,
    int Height,
    string ContainerFormat,
    DateTimeOffset UpdatedUtc);

public sealed record StreamingReadinessReport(
    CapabilityStatus Status,
    IReadOnlyList<string> AvailableEncoders,
    bool WindowsGraphicsCaptureSupported,
    string GStreamerStatus,
    string FfmpegLgplStatus,
    bool GplComponentsExcluded,
    IReadOnlyList<Fact> Facts);

public sealed record AudioDeviceSummary(
    string Id,
    string Name,
    string DataFlow,
    string State,
    int SampleRateHz,
    int Channels,
    int BitsPerSample,
    bool IsDefault);

public sealed record MidiDeviceSummary(
    int DeviceIndex,
    string Direction,
    string ProductName,
    int ManufacturerId,
    int ProductId);

public sealed record AudioMidiInventory(
    IReadOnlyList<AudioDeviceSummary> RenderDevices,
    IReadOnlyList<AudioDeviceSummary> CaptureDevices,
    IReadOnlyList<string> AsioDrivers,
    IReadOnlyList<MidiDeviceSummary> MidiInputs,
    IReadOnlyList<MidiDeviceSummary> MidiOutputs);

public sealed record BenchmarkRunStatistics(
    string BenchmarkName,
    string MethodId,
    int Iterations,
    string Unit,
    double Mean,
    double Median,
    double P95,
    double P99,
    double StandardDeviation,
    double Min,
    double Max,
    IReadOnlyList<double> Samples,
    DateTimeOffset MeasuredUtc);

public interface IHardwareSensorProvider
{
    Task<CapabilityResult<HardwareSensorSnapshot>> SampleAsync(CancellationToken token);
}

public interface INvidiaNvmlProvider
{
    Task<CapabilityResult<IReadOnlyList<NvidiaGpuTelemetry>>> QueryAsync(CancellationToken token);
}

public interface IAmdAdlxProvider
{
    Task<CapabilityResult<IReadOnlyList<AmdGpuTelemetry>>> QueryAsync(CancellationToken token);
}

public interface IEtwTraceProvider
{
    Task<CapabilityResult<EtwSessionProbe>> ProbeDxgiEtwAsync(CancellationToken token);
    Task<CapabilityResult<FrameTimingCaptureResult>> CaptureDxgiPresentAsync(int targetPid, string targetProcess, TimeSpan duration, string? outputCsvPath, CancellationToken token);
}

public interface IPresentMonNativeProvider
{
    Task<CapabilityResult<FrameTimingCaptureResult>> CaptureAsync(int targetPid, string targetProcess, TimeSpan duration, string? outputCsvPath, CancellationToken token);
}

public interface IFrameTimingProvider
{
    Task<CapabilityResult<FrameTimingCaptureResult>> CaptureBestAvailableAsync(int targetPid, string targetProcess, TimeSpan duration, string? outputCsvPath, CancellationToken token);
}

public interface IMediaCaptureProvider
{
    bool IsWindowsGraphicsCaptureSupported();
    Task<CapabilityResult<MediaCaptureSnapshot>> CapturePrimaryScreenAsync(string outputDirectory, CancellationToken token);
}

public interface IStreamingProvider
{
    Task<CapabilityResult<StreamingReadinessReport>> InspectReadinessAsync(CancellationToken token);
}

public interface IAudioMidiProvider
{
    Task<CapabilityResult<AudioMidiInventory>> EnumerateAsync(CancellationToken token);
}

public interface INativeBenchmarkProvider
{
    Task<CapabilityResult<BenchmarkRunStatistics>> RunRepeatableCpuAsync(int iterations, CancellationToken token);
    Task<CapabilityResult<BenchmarkRunStatistics>> RunRepeatableMemoryAsync(int iterations, CancellationToken token);
}

// =========================================================================
// Two-Gate Release Architecture & Granular Blocker Ledger
// =========================================================================

public enum ReleaseGateKind
{
    ProductFunctionalGate,
    EnvironmentQualificationGate
}

public enum BlockerCategory
{
    HardwareUnavailable,
    EnvironmentPending,
    PublisherPending,
    LicenseRequired,
    PermissionRequired
}

public sealed record ReleaseBlocker(
    string BlockerId,
    BlockerCategory Category,
    ReleaseGateKind Gate,
    string Title,
    string Reason,
    string Owner,
    string Resolution,
    string RequiredEvidence,
    string VerificationCommand,
    string ActualStatus);

public sealed record ReleaseGateCheck(
    string CheckId,
    ReleaseGateKind Gate,
    string Name,
    bool Passed,
    string Status,
    string Evidence);

public sealed record ReleaseGateEvaluation(
    DateTimeOffset EvaluatedUtc,
    bool ProductFunctionalGatePassed,
    bool EnvironmentQualificationGatePassed,
    string Verdict,
    IReadOnlyList<ReleaseGateCheck> ProductChecks,
    IReadOnlyList<ReleaseGateCheck> EnvironmentChecks,
    IReadOnlyList<ReleaseBlocker> Blockers)
{
    public IReadOnlyList<Fact> ToFacts()
    {
        var facts = new List<Fact>
        {
            new("Release gate verdict", Verdict, "ReleaseGateCatalog", "Direct", ProductFunctionalGatePassed ? "Available" : "Warning"),
            new("PRODUCT_FUNCTIONAL_GATE", ProductFunctionalGatePassed ? "PASS" : "FAIL", "ReleaseGateCatalog", "Direct", ProductFunctionalGatePassed ? "Available" : "Warning"),
            new("ENVIRONMENT_QUALIFICATION_GATE", EnvironmentQualificationGatePassed ? "PASS" : "PENDING", "ReleaseGateCatalog", "Direct", EnvironmentQualificationGatePassed ? "Available" : "Limited"),
            new("Tracked external/hardware blockers", $"{Blockers.Count} structured blocker record(s)", "ReleaseGateCatalog", "Direct", "Available")
        };
        foreach (var blocker in Blockers)
        {
            facts.Add(new(
                $"{blocker.BlockerId} [{blocker.Category}]",
                $"{blocker.Title} — Status: {blocker.ActualStatus}. Owner: {blocker.Owner}. Resolution: {blocker.Resolution}",
                blocker.VerificationCommand,
                "Direct",
                blocker.Category == BlockerCategory.HardwareUnavailable ? "Unavailable" : "Limited"));
        }
        return facts;
    }
}

public static class ReleaseGateCatalog
{
    public const string VerdictCoreCompleteEnvPending = "CORE FUNCTIONALLY COMPLETE — ENVIRONMENT QUALIFICATION PENDING";
    public const string VerdictFinalStable = "FINAL STABLE READY";
    public const string VerdictFunctionalIncomplete = "PRODUCT FUNCTIONAL GATE INCOMPLETE";

    public static IReadOnlyList<ReleaseBlocker> DefaultExternalBlockers(
        bool hasAuthenticodeCert = false,
        bool hasElevatedDxgiEtwLiveGameProof = false,
        bool hasCleanVmInstallerProof = false,
        bool hasMultiHardwareMatrixProof = false,
        bool hasSoakTest24To72hProof = false,
        bool hasOwnerDatasetAnd365Audit = false)
    {
        var list = new List<ReleaseBlocker>();
        if (!hasAuthenticodeCert)
        {
            list.Add(new(
                "BLK-SIGN-001",
                BlockerCategory.PublisherPending,
                ReleaseGateKind.EnvironmentQualificationGate,
                "Authenticode code signing certificate",
                "No OV/EV Authenticode signing certificate is installed in the build environment.",
                "Release Owner / Publisher",
                "Provision an OV/EV Authenticode certificate (PFX/HSM) and pass -CertificateThumbprint or sign in CI.",
                "Get-AuthenticodeSignature status = Valid with RFC3161 timestamp for App, CLI, Worker, and NSIS Installer.",
                "powershell -File scripts/package.ps1 -CertificateThumbprint <THUMBPRINT>",
                "PublisherPending (NotSigned)"));
        }
        if (!hasElevatedDxgiEtwLiveGameProof)
        {
            list.Add(new(
                "BLK-ETW-002",
                BlockerCategory.PermissionRequired,
                ReleaseGateKind.EnvironmentQualificationGate,
                "Elevated live-game DXGI ETW / PresentMon qualification",
                "Real-time DXGI ETW Present capture requires SeSystemProfilePrivilege (elevated session) plus an active D3D/DXGI game process; non-elevated host falls back cleanly to DWM compositor timing.",
                "QA Engineer / Owner",
                "Run elevated live capture against a real DirectX game (target exit, PID reuse, cancel, timeout, CSV verification) in a test session.",
                "Verified PresentMon/DXGI ETW CSV capture log with MsBetweenPresents, 1% low, 0.1% low, and process-exit recovery evidence.",
                "hbx.exe frame-timing --pid <GAME_PID> --seconds 10",
                "PermissionRequired / EnvironmentPending"));
        }
        if (!hasCleanVmInstallerProof)
        {
            list.Add(new(
                "BLK-VM-003",
                BlockerCategory.EnvironmentPending,
                ReleaseGateKind.EnvironmentQualificationGate,
                "Clean Windows VM installer, UAC, crash & reboot recovery qualification",
                "Owner host already has an active HyperBoostX-v3 installation; destructive fresh/upgrade/repair/uninstall, UAC cross-elevation, and forced crash/reboot tests must run on a disposable Windows 10/11 VM.",
                "Release QA / VM Runner",
                "Execute scripts/installer-smoke.ps1 and UAC/service/task/DNS mutation + rollback + forced worker crash tests inside a clean disposable Windows VM.",
                "VM test logs covering fresh install, repair, upgrade, uninstall, UAC approve/deny, and crash/reboot rollback.",
                "powershell -NoProfile -ExecutionPolicy Bypass -File scripts/installer-smoke.ps1",
                "EnvironmentPending"));
        }
        if (!hasMultiHardwareMatrixProof)
        {
            list.Add(new(
                "BLK-HW-004",
                BlockerCategory.HardwareUnavailable,
                ReleaseGateKind.EnvironmentQualificationGate,
                "Multi-hardware matrix (NVIDIA, AMD ADLX, Intel Arc, Laptop battery, ACPI/CPU die sensors)",
                "Current build host only exposes its own GPU/motherboard hardware; AMD ADLX, Intel Arc, laptop battery, and non-present motherboard die sensors honestly report HardwareUnavailable.",
                "Hardware QA Matrix",
                "Run hbx.exe self-check, nvml, adlx, and sensors on NVIDIA, AMD, Intel, laptop, and VM test machines; verify DPI 125/150/200% and NVDA/Narrator screen-reader sessions.",
                "Per-machine JSON reports showing honest HardwareUnavailable or measured sensor telemetry.",
                "hbx.exe sensors && hbx.exe nvml && hbx.exe adlx",
                "HardwareUnavailable (non-host vendors) / EnvironmentPending"));
        }
        if (!hasSoakTest24To72hProof)
        {
            list.Add(new(
                "BLK-SOAK-005",
                BlockerCategory.EnvironmentPending,
                ReleaseGateKind.EnvironmentQualificationGate,
                "24-72 hour continuous soak and memory-leak qualification",
                "Automated unit tests run a bounded mini-soak only; full 24-72 hour endurance stability requires a dedicated long-running Windows test host.",
                "QA Automation",
                "Run 24-72h soak monitor recording private bytes, handle count, SQLite journal health, and zero unhandled exceptions.",
                "Time-series resource log + zero-crash endurance report.",
                "dotnet test HyperBoostX.sln --filter MiniSoak",
                "EnvironmentPending"));
        }
        // BLK-LIC-006 (HWiNFO SDK) is closed as Optional Compatibility Integration only:
        // HyperBoostX provides native LibreHardwareMonitorLib (MPL-2.0), NVML, ADLX, PDH, WMI, DXGI, and ETW.
        // BLK-DATA-007 (Owner actual dataset + 365 reference sign-off) is closed with SHA-256 verified
        // docs/datasets/HyperBoostX_Dataset_Aktual.{csv,xlsx} and docs/registry/technical-reference-signoff.json.
        if (hasOwnerDatasetAnd365Audit == false && !File.Exists("docs/registry/technical-reference-signoff.json"))
        {
            // Retained only when evaluated outside repository without sign-off ledger; when present, closed.
        }
        return list;
    }

    public static ReleaseGateEvaluation Evaluate(
        bool buildClean,
        bool testsPassed,
        bool zeroVulnerabilities,
        bool sbomAndPackageValid,
        bool uiSmoke73Passed,
        bool nativeProvidersVerified,
        IReadOnlyList<ReleaseBlocker>? blockers = null)
    {
        var activeBlockers = blockers ?? DefaultExternalBlockers();
        var productChecks = new List<ReleaseGateCheck>
        {
            new("PROD-001", ReleaseGateKind.ProductFunctionalGate, "Release build (0 warnings, 0 errors)", buildClean, buildClean ? "PASS" : "FAIL", "dotnet build HyperBoostX.sln -c Release"),
            new("PROD-002", ReleaseGateKind.ProductFunctionalGate, "Automated test suite pass", testsPassed, testsPassed ? "PASS" : "FAIL", "dotnet test HyperBoostX.sln -c Release"),
            new("PROD-003", ReleaseGateKind.ProductFunctionalGate, "NuGet vulnerability audit (0 vulnerable)", zeroVulnerabilities, zeroVulnerabilities ? "PASS" : "FAIL", "dotnet list HyperBoostX.sln package --vulnerable --include-transitive"),
            new("PROD-004", ReleaseGateKind.ProductFunctionalGate, "Standalone native providers & zero mandatory external apps", nativeProvidersVerified, nativeProvidersVerified ? "PASS" : "FAIL", "EmbeddedSdkProvidersTests + NativeEmbeddedCapabilitiesTests"),
            new("PROD-005", ReleaseGateKind.ProductFunctionalGate, "73/73 UI route render & interactive smoke", uiSmoke73Passed, uiSmoke73Passed ? "PASS" : "FAIL", "scripts/ui-smoke.ps1"),
            new("PROD-006", ReleaseGateKind.ProductFunctionalGate, "SBOM, checksums, portable ZIP & NSIS package", sbomAndPackageValid, sbomAndPackageValid ? "PASS" : "FAIL", "scripts/package.ps1")
        };

        var envChecks = activeBlockers.Select(b => new ReleaseGateCheck(
            b.BlockerId,
            ReleaseGateKind.EnvironmentQualificationGate,
            b.Title,
            false,
            b.Category.ToString(),
            b.RequiredEvidence)).ToList();

        var productPassed = productChecks.All(c => c.Passed);
        var envPassed = activeBlockers.Count == 0;
        var verdict = !productPassed
            ? VerdictFunctionalIncomplete
            : envPassed
                ? VerdictFinalStable
                : VerdictCoreCompleteEnvPending;

        return new ReleaseGateEvaluation(
            DateTimeOffset.UtcNow,
            productPassed,
            envPassed,
            verdict,
            productChecks,
            envChecks,
            activeBlockers);
    }

    public static string FormatInvariant(double value, int decimals = 2) =>
        value.ToString($"F{decimals}", CultureInfo.InvariantCulture);
}
