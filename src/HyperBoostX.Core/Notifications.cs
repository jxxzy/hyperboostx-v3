using System.Net;
using System.Text;
using System.Text.RegularExpressions;

namespace HyperBoostX.Core;

public sealed record IntegrationSecrets(string NvidiaApiKey="",string DiscordWebhook="");
public sealed record NotificationRateLimit(DateTimeOffset LastAttempt);
public sealed record NotificationEvent(DateTimeOffset CreatedAt,string Category,string Code,string Delivery,string Id="",bool IsRead=false,string EventKey="",string Severity="Info",string Detail="",DateTimeOffset? SnoozedUntilUtc=null);
public sealed record NotificationRule(string Metric,int ThresholdPercent,int CooldownMinutes,bool Enabled,DateTimeOffset UpdatedUtc);
public sealed class Notifications(DocumentStore store,HttpClient http)
{
    private static readonly TimeSpan MinimumAttemptInterval=TimeSpan.FromMinutes(1);
    public static readonly IReadOnlyList<string> Severities=["All","Info","Warning","Error","Critical"];
    public static readonly IReadOnlyList<string> ValidRuleMetrics=["CPU","RAM","GPU","Temp","Disk"];
    private readonly SemaphoreSlim _gate=new(1,1);
    public bool Enabled=>store.Read("notification-settings",false);
    public void SetEnabled(bool value)=>store.Update("notification-settings",false,_=>value);
    public IReadOnlyList<NotificationRule> Rules=>store.Read("notification-rules",new List<NotificationRule>()).OrderBy(r=>r.Metric,StringComparer.OrdinalIgnoreCase).ToArray();
    public NotificationRule UpsertRule(string metric,int thresholdPercent,int cooldownMinutes,bool enabled)
    {
        var canon=ValidRuleMetrics.FirstOrDefault(m=>string.Equals(m,metric?.Trim(),StringComparison.OrdinalIgnoreCase))
            ??throw new HbxException($"HBX-NOTIFY-RULE-0001: Metric must be one of: {string.Join(", ",ValidRuleMetrics)}.");
        if(thresholdPercent is <50 or >99)throw new HbxException("HBX-NOTIFY-RULE-0002: Threshold must be between 50 and 99.");
        if(cooldownMinutes is <1 or >60)throw new HbxException("HBX-NOTIFY-RULE-0003: Cooldown must be between 1 and 60 minutes.");
        var rule=new NotificationRule(canon,thresholdPercent,cooldownMinutes,enabled,DateTimeOffset.UtcNow);
        store.Update("notification-rules",new List<NotificationRule>(),items=>
        {
            var idx=items.FindIndex(r=>string.Equals(r.Metric,canon,StringComparison.OrdinalIgnoreCase));
            if(idx>=0)items[idx]=rule;else items.Add(rule);
            return items;
        });
        return rule;
    }
    public bool RemoveRule(string metric)
    {
        var removed=false;
        store.Update("notification-rules",new List<NotificationRule>(),items=>
        {
            var idx=items.FindIndex(r=>string.Equals(r.Metric,metric?.Trim(),StringComparison.OrdinalIgnoreCase));
            if(idx<0)return items;
            items.RemoveAt(idx);removed=true;return items;
        });
        return removed;
    }
    public bool SnoozeNotification(string id,int minutes)
    {
        if(!Guid.TryParseExact(id,"N",out _))throw new HbxException("HBX-NOTIFY-0002: Invalid notification ID.");
        var bounded=Math.Clamp(minutes,1,1440);
        var changed=false;
        var until=DateTimeOffset.UtcNow.AddMinutes(bounded);
        store.Update("notifications",new List<NotificationEvent>(),items=>
        {
            var idx=items.FindIndex(item=>item.Id==id);
            if(idx<0)return items;
            items[idx]=items[idx] with{IsRead=true,SnoozedUntilUtc=until};
            changed=true;return items;
        });
        return changed;
    }
    public IReadOnlyList<NotificationEvent> History
    {
        get
        {
            var items=store.Read("notifications",new List<NotificationEvent>());
            var normalized=items.Select(item=>item with
            {
                Id=string.IsNullOrEmpty(item.Id)?Guid.NewGuid().ToString("N"):item.Id,
                Severity=NormalizeSeverity(item.Severity),
                Detail=BoundDetail(item.Detail)
            }).ToList();
            if(!items.SequenceEqual(normalized))items=store.Update("notifications",new List<NotificationEvent>(),_=>normalized);
            return items.AsEnumerable().Reverse().ToArray();
        }
    }
    public IReadOnlyList<object> RedactedHistory=>History.Select(item=>new
    {
        item.CreatedAt,item.Category,item.Code,item.Delivery,item.IsRead,item.Severity,
        Detail=ReportExport.Redact(item.Detail)
    }).Cast<object>().ToArray();
    public bool MarkRead(string id) => SetRead(id, true);

