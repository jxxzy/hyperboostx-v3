using System.Runtime.InteropServices;
using HyperBoostX.Core;

namespace HyperBoostX.Windows;

public sealed class WindowsScheduledTaskAction : ISystemAction
{
    private readonly bool _enable;
    public ActionInfo Info { get; }

    public WindowsScheduledTaskAction(bool enable)
    {
        _enable = enable;
        Info = enable
            ? new("windows.task.enable", "Enable selected scheduled task", "Windows", "Enable a validated non-protected task after administrator approval; security, recovery, update, and boot tasks are blocked.", "Administrator · non-protected task", "High · reversible", "Immediate", "Task Scheduler 2.0 COM", true, true)
            : new("windows.task.disable", "Disable selected scheduled task", "Windows", "Disable a validated non-protected task after administrator approval; security, recovery, update, and boot tasks are blocked.", "Administrator · non-protected task", "High · reversible", "Immediate", "Task Scheduler 2.0 COM", true, true);
    }

    public void Validate(string target)
    {
        var parsed = ParseTarget(target);
        if (SystemManagementProviders.IsProtectedScheduledTask(parsed.Path, parsed.Name))
            throw new HbxException("HBX-TASK-0001: Protected security/recovery/update/boot task is blocked.");
        if (parsed.Path.Length > 240 || parsed.Name.Length > 128) throw new HbxException("HBX-TASK-0002: Task path is too long.");
        try
        {
            dynamic service = Activator.CreateInstance(Type.GetTypeFromProgID("Schedule.Service") ?? throw new HbxException("HBX-TASK-0003: Task Scheduler COM is unavailable."))!;
            service.Connect();
            dynamic folder = service.GetFolder(parsed.Folder);
            _ = folder.GetTask(parsed.Name);
        }
        catch (COMException exception) { throw new HbxException($"HBX-TASK-0004: Task is unavailable ({exception.HResult:X8})."); }
        catch (Microsoft.CSharp.RuntimeBinder.RuntimeBinderException exception) { throw new HbxException($"HBX-TASK-0005: Task is unavailable ({exception.GetType().Name})."); }
    }

    public Task<State> ReadAsync(string target, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        Validate(target);
        var task = GetTask(target);
        return Task.FromResult(new State(true, "TaskEnabled", Convert.ToBoolean(task.Enabled).ToString()));
    }

    public State Desired(string target, State before) => new(before.Exists, "TaskEnabled", _enable.ToString());

    public Task WriteAsync(string target, State state, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        Validate(target);
        dynamic task = GetTask(target);
        task.Enabled = bool.Parse(state.Value);
        return Task.CompletedTask;
    }

    public static (string Folder, string Name, string Path) ParseTarget(string target)
    {
        if (string.IsNullOrWhiteSpace(target) || !target.StartsWith("\\", StringComparison.Ordinal) || target.Contains('"') || target.Contains("..", StringComparison.Ordinal))
            throw new HbxException("HBX-TASK-0006: Scheduled task target is invalid.");
        var separator = target.LastIndexOf('\\');
        if (separator <= 0 || separator == target.Length - 1) throw new HbxException("HBX-TASK-0007: Scheduled task path is invalid.");
        var folder = target[..separator];
        var name = target[(separator + 1)..];
        return (folder, name, target);
    }

    public static string ExportTaskXml(string target)
    {
        var parsed = ParseTarget(target);
        if (SystemManagementProviders.IsProtectedScheduledTask(parsed.Path, parsed.Name))
            throw new HbxException("HBX-TASK-0001: Protected security/recovery/update/boot task is blocked.");
        dynamic task = GetTask(target);
        return Convert.ToString(task.Xml) ?? "";
    }

    internal static dynamic GetTask(string target)
    {
        var parsed = ParseTarget(target);
        dynamic service = Activator.CreateInstance(Type.GetTypeFromProgID("Schedule.Service") ?? throw new HbxException("HBX-TASK-0003: Task Scheduler COM is unavailable."))!;
        service.Connect();
        dynamic folder = service.GetFolder(parsed.Folder);
        return folder.GetTask(parsed.Name);
    }
}

public sealed class WindowsScheduledTaskRunAction : ISystemAction
{
    private long _runSeq;
    public ActionInfo Info { get; } = new(
        "windows.task.run",
        "Run selected scheduled task on demand",
        "Windows",
        "Run a validated non-protected scheduled task on demand via Task Scheduler 2.0 COM after administrator approval; critical Windows/security/update tasks are blocked.",
        "Administrator · non-protected task",
        "High · explicit execution",
        "Immediate",
        "Task Scheduler 2.0 COM",
        true,
        true);

    public void Validate(string target) => new WindowsScheduledTaskAction(true).Validate(target);

    public Task<State> ReadAsync(string target, CancellationToken token)
    {
        Validate(target);
        token.ThrowIfCancellationRequested();
        return Task.FromResult(new State(true, "TaskRunSeq", _runSeq.ToString(System.Globalization.CultureInfo.InvariantCulture)));
    }

