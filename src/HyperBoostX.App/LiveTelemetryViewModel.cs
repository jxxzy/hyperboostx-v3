using System.IO;
using System.Windows;
using System.Windows.Media;
using HyperBoostX.Core;
using HyperBoostX.Windows;

namespace HyperBoostX.App;

public sealed partial class ShellViewModel
{
    private readonly Telemetry _telemetry=new();
    private readonly NvidiaNvmlProvider _nvmlProvider=new();
    private readonly Queue<double> _cpuPoints=new();
    private readonly Queue<double> _ramPoints=new();
    private readonly Queue<double> _gpuPoints=new();
    private CancellationTokenSource? _telemetryStop;
    private TelemetrySample? _liveSample;
    private string? _telemetryError;
    private DateTimeOffset _lastMemoryNotice;
    private bool _memoryGuard;
    private bool _livePollingEnabled;
    private int _memoryGuardThreshold = 90;
    private int _memoryGuardCooldownMinutes = 5;
    private GpuSensorReading? _liveGpu;
    private CpuThermalReading? _liveCpuTemp;
    private string _liveScoreDisplay = "N/A";
    private string _liveScoreSubtitle = "";
    public bool IsSmartMemoryGuard => Title == "Smart Memory Guard";
    public System.Collections.ObjectModel.ObservableCollection<string> MemoryPressureAlerts { get; } = [];
    public System.Windows.Input.ICommand ScanHighMemoryProcessesCommand { get; private set; } = null!;
    public System.Windows.Input.ICommand ClearMemoryAlertsCommand { get; private set; } = null!;
    public System.Windows.Input.ICommand SampleTelemetryNowCommand { get; private set; } = null!;
    public bool LivePollingEnabled
    {
        get => _livePollingEnabled;
        set
        {
            if (_livePollingEnabled == value) return;
            _livePollingEnabled = value;
            Runtime.Journal.SetSetting("live-polling-enabled", value.ToString());
            Notify();
            Notify(nameof(TelemetryStatus));
            if (value) EnsurePollingLoopStarted();
            else if (!MemoryGuardEnabled) StopTelemetry();
        }
    }
    public int MemoryGuardCooldownMinutes
    {
        get => _memoryGuardCooldownMinutes;
        set
        {
            var clamped = Math.Clamp(value, 1, 60);
            if (_memoryGuardCooldownMinutes == clamped) return;
            _memoryGuardCooldownMinutes = clamped;
            Runtime.Journal.SetSetting("memory-guard-cooldown", clamped.ToString());
            Notify();
        }
    }
    private void InitializeMemoryGuard()
    {
        if (int.TryParse(Runtime.Journal.GetSetting("memory-guard-cooldown", "5"), out var cd))
            _memoryGuardCooldownMinutes = Math.Clamp(cd, 1, 60);
        ScanHighMemoryProcessesCommand = new Command(() => Run(async token =>
        {
            var report = await Task.Run(() => StorageAndCreatorDiagnostics.ScanHighMemoryProcesses(token), token);
            Runtime.Journal.SaveReport(report);
            Show(report);
            Status = "High-memory process inventory completed (read-only; no processes terminated).";
        }), () => !Busy);
        ClearMemoryAlertsCommand = new Command(() =>
        {
            Runtime.Documents.Update("memory-guard-alerts", new List<string>(), _ => []);
            RefreshMemoryAlerts();
            Status = "Memory Guard alert history cleared.";
        }, () => !Busy && MemoryPressureAlerts.Count > 0);
        SampleTelemetryNowCommand = new Command(() => Run(SampleOnceAsync), () => !Busy);
    }
    private void RefreshMemoryAlerts()
    {
        MemoryPressureAlerts.Clear();
        foreach (var entry in Runtime.Documents.Read("memory-guard-alerts", new List<string>()).AsEnumerable().Reverse())
            MemoryPressureAlerts.Add(entry);
    }
    public string LiveCpu=>_liveSample?.CpuPercent is {} cpu?$"{cpu:F1}%":Localization[_liveSample?.CpuAvailability==MeasurementAvailability.Unavailable?"Unavailable":"Sampling"];
    public double CpuLoadPercent => _liveSample?.CpuPercent is {} cpu ? Math.Clamp(cpu, 0, 100) : 0;
    public double RamLoadPercent => _liveSample is {} s ? Math.Clamp(s.MemoryPercent, 0, 100) : 0;
    public double GpuLoadPercent => _liveGpu is { Available: true, UtilizationPercent: {} u } ? Math.Clamp(u, 0, 100) : 0;
    public string LiveVramDisplay => _liveGpu is { Available: true, VramUsedMiB: {} used, VramTotalMiB: {} tot } && tot > 0
        ? $"{used / 1024d:F1} / {tot / 1024d:F1} GB" : "N/A";
    public string LiveVramCaption => _liveGpu is { Available: true, VramTotalMiB: > 0 } g
        ? g.Provider : Localization["ProviderCaptionNvml"];
    public double VramLoadPercent => _liveGpu is { Available: true, VramUsedMiB: {} used, VramTotalMiB: {} tot } && tot > 0
        ? Math.Clamp(used / tot * 100.0, 0, 100) : 0;
    public string LiveGpuTempDisplay => _liveGpu is { Available: true, TemperatureC: {} t } ? $"{t:F0} °C" : "N/A";
    public double GpuTempPercent => _liveGpu is { Available: true, TemperatureC: {} t } ? Math.Clamp(t, 0, 100) : 0;
    public string LiveGpuTempCaption => _liveGpu is { Available: true, TemperatureC: not null } g
        ? g.Provider
        : (_liveGpu is { Available: true } g2 ? $"{g2.Provider} · Temp N/A" : Localization["ProviderCaptionNvml"]);
    public string LiveCpuTempDisplay => _liveCpuTemp is { Available: true, Celsius: {} t } ? $"{t:F1} °C" : "N/A";
    public double CpuTempPercent => _liveCpuTemp is { Available: true, Celsius: {} t } ? Math.Clamp(t, 0, 100) : 0;
    public string LiveCpuTempCaption => _liveCpuTemp is { Available: true } c
        ? c.Source : Localization["NoValidatedProvider"];
    public string LiveStorageUsedDisplay { get; private set; } = "N/A";
    public double StorageUsedPercent { get; private set; }
    public string LiveLatencyDisplay => _liveSample?.ReceivedBytesPerSecond is not null ? "Sampled" : "N/A";
    public double NetworkActivityPercent => _liveSample is { ReceivedBytesPerSecond: {} rx, SentBytesPerSecond: {} tx } && (rx + tx) > 0
        ? Math.Clamp(Math.Log10(1.0 + (rx + tx) / 1024.0) * 25.0, 4.0, 100.0) : 0;
    public string LiveMemory=>_liveSample is {} s?$"{(s.TotalMemory-s.AvailableMemory)/1073741824d:F1} / {s.TotalMemory/1073741824d:F1} GiB ({s.MemoryPercent:F1}%)":Localization["Unavailable"];
    private void UpdateSystemDriveSnapshot()
    {
        try
        {
            var sysRoot = Path.GetPathRoot(Environment.SystemDirectory);
            if (string.IsNullOrWhiteSpace(sysRoot)) return;
            var di = new DriveInfo(sysRoot);
            if (!di.IsReady || di.TotalSize <= 0) return;
            var usedPct = (di.TotalSize - di.AvailableFreeSpace) * 100.0 / di.TotalSize;
            StorageUsedPercent = Math.Clamp(usedPct, 0, 100);
            LiveStorageUsedDisplay = $"{usedPct:F0}%";
            Notify(nameof(StorageUsedPercent));
            Notify(nameof(LiveStorageUsedDisplay));
        }
        catch { }
    }
    public string LiveGpuValue => _liveGpu is { Available: true } g
        ? (g.UtilizationPercent is {} u ? $"{u:F0}%" : Localization["Available"])
        : Localization["Unavailable"];
    public string LiveGpuDetail => _liveGpu is { Available: true } g
        ? $"{(g.VramUsedMiB is {} used && g.VramTotalMiB is {} tot ? $"{used:F0}/{tot:F0} MiB" : "VRAM N/A")} · {(g.TemperatureC is {} t ? $"{t:F0}°C" : "Temp N/A")} · {g.Provider}"
        : Localization["NoValidatedProvider"];
    public string LiveScoreDisplay => _liveScoreDisplay;
    public string LiveScoreSubtitle => string.IsNullOrEmpty(_liveScoreSubtitle) ? Localization["NotScored"] : _liveScoreSubtitle;
    public string? DashboardScoreDiagnostic { get; private set; }
    public int ActiveBackgroundTimerCount => (_telemetryStop is not null ? 1 : 0) + (IsAutomationTimerActive ? 1 : 0);
    public int MemoryGuardThreshold
    {
        get => _memoryGuardThreshold;
        set
        {
            var clamped = Math.Clamp(value, 60, 98);
            if (_memoryGuardThreshold == clamped) return;
            _memoryGuardThreshold = clamped;
            Runtime.Journal.SetSetting("memory-guard-threshold", clamped.ToString());
            Notify();
        }
    }

