using System.Drawing.Drawing2D;

namespace Deskori.Windows;

/// <summary>A frozen picture of every screen. Pick a pixel or drag an area. Esc or right-click cancels.</summary>
internal sealed class ScreenPicker : Form
{
    private readonly Bitmap shot;
    private readonly bool color;
    private readonly TaskCompletionSource<Rectangle?> done = new(TaskCreationOptions.RunContinuationsAsynchronously); // never dispose inside a mouse event
    private Point cursor;
    private Point? from;

    /// <summary>For checks on a PC someone is using: works as always, but off every screen and without taking the focus.</summary>
    public static bool Unseen;
    protected override bool ShowWithoutActivation => Unseen;

    private ScreenPicker(Bitmap picture, Rectangle screen, bool pickColor)
    {
        shot = picture;
        color = pickColor;
        AutoScaleMode = AutoScaleMode.None;
        FormBorderStyle = FormBorderStyle.None;
        StartPosition = FormStartPosition.Manual;
        ShowInTaskbar = false;
        TopMost = !Unseen;
        DoubleBuffered = true;
        KeyPreview = true;
        Cursor = Cursors.Cross;
        Bounds = Unseen ? new(new(-16000, -16000), screen.Size) : screen;
        cursor = new(MousePosition.X - screen.X, MousePosition.Y - screen.Y);
    }

    public static Bitmap Grab(Rectangle area)
    {
        var picture = new Bitmap(area.Width, area.Height);
        using var g = Graphics.FromImage(picture);
        g.CopyFromScreen(area.Location, Point.Empty, area.Size);
        return picture;
    }

    public static async Task<Color?> PickColor()
    {
        using var picture = Grab(SystemInformation.VirtualScreen);
        using var form = new ScreenPicker(picture, SystemInformation.VirtualScreen, true);
        return await form.Run() is { } spot ? picture.GetPixel(spot.X, spot.Y) : null;
    }

    public static async Task<Bitmap?> PickArea() => (await PickSpot())?.Picture;

    /// <summary>The picture and where on the screen it was.</summary>
    public static async Task<(Bitmap Picture, Rectangle Spot)?> PickSpot()
    {
        var screen = SystemInformation.VirtualScreen.Location;
        using var picture = Grab(SystemInformation.VirtualScreen);
        using var form = new ScreenPicker(picture, SystemInformation.VirtualScreen, false);
        if (await form.Run() is not { } area) return null;
        return (picture.Clone(area, picture.PixelFormat), new(area.X + screen.X, area.Y + screen.Y, area.Width, area.Height));
    }

    private async Task<Rectangle?> Run()
    {
        Show();
        if (!Unseen) Activate();
        var result = await done.Task;
        Hide();
        return result;
    }

    private Rectangle Selection => from is { } start ? Rectangle.Intersect(new(Point.Empty, shot.Size), Rectangle.FromLTRB(
        Math.Min(start.X, cursor.X), Math.Min(start.Y, cursor.Y), Math.Max(start.X, cursor.X), Math.Max(start.Y, cursor.Y))) : Rectangle.Empty;

    protected override void OnKeyDown(KeyEventArgs e) { if (e.KeyCode == Keys.Escape) done.TrySetResult(null); }
    protected override void OnDeactivate(EventArgs e) { base.OnDeactivate(e); done.TrySetResult(null); }
    protected override void OnFormClosed(FormClosedEventArgs e) { done.TrySetResult(null); base.OnFormClosed(e); }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        if (e.Button != MouseButtons.Left) { done.TrySetResult(null); return; }
        cursor = e.Location;
        if (color) done.TrySetResult(new(Math.Clamp(e.X, 0, shot.Width - 1), Math.Clamp(e.Y, 0, shot.Height - 1), 1, 1));
        else from = e.Location;
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        if (color || from == null) return;
        cursor = e.Location;
        var area = Selection;
        if (area.Width >= 4 && area.Height >= 4) done.TrySetResult(area);
        else { from = null; Invalidate(); }
    }

    private Rectangle Loupe => new(cursor.X + (cursor.X + 190 > shot.Width ? -170 : 24), cursor.Y + (cursor.Y + 210 > shot.Height ? -190 : 24), 146, 176);

    protected override void OnMouseMove(MouseEventArgs e)
    {
        if (cursor == e.Location) return;
        // Repaint only what moved. Full 4K repaints make the cursor lag.
        var before = color ? Loupe : Selection;
        cursor = e.Location;
        var dirty = Rectangle.Union(before.IsEmpty ? (color ? Loupe : Selection) : before, color ? Loupe : Selection);
        dirty.Inflate(90, 40);
        Invalidate(dirty);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.CompositingMode = CompositingMode.SourceCopy;
        g.DrawImage(shot, e.ClipRectangle, e.ClipRectangle, GraphicsUnit.Pixel);
        g.CompositingMode = CompositingMode.SourceOver;
        if (color) { PaintLoupe(g); return; }
        var area = Selection;
        using (var shade = new SolidBrush(Color.FromArgb(115, 8, 9, 16)))
        using (var outside = new Region(e.ClipRectangle))
        {
            if (!area.IsEmpty) outside.Exclude(area);
            g.FillRegion(shade, outside);
        }
        if (area.IsEmpty) return;
        using var line = new Pen(Color.FromArgb(175, 161, 255), 2);
        g.DrawRectangle(line, area);
        Label(g, $"{area.Width} × {area.Height}", area.X, area.Y > 34 ? area.Y - 32 : area.Y + 8);
    }

    private static void Label(Graphics g, string text, int x, int y)
    {
        using var font = new Font("Segoe UI", 13, FontStyle.Bold, GraphicsUnit.Pixel);
        var size = g.MeasureString(text, font);
        using var back = new SolidBrush(Color.FromArgb(235, 27, 28, 36));
        g.FillRectangle(back, x, y, size.Width + 14, 25);
        g.DrawString(text, font, Brushes.White, x + 7, y + 3);
    }

    private void PaintLoupe(Graphics g)
    {
        int x = Math.Clamp(cursor.X, 0, shot.Width - 1), y = Math.Clamp(cursor.Y, 0, shot.Height - 1);
        var box = Loupe;
        using var back = new SolidBrush(Color.FromArgb(245, 27, 28, 36));
        g.FillRectangle(back, box);
        var view = new Rectangle(box.X + 8, box.Y + 8, 130, 130);
        g.InterpolationMode = InterpolationMode.NearestNeighbor;
        g.PixelOffsetMode = PixelOffsetMode.Half;
        g.DrawImage(shot, view, new Rectangle(x - 6, y - 6, 13, 13), GraphicsUnit.Pixel);
        g.PixelOffsetMode = PixelOffsetMode.Default;
        using var ring = new Pen(Color.White, 2);
        g.DrawRectangle(ring, view.X + 60, view.Y + 60, 10, 10);
        var pixel = shot.GetPixel(x, y);
        using var chip = new SolidBrush(pixel);
        g.FillRectangle(chip, box.X + 8, box.Bottom - 30, 22, 22);
        using var font = new Font("Segoe UI", 13, FontStyle.Bold, GraphicsUnit.Pixel);
        g.DrawString($"#{pixel.R:X2}{pixel.G:X2}{pixel.B:X2}", font, Brushes.White, box.X + 37, box.Bottom - 28);
    }
}
