using System.Globalization;
using System.Text.Json;

namespace Deskori.Core;

/// <param name="End">When it rings. Nothing while it is paused or done.</param>
/// <param name="Finished">When it last rang, until it is started again.</param>
public record Countdown(string Id, string Name, int Seconds, int Remaining, DateTimeOffset? End, bool Repeat = false, DateTimeOffset? Finished = null);
/// <param name="Since">Start of the current run. Nothing while it is stopped.</param>
/// <param name="Before">Milliseconds from earlier runs.</param>
/// <param name="Laps">Total milliseconds at the end of each lap.</param>
public record StopClock(DateTimeOffset? Since = null, long Before = 0, long[]? Laps = null)
{
    public long Total(DateTimeOffset now) => Before + (Since is { } since ? Math.Max(0, (long)(now - since).TotalMilliseconds) : 0);
}
public record ClockSet
{
    public Countdown[] Timers { get; init; } = [];
    public string[] Cities { get; init; } = [];
    public StopClock Watch { get; init; } = new();
}

/// <summary>Countdowns, stopwatch and city list. End times are saved, so nothing has to run in between.</summary>
public static class Clocks
{
    public const int MostTimers = 20, MostCities = 16, MostLaps = 200, Longest = 86400;
    private static readonly TimeSpan OnTime = TimeSpan.FromSeconds(20);

    public static string Length(int seconds)
    {
        int h = seconds / 3600, m = seconds % 3600 / 60, s = seconds % 60;
        return string.Join(" ", new[] { h > 0 ? h + " h" : "", m > 0 ? m + " min" : "", s > 0 ? s + " sec" : "" }.Where(t => t != ""));
    }

    private static DateTimeOffset After(DateTimeOffset now, int seconds) => now.AddSeconds(seconds);

    public static Workspace Apply(Workspace s, string command, JsonElement p, DateTimeOffset now)
    {
        var clocks = s.Clocks;
        var id = p.Text("id", 64, false);
        Countdown Timer() => clocks.Timers.SingleOrDefault(t => t.Id == id) ?? throw new InvalidOperationException("That timer is no longer available.");
        Workspace Set(ClockSet next) => s with { Clocks = next };
        Workspace With(Countdown next) => Set(clocks with { Timers = clocks.Timers.Select(t => t.Id == id ? next : t).ToArray() }) with
        {
            Alerts = s.Alerts.Any(a => a.Related == id && !a.Read) ? s.Alerts.Select(a => a.Related == id ? a with { Read = true } : a).ToArray() : s.Alerts
        };
        switch (command)
        {
            case "clock.start":
            {
                var name = p.Text("name", 60, false);
                int seconds = p.GetProperty("seconds").GetInt32();
                bool repeat = p.TryGetProperty("repeat", out var r) && r.GetBoolean();
                if (seconds is < 1 or > Longest) throw new ArgumentException("Choose a time of up to 24 hours.");
                if (repeat && seconds < 60) throw new ArgumentException("A repeating timer needs at least 1 minute.");
                if (clocks.Timers.Length >= MostTimers) throw new ArgumentException($"You can keep up to {MostTimers} timers. Delete one first.");
                return Set(clocks with { Timers = [new(Workspace.Id(), name, seconds, seconds, After(now, seconds), repeat), .. clocks.Timers] });
            }
            case "clock.pause":
            {
                if (Timer() is not { End: { } end } t || end <= now) throw new InvalidOperationException("That timer is not running.");
                return With(t with { End = null, Remaining = (int)Math.Ceiling((end - now).TotalSeconds) });
            }
            case "clock.resume": // also starts one that is done
            {
                var t = Timer();
                return t.End != null ? s : With(t with { End = After(now, t.Remaining), Finished = null });
            }
            case "clock.restart":
            {
                var t = Timer();
                return With(t with { End = After(now, t.Seconds), Remaining = t.Seconds, Finished = null });
            }
            case "clock.minute":
            {
                var t = Timer();
                int left = t.Finished != null ? 0 : t.End is { } end ? (int)Math.Ceiling(Math.Max(0, (end - now).TotalSeconds)) : t.Remaining;
                if (left + 60 > Longest) throw new ArgumentException("A timer can run for up to 24 hours.");
                // One more minute on a finished timer starts it again. A paused one stays paused.
                if (t.Finished != null) return With(t with { End = After(now, 60), Finished = null });
                return With(t.End is { } running ? t with { End = running.AddSeconds(60) } : t with { Remaining = left + 60 });
            }
            case "clock.repeat":
            {
                var t = Timer();
                bool value = p.GetProperty("value").GetBoolean();
                if (value && t.Seconds < 60) throw new ArgumentException("A repeating timer needs at least 1 minute.");
                return With(t with { Repeat = value });
            }
            case "clock.delete": return With(Timer()) with { Clocks = clocks with { Timers = clocks.Timers.Where(t => t.Id != id).ToArray() } };
            case "clock.cities":
            {
                var cities = p.GetProperty("cities").EnumerateArray().Select(c => c.GetString() ?? "").ToArray();
                if (cities.Length > MostCities) throw new ArgumentException($"You can keep up to {MostCities} cities.");
                if (cities.Any(c => !City(c)) || cities.Distinct().Count() != cities.Length) throw new ArgumentException("Choose a city from the list.");
                return Set(clocks with { Cities = cities });
            }
            case "clock.watch":
            {
                var watch = clocks.Watch;
                long total = watch.Total(now);
                return Set(clocks with
                {
                    Watch = p.Text("action", 10) switch
                    {
                        "start" => watch.Since != null ? watch : watch with { Since = now },
                        "stop" => watch with { Since = null, Before = total },
                        "reset" => new(),
                        "lap" when watch.Since == null => throw new InvalidOperationException("Start the stopwatch first."),
                        "lap" when watch.Laps?.Length >= MostLaps => throw new InvalidOperationException($"You can keep up to {MostLaps} laps."),
                        "lap" => watch with { Laps = [.. watch.Laps ?? [], Math.Max(total, watch.Laps?.LastOrDefault() ?? 0)] },
                        _ => throw new ArgumentException("Unknown command.")
                    }
                });
            }
            default: throw new ArgumentException("Unknown command.");
        }
    }

