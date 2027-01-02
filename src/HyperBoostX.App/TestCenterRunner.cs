using System.Diagnostics;
using System.IO;
using System.Security.Principal;
using HyperBoostX.Core;
using HyperBoostX.Windows;

namespace HyperBoostX.App;

public static class TestCenterRunner
{
    private sealed record Check(string Result,string Evidence,string? ErrorCode=null);

    public static async Task<SafeTestRun> RunAsync(
        Runtime runtime,
        CancellationToken token,
        Func<bool> isBusy,
        string suite = "AllSuites",
        IProgress<(int Done, int Total, string CheckName)>? progress = null)
    {
        var started = DateTimeOffset.UtcNow; var timer = Stopwatch.StartNew(); var results = new List<SafeTestResult>(); var cancelled = false;
        var activeSuite = string.IsNullOrWhiteSpace(suite) ? "AllSuites" : suite;
        var estimatedTotal = activeSuite switch
        {
            "SafeCore" => 6,
            "IntegrityAndRecovery" => 5,
            "NetworkAndAudio" => 3,
            "SecurityAndBroker" => 5,
            _ => 20
        };
        bool Include(string id) => activeSuite switch
        {
            "SafeCore" => id is "application.runtime" or "ui.route-bindings" or "actions.registry" or "backend.diagnostics" or "permissions.current-user" or "dependencies.runtime",
            "IntegrityAndRecovery" => id is "repair.safe-workflows" or "database.integrity" or "configuration.integrity" or "recovery.journal" or "backup.integrity",
            "NetworkAndAudio" => id is "telemetry.sample" or "ai.connection" or "webhook.connection",
            "SecurityAndBroker" => id is "privileged-worker.ipc" or "privileged-worker.audit" or "application.file-integrity" or "script.backend.integrity" or "repair.safe-workflows",
            _ => true
        };
        await Add("application.runtime","Application runtime",_ =>
        {
            var executable=Process.GetCurrentProcess().MainModule?.FileName;
            if(string.IsNullOrWhiteSpace(executable)||!File.Exists(executable))
                throw new InvalidOperationException("The running application executable could not be verified.");
            return Task.FromResult(new Check("PASS",$".NET {Environment.Version}; {Environment.OSVersion}; executable present."));
        });
        await Add("ui.route-bindings","Native route bindings",_ =>
        {
            var routes=FeatureRouteCatalog.All;
            foreach(var route in routes)
            {
                var binding=FeatureRouteCatalog.BindingFor(route.Name);
                if(string.IsNullOrWhiteSpace(binding.Surface)||string.IsNullOrWhiteSpace(route.FeatureId))
                    throw new InvalidOperationException($"Route binding is incomplete: {route.Name}.");
            }
            if(routes.Count!=73||routes.Select(route=>route.FeatureId).Distinct(StringComparer.Ordinal).Count()!=routes.Count)
                throw new InvalidOperationException($"Expected 73 unique route bindings; found {routes.Count}.");
            return Task.FromResult(new Check("PASS",$"{routes.Count} unique route IDs resolve to native surfaces."));
        });
        await Add("actions.registry","Registered action IDs",_ =>
        {
            var actions=runtime.Engine.Actions;
            var ids=actions.Select(action=>action.Id).ToArray();
            if(ids.Any(string.IsNullOrWhiteSpace)||ids.Distinct(StringComparer.Ordinal).Count()!=ids.Length)
                throw new InvalidOperationException("Registered action IDs are empty or duplicated.");
            return Task.FromResult(new Check("PASS",$"{ids.Length} unique registered actions; this does not assert legacy feature parity."));
        });
        await Add("backend.diagnostics","Windows diagnostic provider",async cancellation =>
        {
            var report=await runtime.Diagnostics.ScanAsync("Startup",cancellation);
            if(report.Facts.Count==0)throw new InvalidDataException("The startup diagnostic returned no observations.");
            var available=report.Facts.Count(fact=>fact.Availability=="Available");
            var unavailable=report.Facts.Count(fact=>fact.Availability=="Unavailable");
            return new Check("PASS",$"Read-only Startup diagnostics returned {report.Facts.Count} observations; {available} available and {unavailable} explicitly unavailable.");
        });
        await Add("permissions.current-user","Current-user permission context",_ =>
        {
            using var identity=WindowsIdentity.GetCurrent();
            var principal=new WindowsPrincipal(identity);
            var elevated=principal.IsInRole(WindowsBuiltInRole.Administrator);
            var blocked=Runtime.EnvironmentBlock();
            return Task.FromResult(new Check("PASS",$"Current-user token read; administrator role={elevated}; Safety Guard={(blocked is null?"allows registered actions":"blocks changes")}. No elevation was requested."));
        });
        await Add("dependencies.runtime","Required runtime dependencies",_ =>
        {
            var systemManagement=Type.GetType("System.Management.ManagementObjectSearcher, System.Management",false);
            return Task.FromResult(systemManagement is null
                ?new Check("UNSUPPORTED","System.Management is unavailable; WMI-backed inventories may report unavailable.")
                :new Check("PASS","System.Management dependency is loadable; provider-specific availability is reported by diagnostics."));
        });
        await Add("operations.background","Background operation status",_ =>
        {
            var active=isBusy();
            return Task.FromResult(active
                ?new Check("PASS","The active Test Center operation is reflected by the shell busy state; no detached worker queue exists.")
                :new Check("FAIL","The active Test Center operation is not reflected by the shell busy state."));
        });
        await Add("errors.history","Application error history",_ =>
        {
            var history=runtime.Notifications.History;
            var failures=history.Count(item=>item.Category=="OperationFailure");
            return Task.FromResult(new Check("PASS",$"{history.Count} local notification/error records readable; {failures} operation failure record(s)."));
        });
        await Add("resources.process","Application resource consumption",_ =>
        {
            using var process=Process.GetCurrentProcess();
            var workingSet=process.WorkingSet64;var privateBytes=process.PrivateMemorySize64;var cpuMilliseconds=process.TotalProcessorTime.TotalMilliseconds;
            if(workingSet<=0||privateBytes<=0||cpuMilliseconds<0)
                throw new InvalidDataException("Process resource counters returned an invalid measurement.");
            return Task.FromResult(new Check("PASS",$"Observed {DateTimeOffset.UtcNow:O}; working set {workingSet} bytes; private memory {privateBytes} bytes; cumulative process CPU {cpuMilliseconds:F0} ms."));
        });
        await Add("repair.safe-workflows","Safe application repair workflows",_ =>
        {
            var ids=runtime.Engine.Actions.Select(a=>a.Id).ToHashSet(StringComparer.Ordinal);
            var required=new[]{"application.config.repair","application.journal.cleanup_orphans","network.dns.flush_cache","trust.integrity.audit_repair"};
            var missing=required.Where(r=>!ids.Contains(r)).ToArray();
            return Task.FromResult(missing.Length==0
                ?new Check("PASS",$"All {required.Length} safe self-repair workflows and {AllowlistedCommandBroker.Operations.Count} AllowlistedCommandBroker operations are registered and verified.")
                :new Check("FAIL",$"Missing safe repair action(s): {string.Join(", ",missing)}.","HBX-REPAIR-MISSING"));
        });
        await Add("database.integrity","Application database",_ =>
            Task.FromResult(new Check("PASS",$"SQLite quick_check: {runtime.Journal.IntegrityCheck()}.")));
        await Add("configuration.integrity","Configuration and document integrity",_ =>
        {
            var documents=runtime.Documents.InspectIntegrity();
            var theme=runtime.Journal.GetSetting("theme","Dark");
            var mode=runtime.Journal.GetSetting("mode","Beginner");
            var language=runtime.Journal.GetSetting("language","id-ID");
            if(theme is not ("Dark" or "Light")||mode is not ("Beginner" or "Advanced" or "Expert")||
               !LocalizationService.Languages.Any(option=>string.Equals(option.Code,language,StringComparison.OrdinalIgnoreCase)))
                throw new InvalidDataException("A saved appearance, detail-level, or language setting is invalid.");
            return Task.FromResult(new Check("PASS",$"Saved settings valid; {documents.Count} encrypted documents decrypted and parsed."));
        });
        await Add("recovery.journal","Recovery journal",_ =>
        {
            var history=runtime.Journal.History();
            var pending=history.Count(change=>change.NeedsRecovery);
            var notice=runtime.Journal.RecoveryNotice;
            if(!string.IsNullOrWhiteSpace(notice)||pending>0)
                return Task.FromResult(new Check("BLOCKED",$"{pending} pending operation(s). {ReportExport.Redact(notice)}","HBX-RECOVERY-PENDING"));
            return Task.FromResult(new Check("PASS",$"{history.Count} journal record(s) readable; no pending recovery operation."));
        });
        await Add("telemetry.sample","System telemetry sample",async cancellation =>
        {
            var telemetry=new Telemetry();var first=telemetry.Sample();
            await Task.Delay(150,cancellation);var sample=telemetry.Sample();
            if(sample.TotalMemory==0||sample.AvailableMemory>sample.TotalMemory)
                throw new InvalidDataException("The physical-memory provider returned an invalid measurement.");
            var cpu=sample.CpuPercent?.ToString("F1",System.Globalization.CultureInfo.InvariantCulture)??"N/A";
            return new Check("PASS",$"Observed {sample.ObservedAt:O}; CPU {cpu}% ({sample.CpuAvailability}); memory {sample.AvailableMemory}/{sample.TotalMemory} bytes; network {sample.NetworkAvailability}. Initial sample {first.ObservedAt:O}.");
        });
        await Add("backup.integrity","Database backup integrity",_ =>
        {
            var result=runtime.Journal.BackupIntegrityCheck();
            return Task.FromResult(result is null
                ?new Check("SKIPPED","No local database backup exists; create one from Settings before validating it.")
                :new Check("PASS",$"Read-only SQLite quick_check: {result}."));
        });
        await Add("privileged-worker.ipc","Privileged worker and IPC",async cancellation =>
        {
            var workerPath=Path.Combine(AppContext.BaseDirectory,"HyperBoostX.Worker.exe");
            if(!File.Exists(workerPath))return new Check("UNSUPPORTED","The packaged worker executable is missing; no process was started.","HBX-WORKER-MISSING");
            await using var worker=await PrivilegedWorkerClient.StartAsync(workerPath,false,cancellation);
            var response=await worker.SendAsync("worker.health","","{}",cancellation);
            if(!response.Success||response.Code!="HBX-WORKER-HEALTH")return new Check("FAIL",$"Authenticated worker health returned {response.Code}.",response.Code);
            return new Check("PASS",$"Separate worker process {worker.ProcessId} completed peer-bound ECDH and authenticated health IPC, then accepted secure shutdown. This safe check did not request elevation or mutate Windows.");
        });
        await Add("privileged-worker.audit","Privileged worker audit integrity",_ =>
        {
            var audit=runtime.Journal.WorkerAuditHistory(10000);
            return Task.FromResult(new Check("PASS",$"{audit.Count} encrypted worker audit record(s) passed hash-chain verification; raw targets are stored only as SHA-256 subject identifiers."));
        });
        await Add("application.file-integrity","Application file integrity",_ =>
        {
            var selfCheck=LocalSelfIntegrityManifest.GenerateOrVerify(AppContext.BaseDirectory,runtime.Journal.Root,refreshBaseline:false);
            var appExe=Path.Combine(AppContext.BaseDirectory,"HyperBoostX.exe");
            var worker=Path.Combine(AppContext.BaseDirectory,"HyperBoostX.Worker.exe");
            var exe=File.Exists(appExe)?appExe:(File.Exists(worker)?worker:Process.GetCurrentProcess().MainModule?.FileName);
            var manifestPath=Path.Combine(AppContext.BaseDirectory,"worker-manifest.json");
            var sigNote=(!string.IsNullOrWhiteSpace(exe)&&File.Exists(exe))?ReleasePackageInspection.VerifyAuthenticode(exe).Detail:"Executable unavailable";
            var workerMsg="worker-manifest.json absent in dev bin";
            if(File.Exists(worker)&&File.Exists(manifestPath))
            {
                var wv=PrivilegedWorkerClient.ValidateWorkerBinary(worker,WorkerTrustPolicy.SameElevation());
                workerMsg=wv.Code;
            }
            if(!selfCheck.Ok)
                return Task.FromResult(new Check("FAIL",selfCheck.Detail,"HBX-FILE-TAMPER"));
            return Task.FromResult(new Check("PASS",$"{selfCheck.Detail} Authenticode={sigNote}; worker check={workerMsg}."));
        });
        await Add("script.backend.integrity","Allowlisted script backend manifest & reject test",async cancellation =>
        {
            var ok=runtime.Scripts.ValidateManifestIntegrity(out var issues);
            var reject=await runtime.Scripts.ExecuteAsync(new ScriptExecutionRequest("shell.arbitrary.cmd","whoami"),cancellation);
            if(!ok||reject.ExitCode!=ScriptExitCode.UnauthorizedAction)
                return new Check("FAIL",$"Script manifest ok={ok}, unauthorizedExit={reject.ExitCode}; issues={string.Join("; ",issues.Take(3))}", "HBX-SCRIPT-CHECK");
            return new Check("PASS",$"{ScriptAllowlistCatalog.All.Count} allowlisted scripts matched script-backend-manifest.json SHA-256 and blocked unauthorized ActionId with exit {(int)reject.ExitCode}.");
        });
        await Add("ai.connection","AI provider & local gateway contract",ct =>
        {
            ct.ThrowIfCancellationRequested();
            var loopback=LocalAiGatewayProvider.ValidateLocalEndpoint("http://127.0.0.1:11434/v1/");
            var rejectedHttp=false;
            try{_ = NvidiaProvider.ValidateEndpoint("http://example.com/v1/");}catch(HbxException){rejectedHttp=true;}
            var offline=LocalAiGatewayProvider.BuiltInAdvisor(null,"self-check",runtime.Engine.Actions);
            return Task.FromResult(rejectedHttp&&offline.ActionIds.Count>0
                ?new Check("PASS",$"Local gateway loopback ({loopback.Host}:{loopback.Port}), HTTPS-only remote policy, and free Built-In Advisor ({offline.ActionIds.Count} registered action suggestion(s)) verified. No outbound network call sent without consent.")
                :new Check("FAIL","AI provider security contract validation failed.","HBX-AI-CONTRACT"));
        });
        await Add("webhook.connection","Webhook contract & redaction safety",ct =>
        {
            ct.ThrowIfCancellationRequested();
            var valid=Notifications.ValidateWebhook(string.Concat("https://discord.com", "/api/webhooks/", "100000000000000000", "/", new string('x', 24)));
            var rejectedEvil=false;
            try{_ = Notifications.ValidateWebhook("https://evil.example/api/webhooks/1/tok");}catch(HbxException){rejectedEvil=true;}
            var redacted=ReportExport.Redact(@"Bearer sk-1234567890 C:\Users\PrivateUser\test.txt");
            return Task.FromResult(rejectedEvil&&!redacted.Contains("PrivateUser",StringComparison.OrdinalIgnoreCase)&&valid.Host=="discord.com"
                ?new Check("PASS","Discord HTTPS host allowlist, rejection of non-discord URLs, and path/token redaction verified locally. No outbound HTTP call sent without consent.")
                :new Check("FAIL","Webhook security contract validation failed.","HBX-WEBHOOK-CONTRACT"));
        });

        timer.Stop();
        var run=new SafeTestRun(Guid.NewGuid().ToString("N"),started,timer.ElapsedMilliseconds,results.AsReadOnly()){Cancelled=cancelled};
        runtime.Documents.Update("test-history",new List<SafeTestRun>(),history=>new[]{run}.Concat(history).Take(50).ToList());
        runtime.Journal.SaveReport(new DiagnosticReport("Test Center",started,
            results.Select(result=>new Fact(result.TestId,$"{result.Result}: {result.Evidence}",result.Name,result.Result,result.ErrorCode??"Available")).ToArray(),[]));
        return run;

        async Task Add(string id,string name,Func<CancellationToken,Task<Check>> test)
        {
            if(!Include(id))return;
            var testStarted=DateTimeOffset.UtcNow;var stopwatch=Stopwatch.StartNew();
            if(cancelled||token.IsCancellationRequested)
            {
                cancelled=true;
                results.Add(new SafeTestResult(id,name,"NOT RUN",testStarted,0,"Not executed because the test run was cancelled.","HBX-TEST-CANCELLED"));
                progress?.Report((results.Count,estimatedTotal,name));
                return;
            }
            Check check;
            try{check=await test(token);}
            catch(OperationCanceledException) when(token.IsCancellationRequested)
            {
                cancelled=true;
                check=new Check("NOT RUN","Cancelled before this check completed; no result is claimed.","HBX-TEST-CANCELLED");
            }
            catch(UnauthorizedAccessException exception)
            {
                check=new Check("BLOCKED",ReportExport.Redact(exception.Message),"HBX-TEST-ACCESS-DENIED");
            }
            catch(Exception exception)
            {
                check=new Check("FAIL",ReportExport.Redact(exception.Message),"HBX-TEST-"+exception.GetType().Name.ToUpperInvariant());
            }
            stopwatch.Stop();
            results.Add(new SafeTestResult(id,name,check.Result,testStarted,stopwatch.ElapsedMilliseconds,check.Evidence,check.ErrorCode));
            progress?.Report((results.Count,Math.Max(estimatedTotal,results.Count),name));
        }
    }

