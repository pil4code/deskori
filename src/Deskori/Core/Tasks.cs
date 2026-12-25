using System.Globalization;
using System.Text.Json;

namespace Deskori.Core;

public record TaskStep(string Id, string Text, bool Done = false);
/// <param name="Due">A local date (yyyy-MM-dd), or nothing. Tasks never have a time.</param>
/// <param name="Planned">The local date it was chosen for that day by hand. It stays in Today until it is done.</param>
/// <param name="List">The name of its list, or empty. A list exists as long as a task is in it.</param>
/// <param name="MonthDay">The day a monthly task belongs to, so the 31st comes back after a short month.</param>
/// <param name="Next">The task that followed when this repeating one was completed.</param>
public record Todo(string Id, string Title, string Note, string? Due, string? Planned, bool Important, string List,
    TaskStep[] Steps, string Repeat = "none", int? MonthDay = null, DateTimeOffset? Done = null, string? Next = null);
/// <summary>All tasks in the order the person gave them. Completed ones keep their place, so reopening puts them back.</summary>
public record TaskBook
{
    public Todo[] Items { get; init; } = [];
}

public static class Tasks
{
    public const int Most = 500, MostDone = 200, MostSteps = 30, TitleLength = 160, NoteLength = 2000, ListLength = 40;
    private static readonly DateOnly first = new(2000, 1, 1), last = new(2199, 12, 31);

    private static string Key(DateOnly day) => day.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
    private static bool Day(string? text, out DateOnly day) =>
        DateOnly.TryParseExact(text, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out day) && day >= first && day <= last;
    private static bool Interval(string? repeat) => repeat is "none" or "daily" or "days2" or "weekdays" or "weekly" or "weeks2" or "monthly";
    private static bool Weekend(DateOnly day) => day.DayOfWeek is DayOfWeek.Saturday or DayOfWeek.Sunday;
    private static DateOnly Workday(DateOnly day)
    {
        while (Weekend(day)) day = day.AddDays(1);
        return day;
    }

    /// <summary>The first matching day after both the old one and today, so a task done late does not come back overdue.</summary>
    public static DateOnly Following(DateOnly due, DateOnly today, string repeat, int? monthDay = null)
    {
        var after = due > today ? due : today;
        switch (repeat)
        {
            case "daily": return after.AddDays(1);
            case "weekdays": return Workday(after.AddDays(1));
            case "days2":
            case "weekly":
            case "weeks2":
                int step = repeat == "days2" ? 2 : repeat == "weekly" ? 7 : 14;
                return due.AddDays(((after.DayNumber - due.DayNumber) / step + 1) * step);
            case "monthly":
            {
                int own = monthDay ?? due.Day;
                for (var month = new DateOnly(after.Year, after.Month, 1); ; month = month.AddMonths(1))
                {
                    var day = month.AddDays(Math.Min(own, DateTime.DaysInMonth(month.Year, month.Month)) - 1);
                    if (day > after) return day;
                }
            }
            default: throw new ArgumentException("Choose a valid repeat interval.");
        }
    }

    private static Todo? Renew(Todo task, DateOnly today, string id) => task.Repeat != "none" && Day(task.Due, out var due)
        ? task with { Id = id, Due = Key(Following(due, today, task.Repeat, task.MonthDay)), Planned = null, Done = null, Next = null,
            Steps = task.Steps.Select(x => x with { Done = false }).ToArray() } : null;
    private static bool Same(Todo a, Todo? b) => b != null && a with { Steps = b.Steps } == b && a.Steps.SequenceEqual(b.Steps);

    /// <summary>Only the latest completed tasks are kept.</summary>
    private static Workspace With(Workspace s, IEnumerable<Todo> items)
    {
        var list = items.ToArray();
        var old = list.Where(t => t.Done != null).OrderByDescending(t => t.Done).Skip(MostDone).Select(t => t.Id).ToHashSet();
        return s with { Tasks = s.Tasks with { Items = old.Count == 0 ? list : [.. list.Where(t => !old.Contains(t.Id))] } };
    }

    private static void Room(IEnumerable<Todo> items)
    {
        if (items.Count(t => t.Done == null) >= Most) throw new ArgumentException($"You can keep up to {Most} open tasks. Complete or delete some first.");
    }

