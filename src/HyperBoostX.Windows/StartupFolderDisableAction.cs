using System.Security.Cryptography;
using HyperBoostX.Core;

namespace HyperBoostX.Windows;

public sealed record StartupFolderItem(string Name, string FullPath, bool Protected)
{
    public override string ToString() => Protected ? $"{Name} (Protected)" : Name;
}

public sealed class StartupFolderDisableAction : ISystemAction
{
    private readonly string _startupRoot;
    private readonly string _quarantine;

    public StartupFolderDisableAction(string startupRoot, string dataRoot)
    {
        _startupRoot = SafePaths.Local(startupRoot).TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
        _quarantine = SafePaths.Under(dataRoot, "StartupQuarantine");
        Directory.CreateDirectory(_quarantine);
    }

    public ActionInfo Info { get; } = new(
        "startup.folder.disable",
        "Disable selected Startup folder item",
        "Startup",
        "Move one selected non-protected file from the current user's Windows Startup folder into local recovery quarantine with SHA-256 verification. Restore returns the exact file without overwriting new files.",
        "Current user Startup folder",
        "Medium · reversible",
        "Next sign-in",
        "User Startup folder + SHA-256");

    public IReadOnlyList<StartupFolderItem> ListItems()
    {
        if (!Directory.Exists(_startupRoot)) return [];
        var list = new List<StartupFolderItem>();
        foreach (var path in Directory.EnumerateFiles(_startupRoot))
        {
            var name = Path.GetFileName(path);
            if (string.Equals(name, "desktop.ini", StringComparison.OrdinalIgnoreCase)) continue;
            try
            {
                var attrs = File.GetAttributes(path);
                if ((attrs & FileAttributes.ReparsePoint) != 0) continue;
                var isProtected = SafetyGuard.ProtectedStartup(name, path);
                list.Add(new(name, path, isProtected));
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        }
        return list.OrderBy(i => i.Name, StringComparer.OrdinalIgnoreCase).ToArray();
    }

    public void Validate(string target)
    {
        if (string.IsNullOrWhiteSpace(target)) throw new HbxException("HBX-STARTF-0001: Select a Startup folder item.");
        var path = SafePaths.Local(target);
        if (!path.StartsWith(_startupRoot, StringComparison.OrdinalIgnoreCase) || Directory.Exists(path))
            throw new HbxException("HBX-STARTF-0001: Target must be a file directly inside the user's Startup folder.");
        var name = Path.GetFileName(path);
        if (string.Equals(name, "desktop.ini", StringComparison.OrdinalIgnoreCase) || SafetyGuard.ProtectedStartup(name, path))
            throw new HbxException("HBX-SAFE-0007: This Startup folder item is protected and cannot be disabled.");
        if (!string.Equals(Path.GetPathRoot(path), Path.GetPathRoot(_quarantine), StringComparison.OrdinalIgnoreCase))
            throw new HbxException("HBX-STARTF-0002: Reversible Startup folder disable requires Startup and recovery storage on the same drive.");
    }

    private string BackupPath(string target) => SafePaths.Under(_quarantine, Json.Hash(Path.GetFullPath(target).ToUpperInvariant()) + ".bin");

    private static FileStamp Stamp(string path)
    {
        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
        return new(stream.Length, File.GetLastWriteTimeUtc(path).Ticks, (int)File.GetAttributes(path), Convert.ToHexString(SHA256.HashData(stream)));
    }

    public Task<State> ReadAsync(string target, CancellationToken token)
    {
        Validate(target);
        token.ThrowIfCancellationRequested();
        if (File.Exists(target))
            return Task.FromResult(new State(true, "StartupFile", Json.Write(Stamp(target))));
        var backup = BackupPath(target);
        if (File.Exists(backup))
            return Task.FromResult(new State(false, "QuarantinedStartupFile", Json.Write(Stamp(backup))));
        return Task.FromResult(new State(false, "MissingStartupFile", ""));
    }

    public State Desired(string target, State before)
    {
        if (!before.Exists) throw new HbxException("HBX-STARTF-0003: Startup folder item no longer exists.");
        if (File.Exists(BackupPath(target))) throw new HbxException("HBX-STARTF-0004: Existing quarantine record must be restored first.");
        return new(false, "QuarantinedStartupFile", before.Value);
    }

    public Task WriteAsync(string target, State state, CancellationToken token)
    {
        Validate(target);
        token.ThrowIfCancellationRequested();
        var backup = BackupPath(target);
        var source = state.Exists ? backup : target;
        var destination = state.Exists ? target : backup;
        if ((state.Exists && state.Kind != "StartupFile") || (!state.Exists && state.Kind != "QuarantinedStartupFile"))
            throw new HbxException("HBX-STARTF-0005: Invalid Startup folder state.");
        if (!File.Exists(source)) throw new HbxException("HBX-STARTF-0006: Source file missing.");
        if (File.Exists(destination)) throw new HbxException("HBX-STARTF-0007: Destination already exists; overwrite blocked.");
        var actual = Stamp(source);
        if (actual != Json.Read<FileStamp>(state.Value))
            throw new HbxException("HBX-STARTF-0008: Startup file changed externally; operation blocked.");
        File.Move(source, destination, false);
        return Task.CompletedTask;
    }
}
