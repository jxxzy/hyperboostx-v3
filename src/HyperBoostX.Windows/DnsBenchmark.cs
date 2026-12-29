using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using HyperBoostX.Core;

namespace HyperBoostX.Windows;

public static class DnsBenchmark
{
    private static readonly (string Name, string Ip)[] Resolvers =
    [
        ("Cloudflare", "1.1.1.1"),
        ("Google", "8.8.8.8"),
        ("Quad9", "9.9.9.9")
    ];

    public static byte[] BuildQueryPacket(string hostname, ushort transactionId)
    {
        hostname = hostname.Trim().TrimEnd('.');
        if (string.IsNullOrWhiteSpace(hostname) || hostname.Length > 253 || Uri.CheckHostName(hostname) != UriHostNameType.Dns)
            throw new HbxException("HBX-NET-0002: Enter a valid DNS hostname for DNS benchmark.");
        using var ms = new MemoryStream();
        ms.WriteByte((byte)(transactionId >> 8));
        ms.WriteByte((byte)(transactionId & 0xFF));
        ms.Write([0x01, 0x00, 0x00, 0x01, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00]); // Standard RD=1, QDCOUNT=1
        foreach (var label in hostname.Split('.'))
        {
            var bytes = Encoding.ASCII.GetBytes(label);
            if (bytes.Length is 0 or > 63) throw new HbxException("HBX-NET-0002: Invalid DNS label length.");
            ms.WriteByte((byte)bytes.Length);
            ms.Write(bytes);
        }
        ms.Write([0x00, 0x00, 0x01, 0x00, 0x01]); // Root label, QTYPE=A, QCLASS=IN
        return ms.ToArray();
    }

    public static bool IsValidResponse(byte[] response, ushort expectedTransactionId) =>
        response is not null &&
        response.Length >= 12 &&
        ((response[0] << 8) | response[1]) == expectedTransactionId &&
        (response[2] & 0x80) != 0;

    public static async Task<DiagnosticReport> RunAsync(string hostname, CancellationToken token)
    {
        hostname = string.IsNullOrWhiteSpace(hostname) ? "example.com" : hostname.Trim();
        if (IPAddress.TryParse(hostname, out _)) hostname = "example.com";
        _ = BuildQueryPacket(hostname, 1);

        var facts = new List<Fact>
        {
            new("Query domain", hostname, "User/default DNS benchmark host", "Direct"),
            new("Policy", "Read-only UDP port 53 benchmark (3 probes per resolver). Does not modify Windows DNS settings or guarantee faster browsing/gaming.", "DNS benchmark methodology", "Guidance")
        };

        var results = new List<(string Name, string Ip, double? MeanMs, int Replies)>();
        foreach (var (name, ip) in Resolvers)
        {
            var samples = new List<double>();
            for (var i = 0; i < 3; i++)
            {
                token.ThrowIfCancellationRequested();
                var ms = await ProbeUdpAsync(ip, hostname, token).ConfigureAwait(false);
                if (ms is {} value) samples.Add(value);
                await Task.Delay(100, token).ConfigureAwait(false);
            }
            double? mean = samples.Count > 0 ? samples.Average() : null;
            results.Add((name, ip, mean, samples.Count));
            facts.Add(mean is {} avg
                ? new($"{name} ({ip})", $"mean {avg:F1} ms · range {samples.Min():F1}–{samples.Max():F1} ms · {samples.Count}/3 replies", "UDP/53 RFC-1035 query", "Measured", "Available")
                : new($"{name} ({ip})", "Unavailable · timeout or blocked UDP/53", "UDP/53 RFC-1035 query", "Unavailable", "Unavailable"));
        }

        // System resolver timing
        var sysReport = await Diagnostics.ResolveDnsAsync(hostname, token).ConfigureAwait(false);
        foreach (var f in sysReport.Facts.Where(f => f.Name is "DNS result" or "Resolution time"))
            facts.Add(f with { Name = "System resolver · " + f.Name });

        var fastest = results.Where(r => r.MeanMs.HasValue).OrderBy(r => r.MeanMs!.Value).FirstOrDefault();
        if (fastest.Name is not null)
            facts.Add(new("Fastest measured public resolver", $"{fastest.Name} ({fastest.Ip}) · {fastest.MeanMs:F1} ms mean", "3-probe UDP/53 sample", "Derived"));

        return new("DNS benchmark", DateTimeOffset.UtcNow, facts, []);
    }

    private static async Task<double?> ProbeUdpAsync(string serverIp, string hostname, CancellationToken token)
    {
        var txId = (ushort)RandomNumberGenerator.GetInt32(1, 65535);
        var packet = BuildQueryPacket(hostname, txId);
        using var udp = new UdpClient();
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(token);
        timeout.CancelAfter(1500);
        try
        {
            var endpoint = new IPEndPoint(IPAddress.Parse(serverIp), 53);
            var sw = Stopwatch.StartNew();
            await udp.SendAsync(packet, endpoint, timeout.Token).ConfigureAwait(false);
            var response = await udp.ReceiveAsync(timeout.Token).ConfigureAwait(false);
            sw.Stop();
            return IsValidResponse(response.Buffer, txId) ? sw.Elapsed.TotalMilliseconds : null;
        }
        catch (Exception exception) when (exception is SocketException or OperationCanceledException && !token.IsCancellationRequested)
        {
            return null;
        }
    }
}