    public bool SetRead(string id, bool isRead)
    {
        if(!Guid.TryParseExact(id,"N",out _))throw new HbxException("HBX-NOTIFY-0002: Invalid notification ID.");
        var changed=false;
        store.Update("notifications",new List<NotificationEvent>(),items=>
        {
            var index=items.FindIndex(item=>item.Id==id);
            if(index<0||items[index].IsRead==isRead)return items;
            items[index]=items[index] with{IsRead=isRead};changed=true;return items;
        });
        return changed;
    }
    public int MarkAllRead()
    {
        var count=0;
        store.Update("notifications",new List<NotificationEvent>(),items=>items.Select(item=>
        {
            if(item.IsRead)return item;
            count++;return item with{Id=string.IsNullOrEmpty(item.Id)?Guid.NewGuid().ToString("N"):item.Id,IsRead=true};
        }).ToList());
        return count;
    }
    public int ClearReadNotifications()
    {
        var removed=0;
        store.Update("notifications",new List<NotificationEvent>(),items=>
        {
            var kept=items.Where(item=>!item.IsRead).ToList();
            removed=items.Count-kept.Count;
            return kept;
        });
        return removed;
    }
    public int EvaluateAlertRules(double? cpuPercent,double ramPercent,double? gpuTempC=null,double? diskUsedPercent=null)
    {
        var triggered=0;
        var now=DateTimeOffset.UtcNow;
        var history=History;
        foreach(var rule in Rules.Where(r=>r.Enabled))
        {
            double? observed=rule.Metric.ToUpperInvariant() switch
            {
                "CPU"=>cpuPercent,
                "RAM"=>ramPercent,
                "GPU"=>gpuTempC,
                "TEMP"=>gpuTempC,
                "DISK"=>diskUsedPercent,
                _=>null
            };
            if(observed is not {} val||!double.IsFinite(val)||val<rule.ThresholdPercent)continue;
            var recent=history.Any(h=>string.Equals(h.Code,$"HBX-RULE-{rule.Metric.ToUpperInvariant()}",StringComparison.OrdinalIgnoreCase)
                &&(h.SnoozedUntilUtc is {} snooze&&snooze>now||(now-h.CreatedAt).TotalMinutes<rule.CooldownMinutes));
            if(recent)continue;
            var sev=val>=95?"Critical":"Warning";
            var key=$"rule-{rule.Metric.ToLowerInvariant()}-{now:yyyyMMddHHmm}";
            if(RecordDedupedLocal("AlertRule",$"HBX-RULE-{rule.Metric.ToUpperInvariant()}",key,sev,$"{rule.Metric} measured {val:F1}% >= rule threshold {rule.ThresholdPercent}% (cooldown {rule.CooldownMinutes}m)."))
                triggered++;
        }
        return triggered;
    }
    public static Uri ValidateWebhook(string text)
    {
        if(!Uri.TryCreate(text,UriKind.Absolute,out var uri)||uri.Scheme!="https"||!uri.IsDefaultPort||uri.Host!="discord.com"||uri.UserInfo!=""||uri.Query!=""||uri.Fragment!=""||
            !Regex.IsMatch(uri.AbsolutePath,@"^/api(?:/v\d+)?/webhooks/\d+/[A-Za-z0-9_-]+$"))throw new HbxException("HBX-NOTIFY-0001: Enter an HTTPS Discord webhook URL on discord.com.");
        return uri;
    }
    public bool RecordDedupedLocal(string category,string code,string eventKey,string severity="Info",string detail="")
    {
        if(string.IsNullOrWhiteSpace(eventKey))throw new HbxException("HBX-NOTIFY-0003: Event deduplication key is required.");
        category=Regex.Replace(category,@"[^A-Za-z0-9 ._-]","");code=Regex.Replace(code,@"[^A-Za-z0-9._-]","");
        category=category[..Math.Min(category.Length,60)];code=code[..Math.Min(code.Length,80)];
        var key=eventKey.Trim()[..Math.Min(eventKey.Trim().Length,120)];
        var added=false;
        store.Update("notifications",new List<NotificationEvent>(),items=>
        {
            if(items.Any(item=>string.Equals(item.EventKey,key,StringComparison.Ordinal)))return items;
            added=true;
            return items.Append(new(DateTimeOffset.UtcNow,category,code,"Local only — deduplicated",Guid.NewGuid().ToString("N"),false,key,NormalizeSeverity(severity),BoundDetail(detail))).TakeLast(200).ToList();
        });
        return added;
    }
    private void Record(string category,string code,string delivery,string? severity=null,string detail="")=>store.Update("notifications",new List<NotificationEvent>(),items=>items.Append(new(DateTimeOffset.UtcNow,category,code,delivery,Guid.NewGuid().ToString("N"),false,"",NormalizeSeverity(severity??InferSeverity(category,delivery)),BoundDetail(detail))).TakeLast(200).ToList());
    public async Task<string> ReportAsync(string category,string code,bool test,CancellationToken token,string severity="Info",string detail="")
    {
        // Only bounded category/code metadata is transmitted. Never send exception text or system reports.
        category=Regex.Replace(category,@"[^A-Za-z0-9 ._-]","");code=Regex.Replace(code,@"[^A-Za-z0-9._-]","");
        category=category[..Math.Min(category.Length,60)];code=code[..Math.Min(code.Length,80)];
        severity=NormalizeSeverity(severity);
        if(!Enabled){Record(category,code,"Local only — disabled",severity,detail);return "Local only — disabled";}
        await _gate.WaitAsync(token);
        try
        {
            var secret=store.Read("integration-secrets",new IntegrationSecrets()).DiscordWebhook;
            var uri=ValidateWebhook(secret);
            var now=DateTimeOffset.UtcNow;
            var reserved=false;
            store.Update("notification-rate-limit",new NotificationRateLimit(DateTimeOffset.MinValue),previous=>
            {
                if(now-previous.LastAttempt<MinimumAttemptInterval)return previous;
                reserved=true;
                return new NotificationRateLimit(now);
            });
            if(!reserved){Record(category,code,"Local only — rate limited","Warning",detail);return "Local only — rate limited (60 seconds)";}
            var payload=Json.Write(new{content=$"HyperBoostX v3 {(test?"connection test":"notification")}\nCategory: {category}\nCode: {code}\nTime: {DateTimeOffset.UtcNow:O}",allowed_mentions=new{parse=Array.Empty<string>()}});
            for(var attempt=0;attempt<3;attempt++)
            {
                using var request=new HttpRequestMessage(HttpMethod.Post,uri){Content=new StringContent(payload,Encoding.UTF8,"application/json")};
                using var response=await http.SendAsync(request,HttpCompletionOption.ResponseHeadersRead,token);
                if(response.IsSuccessStatusCode){Record(category,code,"Delivered",severity,detail);return "Delivered";}
                if((response.StatusCode==HttpStatusCode.TooManyRequests||(int)response.StatusCode>=500)&&attempt<2)
                {
                    var seconds=response.Headers.RetryAfter?.Delta?.TotalSeconds??Math.Pow(2,attempt+1);
                    if(seconds>30){Record(category,code,"Local only — provider rate limited","Warning",detail);return "Local only — provider rate limited";}
                    await Task.Delay(TimeSpan.FromSeconds(Math.Clamp(seconds,1,30)),token);continue;
                }
                var status=$"Local fallback — HTTP {(int)response.StatusCode}";Record(category,code,status,"Warning",detail);return status;
            }
            Record(category,code,"Local fallback — retry limit","Warning",detail);return "Local fallback — retry limit";
        }
        catch(OperationCanceledException)when(token.IsCancellationRequested){Record(category,code,"Local fallback — canceled","Warning",detail);throw;}
        catch(HbxException e)
        {
            var errorCode=Regex.Match(e.Message,@"HBX-[A-Z]+-\d+").Value;
            var status=errorCode.Length>0?$"Local fallback — {errorCode}":"Local fallback — invalid configuration";
            Record(category,code,status,"Warning",detail);return status;
        }
        catch(HttpRequestException e)
        {
            var status=e.StatusCode is {} responseCode
                ?$"Local fallback — HTTP {(int)responseCode}"
                :$"Local fallback — connection error ({e.GetType().Name})";
            Record(category,code,status,"Warning",detail);return status;
        }
        catch(OperationCanceledException)
        {
            Record(category,code,"Local fallback — request timed out","Warning",detail);return "Local fallback — request timed out";
        }
        finally{_gate.Release();}
    }
    private static string NormalizeSeverity(string? severity)=>Severities.Contains(severity,StringComparer.OrdinalIgnoreCase)&&!string.Equals(severity,"All",StringComparison.OrdinalIgnoreCase)
        ?Severities.First(value=>string.Equals(value,severity,StringComparison.OrdinalIgnoreCase)):"Info";
    private static string InferSeverity(string category,string delivery)=>category.Contains("Failure",StringComparison.OrdinalIgnoreCase)||delivery.Contains("error",StringComparison.OrdinalIgnoreCase)?"Error":delivery.Contains("fallback",StringComparison.OrdinalIgnoreCase)||delivery.Contains("limited",StringComparison.OrdinalIgnoreCase)?"Warning":"Info";
    private static string BoundDetail(string? detail)
    {
        var redacted=ReportExport.Redact(detail??string.Empty);
        return redacted[..Math.Min(redacted.Length,512)];
    }
}
