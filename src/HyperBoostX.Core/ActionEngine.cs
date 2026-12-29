using System.Collections.Concurrent;
using System.Diagnostics;

namespace HyperBoostX.Core;

public sealed class SafetyGuard(Func<string?> environmentBlock)
{
    private static readonly string[] Protected = ["defender","security","antivirus","firewall","vanguard","vgc","vgtray","battleye","easyanticheat","faceit","gameguard","nvidia","radeon","realtek","intel","audio","driver","armoury","msi","corsair","icue","tryx","kanali","trcc","him os","usb_lcd","usblcd","synaptics","touchpad","nzxt","cam","l-connect","thermaltake","aida64","hwinfo"];
    private static readonly string[] ProtectedSystemProcesses = ["system","idle","registry","smss","csrss","wininit","services","lsass","lsaiso","winlogon","dwm","svchost","fontdrvhost","memory compression","msmpeng","nissrv","securityhealthservice","securityhealthsystray","audiodg","explorer","sihost","taskhostw","ctfmon","conhost","spoolsv","searchindexer","hyperboostx","hyperboostx.worker"];
    public static bool ProtectedStartup(string name, string command) => Protected.Any(x => (name + " " + command).Contains(x,StringComparison.OrdinalIgnoreCase));
    public static bool ProtectedProcess(string processName, string? executablePath = null)
    {
        if (string.IsNullOrWhiteSpace(processName)) return true;
        var clean = Path.GetFileNameWithoutExtension(processName).Trim();
        if (ProtectedSystemProcesses.Any(x => string.Equals(clean, x, StringComparison.OrdinalIgnoreCase))) return true;
        var combined = clean + " " + (executablePath ?? "");
        if (Protected.Any(x => combined.Contains(x, StringComparison.OrdinalIgnoreCase))) return true;
        if (!string.IsNullOrWhiteSpace(executablePath))
        {
            var winDir = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
            if (!string.IsNullOrWhiteSpace(winDir) && executablePath.StartsWith(winDir, StringComparison.OrdinalIgnoreCase))
                return true;
        }
        return false;
    }
    public void Check(ISystemAction action, string target, bool rollback = false)
    {
        action.Validate(target);
        if (!rollback && environmentBlock() is { } reason) throw new HbxException(reason);
        if (!action.Info.Reversible) throw new HbxException("HBX-SAFE-0001: This engine requires a verified recovery strategy.");
    }
}

public sealed record BatchApplyResult(string SessionId, bool AllVerified, bool Compensated, IReadOnlyList<Change> Changes, string Summary);
public sealed record BatchRollbackResult(string SessionId, int RolledBack, int Conflicts, int Failed, IReadOnlyList<Change> Changes, string Summary);