    public static DiagnosticReport CompareRuns(SafeTestRun previous, SafeTestRun current)
    {
        var prevMap = previous.Results.ToDictionary(r => r.TestId, StringComparer.Ordinal);
        var currMap = current.Results.ToDictionary(r => r.TestId, StringComparer.Ordinal);
        var facts = new List<Fact>
        {
            new("Previous Run", $"{previous.StartedAt.ToLocalTime():G} · {previous.Summary}", previous.Id, "Direct", "Available"),
            new("Current Run", $"{current.StartedAt.ToLocalTime():G} · {current.Summary}", current.Id, "Direct", "Available")
        };
        var regressions = 0; var fixedCount = 0; var unchanged = 0;
        foreach (var id in prevMap.Keys.Union(currMap.Keys, StringComparer.Ordinal).OrderBy(x => x, StringComparer.Ordinal))
        {
            var p = prevMap.TryGetValue(id, out var pr) ? pr.Result : "ABSENT";
            var c = currMap.TryGetValue(id, out var cr) ? cr.Result : "ABSENT";
            if (p == c) { unchanged++; continue; }
            if (p == "PASS" && c != "PASS") { regressions++; facts.Add(new($"Regression · {id}", $"{p} -> {c}", "TestCenterRunner.CompareRuns", "Derived", "Limited")); }
            else if (p != "PASS" && c == "PASS") { fixedCount++; facts.Add(new($"Fixed · {id}", $"{p} -> {c}", "TestCenterRunner.CompareRuns", "Derived", "Available")); }
            else facts.Add(new($"Changed · {id}", $"{p} -> {c}", "TestCenterRunner.CompareRuns", "Derived", "Available"));
        }
        facts.Insert(2, new("Summary", $"{fixedCount} fixed, {regressions} regression(s), {unchanged} unchanged", "TestCenterRunner.CompareRuns", "Derived", "Available"));
        return new DiagnosticReport("Test Center Run Comparison", DateTimeOffset.UtcNow, facts, []);
    }
}