    public static Workspace Apply(Workspace s, string command, JsonElement p, DateTimeOffset now)
    {
        var today = DateOnly.FromDateTime(now.DateTime);
        var items = s.Tasks.Items;
        if (command == "tasks.clear") return items.Any(t => t.Done != null) ? With(s, items.Where(t => t.Done == null)) : s;
        if (command == "tasks.restore")
        {
            var task = Clean(new() { Items = [p.GetProperty("task").Read<Todo>()] }).Items.SingleOrDefault() ?? throw new ArgumentException("This task cannot be brought back.");
            if (items.Any(t => t.Id == task.Id)) return s;
            if (task.Done == null) Room(items);
            int at = Math.Clamp(p.GetProperty("index").GetInt32(), 0, items.Length);
            return With(s, [.. items[..at], task, .. items[at..]]);
        }
        if (command == "tasks.list")
        {
            string old = p.Text("list", ListLength), name = p.Text("name", ListLength);
            bool Is(Todo t, string list) => t.List.Equals(list, StringComparison.OrdinalIgnoreCase);
            if (!items.Any(t => Is(t, old))) throw new InvalidOperationException("That list is no longer available.");
            // A name already in use joins the two lists and keeps its spelling.
            name = items.FirstOrDefault(t => Is(t, name) && !Is(t, old))?.List ?? name;
            return items.All(t => !Is(t, old) || t.List == name) ? s : With(s, items.Select(t => Is(t, old) ? t with { List = name } : t));
        }
        var id = p.Text("id", 64, false);
        var item = items.SingleOrDefault(t => t.Id == id);
        if (item == null && (command != "tasks.save" || id != "")) throw new InvalidOperationException("That task is no longer available.");
        Workspace Put(Todo next) => With(s, items.Select(t => t.Id == id ? next : t));
        Todo Open() => item is { Done: null } ? item : throw new InvalidOperationException("Reopen this task before you change it.");
        switch (command)
        {
            case "tasks.save":
            {
                string title = p.Text("title", TitleLength), note = p.Text("note", NoteLength, false), list = p.Text("list", ListLength, false);
                string due = p.Text("due", 10, false), repeat = p.Text("repeat", 10);
                if (due != "" && !Day(due, out _)) throw new ArgumentException("Choose a valid day.");
                if (!Interval(repeat)) throw new ArgumentException("Choose a valid repeat interval.");
                if (repeat != "none" && due == "") due = Key(today); // a routine has to start somewhere
                if (repeat == "weekdays") { Day(due, out var start); due = Key(Workday(start)); }
                var steps = new List<TaskStep>();
                foreach (var step in p.GetProperty("steps").EnumerateArray())
                {
                    if (steps.Count == MostSteps) throw new ArgumentException($"A task can have up to {MostSteps} steps.");
                    var key = step.Text("id", 64, false);
                    steps.Add(new(key == "" || steps.Any(x => x.Id == key) ? Workspace.Id() : key, step.Text("text", TitleLength), step.GetProperty("done").GetBoolean()));
                }
                // "#home" and "Home" are one list. The spelling already in use stays.
                list = items.FirstOrDefault(t => t.Id != id && t.List.Equals(list, StringComparison.OrdinalIgnoreCase))?.List ?? list;
                bool important = p.GetProperty("important").GetBoolean();
                Day(due, out var day);
                // Editing only the name in February keeps the 31st.
                int? monthDay = repeat != "monthly" ? null : item is { Repeat: "monthly", MonthDay: { } own } && item.Due == due ? own : day.Day;
                if (item == null)
                {
                    Room(items);
                    bool chosen = p.TryGetProperty("today", out var pick) && pick.GetBoolean();
                    return With(s, [.. items, new(Workspace.Id(), title, note, due == "" ? null : due, chosen ? Key(today) : null, important, list, [.. steps], repeat, monthDay)]);
                }
                // Moved to a later day, it is no longer meant for the day it was chosen for.
                bool later = due != (item.Due ?? "") && string.CompareOrdinal(due, Key(today)) > 0;
                return Put(Open() with { Title = title, Note = note, Due = due == "" ? null : due, Planned = later ? null : item.Planned, Important = important, List = list, Steps = [.. steps], Repeat = repeat, MonthDay = monthDay });
            }
            case "tasks.done":
            {
                bool value = p.GetProperty("value").GetBoolean();
                if (value == (item!.Done != null)) return s;
                if (value)
                {
                    var next = Renew(item, today, Workspace.Id());
                    var done = item with { Done = now, Next = next?.Id };
                    return With(s, items.SelectMany(t => t.Id != id ? [t] : next == null ? new[] { done } : [done, next]));
                }
                var open = item with { Done = null, Next = null };
                IEnumerable<Todo> rest = items;
                if (item.Repeat != "none")
                {
                    // Taking it back also takes back the next one, unless that was changed meanwhile. Then this one no longer repeats.
                    var next = items.FirstOrDefault(t => t.Id == item.Next);
                    if (next != null && Same(next, Renew(item, DateOnly.FromDateTime(item.Done!.Value.DateTime), next.Id))) rest = items.Where(t => t.Id != next.Id);
                    else open = open with { Repeat = "none", MonthDay = null };
                }
                Room(rest);
                return With(s, rest.Select(t => t.Id == id ? open : t));
            }
            case "tasks.step":
            {
                var key = p.Text("step", 64);
                bool value = p.GetProperty("value").GetBoolean();
                if (!Open().Steps.Any(x => x.Id == key)) throw new InvalidOperationException("That step is no longer available.");
                return Put(item! with { Steps = item.Steps.Select(x => x.Id == key ? x with { Done = value } : x).ToArray() });
            }
            case "tasks.important": return Put(Open() with { Important = p.GetProperty("value").GetBoolean() });
            case "tasks.today": return Put(Open() with { Planned = p.GetProperty("value").GetBoolean() ? Key(today) : null });
            case "tasks.move":
            {
                var to = p.Text("to", 64);
                bool after = p.GetProperty("after").GetBoolean();
                if (to == id) return s;
                var list = items.Where(t => t.Id != id).ToList();
                int at = list.FindIndex(t => t.Id == to);
                if (at < 0) throw new InvalidOperationException("The list has changed. Try again.");
                list.Insert(after ? at + 1 : at, item!);
                return list.SequenceEqual(items) ? s : With(s, list);
            }
            case "tasks.delete": return With(s, items.Where(t => t.Id != id));
            default: throw new ArgumentException("This action is not available.");
        }
    }

