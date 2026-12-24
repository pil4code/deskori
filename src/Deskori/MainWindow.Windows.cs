using System.Globalization;
using System.Text.Json;
using Deskori.Core;
using Deskori.Windows;

namespace Deskori;

internal sealed partial class MainWindow
{
    private WindowSpot[] windowsBefore = []; // for undoing the last arrangement
    private readonly SemaphoreSlim arranging = new(1);

    private async Task<object?> WindowsFeature(string command, JsonElement p)
    {
        if (verify) OpenWindows.Only ??= new(); // checks may only see and move their own test windows
        var id = p.Text("id", 64, false);
        string[] Ids() => [.. p.GetProperty("ids").EnumerateArray().Take(WindowLayouts.MostArranged + 1).Select(x => x.GetString() ?? "")];
        switch (command)
        {
            case "wins.list":
            {
                bool undo = windowsBefore.Length > 0;
                return await Task.Run(() => new { screens = OpenWindows.Screens(), windows = OpenWindows.Read(), undo });
            }
            case "wins.icons": return await OpenWindows.Pictures([.. p.GetProperty("ids").EnumerateArray().Take(100).Select(x => x.GetString() ?? "")]);
            case "wins.place": return await Place(id, p.Text("zone", 20), p.Text("screen", 64, false));
            case "wins.last": return await Place(await Task.Run(OpenWindows.Last), p.Text("zone", 20), "");
            case "wins.arrange":
            {
                var (ids, way, screen, self) = (Ids(), p.Text("way", 10), p.Text("screen", 64, false), Handle);
                return Told(await Rearrange(() => OpenWindows.Arrange(ids, way, screen, self)));
            }
            case "wins.undo":
            {
                var spots = windowsBefore;
                if (spots.Length == 0) throw new InvalidOperationException("There is nothing to undo.");
                var result = await Alone(() => OpenWindows.Undo(spots));
                windowsBefore = [];
                return Told(result);
            }
            case "wins.top":
                bool on = p.GetProperty("value").GetBoolean();
                await Alone(() => { OpenWindows.KeepOnTop(id, on); return true; });
                return null;
            case "wins.minimize": await Alone(() => { OpenWindows.Minimize(id); return true; }); return null;
            case "wins.front": await Alone(() => { OpenWindows.Front(id); return true; }); return null;
            case "wins.save":
            {
                var name = p.Text("name", 50);
                var windows = id == "" || p.TryGetProperty("replace", out var again) && again.GetBoolean() ? await Alone(OpenWindows.Save) : null;
                Commit(WindowLayouts.Save(store.Current, id, name, windows, DateTimeOffset.Now));
                return null;
            }
            case "wins.delete": Commit(WindowLayouts.Delete(store.Current, id)); return null;
            case "wins.restore":
            {
                var (layout, self) = (WindowLayouts.Find(store.Current, id), Handle);
                var (result, missing) = await Alone(() => OpenWindows.Restore(layout, self));
                if (result.Before.Length > 0) windowsBefore = result.Before;
                return new { placed = result.Before.Length, total = layout.Windows.Length, problems = result.Problems, missing = missing.Select(m => new { m.Name, m.Title }) };
            }
        }
        throw new ArgumentException("Unknown command.");
    }

    /// <summary>One change at a time, off the interface thread, so Deskori stays usable whatever the other app does.</summary>
    private async Task<T> Alone<T>(Func<T> work)
    {
        if (!await arranging.WaitAsync(10000)) throw new InvalidOperationException("Windows is still busy with the last change.");
        try { return await Task.Run(work); }
        finally { arranging.Release(); }
    }

    private async Task<OpenWindows.Outcome> Rearrange(Func<OpenWindows.Outcome> work)
    {
        var result = await Alone(work);
        if (result.Before.Length > 0) windowsBefore = result.Before;
        else if (result.Problems.Length > 0) throw new InvalidOperationException(result.Problems[0]);
        return result;
    }
    private static object Told(OpenWindows.Outcome result) => new { kept = result.Kept, problems = result.Problems };

    private async Task<object> Place(string id, string zone, string screen, bool shortcut = false)
    {
        nint self = shortcut ? 0 : Handle; // from the page, the window goes right behind Deskori, so the next click still lands here
        var (before, fits, name) = await Alone(() => OpenWindows.Place(id, zone, screen, self, shortcut));
        windowsBefore = [before];
        return new { kept = fits ? Array.Empty<string>() : [name], problems = Array.Empty<string>() };
    }

    /// <summary>For the global shortcuts: the window in use, on the screen it is on.</summary>
    private Task PlaceActive(string zone) => Place(Integration.Foreground().ToString(CultureInfo.InvariantCulture), zone, "", true);
}
