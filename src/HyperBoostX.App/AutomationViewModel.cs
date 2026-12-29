using System.Collections.ObjectModel;
using System.Windows.Input;
using System.Windows.Threading;
using HyperBoostX.Core;

namespace HyperBoostX.App;

public sealed partial class ShellViewModel
{
    private DispatcherTimer? _automationTimer;
    private int _automationEvaluating;
    private CancellationTokenSource? _automationEvalCts;
    private AutomationRule? _selectedAutomationRule;
    public bool IsAutomation=>Title is "Scheduled Automation" or "Task & Rule System";
    public bool IsAutomationTimerActive => _automationTimer?.IsEnabled == true;
    public string? LastAutomationError { get; private set; }
    public ObservableCollection<AutomationRule> AutomationRuleItems {get;}=[];
    public ObservableCollection<AutomationRun> AutomationHistory {get;}=[];
    public string AutomationName{get;set;}="Scheduled scan";
    public string AutomationAction{get;set;}="SmartScan";
    public string AutomationCondition{get;set;}="Always";
    public int AutomationIntervalMinutes{get;set;}=60;
    public int AutomationCooldownMinutes{get;set;}=60;
    public IReadOnlyList<string> AutomationActions=>AutomationRules.ApprovedActions;
    public IReadOnlyList<string> AutomationConditions=>AutomationRules.Conditions;
    public AutomationRule? SelectedAutomationRule{get=>_selectedAutomationRule;set{_selectedAutomationRule=value;Notify();CommandManager.InvalidateRequerySuggested();}}
    public ICommand AddAutomationRuleCommand{get;private set;}=null!;
    public ICommand EnableAutomationRuleCommand{get;private set;}=null!;
    public ICommand PauseAutomationRuleCommand{get;private set;}=null!;
    public ICommand RemoveAutomationRuleCommand{get;private set;}=null!;
    public ICommand EmergencyStopAutomationCommand{get;private set;}=null!;

    private void InitializeAutomation()
    {
        AddAutomationRuleCommand=new Command(()=>Run(_=>{var rule=Runtime.Automation.Add(AutomationName,AutomationAction,AutomationCondition,AutomationIntervalMinutes,AutomationCooldownMinutes);RefreshAutomation(rule.Id);Status="Automation rule saved in paused state. Enable it explicitly to opt in.";return Task.CompletedTask;}),()=>!Busy);
        EnableAutomationRuleCommand=new Command(()=>{if(SelectedAutomationRule is {} rule){Runtime.Automation.SetEnabled(rule.Id,true);RefreshAutomation(rule.Id);SyncAutomationTimerState();Status="Automation rule enabled while HyperBoostX is running."; }},()=>!Busy&&SelectedAutomationRule is {Enabled:false});
        PauseAutomationRuleCommand=new Command(()=>{if(SelectedAutomationRule is {} rule){Runtime.Automation.SetEnabled(rule.Id,false);RefreshAutomation(rule.Id);SyncAutomationTimerState();Status="Automation rule paused."; }},()=>!Busy&&SelectedAutomationRule is {Enabled:true});
        RemoveAutomationRuleCommand=new Command(()=>{if(SelectedAutomationRule is {} rule&&Confirm($"Remove automation rule '{rule.Name}'? Its execution history is retained.","Remove automation rule")){Runtime.Automation.Remove(rule.Id);RefreshAutomation();SyncAutomationTimerState();Status="Automation rule removed."; }},()=>!Busy&&SelectedAutomationRule is not null);
        EmergencyStopAutomationCommand=new Command(()=>{var count=Runtime.Automation.EmergencyStop();RefreshAutomation();SyncAutomationTimerState();Status=$"Emergency stop paused {count} enabled automation rule(s).";},()=>!Busy&&AutomationRuleItems.Any(rule=>rule.Enabled));
        _automationTimer=new DispatcherTimer(DispatcherPriority.Background){Interval=TimeSpan.FromSeconds(30)};
        _automationTimer.Tick+=OnAutomationTimerTick;
        SyncAutomationTimerState();
    }
    private void OnAutomationTimerTick(object? sender, EventArgs e) =>
        ObserveBackgroundTask(EvaluateAutomationGuardedAsync(), "AutomationTimer");

    internal void SyncAutomationTimerState()
    {
        if (_automationTimer is null) return;
        var hasEnabled = !IsSafeRecoveryMode && Runtime.Automation.List().Any(r => r.Enabled);
        if (hasEnabled && !_automationTimer.IsEnabled) _automationTimer.Start();
        else if (!hasEnabled && _automationTimer.IsEnabled)
        {
            _automationTimer.Stop();
            _automationEvalCts?.Cancel();
        }
        Notify(nameof(IsAutomationTimerActive));
        Notify(nameof(ActiveBackgroundTimerCount));
    }

