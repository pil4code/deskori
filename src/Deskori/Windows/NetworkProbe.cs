using System.Diagnostics;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using Deskori.Core;

namespace Deskori.Windows;

/// <summary>Runs only when the person asks. Uses the same Microsoft address Windows itself uses to see whether it is online, and sends nothing about the PC.</summary>
internal static class NetworkProbe
{
    private const string Host = "www.msftconnecttest.com", Address = "http://" + Host + "/connecttest.txt", Expected = "Microsoft Connect Test";

    public static async Task<NetworkReading> Run(CancellationToken stop)
    {
        IPAddress?[] own = [Own("192.0.2.1"), Own("2001:db8::1")];
        var ways = NetworkInterface.GetAllNetworkInterfaces()
            .Where(a => a.OperationalStatus == OperationalStatus.Up && a.NetworkInterfaceType is not (NetworkInterfaceType.Loopback or NetworkInterfaceType.Tunnel))
            .Select(a =>
            {
                var ip = a.GetIPProperties();
                return new NetworkWay([.. ip.GatewayAddresses.Select(g => g.Address)], a.NetworkInterfaceType is not (NetworkInterfaceType.Ppp or (NetworkInterfaceType)53), // 53: virtual
                    ip.UnicastAddresses.Any(u => own.Contains(u.Address)));
            }).ToArray();
        // Mobile and VPN connections can work without a gateway.
        if (!ways.Any(w => w.Used || w.Gateways.Length > 0)) return new(false, false, null, 0, null, null, 0, false);
        var router = NetworkCheck.Router(ways);
        var near = PingRouter(router, stop);
        var (lookup, addresses) = await Lookup(stop);
        var (internet, jitter) = await NetworkCheck.Connect(addresses, 80, stop);
        using var web = new HttpClient(new HttpClientHandler { AllowAutoRedirect = false });
        var page = await NetworkCheck.Page(web, Address, Expected, stop);
        if (internet == null && page != null)
        {
            // Some offices only let a proxy out. The web works there, although this PC cannot connect by itself.
            var watch = Stopwatch.StartNew();
            await NetworkCheck.Page(web, Address, Expected, stop);
            internet = (int)watch.ElapsedMilliseconds;
        }
        var (average, lost) = await near;
        return new(true, router != null, average, lost, lookup, internet, jitter, page == false);
    }

    /// <summary>The address this PC would use to reach another one. Only asks Windows, nothing is sent: the examples given belong to nobody.</summary>
    private static IPAddress? Own(string example)
    {
        var target = IPAddress.Parse(example);
        try
        {
            using var socket = new Socket(target.AddressFamily, SocketType.Dgram, ProtocolType.Udp);
            socket.Connect(target, 9);
            return (socket.LocalEndPoint as IPEndPoint)?.Address;
        }
        catch (SocketException) { return null; }
    }

    private static async Task<(int? Average, int Lost)> PingRouter(IPAddress? router, CancellationToken stop)
    {
        if (router == null) return (null, 0);
        const int Count = 10;
        List<long> times = [];
        using var ping = new Ping();
        for (int i = 0; i < Count; i++)
        {
            stop.ThrowIfCancellationRequested();
            try { if (await ping.SendPingAsync(router, 700) is { Status: IPStatus.Success } reply) times.Add(reply.RoundtripTime); }
            catch (PingException) { }
            if (i == 2 && times.Count == 0) break; // it stays silent
            await Task.Delay(60, stop);
        }
        return times.Count == 0 ? (null, 100) : ((int)Math.Round(times.Average()), (Count - times.Count) * 100 / Count);
    }

    private static async Task<(int?, IPAddress[])> Lookup(CancellationToken stop)
    {
        var watch = Stopwatch.StartNew();
        try
        {
            var found = await Dns.GetHostAddressesAsync(Host, stop).WaitAsync(TimeSpan.FromSeconds(6), stop);
            return found.Length == 0 ? (null, []) : ((int)watch.ElapsedMilliseconds, found);
        }
        catch (Exception e) when (e is SocketException or TimeoutException) { return (null, []); }
    }
}
