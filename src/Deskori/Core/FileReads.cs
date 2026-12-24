using System.Runtime.InteropServices;
using System.Security.Cryptography;
using Microsoft.Win32.SafeHandles;

namespace Deskori.Core;

public record Checksums(string Sha256, string Sha1, string Md5);

/// <summary>Careful reading of files that belong to someone else.</summary>
public static class FileReads
{
    /// <summary>The content is only in the cloud, so reading it would start a download.</summary>
    public const FileAttributes Online = FileAttributes.Offline | (FileAttributes)0x40000 | (FileAttributes)0x400000;

    /// <summary>Others may read it meanwhile, but not change, rename or delete it.</summary>
    public static FileStream Open(string path) =>
        new(path, new FileStreamOptions { Mode = FileMode.Open, Access = FileAccess.Read, Share = FileShare.Read, BufferSize = 0, Options = FileOptions.SequentialScan });

    [StructLayout(LayoutKind.Sequential)]
    private struct Unique { public ulong Volume, Low, High; }
    [DllImport("kernel32.dll")]
    private static extern bool GetFileInformationByHandleEx(SafeFileHandle file, int kind, out Unique id, int size);

    /// <summary>The same for every hard link to one file. Null when the drive has no such number.</summary>
    public static string? Identity(FileStream file) =>
        GetFileInformationByHandleEx(file.SafeFileHandle, 18, out var id, Marshal.SizeOf<Unique>()) && (id.Low | id.High) != 0 ? $"{id.Volume:x}-{id.High:x}-{id.Low:x}" : null;

    private static void Read(Stream file, long length, Action<ReadOnlySpan<byte>> use, Action<long> progress, CancellationToken stop)
    {
        var buffer = System.Buffers.ArrayPool<byte>.Shared.Rent(1 << 20);
        try
        {
            while (length > 0)
            {
                stop.ThrowIfCancellationRequested();
                int count = file.Read(buffer, 0, (int)Math.Min(buffer.Length, length));
                if (count == 0) break;
                use(buffer.AsSpan(0, count));
                length -= count;
                progress(count);
            }
        }
        finally { System.Buffers.ArrayPool<byte>.Shared.Return(buffer); }
    }

    public static string Hash(FileStream file, Action<long> progress, CancellationToken stop)
    {
        using var sha = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        file.Position = 0;
        Read(file, long.MaxValue, b => sha.AppendData(b), progress, stop);
        return Convert.ToHexStringLower(sha.GetHashAndReset());
    }

    public const int Edge = 65536;
    /// <summary>The first and last part. Different ones prove that two files differ without reading them whole.</summary>
    public static string Sample(FileStream file, CancellationToken stop)
    {
        using var sha = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        Read(file, Edge, b => sha.AppendData(b), _ => { }, stop);
        file.Position = Math.Max(Math.Min(file.Length, Edge), file.Length - Edge);
        Read(file, Edge, b => sha.AppendData(b), _ => { }, stop);
        return Convert.ToHexStringLower(sha.GetHashAndReset());
    }

    /// <summary>All three in one pass over the file.</summary>
    public static Checksums Sums(string path, Action<long> progress, CancellationToken stop)
    {
        using var file = Open(path);
        using var sha256 = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        using var sha1 = IncrementalHash.CreateHash(HashAlgorithmName.SHA1);
        using var md5 = IncrementalHash.CreateHash(HashAlgorithmName.MD5);
        Read(file, long.MaxValue, b => { sha256.AppendData(b); sha1.AppendData(b); md5.AppendData(b); }, progress, stop);
        return new(Convert.ToHexStringLower(sha256.GetHashAndReset()), Convert.ToHexStringLower(sha1.GetHashAndReset()), Convert.ToHexStringLower(md5.GetHashAndReset()));
    }

    /// <summary>Plain words for the person, without a path.</summary>
    public static string Why(Exception error) => error switch
    {
        FileNotFoundException or DirectoryNotFoundException => "It was moved, renamed or deleted.",
        UnauthorizedAccessException => "Windows does not allow it. The file may be protected or open in another app.",
        PathTooLongException => "Its name is too long.",
        IOException e => (e.HResult & 0xFFFF) switch
        {
            32 or 33 => "It is open in another app.",
            80 or 183 => "Another file has that name now.",
            39 or 112 => "The drive is full.",
            _ => "Windows could not read or change it."
        },
        InvalidOperationException e => e.Message,
        _ => "Windows could not read or change it."
    };
}
