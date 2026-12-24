using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text.Json;
using Deskori.Core;

namespace Deskori.Windows;

/// <summary>Text history, encrypted for this Windows account. Password managers can opt out.</summary>
internal sealed class Clipboards(string folder)
{
    private readonly string path = Path.Combine(folder, "clipboard.dat");
    private readonly object gate = new();
    private sealed record Snapshot(Clip[] Items, int Revision);
    private volatile Snapshot now = new([], 0);
    private volatile int saved;
    private bool blocked;
    public Clip[] Items => now.Items;

    [DllImport("user32.dll")] public static extern bool AddClipboardFormatListener(nint window);
    [DllImport("user32.dll")] public static extern bool RemoveClipboardFormatListener(nint window);
    [DllImport("user32.dll")] private static extern nint GetClipboardOwner();
    [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(nint window, out uint process);

    public void Load()
    {
        if (!File.Exists(path)) return;
        try
        {
            var plain = ProtectedData.Unprotect(File.ReadAllBytes(path), null, DataProtectionScope.CurrentUser);
            var items = JsonSerializer.Deserialize<Clip[]>(plain, Workspace.Json)?.Where(c => c is { Id: not null, Text: not null }).ToArray() ?? [];
            now = new(items, 0);
        }
        catch (Exception e) when (e is CryptographicException or JsonException)
        {
            // Keep the unreadable file. A new history starts beside it.
            Debug.WriteLine(e.Message);
            try { File.Move(path, path + "." + Workspace.Id() + ".invalid"); }
            catch (Exception move) when (move is IOException or UnauthorizedAccessException) { blocked = true; }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        { Debug.WriteLine(e.Message); blocked = true; } // in use: leave the saved history alone this time
    }

    public bool Set(Clip[] items)
    {
        if (ReferenceEquals(items, Items)) return false;
        now = new(items, now.Revision + 1);
        return true;
    }

    public bool Dirty => !blocked && saved != now.Revision;

    public void Save()
    {
        lock (gate)
        {
            var (items, version) = now;
            var secret = ProtectedData.Protect(JsonSerializer.SerializeToUtf8Bytes(items, Workspace.Json), null, DataProtectionScope.CurrentUser);
            using (var stream = new FileStream(path + ".tmp", FileMode.Create, FileAccess.Write, FileShare.None))
            {
                stream.Write(secret);
                stream.Flush(true);
            }
            File.Move(path + ".tmp", path, true);
            saved = version;
        }
    }

    private static bool Private(IDataObject data)
    {
        if (data.GetDataPresent("ExcludeClipboardContentFromMonitorProcessing") || data.GetDataPresent("Clipboard Viewer Ignore")) return true;
        if (!data.GetDataPresent("CanIncludeInClipboardHistory")) return false;
        return data.GetData("CanIncludeInClipboardHistory") is not MemoryStream { Length: >= 4 } flag || BitConverter.ToInt32(flag.ToArray(), 0) == 0;
    }

    /// <summary>Returns false when another app still holds the clipboard and a retry makes sense.</summary>
    public bool Capture(out bool changed)
    {
        changed = false;
        try
        {
            if (Clipboard.GetDataObject() is not { } data || Private(data)) return true;
            if (data.GetData(DataFormats.UnicodeText) is not string text) return true;
            string? app = null;
            try
            {
                GetWindowThreadProcessId(GetClipboardOwner(), out var id);
                if (id != 0) { using var process = Process.GetProcessById((int)id); app = process.ProcessName; }
            }
            catch (Exception e) when (e is ArgumentException or InvalidOperationException) { }
            changed = Set(ClipHistory.Add(Items, text, app, DateTimeOffset.Now));
            return true;
        }
        catch (ExternalException) { return false; }
    }
}