    public void UpdateDashboardScore(DiagnosticReport report)
    {
        var scoreFact = report.Facts.FirstOrDefault(f => f.Name == "HyperBoost Score");
        if (scoreFact is not null && scoreFact.Availability != "Unavailable" && scoreFact.Value.Contains('/'))
        {
            _liveScoreDisplay = scoreFact.Value.Split('/')[0].Trim();
            _liveScoreSubtitle = scoreFact.Availability;
            DashboardScoreDiagnostic = null;
            Notify(nameof(LiveScoreDisplay));
            Notify(nameof(LiveScoreSubtitle));
            Notify(nameof(DashboardScoreDiagnostic));
        }
    }

    internal void ApplyDashboardScoreFailure(Exception ex)
    {
        _liveScoreDisplay = Localization["Unavailable"];
        _liveScoreSubtitle = Localization["Limited"];
        DashboardScoreDiagnostic = ReportExport.Redact($"HBX-SCORE-FAIL: {ex.GetType().Name}: {ex.Message}");
        System.Diagnostics.Trace.TraceWarning($"[HyperBoostX] Dashboard score measurement failed: {DashboardScoreDiagnostic}");
        if (string.IsNullOrWhiteSpace(Detail)) Detail = DashboardScoreDiagnostic;
        Notify(nameof(LiveScoreDisplay));
        Notify(nameof(LiveScoreSubtitle));
        Notify(nameof(DashboardScoreDiagnostic));
    }
    public string LiveNetwork
    {
        get
        {
            if(_liveSample is not {} sample)return Localization["Sampling"];
            var rate=sample.ReceivedBytesPerSecond is {} rx&&sample.SentBytesPerSecond is {} tx
                ?$"↓ {rx/1024:F1} KiB/s · ↑ {tx/1024:F1} KiB/s"
                :null;
            var availability=Localization[AvailabilityKey(sample.NetworkAvailability)];
            return rate is null?availability:sample.NetworkAvailability==MeasurementAvailability.Limited?$"{rate} · {availability}":rate;
        }
    }
    public string LiveUptime=>_liveSample is {} s?TimeSpan.FromMilliseconds(s.UptimeMilliseconds).ToString(@"d\.hh\:mm\:ss"):Localization["Unavailable"];
    public string UptimeText=>$"{Localization["Uptime"]}: {LiveUptime}";
    public string TelemetryStatus
    {
        get
        {
            if(_telemetryError is not null)return $"{Localization["Limited"]}: {ReportExport.Redact(_telemetryError)}";
            if(_liveSample is not {} sample)return Localization["Sampling"];
            var network=Localization["Network"]+": "+Localization[AvailabilityKey(sample.NetworkAvailability)];
            if(sample.NetworkFailureCount>0)network+=$" ({sample.NetworkFailureCount})";
            var cpu=Localization["CPU"]+": "+Localization[AvailabilityKey(sample.CpuAvailability)];
            if(sample.CpuWin32Error is {} error)cpu+=$" (Win32 {error})";
            return $"{sample.ObservedAt.ToLocalTime():HH:mm:ss} · {network} · {cpu}";
        }
    }
    private static string AvailabilityKey(MeasurementAvailability availability)=>availability switch
    {
        MeasurementAvailability.Available=>"Available",
        MeasurementAvailability.Limited=>"Limited",
        MeasurementAvailability.Unavailable=>"Unavailable",
        _=>"Sampling"
    };
    public PointCollection CpuChart {get;private set;}=[];
    public PointCollection RamChart {get;private set;}=[];
    public PointCollection GpuChart {get;private set;}=[];
    public bool HasCpuSamples=>_cpuPoints.Count>1;
    public bool HasRamSamples=>_ramPoints.Count>1;
    public bool HasGpuSamples=>_gpuPoints.Count>1;
    public bool MemoryGuardEnabled
    {
        get=>_memoryGuard;
        set
        {
            Runtime.Journal.SetSetting("memory-guard",value.ToString());
            _memoryGuard=value;
            Notify();
            if(value)EnsurePollingLoopStarted();
            else if(!LivePollingEnabled)StopTelemetry();
        }
    }
    public void StartTelemetry()
    {
        _memoryGuard=bool.TryParse(Runtime.Journal.GetSetting("memory-guard"),out var enabled)&&enabled;Notify(nameof(MemoryGuardEnabled));
        _livePollingEnabled=bool.TryParse(Runtime.Journal.GetSetting("live-polling-enabled"),out var live)&&live;Notify(nameof(LivePollingEnabled));
        if(int.TryParse(Runtime.Journal.GetSetting("memory-guard-threshold","90"),out var threshold))_memoryGuardThreshold=Math.Clamp(threshold,60,98);Notify(nameof(MemoryGuardThreshold));
        // Lightweight single snapshot at startup; ZERO background polling timer unless user opts into LivePollingEnabled or MemoryGuardEnabled!
        ObserveBackgroundTask(SampleOnceAsync(CancellationToken.None),"InitialTelemetrySnapshot");
        if(_livePollingEnabled || _memoryGuard) EnsurePollingLoopStarted();
    }
    private void EnsurePollingLoopStarted()
    {
        if(_telemetryStop!=null)return;
        _telemetryStop=new CancellationTokenSource();
        ObserveBackgroundTask(PollTelemetry(_telemetryStop.Token),"TelemetryPolling");
        Notify(nameof(ActiveBackgroundTimerCount));
    }
    private static readonly string[] AllTelemetryPropertyNames =
    [
        nameof(LiveCpu), nameof(CpuLoadPercent),
        nameof(LiveMemory), nameof(RamLoadPercent),
        nameof(LiveGpuValue), nameof(LiveGpuDetail), nameof(GpuLoadPercent),
        nameof(LiveVramDisplay), nameof(VramLoadPercent), nameof(LiveVramCaption),
        nameof(LiveGpuTempDisplay), nameof(GpuTempPercent), nameof(LiveGpuTempCaption),
        nameof(LiveCpuTempDisplay), nameof(CpuTempPercent), nameof(LiveCpuTempCaption),
        nameof(LiveStorageUsedDisplay), nameof(StorageUsedPercent),
        nameof(LiveNetwork), nameof(LiveLatencyDisplay), nameof(NetworkActivityPercent),
        nameof(LiveUptime), nameof(UptimeText), nameof(TelemetryStatus),
        nameof(CpuChart), nameof(RamChart), nameof(GpuChart),
        nameof(HasCpuSamples), nameof(HasRamSamples), nameof(HasGpuSamples)
    ];

