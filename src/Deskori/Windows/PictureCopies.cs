using System.Runtime.InteropServices;
using Deskori.Core;
using Windows.Foundation;
using Windows.Graphics.Imaging;

namespace Deskori.Windows;

/// <param name="Side">none, width, height or longest.</param>
/// <param name="Clean">Leave out where the picture was taken and with which camera.</param>
internal record PictureOptions(string Format, int Quality, string Side, int Limit, bool Clean);
internal record PictureCopy(string Path, long Before, long After, bool Animated);

/// <summary>Reads and writes pictures with the codecs built into Windows.</summary>
internal static class PictureCopies
{
    public static readonly string[] Endings = [".jpg", ".jpeg", ".jfif", ".png", ".bmp", ".gif", ".tif", ".tiff", ".webp", ".heic", ".heif", ".avif", ".jxr"];
    public const string Folder = "Converted";
    private const long MostPixels = 120_000_000;

    private static readonly (string Key, string Type, string Ending)[] Known = [("jpeg", "image/jpeg", ".jpg"), ("png", "image/png", ".png"), ("webp", "image/webp", ".webp")];
    private static readonly Lazy<Dictionary<string, Guid>> encoders = new(() =>
    {
        var found = BitmapEncoder.GetEncoderInformationEnumerator();
        return Known.Where(k => found.Any(c => c.MimeTypes.Contains(k.Type))).ToDictionary(k => k.Key, k => found.First(c => c.MimeTypes.Contains(k.Type)).CodecId);
    });
    /// <summary>What this Windows can write. WebP is missing on most PCs.</summary>
    public static string[] Formats => [.. Known.Select(k => k.Key).Where(encoders.Value.ContainsKey)];

    private const string Date = "System.Photo.DateTaken";
    private static readonly string[] Details =
    [
        "System.Photo.CameraManufacturer", "System.Photo.CameraModel", "System.Photo.ExposureTimeNumerator", "System.Photo.ExposureTimeDenominator",
        "System.Photo.FNumberNumerator", "System.Photo.FNumberDenominator", "System.Photo.ISOSpeed", "System.Photo.FocalLengthNumerator", "System.Photo.FocalLengthDenominator",
        "System.GPS.LatitudeRef", "System.GPS.LatitudeNumerator", "System.GPS.LatitudeDenominator", "System.GPS.LongitudeRef", "System.GPS.LongitudeNumerator", "System.GPS.LongitudeDenominator",
        "System.GPS.AltitudeRef", "System.GPS.AltitudeNumerator", "System.GPS.AltitudeDenominator"
    ];

    private static async Task<BitmapTypedValue?> Property(BitmapPropertiesView from, string name)
    {
        try { return (await from.GetPropertiesAsync([name])).TryGetValue(name, out var value) ? value : null; }
        catch (Exception e) when (Unreadable(e)) { return null; } // this format has no such detail
    }
    /// <summary>The codecs report damaged or unknown content with many different codes.</summary>
    private static bool Unreadable(Exception e) => e is COMException or ArgumentException or InvalidOperationException or NotSupportedException or IOException or UnauthorizedAccessException or OutOfMemoryException;

    /// <summary>When a photo was taken, in the time of the camera. Null when it does not say.</summary>
    public static async Task<DateTime?> Taken(string path)
    {
        if (!Endings.Contains(Path.GetExtension(path), StringComparer.OrdinalIgnoreCase)) return null;
        try
        {
            if ((File.GetAttributes(path) & FileReads.Online) != 0) return null; // reading would download it
            using var file = FileReads.Open(path);
            using var stream = file.AsRandomAccessStream();
            var decoder = await BitmapDecoder.CreateAsync(stream);
            return (await Property(decoder.BitmapProperties, Date))?.Value is DateTimeOffset date ? date.LocalDateTime : null;
        }
        catch (Exception e) when (Unreadable(e)) { return null; }
    }

