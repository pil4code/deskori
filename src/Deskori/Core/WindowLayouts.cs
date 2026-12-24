using System.Text.Json.Serialization;

namespace Deskori.Core;

/// <summary>A rectangle in real pixels.</summary>
public record Area(int X, int Y, int Width, int Height)
{
    [JsonIgnore] public int Right => X + Width;
    [JsonIgnore] public int Bottom => Y + Height;
}

/// <param name="App">Program name without .exe. Used to find the window again.</param>
/// <param name="Work">The usable part of the screen the window was on.</param>
public record SavedWindow(string App, string Name, string Title, string State, Area Bounds, Area Work, string Screen);
public record WindowLayout(string Id, string Name, DateTimeOffset Saved, SavedWindow[] Windows);

/// <summary>Where windows go, and which open window belongs to which saved one. No Windows calls here.</summary>
public static class WindowLayouts
{
    public const int MostLayouts = 20, MostWindows = 40, MostArranged = 6;

    private static readonly Dictionary<string, (double Left, double Top, double Right, double Bottom)> Tiles = new()
    {
        ["left"] = (0, 0, .5, 1), ["right"] = (.5, 0, 1, 1), ["top"] = (0, 0, 1, .5), ["bottom"] = (0, .5, 1, 1),
        ["topLeft"] = (0, 0, .5, .5), ["topRight"] = (.5, 0, 1, .5), ["bottomLeft"] = (0, .5, .5, 1), ["bottomRight"] = (.5, .5, 1, 1),
        ["thirdLeft"] = (0, 0, 1 / 3d, 1), ["thirdMiddle"] = (1 / 3d, 0, 2 / 3d, 1), ["thirdRight"] = (2 / 3d, 0, 1, 1),
        ["twoThirdsLeft"] = (0, 0, 2 / 3d, 1), ["twoThirdsRight"] = (1 / 3d, 0, 1, 1),
        ["full"] = (0, 0, 1, 1)
    };

    public static bool Known(string zone) => zone == "center" || Tiles.ContainsKey(zone);

    /// <summary>Edges are rounded, not sizes, so neighbours always touch and never overlap.</summary>
    private static Area Part(Area work, double left, double top, double right, double bottom)
    {
        int x = work.X + (int)Math.Round(work.Width * left), y = work.Y + (int)Math.Round(work.Height * top);
        return new(x, y, work.X + (int)Math.Round(work.Width * right) - x, work.Y + (int)Math.Round(work.Height * bottom) - y);
    }

    /// <param name="size">The window's own size. "center" keeps it when it fits.</param>
    public static Area Place(Area work, string zone, Area size)
    {
        if (zone == "center")
        {
            int width = Math.Min(size.Width, work.Width), height = Math.Min(size.Height, work.Height);
            return new(work.X + (work.Width - width) / 2, work.Y + (work.Height - height) / 2, width, height);
        }
        return Tiles.TryGetValue(zone, out var t) ? Part(work, t.Left, t.Top, t.Right, t.Bottom) : throw new ArgumentException("Choose a listed position.");
    }

    public static Area[] Arrange(Area work, string way, int count)
    {
        if (count is < 2 or > MostArranged) throw new ArgumentException($"Choose 2 to {MostArranged} windows.");
        if (way is "side" or "stack")
        {
            if (count != 2) throw new ArgumentException("Choose two windows.");
            return way == "side" ? [Place(work, "left", work), Place(work, "right", work)] : [Place(work, "top", work), Place(work, "bottom", work)];
        }
        if (way != "grid") throw new ArgumentException("Choose a listed arrangement.");
        int[] lines = count switch { 2 => [2], 3 => [3], 4 => [2, 2], 5 => [3, 2], _ => [3, 3] };
        bool tall = work.Height > work.Width; // a screen turned on its side gets columns instead of rows
        List<Area> found = [];
        for (int line = 0; line < lines.Length; line++)
            for (int i = 0; i < lines[line]; i++)
            {
                double from = (double)i / lines[line], to = (i + 1d) / lines[line], start = (double)line / lines.Length, end = (line + 1d) / lines.Length;
                found.Add(tall ? Part(work, start, from, end, to) : Part(work, from, start, to, end));
            }
        return [.. found];
    }

