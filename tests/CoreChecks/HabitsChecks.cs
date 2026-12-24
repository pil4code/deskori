using System.Text.Json;
using Deskori.Core;

static class HabitsChecks
{
    public static void Run(Action<bool, string> check, Action<Action, string> reject)
    {
        var now = new DateTimeOffset(2026, 3, 11, 10, 0, 0, TimeSpan.FromHours(1)); // a Wednesday
        Workspace Do(Workspace s, string command, object data, DateTimeOffset? at = null) => Changes.Apply(s, command, JsonSerializer.SerializeToElement(data), at ?? now);
        int[] week = [0, 1, 2, 3, 4, 5, 6];
        object Water(string id = "", int target = 8, int[]? days = null, string nudge = "18:00", string name = "Water") =>
            new { id, name, icon = "water", accent = "blue", days = days ?? week, target, nudge };

        reject(() => Do(new(), "habit.save", Water(name: " ")), "refuse a habit without a name");
        reject(() => Do(new(), "habit.save", Water(days: [])), "refuse a habit without days");
        reject(() => Do(new(), "habit.save", Water(days: [7])), "refuse an unknown weekday");
        reject(() => Do(new(), "habit.save", Water(target: 100)), "refuse a goal that is too high");
        reject(() => Do(new(), "habit.save", Water(nudge: "25:00")), "refuse an invalid nudge time");
        reject(() => Do(new(), "habit.save", Water("gone")), "refuse to edit a missing habit");

        var s = Do(new(), "habit.save", Water());
        var id = s.Habits.Single().Id;
        check(s.Habits[0] is { Nudge: "18:00", Nudged: null, Plans: [{ From: "2026-03-11", Target: 8 }] }, "save a habit");
        for (int i = 0; i < 3; i++) s = Do(s, "habit.tick", new { id, date = "2026-03-11", by = 1 });
        s = Do(s, "habit.tick", new { id, date = "2026-03-04", done = true });
        check(s.Habits[0].Log["2026-03-11"] == 3 && s.Habits[0].Log["2026-03-04"] == 8, "count today and fill in an earlier day");
        check(!Do(s, "habit.tick", new { id, date = "2026-03-04", done = false }).Habits[0].Log.ContainsKey("2026-03-04"), "untick a day");
        reject(() => Do(s, "habit.tick", new { id, date = "2026-03-03", done = true }), "refuse a day more than a week ago");
        reject(() => Do(s, "habit.tick", new { id, date = "2026-03-12", done = true }), "refuse a day in the future");
        reject(() => Do(s, "habit.tick", new { id, date = "11/03/2026", done = true }), "refuse a malformed day");
        reject(() => Do(s, "habit.tick", new { id, date = "2026-03-11", by = 50 }), "refuse large steps");

        var later = Do(s, "habit.save", Water(id, 3), now.AddDays(1));
        check(Habits.PlanOn(later.Habits[0], "2026-03-11").Target == 8 && Habits.PlanOn(later.Habits[0], "2026-03-12").Target == 3, "a new goal leaves past days alone");
        check(Do(s, "habit.save", Water(id, 3)).Habits[0].Plans.Length == 1, "changes on one day count as one");

        // Nudges use local dates, whatever happens in between.
        var zone = TimeZoneInfo.CreateCustomTimeZone("One", TimeSpan.FromHours(1), "One", "One");
        check(ReferenceEquals(s, Habits.Tick(s, now.AddHours(7.9), zone)), "no nudge before its time");
        var nudged = Habits.Tick(s, now.AddHours(8), zone);
        check(nudged.Alerts.Single() is { Kind: "habit", Title: "Water", Body: "3 of 8 so far today." }, "nudge at the chosen time");
        check(ReferenceEquals(nudged, Habits.Tick(nudged, now.AddHours(13), zone)), "nudge once a day");
        check(ReferenceEquals(nudged, Habits.Tick(nudged, now.AddHours(22), zone)), "no nudge right after midnight");
        check(Habits.Tick(nudged, now.AddHours(32), zone).Alerts.Length == 2, "nudge again the next day");
        check(Habits.Tick(s, now.AddHours(13.5), zone).Alerts.Length == 1, "a PC that wakes late the same day still nudges");
        check(ReferenceEquals(nudged, Habits.Tick(nudged, now.AddHours(20), TimeZoneInfo.CreateCustomTimeZone("Far", TimeSpan.FromHours(-7), "Far", "Far"))), "traveling west does not repeat the nudge");
        var west = Habits.Tick(s with { Habits = [s.Habits[0] with { Nudged = "2026-03-12" }] }, now.AddHours(9), zone);
        check(west.Alerts.Length == 0, "a date that comes around again has no second nudge");
        check(Habits.Tick(s with { Habits = [s.Habits[0] with { Nudged = "2031-01-01" }] }, now.AddHours(9), zone).Alerts.Length == 1, "a clock that was wrong once does not stop nudges");
        var full = Do(nudged, "habit.tick", new { id, date = "2026-03-11", done = true });
        check(full.Alerts.Single().Read && ReferenceEquals(full, Habits.Tick(full, now.AddHours(9), zone)), "a finished habit is quiet and its nudge is read");
        var tuesdays = Do(new(), "habit.save", Water(days: [2]));
        check(ReferenceEquals(tuesdays, Habits.Tick(tuesdays, now.AddHours(9), zone)), "no nudge on a day off");
        var tardy = Do(new(), "habit.save", Water(nudge: "09:00"));
        check(ReferenceEquals(tardy, Habits.Tick(tardy, now, zone)) && Habits.Tick(tardy, now.AddDays(1), zone).Alerts.Length == 1, "a time already passed starts tomorrow");

        var evening = now.AddHours(9);
        var added = Do(tuesdays, "habit.save", Water(tuesdays.Habits[0].Id), evening);
        check(ReferenceEquals(added, Habits.Tick(added, evening, zone)) && Habits.Tick(added, evening.AddDays(1), zone).Alerts.Length == 1, "adding today after the nudge time waits until tomorrow");
        var undone = Do(Do(s, "habit.tick", new { id, date = "2026-03-11", done = true }, evening), "habit.tick", new { id, date = "2026-03-11", done = false }, evening);
        check(ReferenceEquals(undone, Habits.Tick(undone, evening, zone)), "unticking after the nudge time does not nudge at once");

        var rest = Do(s, "habit.archive", new { id, value = true });
        check(rest.Habits[0] is { Archived: true, Plans: [{ Days.Length: 0 }] } && ReferenceEquals(rest, Habits.Tick(rest, now.AddHours(9), zone)), "an archived habit rests");
        reject(() => Do(rest, "habit.tick", new { id, date = "2026-03-11", done = true }), "refuse to tick an archived habit");
        check(Do(rest, "habit.archive", new { id, value = false }).Habits[0].Plans[^1] is { Days.Length: 7, Target: 8 }, "restore an archived habit with its days");
        check(Do(rest, "habit.delete", new { id }).Habits.Length == 0, "delete a habit");

        var three = Do(Do(s, "habit.save", Water(name: "Rest")), "habit.save", Water(name: "Read"));
        three = Do(three, "habit.archive", new { id = three.Habits[1].Id, value = true });
        three = Do(three, "habit.move", new { id = three.Habits[2].Id, by = -1 });
        check(three.Habits.Select(h => h.Name).SequenceEqual(["Read", "Rest", "Water"]), "reorder skips archived habits");
        check(ReferenceEquals(three, Do(three, "habit.move", new { id = three.Habits[0].Id, by = -1 })), "the first habit cannot move up");
        var many = new Workspace();
        for (int i = 0; i < Habits.Most; i++) many = Do(many, "habit.save", Water());
        reject(() => Do(many, "habit.save", Water()), "limit the number of habits");
        var old = s with { Habits = [s.Habits[0] with { Log = new() { ["2024-03-09"] = 1, ["2024-03-11"] = 1 } }] };
        check(Do(old, "habit.tick", new { id, date = "2026-03-11", done = true }).Habits[0].Log.Keys.Order().SequenceEqual(["2024-03-11", "2026-03-11"]), "keep about two years of history");

        var folder = Path.Combine(Path.GetTempPath(), Path.GetRandomFileName());
        Directory.CreateDirectory(folder);
        try
        {
            var file = Path.Combine(folder, "backup.json");
            var today = DateTimeOffset.Now.ToString("yyyy-MM-dd");
            LocalStore.Export(s with { Habits = [s.Habits[0] with { Log = new() { [today] = 2 } }], Clocks = new() { Cities = ["Tokyo"], Timers = [new("t", "Tea", 60, 60, now)] } }, file);
            var mine = new Workspace { Clocks = new() { Timers = [new("mine", "Mine", 60, 60, null)] } };
            var back = LocalStore.Import(file, mine);
            check(back.Habits.Single().Log[today] == 2 && back.Clocks.Cities.Single() == "Tokyo" && back.Clocks.Timers.Single().Id == "mine", "back up habits and cities, keep running timers");
            const string start = """{"version":1,"settings":{},"reminders":[],"notes":[],"presets":[]""";
            File.WriteAllText(file, start + "}");
            check(LocalStore.Import(file, s).Habits.Length == 1, "an older backup leaves habits alone");
            File.WriteAllText(file, start + ""","habits":[null,{"id":"a","name":"No plan","log":{}},{"id":"b","name":"Odd","icon":"<b>","accent":"red","plans":[{"from":"x","days":[1],"target":1},{"from":"2026-01-01","days":[1,1],"target":2}],"log":{"soon":1,"9999-01-01":1,"2001-01-01":1},"nudge":"late"}],"clocks":{"timers":[],"cities":[null,"","Oslo","Oslo"],"watch":{}}}""");
            var repaired = LocalStore.Import(file, new());
            check(repaired.Habits.Single() is { Icon: "flame", Accent: "iris", Nudge: null, Log.Count: 0, Plans: [{ Days.Length: 1, Target: 2 }] } && repaired.Clocks.Cities.Single() == "Oslo", "drop invalid parts of habits and cities");
            File.WriteAllText(Path.Combine(folder, "workspace.json"), """{"version":1,"settings":{}}""");
            check(new LocalStore(folder).Current is { Habits.Length: 0, Clocks.Timers.Length: 0 }, "open a workspace from before habits");
        }
        finally { Directory.Delete(folder, true); }
    }
}
