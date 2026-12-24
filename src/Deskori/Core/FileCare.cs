using System.Runtime.InteropServices;

namespace Deskori.Core;

public record Usage(long Bytes, int Files);
public record Cleaned(long Bytes, int Files, bool BinFailed);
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

    [StructLayout(LayoutKind.Sequential)]
    private struct Times { public long Created, Accessed, Written, Changed; public uint Attributes; }
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern Microsoft.Win32.SafeHandles.SafeFileHandle CreateFileW(string path, uint access, uint share, nint security, uint mode, uint flags, nint template);
    [DllImport("kernel32.dll")]
    private static extern bool GetFileInformationByHandleEx(Microsoft.Win32.SafeHandles.SafeFileHandle file, int kind, out Times times, int size);

    /// <summary>Moving an old file keeps its dates, but Windows also records when it was moved. Unknown counts as new.</summary>
    private static bool Settled(FileInfo file, DateTime before)
    {
        try
        {
            if (file.LastWriteTimeUtc >= before || file.CreationTimeUtc >= before) return false;
            const uint attributesOnly = 0x80, shareAll = 7, existing = 3, openLinkItself = 0x200000;
            using var handle = CreateFileW(@"\\?\" + file.FullName, attributesOnly, shareAll, 0, existing, openLinkItself, 0);
            return !handle.IsInvalid && GetFileInformationByHandleEx(handle, 0, out var times, Marshal.SizeOf<Times>()) &&
                times.Written < before.ToFileTimeUtc() && times.Changed < before.ToFileTimeUtc();
        }
        catch (Exception e) when (e is IOException or ArgumentException) { return false; }
    }

    private static IEnumerable<FileInfo> Old(DirectoryInfo root, DateTime before) =>
        root.EnumerateFiles("*", Walk).Where(f => Settled(f, before));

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
                file.Refresh();
                if (!file.Exists || !Settled(file, before)) continue; // changed since the list was made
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
        // Also skip files that exist only in the cloud (they take no space here), and Windows' own paging files.
        const FileAttributes online = FileAttributes.Offline | (FileAttributes)0x40000 | (FileAttributes)0x400000;
        var flat = new EnumerationOptions { IgnoreInaccessible = true, AttributesToSkip = FileAttributes.ReparsePoint | FileAttributes.System | online };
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
