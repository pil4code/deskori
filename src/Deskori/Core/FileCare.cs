namespace Deskori.Core;

public record Usage(long Bytes, int Files);
public record BigFile(string Path, long Size, DateTime Modified);

/// <summary>File walks that never follow links out of the folder they were given.</summary>
public static class FileCare
{
    private static readonly EnumerationOptions Walk = new()
    {
        RecurseSubdirectories = true, IgnoreInaccessible = true,
        AttributesToSkip = FileAttributes.ReparsePoint, ReturnSpecialDirectories = false
    };

    private static DirectoryInfo? Root(string path)
    {
        if (!System.IO.Path.IsPathFullyQualified(path)) return null;
        var root = new DirectoryInfo(path);
        // A drive root is never a cleanup folder, whatever an environment variable says.
        return root.Exists && root.Parent != null && !root.Attributes.HasFlag(FileAttributes.ReparsePoint) ? root : null;
    }

    private static IEnumerable<FileInfo> Old(DirectoryInfo root, DateTime before) =>
        root.EnumerateFiles("*", Walk).Where(f =>
        {
            try { return f.LastWriteTimeUtc < before && f.CreationTimeUtc < before; }
            catch (IOException) { return false; }
        });

    public static Usage Measure(string path, DateTime before)
    {
        long bytes = 0;
        int files = 0;
        if (Root(path) is not { } root) return new(0, 0);
        foreach (var file in Old(root, before))
            try { bytes += file.Length; files++; } catch (IOException) { }
        return new(bytes, files);
    }

    /// <summary>Files in use, or newer than the cutoff, stay. Returns only what was really removed.</summary>
    public static Usage Clean(string path, DateTime before)
    {
        long bytes = 0;
        int files = 0;
        if (Root(path) is not { } root) return new(0, 0);
        foreach (var file in Old(root, before).ToArray())
            try
            {
                long size = file.Length;
                file.Delete();
                bytes += size;
                files++;
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        foreach (var folder in root.EnumerateDirectories("*", Walk).OrderByDescending(d => d.FullName.Length).ToArray())
            try
            {
                if (folder.CreationTimeUtc < before && !folder.EnumerateFileSystemInfos().Any()) folder.Delete(false);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        return new(bytes, files);
    }

    public static BigFile[] Largest(string path, int count, long minimum, CancellationToken stop, params string[] skip)
    {
        var best = new PriorityQueue<BigFile, long>();
        var folders = new Stack<string>([path]);
        var flat = new EnumerationOptions { IgnoreInaccessible = true, AttributesToSkip = FileAttributes.ReparsePoint };
        while (folders.TryPop(out var folder))
        {
            stop.ThrowIfCancellationRequested();
            try
            {
                foreach (var item in new DirectoryInfo(folder).EnumerateFileSystemInfos("*", flat))
                {
                    if (item is DirectoryInfo)
                    {
                        if (!skip.Contains(item.FullName, StringComparer.OrdinalIgnoreCase)) folders.Push(item.FullName);
                    }
                    else if (item is FileInfo file && file.Length >= minimum)
                    {
                        best.Enqueue(new(file.FullName, file.Length, file.LastWriteTime), file.Length);
                        if (best.Count > count) best.Dequeue();
                    }
                }
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        }
        return [.. best.UnorderedItems.Select(x => x.Element).OrderByDescending(x => x.Size)];
    }
}