    /// <summary>Saves a copy in a folder next to the original. Existing files are never replaced.</summary>
    public static async Task<PictureCopy> Convert(string path, PictureOptions options, CancellationToken stop)
    {
        var known = Known.Single(k => k.Key == options.Format);
        using var file = FileReads.Open(path);
        long before = file.Length;
        using var output = new MemoryStream();
        bool animated;
        byte[] content;
        using (var stream = file.AsRandomAccessStream())
        {
            BitmapDecoder decoder;
            try { decoder = await BitmapDecoder.CreateAsync(stream); }
            catch (Exception e) when (Unreadable(e)) { throw new InvalidOperationException("Windows cannot read this picture."); }
            animated = decoder.FrameCount > 1;
            if ((long)decoder.PixelWidth * decoder.PixelHeight > MostPixels) throw new InvalidOperationException("This picture is too large.");
            stop.ThrowIfCancellationRequested();
            // The turn stored by the camera is applied to the pixels, so the copy needs no such note.
            var (width, height) = PictureSize.Fit((int)decoder.OrientedPixelWidth, (int)decoder.OrientedPixelHeight, options.Side, options.Limit);
            bool turned = decoder.OrientedPixelWidth != decoder.PixelWidth;
            var size = new BitmapTransform { ScaledWidth = (uint)(turned ? height : width), ScaledHeight = (uint)(turned ? width : height), InterpolationMode = BitmapInterpolationMode.Fant };
            bool jpeg = options.Format == "jpeg";
            byte[] pixels;
            try
            {
                var data = await decoder.GetPixelDataAsync(BitmapPixelFormat.Bgra8, jpeg ? BitmapAlphaMode.Premultiplied : BitmapAlphaMode.Straight, size,
                    ExifOrientationMode.RespectExifOrientation, ColorManagementMode.ColorManageToSRgb);
                pixels = data.DetachPixelData();
            }
            catch (Exception e) when (Unreadable(e)) { throw new InvalidOperationException("Windows cannot read this picture."); }
            if (pixels.Length != (long)width * height * 4) throw new InvalidOperationException("Windows cannot read this picture.");
            stop.ThrowIfCancellationRequested();
            if (jpeg) OnWhite(pixels);

            using var target = output.AsRandomAccessStream();
            var settings = new BitmapPropertySet();
            if (options.Format != "png") settings.Add("ImageQuality", new BitmapTypedValue(options.Quality / 100f, PropertyType.Single));
            var encoder = await BitmapEncoder.CreateAsync(encoders.Value[options.Format], target, settings);
            encoder.SetPixelData(BitmapPixelFormat.Bgra8, jpeg ? BitmapAlphaMode.Ignore : BitmapAlphaMode.Straight, (uint)width, (uint)height, 96, 96, pixels);
            // A new picture starts without any details. Only what is wanted is copied over.
            foreach (var name in options.Clean ? [Date] : Details.Prepend(Date))
                if (await Property(decoder.BitmapProperties, name) is { } value)
                    try { await encoder.BitmapProperties.SetPropertiesAsync(new Dictionary<string, BitmapTypedValue> { [name] = value }); }
                    catch (Exception e) when (Unreadable(e)) { } // the new format has no place for it
            await encoder.FlushAsync();
            content = output.ToArray();
        }
        stop.ThrowIfCancellationRequested();
        string folder = Path.Combine(Path.GetDirectoryName(path)!, Folder);
        return new(await Save(folder, Path.GetFileNameWithoutExtension(path), known.Ending, content), before, content.Length, animated);
    }

    /// <summary>JPEG has no transparency. White looks natural behind logos and drawings, black does not.</summary>
    private static void OnWhite(byte[] pixels)
    {
        for (int i = 0; i < pixels.Length; i += 4)
        {
            int rest = 255 - pixels[i + 3];
            if (rest == 0) continue;
            for (int c = 0; c < 3; c++) pixels[i + c] = (byte)Math.Min(255, pixels[i + c] + rest);
            pixels[i + 3] = 255;
        }
    }

    private static async Task<string> Save(string folder, string name, string ending, byte[] content)
    {
        if (Directory.Exists(folder) && File.GetAttributes(folder).HasFlag(FileAttributes.ReparsePoint) && new DirectoryInfo(folder).LinkTarget != null)
            throw new InvalidOperationException("The folder for copies is a link to another place.");
        Directory.CreateDirectory(folder);
        // Written under a temporary name first, so a half finished picture is never mistaken for a good one.
        string temporary = Path.Combine(folder, "~" + Workspace.Id() + ".tmp");
        try
        {
            using (var stream = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                await stream.WriteAsync(content);
            }
            while (true)
            {
                string path = PictureSize.Free(folder, name, ending, Path.Exists);
                try { File.Move(temporary, path); return path; }
                catch (IOException) when (Path.Exists(path)) { } // taken this very moment
            }
        }
        catch { try { File.Delete(temporary); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { } throw; }
    }
}
