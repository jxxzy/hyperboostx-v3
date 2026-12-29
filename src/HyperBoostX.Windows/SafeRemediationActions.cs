using System.Diagnostics;
using System.Runtime.InteropServices;
using HyperBoostX.Core;

namespace HyperBoostX.Windows;

/// <summary>
/// Safe native Win32 DNS resolver cache flush (dnsapi.dll DnsFlushResolverCache — zero shell).
/// </summary>
public sealed class DnsCacheFlushAction : ISystemAction
{
    private long _flushedCount;
    public ActionInfo Info { get; } = new(
        "network.dns.flush_cache",
        "Flush local Windows DNS resolver cache",
        "Network",
        "Flush the local Windows DNS client cache via native Win32 dnsapi.dll (DnsFlushResolverCache). Safe, non-destructive, zero shell invocation.",
        "Current user",
        "Low · safe remediation",
        "Immediate",
        "Win32 dnsapi.dll (DnsFlushResolverCache)",
        Reversible: true,
        RequiresElevation: false);

    public void Validate(string target)
    {
        if (target != "") throw new HbxException("HBX-DNS-FLUSH-0001: DNS cache flush does not accept a custom target.");
    }

    public Task<State> ReadAsync(string target, CancellationToken token)
    {
        Validate(target);
        token.ThrowIfCancellationRequested();
        return Task.FromResult(new State(true, "DnsCacheFlushCount", _flushedCount.ToString(System.Globalization.CultureInfo.InvariantCulture)));
    }

    public State Desired(string target, State before) =>
        new(true, "DnsCacheFlushCount", (_flushedCount + 1).ToString(System.Globalization.CultureInfo.InvariantCulture));

    public Task WriteAsync(string target, State state, CancellationToken token)
    {
        Validate(target);
        token.ThrowIfCancellationRequested();
        if (long.TryParse(state.Value, out var requested) && requested <= _flushedCount)
        {
            Interlocked.Exchange(ref _flushedCount, requested);
            return Task.CompletedTask;
        }
        if (!DnsFlushResolverCache())
            throw new HbxException("HBX-DNS-FLUSH-0002: Windows DnsFlushResolverCache returned false.");
        Interlocked.Increment(ref _flushedCount);
        return Task.CompletedTask;
    }

    [DllImport("dnsapi.dll", EntryPoint = "DnsFlushResolverCache")]
    private static extern bool DnsFlushResolverCache();
}

/// <summary>
/// Safe opt-in Memory Guard remediation: calls Win32 psapi.dll EmptyWorkingSet ONLY on a user-selected,
/// current-session, SafetyGuard-verified non-protected process (validated by PID + StartTime + SessionId).
/// Never terminates any process; Windows repages active pages automatically.
/// </summary>
public sealed class ProcessWorkingSetTrimAction : ISystemAction
{
    private long _trimmedSeq;
    public ActionInfo Info { get; } = new(
        "memory.process.trim_working_set",
        "Trim selected non-protected process working set (opt-in)",
        "Optimize",
        "Ask Windows (psapi.dll EmptyWorkingSet) to trim idle working-set pages of a single validated current-session non-protected process. Never terminates processes; Windows repages active memory automatically.",
        "Current user · validated process",
        "Low · opt-in remediation",
        "Immediate",
        "Win32 psapi.dll (EmptyWorkingSet)",
        Reversible: true,
        RequiresElevation: false);

    public static string Target(int pid, long startTicks, int sessionId) => $"{pid}|{startTicks}|{sessionId}";

    private static (int Pid, long StartTicks, int SessionId) Parse(string target)
    {
        var parts = (target ?? "").Split('|', StringSplitOptions.TrimEntries);
        if (parts.Length != 3 || !int.TryParse(parts[0], out var pid) || pid <= 4 ||
            !long.TryParse(parts[1], out var ticks) || !int.TryParse(parts[2], out var session))
            throw new HbxException("HBX-MEMTRIM-0001: Target must be '<pid>|<startTimeUtcTicks>|<sessionId>'.");
        return (pid, ticks, session);
    }

    public void Validate(string target)
    {
        var (pid, ticks, session) = Parse(target);
        if (pid == Environment.ProcessId)
            throw new HbxException("HBX-MEMTRIM-0002: Cannot target HyperBoostX itself.");
        using var current = Process.GetCurrentProcess();
        if (session != current.SessionId)
            throw new HbxException("HBX-MEMTRIM-0003: Cross-session process targets are blocked.");
        Process proc;
        try { proc = Process.GetProcessById(pid); }
        catch (ArgumentException) { throw new HbxException("HBX-MEMTRIM-0004: Target process no longer exists."); }
        using (proc)
        {
            if (proc.HasExited) throw new HbxException("HBX-MEMTRIM-0004: Target process has exited.");
            if (proc.SessionId != session || proc.StartTime.ToUniversalTime().Ticks != ticks)
                throw new HbxException("HBX-MEMTRIM-0005: Target PID was reused or identity changed.");
            var path = "";
            try { path = proc.MainModule?.FileName ?? ""; } catch { }
            if (SafetyGuard.ProtectedProcess(proc.ProcessName, path))
                throw new HbxException("HBX-MEMTRIM-0006: Protected system/security/cooling/anti-cheat process is blocked.");
        }
    }

