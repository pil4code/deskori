using System.Text.Json;
using Deskori.Core;

static class ClockChecks
{
    public static void Run(Action<bool, string> check, Action<Action, string> reject)
    {
        var now = new DateTimeOffset(2026, 6, 10, 12, 0, 0, TimeSpan.Zero);
        var zone = TimeZoneInfo.Utc;
        Workspace Do(Workspace s, string command, object data, double after = 0) => Clocks.Apply(s, command, JsonSerializer.SerializeToElement(data), now.AddSeconds(after));
        Workspace Tick(Workspace s, double after) => Clocks.Tick(s, now.AddSeconds(after), zone);

        reject(() => Do(new(), "clock.start", new { seconds = 0 }), "refuse an empty timer");
        reject(() => Do(new(), "clock.start", new { seconds = 90000 }), "refuse a timer over a day");
        reject(() => Do(new(), "clock.start", new { seconds = 30, repeat = true }), "refuse a rapid repeating timer");
        var s = Do(new(), "clock.start", new { name = "Tea", seconds = 240 });
        var id = s.Clocks.Timers.Single().Id;
        check(ReferenceEquals(s, Tick(s, 239)), "a running timer does no work before its end");
        var done = Tick(s, 240.4);
        check(done.Alerts.Single() is { Kind: "clock", Title: "Tea", Body: "Your 4 min timer is done." } && done.Clocks.Timers[0] is { End: null, Finished: not null, Remaining: 240 }, "ring at the end");
        check(ReferenceEquals(done, Tick(done, 9999)), "ring once");
        check(Tick(s, 1800).Alerts.Single().Body == "This one finished at 12:04 PM, while the PC was asleep or Deskori was closed.", "say kindly that a timer was missed");
        check(Tick(s with { Settings = new(Use24Hour: true) }, 86400).Alerts.Single().Body.StartsWith("This one finished at 12:04 on June 10,"), "a miss on another day names the day");
        var paused = Do(s, "clock.pause", new { id }, 40);
        check(paused.Clocks.Timers[0] is { End: null, Remaining: 200 } && ReferenceEquals(paused, Tick(paused, 9999)), "a paused timer waits");
        check(Do(paused, "clock.minute", new { id }, 50).Clocks.Timers[0] is { End: null, Remaining: 260 }, "add a minute while paused");
        check(Do(paused, "clock.resume", new { id }, 100).Clocks.Timers[0].End == now.AddSeconds(300), "resume with the time that was left");
        check(Do(s, "clock.minute", new { id }, 10).Clocks.Timers[0].End == now.AddSeconds(300), "add a minute while running");
        var again = Do(done, "clock.minute", new { id }, 300);
        check(again.Clocks.Timers[0] is { Finished: null } t && t.End == now.AddSeconds(360) && again.Alerts[0].Read, "one more minute after the end");
        check(Do(done, "clock.resume", new { id }, 300).Clocks.Timers[0].End == now.AddSeconds(540), "start a finished timer again in full");
        reject(() => Do(done, "clock.pause", new { id }, 300), "refuse to pause a finished timer");
        reject(() => Do(s, "clock.pause", new { id = "gone" }), "refuse a missing timer");
        check(Do(s, "clock.delete", new { id }).Clocks.Timers.Length == 0, "delete a timer");

        var loop = Do(s, "clock.repeat", new { id, value = true });
        var round = Tick(loop, 240);
        check(round.Clocks.Timers[0].End == now.AddSeconds(480) && round.Alerts[0].Body.EndsWith("It has started again."), "a repeating timer keeps its rhythm");
        round = Tick(loop, 1000);
        check(round.Alerts.Length == 1 && round.Clocks.Timers[0].End == now.AddSeconds(1200) && round.Alerts[0].Body.Contains("12:16 PM"), "missed rounds count as one");
        var busy = loop.Notify("reminder", "Call Sam", "", now);
        for (int i = 1; i <= 300; i++) busy = Tick(busy, 240 * i);
        check(busy.Alerts.Length == 2 && busy.Alerts[0].At == now.AddSeconds(72000) && busy.Alerts[1].Title == "Call Sam", "a repeating timer keeps one alert and never pushes others out");
        var many = new Workspace();
        for (int i = 0; i < Clocks.MostTimers; i++) many = Do(many, "clock.start", new { seconds = 60 });
        reject(() => Do(many, "clock.start", new { seconds = 60 }), "limit the number of timers");
        check(Tick(many, 60).Alerts is { Length: Clocks.MostTimers } all && all[0].Title == "1 min timer", "timers that end together all ring");
        check(Clocks.Length(5400) == "1 h 30 min" && Clocks.Length(45) == "45 sec", "spell out lengths");

        var w = Do(new(), "clock.watch", new { action = "start" });
        w = Do(w, "clock.watch", new { action = "lap" }, 1.5);
        w = Do(w, "clock.watch", new { action = "stop" }, 4);
        w = Do(w, "clock.watch", new { action = "start" }, 100);
        w = Do(w, "clock.watch", new { action = "lap" }, 101);
        check(w.Clocks.Watch.Laps!.SequenceEqual([1500, 5000]) && w.Clocks.Watch.Total(now.AddSeconds(102)) == 6000, "stopwatch and laps leave out the pause");
        check(w.Clocks.Watch.Total(now.AddDays(-1)) == 4000, "the stopwatch never runs backwards");
        check(Do(w, "clock.watch", new { action = "reset" }).Clocks.Watch == new StopClock(), "reset the stopwatch");
        reject(() => Do(new(), "clock.watch", new { action = "lap" }), "refuse a lap while stopped");
        var folder = Path.Combine(Path.GetTempPath(), Path.GetRandomFileName());
        try
        {
            new LocalStore(folder).Commit(w with { Clocks = w.Clocks with { Timers = s.Clocks.Timers } });
            var back = new LocalStore(folder).Current;
            check(back.Clocks.Watch.Total(now.AddSeconds(102)) == 6000 && Tick(back, 1800).Alerts.Length == 1, "timers and stopwatch survive a restart");
        }
        finally { Directory.Delete(folder, true); }

        check(Do(new(), "clock.cities", new { cities = new[] { "Tokyo", "Oslo" } }).Clocks.Cities.Length == 2, "save cities");
        reject(() => Do(new(), "clock.cities", new { cities = new[] { "Oslo", "Oslo" } }), "refuse a city twice");
        reject(() => Do(new(), "clock.cities", new { cities = Enumerable.Range(0, 17).Select(i => "City " + i) }), "limit the number of cities");
    }
}
