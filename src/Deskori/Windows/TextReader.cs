using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Text.RegularExpressions;
using Windows.Graphics.Imaging;
using Windows.Media.Ocr;

namespace Deskori.Windows;

/// <summary>Reads text in a picture with the recognizer built into Windows. Nothing leaves this PC.</summary>
internal static partial class TextReader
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
        string best = await Recognize(engine, bitmap);
        double score = Likely(best);
        // Another installed language wins only when its result looks clearly more like real words.
        foreach (var language in OcrEngine.AvailableRecognizerLanguages.Where(l => l.LanguageTag != engine.RecognizerLanguage.LanguageTag).Take(5))
        {
            if (score > 0.85 && best.Length > 0) break;
            if (OcrEngine.TryCreateFromLanguage(language) is not { } other) continue;
            var text = await Recognize(other, bitmap);
            if (text.Length > 0 && Likely(text) > score + 0.2) (best, score) = (text, Likely(text));
        }
        return best;
    }

    private static async Task<string> Recognize(OcrEngine engine, SoftwareBitmap bitmap)
    {
        var result = await engine.RecognizeAsync(bitmap);
        return CharacterGap().Replace(string.Join(Environment.NewLine, result.Lines.Select(l => l.Text)).Trim(), "");
    }

    // Chinese and Japanese are written without spaces, but the recognizer puts one after each character.
    [GeneratedRegex(@"(?<=[\u3001\u3002\u3040-\u30ff\u3400-\u9fff]) (?=[\u3001\u3002\u3040-\u30ff\u3400-\u9fff])")]
    private static partial Regex CharacterGap();
    [GeneratedRegex(@"[\p{L}\p{N}]*\p{L}[\p{L}\p{N}]*")]
    private static partial Regex Words();
    [GeneratedRegex(@"^(\p{Lu}?[\p{Ll}\p{Lo}\p{M}]+|\p{Lu}+)$")]
    private static partial Regex Natural();

    /// <summary>The share of letters in words with ordinary capitals. Text read in the wrong language looks like "BcTpeqa".</summary>
    internal static double Likely(string text)
    {
        var words = Words().Matches(text).Select(m => m.Value).ToArray();
        return words.Length == 0 ? 0 : (double)words.Where(w => Natural().IsMatch(w)).Sum(w => w.Length) / words.Sum(w => w.Length);
    }
}
