using System.Text.Json;

namespace Deskori.Core;

public record PlaceItem(string Name, long Bytes);
/// <param name="Cut">Size of the largest item that did not fit in the list, or 0 when all did.</param>
public record PlaceSizes(string Path, DateTimeOffset At, long Bytes, PlaceItem[] Items, long Cut = 0);
public record PlaceFile(int Version, PlaceSizes[] Places);
public record StorageChange(string Name, long Before, long After);
public record StorageGrowth(DateTimeOffset At, long Before, long After, StorageChange[] Grew, StorageChange[] Shrank);

/// <summary>The sizes one level deep from the last scan of each place, in a small file that is never part of a backup.</summary>
public sealed class StorageHistory(string folder)
{
    public const int MostPlaces = 12, MostItems = 100;
    private const long Notable = 1 << 20;
    private readonly string path = Path.Combine(folder, "storage-sizes.json");

    public PlaceSizes[] Load()
    {
        try
        {
            if (new FileInfo(path) is not { Exists: true, Length: < 2_000_000 }) return [];
            var file = JsonSerializer.Deserialize<PlaceFile>(File.ReadAllText(path), Workspace.Json);
            if (file is not { Version: 1, Places: not null }) return [];
            return [.. file.Places.Where(p => p is { Path.Length: > 0, Bytes: >= 0, Cut: >= 0, Items: not null } && p.Items.All(i => i is { Name: not null, Bytes: >= 0 })).Take(MostPlaces)];
        }
        catch (Exception e) when (e is JsonException or IOException or UnauthorizedAccessException) { return []; }
    }

    public static PlaceSizes Summary(string path, DateTimeOffset at, long bytes, PlaceItem[] items)
    {
        var sorted = items.OrderByDescending(i => i.Bytes).ToArray();
        return new(path, at, bytes, [.. sorted.Take(MostItems)], sorted.Length > MostItems ? sorted[MostItems].Bytes : 0);
    }

    /// <summary>Compares with the last scan of the same place and remembers this one instead.</summary>
    public StorageGrowth? Replace(PlaceSizes now)
    {
        var places = Load();
        var old = places.FirstOrDefault(p => p.Path.Equals(now.Path, StringComparison.OrdinalIgnoreCase));
        Save([now, .. places.Where(p => p != old).OrderByDescending(p => p.At).Take(MostPlaces - 1)]);
        return old == null ? null : Compare(old, now);
    }

    public static StorageGrowth Compare(PlaceSizes old, PlaceSizes now)
    {
        static Dictionary<string, long> Sizes(PlaceSizes p) => p.Items.DistinctBy(i => i.Name, StringComparer.OrdinalIgnoreCase).ToDictionary(i => i.Name, i => i.Bytes, StringComparer.OrdinalIgnoreCase);
        var (before, after) = (Sizes(old), Sizes(now));
        // Something missing from a full list was at most as large as the first one that did not fit.
        var changes = before.Keys.Union(after.Keys, StringComparer.OrdinalIgnoreCase)
            .Select(n => new StorageChange(n, before.GetValueOrDefault(n, old.Cut), after.GetValueOrDefault(n, now.Cut))).ToArray();
        return new(old.At, old.Bytes, now.Bytes,
            [.. changes.Where(c => c.After - c.Before >= Notable).OrderByDescending(c => c.After - c.Before).Take(6)],
            [.. changes.Where(c => c.Before - c.After >= Notable).OrderByDescending(c => c.Before - c.After).Take(3)]);
    }

    private void Save(PlaceSizes[] places)
    {
        string temporary = path + "." + Workspace.Id() + ".tmp";
        try
        {
            File.WriteAllText(temporary, JsonSerializer.Serialize(new PlaceFile(1, places), Workspace.Json));
            File.Move(temporary, path, true);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) // the comparison is nice to have
        {
            try { File.Delete(temporary); } catch (Exception again) when (again is IOException or UnauthorizedAccessException) { }
        }
    }
    public void Clear() => File.Delete(path);
}
