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

public interface IFeatureWorkflow
{
    Task<FeaturePreview> PreviewAsync(FeatureRequest request, CancellationToken cancellationToken);
    Task<FeatureApplyResult> ApplyAsync(FeatureRequest request, CancellationToken cancellationToken);
    Task<FeatureVerificationResult> VerifyAsync(string transactionId, CancellationToken cancellationToken);
    Task<RollbackResult> RollbackAsync(string transactionId, CancellationToken cancellationToken);
}

/// <summary>
/// Canonical IFeatureWorkflow implementation backed by the audited, DPAPI-protected ActionEngine and Journal.
/// Every mutation receives a durable transactionId, read-back verification, and conflict-aware rollback.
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
}
