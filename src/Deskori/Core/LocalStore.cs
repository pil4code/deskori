using System.Text.Json;

namespace Deskori.Core;

/// <summary>Commit each change as a whole file. Keep the last valid revision for recovery.</summary>
public sealed class LocalStore
{
    private readonly string path;
    public Workspace Current { get; private set; }

    public LocalStore(string folder)
    {
        Directory.CreateDirectory(folder);
        path = Path.Combine(folder, "workspace.json");
        Fresh = !File.Exists(path) && !File.Exists(path + ".bak");
        Current = Load();
    }

    private static Workspace Read(string file)
    {
        var text = File.ReadAllText(file);
        // Check the version first, so a newer format is never mistaken for a damaged file.
        using (var document = JsonDocument.Parse(text))
            if (document.RootElement.ValueKind == JsonValueKind.Object && document.RootElement.TryGetProperty("version", out var version) &&
                version.TryGetInt32(out int number) && number > 1) throw new InvalidDataException("This workspace needs a newer Deskori version.");
        var state = JsonSerializer.Deserialize<Workspace>(text, Workspace.Json);
        if (state is null || state.Settings is null || state.Alerts is null || state.Reminders is null ||
            state.Notes is null || state.Presets is null || state.Shortcuts is null ||
            state.Pins is null || state.Sessions is null ||
            state.Rules is null || state.Holds is null || state.Colors is null || state.Layouts is null || state.Snippets is null ||
            state.Tasks is not { Items: not null } || state.Bills is not { Items: not null } || state.Stickies is null || state.Recorder is null || state.Tidy is not { Rules: not null, Shelf: not null } ||
            state.Habits is null || state.Clocks is not { Timers: not null, Cities: not null, Watch: not null }) throw new JsonException("Invalid workspace.");
        if (state.Version != 1) throw new InvalidDataException("This workspace needs a newer Deskori version.");
        return state;
    }

    /// <summary>Screen time stays out of backups, so its notices with app names do too.</summary>
    public static void Export(Workspace value, string file) =>
        WriteWhole(file, JsonSerializer.Serialize(value with { Active = null, Holds = [], Stickies = [], Clock = null, Dimmed = null, Clocks = new() { Cities = value.Clocks.Cities },
            Tidy = value.Tidy with { Shelf = [], Suggested = null }, Alerts = [.. value.Alerts.Where(a => a.Kind != "usage")] }, new JsonSerializerOptions(Workspace.Json) { WriteIndented = true }));

