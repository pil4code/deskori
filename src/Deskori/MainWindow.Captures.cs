using System.Collections.Concurrent;
using System.Runtime.InteropServices;
using System.Text.Json;
using Deskori.Core;
using Deskori.Windows;

namespace Deskori;

internal sealed partial class MainWindow
{
    // Checks use a folder of their own and never see or touch the person's pictures.
    private string CaptureFolder => verify ? Path.Combine(directory, "captures") :
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyPictures), "Deskori");
    private const int MostPins = 20;
    private readonly List<PinWindow> pins = [];
    private CancellationTokenSource? countdown;
    private PictureUpload? upload;
    private Size? checkedCopy; // what a check would have copied

    private async Task<object?> CapturesFeature(string command, JsonElement p)
    {
        string folder = CaptureFolder;
        string? name = p.TryGetProperty("name", out var given) && given.ValueKind == JsonValueKind.String ? given.GetString() : null;
        switch (command)
        {
            case "shots.list":
                int skip = p.GetProperty("skip").GetInt32(), take = p.GetProperty("take").GetInt32();
                var (items, total) = await Task.Run(() => ListShots(folder, skip, take));
                return new { items, total, pins = pins.Count };
            case "shots.take": return await TakeLater(p.GetProperty("whole").GetBoolean(), p.GetProperty("delay").GetInt32());
            case "shots.take.cancel": countdown?.Cancel(); return null;
            case "shots.pin.area":
            {
                Rectangle spot = default;
                var picture = await WhileHidden(async () => { var found = await ScreenPicker.PickSpot(); spot = found?.Spot ?? default; return found?.Picture; });
                if (picture == null) return false;
                Pin(picture, "screen area", spot);
                return true;
            }
            case "shots.pin":
            {
                string path = CaptureFiles.Find(folder, name);
                Pin(await Task.Run(() => Pictures.Open(Pictures.Bytes(path))), name!, null);
                return null;
            }
            case "shots.pins.close": ClosePins(); return null;
            case "shots.reveal": Integration.RevealFile(CaptureFiles.Find(folder, name)); return null;
            case "shots.copy":
            {
                string path = CaptureFiles.Find(folder, name);
                using var picture = await Task.Run(() => Pictures.Open(Pictures.Bytes(path)));
                CopyPicture(picture);
                return null;
            }
            case "shots.text":
            {
                string path = CaptureFiles.Find(folder, name);
                using var picture = await Task.Run(() => Pictures.Open(Pictures.Bytes(path)));
                string text = await Task.Run(() => Windows.TextReader.Read(picture));
                if (text.Length == 0 || verify) return text;
                try { Clipboard.SetText(text); }
                catch (ExternalException) { throw new InvalidOperationException("Another app is using the clipboard. Try again."); }
                return text;
            }
            case "shots.recycle":
            {
                string path = CaptureFiles.Find(folder, name);
                await StartMenu.OnShellThread(() => { Integration.Recycle(path); return true; });
                Push("shots", null);
                return null;
            }
            case "shots.save.start":
                upload = null; // frees the memory of one that was given up first
                upload = new(p.GetProperty("length").GetInt64(), p.GetProperty("width").GetInt32(), p.GetProperty("height").GetInt32());
                return upload.Id;
            case "shots.save.part": Sending(p).Add(p.GetProperty("index").GetInt32(), p.GetProperty("data").GetString() ?? ""); return null;
            case "shots.save.cancel": upload = null; return null;
            case "shots.save.end":
            {
                var done = Sending(p);
                upload = null;
                string action = p.Text("action", 10);
                if (action is not ("save" or "copy" or "pin")) throw new ArgumentException("Unknown command.");
                if (!CaptureFiles.Safe(name)) throw new ArgumentException("Choose a picture from the list.");
                var data = done.Finish();
                // Decoding it also proves that it is a complete picture.
                var picture = await Task.Run(() => Pictures.Open(data));
                if (action == "pin") { Pin(picture, name!, null); return null; }
                using (picture)
                {
                    if (picture.Width != done.Width || picture.Height != done.Height) throw new ArgumentException("The picture did not arrive completely. Try again.");
                    if (action == "copy") { CopyPicture(picture); return null; }
                    string saved = await Task.Run(() => CaptureFiles.SaveCopy(folder, name!, data));
                    Push("shots", null);
                    return saved;
                }
            }
        }
        throw new ArgumentException("Unknown command.");
    }

    private PictureUpload Sending(JsonElement p) => upload is { } current && current.Id == p.Text("id") ? current :
        throw new InvalidOperationException("Saving was interrupted. Try again.");

    private static (object[] Items, int Total) ListShots(string folder, int skip, int take)
    {
        var (items, total) = CaptureFiles.Page(folder, skip, take);
        return ([.. items.Select(s =>
        {
            var size = Size.Empty;
            if (!s.Online) // reading an online-only file would download it
                try { size = Pictures.Measure(Path.Combine(folder, s.Name)); }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidOperationException or ArgumentException or ExternalException) { }
            return (object)new { s.Name, s.At, s.Size, s.Online, size.Width, size.Height };
        })], total);
    }

    private void CopyPicture(Bitmap picture)
    {
        if (verify) { checkedCopy = picture.Size; return; } // checks leave the clipboard alone
        try { Clipboard.SetImage(picture); }
        catch (ExternalException) { throw new InvalidOperationException("Another app is using the clipboard. Try again."); }
    }

    /// <summary>Deskori steps aside while the person opens the menu or window they want in the picture.</summary>
    private async Task<object?> TakeLater(bool whole, int delay)
    {
        if (delay is not (0 or 3 or 5 or 10)) throw new ArgumentException("Choose a listed delay.");
        if (countdown != null || picking) throw new InvalidOperationException("Finish the current screenshot first.");
        if (delay == 0) return await CaptureScreen(whole);
        var source = countdown = new();
        bool shown = Visible && WindowState != FormWindowState.Minimized;
        try
        {
            if (shown) Fold(true);
            panel?.Hide();
            using (var notice = new CountdownNotice(delay, Icon, source.Cancel))
            {
                if (verify) notice.Location = new(-16000, -16000);
                notice.Show();
                long end = Environment.TickCount64 + delay * 1000;
                for (long left; (left = end - Environment.TickCount64) > 0;)
                {
                    notice.Show((int)Math.Ceiling(left / 1000d));
                    await Task.Delay((int)Math.Min(100, left), source.Token);
                }
                notice.Hide();
            }
            await Task.Delay(80, source.Token);
            return await CaptureScreen(whole);
        }
        catch (OperationCanceledException) { return null; }
        finally
        {
            countdown = null;
            source.Dispose();
            if (shown && !quitting && !IsDisposed) Reveal();
        }
    }

    private void Pin(Bitmap picture, string name, Rectangle? spot)
    {
        if (quitting || pins.Count >= MostPins)
        {
            picture.Dispose();
            throw new InvalidOperationException($"You can pin up to {MostPins} pictures. Close one first.");
        }
        var pin = new PinWindow(picture, name, spot, Icon, copy =>
        {
            try { CopyPicture(copy); } catch (InvalidOperationException e) { Report(e); }
        }, ClosePins);
        if (verify) pin.Location = new(-16000, -16000 + pins.Count * 200);
        pins.Add(pin);
        pin.FormClosed += (_, _) => { pins.Remove(pin); Push("shots", null); };
        pin.Show();
        if (!verify) pin.Activate();
        Push("shots", null);
    }

    private void ClosePins() { foreach (var pin in pins.ToArray()) pin.Close(); }

    private void EndCaptures()
    {
        countdown?.Cancel();
        ClosePins();
    }

    private readonly ConcurrentDictionary<string, byte[]> thumbnails = new();
    private readonly SemaphoreSlim drawing = new(3);

    /// <summary>Answers /shots/thumb/name and /shots/full/name for the page. Anything that is not a capture is null.</summary>
    private async Task<(byte[] Data, string Kind)?> ShotPicture(string address)
    {
        var parts = address.Split('/');
        if (parts.Length != 2) return null;
        string name = Uri.UnescapeDataString(parts[1]), folder = CaptureFolder;
        return await Task.Run(async () =>
        {
            try
            {
                string path = CaptureFiles.Find(folder, name);
                if (parts[0] == "full")
                {
                    var size = Pictures.Measure(path);
                    if (size.Width > CaptureFiles.LongestSide || size.Height > CaptureFiles.LongestSide || (long)size.Width * size.Height > CaptureFiles.MostPixels) return null;
                    return (Pictures.Bytes(path), Path.GetExtension(name).ToLowerInvariant() switch { ".png" => "image/png", ".bmp" => "image/bmp", _ => "image/jpeg" });
                }
                if (parts[0] != "thumb") return ((byte[], string)?)null;
                var file = new FileInfo(path);
                string key = $"{file.LastWriteTimeUtc.Ticks}|{file.Length}|{name}";
                if (thumbnails.TryGetValue(key, out var ready)) return (ready, "image/jpeg");
                await drawing.WaitAsync();
                try { ready = Pictures.Thumbnail(Pictures.Bytes(path)); }
                finally { drawing.Release(); }
                if (thumbnails.Count > 600) thumbnails.Clear(); // about 15 MB
                thumbnails[key] = ready;
                return (ready, "image/jpeg");
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidOperationException or ArgumentException or ExternalException or OutOfMemoryException) { return null; }
        });
    }
}
