using System.Diagnostics;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text.Json;
using Deskori.Core;

namespace Deskori.Windows;

/// <summary>Text and optional image history, encrypted for this Windows account. Password managers can opt out.</summary>
internal sealed class Clipboards(string folder)
{
    private readonly string path = Path.Combine(folder, "clipboard.dat");
    private readonly string pictures = Path.Combine(folder, "clipboard images");
    private readonly object gate = new();
    private sealed record Snapshot(Clip[] Items, int Revision);
    private volatile Snapshot now = new([], 0);
    private volatile int saved;
    private bool blocked;
    private readonly SemaphoreSlim storing = new(1);
    private int waiting, generation;
    /// <summary>Drops pictures that are still being stored, after clearing or turning history off.</summary>
    public void Cancel() => generation++;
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
            // Remove pictures whose entry is gone, for example after an interrupted save.
            if (Directory.Exists(pictures))
                foreach (var file in Directory.GetFiles(pictures, "*.dat"))
                    if (!items.Any(c => c.Image != null && c.Id == Path.GetFileNameWithoutExtension(file))) Erase(Path.GetFileNameWithoutExtension(file));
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
        var gone = Items.Where(c => c.Image != null && !items.Any(i => i.Id == c.Id)).ToArray();
        now = new(items, now.Revision + 1);
        foreach (var clip in gone) Erase(clip.Id);
        return true;
    }

    private string PictureFile(string id) => Path.Combine(pictures, id + ".dat");
    private void Erase(string id)
    {
        try { File.Delete(PictureFile(id)); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { Debug.WriteLine(e.Message); } // the next start tries again
    }

    /// <summary>The full picture as PNG.</summary>
    public byte[] Picture(string id)
    {
        if (!Items.Any(c => c.Id == id && c.Image != null)) throw new InvalidOperationException("That item is no longer in your history.");
        try { return ProtectedData.Unprotect(File.ReadAllBytes(PictureFile(id)), null, DataProtectionScope.CurrentUser); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or CryptographicException)
        { throw new InvalidOperationException("That picture could not be read.", e); }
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

    private const int LargestPicture = 40_000_000; // pixels, enough for two 4K displays

    /// <summary>Copies the picture without transparency, so copying it again gives the same content.</summary>
    private static Bitmap? Flat(IDataObject data)
    {
        if (!data.GetDataPresent(DataFormats.Bitmap) || data.GetData(DataFormats.Bitmap) is not Image source) return null;
        using (source)
        {
            if ((long)source.Width * source.Height > LargestPicture) return null;
            var flat = new Bitmap(source.Width, source.Height, PixelFormat.Format24bppRgb);
            using var g = Graphics.FromImage(flat);
            g.Clear(Color.White);
            g.DrawImage(source, 0, 0, source.Width, source.Height);
            return flat;
        }
    }

    /// <summary>Encodes and encrypts off the interface thread. Call <see cref="Keep"/> with the result.</summary>
    private (string Id, ClipImage Image) Store(Bitmap picture)
    {
        using (picture)
        using (var full = new MemoryStream())
        using (var small = new MemoryStream())
        {
            picture.Save(full, ImageFormat.Png);
            var bytes = full.ToArray();
            double scale = Math.Min(1, Math.Min(360d / picture.Width, 200d / picture.Height));
            using (var preview = new Bitmap(Math.Max(1, (int)(picture.Width * scale)), Math.Max(1, (int)(picture.Height * scale)), PixelFormat.Format24bppRgb))
            {
                using (var g = Graphics.FromImage(preview))
                {
                    g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                    g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                    g.DrawImage(picture, 0, 0, preview.Width, preview.Height);
                }
                preview.Save(small, ImageFormat.Jpeg);
            }
            string hash = Convert.ToHexString(SHA256.HashData(bytes)), id = Workspace.Id();
            if (!Items.Any(c => c.Image?.Hash == hash))
            {
                Directory.CreateDirectory(pictures);
                File.WriteAllBytes(PictureFile(id), ProtectedData.Protect(bytes, null, DataProtectionScope.CurrentUser));
            }
            return (id, new(hash, picture.Width, picture.Height, "data:image/jpeg;base64," + Convert.ToBase64String(small.ToArray())));
        }
    }

    /// <summary>Adds what was copied. The task finishes on the calling thread with true when the list changed.</summary>
    public async Task<bool> Read(IDataObject data, string? app, bool images, Func<bool> wanted)
    {
        int started = generation;
        var copied = DateTimeOffset.Now;
        if (Private(data)) return false;
        if (data.GetData(DataFormats.UnicodeText) is string text) return Set(ClipHistory.Add(Items, text, app, DateTimeOffset.Now));
        if (!images || blocked || waiting >= 3 || Flat(data) is not { } picture) return false;
        (string Id, ClipImage Image) stored;
        waiting++;
        await storing.WaitAsync(); // large pictures one at a time
        try { stored = await Task.Run(() => Store(picture)); }
        finally { storing.Release(); waiting--; }
        var (id, image) = stored;
        bool changed = started == generation && wanted() && Set(ClipHistory.AddImage(Items, id, image, app, copied));
        if (!Items.Any(c => c.Id == id)) Erase(id); // turned off meanwhile, or already in the list
        return changed;
    }

    /// <summary>Returns null when another app still holds the clipboard and a retry makes sense.</summary>
    public Task<bool>? Capture(bool images, Func<bool> wanted)
    {
        try
        {
            if (Clipboard.GetDataObject() is not { } data) return Task.FromResult(false);
            string? app = null;
            try
            {
                GetWindowThreadProcessId(GetClipboardOwner(), out var id);
                if (id != 0) { using var process = Process.GetProcessById((int)id); app = process.ProcessName; }
            }
            catch (Exception e) when (e is ArgumentException or InvalidOperationException) { }
            var reading = Read(data, app, images, wanted);
            return reading.Exception?.InnerException is ExternalException ? null : reading;
        }
        catch (ExternalException) { return null; }
    }
}
