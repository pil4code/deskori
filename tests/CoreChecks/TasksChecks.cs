using System.Text.Json;
using Deskori.Core;

static class TasksChecks
{
    public static void Run(Action<bool, string> check, Action<Action, string> reject)
    {
        var now = new DateTimeOffset(2026, 3, 11, 10, 0, 0, TimeSpan.FromHours(1)); // a Wednesday
        Workspace Do(Workspace s, string command, object data, DateTimeOffset? at = null) => Tasks.Apply(s, command, JsonSerializer.SerializeToElement(data, Workspace.Json), at ?? now);
        object New(string title = "Pay rent", string id = "", string due = "", string repeat = "none", string list = "", object[]? steps = null, bool today = false, string note = "", bool important = false) =>
            new { id, title, note, due, repeat, list, important, steps = steps ?? [], today };
        Workspace Add(object data, Workspace? s = null) => Do(s ?? new(), "tasks.save", data);
        string Titles(Workspace s) => string.Concat(s.Tasks.Items.Select(t => t.Title));

        reject(() => Add(New(" ")), "refuse a task without a title");
        reject(() => Add(New(new string('x', 161))), "refuse a title that is too long");
        reject(() => Add(New(note: new string('x', 2001))), "refuse a note that is too long");
        reject(() => Add(New(list: new string('x', 41))), "refuse a list name that is too long");
        foreach (var due in new[] { "11/03/2026", "2026-02-30", "1999-12-31", "9999-12-31", "soon" }) reject(() => Add(New(due: due)), "refuse the day " + due);
        reject(() => Add(New(repeat: "yearly")), "refuse an unknown repeat");
        reject(() => Add(New(id: "gone")), "refuse to edit a missing task");
        reject(() => Add(New(steps: [new { text = " ", done = false }])), "refuse an empty step");
        reject(() => Add(New(steps: [.. Enumerable.Range(0, 31).Select(i => new { text = "s" + i, done = false })])), "refuse too many steps");
        reject(() => Do(new(), "tasks.unknown", new { }), "refuse an unknown task command");
        reject(() => Do(Add(New()), "tasks.unknown", new { id = Add(New()).Tasks.Items[0].Id }), "refuse an unknown command for a task");

        var s = Add(New(due: "2026-03-13", list: "Home", important: true, note: "Use the new account", steps: [new { id = "a", text = "Check amount", done = false }, new { id = "a", text = "Send", done = true }]));
        var task = s.Tasks.Items.Single();
        check(task is { Title: "Pay rent", Due: "2026-03-13", Planned: null, List: "Home", Important: true, Repeat: "none", MonthDay: null, Steps: [{ Id: "a", Done: false }, { Done: true }] } && task.Steps[1].Id != "a", "save a task with steps");
        check(Add(New(today: true)).Tasks.Items[0].Planned == "2026-03-11", "choose a new task for today");
        check(Add(New(list: "home"), s).Tasks.Items[1].List == "Home", "one list whatever its spelling");
        var edited = Do(s, "tasks.save", New("Pay", task.Id, list: "HOME"));
        check(edited.Tasks.Items.Single() is { Title: "Pay", Due: null, List: "HOME" }, "edit a task and the spelling of its own list");
        s = Do(s, "tasks.step", new { id = task.Id, step = "a", value = true });
        check(s.Tasks.Items[0].Steps.All(x => x.Done), "tick a step");
        reject(() => Do(s, "tasks.step", new { id = task.Id, step = "zz", value = true }), "refuse a missing step");
        check(!Do(s, "tasks.important", new { id = task.Id, value = false }).Tasks.Items[0].Important, "change importance");
        var chosen = Do(s, "tasks.today", new { id = task.Id, value = true });
        check(chosen.Tasks.Items[0].Planned == "2026-03-11" && Do(chosen, "tasks.today", new { id = task.Id, value = false }).Tasks.Items[0].Planned == null, "choose for today and take it back");
        check(Do(Do(chosen, "tasks.today", new { id = task.Id, value = false }), "tasks.today", new { id = task.Id, value = true }, now.AddHours(14)).Tasks.Items[0].Planned == "2026-03-12", "after midnight today is the next day");

        // Moved to a later day, a task leaves Today.
        check(Do(chosen, "tasks.save", New("Pay", task.Id, "2026-03-20")).Tasks.Items[0].Planned == null, "a task moved to later is no longer chosen for today");
        check(Do(chosen, "tasks.save", New("Pay", task.Id, "2026-03-13")).Tasks.Items[0].Planned == "2026-03-11", "a new name keeps the choice for today");

        // Rename a list.
        var lists = Add(New("C", list: "Work"), Add(New("B", list: "Home"), Add(New("A", list: "Home"))));
        lists = Do(lists, "tasks.done", new { id = lists.Tasks.Items[0].Id, value = true });
        string Lists(Workspace w) => string.Join(",", w.Tasks.Items.Select(t => t.List));
        check(Lists(Do(lists, "tasks.list", new { list = "home", name = " House " })) == "House,House,Work", "rename a list, also for completed tasks");
        check(Lists(Do(lists, "tasks.list", new { list = "Home", name = "HOME" })) == "HOME,HOME,Work", "change only the spelling");
        check(Lists(Do(lists, "tasks.list", new { list = "Home", name = "work" })) == "Work,Work,Work", "a name in use joins the lists");
        check(ReferenceEquals(lists, Do(lists, "tasks.list", new { list = "Home", name = "Home" })), "the same name changes nothing");
        foreach (var bad in new[] { "", " ", new string('x', 41) }) reject(() => Do(lists, "tasks.list", new { list = "Home", name = bad }), "refuse a list name without sense");
        reject(() => Do(lists, "tasks.list", new { list = "Gone", name = "Home" }), "refuse to rename a missing list");

        // Completing and taking it back.
        var done = Do(s, "tasks.done", new { id = task.Id, value = true });
        check(done.Tasks.Items.Single() is { Next: null } d && d.Done == now, "complete a task");
        check(ReferenceEquals(done, Do(done, "tasks.done", new { id = task.Id, value = true })), "a second click changes nothing");
        reject(() => Do(done, "tasks.save", New(id: task.Id)), "a completed task is not edited");
        reject(() => Do(done, "tasks.today", new { id = task.Id, value = true }), "a completed task is not chosen for today");
        check(Do(done, "tasks.done", new { id = task.Id, value = false }).Tasks.Items.Single().Done == null, "reopen a task");
        reject(() => Do(new(), "tasks.done", new { id = "gone", value = true }), "refuse to complete a missing task");

        // The day the next one falls on.
        string After(string due, string today, string repeat, int? own = null) => Tasks.Following(DateOnly.Parse(due), DateOnly.Parse(today), repeat, own).ToString("yyyy-MM-dd");
        foreach (var (due, today, repeat, own, next) in new (string, string, string, int?, string)[]
        {
            ("2026-03-11", "2026-03-11", "daily", null, "2026-03-12"), ("2026-03-01", "2026-03-11", "daily", null, "2026-03-12"), ("2026-03-12", "2026-03-11", "daily", null, "2026-03-13"),
            ("2026-12-31", "2026-12-31", "daily", null, "2027-01-01"),
            ("2026-03-13", "2026-03-13", "weekdays", null, "2026-03-16"), ("2026-03-13", "2026-03-14", "weekdays", null, "2026-03-16"), ("2026-03-11", "2026-03-11", "weekdays", null, "2026-03-12"),
            ("2026-03-11", "2026-03-11", "weekly", null, "2026-03-18"), ("2026-03-02", "2026-03-11", "weekly", null, "2026-03-16"), ("2026-03-04", "2026-03-11", "weekly", null, "2026-03-18"), ("2026-03-14", "2026-03-11", "weekly", null, "2026-03-21"),
            ("2026-03-28", "2026-03-28", "weekly", null, "2026-04-04"), // clocks change in between
            ("2026-03-11", "2026-03-11", "days2", null, "2026-03-13"), ("2026-03-08", "2026-03-11", "days2", null, "2026-03-12"), ("2026-03-13", "2026-03-11", "days2", null, "2026-03-15"),
            ("2026-03-11", "2026-03-11", "weeks2", null, "2026-03-25"), ("2026-02-20", "2026-03-11", "weeks2", null, "2026-03-20"), ("2026-12-28", "2026-12-28", "weeks2", null, "2027-01-11"),
            ("2026-01-31", "2026-01-31", "monthly", 31, "2026-02-28"), ("2026-02-28", "2026-02-28", "monthly", 31, "2026-03-31"), ("2026-03-31", "2026-03-31", "monthly", 31, "2026-04-30"),
            ("2028-01-31", "2028-01-31", "monthly", 31, "2028-02-29"), ("2028-02-29", "2028-02-29", "monthly", 29, "2028-03-29"), ("2026-12-31", "2026-12-31", "monthly", 31, "2027-01-31"),
            ("2026-01-15", "2026-03-11", "monthly", 15, "2026-03-15"), ("2026-01-05", "2026-03-11", "monthly", null, "2026-04-05"), ("2026-03-15", "2026-03-11", "monthly", 15, "2026-04-15"), ("2026-02-28", "2026-03-31", "monthly", 31, "2026-04-30")
        }) check(After(due, today, repeat, own) == next, $"{repeat} {due} done on {today} comes next on {next}");
        reject(() => After("2026-03-11", "2026-03-11", "none"), "a task that does not repeat has no next day");

        var month = Add(New(due: "2026-01-31", repeat: "monthly", steps: [new { id = "a", text = "Look up", done = true }]));
        var id = month.Tasks.Items[0].Id;
        check(month.Tasks.Items[0].MonthDay == 31, "remember the 31st");
        var feb = Do(month, "tasks.done", new { id, value = true }, now.AddDays(-39)); // 31 January
        check(feb.Tasks.Items is [{ Done: not null } old, { Due: "2026-02-28", MonthDay: 31, Done: null, Planned: null, Steps: [{ Done: false }] } fresh] && old.Next == fresh.Id && fresh.Id != id, "completing creates the next one with open steps");
        var renamed = Do(feb, "tasks.save", New("Rent", feb.Tasks.Items[1].Id, "2026-02-28", "monthly"));
        check(renamed.Tasks.Items[1].MonthDay == 31, "renaming in February keeps the 31st");
        check(Do(feb, "tasks.save", New("Rent", feb.Tasks.Items[1].Id, "2026-02-27", "monthly")).Tasks.Items[1].MonthDay == 27, "a new day replaces the 31st");
        check(Do(feb, "tasks.done", new { id, value = false }).Tasks.Items.Single() is { Due: "2026-01-31", Repeat: "monthly", Done: null, Next: null, Steps: [{ Done: true }] }, "taking it back removes the next one");
        check(Do(renamed, "tasks.done", new { id, value = false }).Tasks.Items is [{ Repeat: "none", MonthDay: null, Done: null }, { Title: "Rent", Repeat: "monthly" }], "a next one that was changed stays, and only it repeats");
        var both = Do(feb, "tasks.done", new { id = feb.Tasks.Items[1].Id, value = true });
        check(both.Tasks.Items.Count(t => t.Done == null) == 1 && both.Tasks.Items[2].Due == "2026-03-31", "the 31st comes back in March");
        check(Do(both, "tasks.done", new { id, value = false }).Tasks.Items.Count(t => t.Done == null && t.Repeat != "none") == 1, "reopening an old one never makes two series");
        check(Add(New(repeat: "daily")).Tasks.Items[0].Due == "2026-03-11", "a routine without a day starts today");
        check(Add(New(due: "2026-03-14", repeat: "weekdays")).Tasks.Items[0].Due == "2026-03-16", "weekdays start on a weekday");

        // Order.
        var list = Add(New("C"), Add(New("B"), Add(New("A"))));
        string Of(string title) => list.Tasks.Items.Single(t => t.Title == title).Id;
        check(Titles(Do(list, "tasks.move", new { id = Of("C"), to = Of("A"), after = false })) == "CAB", "move to the top");
        check(Titles(Do(list, "tasks.move", new { id = Of("A"), to = Of("B"), after = true })) == "BAC", "move down");
        check(ReferenceEquals(list, Do(list, "tasks.move", new { id = Of("A"), to = Of("B"), after = false })), "the same place changes nothing");
        check(ReferenceEquals(list, Do(list, "tasks.move", new { id = Of("A"), to = Of("A"), after = true })), "a task cannot move next to itself");
        reject(() => Do(list, "tasks.move", new { id = Of("A"), to = "gone", after = true }), "refuse to move next to a missing task");

        // Delete and bring back.
        var middle = list.Tasks.Items[1];
        var less = Do(list, "tasks.delete", new { id = middle.Id });
        check(Titles(less) == "AC" && Titles(Do(less, "tasks.restore", new { task = middle, index = 1 })) == "ABC", "undo a delete in the same place");
        check(Titles(Do(less, "tasks.restore", new { task = middle, index = 99 })) == "ACB", "a place that is gone becomes the end");
        check(ReferenceEquals(list, Do(list, "tasks.restore", new { task = middle, index = 0 })), "bring back only once");
        reject(() => Do(less, "tasks.restore", new { task = middle with { Title = "" }, index = 0 }), "refuse to bring back something that is not a task");
        check(Do(less, "tasks.restore", new { task = middle with { Due = "x", Repeat = "weekly", Steps = null! }, index = 0 }).Tasks.Items[0] is { Due: null, Repeat: "none", Steps.Length: 0 }, "clean what the page brings back");

        // Limits.
        var full = new Workspace { Tasks = new() { Items = [.. Enumerable.Range(0, Tasks.Most).Select(i => task with { Id = "t" + i })] } };
        reject(() => Add(New(), full), "limit the open tasks");
        var space = Do(full, "tasks.done", new { id = "t0", value = true });
        check(Add(New(), space).Tasks.Items.Length == Tasks.Most + 1, "a completed task makes room");
        reject(() => Do(Add(New(), space), "tasks.done", new { id = "t0", value = false }), "reopening respects the limit");
        reject(() => Do(full, "tasks.restore", new { task, index = 0 }), "bringing back respects the limit");
        var log = new Workspace { Tasks = new() { Items = [.. Enumerable.Range(0, Tasks.MostDone).Select(i => task with { Id = "d" + i, Done = now.AddMinutes(i - 9999) }), task with { Id = "last" }] } };
        log = Do(log, "tasks.done", new { id = "last", value = true });
        check(log.Tasks.Items.Length == Tasks.MostDone && log.Tasks.Items.All(t => t.Id != "d0") && log.Tasks.Items[^1].Id == "last", "keep the latest completed tasks");
        check(Do(Add(New(), log), "tasks.clear", new { }).Tasks.Items.Single().Done == null && ReferenceEquals(list, Do(list, "tasks.clear", new { })), "clear completed tasks and nothing else");

        var folder = Path.Combine(Path.GetTempPath(), Path.GetRandomFileName());
        Directory.CreateDirectory(folder);
        try
        {
            var file = Path.Combine(folder, "backup.json");
            LocalStore.Export(feb, file);
            var back = LocalStore.Import(file, s).Tasks.Items;
            check(back.Length == 2 && back[0].Done == feb.Tasks.Items[0].Done && back[1] is { MonthDay: 31, Steps: [{ Text: "Look up" }] }, "back up open and completed tasks");
            const string start = """{"version":1,"settings":{},"reminders":[],"notes":[],"presets":[]""";
            File.WriteAllText(file, start + "}");
            check(LocalStore.Import(file, s).Tasks.Items.Single().Id == task.Id, "an older backup leaves tasks alone");
            File.WriteAllText(file, start + ""","tasks":{"items":[null,{"id":"a"},{"id":"b","title":"Odd","note":null,"list":"  ","due":"2026-02-31","repeat":"monthly","monthDay":99,"planned":"later","steps":[null,{"id":"s","text":""},{"id":"k","text":"Keep"},{"id":"k","text":"Twice"}],"next":"x"},{"id":"b","title":"Twice"},{"id":"c","title":"Fine","due":"2026-04-10","repeat":"monthly","monthDay":31},{"id":"d","title":"Feb","due":"2026-02-28","repeat":"monthly","monthDay":31}]}}""");
            var repaired = LocalStore.Import(file, new()).Tasks.Items;
            check(repaired is [{ Id: "b", Note: "", List: "", Due: null, Repeat: "none", MonthDay: null, Planned: null, Next: null, Steps: [{ Text: "Keep" }] }, { Id: "c", MonthDay: 10 }, { Id: "d", MonthDay: 31 }], "drop invalid parts of tasks");
            var big = new TaskBook { Items = [.. Enumerable.Range(0, 600).Select(i => task with { Id = "o" + i }), .. Enumerable.Range(0, 300).Select(i => task with { Id = "d" + i, Done = now.AddMinutes(i) })] };
            check(Tasks.Clean(big).Items is { Length: Tasks.Most + Tasks.MostDone } kept && kept[^1].Id == "d299" && Tasks.Clean(null).Items.Length == 0, "limit tasks from a backup");
            File.WriteAllText(Path.Combine(folder, "workspace.json"), """{"version":1,"settings":{}}""");
            var store = new LocalStore(folder);
            check(store.Current.Tasks.Items.Length == 0, "open a workspace from before tasks");
            store.Commit(feb);
            check(new LocalStore(folder).Current.Tasks.Items is [{ Done: not null }, { MonthDay: 31 }], "tasks survive a restart");
            File.WriteAllText(Path.Combine(folder, "workspace.json"), """{"version":1,"settings":{},"tasks":{"items":null}}""");
            check(new LocalStore(folder).Current.Alerts[0].Title == "Workspace recovered", "tasks without a list are a damaged file");
        }
        finally { Directory.Delete(folder, true); }
    }
}
