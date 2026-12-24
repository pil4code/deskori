using System.Globalization;
using System.Text.Json;

namespace Deskori.Core;

/// <summary>What a habit asks for from one day on. Kept as history, so a new goal never rewrites the past.</summary>
/// <param name="Days">Weekdays with Sunday as 0. Empty while the habit is archived.</param>
public record HabitPlan(string From, int[] Days, int Target);
/// <param name="Log">Local dates (yyyy-MM-dd) with how often it was done.</param>
/// <param name="Nudge">A local HH:mm time, or nothing.</param>
/// <param name="Nudged">The last local date a nudge was shown or was not needed.</param>
/// <param name="Resting">The weekdays to come back to when an archived habit is restored.</param>
public record Habit(string Id, string Name, string Icon, string Accent, HabitPlan[] Plans, Dictionary<string, int> Log,
    string? Nudge = null, bool Archived = false, string? Nudged = null, int[]? Resting = null);

public static class Habits
{
    public const int Most = 40, MostTarget = 99, KeepDays = 731, EditDays = 7;
    public static readonly string[] Icons = ["flame", "water", "book", "walk", "gym", "sleep", "pill", "heart", "music", "leaf", "pen", "brain"];

    private static string Key(DateOnly day) => day.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
    private static bool Day(string? text, out DateOnly day) =>
        DateOnly.TryParseExact(text, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out day);
    private static bool Time(string? text, out TimeOnly time) =>
        TimeOnly.TryParseExact(text, "HH:mm", CultureInfo.InvariantCulture, DateTimeStyles.None, out time);

    /// <summary>The plan of that day. Days before the first plan use the first one.</summary>
    public static HabitPlan PlanOn(Habit habit, string day) =>
        habit.Plans.LastOrDefault(p => string.CompareOrdinal(p.From, day) <= 0) ?? habit.Plans[0];

    private static HabitPlan[] Replan(HabitPlan[] plans, HabitPlan next)
    {
        var last = plans.LastOrDefault();
        if (last != null && last.Target == next.Target && last.Days.SequenceEqual(next.Days)) return plans;
        // Several changes on one day count as one.
        return [.. plans.Where(p => string.CompareOrdinal(p.From, next.From) < 0).TakeLast(99), next];
    }

    public static Workspace Apply(Workspace s, string command, JsonElement p, DateTimeOffset now)
    {
        var id = p.Text("id", 64, false);
        var today = DateOnly.FromDateTime(now.DateTime);
        var habit = s.Habits.SingleOrDefault(h => h.Id == id);
        if (habit == null && (command != "habit.save" || id != "")) throw new InvalidOperationException("That habit is no longer available.");
        // A time that has already passed today starts tomorrow, not the moment it is saved.
        string? Skip(string? nudge) => Time(nudge, out var at) && at <= TimeOnly.FromDateTime(now.DateTime) ? Key(today) : null;
        Workspace With(Habit next) => s with { Habits = s.Habits.Select(h => h.Id == id ? next : h).ToArray() };
        switch (command)
        {
            case "habit.save":
            {
                var name = p.Text("name", 60);
                string icon = p.Text("icon", 20), accent = p.Text("accent", 20);
                var days = p.GetProperty("days").EnumerateArray().Select(d => d.GetInt32()).Distinct().Order().ToArray();
                int target = p.GetProperty("target").GetInt32();
                var nudge = p.Text("nudge", 5, false);
                if (!Icons.Contains(icon) || accent is not ("iris" or "aqua" or "peach" or "pink" or "blue")) throw new ArgumentException("Choose an icon and a color.");
                if (days.Length == 0 || days.Any(d => d is < 0 or > 6)) throw new ArgumentException("Choose at least one day.");
                if (target is < 1 or > MostTarget) throw new ArgumentException($"Choose a daily goal from 1 to {MostTarget}.");
                if (nudge != "" && !Time(nudge, out _)) throw new ArgumentException("Choose a time for the nudge.");
                HabitPlan plan = new(Key(today), days, target);
                if (habit == null)
                {
                    if (s.Habits.Length >= Most) throw new ArgumentException($"You can keep up to {Most} habits.");
                    return s with { Habits = [.. s.Habits, new(Workspace.Id(), name, icon, accent, [plan], [], nudge == "" ? null : nudge, false, Skip(nudge))] };
                }
                if (habit.Archived) throw new InvalidOperationException("Restore this habit before you edit it.");
                // Nor does a new day or goal nudge at once when the time has passed.
                bool moved = (habit.Nudge ?? "") != nudge;
                return With(habit with { Name = name, Icon = icon, Accent = accent, Plans = Replan(habit.Plans, plan),
                    Nudge = nudge == "" ? null : nudge, Nudged = Skip(nudge) ?? (moved ? null : habit.Nudged) });
            }
            case "habit.tick":
            {
                var date = p.Text("date", 10);
                if (habit!.Archived || !Day(date, out var day) || day > today || day < today.AddDays(-EditDays))
                    throw new ArgumentException($"You can change today and the {EditDays} days before it.");
                int goal = PlanOn(habit, date).Target, old = habit.Log.GetValueOrDefault(date), count;
                if (p.TryGetProperty("done", out var done)) count = done.GetBoolean() ? Math.Max(old, goal) : 0;
                else
                {
                    int by = p.GetProperty("by").GetInt32();
                    if (by is not (1 or -1)) throw new ArgumentException("Change the count by one.");
                    count = Math.Clamp(old + by, 0, 999);
                }
                var oldest = Key(today.AddDays(-KeepDays));
                var log = new Dictionary<string, int>(habit.Log.Where(e => string.CompareOrdinal(e.Key, oldest) >= 0));
                if (count == 0) log.Remove(date); else log[date] = count;
                var next = With(habit with { Log = log, Nudged = Skip(habit.Nudge) ?? habit.Nudged }); // unticking late does not nudge at once
                return day == today && count >= goal && s.Alerts.Any(a => a.Related == id && !a.Read)
                    ? next with { Alerts = s.Alerts.Select(a => a.Related == id ? a with { Read = true } : a).ToArray() } : next;
            }
            case "habit.move":
            {
                var list = s.Habits.ToArray();
                int step = p.GetProperty("by").GetInt32() < 0 ? -1 : 1, from = Array.IndexOf(list, habit), to = from + step;
                while (to >= 0 && to < list.Length && list[to].Archived) to += step;
                if (habit!.Archived || to < 0 || to >= list.Length) return s;
                (list[from], list[to]) = (list[to], list[from]);
                return s with { Habits = list };
            }
            case "habit.archive":
            {
                bool value = p.GetProperty("value").GetBoolean();
                if (habit!.Archived == value) return s;
                // No day is planned while it rests, so a pause does not break the streak.
                var used = habit.Plans[^1];
                return With(habit with { Archived = value, Nudged = value ? habit.Nudged : Skip(habit.Nudge), Resting = value ? used.Days : null,
                    Plans = Replan(habit.Plans, new(Key(today), value ? [] : habit.Resting ?? [0, 1, 2, 3, 4, 5, 6], used.Target)) });
            }
            case "habit.delete": return s with { Habits = s.Habits.Where(h => h.Id != id).ToArray() };
            default: throw new ArgumentException("Unknown command.");
        }
    }

