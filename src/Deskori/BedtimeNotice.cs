using System.Drawing.Drawing2D;

namespace Deskori;

/// <summary>The last minute before sleep or shutdown. A window of its own, because Windows can hide banners.</summary>
internal sealed class BedtimeNotice : Form
{
    private readonly bool sleep;
    private readonly Label title = new() { AutoSize = true, BackColor = Color.Transparent };

    public BedtimeNotice(bool sleep, Icon? icon, Action cancel)
    {
        this.sleep = sleep;
        Text = sleep ? "Deskori sleep timer" : "Deskori shutdown timer";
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
        ClientSize = new(S(340), S(132));
        var area = Screen.PrimaryScreen?.WorkingArea ?? Screen.GetWorkingArea(this);
        Location = new(area.Right - Width - S(16), area.Bottom - Height - S(16));
        title.Font = new Font("Segoe UI Semibold", 11.5f);
        title.Location = new(S(20), S(16));
        var detail = new Label
        {
            Text = sleep ? "The sleep timer is up." : "Save your work. The timer is up.", AutoSize = true, BackColor = Color.Transparent,
            Font = new Font("Segoe UI", 9.5f), ForeColor = Color.FromArgb(177, 178, 194), Location = new(S(20), S(44))
        };
        var button = new Button
        {
            Text = "Cancel", FlatStyle = FlatStyle.Flat, BackColor = Color.FromArgb(175, 161, 255), ForeColor = Color.FromArgb(23, 19, 41),
            Font = new Font("Segoe UI Semibold", 9.5f), Size = new(S(96), S(34)), Location = new(S(20), S(80)), Cursor = Cursors.Hand
        };
        button.FlatAppearance.BorderSize = 0;
        button.Region = new Region(Rounded(new(Point.Empty, button.Size), S(17)));
        button.Click += (_, _) => cancel();
        FormClosing += (_, e) => { if (e.CloseReason == CloseReason.UserClosing) cancel(); }; // Alt + F4 means no as well
        Controls.AddRange([title, detail, button]);
        Region = new Region(Rounded(new(Point.Empty, Size), S(14)));
        Countdown(60);
    }

    protected override bool ShowWithoutActivation => true; // never steal typing

    protected override void OnShown(EventArgs e)
    {
        base.OnShown(e);
        // It takes no focus, so tell screen readers about it.
        AccessibilityNotifyClients(AccessibleEvents.SystemAlert, -1);
        AccessibilityObject.RaiseAutomationNotification(System.Windows.Forms.Automation.AutomationNotificationKind.Other,
            System.Windows.Forms.Automation.AutomationNotificationProcessing.ImportantAll, title.Text + ". Cancel is available in the Deskori notice or tray menu.");
    }

    public void Countdown(int seconds)
    {
        var text = $"{(sleep ? "Going to sleep" : "Shutting down")} in {seconds} second{(seconds == 1 ? "" : "s")}";
        if (title.Text != text) title.Text = text;
    }

    private static GraphicsPath Rounded(Rectangle r, int radius)
    {
        var path = new GraphicsPath();
        int d = radius * 2;
        path.AddArc(r.X, r.Y, d, d, 180, 90);
        path.AddArc(r.Right - d, r.Y, d, d, 270, 90);
        path.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
        path.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
        path.CloseFigure();
        return path;
    }
}
