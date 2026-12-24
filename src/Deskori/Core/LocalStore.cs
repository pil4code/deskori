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
        var text = File.ReadAllText(file);
        // Check the version first, so a newer format is never mistaken for a damaged file.
        using (var document = JsonDocument.Parse(text))
            if (document.RootElement.ValueKind == JsonValueKind.Object && document.RootElement.TryGetProperty("version", out var version) &&
                version.TryGetInt32(out int number) && number > 1) throw new InvalidDataException("This workspace needs a newer Deskori version.");
        var state = JsonSerializer.Deserialize<Workspace>(text, Workspace.Json);
        if (state is null || state.Settings is null || state.Alerts is null || state.Reminders is null ||
            state.Notes is null || state.Presets is null || state.Shortcuts is null ||
            state.Pins is null || state.Sessions is null ||
            state.Rules is null || state.Holds is null || state.Colors is null) throw new JsonException("Invalid workspace.");
        if (state.Version != 1) throw new InvalidDataException("This workspace needs a newer Deskori version.");
        return state;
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
