using System.Diagnostics;
using System.Globalization;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using System.Text;
using HyperBoostX.Core;

namespace HyperBoostX.Windows;

/// <summary>
/// Native Windows network diagnostics suite: bounded ICMP TTL traceroute, TCP port reachability
/// probe, and Win32 wlanapi.dll Wi-Fi signal/SSID inspection (zero external tools).
/// </summary>
public static class NativeNetworkSuite
{
    public static async Task<DiagnosticReport> TraceRouteAsync(string host, int maxHops, CancellationToken token)
    {
        host = ValidateHost(host);
        maxHops = Math.Clamp(maxHops, 1, 16);
        var facts = new List<Fact>
        {
            new("Target host", host, "User input", "User Reported", "Available"),
            new("Scope", $"Bounded ICMP TTL traceroute (max {maxHops} hops, 1000 ms timeout per hop; read-only).", "System.Net.NetworkInformation.Ping", "Methodology", "Available")
        };

        using var ping = new Ping();
        var payload = Encoding.ASCII.GetBytes("HBX-TRACE-PROBE-0000000000000000");
        var reached = false;

        for (var ttl = 1; ttl <= maxHops; ttl++)
        {
            token.ThrowIfCancellationRequested();
            var options = new PingOptions(ttl, dontFragment: true);
            try
            {
                var sw = Stopwatch.StartNew();
                var reply = await ping.SendPingAsync(host, 1000, payload, options).WaitAsync(token).ConfigureAwait(false);
                sw.Stop();
                var addr = reply.Address?.ToString() ?? "*";
                if (reply.Status == IPStatus.Success)
                {
                    facts.Add(new($"Hop {ttl:00}", $"{addr} · {reply.RoundtripTime} ms · Reached destination", "ICMP", "Measured", "Available"));
                    reached = true;
                    break;
                }
                if (reply.Status == IPStatus.TtlExpired)
                {
                    facts.Add(new($"Hop {ttl:00}", $"{addr} · {sw.ElapsedMilliseconds} ms · Transit hop", "ICMP TTL", "Measured", "Available"));
                }
                else
                {
                    facts.Add(new($"Hop {ttl:00}", $"* ({reply.Status})", "ICMP", "Unavailable", "Unavailable"));
                }
            }
            catch (PingException ex)
            {
                facts.Add(new($"Hop {ttl:00}", $"* ({ex.InnerException?.GetType().Name ?? ex.GetType().Name})", "ICMP", "Unavailable", "Unavailable"));
            }
        }

        facts.Add(new("Traceroute summary", reached ? "Destination responded within hop limit." : $"Destination did not reply to ICMP within {maxHops} hops (host or intermediate firewall may filter ICMP).", "NativeNetworkSuite", "Derived", "Available"));
        return new DiagnosticReport("Native Traceroute", DateTimeOffset.UtcNow, facts, []);
    }

    public static async Task<DiagnosticReport> ProbeTcpPortAsync(string host, int port, CancellationToken token)
    {
        host = ValidateHost(host);
        if (port is < 1 or > 65535)
            throw new HbxException("HBX-NET-0002: TCP port must be between 1 and 65535.");

        var facts = new List<Fact> { new("Target endpoint", $"{host}:{port}", "User input", "User Reported", "Available") };
        using var client = new TcpClient();
        using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(token);
        timeoutCts.CancelAfter(TimeSpan.FromSeconds(3));

        var sw = Stopwatch.StartNew();
        try
        {
            await client.ConnectAsync(host, port, timeoutCts.Token).ConfigureAwait(false);
            sw.Stop();
            facts.Add(new("TCP reachability", string.Create(CultureInfo.InvariantCulture, $"Connected in {sw.Elapsed.TotalMilliseconds:F2} ms"), "System.Net.Sockets.TcpClient", "Measured", "Available"));
        }
        catch (OperationCanceledException) when (!token.IsCancellationRequested)
        {
            facts.Add(new("TCP reachability", "Timed out (> 3000 ms)", "TcpClient", "Unavailable", "Unavailable"));
        }
        catch (SocketException ex)
        {
            facts.Add(new("TCP reachability", $"Unavailable ({ex.SocketErrorCode})", "TcpClient", "Unavailable", "Unavailable"));
        }
        return new DiagnosticReport("Native TCP Probe", DateTimeOffset.UtcNow, facts, []);
    }

