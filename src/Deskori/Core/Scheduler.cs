namespace Deskori.Core;

public static class Scheduler
{
    public static DateTimeOffset Next(DateTimeOffset due, DateTimeOffset now, string repeat, TimeZoneInfo zone, TimeSpan? at = null)
    {
        var original = TimeZoneInfo.ConvertTime(due, zone).DateTime;
        var day = TimeZoneInfo.ConvertTime(now, zone).Date;
        if (day < original.Date) day = original.Date;
        var time = at is { Ticks: >= 0 and < TimeSpan.TicksPerDay } own ? own : original.TimeOfDay;
        while (true)
        {
            var allowed = repeat switch
            {
                "daily" => true,
                "weekdays" => day.DayOfWeek is not (DayOfWeek.Saturday or DayOfWeek.Sunday),
                "weekly" => day.DayOfWeek == original.DayOfWeek,
                _ => throw new ArgumentException("Choose a valid repeat interval.")
            };
            if (allowed)
            {
                var candidate = day + time;
                // Local clocks can skip a whole hour in spring. Alert at the first valid minute.
                while (zone.IsInvalidTime(candidate)) candidate = candidate.AddMinutes(1);
                var result = new DateTimeOffset(candidate, zone.GetUtcOffset(candidate));
                if (result > now && result.Date > original.Date) return result;
            }
            day = day.AddDays(1);
        }
    }

    public static Workspace Tick(Workspace state, DateTimeOffset now, TimeZoneInfo? zone = null)
    {
        Reminder[]? changed = null;
        for (int i = 0; i < state.Reminders.Length; i++)
        {
            var item = state.Reminders[i];
            if (item.Done) continue;
            bool scheduled = !item.Fired && item.Due <= now;
            bool snoozed = item.SnoozeUntil is { } wake && wake <= now;
            if (!scheduled && !snoozed) continue;
            var repeat = item.Repeat != "none";
            var (nextDue, at) = (item.Due, item.At);
            if (scheduled && repeat)
            {
                var here = zone ?? TimeZoneInfo.Local;
                nextDue = Next(item.Due, now, item.Repeat, here, item.At);
                var own = item.At ?? TimeZoneInfo.ConvertTime(item.Due, here).TimeOfDay;
                at = TimeZoneInfo.ConvertTime(nextDue, here).TimeOfDay == own ? null : own;
            }
            changed ??= [.. state.Reminders];
            changed[i] = item with { Fired = !repeat, Due = nextDue, SnoozeUntil = null, At = at };
            state = state.Notify("reminder", item.Title, snoozed ? "Snoozed reminder" : "Your reminder is due", now, item.Id);
        }
        if (changed != null) state = state with { Reminders = changed };
        if (state.Clock is { End: { } end } timer && end <= now)
        {
            bool focus = timer.Mode == "focus";
            state = state with
            {
                Clock = null,
                Sessions = [new(timer.Mode, timer.Seconds, end), .. state.Sessions.Take(499)]
            };
            state = state.Notify("focus", focus ? "Focus session complete" : "Break complete",
                focus ? "Time to take a break." : "Ready for another session?", now);
        }
        return state;
    }

    public static Workspace Timer(Workspace state, string action, string mode, int minutes, DateTimeOffset now)
    {
        var timer = state.Clock;
        return action switch
        {
            "start" when timer is null && mode is "focus" or "break" && minutes is >= 1 and <= 240
                => state with { Clock = new(mode, minutes * 60, minutes * 60, now.AddMinutes(minutes)) },
            "pause" when timer?.End is { } end && end > now
                => state with { Clock = timer with { End = null, Remaining = (int)Math.Ceiling((end - now).TotalSeconds) } },
            "resume" when timer is { End: null }
                => state with { Clock = timer with { End = now.AddSeconds(timer.Remaining) } },
            "stop" => state with { Clock = null },
            _ => throw new InvalidOperationException("The timer changed. Check its current state and try again.")
        };
    }
}