    public State Desired(string target, State before) =>
        new(true, "TaskRunSeq", (_runSeq + 1).ToString(System.Globalization.CultureInfo.InvariantCulture));

    public Task WriteAsync(string target, State state, CancellationToken token)
    {
        Validate(target);
        token.ThrowIfCancellationRequested();
        dynamic task = WindowsScheduledTaskAction.GetTask(target);
        task.Run(null);
        Interlocked.Increment(ref _runSeq);
        return Task.CompletedTask;
    }
}

/// <summary>
/// Safe reversible Task Scheduler XML restore action (Admin-only, protected tasks blocked).
/// Backs up live XML into JournalRoot\TaskBackups\<SHA256>.xml so both forward restore and rollback
/// restore exact original task XML verified by SHA-256 read-back.
/// </summary>
public sealed class WindowsScheduledTaskRestoreXmlAction(string journalRoot) : ISystemAction
{
    public ActionInfo Info { get; } = new(
        "windows.task.restore_xml",
        "Restore scheduled task definition from XML backup",
        "Windows",
        "Restore a validated non-protected scheduled task definition from a local XML backup via Task Scheduler 2.0 COM after administrator approval, backing up prior XML for rollback.",
        "Administrator · non-protected task",
        "High · reversible",
        "Immediate",
        "Task Scheduler 2.0 COM",
        true,
        true);

    private string BackupDir => SafePaths.Under(journalRoot, "TaskBackups");

    public static (string TaskPath, string XmlPath) ParseTarget(string target)
    {
        var parts = (target ?? "").Split('|', 2, StringSplitOptions.TrimEntries);
        if (parts.Length != 2)
            throw new HbxException("HBX-TASK-XML-0001: Target must be '<TaskPath>|<LocalXmlPath>'.");
        _ = WindowsScheduledTaskAction.ParseTarget(parts[0]);
        var fullXml = SafePaths.Local(parts[1]);
        if (!File.Exists(fullXml) || !fullXml.EndsWith(".xml", StringComparison.OrdinalIgnoreCase))
            throw new HbxException("HBX-TASK-XML-0002: Existing local .xml backup file is required.");
        if ((File.GetAttributes(fullXml) & FileAttributes.ReparsePoint) != 0 || new FileInfo(fullXml).Length is 0 or > 512 * 1024)
            throw new HbxException("HBX-TASK-XML-0003: XML backup size or attributes invalid.");
        return (parts[0], fullXml);
    }

    public void Validate(string target)
    {
        var (taskPath, xmlPath) = ParseTarget(target);
        new WindowsScheduledTaskAction(true).Validate(taskPath);
        var content = File.ReadAllText(xmlPath);
        if (!content.Contains("<Task", StringComparison.Ordinal))
            throw new HbxException("HBX-TASK-XML-0004: File does not appear to be a Windows Scheduled Task XML.");
    }

    public Task<State> ReadAsync(string target, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        Validate(target);
        var (taskPath, _) = ParseTarget(target);
        var xml = WindowsScheduledTaskAction.ExportTaskXml(taskPath);
        var sha = ComputeUtf8Sha(xml);
        Directory.CreateDirectory(BackupDir);
        File.WriteAllText(SafePaths.Under(BackupDir, $"{sha}.xml"), xml, System.Text.Encoding.UTF8);
        return Task.FromResult(new State(true, "TaskXmlSha256", sha));
    }

    public State Desired(string target, State before)
    {
        var (_, xmlPath) = ParseTarget(target);
        var xml = File.ReadAllText(xmlPath);
        var sha = ComputeUtf8Sha(xml);
        Directory.CreateDirectory(BackupDir);
        File.WriteAllText(SafePaths.Under(BackupDir, $"{sha}.xml"), xml, System.Text.Encoding.UTF8);
        return new State(true, "TaskXmlSha256", sha);
    }

    public Task WriteAsync(string target, State state, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        Validate(target);
        var (taskPath, _) = ParseTarget(target);
        var parsed = WindowsScheduledTaskAction.ParseTarget(taskPath);
        var backupFile = SafePaths.Under(BackupDir, $"{state.Value}.xml");
        if (!File.Exists(backupFile))
            throw new HbxException($"HBX-TASK-XML-0005: Backed-up XML '{state.Value}' was not found.");
        var xml = File.ReadAllText(backupFile);
        dynamic service = Activator.CreateInstance(Type.GetTypeFromProgID("Schedule.Service") ?? throw new HbxException("HBX-TASK-0003: Task Scheduler COM is unavailable."))!;
        service.Connect();
        dynamic folder = service.GetFolder(parsed.Folder);
        // 6 = TASK_CREATE_OR_UPDATE, LogonType = 0 (preserve XML logon type)
        folder.RegisterTask(parsed.Name, xml, 6, null, null, 0);
        return Task.CompletedTask;
    }

    private static string ComputeUtf8Sha(string text) =>
        Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(text)));
}
