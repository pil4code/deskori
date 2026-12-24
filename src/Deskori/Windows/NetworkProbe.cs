using System.Diagnostics;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using Deskori.Core;

namespace Deskori.Windows;

/// <summary>Runs only when the person asks. Uses the same Microsoft address Windows itself uses to see whether it is online, and sends nothing about the PC.</summary>
internal static class NetworkProbe
{
    private const string Host = "www.msftconnecttest.com", Expected = "Microsoft Connect Test";

    public static async Task<NetworkReading> Run(CancellationToken stop)
    {
        var up = NetworkInterface.GetAllNetworkInterfaces()
            .Where(a => a.OperationalStatus == OperationalStatus.Up && a.NetworkInterfaceType is not (NetworkInterfaceType.Loopback or NetworkInterfaceType.Tunnel)).ToArray();
        var router = up.SelectMany(a => a.GetIPProperties().GatewayAddresses).Select(g => g.Address)
            .FirstOrDefault(a => a.AddressFamily == AddressFamily.InterNetwork && !a.Equals(IPAddress.Any));
        if (!up.Any(a => a.GetIPProperties().GatewayAddresses.Count > 0)) return new(false, false, null, 0, null, null, 0, false);
        var near = PingRouter(router, stop);
        var (lookup, addresses) = await Lookup(stop);
        var (internet, jitter) = await Connect(addresses, stop);
        bool signIn = internet != null && await SignIn(stop);
        var (average, lost) = await near;
        return new(true, router != null, average, lost, lookup, internet, jitter, signIn);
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

    private static async Task<(int? Average, int Jitter)> Connect(IPAddress[] addresses, CancellationToken stop)
    {
        List<long> times = [];
        for (int i = 0; i < 5 && addresses.Length > 0; i++)
        {
            using var limit = CancellationTokenSource.CreateLinkedTokenSource(stop);
            limit.CancelAfter(2500);
            using var client = new TcpClient();
            var watch = Stopwatch.StartNew();
            try { await client.ConnectAsync(addresses, 80, limit.Token); times.Add(watch.ElapsedMilliseconds); }
            catch (Exception e) when (e is SocketException || e is OperationCanceledException && !stop.IsCancellationRequested) { if (i == 1 && times.Count == 0) break; }
        }
        return times.Count == 0 ? (null, 0) : ((int)Math.Round(times.Average()), (int)(times.Max() - times.Min()));
    }

    private static async Task<bool> SignIn(CancellationToken stop)
    {
        using var web = new HttpClient(new HttpClientHandler { AllowAutoRedirect = false }) { Timeout = TimeSpan.FromSeconds(5), MaxResponseContentBufferSize = 64 * 1024 };
        try
        {
            using var reply = await web.GetAsync("http://" + Host + "/connecttest.txt", stop);
            return !reply.IsSuccessStatusCode ? (int)reply.StatusCode is >= 300 and < 400 or 511 : (await reply.Content.ReadAsStringAsync(stop)).Trim() != Expected;
        }
        catch (Exception e) when (e is HttpRequestException || e is OperationCanceledException && !stop.IsCancellationRequested) { return false; }
    }
}