    public static async Task<DiagnosticReport> ProbeUdpPortAsync(string host, int port, CancellationToken token)
    {
        host = ValidateHost(host);
        if (port is < 1 or > 65535)
            throw new HbxException("HBX-NET-0003: UDP port must be between 1 and 65535.");
        var facts = new List<Fact> { new("UDP target endpoint", $"{host}:{port}", "User input", "User Reported", "Available") };
        using var udp = new UdpClient();
        using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(token);
        timeoutCts.CancelAfter(TimeSpan.FromSeconds(2));
        var sw = Stopwatch.StartNew();
        try
        {
            udp.Connect(host, port);
            var probe = Encoding.ASCII.GetBytes("HBX-UDP-PROBE");
            await udp.SendAsync(probe, timeoutCts.Token).ConfigureAwait(false);
            var rx = await udp.ReceiveAsync(timeoutCts.Token).ConfigureAwait(false);
            sw.Stop();
            facts.Add(new("UDP response", string.Create(CultureInfo.InvariantCulture, $"Received {rx.Buffer.Length} byte(s) in {sw.Elapsed.TotalMilliseconds:F2} ms"), "System.Net.Sockets.UdpClient", "Measured", "Available"));
        }
        catch (OperationCanceledException) when (!token.IsCancellationRequested)
        {
            facts.Add(new("UDP response", "No reply within 2000 ms (open/filtered UDP services often drop unsolicited packets).", "UdpClient", "Direct", "Available"));
        }
        catch (SocketException ex)
        {
            facts.Add(new("UDP response", $"ICMP/Socket error ({ex.SocketErrorCode})", "UdpClient", "Unavailable", "Unavailable"));
        }
        return new DiagnosticReport("Native UDP Probe", DateTimeOffset.UtcNow, facts, []);
    }

    public static DiagnosticReport ReadAdapterMtuAndRoutes()
    {
        var facts = new List<Fact>();
        foreach (var nic in NetworkInterface.GetAllNetworkInterfaces()
                     .Where(n => n.OperationalStatus == OperationalStatus.Up && n.NetworkInterfaceType != NetworkInterfaceType.Loopback)
                     .Take(12))
        {
            var props = nic.GetIPProperties();
            var mtu = "N/A";
            if (nic.Supports(NetworkInterfaceComponent.IPv4))
            {
                try { mtu = props.GetIPv4Properties().Mtu.ToString(CultureInfo.InvariantCulture); }
                catch (NetworkInformationException) { mtu = "N/A"; }
            }
            var gw = string.Join(", ", props.GatewayAddresses.Select(g => g.Address.ToString()).Take(3));
            var dns = string.Join(", ", props.DnsAddresses.Select(d => d.ToString()).Take(3));
            var speedMbps = nic.Speed > 0 ? $"{nic.Speed / 1_000_000d:F0} Mbps" : "N/A";
            facts.Add(new($"Adapter · {nic.Name}",
                $"MTU {mtu} · Speed {speedMbps} · Gateway {(string.IsNullOrEmpty(gw) ? "None" : gw)} · DNS {(string.IsNullOrEmpty(dns) ? "None" : dns)}",
                "NetworkInterface.GetIPProperties", "Direct", "Available"));
        }
        if (facts.Count == 0)
            facts.Add(new("Active network adapters", "No active non-loopback network interfaces found.", "NetworkInterface", "Unavailable", "Unavailable"));
        return new DiagnosticReport("Network Adapters, MTU & Gateways", DateTimeOffset.UtcNow, facts, []);
    }

