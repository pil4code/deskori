using System.Text.Json;

namespace Deskori.Core;

public static class Changes
{
    public static string Text(this JsonElement input, string key, int limit = 128, bool required = true)
    {
        var value = input.TryGetProperty(key, out var item) && item.ValueKind == JsonValueKind.String
            ? item.GetString()!.Trim() : "";
        if ((required && value.Length == 0) || value.Length > limit || value.Contains('\0'))
            throw new ArgumentException($"Check the {key} field (up to {limit} characters).");
        return value;
    }

    public static T Read<T>(this JsonElement input) where T : class =>
        input.Deserialize<T>(Workspace.Json) ?? throw new ArgumentException("Missing item.");

    private static void Exists(bool ok)
    {
        if (!ok) throw new InvalidOperationException("The selected item is no longer available.");
    }

    public static readonly string[] Keys = ["clipboard", "capture", "color", "mic", "text", "record", "winLeft", "winRight", "winFull", "winCenter"];

    public static Preferences Validate(Preferences p)
    {
        if (p.Accent is not ("iris" or "aqua" or "peach" or "pink" or "blue") ||
            p.Theme is not ("dark" or "light" or "system") ||
            p.FocusMinutes is < 1 or > 240 || p.BreakMinutes is < 1 or > 240)
            throw new ArgumentException("Check your appearance and timer settings.");
        // The page knows which sections exist. Here only the size is limited.
        static string[]? Layout(string[]? list) => list?.Where(k => k is { Length: > 0 and <= 20 }).Distinct().Take(20).ToArray();
        // Pages kept at the top of the sidebar. The page also skips names it does not have.
        var favorites = p.Favorites?.Where(k => k is { Length: > 0 and <= 20 } && k.All(char.IsAsciiLetterLower)).Distinct().Take(8).ToArray();
        return p with { Favorites = favorites, Widgets = Layout(p.Widgets), Tiles = Layout(p.Tiles), Hotkeys = (p.Hotkeys ?? []).Where(k => Keys.Contains(k)).Distinct().ToArray() };
    }

