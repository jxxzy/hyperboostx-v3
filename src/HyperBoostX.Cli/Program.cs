using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using HyperBoostX.Core;
using HyperBoostX.Windows;

try
{
    var arguments=args.ToList();string? root=null;var idx=arguments.IndexOf("--data-dir");
    if(idx>=0){if(idx+1>=arguments.Count)throw new ArgumentException("Missing data directory.");root=arguments[idx+1];arguments.RemoveRange(idx,2);}
    var requireSigned=arguments.Remove("--require-signed");
    if(requireSigned&&(arguments.Count==0||arguments[0]!="verify-signed"))
    {
        var selfPath=Environment.ProcessPath??Path.Combine(AppContext.BaseDirectory,"hbx.exe");
        var selfTrust=ReleasePackageInspection.VerifyAuthenticode(selfPath);
        if(!selfTrust.Trusted)
        {
            Console.Error.WriteLine($"HBX-REQUIRE-SIGNED-FAILED: Refusing execution because '{Path.GetFileName(selfPath)}' failed Authenticode verification ({selfTrust.Detail}).");
            return 2;
        }
    }
    if(arguments.Count==0||arguments[0] is "help" or "--help")
    {
        Console.WriteLine("""
            HyperBoostX v3 native CLI & recovery tool
            hbx scan [Center]                  Read-only center scan (default: Smart Scan)
            hbx smart-scan [Scope]             Scoped Smart Scan (Full|Quick|Gaming|Hardware|Privacy|Drivers|Storage|Network)
            hbx health                         Read-only dashboard + PDH telemetry
            hbx telemetry                      Two live samples of CPU/RAM/network
            hbx pdh                            Native Windows PDH CPU/DPC/ISR/Disk/Memory/Pagefile counters
            hbx sensors                        Native LibreHardwareMonitorLib (MPL-2.0) hardware sensor snapshot
            hbx nvml                           Native dynamic NVIDIA NVML telemetry (nvml.dll; zero bundled drivers)
            hbx adlx                           Native dynamic AMD ADLX telemetry (amdadlx64.dll; zero bundled drivers)
            hbx etw-check                      Native TraceEvent Microsoft-Windows-DXGI ETW + PresentMonAPI2 probe
            hbx frame-timing [--capture]       Native DXGI ETW / DWM compositor frame timing & FPS capture
            hbx media-capture <outDir>         Native Win32/WGC primary screen frame capture (explicit consent; zero GPL)
            hbx streaming                      Native Creator Studio readiness (WGC, NVENC/AMF/QSV, LGPL check, profiles)
            hbx audio-midi                     Native NAudio (MIT) WASAPI, ASIO, and MIDI device enumeration
            hbx dj-analyze <audioFile>         Native DJ Studio BPM, musical key, waveform & beat-grid analysis
            hbx daw-vst3                       Native DAW Lite read-only VST3 bundle discovery (never executes plugins)
            hbx benchmark-repeat [cpu|memory]  Repeatable multi-run benchmark with Mean, Median, P95, P99, StdDev
            hbx blockers                       Two-gate release evaluation & structured external blocker ledger
            hbx process-tree                   Native Win32_Process parent-child process tree & protected markers
            hbx storage-analyze <dir> [filter] Native folder space breakdown & local filename search (read-only)
            hbx ping <host>                    Six ICMP probes; saves a local report
            hbx traceroute <host> [maxHops]    Native bounded ICMP TTL traceroute (max 16 hops)
            hbx tcp-probe <host> <port>        Native bounded TCP port reachability & RTT probe
            hbx wifi                           Native Win32 wlanapi.dll Wi-Fi SSID & signal telemetry
            hbx dns-benchmark [host]           Read-only UDP/53 DNS benchmark (Cloudflare/Google/Quad9/System)
            hbx creator                        Native OBS/Streamlabs/NVENC/AMF/QSV/WASAPI/ASIO/ConsentStore readiness
            hbx drivers                        Native Win32_PnPSignedDriver health audit
            hbx devices                        Native Win32_PnPEntity device manager summary
            hbx services                       Native Win32_Service + dependency inventory
            hbx tasks                          Native Task Scheduler 2.0 COM inventory + triggers
            hbx updates                        Native WUA + QFE + WSUS + pending-restart diagnostics
            hbx repair                         Native CBS.log correlation + 48h System Event Log diagnostics
            hbx vendors                        Native 8-vendor hardware suite inventory (cooling protected)
            hbx trust-audit                    Native Authenticode, SBOM, SQLite integrity, 108 actions & 21 tools audit
            hbx cpu-turbo-pdh                  Live per-core PDH English counters (perf %, effective MHz, parking)
            hbx local-ai-probe                 Probe local loopback AI servers (Ollama/LM Studio/llama.cpp)
            hbx updates-structured             Structured WUA COM + QFE KB inventory & channel metadata
            hbx repair-diagnose                CBS.log [SR] tail + 48h System error repair diagnosis plan
            hbx advanced-tweaks                Analyze all registered tweaks with live compatibility checks
            hbx capability-matrix              Live host CapabilityRouter posture & provider kind summary
            hbx broker-list                    List closed AllowlistedCommandBroker fixed operations
            hbx verify-signed [dir] [--require-signed] Verify Authenticode signatures on HyperBoostX binaries (exit 2 if unsigned with --require-signed)
            hbx script list                    List all 61 allowlisted PowerShell 5.1 backend scripts
            hbx script verify                  Verify script backend SHA-256 manifest & reparse-point integrity
            hbx script run <id> [--target <t>] [--consent] [--param k=v] Run allowlisted script with typed parameters
            hbx benchmark cpu                  Three-second SHA-256 throughput test
            hbx benchmark memory               Two-second 32 MiB sequential memory copy test
            hbx benchmark stability            Bounded 16 MiB RAM pattern + SHA-256 compute consistency check
            hbx benchmark storage --yes        64 MiB scratch-file write/read test
            hbx actions                        Registered 108 typed ActionIds
            hbx registry                       Runtime feature and handoff inventory
            hbx reports                        Saved local reports (may contain private data)
            hbx games                          Local registered games
            hbx games-discover                 Read-only Steam/Epic/GOG/Rockstar/Xbox/FiveM/Roblox discovery
            hbx profiles                       Registered safe performance profiles
            hbx gaming-session                 Current gaming session state
            hbx gaming-restore --yes           Restore a pending gaming session
            hbx cleanup-scan                   Read-only old-temp candidate scan
            hbx history                        Recent changes (contains local state; do not share raw)
            hbx verify <change-id>             Read current state without changing it
            hbx rollback <change-id> --yes     Restore after drift validation
            hbx rollback-session <id> --yes    Roll back all recoverable changes in a batch session
            hbx backup                         Back up local SQLite database
            hbx self-check                     Check database and recovery state
            hbx report <output.json>           Export redacted Smart Scan report
            hbx export <Center> <output>       Export redacted center report (.json|.md|.csv|.html)
            Optional: --data-dir <path> selects an isolated application data directory.
            GUI and CLI share the same native Windows providers, Safety Guard, and recovery engine.
            """);return 0;
    }
    var runtime=new Runtime(root);using var cts=new CancellationTokenSource(TimeSpan.FromMinutes(3));
    Console.CancelKeyPress+=(_,e)=>{e.Cancel=true;cts.Cancel();};
    switch(arguments[0])
    {
        case "scan":
            var report=await runtime.Diagnostics.ScanAsync(arguments.Count>1?arguments[1]:"Smart Scan",cts.Token);
            runtime.Journal.SaveReport(report);Console.WriteLine(Json.Write(report));break;
        case "smart-scan":
            var smart=await runtime.Diagnostics.ScanSmartAsync(arguments.Count>1?arguments[1]:"Full",cts.Token);
            runtime.Journal.SaveReport(smart);Console.WriteLine(Json.Write(smart));break;
        case "health":
            var dash=await RouteDiagnostics.ScanDashboardAsync(runtime,cts.Token);
            runtime.Journal.SaveReport(dash);Console.WriteLine(Json.Write(dash));break;
        case "pdh":
            var pdh=await NativePerformanceProviders.SamplePdhTelemetryAsync(cts.Token);
            runtime.Journal.SaveReport(pdh);Console.WriteLine(Json.Write(pdh));break;
        case "sensors":
            var sens=await new HardwareSensorProvider().SampleAsync(cts.Token);
            Console.WriteLine(Json.Write(sens));break;
        case "nvml":
            var nvml=await new NvidiaNvmlProvider().QueryAsync(cts.Token);
            Console.WriteLine(Json.Write(nvml));break;
        case "adlx":
            var adlx=await new AmdAdlxProvider().QueryAsync(cts.Token);
            Console.WriteLine(Json.Write(adlx));break;
        case "etw-check":
            var etw=await new EtwTraceProvider().ProbeDxgiEtwAsync(cts.Token);
            Console.WriteLine(Json.Write(etw));break;
        case "frame-timing":
            if(arguments.Contains("--capture"))
            {
                var pidArg=0;var pidIdx=arguments.IndexOf("--pid");
                if(pidIdx>=0&&pidIdx+1<arguments.Count) int.TryParse(arguments[pidIdx+1],out pidArg);
                var sec=1.5;var secIdx=arguments.IndexOf("--seconds");
                if(secIdx>=0&&secIdx+1<arguments.Count) double.TryParse(arguments[secIdx+1],System.Globalization.NumberStyles.Float,System.Globalization.CultureInfo.InvariantCulture,out sec);
                var cap=await new FrameTimingProvider().CaptureBestAvailableAsync(pidArg,pidArg>0?$"PID-{pidArg}":"DesktopCompositor",TimeSpan.FromSeconds(Math.Clamp(sec,0.5,30)),null,cts.Token);
                Console.WriteLine(Json.Write(cap));
            }
            else
            {
                var ft=await RouteDiagnostics.ScanFpsFrameTimeAsync(cts.Token);
                runtime.Journal.SaveReport(ft);Console.WriteLine(Json.Write(ft));
            }
            break;
        case "media-capture" when arguments.Count>=2:
            var capImg=await new MediaCaptureProvider().CapturePrimaryScreenAsync(arguments[1],cts.Token);
            Console.WriteLine(Json.Write(capImg));break;
        case "streaming":
            var str=await new StreamingProvider(runtime.Documents).InspectReadinessAsync(cts.Token);
            Console.WriteLine(Json.Write(str));break;
        case "audio-midi":
            var am=await new AudioMidiProvider().EnumerateAsync(cts.Token);
            Console.WriteLine(Json.Write(am));break;
        case "dj-analyze" when arguments.Count>=2:
            using(var dj=new DjPlaybackProvider(runtime.Documents)){Console.WriteLine(Json.Write(dj.AnalyzeAudioFile(arguments[1])));}break;
        case "daw-vst3":
            Console.WriteLine(Json.Write(DawLiteEngine.DiscoverVst3PluginsReadOnly()));break;
        case "benchmark-repeat":
            var benchProv=new NativeBenchmarkProvider();
            var benchKind=arguments.Count>1?arguments[1]:"cpu";
            var bRes=string.Equals(benchKind,"memory",StringComparison.OrdinalIgnoreCase)
                ?await benchProv.RunRepeatableMemoryAsync(3,cts.Token)
                :await benchProv.RunRepeatableCpuAsync(3,cts.Token);
            Console.WriteLine(Json.Write(bRes));break;
        case "blockers":
            var eval=ReleaseGateCatalog.Evaluate(true,true,true,true,true,true);
            Console.WriteLine(Json.Write(eval));break;
        case "process-tree":
            var ptree=await NativeProcessInspector.ScanProcessTreeAsync(cts.Token);
            runtime.Journal.SaveReport(ptree);Console.WriteLine(Json.Write(ptree));break;
        case "storage-analyze" when arguments.Count>=2:
            var saRes=await NativeStorageAnalyzer.AnalyzeFolderAsync(arguments[1],arguments.Count>2?arguments[2]:null,cts.Token);
            var saReport=NativeStorageAnalyzer.ToReport(saRes);
            runtime.Journal.SaveReport(saReport);Console.WriteLine(Json.Write(saReport));break;
        case "traceroute" when arguments.Count>=2:
            var hops=arguments.Count>2&&int.TryParse(arguments[2],out var h)?h:10;
            var tr=await NativeNetworkSuite.TraceRouteAsync(arguments[1].Trim(),hops,cts.Token);
            runtime.Journal.SaveReport(tr);Console.WriteLine(Json.Write(tr));break;
        case "tcp-probe" when arguments.Count==3&&int.TryParse(arguments[2],out var tcpPort):
            var tcp=await NativeNetworkSuite.ProbeTcpPortAsync(arguments[1].Trim(),tcpPort,cts.Token);
            runtime.Journal.SaveReport(tcp);Console.WriteLine(Json.Write(tcp));break;
        case "wifi":
            var wifiRep=new DiagnosticReport("Native Wi-Fi",DateTimeOffset.UtcNow,NativeNetworkSuite.ReadWifiStatus(),[]);
            runtime.Journal.SaveReport(wifiRep);Console.WriteLine(Json.Write(wifiRep));break;
        case "creator":
            var streamRep=await RouteDiagnostics.ScanStreamingCenterAsync(cts.Token);
            var audioRep=await RouteDiagnostics.ScanAudioDjAsync(cts.Token);
            var webRep=await RouteDiagnostics.ScanWebcamDiagnosticsAsync(cts.Token);
            var combinedCreator=new DiagnosticReport("Creator Readiness",DateTimeOffset.UtcNow,streamRep.Facts.Concat(audioRep.Facts).Concat(webRep.Facts).ToArray(),[]);
            runtime.Journal.SaveReport(combinedCreator);Console.WriteLine(Json.Write(combinedCreator));break;
        case "drivers":
            var drv=await AdvancedDiagnostics.ScanDriverHealthAsync(cts.Token);runtime.Journal.SaveReport(drv);Console.WriteLine(Json.Write(drv));break;
        case "devices":
            var dev=await AdvancedDiagnostics.ScanDeviceManagerAsync(cts.Token);runtime.Journal.SaveReport(dev);Console.WriteLine(Json.Write(dev));break;
        case "services":
            Console.WriteLine(Json.Write(SystemManagementProviders.ListServicesDetailed(cts.Token)));break;
        case "tasks":
            Console.WriteLine(Json.Write(SystemManagementProviders.ListScheduledTasksDetailed(cts.Token)));break;
        case "updates":
            var upd=await AdvancedDiagnostics.ScanWindowsUpdateHistoryAsync(cts.Token);runtime.Journal.SaveReport(upd);Console.WriteLine(Json.Write(upd));break;
        case "repair":
            var rep=await SystemManagementProviders.ScanSystemIntegrityAndEventsAsync(cts.Token);runtime.Journal.SaveReport(rep);Console.WriteLine(Json.Write(rep));break;
        case "vendors":
            var ven=await VendorSoftwareDetection.ScanHardwareVendorsAsync(cts.Token);runtime.Journal.SaveReport(ven);Console.WriteLine(Json.Write(ven));break;
        case "trust-audit":
            var trust=await SystemManagementProviders.RunUnifiedTrustAuditAsync(runtime,cts.Token);runtime.Journal.SaveReport(trust);Console.WriteLine(Json.Write(trust));break;
        case "cpu-turbo-pdh":
            Console.WriteLine(Json.Write(await CpuTurboTelemetryProvider.SamplePerCoreAsync(cts.Token)));break;
        case "local-ai-probe":
            using(var http=BoundedHttp.CreateClient()){Console.WriteLine(Json.Write(await LocalAiGatewayProvider.ProbeLocalServersAsync(http,cts.Token)));}break;
        case "updates-structured":
            Console.WriteLine(Json.Write(await WindowsOperations.ReadStructuredUpdateInventoryAsync(cts.Token)));break;
        case "repair-diagnose":
            var diagPlan=await SystemManagementProviders.RunRepairDiagnosticPlanAsync(cts.Token);
            runtime.Journal.SaveReport(diagPlan.Report);
            Console.WriteLine(Json.Write(new{diagPlan.Summary,diagPlan.RecommendedSteps,Facts=diagPlan.Report.Facts.Count}));break;
        case "advanced-tweaks":
            Console.WriteLine(Json.Write(await SystemManagementProviders.AnalyzeAdvancedTweaksAsync(runtime,cts.Token)));break;
        case "capability-matrix":
            Console.WriteLine(Json.Write(runtime.Engine.Actions.Select(a=>new{a.Id,a.Center,a.RequiresElevation,a.Scope}).ToArray()));break;
        case "broker-list":
            Console.WriteLine(Json.Write(AllowlistedCommandBroker.Operations));break;
        case "verify-signed":
            var targetDir=arguments.Count>1?Path.GetFullPath(arguments[1]):AppContext.BaseDirectory;
            string[] ownedNames=["HyperBoostX.exe","HyperBoostX.dll","HyperBoostX.Core.dll","HyperBoostX.Windows.dll","HyperBoostX.Worker.exe","HyperBoostX.Worker.dll","hbx.exe","hbx.dll"];
            var checkedFiles=File.Exists(targetDir)
                ?new[]{targetDir}
                :ownedNames.Select(n=>Path.Combine(targetDir,n)).Where(File.Exists).ToArray();
            var rows=new List<object>();
            var allTrusted=checkedFiles.Length>0;
            foreach(var fp in checkedFiles)
            {
                var sig=ReleasePackageInspection.VerifyAuthenticode(fp);
                var sha=Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(fp)));
                string? subject=null;string? notAfter=null;bool expired=false;
                try
                {
                    using var cert=X509CertificateLoader.LoadCertificateFromFile(fp);
                    subject=cert.Subject;
                    notAfter=cert.NotAfter.ToUniversalTime().ToString("O");
                    expired=cert.NotAfter.ToUniversalTime()<DateTime.UtcNow;
                }
                catch(CryptographicException){}
                var valid=sig.Trusted&&!expired;
                if(!valid)allTrusted=false;
                rows.Add(new{File=Path.GetFileName(fp),Sha256=sha,Trusted=valid,Detail=expired?"Certificate expired":sig.Detail,Subject=subject,NotAfterUtc=notAfter});
            }
            Console.WriteLine(Json.Write(new{Target=targetDir,RequireSigned=requireSigned,AllSigned=allTrusted,CheckedCount=rows.Count,Binaries=rows}));
            if(requireSigned&&!allTrusted)return 2;
            break;
        case "script" when arguments.Count>=2&&arguments[1]=="list":
            Console.WriteLine(Json.Write(ScriptAllowlistCatalog.All));break;
        case "script" when arguments.Count>=2&&arguments[1]=="verify":
            var scriptValid=runtime.Scripts.ValidateManifestIntegrity(out var scriptIssues);
            Console.WriteLine(Json.Write(new{Valid=scriptValid,ScriptsRoot=runtime.Scripts.ScriptsRoot,ManifestPath=runtime.Scripts.ManifestPath,Count=ScriptAllowlistCatalog.All.Count,Issues=scriptIssues}));
            return scriptValid?0:2;
        case "script" when arguments.Count>=3&&arguments[1]=="run":
            var sAction=arguments[2];
            string sTarget="";
            var sConsent=false;
            var sParams=new Dictionary<string,string>(StringComparer.Ordinal);
            for(var i=3;i<arguments.Count;i++)
            {
                if(arguments[i]=="--consent")sConsent=true;
                else if(arguments[i]=="--target"&&i+1<arguments.Count)sTarget=arguments[++i];
                else if(arguments[i]=="--param"&&i+1<arguments.Count)
                {
                    var kv=arguments[++i];
                    var eq=kv.IndexOf('=');
                    if(eq<=0)throw new ArgumentException($"Invalid --param '{kv}'. Expected key=value.");
                    sParams[kv[..eq]]=kv[(eq+1)..];
                }
                else throw new ArgumentException($"Unsupported script run argument: {arguments[i]}");
            }
            var sRes=await runtime.Scripts.ExecuteAsync(new ScriptExecutionRequest(sAction,sTarget,sParams,sConsent),cts.Token);
            Console.WriteLine(Json.Write(sRes));
            return sRes.Success?0:Math.Max(1,(int)sRes.ExitCode);
        case "actions":Console.WriteLine(Json.Write(runtime.Engine.Actions));break;
        case "registry":Console.WriteLine(Json.Write(new{SchemaVersion=1,ActionRegistryVersion=1,Actions=runtime.Engine.Actions,DiagnosticCenters=Diagnostics.Centers,Handoffs=Diagnostics.Centers.Append("Repair").Select(c=>new{Center=c,Tools=Handoffs.For(c)}),ExternalTools=ExternalToolRegistry.IntegrationContracts()}));break;
        case "history":Console.WriteLine(Json.Write(runtime.Journal.History()));break;
        case "reports":Console.WriteLine(Json.Write(runtime.Journal.Reports()));break;
        case "games":Console.WriteLine(Json.Write(runtime.Games.List()));break;
        case "games-discover":
            var (_,discoveryReport)=await GameDiscovery.DiscoverAsync(cts.Token);runtime.Journal.SaveReport(discoveryReport);Console.WriteLine(Json.Write(discoveryReport));break;
        case "profiles":Console.WriteLine(Json.Write(runtime.Profiles.All()));break;
        case "gaming-session":Console.WriteLine(Json.Write(runtime.GamingSessions.Current));break;
        case "gaming-restore" when arguments.Count==2&&arguments[1]=="--yes":
            var restored=await runtime.GamingSessions.RestoreAsync(true,cts.Token);Console.WriteLine(Json.Write(restored));return restored.Status=="Restored"?0:2;
        case "cleanup-scan":Console.WriteLine(Json.Write(runtime.Cleanup.Scan(cts.Token)));break;
        case "telemetry":
            var telemetry=new Telemetry();telemetry.Sample();await Task.Delay(1000,cts.Token);Console.WriteLine(Json.Write(telemetry.Sample()));break;
        case "benchmark" when arguments.Count==2&&arguments[1]=="cpu":
            var cpu=await LocalBenchmarks.CpuAsync(cts.Token);runtime.Journal.SaveReport(cpu);Console.WriteLine(Json.Write(cpu));break;
        case "benchmark" when arguments.Count==2&&arguments[1]=="memory":
            var mem=await LocalBenchmarks.MemoryAsync(cts.Token);runtime.Journal.SaveReport(mem);Console.WriteLine(Json.Write(mem));break;
        case "benchmark" when arguments.Count==2&&arguments[1]=="stability":
            var stab=await NativePerformanceProviders.RunBoundedStabilityCheckAsync(cts.Token);runtime.Journal.SaveReport(stab);Console.WriteLine(Json.Write(stab));break;
        case "benchmark" when arguments.Count==3&&arguments[1]=="storage"&&arguments[2]=="--yes":
            var disk=await LocalBenchmarks.StorageAsync(runtime.Journal.Root,cts.Token);runtime.Journal.SaveReport(disk);Console.WriteLine(Json.Write(disk));break;
        case "ping" when arguments.Count==2:
            var ping=await Diagnostics.PingAsync(arguments[1].Trim(),cts.Token);runtime.Journal.SaveReport(ping);Console.WriteLine(Json.Write(ping));break;
        case "dns-benchmark":
            var dnsBench=await DnsBenchmark.RunAsync(arguments.Count>1?arguments[1].Trim():"example.com",cts.Token);runtime.Journal.SaveReport(dnsBench);Console.WriteLine(Json.Write(dnsBench));break;
        case "verify" when arguments.Count==2:Console.WriteLine(Json.Write(await runtime.Engine.VerifyAsync(arguments[1],cts.Token)));break;
        case "rollback" when arguments.Count==3&&arguments[2]=="--yes":
            var result=await runtime.Engine.RollbackAsync(arguments[1],true,cts.Token);Console.WriteLine(Json.Write(result));return result.Status=="RolledBack"?0:2;
        case "rollback-session" when arguments.Count==3&&arguments[2]=="--yes":
            var batchRollback=await runtime.Engine.RollbackSessionAsync(arguments[1],true,cts.Token);Console.WriteLine(Json.Write(batchRollback));return batchRollback.Failed==0&&batchRollback.Conflicts==0?0:2;
        case "backup":runtime.Journal.Backup();Console.WriteLine("Database backup completed.");break;
        case "self-check":Console.WriteLine(Json.Write(new{Database="Integrity checked",Recovery=runtime.Journal.RecoveryNotice,Changes=runtime.Journal.History().Count,Pending=runtime.Journal.History().Count(c=>c.NeedsRecovery),Actions=runtime.Engine.Actions.Count,ExternalTools=ExternalToolRegistry.Definitions.Count,MutationPolicy=Runtime.EnvironmentBlock()??"Registered changes allowed with preview and consent",Release="Development; Stable gates pending"}));break;
        case "report" when arguments.Count==2:
            var r=await runtime.Diagnostics.ScanAsync("Smart Scan",cts.Token);await File.WriteAllTextAsync(arguments[1],Json.Write(ReportExport.Sanitize(r)),new UTF8Encoding(false),cts.Token);Console.WriteLine("Redacted report saved.");break;
        case "export" when arguments.Count==3:
            var expRep=await runtime.Diagnostics.ScanAsync(arguments[1],cts.Token);
            var ext=Path.GetExtension(arguments[2]).ToLowerInvariant();
            var content=ext switch{".md"=>ReportExport.Markdown(expRep),".csv"=>ReportExport.Csv(expRep),".html"=>ReportExport.Html(expRep),_=>Json.Write(ReportExport.Sanitize(expRep))};
            await File.WriteAllTextAsync(arguments[2],content,new UTF8Encoding(false),cts.Token);Console.WriteLine("Redacted report exported.");break;
        default:throw new ArgumentException("Unsupported command or missing arguments. Run hbx --help.");
    }
    return 0;
}
catch(Exception e){Console.Error.WriteLine(ReportExport.Redact(e.Message));return 1;}
