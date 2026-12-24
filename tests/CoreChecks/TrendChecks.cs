using Deskori.Core;

static class TrendChecks
{
    public static void Run(Action<bool, string> check)
    {
        string folder = Path.Combine(Path.GetTempPath(), "deskori-trends-" + Workspace.Id());
        Directory.CreateDirectory(folder);
        try
        {
            var start = new DateTimeOffset(2026, 3, 2, 10, 0, 0, TimeSpan.FromHours(2));
            var trends = new Trends(folder);
            trends.Load();
            trends.Add(start, 10, null, 40, 1000, 10);
            trends.Add(start.AddMinutes(1), 30, 50, 60, 500, -5);
            check(trends.Current.Points.Single() is { Cpu: 20, Gpu: 50, Ram: 50, Samples: 2 }, "readings within five minutes are averaged");
            check(trends.Current.Days.Single() is { Day: "2026-03-02", Down: 1500, Up: 10 }, "data use adds up per local day");
            for (int i = 1; i <= 9 * 24 * 12; i++) trends.Add(start.AddMinutes(i * 5), 50, 50, 50, 1, 1);
            var now = start.AddDays(9);
            check(trends.Current.Points.Length == 7 * 24 * 12 && trends.Current.Points[0].At > now.AddDays(-7), "performance history keeps one week");
            check(trends.View(false, now).Length == 288 && trends.View(true, now).Length is 168 or 169, "a day in detail, a week by the hour");
            trends.Saver()();
            var again = new Trends(folder);
            again.Load();
            check(again.Current.Points.SequenceEqual(trends.Current.Points) && again.Current.Days.SequenceEqual(trends.Current.Days), "performance history survives a restart");
            trends.Add(start, 1, 1, 1, 0, 0);
            check(trends.Current.Points[^1].At <= start, "a clock set back leaves no points in the future");
            var wrong = new Trends(folder);
            wrong.Add(start.AddYears(20), 1, null, 1, 5, 0);
            wrong.Add(start, 1, null, 1, 7, 0);
            check(wrong.Current.Days.Single() is { Day: "2026-03-02", Down: 7 }, "a clock that was wrong once leaves no data use in the future");
            string file = Path.Combine(folder, "trends.json"), saved = File.ReadAllText(file);
            var busy = new Trends(folder);
            using (File.Open(file, FileMode.Open, FileAccess.Read, FileShare.None)) busy.Load();
            busy.Add(start, 1, 1, 1, 1, 1);
            busy.Saver()();
            check(File.ReadAllText(file) == saved, "history that could not be opened is not replaced");
            busy.Clear();
            busy.Saver()();
            check(File.ReadAllText(file) != saved, "until it is cleared on purpose");
            File.WriteAllText(Path.Combine(folder, "trends.json"), "{\"version\":1,\"points\":[null,{\"cpu\":900}],\"days\":[{}]}");
            again = new(folder);
            again.Load();
            check(again.Current is { Points.Length: 0, Days.Length: 0 }, "damaged history starts empty");
            const long GB = 1L << 30;
            check(!again.DiskCheck(200 * GB, 500 * GB, now) && again.DiskCheck(20 * GB, 500 * GB, now), "a nearly full drive is reported");
            check(!again.DiskCheck(20 * GB, 500 * GB, now.AddHours(1)) && !again.DiskCheck(27 * GB, 500 * GB, now.AddHours(2)) && !again.DiskCheck(24 * GB, 500 * GB, now.AddHours(3)), "only once while it stays full");
            check(again.DiskCheck(20 * GB, 500 * GB, now.AddDays(8)), "and again after a week");
            check(!again.DiskCheck(90 * GB, 4000 * GB, now.AddDays(20)), "a large drive with plenty of room is fine");
        }
        finally { Directory.Delete(folder, true); }
    }
}