    /// <summary>Moves a saved rectangle to a screen that may have another size, and never out of reach.</summary>
    public static Area Map(Area window, Area from, Area to)
    {
        double wide = (double)to.Width / from.Width, high = (double)to.Height / from.Height;
        int width = Math.Clamp((int)Math.Round(window.Width * wide), 120, Math.Max(120, to.Width + 40));
        int height = Math.Clamp((int)Math.Round(window.Height * high), 60, Math.Max(60, to.Height + 40));
        int x = to.X + (int)Math.Round((window.X - from.X) * wide), y = to.Y + (int)Math.Round((window.Y - from.Y) * high);
        return new(Math.Clamp(x, to.X - width + 120, to.Right - 120), Math.Clamp(y, to.Y - 20, Math.Max(to.Y - 20, to.Bottom - 60)), width, height);
    }

    /// <summary>Titles change all the time, so the closest title of the same app wins. Each window is used once.</summary>
    /// <returns>For every saved window the index of an open one, or -1.</returns>
    public static int[] Match(SavedWindow[] saved, (string App, string Title)[] open)
    {
        var result = Enumerable.Repeat(-1, saved.Length).ToArray();
        var pairs = from s in Enumerable.Range(0, saved.Length)
                    from o in Enumerable.Range(0, open.Length)
                    where saved[s].App.Equals(open[o].App, StringComparison.OrdinalIgnoreCase)
                    orderby Likeness(saved[s].Title, open[o].Title) descending, s, o
                    select (s, o);
        HashSet<int> used = [];
        foreach (var (s, o) in pairs)
            if (result[s] < 0 && used.Add(o)) result[s] = o;
        return result;
    }

    private static double Likeness(string a, string b)
    {
        if (a == b) return 2;
        static HashSet<string> Words(string text) => [.. text.ToLowerInvariant().Split([' ', '-', '|', '*', '\t', '/', '\\', ':', ',', '(', ')', '[', ']'], StringSplitOptions.RemoveEmptyEntries)];
        var (one, two) = (Words(a), Words(b));
        int all = one.Union(two).Count();
        return all == 0 ? 0 : (double)one.Intersect(two).Count() / all;
    }

    public static Workspace Save(Workspace state, string id, string name, SavedWindow[]? windows, DateTimeOffset now)
    {
        if (name.Length is 0 or > 50) throw new ArgumentException("Give the layout a name of up to 50 characters.");
        if (state.Layouts.Any(l => l.Id != id && l.Name.Equals(name, StringComparison.CurrentCultureIgnoreCase))) throw new ArgumentException("You already have a layout with that name.");
        if (windows is { Length: 0 }) throw new InvalidOperationException("Open a window first, then save the layout.");
        windows = windows?.Take(MostWindows).ToArray();
        if (id == "")
        {
            if (state.Layouts.Length >= MostLayouts) throw new InvalidOperationException($"You can keep up to {MostLayouts} layouts. Delete one first.");
            return state with { Layouts = [.. state.Layouts, new(Workspace.Id(), name, now, windows ?? throw new ArgumentException("Nothing to save."))] };
        }
        var old = Find(state, id);
        var next = old with { Name = name, Windows = windows ?? old.Windows, Saved = windows == null ? old.Saved : now };
        return state with { Layouts = [.. state.Layouts.Select(l => l.Id == id ? next : l)] };
    }

    public static WindowLayout Find(Workspace state, string id) => state.Layouts.SingleOrDefault(l => l.Id == id) ?? throw new InvalidOperationException("That layout no longer exists.");

    public static Workspace Delete(Workspace state, string id)
    {
        var item = Find(state, id);
        return Automation.PauseOrphans(state with { Layouts = [.. state.Layouts.Where(l => l != item)] });
    }

    /// <summary>For backups: keeps only what can safely be used.</summary>
    public static WindowLayout[] Clean(WindowLayout[] items)
    {
        static bool Sane(Area? a, int least) => a is { X: > -100000 and < 100000, Y: > -100000 and < 100000 } && a.Width >= least && a.Height >= least && a.Width < 50000 && a.Height < 50000;
        static bool Valid(SavedWindow? w) => w is { App.Length: > 0 and <= 200, Name.Length: <= 200, Title.Length: <= 300, Screen.Length: <= 300, State: "normal" or "max" or "min" } && Sane(w.Bounds, 0) && Sane(w.Work, 1);
        return [.. items.Where(l => l is { Id.Length: > 0 and <= 64, Name.Length: > 0 and <= 50, Windows: not null })
            .Select(l => l with { Windows = [.. l.Windows.Where(Valid).Take(MostWindows)] }).Where(l => l.Windows.Length > 0).DistinctBy(l => l.Id).Take(MostLayouts)];
    }
}
