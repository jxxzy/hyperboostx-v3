using System.Windows;
using System.Windows.Media;
using HyperBoostX.Core;
using HyperBoostX.Windows;

namespace HyperBoostX.App;

public sealed partial class ShellViewModel
{
    private readonly Telemetry _telemetry=new();
    private readonly Queue<double> _cpuPoints=new();
    private readonly Queue<double> _ramPoints=new();
    private readonly Queue<double> _gpuPoints=new();
    private CancellationTokenSource? _telemetryStop;
    private TelemetrySample? _liveSample;
    private string? _telemetryError;
    private DateTimeOffset _lastMemoryNotice;
    private bool _memoryGuard;
    private int _memoryGuardThreshold = 90;
    private int _memoryGuardCooldownMinutes = 5;
    private GpuSensorReading? _liveGpu;
    private string _liveScoreDisplay = "N/A";
    private string _liveScoreSubtitle = "";
    public bool IsSmartMemoryGuard => Title == "Smart Memory Guard";
    public System.Collections.ObjectModel.ObservableCollection<string> MemoryPressureAlerts { get; } = [];
    public System.Windows.Input.ICommand ScanHighMemoryProcessesCommand { get; private set; } = null!;
    public System.Windows.Input.ICommand ClearMemoryAlertsCommand { get; private set; } = null!;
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
        RefreshMemoryAlerts();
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
    }
    private void RefreshMemoryAlerts()
    {
        MemoryPressureAlerts.Clear();
        foreach (var entry in Runtime.Documents.Read("memory-guard-alerts", new List<string>()).AsEnumerable().Reverse())
            MemoryPressureAlerts.Add(entry);
    }
    public string LiveCpu=>_liveSample?.CpuPercent is {} cpu?$"{cpu:F1}%":Localization[_liveSample?.CpuAvailability==MeasurementAvailability.Unavailable?"Unavailable":"Sampling"];
    public string LiveMemory=>_liveSample is {} s?$"{(s.TotalMemory-s.AvailableMemory)/1073741824d:F1} / {s.TotalMemory/1073741824d:F1} GiB ({s.MemoryPercent:F1}%)":Localization["Unavailable"];
    public string LiveGpuValue => _liveGpu is { Available: true } g
        ? (g.UtilizationPercent is {} u ? $"{u:F0}%" : Localization["Available"])
        : Localization["Unavailable"];
    public string LiveGpuDetail => _liveGpu is { Available: true } g
        ? $"{(g.VramUsedMiB is {} used && g.VramTotalMiB is {} tot ? $"{used:F0}/{tot:F0} MiB" : "VRAM N/A")} · {(g.TemperatureC is {} t ? $"{t:F0}°C" : "Temp N/A")} · {g.Provider}"
        : Localization["NoValidatedProvider"];
    public string LiveScoreDisplay => _liveScoreDisplay;
    public string LiveScoreSubtitle => string.IsNullOrEmpty(_liveScoreSubtitle) ? Localization["NotScored"] : _liveScoreSubtitle;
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
            Notify(nameof(LiveScoreDisplay));
            Notify(nameof(LiveScoreSubtitle));
        }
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
    public bool MemoryGuardEnabled{get=>_memoryGuard;set{Runtime.Journal.SetSetting("memory-guard",value.ToString());_memoryGuard=value;Notify();}}
    public void StartTelemetry()
    {
        if(_telemetryStop!=null)return;
        _memoryGuard=bool.TryParse(Runtime.Journal.GetSetting("memory-guard"),out var enabled)&&enabled;Notify(nameof(MemoryGuardEnabled));
        if(int.TryParse(Runtime.Journal.GetSetting("memory-guard-threshold","90"),out var threshold))_memoryGuardThreshold=Math.Clamp(threshold,60,98);Notify(nameof(MemoryGuardThreshold));
        _telemetryStop=new CancellationTokenSource();_ = PollTelemetry(_telemetryStop.Token);
    }
    private async Task PollTelemetry(CancellationToken token)
    {
        try
        {
            using var timer=new PeriodicTimer(TimeSpan.FromSeconds(2));var ticks=0;
            while(await timer.WaitForNextTickAsync(token))
            {
                if(!IsDashboard&&!MemoryGuardEnabled){_telemetry.ResetBaseline();continue;}
                try
                {
                    var sample=await Task.Run(_telemetry.Sample,token);_liveSample=sample;_telemetryError=null;
                    if(sample.CpuPercent is {} cpu){_cpuPoints.Enqueue(cpu);while(_cpuPoints.Count>60)_cpuPoints.Dequeue();CpuChart=new PointCollection(_cpuPoints.Select((v,i)=>new Point(i*5,100-v)));}
                    _ramPoints.Enqueue(sample.MemoryPercent);while(_ramPoints.Count>60)_ramPoints.Dequeue();RamChart=new PointCollection(_ramPoints.Select((v,i)=>new Point(i*5,100-v)));
                    if(IsDashboard && ticks % 4 == 0)
                    {
                        var nvml = await new NvidiaNvmlProvider().QueryAsync(token);
                        if (nvml.Status == CapabilityStatus.EmbeddedSdkReady && nvml.Data is { Count: > 0 } nvmlGpus)
                        {
                            var g0 = nvmlGpus[0];
                            _liveGpu = new GpuSensorReading(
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
                        else
                        {
                            var gpus = await GpuTelemetryProvider.ReadNvidiaSensorsAsync(token);
                            _liveGpu = gpus.FirstOrDefault();
                        }
                        if (_liveGpu?.UtilizationPercent is {} gpuPct)
                        {
                            _gpuPoints.Enqueue(gpuPct);
                            while (_gpuPoints.Count > 60) _gpuPoints.Dequeue();
                            GpuChart = new PointCollection(_gpuPoints.Select((v, i) => new Point(i * 5, 100 - v)));
                        }
                    }
                    if(MemoryGuardEnabled&&sample.MemoryPercent>=_memoryGuardThreshold&&DateTimeOffset.UtcNow-_lastMemoryNotice>TimeSpan.FromMinutes(_memoryGuardCooldownMinutes))
                    {
                        var alertText=$"{DateTimeOffset.Now:g} · RAM {sample.MemoryPercent:F1}% (>= {_memoryGuardThreshold}%). Save work and inspect Processes. No RAM purge or process termination performed.";
                        Status="Memory Guard: "+alertText;_lastMemoryNotice=DateTimeOffset.UtcNow;
                        await Task.Run(()=>Runtime.Documents.Update("memory-guard-alerts",new List<string>(),items=>items.Append(alertText).TakeLast(100).ToList()),token);
                        RefreshMemoryAlerts();
                    }
                    if(++ticks%15==0)await Task.Run(()=>Runtime.Documents.Update("telemetry",new List<TelemetrySample>(),items=>items.Append(sample).TakeLast(600).ToList()),token);
                    foreach(var name in new[]{nameof(LiveCpu),nameof(LiveMemory),nameof(LiveGpuValue),nameof(LiveGpuDetail),nameof(LiveNetwork),nameof(LiveUptime),nameof(TelemetryStatus),nameof(CpuChart),nameof(HasCpuSamples)})Notify(name);
                }
                catch(OperationCanceledException)when(token.IsCancellationRequested){break;}
                catch(Exception e){_telemetryError=ReportExport.Redact(e.Message);Notify(nameof(TelemetryStatus));}
            }
        }
        catch(OperationCanceledException)when(token.IsCancellationRequested){}
    }
    public void StopTelemetry(){_telemetryStop?.Cancel();_telemetryStop?.Dispose();_telemetryStop=null;}
}
