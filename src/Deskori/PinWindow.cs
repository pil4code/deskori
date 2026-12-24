using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;

namespace Deskori;

/// <summary>One picture that stays above other windows. Drag to move, wheel to resize, Esc or double click to close.</summary>
internal sealed class PinWindow : Form
{
    private readonly Bitmap picture;
    private readonly System.Windows.Forms.Timer settle = new() { Interval = 160 };
    private readonly ContextMenuStrip menu = new();
    private Point? grip;
    private bool quick;
    private double scale;

    /// <param name="spot">Where it was on the screen, or null to place it in the middle.</param>
    public PinWindow(Bitmap image, string name, Rectangle? spot, Icon? icon, Action<Bitmap> copy, Action closeAll)
    {
        picture = image;
        Text = "Pinned: " + name;
        AccessibleName = Text;
        AccessibleDescription = "Drag or use the arrow keys to move, wheel or plus and minus to resize, Esc to close.";
        Icon = icon;
        AutoScaleMode = AutoScaleMode.None;
        FormBorderStyle = FormBorderStyle.None;
        StartPosition = FormStartPosition.Manual;
        ShowInTaskbar = false;
        TopMost = true;
        DoubleBuffered = true;
        ResizeRedraw = true;
        KeyPreview = true;
        Cursor = Cursors.SizeAll;
        BackColor = Color.FromArgb(32, 32, 42);
        var area = Screen.FromPoint(spot?.Location ?? MousePosition).WorkingArea;
        scale = spot != null ? 1 : Math.Min(1, Math.Min(area.Width * 0.45 / image.Width, area.Height * 0.55 / image.Height));
        var size = Fit(scale);
        Bounds = new(spot?.Location ?? new Point(area.X + (area.Width - size.Width) / 2, area.Y + (area.Height - size.Height) / 2), size);

        menu.Items.Add("Actual size", null, (_, _) => Zoom(1, Center));
        var fade = new ToolStripMenuItem("See through");
        foreach (int percent in new[] { 100, 80, 60, 40, 25 })
            fade.DropDownItems.Add(new ToolStripMenuItem(percent == 100 ? "Off" : percent + "% visible", null, (_, _) => Opacity = percent / 100d) { Tag = percent });
        fade.DropDownOpening += (_, _) => { foreach (ToolStripMenuItem item in fade.DropDownItems) item.Checked = (int)item.Tag! == (int)Math.Round(Opacity * 100); };
        menu.Items.Add(fade);
        menu.Items.Add("Copy picture", null, (_, _) => copy(picture));
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add("Close all pinned pictures", null, (_, _) => BeginInvoke(closeAll));
        menu.Items.Add(new ToolStripMenuItem("Close", null, (_, _) => Close()) { ShortcutKeyDisplayString = "Esc" });
        ContextMenuStrip = menu;
        settle.Tick += (_, _) => { settle.Stop(); quick = false; Invalidate(); };
    }

    private Point Center => new(Width / 2, Height / 2);
    private Size Fit(double factor) => new(Math.Max(1, (int)Math.Round(picture.Width * factor)), Math.Max(1, (int)Math.Round(picture.Height * factor)));

    /// <summary>Resizes around a point, so the spot under the pointer stays there.</summary>
    internal void Zoom(double wanted, Point around)
    {
        double longest = Math.Max(picture.Width, picture.Height), least = Math.Min(1, 48 / longest);
        var screen = SystemInformation.VirtualScreen;
        wanted = Math.Clamp(wanted, least, Math.Max(1, Math.Min(8, 1.5 * Math.Max(screen.Width, screen.Height) / longest)));
        var size = Fit(wanted);
        Bounds = new(Left + around.X - (int)Math.Round((double)around.X * size.Width / Width), Top + around.Y - (int)Math.Round((double)around.Y * size.Height / Height), size.Width, size.Height);
        scale = wanted;
        quick = true;
        settle.Stop();
        settle.Start();
    }

    protected override void OnMouseWheel(MouseEventArgs e)
    {
        if (ModifierKeys == Keys.Control) Opacity = Math.Clamp(Math.Round(Opacity + Math.Sign(e.Delta) * 0.1, 2), 0.25, 1);
        else Zoom(scale * Math.Pow(1.1, e.Delta / 120d), e.Location);
    }

    protected override void OnMouseDown(MouseEventArgs e) { base.OnMouseDown(e); if (e.Button == MouseButtons.Left) grip = e.Location; }
    protected override void OnMouseUp(MouseEventArgs e) { base.OnMouseUp(e); grip = null; }
    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        if (grip is { } from && e.Button == MouseButtons.Left) Location = new(Left + e.X - from.X, Top + e.Y - from.Y);
    }
    protected override void OnMouseDoubleClick(MouseEventArgs e) { base.OnMouseDoubleClick(e); if (e.Button == MouseButtons.Left) BeginInvoke(Close); }

    protected override bool ProcessCmdKey(ref Message message, Keys key)
    {
        int step = key.HasFlag(Keys.Shift) ? 1 : 10;
        switch (key & Keys.KeyCode)
        {
            case Keys.Escape: Close(); return true;
            case Keys.Left: Left -= step; return true;
            case Keys.Right: Left += step; return true;
            case Keys.Up: Top -= step; return true;
            case Keys.Down: Top += step; return true;
            case Keys.Add or Keys.Oemplus: Zoom(scale * 1.1, Center); return true;
            case Keys.Subtract or Keys.OemMinus: Zoom(scale / 1.1, Center); return true;
        }
        return base.ProcessCmdKey(ref message, key);
    }

    protected override void OnDpiChanged(DpiChangedEventArgs e) { e.Cancel = true; base.OnDpiChanged(e); } // the picture keeps its size on every screen

    protected override void OnPaintBackground(PaintEventArgs e) { }
    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.Clear(BackColor);
        g.InterpolationMode = Width == picture.Width ? InterpolationMode.NearestNeighbor : quick ? InterpolationMode.Bilinear : InterpolationMode.HighQualityBicubic;
        g.PixelOffsetMode = PixelOffsetMode.Half;
        g.DrawImage(picture, new Rectangle(Point.Empty, ClientSize), 0, 0, picture.Width, picture.Height, GraphicsUnit.Pixel);
        g.PixelOffsetMode = PixelOffsetMode.Default;
        using var line = new Pen(Color.FromArgb(150, 150, 152, 170));
        g.DrawRectangle(line, 0, 0, Width - 1, Height - 1);
    }

    protected override CreateParams CreateParams
    {
        get
        {
            var parameters = base.CreateParams;
            parameters.ClassStyle |= 0x20000; // a soft shadow
            parameters.ExStyle |= 0x80; // not in Alt + Tab
            return parameters;
        }
    }

    [DllImport("dwmapi.dll")] private static extern int DwmSetWindowAttribute(nint window, int attribute, ref int value, int size);
    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        int small = 3;
        DwmSetWindowAttribute(Handle, 33, ref small, 4);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) { settle.Dispose(); menu.Dispose(); picture.Dispose(); }
        base.Dispose(disposing);
    }
}
