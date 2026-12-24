namespace Deskori.Core;

/// <param name="Router">Average answer time in ms. Null: no answer.</param>
/// <param name="Lookup">How long finding an address took. Null: failed.</param>
/// <param name="Internet">Average time to connect. Null: failed.</param>
/// <param name="SignIn">Something else answered in place of the test page, such as a hotel's sign-in page.</param>
internal sealed record NetworkReading(bool Connected, bool HasRouter, int? Router, int Lost, int? Lookup, int? Internet, int Jitter, bool SignIn);
internal sealed record NetworkVerdict(string State, string Title, string Advice);

internal static class NetworkCheck
{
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
