using Deskori.Core;

static class BannerChecks
{
    public static void Run(Action<bool, string> check)
    {
        static Alert News(string title, string body = "Body") => new(Workspace.Id(), "system", title, body, DateTimeOffset.UnixEpoch);
        var banners = new Banners();
        check(banners.Take(100) == null, "no news shows no banner");
        banners.Add(News("Tea"), "usage");
        check(banners.Take(100) is { Page: "usage", Alert: { Title: "Tea", Body: "Body" } }, "one alert is shown at once, as it is");
        foreach (var title in new[] { "Bill", "Bill", "Device connected", "Reminder" }) banners.Add(News(title), "alerts");
        check(banners.Take(100 + Banners.Apart - 1) == null, "a banner is not pushed away by the next one");
        check(banners.Take(100 + Banners.Apart) is { Page: "alerts", Alert: { Title: "3 new alerts", Body: "Bill, Device connected, Reminder" } }, "news that piled up after sleep is one banner that names it all");
        banners.Add(News("Break"), "usage");
        banners.Add(News("Limit"), "usage");
        check(banners.Take(50000)?.Page == "usage", "a banner about one area opens that page");
        for (int i = 0; i < 9; i++) banners.Add(News(new string('x', 200) + i), i == 0 ? "usage" : "alerts");
        check(banners.Take(100000) is { Page: "alerts", Alert.Body: { Length: < 256 } text } && text.EndsWith("and 5 more"), "many long names still fit in a Windows banner");
        banners.Add(News("Late"), "alerts");
        banners.Clear();
        check(banners.Take(200000) == null, "quiet mode drops what was waiting");
    }
}
