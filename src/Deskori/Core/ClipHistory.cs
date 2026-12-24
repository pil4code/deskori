namespace Deskori.Core;

public record Clip(string Id, string Text, DateTimeOffset At, bool Pinned = false, string? App = null);

/// <summary>Bounded clipboard history. Pinned items never expire.</summary>
public static class ClipHistory
{
    public const int Limit = 100, LongestText = 100_000, TotalText = 2_000_000;

    public static Clip[] Add(Clip[] list, string text, string? app, DateTimeOffset now)
    {
        if (string.IsNullOrWhiteSpace(text) || text.Length > LongestText) return list;
        if (list.Length > 0 && list[0].Text == text) return list;
        var old = list.FirstOrDefault(c => c.Text == text);
        var item = old == null ? new Clip(Workspace.Id(), text, now, false, app) : old with { At = now, App = app ?? old.App };
        return Trim([item, .. list.Where(c => c.Id != item.Id)]);
    }

    private static Clip[] Trim(Clip[] list)
    {
        int count = 0, size = 0;
        return list.Where(c =>
        {
            if (c.Pinned) return true;
            count++;
            size += c.Text.Length;
            return count <= Limit && size <= TotalText;
        }).ToArray();
    }

    public static Clip[] Pin(Clip[] list, string id) => Trim(list.Select(c => c.Id == id ? c with { Pinned = !c.Pinned } : c).ToArray());
    public static Clip[] Remove(Clip[] list, string id) => list.Where(c => c.Id != id).ToArray();
    public static Clip[] Clear(Clip[] list) => list.Where(c => c.Pinned).ToArray();
}