    public static Workspace Apply(Workspace s, string command, JsonElement p, DateTimeOffset now)
    {
        var id = p.Text("id", 512, false);
        switch (command)
        {
            case "reminder.save":
            {
                var title = p.Text("title", 160);
                var due = p.GetProperty("due").GetDateTimeOffset();
                var repeat = p.Text("repeat");
                if (due <= now || due > now.AddYears(20)) throw new ArgumentException("Choose a future time within the next 20 years.");
                if (repeat is not ("none" or "daily" or "weekly" or "weekdays")) throw new ArgumentException("Invalid interval.");
                if (repeat == "weekdays" && due.LocalDateTime.DayOfWeek is DayOfWeek.Saturday or DayOfWeek.Sunday)
                    throw new ArgumentException("Pick a weekday for the first reminder.");
                Exists(id.Length == 0 || s.Reminders.Any(r => r.Id == id));
                // A routine moved by a clock change keeps its own time when only its name is edited.
                var before = s.Reminders.FirstOrDefault(r => r.Id == id);
                var own = repeat != "none" && before?.Due == due ? before.At : null;
                Reminder item = new(id.Length == 0 ? Workspace.Id() : id, title, due, repeat, At: own);
                return s with { Reminders = [item, .. s.Reminders.Where(r => r.Id != id)] };
            }
            case "reminder.done":
            case "reminder.snooze":
            case "reminder.delete":
            {
                var item = s.Reminders.SingleOrDefault(r => r.Id == id) ?? throw new InvalidOperationException("Reminder no longer available.");
                var alerts = s.Alerts.Select(a => a.Related == id ? a with { Read = true } : a).ToArray();
                if (command == "reminder.delete")
                    return s with { Reminders = s.Reminders.Where(r => r.Id != id).ToArray(), Alerts = alerts };
                if (command == "reminder.snooze")
                {
                    var minutes = p.GetProperty("minutes").GetInt32();
                    if (minutes is < 1 or > 1440 || item.Done) throw new ArgumentException("Choose a valid snooze time.");
                    item = item with { SnoozeUntil = now.AddMinutes(minutes), Fired = item.Repeat == "none" };
                }
                else item = item with { Done = !item.Done, SnoozeUntil = null, Fired = item.Repeat == "none" && item.Due <= now };
                return s with { Alerts = alerts, Reminders = s.Reminders.Select(r => r.Id == id ? item : r).ToArray() };
            }
            case "alert.read": return s with { Alerts = s.Alerts.Select(a => id == "" || a.Id == id ? a with { Read = true } : a).ToArray() };
            case "alert.clear": return s with { Alerts = s.Alerts.Where(a => id == "" ? !a.Read : a.Id != id).ToArray() };
            case "timer": return Scheduler.Timer(s, p.Text("action"), p.Text("mode", 20, false),
                p.TryGetProperty("minutes", out var m) ? m.GetInt32() : 0, now);
            case "note.save":
            {
                Exists(id == "" || s.Notes.Any(n => n.Id == id));
                var title = p.Text("title", 120, false);
                var body = p.GetProperty("body").GetString() ?? "";
                // Only the title or the pin was changed here, so the text from the desktop stays.
                if (p.TryGetProperty("base", out var seen) && seen.GetString() == body && s.Notes.FirstOrDefault(n => n.Id == id) is { } same) body = same.Body;
                if (body.Length > 30000 || (title == "" && string.IsNullOrWhiteSpace(body)))
                    throw new ArgumentException("Add some text and keep your note under 30,001 characters.");
                // The text on the desktop may be newer than the one this editor started from.
                var other = seen.ValueKind == JsonValueKind.String && s.Notes.FirstOrDefault(n => n.Id == id) is { } before ? Stickies.Overtaken(before, seen.GetString(), body, now) : null;
                Note note = new(id == "" ? Workspace.Id() : id, title, body, p.GetProperty("pinned").GetBoolean(), now);
                return s with { Notes = [note, .. other == null ? [] : new[] { other }, .. s.Notes.Where(n => n.Id != id)] };
            }
            case "note.check":
            {
                var note = s.Notes.SingleOrDefault(n => n.Id == id) ?? throw new KeyNotFoundException("That note no longer exists.");
                var lines = note.Body.Split('\n');
                int line = p.GetProperty("line").GetInt32();
                // Typing on the desktop may have moved the line this page still shows.
                if (p.TryGetProperty("text", out var shown) && shown.GetString() is { } wanted && lines.ElementAtOrDefault(line) != wanted)
                    line = lines.Count(l => l == wanted) == 1 ? Array.IndexOf(lines, wanted) : -1;
                if (line < 0 || line >= lines.Length || !System.Text.RegularExpressions.Regex.IsMatch(lines[line], @"^- \[[ xX]\] "))
                    throw new ArgumentException("That note has changed. Try again.");
                lines[line] = (lines[line][3] == ' ' ? "- [x] " : "- [ ] ") + lines[line][6..];
                // Ticking a box keeps the note where it is in the list.
                return s with { Notes = s.Notes.Select(n => n.Id == id ? n with { Body = string.Join('\n', lines) } : n).ToArray() };
            }
            case "note.pin": return s with { Notes = s.Notes.Select(n => n.Id == id ? n with { Pinned = !n.Pinned } : n).ToArray() };
            case "note.delete": return Stickies.Close(s, id) with { Notes = s.Notes.Where(n => n.Id != id).ToArray() };
            case "device.pin":
                if (id.Length == 0) throw new ArgumentException("Choose a device.");
                var names = new Dictionary<string, string>(s.PinNames);
                if (s.Pins.Contains(id)) names.Remove(id);
                else names[id] = p.Text("name", 2048, false);
                return s with { PinNames = names, Pins = s.Pins.Contains(id) ? s.Pins.Where(v => v != id).ToArray() : [id, ..s.Pins] };
            case "preset.save":
            case "preset.delete":
            {
                if (s.Active != null && id == s.Active.ProfileId)
                    throw new InvalidOperationException("Restore your previous settings before editing this profile.");
                Exists(id == "" || s.Presets.Any(t => t.Id == id));
                if (command == "preset.delete")
                    return Automation.PauseOrphans(s with
                    {
                        Presets = s.Presets.Where(t => t.Id != id).ToArray(),
                        Shortcuts = s.Shortcuts.Select(t => t.ProfileId == id ? t with { ProfileId = null } : t).ToArray()
                    });
                var preset = p.Read<Preset>() with { Id = id.Length == 0 ? Workspace.Id() : id, Name = p.Text("name", 50) };
                if (preset.Color is not ("iris" or "aqua" or "peach" or "pink" or "blue") ||
                    preset.Volume is < 0 or > 100 || preset.Brightness is < 0 or > 100 || preset.MicMute == false)
                    throw new ArgumentException("Check the profile settings.");
                if (preset is { Scheme: null, Volume: null, MicMute: null, Quiet: null, KeepAwake: false, Brightness: null })
                    throw new ArgumentException("Select at least one profile action.");
                return s with { Presets = [preset, ..s.Presets.Where(t => t.Id != id)] };
            }
            case "shortcut.edit":
            {
                Exists(s.Shortcuts.Any(t => t.Id == id));
                var name = p.Text("name", 64);
                var profile = p.Text("profileId", 64, false);
                Exists(profile == "" || s.Presets.Any(t => t.Id == profile));
                return s with { Shortcuts = s.Shortcuts.Select(t => t.Id == id ?
                    t with { Name = name, ProfileId = profile.Length == 0 ? null : profile } : t).ToArray() };
            }
            case "shortcut.delete": return Automation.PauseOrphans(s with { Shortcuts = s.Shortcuts.Where(t => t.Id != id).ToArray() });
            case "rule.save":
            {
                Exists(id == "" || s.Rules.Any(r => r.Id == id));
                if (id == "" && s.Rules.Length >= 50) throw new ArgumentException("You can keep up to 50 rules.");
                var rule = Automation.Validate(p.Read<Rule>() with { Id = id == "" ? Workspace.Id() : id }, s);
                return s with { Rules = id == "" ? [.. s.Rules, rule] : s.Rules.Select(r => r.Id == id ? rule : r).ToArray() };
            }
            case "rule.toggle":
            {
                var rule = s.Rules.SingleOrDefault(r => r.Id == id) ?? throw new InvalidOperationException("The selected item is no longer available.");
                var next = rule with { Enabled = !rule.Enabled };
                if (next.Enabled) next = Automation.Validate(next, s);
                return s with { Rules = s.Rules.Select(r => r.Id == id ? next : r).ToArray() };
            }
            case "rule.delete": return s with { Rules = s.Rules.Where(r => r.Id != id).ToArray() };
            case "color.clear": return s with { Colors = [] };
            case var _ when command.StartsWith("habit."): return Habits.Apply(s, command, p, now);
            default: throw new ArgumentException("Unknown command.");
        }
    }
}
