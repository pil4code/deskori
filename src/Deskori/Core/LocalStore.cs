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
        Current = Load();
    }

    private static Workspace Read(string file)
    {
        var state = JsonSerializer.Deserialize<Workspace>(File.ReadAllText(file), Workspace.Json);
        if (state is null || state.Settings is null || state.Alerts is null || state.Reminders is null ||
            state.Notes is null || state.Presets is null || state.Shortcuts is null ||
            state.Pins is null || state.Sessions is null ||
            state.Rules is null || state.Colors is null) throw new JsonException("Invalid workspace.");
        if (state.Version != 1) throw new InvalidDataException("This workspace needs a newer Deskori version.");
        return state;
    }

    private Workspace Load()
    {
        if (!File.Exists(path)) return File.Exists(path + ".bak") ? Read(path + ".bak") : new();
        try { return Read(path); }
        catch (JsonException)
        {
            var recovered = File.Exists(path + ".bak") ? Read(path + ".bak") : new Workspace();
            File.Move(path, path + "." + Workspace.Id() + ".invalid");
            return recovered.Notify("system", "Workspace recovered",
                "The unreadable file was preserved. Check your latest changes.", DateTimeOffset.Now);
        }
    }

    public void Commit(Workspace value)
    {
        if (ReferenceEquals(value, Current)) return;
        var temporary = path + ".tmp";
        using (var stream = new FileStream(temporary, FileMode.Create, FileAccess.Write, FileShare.None))
        {
            JsonSerializer.Serialize(stream, value, Workspace.Json);
            stream.Flush(true);
        }
        if (File.Exists(path)) File.Replace(temporary, path, path + ".bak", true);
        else File.Move(temporary, path);
        Current = value;
    }
}
