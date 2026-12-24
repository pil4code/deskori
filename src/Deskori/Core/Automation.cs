using System.Globalization;

namespace Deskori.Core;

/// <param name="When">app, time or device</param>
/// <param name="Value">A process name, a local HH:mm time, or part of a device name.</param>
/// <param name="Do">profile, quiet, loud, awake, mic, volume, brightness, focus or notify</param>
/// <param name="Undo">Put things back when the app closes or the device disconnects.</param>
public record Rule(string Id, string Name, bool Enabled, string When, string Value, string Do, string Target = "",
    bool Undo = false, int[]? Days = null);

public static class Automation
{
    // A PC that wakes late should not replay the whole day's schedule.
    private static readonly TimeSpan Grace = TimeSpan.FromMinutes(10);

    public static string ProcessName(string value)
    {
        value = value.Trim();
        return value.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) ? value[..^4] : value;
    }

    public static Rule Validate(Rule r, Workspace s)
    {
        if (string.IsNullOrWhiteSpace(r.Name) || r.Name.Length > 60) throw new ArgumentException("Give the rule a name of up to 60 characters.");
        r = r with { Name = r.Name.Trim(), Value = (r.Value ?? "").Trim(), Target = (r.Target ?? "").Trim() };
        switch (r.When)
        {
            case "app":
                r = r with { Value = ProcessName(r.Value), Days = null };
                if (r.Value.Length is 0 or > 120 || r.Value.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0)
                    throw new ArgumentException("Enter an app name such as steam.exe.");
                break;
            case "time":
                if (!TimeOnly.TryParseExact(r.Value, "HH:mm", CultureInfo.InvariantCulture, DateTimeStyles.None, out _))
                    throw new ArgumentException("Choose a time of day.");
                var days = (r.Days ?? []).Where(d => d is >= 0 and <= 6).Distinct().Order().ToArray();
                if (days.Length == 0) throw new ArgumentException("Choose at least one day.");
                r = r with { Days = days, Undo = false };
                break;
            case "device":
                if (r.Value.Length is < 2 or > 120) throw new ArgumentException("Enter part of the device name.");
                r = r with { Days = null };
                break;
            default: throw new ArgumentException("Choose when the rule should run.");
        }
        switch (r.Do)
        {
            case "profile":
                if (!s.Presets.Any(p => p.Id == r.Target)) throw new ArgumentException("Choose a profile.");
                break;
            case "loud": r = r with { Target = "", Undo = false }; break;
            case "quiet" or "awake" or "mic": r = r with { Target = "" }; break;
            case "focus":
                if (!int.TryParse(r.Target, NumberStyles.None, CultureInfo.InvariantCulture, out int minutes) || minutes is < 1 or > 240)
                    throw new ArgumentException("Choose a focus length from 1 to 240 minutes.");
                r = r with { Undo = false };
                break;
            case "volume" or "brightness":
                if (!int.TryParse(r.Target, NumberStyles.None, CultureInfo.InvariantCulture, out int level) || level > 100)
                    throw new ArgumentException("Choose a level from 0 to 100.");
                r = r with { Undo = false };
                break;
            case "notify":
                if (r.Target.Length is 0 or > 160) throw new ArgumentException("Write a message of up to 160 characters.");
                r = r with { Undo = false };
                break;
            default: throw new ArgumentException("Choose what the rule should do.");
        }
        return r;
    }

    public static Rule[] DueTimes(IEnumerable<Rule> rules, DateTimeOffset last, DateTimeOffset now, TimeZoneInfo? zone = null) => rules.Where(r =>
    {
        if (!r.Enabled || r.When != "time" || now <= last ||
            !TimeOnly.TryParseExact(r.Value, "HH:mm", CultureInfo.InvariantCulture, DateTimeStyles.None, out var time)) return false;
        zone ??= TimeZoneInfo.Local;
        var today = TimeZoneInfo.ConvertTime(now, zone).Date;
        foreach (var day in new[] { today.AddDays(-1), today })
        {
            // Summer time skips an hour once a year and repeats one. Use the first valid minute, and only the first of two.
            var local = day + time.ToTimeSpan();
            while (zone.IsInvalidTime(local)) local = local.AddMinutes(1);
            var at = new DateTimeOffset(local, zone.IsAmbiguousTime(local) ? zone.GetAmbiguousTimeOffsets(local).Max() : zone.GetUtcOffset(local));
            if (at > last && at <= now && now - at < Grace && r.Days?.Contains((int)day.DayOfWeek) == true) return true;
        }
        return false;
    }).ToArray();

    public static Rule[] AppRules(IEnumerable<Rule> rules, IReadOnlySet<string> names) =>
        rules.Where(r => r.Enabled && r.When == "app" && names.Contains(r.Value)).ToArray();

    public static Rule[] DeviceRules(IEnumerable<Rule> rules, IReadOnlyCollection<string> names) =>
        rules.Where(r => r.Enabled && r.When == "device" &&
            names.Any(n => n.Contains(r.Value, StringComparison.OrdinalIgnoreCase))).ToArray();
}
