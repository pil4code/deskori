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
    }
}