    /// <summary>One nudge per day, at the chosen time or as soon as the PC is awake after it, and only while the habit is still open.</summary>
    public static Workspace Tick(Workspace s, DateTimeOffset now, TimeZoneInfo? zone = null)
    {
        if (!Array.Exists(s.Habits, h => h is { Nudge: not null, Archived: false })) return s;
        var local = TimeZoneInfo.ConvertTime(now, zone ?? TimeZoneInfo.Local).DateTime;
        var day = DateOnly.FromDateTime(local);
        string today = Key(day), tomorrow = Key(day.AddDays(1));
        foreach (var habit in s.Habits)
        {
            // Tomorrow's date is possible after flying west. That day had its nudge.
            if (habit.Archived || !Time(habit.Nudge, out var at) || TimeOnly.FromDateTime(local) < at || habit.Nudged == today || habit.Nudged == tomorrow) continue;
            var plan = PlanOn(habit, today);
            int count = habit.Log.GetValueOrDefault(today);
            if (!plan.Days.Contains((int)day.DayOfWeek) || count >= plan.Target) continue;
            s = s with { Habits = s.Habits.Select(h => h.Id == habit.Id ? h with { Nudged = today } : h).ToArray() };
            s = s.Notify("habit", habit.Name, plan.Target > 1 ? $"{count} of {plan.Target} so far today." : "Not ticked off yet today.", now, habit.Id);
        }
        return s;
    }

    /// <summary>Checks habits from a backup. Damaged parts are left out.</summary>
    public static Habit[] Clean(Habit[] items, DateTimeOffset now)
    {
        var today = DateOnly.FromDateTime(now.DateTime);
        string oldest = Key(today.AddDays(-KeepDays)), newest = Key(today.AddDays(1));
        var result = new List<Habit>();
        foreach (var h in items)
        {
            if (result.Count == Most) break;
            if (h is not { Id.Length: > 0 and <= 64, Plans: not null, Log: not null } || string.IsNullOrWhiteSpace(h.Name) || h.Name.Length > 60 || h.Name.Contains('\0') ||
                result.Any(r => r.Id == h.Id)) continue;
            var plans = h.Plans.Where(x => x is { Days: not null, Target: >= 1 and <= MostTarget } && Day(x.From, out _) && x.Days.All(d => d is >= 0 and <= 6))
                .Select(x => x with { Days = x.Days.Distinct().Order().ToArray() })
                .DistinctBy(x => x.From).OrderBy(x => x.From, StringComparer.Ordinal).TakeLast(100).ToArray();
            if (plans.Length == 0 || !h.Archived && plans[^1].Days.Length == 0) continue;
            result.Add(h with
            {
                Icon = Icons.Contains(h.Icon) ? h.Icon : Icons[0],
                Accent = h.Accent is "iris" or "aqua" or "peach" or "pink" or "blue" ? h.Accent : "iris",
                Plans = plans, Nudge = Time(h.Nudge, out _) ? h.Nudge : null, Nudged = Day(h.Nudged, out _) ? h.Nudged : null,
                Resting = h.Archived && h.Resting is { Length: > 0 } rest && rest.All(d => d is >= 0 and <= 6) ? rest.Distinct().Order().ToArray() : null,
                Log = new(h.Log.Where(e => e.Value is >= 1 and <= 999 && Day(e.Key, out _) &&
                    string.CompareOrdinal(e.Key, oldest) >= 0 && string.CompareOrdinal(e.Key, newest) <= 0))
            });
        }
        return [.. result];
    }
}
