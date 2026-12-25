namespace Deskori.Core;

public sealed record Shot(string Name, DateTimeOffset At, long Size, bool Online);

/// <summary>The pictures in the captures folder. The page only knows bare file names, and every name is checked here.</summary>
public static class CaptureFiles
{
    public const long LongestFile = 120_000_000;
    public const int LongestSide = 16000, MostPixels = 80_000_000;
    private static readonly string[] Kinds = [".png", ".jpg", ".jpeg", ".bmp"];
    private static readonly string[] Reserved = ["CON", "PRN", "AUX", "NUL", "CONIN$", "CONOUT$"];

    public static bool Safe(string? name) => Safe(name, Kinds);
    public static bool Safe(string? name, string[] kinds)
    {
        if (string.IsNullOrWhiteSpace(name) || name.Length > 255 || name[^1] is ' ' or '.') return false;
        if (name.Any(c => c < 32 || c is '\\' or '/' or ':' or '*' or '?' or '"' or '<' or '>' or '|')) return false;
        if (!kinds.Contains(Path.GetExtension(name), StringComparer.OrdinalIgnoreCase)) return false;
        var stem = name.Split('.')[0].TrimEnd();
        return !Reserved.Contains(stem, StringComparer.OrdinalIgnoreCase) &&
            !(stem.Length == 4 && (char.IsDigit(stem[3]) || stem[3] is '\u00b9' or '\u00b2' or '\u00b3') && (stem.StartsWith("COM", StringComparison.OrdinalIgnoreCase) || stem.StartsWith("LPT", StringComparison.OrdinalIgnoreCase)));
    }

    /// <summary>The full path of a picture directly in the folder. Links that lead somewhere else are refused.</summary>
    public static string Find(string folder, string? name)
    {
        if (!Safe(name)) throw new ArgumentException("Choose a picture from the list.");
        string root = Path.GetFullPath(folder), path = Path.GetFullPath(Path.Combine(root, name!));
        if (!string.Equals(Path.GetDirectoryName(path), Path.TrimEndingDirectorySeparator(root), StringComparison.OrdinalIgnoreCase))
            throw new ArgumentException("Choose a picture from the list.");
        var file = new FileInfo(path);
        if (!file.Exists) throw new InvalidOperationException("That picture has moved or was deleted.");
        if (Link(file)) throw new InvalidOperationException("That file is only a link to another place.");
        return path;
    }

    internal static bool Link(FileInfo file) => file.Attributes.HasFlag(FileAttributes.ReparsePoint) && file.LinkTarget != null;
    /// <summary>Kept in the cloud only. Reading it would download it.</summary>
    internal static bool Online(FileInfo file) => ((int)file.Attributes & (0x1000 | 0x400000)) != 0;

    /// <summary>Newest first.</summary>
    public static (Shot[] Items, int Total) Page(string folder, int skip, int take)
    {
        if (!Directory.Exists(folder)) return ([], 0);
        var files = new DirectoryInfo(folder).EnumerateFiles().Where(f => Safe(f.Name) && !f.Attributes.HasFlag(FileAttributes.Hidden) && !Link(f))
            .Select(f => (File: f, At: f.LastWriteTimeUtc)).OrderByDescending(f => f.At).ThenByDescending(f => f.File.Name, StringComparer.Ordinal).ToArray();
        return ([.. files.Skip(Math.Max(0, skip)).Take(Math.Clamp(take, 1, 200)).Select(f => new Shot(f.File.Name, new DateTimeOffset(f.At).ToLocalTime(), f.File.Length, Online(f.File)))], files.Length);
    }

    /// <summary>Saves next to the original under a new name. An existing file is never replaced.</summary>
    public static string SaveCopy(string folder, string original, byte[] png)
    {
        if (!Safe(original)) throw new ArgumentException("Choose a picture from the list.");
        string stem = Path.GetFileNameWithoutExtension(original);
        int old = stem.LastIndexOf(" edited", StringComparison.Ordinal);
        if (old > 0 && (old + 7 == stem.Length || stem[old + 7] == ' ' && int.TryParse(stem.AsSpan(old + 8), out _))) stem = stem[..old];
        if (stem.Length > 120) stem = stem[..(char.IsHighSurrogate(stem[119]) ? 119 : 120)].TrimEnd();
        Directory.CreateDirectory(folder);
        for (int i = 1; i < 1000; i++)
        {
            string name = $"{stem} edited{(i == 1 ? "" : " " + i)}.png", path = Path.Combine(folder, name);
            if (File.Exists(path) || Directory.Exists(path)) continue;
            FileStream file;
            try { file = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None); }
            catch (IOException) when (File.Exists(path)) { continue; }
            try { using (file) file.Write(png); }
            catch { try { File.Delete(path); } catch (IOException) { } throw; } // only the half-written copy made just now
            return name;
        }
        throw new InvalidOperationException("There are already too many copies of this picture.");
    }
}

/// <summary>An edited picture on its way from the page, in pieces because one message has a size limit.</summary>
public sealed class PictureUpload
{
    public const int Piece = 135_000;
    public string Id { get; } = Workspace.Id();
    public int Width { get; }
    public int Height { get; }
    private readonly byte[] data;
    private int filled, next;

    public PictureUpload(long length, int width, int height)
    {
        if (length is < 45 or > CaptureFiles.LongestFile || width is < 1 or > CaptureFiles.LongestSide || height is < 1 or > CaptureFiles.LongestSide || (long)width * height > CaptureFiles.MostPixels)
            throw new ArgumentException("This picture is too large to save.");
        (Width, Height) = (width, height);
        data = new byte[length];
    }

    public void Add(int index, string text)
    {
        if (index != next || text.Length > Piece / 3 * 4 || !Convert.TryFromBase64String(text, data.AsSpan(filled), out int count) || count == 0)
            throw new ArgumentException("The picture did not arrive completely. Try again.");
        filled += count;
        next++;
    }

    /// <summary>The whole file, once it is complete and says it is a PNG of the announced size.</summary>
    public byte[] Finish()
    {
        ReadOnlySpan<byte> head = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 0, 0, 0, 13, 0x49, 0x48, 0x44, 0x52];
        if (filled != data.Length || !data.AsSpan().StartsWith(head) || Number(16) != Width || Number(20) != Height)
            throw new ArgumentException("The picture did not arrive completely. Try again.");
        return data;
    }
    private int Number(int at) => System.Buffers.Binary.BinaryPrimitives.ReadInt32BigEndian(data.AsSpan(at, 4));
}
