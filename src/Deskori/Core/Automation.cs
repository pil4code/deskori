using System.Globalization;

namespace Deskori.Core;

/// <param name="When">app, time, device, away, battery or start</param>
/// <param name="Value">A process name, a local HH:mm time, part of a device name, minutes away, or battery percent.</param>
/// <param name="Do">profile, quiet, loud, awake, mic, volume, brightness, focus, notify, layout, open or sleep</param>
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
            case "away":
                if (!int.TryParse(r.Value, NumberStyles.None, CultureInfo.InvariantCulture, out int away) || away is < 1 or > 240)
                    throw new ArgumentException("Choose from 1 to 240 minutes away.");
                r = r with { Value = away.ToString(CultureInfo.InvariantCulture), Days = null };
                break;
            case "battery":
                if (!int.TryParse(r.Value, NumberStyles.None, CultureInfo.InvariantCulture, out int charge) || charge is < 5 or > 95)
                    throw new ArgumentException("Choose a battery level from 5 to 95 percent.");
                r = r with { Value = charge.ToString(CultureInfo.InvariantCulture), Days = null };
                break;
            case "start": r = r with { Value = "", Days = null, Undo = false }; break;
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
            case "layout":
                if (Orphan(r, s)) throw new ArgumentException("Choose a saved window layout.");
                r = r with { Undo = false };
                break;
            case "open":
                if (Orphan(r, s)) throw new ArgumentException("Choose an app from your Game hub.");
                r = r with { Undo = false };
                break;
            case "sleep":
                if (r.When == "start") throw new ArgumentException("A PC that sleeps when Deskori starts would be hard to use. Choose another action.");
                r = r with { Target = "", Undo = false };
                break;
            default: throw new ArgumentException("Choose what the rule should do.");
        }
        return r;
    }

    /// <summary>The profile, layout or app that the rule uses was deleted.</summary>
    public static bool Orphan(Rule r, Workspace s) => r.Do switch
    {
        "profile" => !s.Presets.Any(p => p.Id == r.Target),
        "layout" => !s.Layouts.Any(l => l.Id == r.Target),
        "open" => !s.Shortcuts.Any(a => a.Id == r.Target),
        _ => false
    };

    /// <summary>Rules stay when something they use is deleted, switched off, so another choice can be made.</summary>
    public static Workspace PauseOrphans(Workspace s) => s.Rules.Any(r => r.Enabled && Orphan(r, s)) ?
        s with { Rules = [.. s.Rules.Select(r => Orphan(r, s) ? r with { Enabled = false } : r)] } : s;

    /// <summary>
    /// Rules for someone who just became away. Both values are seconds without input. A PC that was asleep did not
    /// count along, so a large jump only sets a new baseline.
    /// </summary>
    public static Rule[] AwayRules(IEnumerable<Rule> rules, double before, double now) => now <= before || now - before > 60 ? [] :
        rules.Where(r => r is { Enabled: true, When: "away" } && int.Parse(r.Value, CultureInfo.InvariantCulture) * 60 is var limit && before < limit && now >= limit).ToArray();

    /// <summary>Rules whose level was just reached on battery. A plugged-in PC counts as full.</summary>
    public static Rule[] BatteryRules(IEnumerable<Rule> rules, int before, int now) =>
        rules.Where(r => r is { Enabled: true, When: "battery" } && int.Parse(r.Value, CultureInfo.InvariantCulture) is var limit && before > limit && now <= limit).ToArray();

    /// <summary>Plugged in now, or while the PC slept or Deskori was closed. Readings can go up a little without that.</summary>
    public static bool Charged(string level, int now) => now > 100 || now > Math.Min(int.Parse(level, CultureInfo.InvariantCulture) + 5, 99);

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
