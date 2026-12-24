using System.Globalization;
using System.Text.RegularExpressions;

namespace Switchboard.Core;

public record SteamEntry(uint AppId, string Name);

/// <summary>Read only the library locations, display name and numeric ID in local manifests.
/// No account, login, playtime or online store requests are needed.</summary>
public static partial class SteamCatalog
{
    [GeneratedRegex(@"^\s*""(path|name|appid)""\s+""([^""]*)""", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex PairPattern();

    public static bool IsTarget(string target, out uint id)
    {
        const string prefix = "steam://rungameid/";
        id = 0;
        return target.StartsWith(prefix, StringComparison.Ordinal) &&
            uint.TryParse(target.AsSpan(prefix.Length), NumberStyles.None, CultureInfo.InvariantCulture, out id) &&
            id > 0 && target == Target(id);
    }

    public static string Target(uint id) => "steam://rungameid/" + id.ToString(CultureInfo.InvariantCulture);

    private static List<(string Key, string Value)> Entries(string path)
    {
        List<(string, string)> result = [];
        try
        {
            var info = new FileInfo(path);
            if (!info.Exists || info.Length > 4_000_000 || info.Attributes.HasFlag(FileAttributes.ReparsePoint)) return [];
            foreach (var line in File.ReadLines(info.FullName))
            {
                if (line.Length > 1024) continue;
                var match = PairPattern().Match(line);
                if (match.Success) result.Add((match.Groups[1].Value.ToLowerInvariant(), match.Groups[2].Value.Replace(@"\\", @"\")));
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException) { }
        return result;
    }

    public static SteamEntry[] Scan(string root)
    {
        HashSet<string> locations = new(StringComparer.OrdinalIgnoreCase);
        void Add(string path)
        {
            try
            {
                if (!Path.IsPathFullyQualified(path) || path.StartsWith(@"\\", StringComparison.Ordinal)) return;
                var folder = Path.GetFullPath(path);
                if (new DriveInfo(Path.GetPathRoot(folder)!).DriveType is not (DriveType.Fixed or DriveType.Removable)) return;
                locations.Add(Path.Combine(folder, "steamapps"));
            }
            catch (Exception e) when (e is IOException or ArgumentException or UnauthorizedAccessException) { }
        }

        Add(root);
        if (locations.Count == 0) return [];
        foreach (var field in Entries(Path.Combine(locations.First(), "libraryfolders.vdf")))
            if (field.Key == "path") Add(field.Value);

        Dictionary<uint, SteamEntry> found = [];
        foreach (var dir in locations)
        {
            try
            {
                if (!Directory.Exists(dir)) continue;
                foreach (var file in Directory.EnumerateFiles(dir, "appmanifest_*.acf", SearchOption.TopDirectoryOnly))
                {
                    var fields = Entries(file);
                    var name = fields.FirstOrDefault(x => x.Key == "name").Value?.Trim();
                    var key = fields.FirstOrDefault(x => x.Key == "appid").Value;
                    if (string.IsNullOrWhiteSpace(name) || !uint.TryParse(key, NumberStyles.None, CultureInfo.InvariantCulture, out uint id)
                        || id is 0 or 228980 || !string.Equals(Path.GetFileName(file), $"appmanifest_{id}.acf", StringComparison.OrdinalIgnoreCase)) continue;
                    found[id] = new(id, name.Length > 64 ? name[..64] : name);
                }
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        }
        return [..found.Values.OrderBy(x => x.Name, StringComparer.CurrentCultureIgnoreCase)];
    }
}