public sealed class ActionEngine
{
    private readonly Dictionary<string,ISystemAction> _actions;
    private readonly ConcurrentDictionary<string,(Preview Preview,long Tick)> _previews = new();
    private readonly Journal _journal;
    private readonly SafetyGuard _safety;
    private readonly string _owner;
    public IReadOnlyList<ActionInfo> Actions => _actions.Values.Select(a=>a.Info).ToArray();
    public ActionEngine(IEnumerable<ISystemAction> actions, Journal journal, SafetyGuard safety, string owner)
    { _actions = actions.ToDictionary(a=>a.Info.Id,StringComparer.Ordinal); _journal=journal; _safety=safety; _owner=owner; }
    private ISystemAction Get(string id) => _actions.TryGetValue(id,out var a) ? a : throw new HbxException("HBX-SAFE-0002: Action is not registered.");
    public async Task<Preview> PreviewAsync(string id,string target,CancellationToken token)
    {
        var action=Get(id); _safety.Check(action,target);
        var before=await action.ReadAsync(target,token); var desired=action.Desired(target,before);
        var preview=new Preview(id,target,before,desired,Guid.NewGuid().ToString("N"),DateTimeOffset.UtcNow,action.Info.Description);
        foreach(var pair in _previews.Where(p=>Stopwatch.GetElapsedTime(p.Value.Tick)>TimeSpan.FromMinutes(10)).ToArray()) _previews.TryRemove(pair.Key,out _);
        if (_previews.Count>200) throw new HbxException("HBX-ACTION-0001: Too many outstanding previews.");
        _previews[preview.Token]=(preview,Stopwatch.GetTimestamp());return preview;
    }
    public async Task<Change> ApplyAsync(string previewToken,bool consent,string? session,CancellationToken token)
    {
        if (!consent) throw new HbxException("HBX-ACTION-0002: Explicit approval is required.");
        if (!_previews.TryRemove(previewToken,out var pending) || Stopwatch.GetElapsedTime(pending.Tick)>TimeSpan.FromMinutes(10))
            throw new HbxException("HBX-ACTION-0003: Preview expired. Scan and review again.");
        var p=pending.Preview; var action=Get(p.ActionId); _safety.Check(action,p.Target);
        using var gate=_journal.Acquire(); // Cross-process, covers preview recheck, backup, mutation and verification.
        using var docScope=_journal.BeginActionLockScope();
        var current=await action.ReadAsync(p.Target,token);
        if(current!=p.Before) throw new HbxException("HBX-ACTION-0004: State changed after preview. Nothing was applied.");
        var c=new Change { ActionId=p.ActionId,Target=p.Target,Before=current,Desired=p.Desired,Owner=_owner,Session=session??Guid.NewGuid().ToString("N") };
        if(current==p.Desired)
        { c=c with{Status="AlreadyDesiredState",Observed=current,CompletedAt=DateTimeOffset.UtcNow,Message="No write was needed."};_journal.Save(c);return c; }
        token.ThrowIfCancellationRequested();
        _journal.Save(c); // No OS mutation unless durable backup succeeds.
        c=c with{Status="Applying"};_journal.Save(c);
        try
        {
            await action.WriteAsync(c.Target,c.Desired,token);
            var after=await action.ReadAsync(c.Target,CancellationToken.None);
            if(after!=c.Desired) throw new HbxException("HBX-VERIFY-0001: Read-back did not match the requested state.");
            c=c with{Status="Verified",Observed=after,CompletedAt=DateTimeOffset.UtcNow,Message="Requested configuration was read back and verified. Performance improvement has not been measured."};
            _journal.Save(c);return c;
        }
        catch(Exception e)
        {
            try
            {
                var actual=await action.ReadAsync(c.Target,CancellationToken.None);
                if(actual==c.Desired)
                {
                    await action.WriteAsync(c.Target,c.Before,CancellationToken.None);
                    actual=await action.ReadAsync(c.Target,CancellationToken.None);
                }
                var cancelled=e is OperationCanceledException;
                c=c with
                {
                    Status=actual==c.Before?(cancelled?"CancelledRestored":"FailedRestored"):"RecoveryRequired",
                    Observed=actual,
                    CompletedAt=DateTimeOffset.UtcNow,
                    Message=cancelled
                        ?actual==c.Before?"Operation cancelled; the original state was restored and verified.":"Operation cancelled; recovery is required because the original state could not be verified."
                        :e.Message
                };
            }
            catch(Exception restoreError) { c=c with{Status="RecoveryRequired",Message=$"{e.Message} Recovery: {restoreError.Message}"}; }
            _journal.Save(c);
            if(e is OperationCanceledException)throw;
            return c;
        }
    }
    public async Task<Change> RollbackAsync(string id,bool consent,CancellationToken token)
    {
        if(!consent) throw new HbxException("HBX-RESTORE-0003: Restore requires explicit approval.");
        using var gate=_journal.Acquire();using var docScope=_journal.BeginActionLockScope();var c=_journal.Find(id);
        if(c.Owner!=_owner) throw new HbxException("HBX-RESTORE-0004: This record belongs to a different machine or Windows user.");
        if(!c.Recoverable) throw new HbxException("HBX-RESTORE-0005: This record does not require rollback.");
        var action=Get(c.ActionId);action.ValidateRestore(c.Target,c.Before);
        if(!action.Info.Reversible)throw new HbxException("HBX-SAFE-0001: This engine requires a verified recovery strategy.");
        var current=await action.ReadAsync(c.Target,token);
        if(current!=c.Before && current!=c.Desired)
        {
            c=c with{Status="ConflictDetected",Observed=current,Message="External change detected. Current state was preserved; automatic restore is blocked."};
            _journal.Save(c);return c;
        }
        c=c with{Status="RollingBack"};_journal.Save(c);
        try
        {
            if(current!=c.Before) await action.WriteAsync(c.Target,c.Before,token);
            var actual=await action.ReadAsync(c.Target,CancellationToken.None);
            c=c with{Status=actual==c.Before?"RolledBack":"RollbackFailed",Observed=actual,CompletedAt=DateTimeOffset.UtcNow,Message=actual==c.Before?"Original state read back and verified.":"Original state could not be verified."};
        }
        catch(OperationCanceledException e)
        {
            State? actual=null;Exception? readError=null;
            try{actual=await action.ReadAsync(c.Target,CancellationToken.None);}
            catch(Exception exception){readError=exception;}
            if(readError is not null)
                c=c with{Status="RecoveryRequired",Message=$"Rollback was cancelled and the resulting state could not be read: {readError.Message}"};
            else if(actual==c.Before)
                c=c with{Status="RolledBack",Observed=actual,CompletedAt=DateTimeOffset.UtcNow,Message="Rollback completed and verified as cancellation was requested."};
            else if(actual==c.Desired)
                c=c with{Status="RollbackCancelled",Observed=actual,Message=$"Rollback cancelled before the original state was restored. Retry recovery. {e.Message}"};
            else
                c=c with{Status="ConflictDetected",Observed=actual,Message="The state changed during rollback. Current state was preserved; inspect before retrying."};
            _journal.Save(c);return c;
        }
        catch(Exception e){c=c with{Status="RollbackFailed",Message=e.Message};}
        _journal.Save(c);return c;
    }
    public async Task<State> VerifyAsync(string id,CancellationToken token)
    {
        var c=_journal.Find(id);if(c.Owner!=_owner)throw new HbxException("HBX-RESTORE-0004: Owner mismatch.");
        var action=Get(c.ActionId);return await action.ReadAsync(c.Target,token);
    }
    public async Task<BatchApplyResult> ApplyBatchAsync(IReadOnlyList<Preview> previews,bool consent,string? session,CancellationToken token)
    {
        if(!consent)throw new HbxException("HBX-ACTION-0002: Explicit approval is required.");
        if(previews is null||previews.Count==0)throw new HbxException("HBX-ACTION-0005: At least one previewed action is required.");
        if(previews.Count>32)throw new HbxException("HBX-ACTION-0006: Batch size exceeds the 32-action limit.");
        var sessionId=string.IsNullOrWhiteSpace(session)?Guid.NewGuid().ToString("N"):session;
        var applied=new List<Change>();var failed=false;var compensated=false;string? failureReason=null;
        foreach(var preview in previews)
        {
            try
            {
                var change=await ApplyAsync(preview.Token,true,sessionId,token);
                applied.Add(change);
                if(change.Status is not ("Verified" or "AlreadyDesiredState"))
                {failed=true;failureReason=change.Message;break;}
            }
            catch(Exception exception)
            {
                failed=true;failureReason=exception.Message;break;
            }
        }
        if(failed)
        {
            var rollback=await RollbackSessionAsync(sessionId,true,CancellationToken.None);
            compensated=rollback.Failed==0&&rollback.Conflicts==0;
            return new(sessionId,false,compensated,applied,$"Batch failed ({failureReason}); {(compensated?$"rolled back {rollback.RolledBack} applied change(s).":$"compensation incomplete: {rollback.Summary}")}");
        }
        var verified=applied.Count(c=>c.Status=="Verified");var unchanged=applied.Count(c=>c.Status=="AlreadyDesiredState");
        return new(sessionId,true,false,applied,$"Batch complete: {verified} verified, {unchanged} already in desired state. Session {sessionId}.");
    }
    public async Task<BatchRollbackResult> RollbackSessionAsync(string sessionId,bool consent,CancellationToken token)
    {
        if(!consent)throw new HbxException("HBX-RESTORE-0003: Restore requires explicit approval.");
        if(string.IsNullOrWhiteSpace(sessionId))throw new HbxException("HBX-RESTORE-0006: Session identifier is required.");
        var targets=_journal.History(10000).Where(c=>string.Equals(c.Session,sessionId,StringComparison.Ordinal)&&c.Recoverable).OrderByDescending(c=>c.StartedAt).ToArray();
        var results=new List<Change>();int rolledBack=0,conflicts=0,failed=0;
        foreach(var item in targets)
        {
            var result=await RollbackAsync(item.Id,true,token);
            results.Add(result);
            if(result.Status=="RolledBack")rolledBack++;
            else if(result.Status=="ConflictDetected")conflicts++;
            else failed++;
        }
        return new(sessionId,rolledBack,conflicts,failed,results,$"Session rollback: {rolledBack} restored, {conflicts} conflict(s), {failed} failed.");
    }
}
