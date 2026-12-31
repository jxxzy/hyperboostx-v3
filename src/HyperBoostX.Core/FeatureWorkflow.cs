namespace HyperBoostX.Core;

public sealed record FeatureRequest(
    string ActionId,
    string Target,
    bool UserConsented = false,
    string? SessionId = null);

public sealed record FeaturePreview(
    string ActionId,
    string Target,
    string PreviewToken,
    State Before,
    State Desired,
    bool RequiresElevation,
    bool Reversible,
    string Risk,
    string Explanation);

public sealed record FeatureApplyResult(
    string TransactionId,
    string ActionId,
    string Target,
    string Status,
    State Before,
    State Observed,
    string Message,
    DateTimeOffset CompletedAt);

public sealed record FeatureVerificationResult(
    string TransactionId,
    string ActionId,
    bool Verified,
    State Expected,
    State Observed,
    string Detail,
    DateTimeOffset VerifiedAt);

public sealed record RollbackResult(
    string TransactionId,
    string ActionId,
    bool RolledBack,
    string Status,
    State RestoredState,
    string Message,
    DateTimeOffset CompletedAt);

public sealed record FeatureEvidenceExport(
    string TransactionId,
    string ActionId,
    string FilePath,
    string Sha256,
    DateTimeOffset ExportedAtUtc,
    string Summary);

public interface IFeatureWorkflow
{
    Task<FeaturePreview> PreviewAsync(FeatureRequest request, CancellationToken cancellationToken);
    Task<FeatureApplyResult> ApplyAsync(FeatureRequest request, CancellationToken cancellationToken);
    Task<FeatureVerificationResult> VerifyAsync(string transactionId, CancellationToken cancellationToken);
    Task<RollbackResult> RollbackAsync(string transactionId, CancellationToken cancellationToken);
    Task<FeatureEvidenceExport> ExportEvidenceAsync(string transactionId, string? outputPath, CancellationToken cancellationToken);
}

/// <summary>
/// Canonical IFeatureWorkflow implementation backed by the audited, DPAPI-protected ActionEngine and Journal.
/// Every mutation receives a durable transactionId, read-back verification, redacted evidence export, and conflict-aware rollback.
/// </summary>
public sealed class ActionEngineFeatureWorkflow(ActionEngine engine, Journal journal) : IFeatureWorkflow
{
    public async Task<FeaturePreview> PreviewAsync(FeatureRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var info = engine.Actions.FirstOrDefault(a => string.Equals(a.Id, request.ActionId, StringComparison.Ordinal))
            ?? throw new HbxException($"HBX-WF-0001: ActionId '{request.ActionId}' is not registered.");
        var preview = await engine.PreviewAsync(request.ActionId, request.Target ?? "", cancellationToken).ConfigureAwait(false);
        return new FeaturePreview(
            info.Id,
            request.Target ?? "",
            preview.Token,
            preview.Before,
            preview.Desired,
            info.RequiresElevation,
            info.Reversible,
            info.Risk,
            info.Description);
    }

    public async Task<FeatureApplyResult> ApplyAsync(FeatureRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (!request.UserConsented)
            throw new HbxException("HBX-WF-0002: Explicit user consent is required before applying a feature workflow.");
        var preview = await engine.PreviewAsync(request.ActionId, request.Target ?? "", cancellationToken).ConfigureAwait(false);
        var change = await engine.ApplyAsync(preview.Token, true, request.SessionId, cancellationToken).ConfigureAwait(false);
        return new FeatureApplyResult(
            change.Id,
            change.ActionId,
            change.Target,
            change.Status,
            change.Before,
            change.Observed ?? change.Before,
            change.Message,
            DateTimeOffset.UtcNow);
    }

    public async Task<FeatureVerificationResult> VerifyAsync(string transactionId, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(transactionId))
            throw new HbxException("HBX-WF-0003: TransactionId is required for verification.");
        var record = journal.History().FirstOrDefault(c => string.Equals(c.Id, transactionId, StringComparison.Ordinal))
            ?? throw new HbxException($"HBX-WF-0004: Transaction '{transactionId}' was not found in the journal.");
        var observed = await engine.VerifyAsync(transactionId, cancellationToken).ConfigureAwait(false);
        var verified = Equals(observed, record.Desired);
        return new FeatureVerificationResult(
            record.Id,
            record.ActionId,
            verified,
            record.Desired,
            observed,
            verified ? "Observed Windows state matches expected transaction state." : $"State drift detected (expected {record.Desired}, observed {observed}).",
            DateTimeOffset.UtcNow);
    }

    public async Task<RollbackResult> RollbackAsync(string transactionId, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(transactionId))
            throw new HbxException("HBX-WF-0005: TransactionId is required for rollback.");
        var change = await engine.RollbackAsync(transactionId, true, cancellationToken).ConfigureAwait(false);
        return new RollbackResult(
            change.Id,
            change.ActionId,
            string.Equals(change.Status, "RolledBack", StringComparison.Ordinal),
            change.Status,
            change.Observed ?? change.Before,
            change.Message,
            DateTimeOffset.UtcNow);
    }

    public async Task<FeatureEvidenceExport> ExportEvidenceAsync(string transactionId, string? outputPath, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (string.IsNullOrWhiteSpace(transactionId))
            throw new HbxException("HBX-WF-0006: TransactionId is required for evidence export.");
        var record = journal.History(500).FirstOrDefault(c => string.Equals(c.Id, transactionId, StringComparison.Ordinal))
            ?? throw new HbxException($"HBX-WF-0004: Transaction '{transactionId}' was not found in the journal.");

        var filePath = string.IsNullOrWhiteSpace(outputPath)
            ? SafePaths.Under(SafePaths.Under(journal.Root, "WorkflowEvidence"), $"{transactionId}.json")
            : SafePaths.Local(outputPath);
        var dir = Path.GetDirectoryName(filePath);
        if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);

        var exportedAt = DateTimeOffset.UtcNow;
        var machineHash = Json.Hash($"{Environment.MachineName}|{Environment.OSVersion.VersionString}")[..16];
        var doc = new
        {
            schemaVersion = 1,
            transactionId = record.Id,
            actionId = record.ActionId,
            actionLog = ReportExport.Redact(record.Message),
            target = ReportExport.Redact(record.Target),
            beforeState = record.Before,
            desiredState = record.Desired,
            afterState = record.Observed ?? record.Before,
            verificationResult = record.Status is "Verified" or "AlreadyDesiredState" or "RolledBack" ? "PASS" : record.Status,
            rollbackResult = string.Equals(record.Status, "RolledBack", StringComparison.Ordinal) ? "Restored" : "NotExecuted",
            exitCode = record.Status is "Verified" or "AlreadyDesiredState" or "RolledBack" ? 0 : 1,
            timestamp = exportedAt,
            startedAt = record.StartedAt,
            machineInformation = new
            {
                osVersion = Environment.OSVersion.VersionString,
                is64BitOs = Environment.Is64BitOperatingSystem,
                processorCount = Environment.ProcessorCount,
                machineHash
            }
        };
        var json = Json.Write(doc);
        await File.WriteAllTextAsync(filePath, json, new System.Text.UTF8Encoding(false), cancellationToken).ConfigureAwait(false);
        var sha = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(json)));
        return new FeatureEvidenceExport(
            record.Id,
            record.ActionId,
            filePath,
            sha,
            exportedAt,
            $"Exported workflow evidence for {record.ActionId} (tx {record.Id[..Math.Min(8, record.Id.Length)]}, SHA-256 {sha[..12]}…).");
    }
}
