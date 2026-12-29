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
