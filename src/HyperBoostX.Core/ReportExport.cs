using System.Text.RegularExpressions;

namespace HyperBoostX.Core;

public static partial class ReportExport
{
    public static string Redact(string? text)
    {
        if(string.IsNullOrEmpty(text))return string.Empty;
        var profile=Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        if(!string.IsNullOrEmpty(profile))
        {
            text=text.Replace(profile,"[USERPROFILE]",StringComparison.OrdinalIgnoreCase);
            text=text.Replace(profile.Replace("\\","\\\\"),"[USERPROFILE]",StringComparison.OrdinalIgnoreCase);
        }
        text=UserPath().Replace(text,"[USERPROFILE]");
        text=DiscordWebhookUrl().Replace(text,"[DISCORD_WEBHOOK_REDACTED]");
        text=Authorization().Replace(text,"Authorization=[REDACTED]");
        text=Secrets().Replace(text,"$1=[REDACTED]");
        return Ipv4().Replace(text,"[IP]");
    }
    public static DiagnosticReport Sanitize(DiagnosticReport report)=>report with
    {
        Facts=report.Facts.Select(f=>f with{Name=Redact(f.Name),Value=Redact(f.Value),Source=Redact(f.Source)}).ToArray(),
        Findings=report.Findings.Select(f=>f with{Title=Redact(f.Title),Evidence=Redact(f.Evidence),Recommendation=Redact(f.Recommendation)}).ToArray()
    };
    public static string Markdown(DiagnosticReport report)
    {
        var r=Sanitize(report);return $"# HyperBoostX — {r.Center}\n\nObserved: {r.ObservedAt:O}\n\n"+string.Join("\n\n",r.Facts.Select(f=>$"**{Redact(f.Name)}**\n\n{Redact(f.Value)}\n\nSource: {Redact(f.Source)} · {Redact(f.Quality)} · {Redact(f.Availability)}"))+
            (r.Findings.Count==0?"":"\n\n## Findings\n\n"+string.Join("\n\n",r.Findings.Select(f=>$"**{Redact(f.Title)}**\n\n{Redact(f.Evidence)}\n\n{Redact(f.Recommendation)}\n\nConfidence: {Redact(f.Confidence)}")));
    }
    public static string Csv(DiagnosticReport report)
    {
        static string Cell(string? s)
        {
            var value=s ?? string.Empty;
            var trimmed=value.TrimStart();
            var prefix=trimmed.Length>0 && ("=+-@".Contains(trimmed[0]) || value[0] is '\t' or '\r' or '\n') ? "'" : string.Empty;
            return "\""+prefix+value.Replace("\"","\"\"")+"\"";
        }
        return "Name,Value,Source,Quality,Availability\r\n"+string.Join("\r\n",Sanitize(report).Facts.Select(f=>string.Join(",",new[]{f.Name,f.Value,f.Source,f.Quality,f.Availability}.Select(Cell))));
    }
    public static string Html(DiagnosticReport report)
    {
        var r=Sanitize(report);static string Encode(string? value)=>System.Net.WebUtility.HtmlEncode(value ?? string.Empty);
        return "<!doctype html><html lang=\"en\"><meta charset=\"utf-8\"><title>HyperBoostX report</title><style>body{font:16px system-ui;margin:40px;color:#172026}table{border-collapse:collapse;width:100%}th,td{padding:12px;text-align:left;border:1px solid #ccd4d6;white-space:pre-wrap;overflow-wrap:anywhere}h1{font-size:28px}</style><body>"+
            $"<h1>HyperBoostX — {Encode(r.Center)}</h1><p>Observed: {r.ObservedAt:O}</p><table><thead><tr><th>Observation</th><th>Value</th><th>Source</th><th>Quality / availability</th></tr></thead><tbody>"+
            string.Join("",r.Facts.Select(f=>$"<tr><td>{Encode(f.Name)}</td><td>{Encode(f.Value)}</td><td>{Encode(f.Source)}</td><td>{Encode(f.Quality)} / {Encode(f.Availability)}</td></tr>"))+"</tbody></table>"+
            string.Join("",r.Findings.Select(f=>$"<section><h2>{Encode(f.Title)}</h2><p>{Encode(f.Evidence)}</p><p>{Encode(f.Recommendation)}</p><p>{Encode(f.Confidence)}</p></section>"))+"</body></html>";
    }
    public static byte[] Pdf(DiagnosticReport report)
    {
        var r = Sanitize(report);
        static string PdfEscape(string? input)
        {
            var s = new string((input ?? "").Select(c => c is >= ' ' and <= '~' ? c : ' ').ToArray());
            return s.Replace("\\", "\\\\").Replace("(", "\\(").Replace(")", "\\)");
        }
        static IEnumerable<string> Wrap(string text, int maxCols)
        {
            var clean = string.IsNullOrWhiteSpace(text) ? "" : text.Replace("\r", " ").Replace("\n", " ");
            for (var i = 0; i < clean.Length; i += maxCols)
                yield return clean.Substring(i, Math.Min(maxCols, clean.Length - i));
        }

        var lines = new List<string>
        {
            $"HyperBoostX V3 - {r.Center}",
            $"Observed: {r.ObservedAt:O}",
            new string('-', 88)
        };
        foreach (var f in r.Facts.Take(300))
        {
            foreach (var l in Wrap($"{f.Name}: {f.Value} [{f.Source} | {f.Availability}]", 88))
                lines.Add(l);
        }
        if (r.Findings.Count > 0)
        {
            lines.Add(new string('-', 88));
            lines.Add("Findings:");
            foreach (var fd in r.Findings.Take(100))
                foreach (var l in Wrap($"* {fd.Title}: {fd.Evidence} -> {fd.Recommendation}", 88))
                    lines.Add(l);
        }

        const int linesPerPage = 48;
        var pages = new List<List<string>>();
        for (var i = 0; i < lines.Count; i += linesPerPage)
            pages.Add(lines.Skip(i).Take(linesPerPage).ToList());
        if (pages.Count == 0) pages.Add(["HyperBoostX V3 - Empty Report"]);

        var objects = new List<string>();
        // 1: Catalog, 2: Pages, 3: Helvetica, 4: Helvetica-Bold
        objects.Add("<< /Type /Catalog /Pages 2 0 R >>");
        var pageRefs = new List<string>();
        objects.Add(""); // placeholder for Pages
        objects.Add("<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica >>");
        objects.Add("<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica-Bold >>");

        foreach (var pageLines in pages)
        {
            var content = new System.Text.StringBuilder("BT\n/F2 12 Tf\n42 756 Td\n");
            for (var i = 0; i < pageLines.Count; i++)
            {
                if (i == 1) content.Append("/F1 9 Tf\n0 -16 Td\n");
                else if (i > 1) content.Append("0 -14 Td\n");
                content.Append('(').Append(PdfEscape(pageLines[i])).Append(") Tj\n");
            }
            content.Append("ET\n");
            var streamBytes = System.Text.Encoding.ASCII.GetBytes(content.ToString());
            var contentId = objects.Count + 1;
            objects.Add($"<< /Length {streamBytes.Length} >>\nstream\n{content}endstream");
            var pageId = objects.Count + 1;
            objects.Add($"<< /Type /Page /Parent 2 0 R /MediaBox [0 0 612 792] /Resources << /Font << /F1 3 0 R /F2 4 0 R >> >> /Contents {contentId} 0 R >>");
            pageRefs.Add($"{pageId} 0 R");
        }
        objects[1] = $"<< /Type /Pages /Kids [{string.Join(' ', pageRefs)}] /Count {pageRefs.Count} >>";

        var outSb = new System.Text.StringBuilder("%PDF-1.4\n");
        var offsets = new List<int> { 0 };
        for (var i = 0; i < objects.Count; i++)
        {
            offsets.Add(System.Text.Encoding.ASCII.GetByteCount(outSb.ToString()));
            outSb.Append($"{i + 1} 0 obj\n{objects[i]}\nendobj\n");
        }
        var xrefPos = System.Text.Encoding.ASCII.GetByteCount(outSb.ToString());
        outSb.Append($"xref\n0 {objects.Count + 1}\n0000000000 65535 f \n");
        for (var i = 1; i < offsets.Count; i++)
            outSb.Append($"{offsets[i]:D10} 00000 n \n");
        outSb.Append($"trailer\n<< /Size {objects.Count + 1} /Root 1 0 R >>\nstartxref\n{xrefPos}\n%%EOF\n");
        return System.Text.Encoding.ASCII.GetBytes(outSb.ToString());
    }
    public static DiagnosticReport Compare(DiagnosticReport baseline, DiagnosticReport current)
    {
        ArgumentNullException.ThrowIfNull(baseline);
        ArgumentNullException.ThrowIfNull(current);
        var facts = new List<Fact>
        {
            new("Baseline report", $"{baseline.Center} · {baseline.ObservedAt.ToLocalTime():G}", "Local report history", "Direct"),
            new("Comparison report", $"{current.Center} · {current.ObservedAt.ToLocalTime():G}", "Local report history", "Direct"),
            new("Elapsed between reports", $"{(current.ObservedAt - baseline.ObservedAt).TotalMinutes:F1} min", "Timestamp difference", "Calculated")
        };
        var baseMap = baseline.Facts.GroupBy(f => f.Name, StringComparer.OrdinalIgnoreCase).ToDictionary(g => g.Key, g => g.First(), StringComparer.OrdinalIgnoreCase);
        var currMap = current.Facts.GroupBy(f => f.Name, StringComparer.OrdinalIgnoreCase).ToDictionary(g => g.Key, g => g.First(), StringComparer.OrdinalIgnoreCase);
        var changed = 0; var unchanged = 0;
        foreach (var name in baseMap.Keys.Union(currMap.Keys, StringComparer.OrdinalIgnoreCase).Take(200))
        {
            baseMap.TryGetValue(name, out var before);
            currMap.TryGetValue(name, out var after);
            var bVal = before?.Value ?? "(absent)";
            var aVal = after?.Value ?? "(absent)";
            if (!string.Equals(bVal, aVal, StringComparison.Ordinal))
            {
                changed++;
                facts.Add(new($"Changed · {name}", $"Before: {bVal} → After: {aVal}", "Report comparison", "Derived"));
            }
            else unchanged++;
        }
        facts.Insert(3, new("Summary", $"{changed} changed observation(s), {unchanged} unchanged", "Report comparison", "Derived"));
        facts.Add(new("Interpretation", "Differences reflect observations recorded at two timestamps and do not establish causation without identical workload conditions.", "Comparison methodology", "Guidance"));
        return new("Before / After Report", DateTimeOffset.UtcNow, facts, []);
    }
    [GeneratedRegex(@"[A-Za-z]:\\+(?:Users|Documents and Settings)\\+[^\\\s""/]+",RegexOptions.IgnoreCase)]private static partial Regex UserPath();
    [GeneratedRegex(@"https?://(?:(?:ptb|canary)\.)?discord(?:app)?\.com/api/webhooks/\d+/[^\s,;""']+",RegexOptions.IgnoreCase)]private static partial Regex DiscordWebhookUrl();
    [GeneratedRegex(@"\b(api[_-]?key|token|password|secret|authorization|bearer|webhook)\s*[:= ]\s*[^\s,;]+",RegexOptions.IgnoreCase)]private static partial Regex Secrets();
    [GeneratedRegex(@"\bauthorization\s*[:=]\s*(?:Bearer|Basic)\s+[^\s,;]+",RegexOptions.IgnoreCase)]private static partial Regex Authorization();
    [GeneratedRegex(@"\b(?:\d{1,3}\.){3}\d{1,3}\b")]private static partial Regex Ipv4();
}