    /// <summary>Checks tasks from a backup. Damaged parts are left out.</summary>
    public static TaskBook Clean(TaskBook? book)
    {
        static bool Line(string? text, int limit) => !string.IsNullOrWhiteSpace(text) && text.Length <= limit && !text.Contains('\0');
        var result = new List<Todo>();
        var ids = new HashSet<string>();
        int open = 0;
        foreach (var t in book?.Items ?? [])
        {
            if (t == null || !Line(t.Id, 64) || !Line(t.Title, TitleLength) || ids.Contains(t.Id) || t.Done == null && open == Most) continue;
            ids.Add(t.Id);
            if (t.Done == null) open++;
            bool dated = Day(t.Due, out var due), repeats = dated && t.Repeat != "none" && Interval(t.Repeat);
            result.Add(t with
            {
                Note = t.Note is { Length: <= NoteLength } note && !note.Contains('\0') ? note : "",
                List = Line(t.List, ListLength) ? t.List.Trim() : "",
                Due = dated ? t.Due : null, Planned = Day(t.Planned, out _) ? t.Planned : null,
                Repeat = repeats ? t.Repeat : "none",
                MonthDay = repeats && t.Repeat == "monthly" ? t.MonthDay is >= 1 and <= 31 && Math.Min(t.MonthDay.Value, DateTime.DaysInMonth(due.Year, due.Month)) == due.Day ? t.MonthDay : due.Day : null,
                Next = t.Done != null && Line(t.Next, 64) ? t.Next : null,
                Steps = (t.Steps ?? []).Where(x => x != null && Line(x.Id, 64) && Line(x.Text, TitleLength)).DistinctBy(x => x.Id).Take(MostSteps).ToArray()
            });
        }
        return With(new(), result).Tasks;
    }
}
