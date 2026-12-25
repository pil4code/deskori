using System.Collections.Frozen;
using System.IO.Enumeration;
using System.Runtime.InteropServices;

namespace Deskori.Core;

public record StorageProgress(long Files, long Folders, long Bytes, string At);
/// <param name="Bytes">Space on the drive, which is less than the length for compressed and sparse files.</param>
public readonly record struct StorageFile(string Name, long Bytes, long Length, DateTime Modified, byte Kind);
public record StorageCrumb(string Id, string Name);
public record StoragePart(string Name, bool Folder, long Bytes, string Kind);
/// <param name="Locked">Why it must stay, or null when it may go to the Recycle Bin.</param>
public record StorageItem(string Id, string Name, bool Folder, long Bytes, long Files, string Kind, DateTime? Modified, string? Locked, StoragePart[] Inside);
/// <param name="Rest">Smaller files and folders that are only known as a sum.</param>
public record StorageView(string Id, string Name, string Path, StorageCrumb[] Crumbs, long Bytes, long Files, Dictionary<string, long> Kinds, StorageItem[] Items, long Rest, long RestFiles);

public sealed class StorageFolder(string name, StorageFolder? parent)
{
    public string Name { get; } = name;
    public StorageFolder? Parent { get; } = parent;
    public long Bytes, Files, Small, SmallFiles;
    public readonly long[] Kinds = new long[StorageScan.Kinds.Length];
    public List<StorageFolder> Inside = [];
    public StorageFile[] Largest = [];
    public byte Kind => (byte)Array.IndexOf(Kinds, Kinds.Max());
}

/// <summary>Adds up what fills a folder. It reads only names and sizes, never content, and never follows links.</summary>
public sealed class StorageScan
{
    /// <summary>Folders and files remembered by name. When there are more, the smallest become part of a sum.</summary>
    public const int MostKept = 250_000, MostPerFolder = 100, MostShown = 150;
    public static readonly string[] Kinds = ["video", "pictures", "music", "documents", "apps", "archives", "other"];
    private const byte Apps = 4, Other = 6;

    public string Path { get; }
    public StorageFolder Root { get; }
    public DateTimeOffset At { get; } = DateTimeOffset.Now;
    /// <summary>Folders that Windows did not let us read, links that were not followed and items that are only in the cloud.</summary>
    public int Denied { get; private set; }
    public int Links { get; private set; }
    public int Online { get; private set; }
    public long Folders { get; private set; }
    private long files, bytes, next, floor;
    private int held;
    private string at = "";

    private static readonly FrozenDictionary<string, byte> Endings = new (byte Kind, string List)[]
    {
        (0, "mp4 mkv avi mov wmv webm m4v mpg mpeg ts m2ts mts flv vob 3gp ogv"),
        (1, "jpg jpeg png gif bmp webp heic heif avif tif tiff svg raw cr2 cr3 nef arw dng orf rw2 psd ico jxl xcf"),
        (2, "mp3 flac wav m4a aac ogg oga opus wma aiff aif mid midi alac ape"),
        (3, "pdf doc docx xls xlsx ppt pptx odt ods odp txt rtf md csv epub mobi azw3 one pages numbers key tex htm html json xml log pst ost eml"),
        (4, "exe dll msi msix appx msixbundle appxbundle sys pak vpk uasset ucas utoc assets ress bundle bin dat wad rpf forge jar apk so node ocx cab mui pdb lib obj winmd vhd vhdx vmdk vdi qcow2"),
        (5, "zip rar 7z gz tar xz bz2 zst tgz iso img bak wim esd lz4")
    }.SelectMany(k => k.List.Split(' ').Select(e => (e, k.Kind))).ToFrozenDictionary(x => x.e, x => x.Kind, StringComparer.OrdinalIgnoreCase);
    private static readonly FrozenDictionary<string, byte>.AlternateLookup<ReadOnlySpan<char>> ByEnding = Endings.GetAlternateLookup<ReadOnlySpan<char>>();
    // Files without a known ending in here are nearly always part of an app or a game.
    private static readonly FrozenSet<string> AppPlaces = new[] { "Windows", "Program Files", "Program Files (x86)", "ProgramData", "WindowsApps", "steamapps", "XboxGames", "Epic Games" }.ToFrozenSet(StringComparer.OrdinalIgnoreCase);

