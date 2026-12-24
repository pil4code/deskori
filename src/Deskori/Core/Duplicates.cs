namespace Deskori.Core;

public record SameFile(string Id, string Path, long Size, DateTime Modified);
public record SameGroup(string Id, string Hash, long Size, SameFile[] Files);
/// <param name="Unread">Files that could not be compared, for example because they were in use.</param>
/// <param name="More">Groups that did not fit in the list.</param>
public record SameScan(SameGroup[] Groups, int Files, int Unread, int More);
/// <param name="Stage">look, compare or check.</param>
public record FileProgress(string Stage, long Done, long Total);
public record RecycleReport(SameGroup[] Groups, int Moved, long Bytes, string[] Problems, bool Stopped);

/// <summary>Finds files with exactly the same content and makes sure one copy always stays.</summary>
public static class Duplicates
{
    public const int MostGroups = 300, MostFiles = 100;

    /// <summary>Links, hidden and system items, and files that are only in the cloud are left out.</summary>
    private static readonly EnumerationOptions Flat = new() { IgnoreInaccessible = true, AttributesToSkip = FileAttributes.ReparsePoint | FileAttributes.System | FileAttributes.Hidden | FileReads.Online };

    public static bool Inside(string path, IEnumerable<string> folders) =>
        folders.Any(f => f.Length > 0 && (Path.TrimEndingDirectorySeparator(path) + "\\").StartsWith(Path.TrimEndingDirectorySeparator(f) + "\\", StringComparison.OrdinalIgnoreCase));