    internal async Task<bool> EvaluateAutomationGuardedAsync(Func<CancellationToken, Task>? overrideRunner = null)
    {
        if (Interlocked.CompareExchange(ref _automationEvaluating, 1, 0) != 0)
            return false;
        using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(25));
        _automationEvalCts = cts;
        try
        {
            if (overrideRunner is not null) await overrideRunner(cts.Token);
            else await EvaluateAutomationAsync(cts.Token);
            return true;
        }
        catch (OperationCanceledException) when (cts.IsCancellationRequested)
        {
            LastAutomationError = "HBX-AUTO-TIMEOUT: Automation evaluation exceeded bounded timeout or was cancelled.";
            System.Diagnostics.Trace.TraceWarning($"[HyperBoostX] {LastAutomationError}");
            return false;
        }
        catch (Exception ex)
        {
            LastAutomationError = ReportExport.Redact($"{ex.GetType().Name}: {ex.Message}");
            System.Diagnostics.Trace.TraceError($"[HyperBoostX] Automation evaluation faulted: {LastAutomationError}");
            await RecordOperationFailure(ex);
            return false;
        }
        finally
        {
            _automationEvalCts = null;
            Interlocked.Exchange(ref _automationEvaluating, 0);
        }
    }
    private void LoadAutomationPage(){if(IsAutomation)RefreshAutomation();}
    private void RefreshAutomation(string? selectedId=null)
    {
        selectedId??=SelectedAutomationRule?.Id;AutomationRuleItems.Clear();foreach(var rule in Runtime.Automation.List())AutomationRuleItems.Add(rule);SelectedAutomationRule=AutomationRuleItems.FirstOrDefault(rule=>rule.Id==selectedId)??AutomationRuleItems.FirstOrDefault();
        AutomationHistory.Clear();foreach(var run in Runtime.Automation.History())AutomationHistory.Add(run);CommandManager.InvalidateRequerySuggested();
    }
    private async Task EvaluateAutomationAsync(CancellationToken token)
    {
        if(Busy)return;var context=new AutomationContext(System.Windows.Forms.SystemInformation.PowerStatus.PowerLineStatus!=System.Windows.Forms.PowerLineStatus.Offline,Runtime.GamingSessions.Active);
        foreach(var rule in Runtime.Automation.Due(DateTimeOffset.UtcNow,context))
        {
            token.ThrowIfCancellationRequested();
            var started=DateTimeOffset.UtcNow;
            try
            {
                string evidence;
                switch(rule.Action)
                {
                    case "SmartScan":var report=await Runtime.Diagnostics.ScanAsync("Smart Scan",token);Runtime.Journal.SaveReport(report);evidence=$"{report.Facts.Count} observations, {report.Findings.Count} findings";break;
                    case "CleanupScan":var cleanup=Runtime.Cleanup.Scan(token);evidence=$"{cleanup.Items.Count} candidates; discovery only, no files changed";break;
                    case "Reminder":evidence="Local reminder became due while HyperBoostX was running.";break;
                    case "MemoryPressureAlert":
                        var sample=await Task.Run(_telemetry.Sample,token);
                        evidence=sample.MemoryPercent>=MemoryGuardThreshold
                            ?$"Memory pressure alert: {sample.MemoryPercent:F1}% >= {MemoryGuardThreshold}%; no process killed or memory purged."
                            :$"Memory normal: {sample.MemoryPercent:F1}% (< {MemoryGuardThreshold}%).";
                        break;
                    case "ThermalAlert":
                        var gpus=await HyperBoostX.Windows.GpuTelemetryProvider.ReadNvidiaSensorsAsync(token);
                        var hot=gpus.Where(g=>g.TemperatureC is {} t&&t>=85).ToArray();
                        evidence=gpus.Count==0?"No validated GPU temperature provider available."
                            :hot.Length>0?$"Thermal alert: {string.Join(", ",hot.Select(g=>$"{g.Name} {g.TemperatureC:F0}C"))}; inspect cooling."
                            :$"GPU temperatures nominal: {string.Join(", ",gpus.Select(g=>$"{g.Name} {g.TemperatureC:F0}C"))}.";
                        break;
                    default:throw new HbxException("Automation action is not approved.");
                }
                Runtime.Automation.Record(rule,started,"PASS",evidence);Status=$"Automation '{rule.Name}' completed: {evidence}";
            }
            catch(OperationCanceledException)when(token.IsCancellationRequested){Runtime.Automation.Record(rule,started,"SKIPPED","Cancelled before completion");throw;}
            catch(Exception exception){LastAutomationError=ReportExport.Redact(exception.Message);Runtime.Automation.Record(rule,started,"FAIL",exception.GetType().Name);Status=$"Automation '{rule.Name}' failed: {LastAutomationError}";}
        }
        if(IsAutomation)RefreshAutomation();
    }
}
