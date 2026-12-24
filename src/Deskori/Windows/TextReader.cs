using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using Windows.Graphics.Imaging;
using Windows.Media.Ocr;

namespace Deskori.Windows;

/// <summary>Reads text in a picture with the recognizer built into Windows. Nothing leaves this PC.</summary>
internal static class TextReader
{
    public static async Task<string> Read(Bitmap picture)
    {
        var engine = OcrEngine.TryCreateFromUserProfileLanguages() ??
            throw new InvalidOperationException("Windows has no text recognition for your languages. Add one under Language options in Windows Settings.");
        // Screen text is small. Twice the size reads much better, within the recognizer's limit.
        double scale = Math.Min(2, (double)OcrEngine.MaxImageDimension / Math.Max(picture.Width, picture.Height));
        int margin = scale >= 2 ? 24 : 0; // letters touching the edge are often missed
        int width = Math.Max(1, (int)(picture.Width * scale)), height = Math.Max(1, (int)(picture.Height * scale));
        if (Math.Max(width, height) + 2 * margin > OcrEngine.MaxImageDimension) margin = 0;
        using var stream = new MemoryStream();
        using (var large = new Bitmap(Math.Max(40, width + 2 * margin), Math.Max(40, height + 2 * margin), PixelFormat.Format24bppRgb))
        {
            using (var g = Graphics.FromImage(large))
            {
                g.Clear(picture.GetPixel(0, 0));
                g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                g.DrawImage(picture, margin, margin, width, height);
            }
            large.Save(stream, ImageFormat.Bmp);
        }
        stream.Position = 0;
        var decoder = await BitmapDecoder.CreateAsync(stream.AsRandomAccessStream());
        using var bitmap = await decoder.GetSoftwareBitmapAsync(BitmapPixelFormat.Bgra8, BitmapAlphaMode.Premultiplied);
        var result = await engine.RecognizeAsync(bitmap);
        return string.Join(Environment.NewLine, result.Lines.Select(l => l.Text)).Trim();
    }
}
