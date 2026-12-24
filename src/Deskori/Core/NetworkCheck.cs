using System.Diagnostics;
using System.Net;
using System.Net.Sockets;

namespace Deskori.Core;

/// <param name="Router">Average answer time in ms. Null: no answer.</param>
/// <param name="Lookup">How long finding an address took. Null: failed, or left to a proxy when the internet answers.</param>
/// <param name="Internet">Average time to connect. Null: failed.</param>
/// <param name="SignIn">Something else answered in place of the test page, such as a hotel's sign-in page.</param>
internal sealed record NetworkReading(bool Connected, bool HasRouter, int? Router, int Lost, int? Lookup, int? Internet, int Jitter, bool SignIn);
/// <param name="Real">A network card, not a VPN or another adapter made by software that says so.</param>
/// <param name="Used">Windows sends internet traffic through it.</param>
internal sealed record NetworkWay(IPAddress[] Gateways, bool Real, bool Used);
internal sealed record NetworkVerdict(string State, string Title, string Advice);

internal static class NetworkCheck
{
    /// <summary>The router in this home or office. Virtual adapters have gateways too, and a VPN hides the real one behind its own.</summary>
    public static IPAddress? Router(IEnumerable<NetworkWay> ways) => ways.OrderByDescending(w => w.Real).ThenByDescending(w => w.Used)
        .SelectMany(w => w.Gateways).Where(a => !a.Equals(IPAddress.Any) && !a.Equals(IPAddress.IPv6Any))
        .OrderBy(a => a.AddressFamily == AddressFamily.InterNetwork ? 0 : 1).FirstOrDefault();

    /// <summary>Average time to connect and how much it varies. Null: no answer.</summary>
    public static async Task<(int? Average, int Jitter)> Connect(IPAddress[] addresses, int port, CancellationToken stop)
    {
        const int Limit = 2500;
        async Task<int?> Once(IPAddress address)
        {
            using var limit = CancellationTokenSource.CreateLinkedTokenSource(stop);
            limit.CancelAfter(Limit);
            using var client = new TcpClient(address.AddressFamily);
            var watch = Stopwatch.StartNew();
            try { await client.ConnectAsync(address, port, limit.Token); return (int)watch.ElapsedMilliseconds; }
            catch (Exception e) when (e is SocketException || e is OperationCanceledException && !stop.IsCancellationRequested) { return null; }
        }
        // All at the same time, like a browser. One after the other, broken IPv6 would use up the time of an IPv4 that works.
        var some = addresses.GroupBy(a => a.AddressFamily).SelectMany(g => g.Take(2)).ToArray();
        for (int tries = 0; tries < 2; tries++)
        {
            var first = await Task.WhenAll(some.Select(Once));
            if (first.Min() is not { } best) continue;
            List<int> times = [best];
            var address = some[Array.IndexOf(first, best)];
            for (int i = 0; i < 4; i++) times.Add(await Once(address) ?? Limit); // one that gets lost is slow, not absent
            return ((int)Math.Round(times.Average()), times.Max() - times.Min());
        }
        return (null, 0);
    }

    /// <summary>Asks for a page with a known text. True: it came. False: something else answered, such as a sign-in page. Null: no useful answer.</summary>
    public static async Task<bool?> Page(HttpClient web, string address, string expected, CancellationToken stop)
    {
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(stop);
        limit.CancelAfter(5000);
        try
        {
            using var reply = await web.GetAsync(address, HttpCompletionOption.ResponseHeadersRead, limit.Token);
            if (!reply.IsSuccessStatusCode) return (int)reply.StatusCode is >= 300 and < 400 or 511 ? false : null;
            // Only the start is needed. Sign-in pages can be large.
            using var body = await reply.Content.ReadAsStreamAsync(limit.Token);
            var start = new byte[expected.Length + 64];
            int length = await body.ReadAtLeastAsync(start, start.Length, false, limit.Token);
            return System.Text.Encoding.UTF8.GetString(start, 0, length).Trim() == expected;
        }
        catch (Exception e) when (e is HttpRequestException or IOException || e is OperationCanceledException && !stop.IsCancellationRequested) { return null; }
    }

    /// <summary>Says where the connection stops, in the order a person would check it.</summary>
    public static NetworkVerdict Judge(NetworkReading r)
    {
        if (!r.Connected) return new("bad", "Not connected", "Turn on Wi-Fi or plug in a network cable.");
        if (r.SignIn) return new("warn", "This network wants you to sign in", "Open any website in your browser to see its sign-in page.");
        if (r.Internet == null)
        {
            if (r.HasRouter && r.Router == null && r.Lookup == null)
                return new("bad", "Your router does not answer", "Move closer to it or check the cable. If that does not help, restart the router.");
            return r.Lookup == null
                ? new("bad", "Website addresses cannot be found", "The internet or its DNS server is not reachable. Restart the router, or check the DNS servers under Active adapters.")
                : new("bad", "The internet does not answer", "Your PC is connected, but the connection stops after that. Restart the router, or ask your provider if it lasts.");
        }
        // Many routers ignore these messages, so silence alone says nothing. Losing some of them does.
        if (r.Router != null && r.Lost >= 20) return new("warn", "Connected, but answers get lost", "Your router missed " + r.Lost + "% of the messages. On Wi-Fi, move closer or use the 5 GHz network.");
        if (r.Router >= 50) return new("warn", "Connected, but the way to your router is slow", "Other devices may be busy, or the Wi-Fi signal is weak.");
        if (r.Internet >= 200 || r.Jitter >= 100) return new("warn", "Connected, but slow to answer", "Downloads or a VPN can cause this. Calls and online games may stutter.");
        if (r.Lookup >= 1000) return new("warn", "Connected, but websites start slowly", "Finding an address takes long. Another DNS server may be faster.");
        return new("good", "Everything works", "Your connection answers quickly.");
    }
}
