using System.ComponentModel;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace Deskori.Core;

/// <summary>Moves and copies one file. A file that is already there is never replaced.</summary>
public static partial class SafeMove
{
    /// <summary>The ending of a copy that is still being made.</summary>
    public const string Unfinished = ".deskori-copy";
    private const uint Read = 0x80000000, Delete = 0x10000, ShareRead = 1, ShareAll = 7, Existing = 3;
    private delegate uint Copied(long total, long done, long size, long part, uint stream, uint why, nint from, nint to, nint data);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)] private static extern bool MoveFileExW(string from, string to, uint flags);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)] private static extern bool CopyFileExW(string from, string to, Copied progress, nint data, nint cancel, uint flags);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)] private static extern SafeFileHandle CreateFileW(string path, uint access, uint share, nint security, uint mode, uint flags, nint template);
    [DllImport("kernel32.dll", SetLastError = true)] private static extern bool SetFileInformationByHandle(SafeFileHandle file, int kind, ref uint value, int size);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)] private static extern uint GetFinalPathNameByHandleW(SafeFileHandle file, [Out] char[] path, uint length, uint flags);
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)] private struct Part { public long Size; [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 296)] public string Name; }
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)] private static extern nint FindFirstStreamW(string path, int level, out Part part, uint flags);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)] private static extern bool FindNextStreamW(nint find, out Part part);
    [DllImport("kernel32.dll")] private static extern bool FindClose(nint find);

    /// <summary>Hidden parts of a file besides its content. The mark "came from the internet" does not count.</summary>
    private static HashSet<(string, long)> Extras(string path)
    {
        HashSet<(string, long)> found = [];
        nint find = FindFirstStreamW(Long(path), 0, out var part, 0);
        if (find == -1) return found; // none, or a drive that has no such thing
        do if (part.Name is not ("::$DATA" or ":Zone.Identifier:$DATA")) found.Add((part.Name, part.Size)); while (FindNextStreamW(find, out part));
        FindClose(find);
        return found;
    }

    /// <summary>False when a copy lost hidden parts, as on a USB stick that has no place for them.</summary>
    public static bool KeepsExtras(string original, string copy) => Extras(original).IsSubsetOf(Extras(copy));

    private static string Long(string path) => path.StartsWith(@"\\?\", StringComparison.Ordinal) ? path : path.StartsWith(@"\\", StringComparison.Ordinal) ? @"\\?\UNC\" + path[2..] : @"\\?\" + path;
    private static Exception Error(int code) => code switch
    {
        2 => new FileNotFoundException(), 3 => new DirectoryNotFoundException(), 5 => new UnauthorizedAccessException(), 1235 => new OperationCanceledException(),
        _ => new IOException(new Win32Exception(code).Message, unchecked((int)0x80070000) | code)
    };

    /// <summary>True when another app has the file open or runs it, or Windows does not let us at it. Changes nothing.</summary>
    public static bool Busy(string path)
    {
        // A running program only shows when asking for write access.
        bool program = Path.GetExtension(path).ToLowerInvariant() is ".exe" or ".scr" or ".com";
        foreach (var access in program ? new[] { FileAccess.ReadWrite, FileAccess.Read } : [FileAccess.Read])
            try { using var file = new FileStream(path, FileMode.Open, access, FileShare.None, 1); return false; }
            catch (UnauthorizedAccessException) when (access == FileAccess.ReadWrite) { } // read-only, which is fine
            catch (Exception e) when (e is IOException and not FileNotFoundException or UnauthorizedAccessException) { return true; }
        return true;
    }

    /// <summary>The path with every link followed. The last parts may not exist yet.</summary>
    public static string Real(string path)
    {
        path = Path.TrimEndingDirectorySeparator(Path.GetFullPath(path));
        string rest = "";
        for (string? at = path; at != null; at = Path.GetDirectoryName(at))
        {
            using var folder = CreateFileW(Long(at), 0, ShareAll, 0, Existing, 0x02000000, 0); // also opens folders
            if (folder.IsInvalid)
            {
                if (Marshal.GetLastPInvokeError() is not (2 or 3)) throw new UnauthorizedAccessException();
                rest = Path.Combine(Path.GetFileName(at), rest);
                continue;
            }
            var text = new char[32768];
            uint length = GetFinalPathNameByHandleW(folder, text, (uint)text.Length, 0);
            if (length == 0 || length >= text.Length) return path; // some network and memory drives cannot tell
            string real = new(text, 0, (int)length);
            real = real.StartsWith(@"\\?\UNC\", StringComparison.Ordinal) ? @"\\" + real[8..] : real.StartsWith(@"\\?\", StringComparison.Ordinal) ? real[4..] : real;
            return Path.TrimEndingDirectorySeparator(Path.Combine(real, rest));
        }
        return path;
    }

    /// <summary>The same folders, and where they really are when a link leads to them.</summary>
    public static string[] WithReal(IEnumerable<string> folders)
    {
        static string Find(string f) { try { return Real(f); } catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException) { return f; } }
        return [.. folders.Where(f => f.Length > 0).SelectMany(f => new[] { f, Find(f) }).Distinct(StringComparer.OrdinalIgnoreCase)];
    }

    /// <summary>On one drive this is a single step of Windows. To another drive the file is copied, compared and only then removed here.</summary>
    public static void Move(string from, string to, Action<long> progress, CancellationToken stop)
    {
        stop.ThrowIfCancellationRequested();
        if (MoveFileExW(Long(from), Long(to), 0)) return;
        int code = Marshal.GetLastPInvokeError();
        if (code != 17) throw Error(code); // another drive
        Copy(from, to, true, progress, stop);
    }

    /// <param name="remove">Take the original away once the copy is proven to be complete.</param>
    public static void Copy(string from, string to, bool remove, Action<long> progress, CancellationToken stop)
    {
        // Held open the whole time. For a move nobody else may change it until it is gone.
        using var handle = CreateFileW(Long(from), Read | (remove ? Delete : 0), remove ? ShareRead : ShareAll, 0, Existing, 0x08000000, 0);
        if (handle.IsInvalid) throw Error(Marshal.GetLastPInvokeError());
        using var source = new FileStream(handle, FileAccess.Read, 0);
        var info = new FileInfo(from);
        // Its content lives elsewhere, and that is what would be removed.
        if (remove && info.LinkTarget != null) throw new InvalidOperationException("It is only a link to another file, so it stays.");
        var (attributes, created) = (info.Attributes, info.CreationTimeUtc);
        string part = Path.Combine(Path.GetDirectoryName(to)!, "~" + Guid.NewGuid().ToString("N")[..8] + Unfinished);
        bool named = false;
        try
        {
            uint Step(long total, long done, long size, long at, uint stream, uint why, nint a, nint b, nint c) { progress(done); return stop.IsCancellationRequested ? 1u : 0; }
            if (!CopyFileExW(Long(from), Long(part), Step, 0, 0, 1)) throw Error(Marshal.GetLastPInvokeError()); // keeps "came from the internet" and other hidden parts
            File.SetAttributes(part, FileAttributes.Normal);
            using (var copy = new FileStream(part, FileMode.Open, FileAccess.ReadWrite, FileShare.None, 1))
            {
                copy.Flush(true);
                if (copy.Length != source.Length || FileReads.Hash(copy, _ => { }, stop) != FileReads.Hash(source, _ => { }, stop))
                    throw new InvalidOperationException("The copy did not match the original, so the original stays.");
            }
            if (remove && !KeepsExtras(from, part)) throw new InvalidOperationException("That drive cannot keep every hidden part of this file, so the original stays. You can copy it instead.");
            File.SetCreationTimeUtc(part, created);
            var keep = attributes & (FileAttributes.ReadOnly | FileAttributes.Hidden | FileAttributes.System | FileAttributes.Archive);
            File.SetAttributes(part, keep == 0 ? FileAttributes.Normal : keep);
            stop.ThrowIfCancellationRequested();
            if (!MoveFileExW(Long(part), Long(to), 8)) throw Error(Marshal.GetLastPInvokeError());
            named = true;
            if (!remove) return;
            uint now = 1 | 2 | 16, plain = 1; // delete, at once, also when it is read-only
            if (!SetFileInformationByHandle(handle, 21, ref now, 4) && !SetFileInformationByHandle(handle, 4, ref plain, 1)) throw Error(Marshal.GetLastPInvokeError());
        }
        catch
        {
            // The original is still there, so our own copy can go.
            Discard(named ? to : part);
            throw;
        }
    }
    private static void Discard(string copy)
    {
        try { File.SetAttributes(copy, FileAttributes.Normal); File.Delete(copy); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
    }

    [System.Text.RegularExpressions.GeneratedRegex(@"^~[0-9a-f]{8}\.deskori-copy$")] private static partial System.Text.RegularExpressions.Regex Own();
    /// <summary>Copies that were never finished because the PC or Deskori stopped. Their originals are still in place.</summary>
    public static void Sweep(IEnumerable<string> folders)
    {
        foreach (var folder in folders)
            try
            {
                foreach (var file in Directory.EnumerateFiles(folder, "~*" + Unfinished).ToArray())
                    if (Own().IsMatch(Path.GetFileName(file))) Discard(file);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException) { }
    }
}