    public static string KindOf(string name, bool app = false) => Kinds[Sort(name, app)];
    private static byte Sort(ReadOnlySpan<char> name, bool app)
    {
        int dot = name.LastIndexOf('.');
        return dot >= 0 && ByEnding.TryGetValue(name[(dot + 1)..], out byte kind) ? kind : app ? Apps : Other;
    }

    private StorageScan(string path)
    {
        Path = path;
        Root = new(System.IO.Path.GetFileName(System.IO.Path.TrimEndingDirectorySeparator(path)) is { Length: > 0 } name ? name : path, null);
    }

    private sealed record Step(StorageFolder Folder, string Path, bool App, List<string> Next) { public int Done; }

    /// <param name="path">A full path on a drive of this PC, see <see cref="RealPath"/>.</param>
    public static StorageScan Run(string path, Action<StorageProgress> progress, CancellationToken stop, int most = MostKept)
    {
        var scan = new StorageScan(path);
        bool app = path.Split('\\').Any(AppPlaces.Contains);
        List<string> first = [];
        if (scan.Read(scan.Root, Raw(path), app, first, progress, stop) is { } error)
            throw new InvalidOperationException("Windows does not let Deskori read this place. " + FileReads.Why(error));
        // Depth first with an own stack, so very deep folders are no problem and every folder is finished once.
        var steps = new Stack<Step>([new(scan.Root, Raw(path), app, first)]);
        while (steps.TryPeek(out var step))
        {
            stop.ThrowIfCancellationRequested();
            if (step.Done < step.Next.Count)
            {
                string name = step.Next[step.Done++];
                if (steps.Count == 1) scan.at = name;
                var folder = new StorageFolder(name, step.Folder);
                List<string> next = [];
                bool inApps = step.App || AppPlaces.Contains(name);
                string full = System.IO.Path.Join(step.Path, name);
                scan.Folders++;
                if (scan.Read(folder, full, inApps, next, progress, stop) is { } problem && problem is not (DirectoryNotFoundException or FileNotFoundException)) scan.Denied++;
                steps.Push(new(folder, full, inApps, next));
                continue;
            }
            steps.Pop();
            var done = step.Folder;
            if (done.Parent is not { } parent) break;
            Add(parent, done.Bytes, done.Files, done.Kinds);
            if (done.Bytes == 0 || done.Bytes < scan.floor) Lump(parent, done.Bytes, done.Files);
            else
            {
                parent.Inside.Add(done);
                scan.held++;
            }
            if (scan.held > most) scan.Trim(steps.Select(s => s.Folder).ToArray(), most);
        }
        progress(new(scan.files, scan.Folders, scan.bytes, ""));
        return scan;
    }

    private static void Add(StorageFolder to, long bytes, long files, long[] kinds)
    {
        to.Bytes += bytes;
        to.Files += files;
        for (int i = 0; i < kinds.Length; i++) to.Kinds[i] += kinds[i];
    }
    private static void Lump(StorageFolder to, long bytes, long files)
    {
        to.Small += bytes;
        to.SmallFiles += files;
    }