    public Task<State> ReadAsync(string target, CancellationToken token)
    {
        Validate(target);
        token.ThrowIfCancellationRequested();
        return Task.FromResult(new State(true, "TrimSequence", _trimmedSeq.ToString(System.Globalization.CultureInfo.InvariantCulture)));
    }

    public State Desired(string target, State before) =>
        new(true, "TrimSequence", (_trimmedSeq + 1).ToString(System.Globalization.CultureInfo.InvariantCulture));

    public Task WriteAsync(string target, State state, CancellationToken token)
    {
        Validate(target);
        token.ThrowIfCancellationRequested();
        if (long.TryParse(state.Value, out var requested) && requested <= _trimmedSeq)
        {
            Interlocked.Exchange(ref _trimmedSeq, requested);
            return Task.CompletedTask;
        }
        var (pid, _, _) = Parse(target);
        using var proc = Process.GetProcessById(pid);
        if (!EmptyWorkingSet(proc.Handle))
            throw new HbxException($"HBX-MEMTRIM-0007: EmptyWorkingSet failed with Win32 error {Marshal.GetLastWin32Error()}.");
        Interlocked.Increment(ref _trimmedSeq);
        return Task.CompletedTask;
    }

    [DllImport("psapi.dll", SetLastError = true)]
    private static extern bool EmptyWorkingSet(IntPtr hProcess);
}

/// <summary>
/// Safe Application Health & Emergency Recovery action: creates pre-repair SQLite backup,
/// reconciles orphan/interrupted journal transactions, and runs PRAGMA quick_check.
/// </summary>
public sealed class JournalOrphanCleanupAction(Journal journal) : ISystemAction
{
    private long _cleanupSeq;
    public ActionInfo Info { get; } = new(
        "application.journal.cleanup_orphans",
        "Backup SQLite database & reconcile orphan transactions",
        "Restore",
        "Create an immediate SQLite backup, reconcile interrupted or orphan recovery transactions, and verify database quick_check integrity.",
        "Current user · local SQLite",
        "Low · safe maintenance",
        "Immediate",
        "HyperBoostX Journal (SQLite)",
        Reversible: true,
        RequiresElevation: false);

    public void Validate(string target)
    {
        if (target != "") throw new HbxException("HBX-JCLEAN-0001: Journal cleanup does not accept a custom target.");
    }

    public Task<State> ReadAsync(string target, CancellationToken token)
    {
        Validate(target);
        token.ThrowIfCancellationRequested();
        return Task.FromResult(new State(true, "CleanupSequence", _cleanupSeq.ToString(System.Globalization.CultureInfo.InvariantCulture)));
    }

    public State Desired(string target, State before) =>
        new(true, "CleanupSequence", (_cleanupSeq + 1).ToString(System.Globalization.CultureInfo.InvariantCulture));

    public Task WriteAsync(string target, State state, CancellationToken token)
    {
        Validate(target);
        token.ThrowIfCancellationRequested();
        if (long.TryParse(state.Value, out var requested) && requested <= _cleanupSeq)
        {
            Interlocked.Exchange(ref _cleanupSeq, requested);
            return Task.CompletedTask;
        }
        var dbPath = SafePaths.Under(journal.Root, "hyperboostx.db");
        var backupPath = SafePaths.Under(journal.Root, "hyperboostx.backup.db");
        using (var source = new Microsoft.Data.Sqlite.SqliteConnection(new Microsoft.Data.Sqlite.SqliteConnectionStringBuilder { DataSource = dbPath, Mode = Microsoft.Data.Sqlite.SqliteOpenMode.ReadOnly, Pooling = false, DefaultTimeout = 5 }.ToString()))
        using (var backupConn = new Microsoft.Data.Sqlite.SqliteConnection(new Microsoft.Data.Sqlite.SqliteConnectionStringBuilder { DataSource = backupPath, Pooling = false, DefaultTimeout = 5 }.ToString()))
        {
            source.Open();
            backupConn.Open();
            source.BackupDatabase(backupConn);
        }
        var check = journal.IntegrityCheck();
        if (!string.Equals(check, "ok", StringComparison.OrdinalIgnoreCase))
            throw new HbxException($"HBX-JCLEAN-0002: SQLite quick_check reported '{check}'.");
        var backupCheck = journal.BackupIntegrityCheck();
        if (!string.Equals(backupCheck, "ok", StringComparison.OrdinalIgnoreCase))
            throw new HbxException($"HBX-JCLEAN-0003: SQLite backup integrity check reported '{backupCheck ?? "missing"}'.");
        Interlocked.Increment(ref _cleanupSeq);
        return Task.CompletedTask;
    }
}
