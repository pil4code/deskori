using System.Globalization;

namespace Deskori.Core;

/// <param name="When">name, ending, older (days) or larger (MB).</param>
/// <param name="To">A folder inside the one that is tidied. Empty when <paramref name="Folder"/> is set.</param>
/// <param name="Folder">A folder the person chose in Windows.</param>
public record TidyRule(string Id, string When, string Value, string To, string? Folder = null, bool Enabled = true);
/// <summary>The shelf only remembers where a file is.</summary>
public record ShelfItem(string Id, string Path, DateTimeOffset Added);
/// <param name="Most">Suggest a tidy when Downloads has more loose files than this.</param>
/// <param name="Suggested">When the last suggestion was made.</param>
public record TidySet(bool Suggest = false, int Most = 50, DateTimeOffset? Suggested = null)
{
    public TidyRule[] Rules { get; init; } = [];
    public ShelfItem[] Shelf { get; init; } = [];
}

public record LooseFile(string Path, long Size, DateTime Modified);
/// <param name="Folders">Folders are never moved.</param>
/// <param name="More">Files beyond the limit of one tidy.</param>
public record LeftAlone(int Folders = 0, int Hidden = 0, int Unfinished = 0, int Busy = 0, int Shortcuts = 0, int Online = 0, int Links = 0, int More = 0);
/// <param name="Id">Position in the list, short because the page sends many back.</param>
/// <param name="Folder">Full path of the folder it goes to.</param>
/// <param name="Problem">Why it cannot move. Such a file stays where it is.</param>
public record TidyRow(int Id, string Path, long Size, DateTime Modified, string Folder, string Name, string? Problem)
{
    [System.Text.Json.Serialization.JsonIgnore] public string Target => System.IO.Path.Combine(Folder, Name);
}
/// <param name="Stay">Files that no rule wants, or that are in the right folder already.</param>
public record TidyPlan(TidyRow[] Rows, int Stay);

/// <summary>Decides what goes where. Nothing here changes a file.</summary>
public static class Tidy
{
    public const int Most = 5000, MostRules = 50, MostShelf = 300;

    private static readonly (string Name, string Endings)[] Groups =
    [
        ("Pictures", "jpg jpeg jpe jfif png gif bmp webp avif heic heif tif tiff svg ico raw cr2 cr3 nef arw dng orf rw2 psd xcf ai"),
        ("Videos", "mp4 m4v mov mkv avi wmv webm mpg mpeg flv 3gp mts m2ts ogv vob"),
        ("Music", "mp3 m4a aac flac wav ogg oga opus wma aif aiff mid midi m3u m3u8"),
        ("Documents", "pdf doc docx docm dot dotx odt rtf txt md tex pages xls xlsx xlsm xlsb ods csv tsv numbers ppt pptx pptm pps ppsx odp key epub mobi azw3 djvu xps oxps ics vcf eml msg one html htm mhtml srt vtt json xml log"),
        ("Archives", "zip rar 7z tar gz tgz bz2 tbz2 xz txz zst cab iso img lzh z"),
        ("Apps and installers", "exe msi msix msixbundle appx appxbundle appinstaller msp msu bat cmd ps1 jar apk xapk dmg pkg deb rpm")
    ];
    private static readonly Dictionary<string, string> Kinds = Groups.SelectMany(g => g.Endings.Split(' ').Select(e => (e, g.Name))).ToDictionary(x => "." + x.e, x => x.Name, StringComparer.OrdinalIgnoreCase);
    private static readonly string[] Partial = [".crdownload", ".part", ".partial", ".tmp", ".temp", ".download", ".opdownload", ".aria2", ".!ut", ".!qb", SafeMove.Unfinished, Recordings.Unfinished];
    private static readonly string[] Links = [".lnk", ".url", ".appref-ms", ".website"];

    public static string Kind(string name) => Kinds.GetValueOrDefault(System.IO.Path.GetExtension(name), "Other");
    /// <summary>Sorts well by name and is easy to read.</summary>
    public static string Month(DateTime day) => day.ToString("yyyy-MM MMMM", CultureInfo.InvariantCulture);
    private static bool Ends(string name, string[] endings) => endings.Any(e => name.EndsWith(e, StringComparison.OrdinalIgnoreCase));

    // The person's rules

    private static string[] Endings(string value) => [.. value.Split([',', ';', ' '], StringSplitOptions.RemoveEmptyEntries).Select(e => e.TrimStart('*').Trim('.').ToLowerInvariant()).Where(e => e.Length > 0).Distinct()];

