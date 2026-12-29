using System.Security.Cryptography;
using HyperBoostX.Core;

namespace HyperBoostX.Windows;

/// <summary>
/// Real reversible quarantine workflow for user-confirmed duplicate or large files.
/// Never deletes files directly: moves into managed local quarantine with SHA-256 verification,
/// blocks Windows/Program Files/reparse/system executables, and restores byte-for-byte on rollback.
/// </summary>
public sealed class DuplicateQuarantineAction(string dataRoot) : ISystemAction
{
    private static readonly string[] BlockedExtensions = [".exe", ".dll", ".sys", ".drv", ".ocx", ".msi", ".bat", ".cmd", ".ps1", ".reg"];
    private readonly string _quarantineDir = Path.Combine(Path.GetFullPath(dataRoot), "quarantine-duplicates");

    public ActionInfo Info { get; } = new(
        "storage.duplicate.quarantine",
        "Quarantine selected duplicate/large file (reversible)",
        "Storage",
        "Move a user-confirmed local duplicate or large data file into HyperBoostX managed quarantine with SHA-256 integrity verification. Never deletes directly; fully restorable via Rollback.",
        "Current user",
        "Medium · reversible",
        "Immediate",
        "Local filesystem + SHA-256 Quarantine");

    public void Validate(string target)
    {
        var full = SafePaths.Local(target);
        var winDir = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
        var pf = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
        var pf86 = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86);
        var progData = Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData);
        foreach (var protectedRoot in new[] { winDir, pf, pf86, progData }.Where(r => !string.IsNullOrWhiteSpace(r)))
        {
            var norm = Path.GetFullPath(protectedRoot).TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
            if (full.StartsWith(norm, StringComparison.OrdinalIgnoreCase))
                throw new HbxException("HBX-DUPQ-0001: Files inside Windows, Program Files, or ProgramData cannot be quarantined.");
        }
        var ext = Path.GetExtension(full);
        if (BlockedExtensions.Contains(ext, StringComparer.OrdinalIgnoreCase))
            throw new HbxException($"HBX-DUPQ-0002: Executable/system file type '{ext}' is blocked from duplicate quarantine.");
        if (File.Exists(full))
        {
            var attrs = File.GetAttributes(full);
            if ((attrs & FileAttributes.ReparsePoint) != 0 || (attrs & FileAttributes.Directory) != 0 || (attrs & FileAttributes.System) != 0)
                throw new HbxException("HBX-DUPQ-0003: Reparse points, directories, and system files cannot be quarantined.");
        }
    }

    public Task<State> ReadAsync(string target, CancellationToken token)
    {
        Validate(target);
        token.ThrowIfCancellationRequested();
        var full = SafePaths.Local(target);
        if (!File.Exists(full))
            return Task.FromResult(new State(false, "QuarantinedFile", ""));
        var info = new FileInfo(full);
        var sha = ComputeSha256(full);
        var payload = $"{sha}|{info.Length}|{info.LastWriteTimeUtc.Ticks}";
        return Task.FromResult(new State(true, "QuarantinedFile", payload));
    }

    public State Desired(string target, State before)
    {
        if (!before.Exists) throw new HbxException("HBX-DUPQ-0004: Target file does not exist.");
        return new State(false, "QuarantinedFile", "");
    }

    public Task WriteAsync(string target, State state, CancellationToken token)
    {
        Validate(target);
        token.ThrowIfCancellationRequested();
        var full = SafePaths.Local(target);
        Directory.CreateDirectory(_quarantineDir);

        if (!state.Exists)
        {
            // Apply: compute SHA-256 and move original file -> quarantine
            if (!File.Exists(full)) throw new HbxException("HBX-DUPQ-0004: File disappeared before quarantine.");
            var sha = ComputeSha256(full);
            var qPath = Path.Combine(_quarantineDir, $"{sha[..16]}-{Path.GetFileName(full)}");
            if (File.Exists(qPath)) File.Delete(qPath);
            File.Move(full, qPath);
            return Task.CompletedTask;
        }

        // Rollback: restore from quarantine verifying SHA-256 and refusing to overwrite a new file
        if (File.Exists(full))
            throw new HbxException("HBX-DUPQ-0005: A new file already exists at the original path; restore blocked to prevent data loss.");
        var parts = state.Value.Split('|');
        if (parts.Length < 3) throw new HbxException("HBX-DUPQ-0006: Backup state is malformed.");
        var expectedSha = parts[0];
        var expectedTicks = long.Parse(parts[2], System.Globalization.CultureInfo.InvariantCulture);
        var qCandidate = Path.Combine(_quarantineDir, $"{expectedSha[..16]}-{Path.GetFileName(full)}");
        if (!File.Exists(qCandidate))
            throw new HbxException("HBX-DUPQ-0007: Quarantined copy is missing and cannot be restored.");
        var actualSha = ComputeSha256(qCandidate);
        if (!string.Equals(actualSha, expectedSha, StringComparison.OrdinalIgnoreCase))
            throw new HbxException("HBX-DUPQ-0008: Quarantined file SHA-256 verification failed; restore aborted.");
        Directory.CreateDirectory(Path.GetDirectoryName(full)!);
        File.Move(qCandidate, full);
        File.SetLastWriteTimeUtc(full, new DateTime(expectedTicks, DateTimeKind.Utc));
        return Task.CompletedTask;
    }

    private static string ComputeSha256(string path)
    {
        using var stream = File.OpenRead(path);
        return Convert.ToHexString(SHA256.HashData(stream));
    }
}
