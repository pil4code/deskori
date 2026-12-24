using System.Net;
using System.Net.Sockets;
using System.Text;
using Deskori.Core;

static class NetworkCheckChecks
{
    public static void Run(Action<bool, string> check)
    {
        NetworkReading fine = new(true, true, 2, 0, 15, 20, 5, false);
        string Title(NetworkReading r) => NetworkCheck.Judge(r).Title;
        check(NetworkCheck.Judge(fine).State == "good", "a good connection");
        check(NetworkCheck.Judge(fine with { Router = null, Lost = 100 }).State == "good", "a silent router is fine when the internet answers");
        check(NetworkCheck.Judge(fine with { HasRouter = false, Router = null }).State == "good", "a connection without an IPv4 router");
        check(Title(fine with { Connected = false }) == "Not connected", "no network");
        check(Title(fine with { SignIn = true }).Contains("sign in"), "a sign-in page");
        check(Title(fine with { Router = null, Lookup = null, Internet = null }).Contains("router does not answer"), "a router that is gone");
        check(Title(fine with { Lookup = null, Internet = null }).Contains("addresses"), "no name lookup");
        check(Title(fine with { Internet = null }).Contains("internet does not answer"), "no internet behind the router");
        check(Title(fine with { Lost = 30 }).Contains("lost") && Title(fine with { Lost = 10 }) == "Everything works", "lost answers, but not for one");
        check(Title(fine with { Router = 80 }).Contains("router is slow") && Title(fine with { Internet = 300 }).Contains("slow to answer") && Title(fine with { Lookup = 1500 }).Contains("start slowly"), "slow parts");
        check(NetworkCheck.Judge(fine with { Lookup = null }).State == "good", "a proxy that finds websites itself");

        IPAddress home = IPAddress.Parse("192.168.1.1"), tunnel = IPAddress.Parse("10.8.0.1"), lab = IPAddress.Parse("192.168.56.1"), six = IPAddress.Parse("fe80::1");
        NetworkWay card = new([six, home], true, true), vpn = new([tunnel], false, false), box = new([lab], true, false);
        check(home.Equals(NetworkCheck.Router([vpn, box, card])), "the router Windows uses, not the first adapter with a gateway");
        check(home.Equals(NetworkCheck.Router([vpn with { Used = true }, card with { Used = false }])), "a VPN does not hide the real router");
        check(six.Equals(NetworkCheck.Router([card with { Gateways = [six] }])) && NetworkCheck.Router([vpn with { Gateways = [IPAddress.Any] }]) == null, "an IPv6 router, and none at all");
        Local().GetAwaiter().GetResult();

        async Task Local()
        {
            string answer = "";
            using var server = new TcpListener(IPAddress.Loopback, 0);
            server.Start();
            int port = ((IPEndPoint)server.LocalEndpoint).Port;
            _ = Task.Run(async () =>
            {
                while (true)
                {
                    using var client = await server.AcceptTcpClientAsync();
                    try
                    {
                        var stream = client.GetStream();
                        if (await stream.ReadAsync(new byte[4096]) == 0) continue;
                        await stream.WriteAsync(Encoding.UTF8.GetBytes(answer));
                        client.Client.Shutdown(SocketShutdown.Send);
                        while (await stream.ReadAsync(new byte[4096]) > 0) { }
                    }
                    catch (IOException) { }
                }
            });
            using var web = new HttpClient(new HttpClientHandler { AllowAutoRedirect = false });
            async Task<bool?> Page(string status, string body)
            {
                answer = $"HTTP/1.1 {status}\r\nContent-Length: {body.Length}\r\nConnection: close\r\n\r\n{body}";
                return await NetworkCheck.Page(web, $"http://127.0.0.1:{port}/", "All fine", default);
            }
            check(await Page("200 OK", "All fine") == true, "the expected page");
            check(await Page("200 OK", "<html>" + new string('x', 200_000)) == false && await Page("302 Found", "") == false, "sign-in pages, also a large one");
            check(await Page("502 Bad Gateway", "no") == null, "an error is not a sign-in page");
            var (time, _) = await NetworkCheck.Connect([IPAddress.Parse("192.0.2.1"), IPAddress.Loopback], port, default); // the first belongs to nobody
            check(time < 1000, "an address that never answers does not hide one that does");
            check((await NetworkCheck.Connect([], port, default)).Average == null, "nothing to connect to");
        }
    }
}
