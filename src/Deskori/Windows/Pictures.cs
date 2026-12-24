using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using Deskori.Core;

namespace Deskori.Windows;

/// <summary>Opens capture files without keeping them locked, and makes the small pictures for the gallery.</summary>
internal static class Pictures
{
    public static byte[] Bytes(string path)
    {
        using var file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        if (file.Length > CaptureFiles.LongestFile) throw new InvalidOperationException("That picture is too large to open here.");
        var data = new byte[file.Length];
        file.ReadExactly(data);
        return data;
    }

    public static Size Measure(string path)
    {
        using var file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        using var image = Decode(file, false);
        return Turned(image) is >= 5 and <= 8 ? new(image.Height, image.Width) : image.Size;
    }

    /// <summary>A copy in memory, turned the way the camera meant it.</summary>
    public static Bitmap Open(byte[] data)
    {
        using var stream = new MemoryStream(data);
        using var image = Decode(stream, true);
        if (image.Width > CaptureFiles.LongestSide || image.Height > CaptureFiles.LongestSide || (long)image.Width * image.Height > CaptureFiles.MostPixels)
            throw new InvalidOperationException("That picture is too large to open here.");
        var copy = new Bitmap(image.Width, image.Height, PixelFormat.Format32bppPArgb);
        try
        {
            using (var g = Graphics.FromImage(copy))
            {
                g.CompositingMode = CompositingMode.SourceCopy;
                g.DrawImage(image, new Rectangle(Point.Empty, copy.Size), 0, 0, image.Width, image.Height, GraphicsUnit.Pixel);
            }
            copy.RotateFlip(Turned(image) switch
            {
                2 => RotateFlipType.RotateNoneFlipX, 3 => RotateFlipType.Rotate180FlipNone, 4 => RotateFlipType.Rotate180FlipX,
                5 => RotateFlipType.Rotate90FlipX, 6 => RotateFlipType.Rotate90FlipNone, 7 => RotateFlipType.Rotate270FlipX,
                8 => RotateFlipType.Rotate270FlipNone, _ => RotateFlipType.RotateNoneFlipNone
            });
            return copy;
        }
        catch { copy.Dispose(); throw; }
    }

    private static Image Decode(Stream stream, bool check)
    {
        try { return Image.FromStream(stream, false, check); }
        catch (Exception e) when (e is ArgumentException or OutOfMemoryException or System.Runtime.InteropServices.ExternalException)
        {
            throw new InvalidOperationException("That file is damaged or not a picture.");
        }
    }

    private static int Turned(Image image) => image.PropertyIdList.Contains(0x112) && image.GetPropertyItem(0x112)?.Value is { Length: >= 2 } value ? BitConverter.ToUInt16(value) : 1;

    public static byte[] Thumbnail(byte[] data)
    {
        using var picture = Open(data);
        double scale = Math.Min(1, Math.Max(480d / picture.Width, 300d / picture.Height));
        // The gallery shows the top of long pages, so there is no need to keep all of a scrolling capture.
        var size = new Size(Math.Clamp((int)(picture.Width * scale), 1, 960), Math.Clamp((int)(picture.Height * scale), 1, 600));
        using var small = new Bitmap(size.Width, size.Height, PixelFormat.Format24bppRgb);
        using (var g = Graphics.FromImage(small))
        {
            g.Clear(Color.FromArgb(128, 129, 140)); // behind see-through pictures
            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            using var edges = new ImageAttributes();
            edges.SetWrapMode(WrapMode.TileFlipXY);
            g.DrawImage(picture, new Rectangle(Point.Empty, size), 0, 0, (float)(size.Width / scale), (float)(size.Height / scale), GraphicsUnit.Pixel, edges);
        }
        using var stream = new MemoryStream();
        using var quality = new EncoderParameters(1) { Param = { [0] = new EncoderParameter(Encoder.Quality, 84L) } };
        small.Save(stream, ImageCodecInfo.GetImageEncoders().First(c => c.FormatID == ImageFormat.Jpeg.Guid), quality);
        return stream.ToArray();
    }
}