    private static bool City(string? name) => name is { Length: > 0 and <= 60 } && !name.Contains('\0');
    public static string[] CleanCities(string[] items) => items.Where(City).Distinct().Take(MostCities).ToArray();

    /// <summary>Rings timers that are done. One that ended while Deskori was closed or the PC slept says so, once.</summary>
    public static Workspace Tick(Workspace s, DateTimeOffset now, TimeZoneInfo? zone = null)
    {
        foreach (var t in s.Clocks.Timers)
        {
            if (t.End is not { } end || end > now) continue;
            var rang = end;
            Countdown next;
            if (t.Repeat && t.Seconds >= 60)
            {
                // Rounds that were missed count as one, and the rhythm stays the same.
                rang = end.AddSeconds(Math.Floor((now - end).TotalSeconds / t.Seconds) * t.Seconds);
                next = t with { End = rang.AddSeconds(t.Seconds), Remaining = t.Seconds };
            }
            else next = t with { End = null, Remaining = t.Seconds, Finished = end };
            string body;
            if (now - end <= OnTime) body = t.Name == "" ? "Time is up." : $"Your {Length(t.Seconds)} timer is done.";
            else
            {
                DateTime at = TimeZoneInfo.ConvertTime(rang, zone ?? TimeZoneInfo.Local).DateTime, today = TimeZoneInfo.ConvertTime(now, zone ?? TimeZoneInfo.Local).DateTime;
                body = "This one finished at " + at.ToString((s.Settings.Use24Hour ? "HH:mm" : "h:mm tt") + (at.Date == today.Date ? "" : " 'on' MMMM d"), CultureInfo.InvariantCulture) +
                    ", while the PC was asleep or Deskori was closed.";
            }
            if (next.End != null) body += " It has started again.";
            s = s with { Clocks = s.Clocks with { Timers = s.Clocks.Timers.Select(x => x.Id == t.Id ? next : x).ToArray() } };
            // Only the latest round stays, or a short one would push every other alert out of the list.
            if (t.Repeat) s = s with { Alerts = s.Alerts.Where(a => a.Related != t.Id).ToArray() };
            s = s.Notify("clock", t.Name == "" ? Length(t.Seconds) + " timer" : t.Name, body, now, t.Id);
        }
        return s;
    }
}
