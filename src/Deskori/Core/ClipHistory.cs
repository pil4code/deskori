namespace Deskori.Core;

public record Clip(string Id, string Text, DateTimeOffset At, bool Pinned = false, string? App = null, ClipImage? Image = null);

/// <summary>Only a small preview lives in the list. The full picture has its own encrypted file.</summary>
public record ClipImage(string Hash, int Width, int Height, string Preview);

/// <summary>Bounded clipboard history. Pinned items never expire.</summary>
public static class ClipHistory
{
    public const int Limit = 100, LongestText = 100_000, TotalText = 2_000_000, ImageLimit = 20;

    public static Clip[] Add(Clip[] list, string text, string? app, DateTimeOffset now)
    {
        if (string.IsNullOrWhiteSpace(text) || text.Length > LongestText) return list;
        if (list.Length > 0 && list[0].Text == text) return list;
        var old = list.FirstOrDefault(c => c.Text == text);
        var item = old == null ? new Clip(Workspace.Id(), text, now, false, app) : old with { At = now, App = app ?? old.App };
        return Trim([item, .. list.Where(c => c.Id != item.Id)]);
    }

    public static Clip[] AddImage(Clip[] list, string id, ClipImage image, string? app, DateTimeOffset now)
    {
        if (list.Length > 0 && list[0].Image?.Hash == image.Hash) return list;
        var old = list.FirstOrDefault(c => c.Image?.Hash == image.Hash);
        var item = old == null ? new Clip(id, "", now, false, app, image) : old with { At = now, App = app ?? old.App };
        // Pictures take a moment to store. Something copied meanwhile stays above this one.
        var rest = list.Where(c => c.Id != item.Id).ToArray();
        int newer = rest.TakeWhile(c => c.At > now).Count();
        return Trim([.. rest[..newer], item, .. rest[newer..]]);
    }

    private static Clip[] Trim(Clip[] list)
    {
        int count = 0, size = 0, images = 0;
        return list.Where(c =>
        {
            if (c.Pinned) return true;
            count++;
            if (c.Image != null && ++images > ImageLimit) return false;
            size += c.Text.Length;
            return count <= Limit && size <= TotalText;
        }).ToArray();
    }

    public static Clip[] Pin(Clip[] list, string id) => Trim(list.Select(c => c.Id == id ? c with { Pinned = !c.Pinned } : c).ToArray());
    public static Clip[] Remove(Clip[] list, string id) => list.Where(c => c.Id != id).ToArray();
    public static Clip[] Clear(Clip[] list) => list.Where(c => c.Pinned).ToArray();
}
