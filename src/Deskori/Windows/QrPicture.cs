namespace Deskori.Windows;

internal static class QrPicture
{
    public const int Border = 4; // the empty edge every scanner needs

    /// <summary>Sharp squares of whole pixels, about 1000 pixels wide.</summary>
    public static Bitmap Draw(string[] rows)
    {
        int size = rows.Length + Border * 2, scale = Math.Max(5, 1024 / size);
        var picture = new Bitmap(size * scale, size * scale, System.Drawing.Imaging.PixelFormat.Format24bppRgb);
        using var g = Graphics.FromImage(picture);
        g.Clear(Color.White);
        for (int y = 0; y < rows.Length; y++)
            for (int x = 0; x < rows.Length; x++)
                if (rows[y][x] == '1') g.FillRectangle(Brushes.Black, (x + Border) * scale, (y + Border) * scale, scale, scale);
        return picture;
    }
}
