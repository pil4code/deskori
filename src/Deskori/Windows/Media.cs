using Windows.Media.Control;
using Windows.Storage.Streams;

namespace Deskori.Windows;

internal record NowPlaying(string App, string Title, string Artist, bool Playing, bool CanNext, bool CanPrevious,
    double Position, double Duration, string? Art);

/// <summary>Reads the same media session as the Windows volume flyout.</summary>
internal static class Media
{
    private static GlobalSystemMediaTransportControlsSessionManager? manager;
    private static string artKey = "";
    private static string? art;

    private static string AppName(string id)
    {
        var name = id.Split('!')[0].Split('_')[0];
        if (name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)) name = name[..^4];
        name = name.Split('.')[^1];
        return name.Length == 0 ? "Media" : char.ToUpperInvariant(name[0]) + name[1..];
    }

    private static async Task<string?> Cover(IRandomAccessStreamReference? source)
    {
        if (source == null) return null;
        try
        {
            using var stream = await source.OpenReadAsync();
            if (stream.Size is 0 or > 3_000_000) return null;
            using var input = stream.AsStreamForRead();
            using var image = Image.FromStream(input);
            // Square, small and re-encoded: the page never receives the app's original bytes.
            int side = Math.Min(image.Width, image.Height);
            using var small = new Bitmap(160, 160);
            using (var g = Graphics.FromImage(small))
            {
                g.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.HighQualityBicubic;
                g.DrawImage(image, new Rectangle(0, 0, 160, 160),
                    new Rectangle((image.Width - side) / 2, (image.Height - side) / 2, side, side), GraphicsUnit.Pixel);
            }
            using var output = new MemoryStream();
            small.Save(output, System.Drawing.Imaging.ImageFormat.Jpeg);
            return "data:image/jpeg;base64," + Convert.ToBase64String(output.ToArray());
        }
        catch (Exception e) { System.Diagnostics.Debug.WriteLine(e.Message); return null; }
    }

    public static async Task<NowPlaying?> Read()
    {
        try { return await ReadNow(); }
        catch { manager = null; throw; } // its Windows service may have restarted, so connect again next time
    }

    private static async Task<NowPlaying?> ReadNow()
    {
        manager ??= await GlobalSystemMediaTransportControlsSessionManager.RequestAsync();
        if (manager.GetCurrentSession() is not { } session) return null;
        var info = await session.TryGetMediaPropertiesAsync();
        if (info == null || string.IsNullOrWhiteSpace(info.Title)) return null;
        var playback = session.GetPlaybackInfo();
        var line = session.GetTimelineProperties();
        bool playing = playback.PlaybackStatus == GlobalSystemMediaTransportControlsSessionPlaybackStatus.Playing;
        string key = session.SourceAppUserModelId + "\n" + info.Title + "\n" + info.Artist;
        // Some players publish the cover a moment after the title, so keep trying until it arrives.
        if (key != artKey || art == null) { art = await Cover(info.Thumbnail); artKey = key; }
        double length = (line.EndTime - line.StartTime).TotalSeconds;
        double position = (line.Position - line.StartTime).TotalSeconds;
        if (playing && line.LastUpdatedTime.Year > 2000) position += (DateTimeOffset.Now - line.LastUpdatedTime).TotalSeconds;
        return new(AppName(session.SourceAppUserModelId), info.Title, info.Artist, playing,
            playback.Controls.IsNextEnabled, playback.Controls.IsPreviousEnabled,
            Math.Clamp(position, 0, Math.Max(0, length)), Math.Max(0, length), art);
    }

    public static async Task Control(string action)
    {
        manager ??= await GlobalSystemMediaTransportControlsSessionManager.RequestAsync();
        var session = manager.GetCurrentSession() ?? throw new InvalidOperationException("Nothing is playing right now.");
        bool done = action switch
        {
            "toggle" => await session.TryTogglePlayPauseAsync(),
            "next" => await session.TrySkipNextAsync(),
            "previous" => await session.TrySkipPreviousAsync(),
            _ => throw new ArgumentException("Unknown media control.")
        };
        if (!done) throw new InvalidOperationException("The player did not accept that control.");
    }
}