    private Exception? Read(StorageFolder folder, string path, bool app, List<string> next, Action<StorageProgress> progress, CancellationToken stop)
    {
        var largest = new PriorityQueue<StorageFile, long>();
        int seen = 0;
        void Look()
        {
            stop.ThrowIfCancellationRequested();
            long now = Environment.TickCount64;
            if (now < this.next) return;
            this.next = now + 120;
            progress(new(files, Folders, bytes, at));
        }
        bool Take(ref FileSystemEntry entry)
        {
            if ((++seen & 1023) == 0) Look();
            var kind = entry.Attributes;
            if ((kind & FileAttributes.ReparsePoint) != 0 && IsLink(System.IO.Path.Join(path, entry.FileName))) { Links++; return true; }
            if (entry.IsDirectory)
            {
                if ((kind & (FileAttributes)0x40000) != 0) Online++; // even listing it would ask the cloud
                else next.Add(entry.FileName.ToString());
                return true;
            }
            files++;
            folder.Files++;
            if ((kind & FileReads.Online) != 0) { Online++; folder.SmallFiles++; return true; }
            long length = entry.Length, size = length;
            if ((kind & (FileAttributes.Compressed | FileAttributes.SparseFile)) != 0) size = OnDisk(System.IO.Path.Join(path, entry.FileName), length);
            byte sort = Sort(entry.FileName, app);
            bytes += size;
            folder.Bytes += size;
            folder.Kinds[sort] += size;
            if (size == 0 || size < floor || largest.Count == MostPerFolder && size <= largest.Peek().Bytes) { Lump(folder, size, 1); return true; }
            largest.Enqueue(new(entry.FileName.ToString(), size, length, entry.LastWriteTimeUtc.UtcDateTime, sort), size);
            if (largest.Count > MostPerFolder) Lump(folder, largest.Dequeue().Bytes, 1);
            return true;
        }
        Exception? problem = null;
        try
        {
            foreach (var _ in new FileSystemEnumerable<bool>(path, Take, new EnumerationOptions { AttributesToSkip = 0, IgnoreInaccessible = false })) { }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { problem = e; }
        folder.Largest = [.. largest.UnorderedItems.Select(x => x.Element)];
        held += folder.Largest.Length;
        Look();
        return problem;
    }

    /// <summary>Forgets the names of the smallest things until enough room is free. Their sizes stay in the sums.</summary>
    private void Trim(StorageFolder[] open, int most)
    {
        while (held > most * 3L / 4 && floor < 1L << 50)
        {
            floor = Math.Max(4096, floor * 4);
            held = 0;
            var left = new Stack<StorageFolder>(open);
            while (left.TryPop(out var folder))
            {
                held++;
                foreach (var f in folder.Largest) if (f.Bytes < floor) Lump(folder, f.Bytes, 1);
                if (folder.Largest.Any(f => f.Bytes < floor)) folder.Largest = [.. folder.Largest.Where(f => f.Bytes >= floor)];
                held += folder.Largest.Length;
                foreach (var f in folder.Inside) if (f.Bytes < floor) Lump(folder, f.Bytes, f.Files);
                folder.Inside.RemoveAll(f => f.Bytes < floor);
                folder.Inside.TrimExcess();
                foreach (var f in folder.Inside) left.Push(f);
            }
        }
    }

    // The page only gets ids of things it was shown, and they end with the scan.
    private readonly string token = Workspace.Id();
    private readonly Dictionary<string, (StorageFolder Folder, string? File)> known = [];
    private readonly Dictionary<(StorageFolder, string?), string> ids = [];
    private string Id(StorageFolder folder, string? file = null)
    {
        if (ids.TryGetValue((folder, file), out var id)) return id;
        id = token + "-" + ids.Count;
        known[id] = (folder, file);
        return ids[(folder, file)] = id;
    }
    private (StorageFolder Folder, string? File) Known(string id) =>
        known.TryGetValue(id, out var item) ? item : throw new InvalidOperationException("The list changed. Scan again and choose a listed item.");

    private static IEnumerable<StorageFolder> Up(StorageFolder? folder) { for (; folder != null; folder = folder.Parent) yield return folder; }
    private string PathOf(StorageFolder folder) => System.IO.Path.Join([Path, .. Up(folder).Reverse().Skip(1).Select(f => f.Name)]);

    /// <summary>Where a shown item is, and how it looked during the scan. The file is null for a folder.</summary>
    public (string Path, StorageFolder Folder, StorageFile? File) Find(string id)
    {
        var (folder, file) = Known(id);
        return file == null ? (PathOf(folder), folder, null) : (System.IO.Path.Join(PathOf(folder), file), folder, folder.Largest.First(f => f.Name == file));
    }

    public StorageView View(string? id, Func<string, string?> locked)
    {
        var (folder, file) = string.IsNullOrEmpty(id) ? (Root, null) : Known(id);
        if (file != null) throw new ArgumentException("Choose a folder.");
        string path = PathOf(folder);
        static IEnumerable<(StorageFolder? Folder, StorageFile File, long Bytes)> Parts(StorageFolder f) =>
            f.Inside.Select(x => ((StorageFolder?)x, default(StorageFile), x.Bytes)).Concat(f.Largest.Select(x => ((StorageFolder?)null, x, x.Bytes))).OrderByDescending(x => x.Bytes);
        var all = Parts(folder).ToArray();
        var items = all.Take(MostShown).Select((x, i) => x.Folder is { } f
            ? new StorageItem(Id(f), f.Name, true, f.Bytes, f.Files, Kinds[f.Kind], null, locked(System.IO.Path.Join(path, f.Name)),
                i < 24 ? [.. Parts(f).Take(14).Select(p => p.Folder is { } g ? new StoragePart(g.Name, true, g.Bytes, Kinds[g.Kind]) : new StoragePart(p.File.Name, false, p.Bytes, Kinds[p.File.Kind]))] : [])
            : new StorageItem(Id(folder, x.File.Name), x.File.Name, false, x.Bytes, 1, Kinds[x.File.Kind], x.File.Modified, locked(System.IO.Path.Join(path, x.File.Name)), [])).ToArray();
        return new(Id(folder), folder.Name, path, [.. Up(folder).Reverse().Select(f => new StorageCrumb(Id(f), f.Name))], folder.Bytes, folder.Files,
            Kinds.Select((k, i) => (k, folder.Kinds[i])).ToDictionary(), items,
            folder.Small + all.Skip(MostShown).Sum(x => x.Bytes), folder.SmallFiles + all.Skip(MostShown).Sum(x => x.Folder?.Files ?? 1));
    }

    /// <summary>Takes an item that is gone out of every sum. Returns the folder it was in.</summary>
    public string Remove(string id)
    {
        var (folder, name) = Known(id);
        var home = name == null ? folder.Parent ?? throw new InvalidOperationException("The place itself stays.") : folder;
        long gone, count;
        long[] kinds;
        if (name == null)
        {
            (gone, count, kinds) = (folder.Bytes, folder.Files, folder.Kinds);
            home.Inside.Remove(folder);
        }
        else
        {
            var file = folder.Largest.First(f => f.Name == name);
            (gone, count, kinds) = (file.Bytes, 1, new long[Kinds.Length]);
            kinds[file.Kind] = file.Bytes;
            folder.Largest = [.. folder.Largest.Where(f => f.Name != name)];
        }
        foreach (var up in Up(home).ToArray()) Add(up, -gone, -count, [.. kinds.Select(k => -k)]);
        foreach (var (key, item) in known.ToArray())
            if (name == null ? Up(item.Folder).Contains(folder) : key == id) { known.Remove(key); }
        return Id(home);
    }

    public PlaceItem[] Top() => [.. Root.Inside.Select(f => new PlaceItem(f.Name, f.Bytes)).Concat(Root.Largest.Select(f => new PlaceItem(f.Name, f.Bytes)))];

    // Names that end in a dot or space, and very long ones, only work in this form.
    private static string Raw(string path) => path.StartsWith(@"\\", StringComparison.Ordinal) ? path : @"\\?\" + path;

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode, Pack = 4)]
    private struct Found
    {
        public uint Attributes; public long Created, Accessed, Written; public uint SizeHigh, SizeLow, Tag, Reserved;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)] public string Name;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 14)] public string Short;
    }
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)] private static extern nint FindFirstFileW(string path, out Found found);
    [DllImport("kernel32.dll")] private static extern bool FindClose(nint handle);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)] private static extern uint GetCompressedFileSizeW(string path, out uint high);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern Microsoft.Win32.SafeHandles.SafeFileHandle CreateFileW(string path, uint access, uint share, nint security, uint mode, uint flags, nint template);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern uint GetFinalPathNameByHandleW(Microsoft.Win32.SafeHandles.SafeFileHandle file, [Out] char[] path, uint length, uint flags);

    /// <summary>Junctions, symbolic links and mounted drives stand for another place. Synced folders are marked too, but are real.</summary>
    private static bool IsLink(string path)
    {
        nint handle = FindFirstFileW(path, out var found);
        if (handle == -1) return true;
        FindClose(handle);
        return (found.Tag & 0x20000000) != 0;
    }

    private static long OnDisk(string path, long length)
    {
        uint low = GetCompressedFileSizeW(path, out uint high);
        return low == uint.MaxValue && Marshal.GetLastWin32Error() != 0 ? length : ((long)high << 32) + low;
    }

    /// <summary>The place a path really leads to, behind links in the way and made up drive letters. A link at the end is only followed when asked.</summary>
    public static string RealPath(string path, bool follow)
    {
        using var handle = CreateFileW(Raw(path), 0, 7, 0, 3, 0x02000000u | (follow ? 0 : 0x00200000u), 0);
        var buffer = new char[32768];
        uint length = handle.IsInvalid ? 0 : GetFinalPathNameByHandleW(handle, buffer, (uint)buffer.Length, 0);
        if (length == 0 || length >= buffer.Length) return path;
        var real = new string(buffer, 0, (int)length);
        return real.StartsWith(@"\\?\UNC\", StringComparison.OrdinalIgnoreCase) ? @"\\" + real[8..] : real.StartsWith(@"\\?\", StringComparison.Ordinal) ? real[4..] : real;
    }

    /// <summary>Makes sure an item is still what the scan saw, right before it is moved away.</summary>
    public string Unchanged(string id, CancellationToken stop)
    {
        var (path, folder, file) = Find(id);
        FileAttributes now;
        try { now = File.GetAttributes(Raw(path)); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { throw new InvalidOperationException(FileReads.Why(e)); }
        const string changed = "It changed since the scan. Scan again first.";
        if (!RealPath(path, false).Equals(path, StringComparison.OrdinalIgnoreCase)) throw new InvalidOperationException(changed);
        if ((now & FileAttributes.System) != 0 && file != null) throw new InvalidOperationException("Windows marked this file as its own, so it stays.");
        if (now.HasFlag(FileAttributes.Directory) != (file == null) || now.HasFlag(FileAttributes.ReparsePoint) && IsLink(Raw(path))) throw new InvalidOperationException(changed);
        if (file is { } old)
        {
            if ((now & FileReads.Online) != 0) throw new InvalidOperationException("This file is only in the cloud now and takes no space here.");
            var info = new FileInfo(Raw(path));
            if (info.Length != old.Length || info.LastWriteTimeUtc != old.Modified) throw new InvalidOperationException(changed);
        }
        else
        {
            var again = Run(path, _ => { }, stop, 1000);
            if (again.Online > 0) throw new InvalidOperationException("This folder has files that are only in the cloud. Remove it in File Explorer instead.");
            if (again.Denied > 0) throw new InvalidOperationException("Windows does not let Deskori look at everything in this folder, so it stays.");
            if (again.Root.Bytes != folder.Bytes || again.Root.Files != folder.Files) throw new InvalidOperationException(changed);
        }
        return path;
    }
}

/// <summary>What must never be moved away.</summary>
/// <param name="Closed">Folders that stay with everything in them.</param>
/// <param name="Kept">Items that stay, while things inside them may go.</param>
public record StorageGuard(string[] Closed, string[] Kept)
{
    // Also on other drives, where Windows and the Store keep folders with the same names.
    private static readonly FrozenSet<string> AtRoot = new[] { "Windows", "Program Files", "Program Files (x86)", "ProgramData", "WindowsApps", "WpSystem", "WUDownloadCache", "$Recycle.Bin", "System Volume Information", "Recovery", "Boot", "EFI",
        "$WinREAgent", "$SysReset", "Config.Msi", "bootmgr", "BOOTNXT", "DumpStack.log.tmp", "pagefile.sys", "hiberfil.sys", "swapfile.sys", "Users", "Documents and Settings" }.ToFrozenSet(StringComparer.OrdinalIgnoreCase);

    public string? Why(string path)
    {
        if (!Path.IsPathFullyQualified(path) || path.StartsWith(@"\\", StringComparison.Ordinal)) return "Only things on a drive in this PC can be moved.";
        string root = Path.GetPathRoot(path)!, first = path[root.Length..].Split('\\')[0];
        if (first.Length == 0) return "A whole drive cannot be moved.";
        bool users = first.Equals("Users", StringComparison.OrdinalIgnoreCase) && path.Length > root.Length + first.Length;
        if (Duplicates.Inside(path, Closed) || !users && AtRoot.Contains(first)) return "It belongs to Windows, your apps or Deskori, so it stays.";
        if (Closed.Concat(Kept).Any(k => k.Length > 0 && Duplicates.Inside(k, [path]))) return "Windows or Deskori needs this, so it stays. You can open it and choose something inside.";
        // The Recycle Bin would read such a name as a different one.
        if (!Path.GetFullPath(path).Equals(path, StringComparison.Ordinal) || path.Length >= 259) return "Its name or path is too long or unusual for the Recycle Bin.";
        return null;
    }
}
