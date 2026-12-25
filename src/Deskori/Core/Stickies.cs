using System.Drawing;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace Deskori.Core;

/// <param name="Id">The note it shows. Its text lives only in the note.</param>
/// <param name="X">Screen pixels. Kept as chosen while its screen is away, so it goes back there later.</param>
/// <param name="Width">Size at 100% scale, so it looks the same on every screen.</param>
public record Sticky(string Id, int X, int Y, int Width = Stickies.UsualWidth, int Height = Stickies.UsualHeight, string Color = "peach", bool Front = false);

public static partial class Stickies
{
    public const int Most = 12, UsualWidth = 270, UsualHeight = 250, LeastWidth = 190, LeastHeight = 130, MostSide = 1600, MostText = 30000, HeaderHeight = 34;
    public static readonly string[] Colors = ["peach", "aqua", "blue", "pink", "iris"];

    /// <param name="area">The free area of the screen the person is looking at.</param>
    /// <param name="scale">1 at 100%.</param>
    public static Workspace Open(Workspace s, string id, Rectangle area, double scale)
    {
        if (!s.Notes.Any(n => n.Id == id)) throw new InvalidOperationException("That note no longer exists.");
        if (s.Stickies.Any(k => k.Id == id)) return s;
        var kept = s.Stickies.Where(k => s.Notes.Any(n => n.Id == k.Id)).ToArray();
        if (kept.Length >= Most) throw new InvalidOperationException($"You can keep up to {Most} notes on the desktop. Take one off first.");
        // From the top right corner, each a little lower, on the first step that is still free.
        int width = (int)(UsualWidth * scale), height = (int)(UsualHeight * scale), step = (int)(38 * scale), margin = (int)(28 * scale);
        Point Spot(int n) => new(Math.Max(area.Left, area.Right - width - margin - n * step), Math.Max(area.Top, Math.Min(area.Top + margin + n * step, area.Bottom - height)));
        var spot = Enumerable.Range(0, Most).Select(Spot).Where(p => kept.All(k => Math.Abs(k.X - p.X) + Math.Abs(k.Y - p.Y) > step / 2)).Append(Spot(0)).First(); // a small screen can be full
        return s with { Stickies = [.. kept, new(id, spot.X, spot.Y, Color: Colors[kept.Length % Colors.Length])] };
    }

    public static Workspace Close(Workspace s, string id) => s.Stickies.Any(k => k.Id == id) ? s with { Stickies = s.Stickies.Where(k => k.Id != id).ToArray() } : s;

    public static Workspace Change(Workspace s, string id, Func<Sticky, Sticky> change)
    {
        var old = s.Stickies.FirstOrDefault(k => k.Id == id);
        if (old == null) return s;
        var next = change(old);
        next = next with { Id = id, Width = Math.Clamp(next.Width, LeastWidth, MostSide), Height = Math.Clamp(next.Height, LeastHeight, MostSide), Color = Colors.Contains(next.Color) ? next.Color : Colors[0] };
        return next == old ? s : s with { Stickies = s.Stickies.Select(k => k.Id == id ? next : k).ToArray() };
    }

    /// <summary>What was typed on the desktop becomes the text of the note. The title, pin and place in the list stay.</summary>
    public static Workspace Write(Workspace s, string id, string body, DateTimeOffset now) =>
        body.Length > MostText || !s.Notes.Any(n => n.Id == id && n.Body != body) ? s :
            s with { Notes = s.Notes.Select(n => n.Id == id ? n with { Body = body, Updated = now } : n).ToArray() };

    /// <summary>
    /// The text saved last stays in the note. When it was written without seeing a newer text from the desktop,
    /// that text becomes a note of its own, so nothing anyone typed is lost.
    /// </summary>
    /// <param name="seen">The text the editor started from.</param>
    public static Note? Overtaken(Note current, string? seen, string body, DateTimeOffset now)
    {
        if (seen == null || current.Body == seen || string.IsNullOrWhiteSpace(current.Body) || body.Contains(current.Body, StringComparison.Ordinal)) return null;
        const string mark = " (desktop text)";
        var title = current.Title.Length == 0 ? "Note" : current.Title;
        return new(Workspace.Id(), (title.Length > 120 - mark.Length ? title[..(120 - mark.Length)] : title) + mark, current.Body, false, now);
    }

    /// <summary>Where the window goes now. It moves only when its top edge, the part to drag it by, is out of reach.</summary>
    /// <param name="areas">The free area of every screen, the main one first.</param>
    public static Rectangle Fit(Rectangle wanted, Rectangle[] areas)
    {
        if (areas.Length == 0) return wanted;
        var top = new Rectangle(wanted.X, wanted.Y, wanted.Width, Math.Min(wanted.Height, HeaderHeight));
        if (areas.Any(a => Rectangle.Intersect(a, top) is { Width: >= 90, Height: >= 20 })) return wanted;
        static long Gap(Rectangle a, Point p)
        {
            long x = Math.Max(0, Math.Max((long)a.Left - p.X, (long)p.X - a.Right)), y = Math.Max(0, Math.Max((long)a.Top - p.Y, (long)p.Y - a.Bottom));
            return x * x + y * y;
        }
        var middle = new Point(Middle(wanted.X, wanted.Width), Middle(wanted.Y, wanted.Height));
        var area = areas.OrderBy(a => Gap(a, middle)).First();
        int width = Math.Min(wanted.Width, area.Width), height = Math.Min(wanted.Height, area.Height);
        return new(Math.Clamp(wanted.X, area.Left, area.Right - width), Math.Clamp(wanted.Y, area.Top, area.Bottom - height), width, height);
    }
    private static int Middle(int start, int length) => (int)Math.Clamp((long)start + length / 2, -1_000_000, 1_000_000);

    public const char Empty = '☐', Done = '☑';
    [GeneratedRegex(@"^- \[([ xX])\] ", RegexOptions.Multiline)] private static partial Regex Saved();
    [GeneratedRegex(@"^([☐☑]) ?", RegexOptions.Multiline)] private static partial Regex Shown();
    /// <summary>Checklist lines are saved as "- [ ] milk" and shown with a box.</summary>
    public static string Show(string body) => Saved().Replace(body.Replace("\r\n", "\n").Replace("\0", ""), m => (m.Groups[1].Value == " " ? Empty : Done) + " ");
    public static string Save(string shown) => Shown().Replace(shown.Replace("\r\n", "\n").Replace('\r', '\n'), m => m.Groups[1].Value[0] == Empty ? "- [ ] " : "- [x] ");

    /// <summary>For a restored backup: windows belong to this PC and stay when their note is still there.</summary>
    public static Sticky[] Keep(Sticky[] items, Note[] notes) => items.Where(k => k is { Id: not null } && notes.Any(n => n.Id == k.Id)).DistinctBy(k => k.Id).Take(Most).ToArray();
}
