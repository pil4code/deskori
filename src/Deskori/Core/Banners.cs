namespace Deskori.Core;

/// <summary>
/// Many areas can have news at once, such as after sleep. Windows shows one banner at a time, so news that comes
/// close together becomes one banner that names all of it.
/// </summary>
public sealed class Banners
{
    public const int Apart = 5000;
    private readonly List<(Alert Alert, string Page)> waiting = [];
    private long next;

    public void Add(Alert alert, string page)
    {
        waiting.RemoveAll(w => w.Alert.Title == alert.Title && w.Alert.Body == alert.Body);
        waiting.Add((alert, page));
    }
    public void Clear() => waiting.Clear();

    /// <param name="time">Milliseconds that never jump.</param>
    public (Alert Alert, string Page)? Take(long time)
    {
        if (waiting.Count == 0 || time < next) return null;
        next = time + Apart;
        var all = waiting.ToArray();
        waiting.Clear();
        if (all.Length == 1) return all[0];
        const int most = 4;
        var names = string.Join(", ", all.Take(most).Select(w => w.Alert.Title.Length > 45 ? w.Alert.Title[..44].TrimEnd() + "…" : w.Alert.Title));
        return (all[^1].Alert with { Title = all.Length + " new alerts", Body = names + (all.Length > most ? $" and {all.Length - most} more" : "") },
            all.All(w => w.Page == all[0].Page) ? all[0].Page : "alerts");
    }
}