    public static IReadOnlyList<Fact> ReadWifiStatus()
    {
        var facts = new List<Fact>();
        if (!OperatingSystem.IsWindows())
        {
            facts.Add(new("Wi-Fi telemetry", "Unavailable on non-Windows OS", "wlanapi.dll", "Unavailable", "Unavailable"));
            return facts;
        }

        var handle = IntPtr.Zero;
        var listPtr = IntPtr.Zero;
        try
        {
            if (WlanOpenHandle(2, IntPtr.Zero, out _, out handle) != 0 || handle == IntPtr.Zero)
            {
                facts.Add(new("Wi-Fi telemetry", "Unavailable (WLAN AutoConfig service inactive or no Wi-Fi adapter)", "wlanapi.dll", "Unavailable", "Unavailable"));
                return facts;
            }
            if (WlanEnumInterfaces(handle, IntPtr.Zero, out listPtr) != 0 || listPtr == IntPtr.Zero)
            {
                facts.Add(new("Wi-Fi telemetry", "No Wi-Fi interfaces enumerated", "wlanapi.dll", "Direct", "Available"));
                return facts;
            }

            var count = Marshal.ReadInt32(listPtr);
            if (count == 0)
            {
                facts.Add(new("Wi-Fi interfaces", "0 wireless interfaces detected (Ethernet/wired system)", "wlanapi.dll", "Direct", "Available"));
                return facts;
            }

            var itemSize = Marshal.SizeOf<WlanInterfaceInfo>();
            var baseOffset = 8; // dwNumberOfItems + dwIndex
            for (var i = 0; i < Math.Min(count, 8); i++)
            {
                var ptr = IntPtr.Add(listPtr, baseOffset + i * itemSize);
                var info = Marshal.PtrToStructure<WlanInterfaceInfo>(ptr);
                var desc = info.InterfaceDescription?.TrimEnd('\0') ?? $"Wi-Fi {i + 1}";
                var state = info.State switch
                {
                    1 => "Connected",
                    4 => "Disconnected",
                    5 => "Associating",
                    7 => "Authenticating",
                    _ => $"State {info.State}"
                };

                var extra = "";
                if (info.State == 1 && WlanQueryInterface(handle, ref info.InterfaceGuid, 7 /* CurrentConnection */, IntPtr.Zero, out var dataSize, out var dataPtr, out _) == 0 && dataPtr != IntPtr.Zero)
                {
                    try
                    {
                        if (dataSize >= Marshal.SizeOf<WlanConnectionAttributes>())
                        {
                            var conn = Marshal.PtrToStructure<WlanConnectionAttributes>(dataPtr);
                            var ssidLen = (int)Math.Min(conn.Association.Dot11Ssid.SsidLength, 32u);
                            var ssid = ssidLen > 0 ? Encoding.UTF8.GetString(conn.Association.Dot11Ssid.Ssid, 0, ssidLen) : "(hidden)";
                            extra = $" · SSID: {ssid} · Signal: {conn.Association.SignalQuality}% · RX {conn.Association.RxRate / 1000d:F0} Mbps / TX {conn.Association.TxRate / 1000d:F0} Mbps";
                        }
                    }
                    finally { WlanFreeMemory(dataPtr); }
                }

                facts.Add(new($"Wi-Fi · {desc}", state + extra, "Win32 wlanapi.dll", "Direct", "Available"));
            }
        }
        catch (Exception ex) when (ex is DllNotFoundException or EntryPointNotFoundException or SEHException or ExternalException)
        {
            facts.Add(new("Wi-Fi telemetry", "Unavailable (" + ex.GetType().Name + ")", "wlanapi.dll", "Unavailable", "Unavailable"));
        }
        finally
        {
            if (listPtr != IntPtr.Zero) WlanFreeMemory(listPtr);
            if (handle != IntPtr.Zero) _ = WlanCloseHandle(handle, IntPtr.Zero);
        }
        return facts;
    }

    private static string ValidateHost(string host)
    {
        host = (host ?? "").Trim();
        if (host.Length == 0 || host.Length > 253 || Uri.CheckHostName(host) == UriHostNameType.Unknown)
            throw new HbxException("HBX-NET-0001: Enter a valid hostname or IP address without a URL or command.");
        return host;
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct WlanInterfaceInfo
    {
        public Guid InterfaceGuid;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 256)]
        public string InterfaceDescription;
        public int State;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Dot11Ssid
    {
        public uint SsidLength;
        [MarshalAs(UnmanagedType.ByValArray, SizeConst = 32)]
        public byte[] Ssid;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct WlanAssociationAttributes
    {
        public Dot11Ssid Dot11Ssid;
        public int Dot11BssType;
        [MarshalAs(UnmanagedType.ByValArray, SizeConst = 6)]
        public byte[] Dot11Bssid;
        public int Dot11PhyType;
        public uint Dot11PhyIndex;
        public uint SignalQuality;
        public uint RxRate;
        public uint TxRate;
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct WlanConnectionAttributes
    {
        public int State;
        public int ConnectionMode;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 256)]
        public string ProfileName;
        public WlanAssociationAttributes Association;
    }

    [DllImport("wlanapi.dll")]
    private static extern uint WlanOpenHandle(uint clientVersion, IntPtr reserved, out uint negotiatedVersion, out IntPtr clientHandle);

    [DllImport("wlanapi.dll")]
    private static extern uint WlanCloseHandle(IntPtr clientHandle, IntPtr reserved);

    [DllImport("wlanapi.dll")]
    private static extern uint WlanEnumInterfaces(IntPtr clientHandle, IntPtr reserved, out IntPtr interfaceList);

    [DllImport("wlanapi.dll")]
    private static extern uint WlanQueryInterface(IntPtr clientHandle, ref Guid interfaceGuid, int opCode, IntPtr reserved, out uint dataSize, out IntPtr data, out int valueType);

    [DllImport("wlanapi.dll")]
    private static extern void WlanFreeMemory(IntPtr memory);
}