    private async Task RefreshGpuAndThermalAsync(CancellationToken token)
    {
        var gpuTask = QueryBestGpuSensorAsync(token);
        var thermalTask = CpuTemperatureProvider.ReadAsync(token);
        await Task.WhenAll(gpuTask, thermalTask);

        _liveGpu = gpuTask.Result;
        _liveCpuTemp = thermalTask.Result;
        if (_liveGpu?.UtilizationPercent is { } gpuPct)
        {
            _gpuPoints.Enqueue(gpuPct);
            while (_gpuPoints.Count > 60) _gpuPoints.Dequeue();
            GpuChart = new PointCollection(_gpuPoints.Select((v, i) => new Point(i * 5, 100 - v)));
        }
    }

    private async Task<GpuSensorReading?> QueryBestGpuSensorAsync(CancellationToken token)
    {
        try
        {
            var nvml = await _nvmlProvider.QueryAsync(token);
            if (nvml.Status == CapabilityStatus.EmbeddedSdkReady && nvml.Data is { Count: > 0 } nvmlGpus)
            {
                var g0 = nvmlGpus[0];
                return new GpuSensorReading(
                    g0.Name,
                    "NVIDIA",
                    g0.GpuUtilizationPercent,
                    g0.MemoryUsedBytes.HasValue ? g0.MemoryUsedBytes.Value / 1048576d : null,
                    g0.MemoryTotalBytes.HasValue ? g0.MemoryTotalBytes.Value / 1048576d : null,
                    g0.GraphicsClockMhz,
                    g0.TemperatureCelsius,
                    g0.DriverVersion,
                    "NVML (nvml.dll)",
                    true,
                    "Live native NVML telemetry");
            }
        }
        catch (OperationCanceledException) { throw; }
        catch { }

        try
        {
            var smi = await GpuTelemetryProvider.ReadNvidiaSensorsAsync(token);
            if (smi.Count > 0) return smi[0];
        }
        catch (OperationCanceledException) { throw; }
        catch { }

        try
        {
            return await GpuTelemetryProvider.ReadWindowsPdhDxgiGpuAsync(token);
        }
        catch (OperationCanceledException) { throw; }
        catch { return null; }
    }

