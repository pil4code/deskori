using System.Runtime.InteropServices;

namespace Deskori;

/// <summary>Counts down to a delayed screenshot. It takes no focus, so an open menu stays open, and is gone before the picture is taken.</summary>
internal sealed class CountdownNotice : Form
{
    private readonly Label number = new() { AutoSize = false, TextAlign = ContentAlignment.MiddleCenter };

    public CountdownNotice(int seconds, Icon? icon, Action cancel, string text = "Screenshot soon")
    {
        Text = "Deskori countdown";
        AccessibleRole = AccessibleRole.Alert;
        Icon = icon;
        AutoScaleMode = AutoScaleMode.None;
        FormBorderStyle = FormBorderStyle.None;
        StartPosition = FormStartPosition.Manual;
        ShowInTaskbar = false;
        TopMost = true;
        BackColor = Color.FromArgb(32, 32, 42);
        ForeColor = Color.FromArgb(244, 244, 248);
        float scale = DeviceDpi / 96f;
        int S(int value) => (int)(value * scale);
        ClientSize = new(S(268), S(60));
        var area = Screen.FromPoint(MousePosition).WorkingArea;
        Location = new(area.X + (area.Width - Width) / 2, area.Y + S(18));
        number.Font = new Font("Segoe UI Semibold", 17);
        number.ForeColor = Color.FromArgb(175, 161, 255);
        number.Bounds = new(S(8), 0, S(52), S(60));
        var label = new Label { Text = text, TextAlign = ContentAlignment.MiddleLeft, Font = new Font("Segoe UI", 9.5f), Bounds = new(S(60), 0, S(120), S(60)) };
        var button = new Button
        {
            Text = "Cancel", FlatStyle = FlatStyle.Flat, BackColor = Color.FromArgb(58, 59, 74), Font = new Font("Segoe UI Semibold", 9),
            Bounds = new(S(184), S(14), S(72), S(32)), Cursor = Cursors.Hand
        };
        button.FlatAppearance.BorderSize = 0;
        button.Click += (_, _) => cancel();
        FormClosing += (_, e) => { if (e.CloseReason == CloseReason.UserClosing) cancel(); };
        Controls.AddRange([number, label, button]);
        Show(seconds);
    }

    public void Show(int seconds) => number.Text = seconds.ToString();
    protected override bool ShowWithoutActivation => true;
    protected override CreateParams CreateParams
    {
        get
        {
            var parameters = base.CreateParams;
            parameters.ExStyle |= 0x08000000 | 0x80; // clicking Cancel does not close a menu in the app below
            return parameters;
        }
    }

    [DllImport("dwmapi.dll")] private static extern int DwmSetWindowAttribute(nint window, int attribute, ref int value, int size);
    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        int rounded = 2;
        DwmSetWindowAttribute(Handle, 33, ref rounded, 4);
    }
}
