using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace Deskori.Core;

public record Snippet(string Id, string Name, string Text, string Group = "", bool Pinned = false);

/// <summary>Saved pieces of text, and the blanks that are filled in when one is copied.</summary>
public static partial class Snippets
{
    public const int Most = 200, Longest = 20_000, Together = 400_000;

    [GeneratedRegex(@"\{(date|time|clipboard)\}", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Blank();

    private static bool Valid(Snippet s) => s is { Id.Length: > 0 and <= 64, Name.Length: > 0 and <= 80, Text.Length: > 0 and <= Longest, Group.Length: <= 40 } &&
        !string.IsNullOrWhiteSpace(s.Name) && !string.IsNullOrWhiteSpace(s.Text) && !(s.Name + s.Text + s.Group).Contains('\0');

    public static Workspace Apply(Workspace s, string command, JsonElement p)
    {
        var id = p.Text("id", 64, false);
        var old = s.Snippets.SingleOrDefault(n => n.Id == id);
        if (old == null && (id != "" || command != "text.save")) throw new InvalidOperationException("That snippet no longer exists.");
        switch (command)
        {
            case "text.save":
            {
                var item = new Snippet(old?.Id ?? Workspace.Id(), p.Text("name", 80), p.GetProperty("text").GetString() ?? "", p.Text("group", 40, false), p.GetProperty("pinned").GetBoolean());
                if (!Valid(item)) throw new ArgumentException("Add some text and keep it under 20,001 characters.");
                if (old == null && s.Snippets.Length >= Most) throw new ArgumentException($"You can keep up to {Most} snippets.");
                // The same group in other letters would show up twice.
                if (s.Snippets.FirstOrDefault(n => n.Id != id && n.Group.Equals(item.Group, StringComparison.CurrentCultureIgnoreCase)) is { } same) item = item with { Group = same.Group };
                Snippet[] next = old == null ? [item, .. s.Snippets] : [.. s.Snippets.Select(n => n.Id == id ? item : n)];
                if (item.Text.Length > (old?.Text.Length ?? 0) && next.Sum(n => n.Text.Length) > Together) throw new ArgumentException("Your snippets are full. Delete or shorten one first.");
                return s with { Snippets = next };
            }
            case "text.pin": return s with { Snippets = [.. s.Snippets.Select(n => n.Id == id ? n with { Pinned = !n.Pinned } : n)] };
            case "text.delete": return s with { Snippets = [.. s.Snippets.Where(n => n.Id != id)] };
            default: throw new ArgumentException("Unknown command.");
        }
    }

    /// <summary>Keeps what is usable from a backup, within the same limits.</summary>
    public static Snippet[] Clean(Snippet[] items)
    {
        int total = 0;
        return [.. items.Where(s => s is { Id: not null, Name: not null, Text: not null }).Select(s => s with { Group = s.Group ?? "" })
            .Where(Valid).DistinctBy(s => s.Id).Take(Most).TakeWhile(s => (total += s.Text.Length) <= Together)];
    }

    /// <summary>Windows ends lines with two characters. Older text fields show everything on one line without them.</summary>
    public static string ForClipboard(string text) => text.Replace("\r\n", "\n").Replace("\n", "\r\n");

    public static bool NeedsClipboard(string text) => Blank().Matches(text).Any(m => m.Value.Equals("{clipboard}", StringComparison.OrdinalIgnoreCase));

    /// <summary>Fills every blank in one pass, so copied text that contains {date} stays as it is.</summary>
    public static string Fill(string text, DateTime now, bool use24Hour, CultureInfo culture, string clipboard) =>
        Blank().Replace(text, m => m.Value.ToLowerInvariant() switch
        {
            "{date}" => now.ToString("d", culture),
            "{time}" => now.ToString(use24Hour ? "HH:mm" : "h:mm tt", CultureInfo.InvariantCulture),
            _ => clipboard
        });
}