    private void NotifyAllTelemetry()
    {
        foreach (var name in AllTelemetryPropertyNames) Notify(name);
    }

    public async Task SampleOnceAsync(CancellationToken token)
    {
        try
        {
            var sampleTask = Task.Run(_telemetry.Sample, token);
            var hwTask = RefreshGpuAndThermalAsync(token);
            await Task.WhenAll(sampleTask, hwTask);

            var sample = sampleTask.Result;
            if (sample.CpuPercent is null)
            {
                await Task.Delay(250, token);
                sample = await Task.Run(_telemetry.Sample, token);
            }

            _liveSample = sample;
            _telemetryError = null;
            if (sample.CpuPercent is { } cpu) { _cpuPoints.Enqueue(cpu); while (_cpuPoints.Count > 60) _cpuPoints.Dequeue(); CpuChart = new PointCollection(_cpuPoints.Select((v, i) => new Point(i * 5, 100 - v))); }
            _ramPoints.Enqueue(sample.MemoryPercent); while (_ramPoints.Count > 60) _ramPoints.Dequeue(); RamChart = new PointCollection(_ramPoints.Select((v, i) => new Point(i * 5, 100 - v)));
            UpdateSystemDriveSnapshot();
            NotifyAllTelemetry();
        }
        catch (OperationCanceledException) { }
        catch (Exception ex) { _telemetryError = ex.Message; Notify(nameof(TelemetryStatus)); }
    }
    private async Task PollTelemetry(CancellationToken token)
    {
        try
        {
            using var timer = new PeriodicTimer(TimeSpan.FromSeconds(5)); var ticks = 0;
            while (await timer.WaitForNextTickAsync(token))
            {
                if ((!IsDashboard || !LivePollingEnabled) && !MemoryGuardEnabled) { _telemetry.ResetBaseline(); continue; }
                try
                {
                    var sample = await Task.Run(_telemetry.Sample, token); _liveSample = sample; _telemetryError = null;
                    if (sample.CpuPercent is { } cpu) { _cpuPoints.Enqueue(cpu); while (_cpuPoints.Count > 60) _cpuPoints.Dequeue(); CpuChart = new PointCollection(_cpuPoints.Select((v, i) => new Point(i * 5, 100 - v))); }
                    _ramPoints.Enqueue(sample.MemoryPercent); while (_ramPoints.Count > 60) _ramPoints.Dequeue(); RamChart = new PointCollection(_ramPoints.Select((v, i) => new Point(i * 5, 100 - v)));
                    if (IsDashboard && LivePollingEnabled)
                        await RefreshGpuAndThermalAsync(token);
                    if (MemoryGuardEnabled && sample.MemoryPercent >= _memoryGuardThreshold && DateTimeOffset.UtcNow - _lastMemoryNotice > TimeSpan.FromMinutes(_memoryGuardCooldownMinutes))
                    {
                        var alertText = $"{DateTimeOffset.Now:g} · RAM {sample.MemoryPercent:F1}% (>= {_memoryGuardThreshold}%). Save work and inspect Processes. No RAM purge or process termination performed.";
                        Status = "Memory Guard: " + alertText; _lastMemoryNotice = DateTimeOffset.UtcNow;
                        await Task.Run(() => Runtime.Documents.Update("memory-guard-alerts", new List<string>(), items => items.Append(alertText).TakeLast(100).ToList()), token);
                        RefreshMemoryAlerts();
                    }
                    UpdateSystemDriveSnapshot();
                    if (++ticks % 15 == 0) await Task.Run(() => Runtime.Documents.Update("telemetry", new List<TelemetrySample>(), items => items.Append(sample).TakeLast(600).ToList()), token);
                    NotifyAllTelemetry();
                }
                catch (OperationCanceledException) when (token.IsCancellationRequested) { break; }
                catch (Exception e) { _telemetryError = ReportExport.Redact(e.Message); Notify(nameof(TelemetryStatus)); }
            }
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { }
    }
    public void StopTelemetry()
    {
        _telemetryStop?.Cancel();_telemetryStop?.Dispose();_telemetryStop=null;
        _automationTimer?.Stop();_automationEvalCts?.Cancel();
        _gameWatchCts?.Cancel();_gameWatchCts?.Dispose();_gameWatchCts=null;
        Notify(nameof(IsAutomationTimerActive));
        Notify(nameof(ActiveBackgroundTimerCount));
    }
}