    private static bool Network(string path) => path.Length > 2 && path[0] is ('\\' or '/') && path[1] is ('\\' or '/');

    public static TidyRule Validate(TidyRule rule)
    {
        string value = (rule.Value ?? "").Trim(), to = (rule.To ?? "").Trim();
        if (value.Length is 0 or > 120 || value.Any(char.IsControl)) throw new ArgumentException("Fill in the rule with up to 120 characters.");
        switch (rule.When)
        {
            case "name": break;
            case "ending":
                var endings = Endings(value);
                if (endings.Length == 0 || endings.Any(e => e.IndexOfAny(System.IO.Path.GetInvalidFileNameChars()) >= 0)) throw new ArgumentException("Enter endings such as pdf, docx.");
                value = string.Join(", ", endings);
                break;
            case "older":
                if (!int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out int days) || days is < 1 or > 3650) throw new ArgumentException("Use 1 to 3650 days.");
                value = days.ToString(CultureInfo.InvariantCulture);
                break;
            case "larger":
                if (!int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out int size) || size is < 1 or > 1_000_000) throw new ArgumentException("Use 1 to 1,000,000 MB.");
                value = size.ToString(CultureInfo.InvariantCulture);
                break;
            default: throw new ArgumentException("Choose what the rule looks at.");
        }
        if (rule.Folder != null)
        {
            if (rule.Folder.Length > 1000 || rule.Folder.Any(char.IsControl) || !System.IO.Path.IsPathFullyQualified(rule.Folder) || Network(rule.Folder) && rule.Folder[2] is ('?' or '.')) throw new ArgumentException("Choose the folder again.");
            to = "";
        }
        else
        {
            if (to.Length is 0 or > 60) throw new ArgumentException("Give the folder a name with up to 60 characters.");
            if (BatchRename.Problem(@"C:\", to) is { } problem) throw new ArgumentException(problem);
        }
        return rule with { Value = value, To = to };
    }

    public static bool Matches(TidyRule rule, LooseFile file, DateTime now)
    {
        string name = System.IO.Path.GetFileName(file.Path);
        return rule.When switch
        {
            "name" => BatchRename.Split(name).Name.Contains(rule.Value, StringComparison.CurrentCultureIgnoreCase),
            "ending" => Ends(name, [.. Endings(rule.Value).Select(e => "." + e)]),
            "older" => file.Modified < now.AddDays(-int.Parse(rule.Value, CultureInfo.InvariantCulture)),
            "larger" => file.Size > int.Parse(rule.Value, CultureInfo.InvariantCulture) * 1048576L,
            _ => false
        };
    }

    public static TidySet Save(TidySet set, TidyRule rule)
    {
        rule = Validate(rule);
        if (rule.Id.Length == 0)
        {
            if (set.Rules.Length >= MostRules) throw new ArgumentException($"You can keep up to {MostRules} rules.");
            return set with { Rules = [.. set.Rules, rule with { Id = Workspace.Id() }] };
        }
        if (!set.Rules.Any(r => r.Id == rule.Id)) throw new InvalidOperationException("That rule no longer exists.");
        return set with { Rules = [.. set.Rules.Select(r => r.Id == rule.Id ? rule : r)] };
    }
    public static TidySet Shift(TidySet set, string id, int by)
    {
        int from = Array.FindIndex(set.Rules, r => r.Id == id), to = from + by;
        if (from < 0 || by is not (1 or -1)) throw new InvalidOperationException("That rule no longer exists.");
        if (to < 0 || to >= set.Rules.Length) return set;
        var rules = set.Rules.ToArray();
        (rules[from], rules[to]) = (rules[to], rules[from]);
        return set with { Rules = rules };
    }

    /// <summary>For saved files and backups, which can hold anything.</summary>
    public static TidySet Clean(TidySet? set)
    {
        if (set == null) return new();
        static bool Good(TidyRule? rule) { try { return rule is { Id.Length: > 0 and <= 64 } && Validate(rule) != null; } catch (ArgumentException) { return false; } }
        return set with
        {
            Most = Math.Clamp(set.Most, 5, 1000),
            Rules = [.. (set.Rules ?? []).Where(Good).Select(Validate).DistinctBy(r => r.Id).Take(MostRules)],
            Shelf = [.. (set.Shelf ?? []).Where(s => s is { Id.Length: > 0 and <= 64, Path: { Length: > 0 and <= 32000 } path } && System.IO.Path.IsPathFullyQualified(path)).DistinctBy(s => s.Id).Take(MostShelf)]
        };
    }

    /// <summary>A backup may come from someone else. It cannot switch on a rule that sends files to another computer.</summary>
    public static TidySet Restore(TidySet saved, TidySet now) => Clean(saved) with
    {
        Rules = [.. Clean(saved).Rules.Select(r => r.Folder is { } f && Network(f) && !now.Rules.Any(o => string.Equals(o.Folder, f, StringComparison.OrdinalIgnoreCase)) ? r with { Enabled = false } : r)],
        Shelf = now.Shelf, Suggested = now.Suggested // the shelf is not in backups
    };

    // The shelf

    /// <param name="paths">Files that were checked to exist.</param>
    public static TidySet Shelve(TidySet set, IEnumerable<string> paths, DateTimeOffset now)
    {
        var here = set.Shelf.Select(s => s.Path).ToHashSet(StringComparer.OrdinalIgnoreCase);
        ShelfItem[] added = [.. paths.Where(here.Add).Select(p => new ShelfItem(Workspace.Id(), p, now))];
        if (set.Shelf.Length + added.Length > MostShelf) throw new InvalidOperationException($"The shelf holds up to {MostShelf} files.");
        return added.Length == 0 ? set : set with { Shelf = [.. added, .. set.Shelf] };
    }
    /// <summary>The shelf keeps pointing at files that Deskori itself moved or renamed.</summary>
    public static TidySet Follow(TidySet set, IReadOnlyDictionary<string, string> places) =>
        !set.Shelf.Any(s => places.ContainsKey(s.Path)) ? set : set with { Shelf = [.. set.Shelf.Select(s => places.TryGetValue(s.Path, out var now) ? s with { Path = now } : s)] };

    // Suggestions

    /// <summary>At most one a week, also when the clock was changed in between.</summary>
    public static bool Due(TidySet set, DateTimeOffset now) => set.Suggest && (set.Suggested is not { } last || (now - last).Duration() >= TimeSpan.FromDays(7));

    // Looking at a folder

    private static readonly EnumerationOptions All = new() { AttributesToSkip = 0, IgnoreInaccessible = true, ReturnSpecialDirectories = false };

    /// <summary>A quick count without opening any file.</summary>
    public static int Count(string folder) => new DirectoryInfo(folder).EnumerateFiles("*", All)
        .Count(f => (f.Attributes & (FileAttributes.Hidden | FileAttributes.System | FileReads.Online)) == 0 && !Ends(f.Name, Partial) && !Ends(f.Name, Links));

    /// <param name="shortcuts">Also take shortcuts.</param>
    public static (LooseFile[] Files, LeftAlone Left) Look(string folder, bool shortcuts, CancellationToken stop)
    {
        List<LooseFile> files = [];
        List<FileInfo> found = [];
        HashSet<string> loading = new(StringComparer.OrdinalIgnoreCase);
        int folders = 0, hidden = 0, unfinished = 0, busy = 0, links = 0, online = 0, pointers = 0, more = 0;
        foreach (var item in new DirectoryInfo(folder).EnumerateFileSystemInfos("*", All))
        {
            stop.ThrowIfCancellationRequested();
            if (item is not FileInfo file) { if ((item.Attributes & FileAttributes.Hidden) == 0) folders++; continue; }
            if ((file.Attributes & (FileAttributes.Hidden | FileAttributes.System)) != 0) hidden++;
            else if (Ends(file.Name, Partial)) { unfinished++; loading.Add(file.Name); }
            else if ((file.Attributes & FileReads.Online) != 0) online++;
            else if ((file.Attributes & FileAttributes.ReparsePoint) != 0 && file.LinkTarget != null) pointers++;
            else if (!shortcuts && Ends(file.Name, Links)) links++;
            else found.Add(file);
        }
        // Some browsers keep an empty file with the final name next to the unfinished one.
        bool Loading(FileInfo f) => loading.Any(p => p.StartsWith(f.Name + ".", StringComparison.OrdinalIgnoreCase) ||
            f.Length == 0 && p.StartsWith(System.IO.Path.GetFileNameWithoutExtension(f.Name) + ".", StringComparison.OrdinalIgnoreCase));
        foreach (var file in found.OrderBy(f => f.Name, StringComparer.CurrentCultureIgnoreCase))
        {
            stop.ThrowIfCancellationRequested();
            try
            {
                if (loading.Count > 0 && Loading(file)) unfinished++;
                else if (files.Count >= Most) more++;
                else if (SafeMove.Busy(file.FullName)) busy++;
                else files.Add(new(file.FullName, file.Length, file.LastWriteTimeUtc));
            }
            catch (FileNotFoundException) { } // gone meanwhile
        }
        return ([.. files], new(folders, hidden, unfinished, busy, links, online, pointers, more));
    }

    /// <param name="by">kind, month or rules.</param>
    /// <param name="refuse">Says why a folder may not be used, or null.</param>
    /// <param name="exists">True when a file or folder with that full path is there now.</param>
    public static TidyPlan Plan(string root, LooseFile[] files, string by, TidyRule[] rules, DateTime now, Func<string, string?> refuse, Func<string, bool> exists)
    {
        if (by is not ("kind" or "month" or "rules")) throw new ArgumentException("Choose how to sort.");
        rules = by == "rules" ? [.. rules.Where(r => r.Enabled).Select(Validate)] : [];
        List<TidyRow> rows = [];
        var wanted = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var spelled = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase); // "docs" and "Docs" are one folder
        var refused = new Dictionary<string, string?>(StringComparer.OrdinalIgnoreCase);
        int stay = 0;
        foreach (var file in files)
        {
            string name = System.IO.Path.GetFileName(file.Path), folder;
            if (by == "rules")
            {
                var rule = Array.Find(rules, r => Matches(r, file, now));
                if (rule == null) { stay++; continue; }
                folder = rule.Folder is { } chosen ? System.IO.Path.TrimEndingDirectorySeparator(System.IO.Path.GetFullPath(chosen)) : System.IO.Path.Combine(root, rule.To);
            }
            else folder = System.IO.Path.Combine(root, by == "kind" ? Kind(name) : Month(file.Modified.ToLocalTime()));
            if (string.Equals(folder, root, StringComparison.OrdinalIgnoreCase)) { stay++; continue; } // the rule keeps it here
            if (!spelled.TryAdd(folder, folder)) folder = spelled[folder];
            if (!refused.TryGetValue(folder, out var problem)) refused[folder] = problem = refuse(folder);
            string free = name;
            if ((problem ??= BatchRename.Problem(folder, name)) == null)
            {
                free = Free(folder, name, p => wanted.Contains(p) || exists(p));
                problem = BatchRename.Problem(folder, free); // the number can make it too long
                if (problem == null) wanted.Add(System.IO.Path.Combine(folder, free));
            }
            rows.Add(new(rows.Count, file.Path, file.Size, file.Modified, folder, free, problem));
        }
        return new([.. rows], stay);
    }

    /// <summary>The same name, or a numbered one when that is taken.</summary>
    public static string Free(string folder, string name, Func<string, bool> exists)
    {
        var (stem, ending) = BatchRename.Split(name);
        return System.IO.Path.GetFileName(PictureSize.Free(folder, stem, ending, exists));
    }

    // Places

    /// <summary>Why this folder may not be tidied, or null. Give it the real path, with links followed.</summary>
    /// <param name="system">Folders of Windows and of programs. Nothing in them, and nothing that holds them.</param>
    public static string? Refuse(string path, string profile, string[] system)
    {
        path = System.IO.Path.TrimEndingDirectorySeparator(path);
        if (System.IO.Path.GetPathRoot(path) is not { } root || string.Equals(System.IO.Path.TrimEndingDirectorySeparator(root), path, StringComparison.OrdinalIgnoreCase)) return "A whole drive cannot be tidied. Choose a folder on it.";
        profile = System.IO.Path.TrimEndingDirectorySeparator(profile);
        string users = System.IO.Path.GetDirectoryName(profile) ?? "";
        if (string.Equals(path, profile, StringComparison.OrdinalIgnoreCase) || users.Length > 3 && string.Equals(System.IO.Path.GetDirectoryName(path), users, StringComparison.OrdinalIgnoreCase))
            return "That is the main folder of an account. Choose a folder inside it, such as Downloads.";
        if (Duplicates.Inside(path, system) || system.Append(profile).Any(s => s.Length > 0 && Duplicates.Inside(s, [path]))) return "That folder belongs to Windows or your apps. Choose one with your own files.";
        return null;
    }
}