    /// <summary>Reads a backup and checks every part. What is running right now stays as it is.</summary>
    public static Workspace Import(string file, Workspace now)
    {
        if (new FileInfo(file).Length > 50_000_000) throw new InvalidDataException("That file is too large to be a Deskori backup.");
        Workspace saved;
        bool bills, habits, tasks, clocks, layouts, snippets, tidy; // older backups have none, so what is here now stays
        // Every property has a default, so check that this really is a backup before replacing anything.
        try
        {
            using var document = JsonDocument.Parse(File.ReadAllText(file));
            var root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object || !root.TryGetProperty("version", out var version) || version.ValueKind != JsonValueKind.Number ||
                !new[] { "settings", "notes", "reminders", "presets" }.All(key => root.TryGetProperty(key, out _)))
                throw new JsonException();
            habits = root.TryGetProperty("habits", out _);
            tasks = root.TryGetProperty("tasks", out _);
            bills = root.TryGetProperty("bills", out _);
            layouts = root.TryGetProperty("layouts", out _);
            snippets = root.TryGetProperty("snippets", out _);
            clocks = root.TryGetProperty("clocks", out _);
            tidy = root.TryGetProperty("tidy", out _);
        }
        catch (JsonException) { throw new InvalidDataException("That file is not a Deskori backup."); }
        try { saved = Read(file); }
        catch (JsonException) { throw new InvalidDataException("That file is not a Deskori backup."); }
        // Two items with one ID could never be changed again, so only the first stays.
        T[] Clean<T>(T[] items, Func<T, bool> valid) where T : class => items.Where(i => i != null && valid(i)).ToArray();
        saved = saved with
        {
            Settings = Changes.Validate(saved.Settings) with { Quiet = now.Settings.Quiet }, // may belong to a profile or rule
            Notes = [.. Clean(saved.Notes, n => n is { Id: not null, Title: not null, Body: not null }).DistinctBy(n => n.Id)],
            Reminders = [.. Clean(saved.Reminders, r => r is { Id: not null, Title: not null, Repeat: "none" or "daily" or "weekly" or "weekdays" }).DistinctBy(r => r.Id)],
            Alerts = Clean(saved.Alerts, a => a is { Id: not null, Kind: not null, Title: not null, Body: not null }),
            Presets = [.. Clean(saved.Presets, p => p is { Id: not null, Name: not null, Color: not null, Volume: null or >= 0 and <= 100, Brightness: null or >= 0 and <= 100, MicMute: not false }).DistinctBy(p => p.Id)],
            Shortcuts = [.. Clean(saved.Shortcuts, s => s is { Id: not null, Name: not null, Target: not null }).DistinctBy(s => s.Id)],
            Sessions = Clean(saved.Sessions, s => s.Mode is "focus" or "break"),
            Pins = Clean(saved.Pins, _ => true),
            Colors = Clean(saved.Colors, c => c.Length == 7 && c[0] == '#' && c[1..].All(char.IsAsciiHexDigit)),
            Layouts = layouts ? WindowLayouts.Clean(saved.Layouts) : now.Layouts,
            PinNames = saved.PinNames ?? [],
            Bills = bills ? Bills.Clean(saved.Bills) : now.Bills,
            Habits = habits ? Habits.Clean(saved.Habits, DateTimeOffset.Now) : now.Habits,
            Tasks = tasks ? Tasks.Clean(saved.Tasks) : now.Tasks,
            Clocks = now.Clocks with { Cities = clocks ? Clocks.CleanCities(saved.Clocks.Cities) : now.Clocks.Cities },
            Snippets = snippets ? Snippets.Clean(saved.Snippets) : now.Snippets,
            Tidy = tidy ? Tidy.Restore(saved.Tidy, now.Tidy) : now.Tidy,
            Recorder = now.Recorder, // a file never switches a microphone on
            Active = now.Active, Holds = now.Holds, Clock = now.Clock, Dimmed = now.Dimmed
        };
        saved = saved with { Stickies = Stickies.Keep(now.Stickies, saved.Notes) };
        // The profile in use must stay available so it can be restored.
        if (now.Active is { } active)
            saved = saved with { Presets = [now.Presets.Single(p => p.Id == active.ProfileId), .. saved.Presets.Where(p => p.Id != active.ProfileId)] };
        bool Orphan(Rule r) => Automation.Orphan(r, saved);
        return saved with
        {
            Rules = Clean(saved.Rules, r =>
            {
                // A rule whose profile, layout or app was deleted stays, switched off, so another profile can be chosen.
                var check = Orphan(r) ? r with { Do = "quiet", Target = "" } : r;
                try { return r.Id != null && Automation.Validate(check, saved) != null; }
                catch (ArgumentException) { return false; }
            }).DistinctBy(r => r.Id).Select(r => Orphan(r) ? r with { Enabled = false } : r).ToArray()
        };
    }

    private Workspace Load()
    {
        bool damaged = false;
        foreach (var file in new[] { path, path + ".bak" })
        {
            if (!File.Exists(file)) continue;
            try
            {
                var state = Read(file);
                return damaged ? state.Notify("system", "Workspace recovered",
                    "The unreadable file was preserved. Check your latest changes.", DateTimeOffset.Now) : state;
            }
            catch (JsonException)
            {
                File.Move(file, path + "." + Workspace.Id() + ".invalid");
                damaged = true;
            }
        }
        return damaged ? new Workspace().Notify("system", "Workspace could not be read",
            "Deskori started fresh. The unreadable files were kept in its data folder.", DateTimeOffset.Now) : new();
    }

    /// <summary>Nothing was saved here before, so this is the first start.</summary>
    public bool Fresh { get; }

    /// <summary>The latest changes are only in memory because the disk refused them.</summary>
    public bool Unsaved { get; private set; }

    /// <summary>For background work such as reminders and rules: a full disk must not stop them. Saving is tried again later.</summary>
    public void Keep(Workspace value)
    {
        try { Commit(value); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            System.Diagnostics.Debug.WriteLine(e.Message);
            Current = value;
            Unsaved = true;
        }
    }

    /// <summary>Tries again to save what <see cref="Keep"/> could not.</summary>
    public bool Save()
    {
        if (!Unsaved) return true;
        try { Write(Current); return true; }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return false; }
    }

    public void Commit(Workspace value)
    {
        if (!ReferenceEquals(value, Current)) Write(value);
    }

    /// <summary>An older backup stays intact until the new one is complete.</summary>
    private static void WriteWhole(string file, string text)
    {
        var temporary = file + "." + Workspace.Id() + ".tmp";
        try
        {
            using (var stream = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                stream.Write(System.Text.Encoding.UTF8.GetBytes(text));
                stream.Flush(true);
            }
            File.Move(temporary, file, true);
        }
        catch
        {
            try { File.Delete(temporary); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
            throw;
        }
    }

    private void Write(Workspace value)
    {
        var temporary = path + ".tmp";
        using (var stream = new FileStream(temporary, FileMode.Create, FileAccess.Write, FileShare.None))
        {
            JsonSerializer.Serialize(stream, value, Workspace.Json);
            stream.Flush(true);
        }
        if (File.Exists(path)) File.Replace(temporary, path, path + ".bak", true);
        else File.Move(temporary, path);
        Current = value;
        Unsaved = false;
    }
}
