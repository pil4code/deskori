using System.Runtime.InteropServices;

namespace Deskori;

/// <summary>Always in sight while something is recorded, but not in the recording itself. It takes no focus and can be dragged away.</summary>
internal sealed class RecordingNotice : Form
{
    private readonly Label time = new() { AutoSize = false, TextAlign = ContentAlignment.MiddleLeft };
    private readonly Button hold, end;
    private readonly bool unseen;
    private bool paused, lit = true;
    /// <summary>Windows leaves this window out of every picture of the screen.</summary>
    public bool LeftOut { get; private set; }

    /// <param name="unseen">For checks on a PC someone is using: off every screen.</param>
    public RecordingNotice(Icon? icon, Rectangle screen, bool unseen, bool microphone, Action pause, Action stop)
    {
        this.unseen = unseen;
        Text = "Deskori recording";
        AccessibleRole = AccessibleRole.Alert;
        Icon = icon;
        AutoScaleMode = AutoScaleMode.None;
        FormBorderStyle = FormBorderStyle.None;
        StartPosition = FormStartPosition.Manual;
        ShowInTaskbar = false;
        TopMost = !unseen;
        DoubleBuffered = true;
        BackColor = Color.FromArgb(32, 32, 42);
        ForeColor = Color.FromArgb(244, 244, 248);
        float scale = DeviceDpi / 96f;
        int S(int value) => (int)(value * scale);
        ClientSize = new(S(286), S(48));
        Location = unseen ? new(-16000, -16000) : new(screen.X + (screen.Width - Width) / 2, screen.Y + S(14));
        time.Font = new Font("Segoe UI Semibold", 11);
        time.Bounds = new(S(38), 0, S(66), S(48));
        Button Make(string text, int x, int width, Color back, Action run)
        {
            var button = new RoundButton
            {
                Text = text, BackColor = back, Font = new Font("Segoe UI Semibold", 9), Bounds = new(S(x), S(9), S(width), S(30)), Cursor = Cursors.Hand
            };
            button.Click += (_, _) => run();
            return button;
        }
        hold = Make("Pause", 132, 78, Color.FromArgb(58, 59, 74), pause);
        end = Make("Stop", 216, 60, Color.FromArgb(196, 48, 66), stop);
        Controls.AddRange([time, hold, end]);
        if (microphone)
        {
            var sign = new Label { Text = "\uE720", AccessibleName = "The microphone is recorded", TextAlign = ContentAlignment.MiddleCenter, Font = new Font("Segoe MDL2 Assets", 10), ForeColor = Color.FromArgb(255, 150, 160), Bounds = new(S(104), 0, S(24), S(48)) };
            sign.MouseDown += (_, e) => Drag(e);
            Controls.Add(sign);
        }
        time.MouseDown += (_, e) => Drag(e);
        FormClosing += (_, e) => { if (e.CloseReason == CloseReason.UserClosing) { e.Cancel = true; stop(); } };
    }

    private sealed class RoundButton : Button
    {
        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.Clear(Parent!.BackColor);
            g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
            var box = new Rectangle(1, 1, Width - 3, Height - 3);
            using var shape = new System.Drawing.Drawing2D.GraphicsPath();
            shape.AddArc(box.X, box.Y, box.Height, box.Height, 90, 180);
            shape.AddArc(box.Right - box.Height, box.Y, box.Height, box.Height, 270, 180);
            shape.CloseFigure();
            bool over = Enabled && ClientRectangle.Contains(PointToClient(MousePosition));
            using var fill = new SolidBrush(!Enabled ? Color.FromArgb(48, 49, 61) : over ? ControlPaint.Light(BackColor, .15f) : BackColor);
            g.FillPath(fill, shape);
            TextRenderer.DrawText(g, Text, Font, ClientRectangle, Enabled ? Color.White : Color.FromArgb(147, 149, 169), TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
        }
    }

    /// <summary>Shows how long the recording is, or a short word while it is being saved.</summary>
    public void Set(TimeSpan length, bool paused, bool saving)
    {
        string text = saving ? "Saving" : length.TotalHours >= 1 ? length.ToString(@"h\:mm\:ss") : length.ToString(@"mm\:ss");
        if (time.Text != text) time.Text = text;
        if (hold.Enabled == saving) hold.Enabled = end.Enabled = !saving;
        bool bright = paused || saving || Environment.TickCount64 % 1600 < 1000;
        if (this.paused == paused && lit == bright) return;
        (this.paused, lit) = (paused, bright);
        hold.Text = paused ? "Continue" : "Pause";
        Invalidate();
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        e.Graphics.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
        float scale = DeviceDpi / 96f;
        using var dot = new SolidBrush(paused ? Color.FromArgb(147, 149, 169) : lit ? Color.FromArgb(255, 95, 112) : Color.FromArgb(120, 50, 64));
        e.Graphics.FillEllipse(dot, 17 * scale, 18.5f * scale, 11 * scale, 11 * scale);
    }

    protected override bool ShowWithoutActivation => true;
    protected override CreateParams CreateParams
    {
        get
        {
            var parameters = base.CreateParams;
            parameters.ExStyle |= 0x08000000 | 0x80; // the app being recorded keeps the focus
            return parameters;
        }
    }

    protected override void OnMouseDown(MouseEventArgs e) { base.OnMouseDown(e); Drag(e); }
    private void Drag(MouseEventArgs e)
    {
        if (e.Button != MouseButtons.Left || unseen) return;
        ReleaseCapture();
        SendMessageW(Handle, 0xA1, 2, 0);
    }

    [DllImport("user32.dll")] private static extern bool ReleaseCapture();
    [DllImport("user32.dll")] private static extern nint SendMessageW(nint window, int message, nint wide, nint data);
    [DllImport("user32.dll")] private static extern bool SetWindowDisplayAffinity(nint window, uint how);
    [DllImport("dwmapi.dll")] private static extern int DwmSetWindowAttribute(nint window, int attribute, ref int value, int size);
    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        int rounded = 2;
        DwmSetWindowAttribute(Handle, 33, ref rounded, 4);
        LeftOut = SetWindowDisplayAffinity(Handle, 0x11);
    }
}