    public static SameScan Find(string root, long minimum, string[] skip, Action<FileProgress> progress, CancellationToken stop)
    {
        var sizes = new Dictionary<long, List<SameFile>>();
        var folders = new Stack<string>([root]);
        int count = 0, unread = 0;
        while (folders.TryPop(out var folder))
        {
            stop.ThrowIfCancellationRequested();
            try
            {
                foreach (var item in new DirectoryInfo(folder).EnumerateFileSystemInfos("*", Flat))
                {
                    stop.ThrowIfCancellationRequested();
                    if (item is DirectoryInfo) { if (!Inside(item.FullName, skip)) folders.Push(item.FullName); }
                    else if (item is FileInfo file)
                    {
                        count++;
                        if (file.Length < Math.Max(1, minimum)) continue;
                        if (!sizes.TryGetValue(file.Length, out var list)) sizes[file.Length] = list = [];
                        list.Add(new("", file.FullName, file.Length, file.LastWriteTimeUtc));
                    }
                }
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
            progress(new("look", count, 0));
        }

        // Same size first, then the first and last part, and only then every byte.
        List<List<SameFile>> likely = [];
        var candidates = sizes.Values.Where(l => l.Count > 1).ToArray();
        long done = 0, total = candidates.Sum(l => (long)l.Count);
        foreach (var list in candidates)
        {
            var seen = new HashSet<string>();
            var parts = new Dictionary<string, List<SameFile>>();
            foreach (var file in list)
            {
                stop.ThrowIfCancellationRequested();
                try
                {
                    using var stream = Unchanged(file);
                    // Two names of one file on the disk. Removing one frees nothing.
                    if (FileReads.Identity(stream) is not { } id || seen.Add(id))
                    {
                        string part = FileReads.Sample(stream, stop);
                        if (!parts.TryGetValue(part, out var same)) parts[part] = same = [];
                        same.Add(file);
                    }
                }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException) { unread++; }
                progress(new("compare", ++done, total));
            }
            likely.AddRange(parts.Values.Where(l => l.Count > 1));
        }

        List<SameGroup> groups = [];
        done = 0;
        total = likely.Sum(l => l.Sum(f => f.Size));
        foreach (var list in likely)
        {
            var same = new Dictionary<string, List<SameFile>>();
            foreach (var file in list)
            {
                long before = done;
                try
                {
                    using var stream = Unchanged(file);
                    string hash = FileReads.Hash(stream, n => progress(new("check", done += n, total)), stop);
                    if (!same.TryGetValue(hash, out var files)) same[hash] = files = [];
                    files.Add(file with { Id = Workspace.Id() });
                }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException) { unread++; }
                done = before + file.Size;
            }
            groups.AddRange(same.Where(s => s.Value.Count > 1).Select(s => new SameGroup(Workspace.Id(), s.Key, list[0].Size,
                [.. s.Value.OrderBy(f => f.Modified).ThenBy(f => f.Path, StringComparer.OrdinalIgnoreCase).Take(MostFiles)])));
        }
        var shown = groups.OrderByDescending(g => g.Size * (g.Files.Length - 1)).Take(MostGroups).ToArray();
        return new(shown, count, unread, groups.Count - shown.Length);
    }

    /// <summary>Opens a file only when it is still the one from the scan and can be read without a download.</summary>
    private static FileStream Unchanged(SameFile file)
    {
        void Look()
        {
            var info = new FileInfo(file.Path);
            if (!info.Exists) throw new FileNotFoundException();
            if ((info.Attributes & (FileReads.Online | FileAttributes.ReparsePoint)) != 0) throw new IOException("Online only.");
            if (info.Length != file.Size || info.LastWriteTimeUtc != file.Modified) throw new InvalidOperationException("It changed since the scan.");
        }
        try
        {
            Look();
            var stream = FileReads.Open(file.Path);
            try { Look(); return stream; } catch { stream.Dispose(); throw; }
        }
        catch (InvalidOperationException e) { throw new ChangedException(e.Message); }
    }
    private sealed class ChangedException(string message) : IOException(message);
    private static string Why(Exception e) => e is ChangedException ? e.Message : FileReads.Why(e);

    /// <summary>Refuses a choice that would remove every copy of something.</summary>
    public static void Check(SameGroup[] groups, IReadOnlySet<string> ids)
    {
        if (ids.Count == 0) throw new ArgumentException("Choose the copies to remove.");
        if (!ids.IsSubsetOf(groups.SelectMany(g => g.Files).Select(f => f.Id))) throw new InvalidOperationException("Scan again and choose listed files.");
        if (groups.Any(g => g.Files.All(f => ids.Contains(f.Id)))) throw new InvalidOperationException("Keep at least one copy in every group.");
    }

    /// <summary>Reads both the copy that stays and the one that goes again right before each move.</summary>
    /// <param name="recycle">Moves one file to the Recycle Bin or throws.</param>
    public static RecycleReport Recycle(SameGroup[] groups, IReadOnlySet<string> ids, Action<string> recycle, Action<FileProgress> progress, CancellationToken stop)
    {
        Check(groups, ids);
        List<string> problems = [];
        var gone = new HashSet<string>();
        long bytes = 0, done = 0;
        bool stopped = false;
        try
        {
            foreach (var group in groups.Where(g => g.Files.Any(f => ids.Contains(f.Id))))
            {
                FileStream? kept = null;
                try
                {
                    foreach (var file in group.Files.Where(f => !ids.Contains(f.Id)))
                    {
                        try
                        {
                            kept = Unchanged(file); // stays open, so nobody can change or remove it meanwhile
                            if (FileReads.Hash(kept, _ => { }, stop) == group.Hash) break;
                        }
                        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
                        kept?.Dispose();
                        kept = null;
                    }
                    foreach (var file in group.Files.Where(f => ids.Contains(f.Id)))
                    {
                        stop.ThrowIfCancellationRequested();
                        string name = Path.GetFileName(file.Path);
                        if (kept == null) problems.Add(name + ": The copy you keep changed or cannot be read, so this one stays.");
                        else try
                        {
                            using (var stream = Unchanged(file))
                            {
                                if (FileReads.Identity(stream) is { } id && id == FileReads.Identity(kept)) throw new ChangedException("It is the same file as the copy you keep.");
                                if (FileReads.Hash(stream, _ => { }, stop) != group.Hash) throw new ChangedException("It changed since the scan.");
                            }
                            Unchanged(file).Dispose();
                            recycle(file.Path);
                            gone.Add(file.Id);
                            bytes += file.Size;
                        }
                        catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidOperationException or ArgumentException && e is not OperationCanceledException) { problems.Add(name + ": " + Why(e)); }
                        progress(new("recycle", ++done, ids.Count));
                    }
                }
                finally { kept?.Dispose(); }
            }
        }
        catch (OperationCanceledException) { stopped = true; }
        var left = groups.Select(g => g with { Files = [.. g.Files.Where(f => !gone.Contains(f.Id))] }).Where(g => g.Files.Length > 1).ToArray();
        return new(left, gone.Count, bytes, [.. problems.Take(20)], stopped);
    }
}

/// <summary>Sizes for copies of pictures.</summary>
public static class PictureSize
{
    /// <param name="side">none, width, height or longest.</param>
    /// <summary>Keeps the shape and never makes a picture larger.</summary>
    public static (int Width, int Height) Fit(int width, int height, string side, int limit)
    {
        int now = side switch { "width" => width, "height" => height, "longest" => Math.Max(width, height), _ => 0 };
        if (now <= limit || limit <= 0) return (width, height);
        double scale = (double)limit / now;
        return (Math.Max(1, (int)Math.Round(width * scale)), Math.Max(1, (int)Math.Round(height * scale)));
    }

    /// <summary>A name that is still free, such as "Beach (2).jpg".</summary>
    public static string Free(string folder, string name, string ending, Func<string, bool> exists)
    {
        for (int i = 1; ; i++)
        {
            string path = Path.Combine(folder, i == 1 ? name + ending : $"{name} ({i}){ending}");
            if (!exists(path)) return path;
        }
    }
}
