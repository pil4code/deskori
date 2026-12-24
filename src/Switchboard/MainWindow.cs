using System.Runtime.InteropServices;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;
using Switchboard.Core;
using Switchboard.Windows;

namespace Switchboard;

internal sealed partial class MainWindow : Form
{
    private readonly WebView2 view = new() { Dock = DockStyle.Fill, AllowExternalDrop = false };
    private readonly NotifyIcon tray = new();
    private readonly System.Windows.Forms.Timer tick = new() { Interval = 500 };
    private readonly LocalStore store;
    private readonly Profiles profiles;
    private readonly string directory;
    private readonly bool verify, startHidden;
    private bool ready, quitting, hotkey, notifiedTray;
    private string page = "home";
    private FormWindowState lastVisibleState = FormWindowState.Normal;
    private Color Surface => Color.FromArgb(17, 18, 24);

    public MainWindow(string folder, LocalStore saves, bool hidden, bool verifyMode)
    {
        directory = folder;
        store = saves;
        profiles = new(saves);
        startHidden = hidden;
        verify = verifyMode;
        Text = "Switchboard";
        Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath);
        StartPosition = FormStartPosition.CenterScreen;
        AutoScaleMode = AutoScaleMode.None;
        BackColor = Surface;
        FormBorderStyle = FormBorderStyle.None;
        Rectangle area = Screen.PrimaryScreen!.WorkingArea;
        float scale = DeviceDpi / 96f;
        MinimumSize = new(Math.Min(area.Width, (int)(860 * scale)), Math.Min(area.Height, (int)(585 * scale)));
        Size = new(Math.Min((int)(1350 * scale), (int)(area.Width * 0.91f)),
            Math.Min((int)(886 * scale), (int)(area.Height * 0.91f)));
        if (verify) { StartPosition = FormStartPosition.Manual; Location = new(-16000, -16000); }
        Padding = new(5);
        view.DefaultBackgroundColor = Surface;
        Controls.Add(view);
        if (!verify) PrepareTray();
        if (startHidden) { Opacity = 0;  }
        Shown += async (_, _) => await StartAsync();
        tick.Tick += (_, _) => Step();
        Resize += (_, _) =>
        {
            if (WindowState != FormWindowState.Minimized)
                lastVisibleState = WindowState;
            Padding = new(WindowState == FormWindowState.Maximized ? 0 : 5);
            if (ready) Push("runtime", Runtime());
        };
    }

    private async Task StartAsync()
    {
        try
        {
            if (startHidden) HideToTray();
            if (store.Current.Settings.Hotkey && !verify)
            {
                try { Integration.SetHotkey(Handle, true); hotkey = true; }
                catch (Exception ex)
                {
                    var current = store.Current;
                    store.Commit((current with { Settings = current.Settings with { Hotkey = false } })
                        .Notify("system", "Shortcut unavailable", ex.Message, DateTimeOffset.Now));
                }
            }

            var env = await CoreWebView2Environment.CreateAsync(null, Path.Combine(directory, "WebView"));
            await view.EnsureCoreWebView2Async(env);
            var browser = view.CoreWebView2;
            LocalContent.Install(browser);
            browser.WebMessageReceived += Receive;
            browser.ProcessFailed += (_, e) =>
            {
                if (e.ProcessFailedKind == CoreWebView2ProcessFailedKind.RenderProcessExited)
                { ready = false; browser.Reload(); }
            };
            browser.Navigate(LocalContent.Start);
            tick.Start();
#if DEBUG
            if (verify) await VerifyAsync();
#endif
        }
        catch (Exception error)
        {
            if (verify) File.WriteAllText(Path.Combine(AppContext.BaseDirectory, "check-error.txt"), error.ToString());
            else MessageBox.Show("Could not start the desktop interface. Make sure Microsoft Edge WebView2 Runtime is installed.\n\n" +
                error.Message, Text, MessageBoxButtons.OK, MessageBoxIcon.Error);
            Environment.ExitCode = 1;
            Quit();
        }
    }

    public void Reveal()
    {
        if (IsDisposed) return;
        
        Opacity = 1;
        Show();
        if (WindowState == FormWindowState.Minimized) WindowState = lastVisibleState;
        Activate();
        view.Focus();
        nextAudio = nextSample = 0;
    }

    private void Go(string target)
    {
        Reveal();
        Push("navigate", target);
    }

    private void PrepareTray()
    {
        var menu = new ContextMenuStrip();
        menu.Items.Add("Open Switchboard", null, (_, _) => Reveal());
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add("Sound mixer", null, (_, _) => Go("sound"));
        menu.Items.Add("New reminder", null, (_, _) => Go("newReminder"));
        menu.Items.Add("Focus timer", null, (_, _) => Go("focus"));
        menu.Items.Add("Notifications", null, (_, _) => Go("alerts"));
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add("Quit Switchboard", null, (_, _) => Quit());
        tray.ContextMenuStrip = menu;
        tray.Icon = Icon;
        tray.Text = "Switchboard";
        tray.MouseClick += (_, e) => { if (e.Button == MouseButtons.Left) Reveal(); };
        tray.BalloonTipClicked += (_, _) => Go("alerts");
        tray.Visible = true;
    }

    private void HideToTray()
    {
        Hide();
        
        // The visibility of this form gates sensor polling. Scheduling stays active.
    }

    private void Announce(Alert alert)
    {
        if (verify || store.Current.Settings.Quiet || !store.Current.Settings.Banners) return;
        if (Visible && ContainsFocus && WindowState != FormWindowState.Minimized) Push("banner", alert);
        else tray.ShowBalloonTip(7000, alert.Title, alert.Body, ToolTipIcon.Info);
    }

    private void Quit()
    {
        quitting = true;
        Close();
    }

    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        if (!quitting && !verify && e.CloseReason == CloseReason.UserClosing && store.Current.Settings.CloseToTray)
        {
            e.Cancel = true;
            HideToTray();
            if (!notifiedTray && !store.Current.Settings.Quiet && store.Current.Settings.Banners)
            {
                tray.ShowBalloonTip(5000, "Switchboard is in the tray", "Reminders stay active. Right-click the tray icon to quit.", ToolTipIcon.Info);
                notifiedTray = true;
            }
            return;
        }
        quitting = true;
        ready = false;
        tick.Stop();
        if (Power.Awake) Power.KeepAwake(false);
        if (hotkey) Integration.SetHotkey(Handle, false);
        tray.Visible = false;
        base.OnFormClosing(e);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            tick.Dispose();
            tray.ContextMenuStrip?.Dispose();
            tray.Dispose();
            if (!sampling) monitor?.Dispose();
        }
        base.Dispose(disposing);
    }

    // Retain Windows snap, minimize animations, and native resizing around a custom title bar.
    protected override CreateParams CreateParams
    {
        get
        {
            var parameters = base.CreateParams;
            parameters.Style |= 0x00CF0000; // WS_OVERLAPPEDWINDOW
            return parameters;
        }
    }

    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(nint hwnd, int attribute, ref int value, int size);

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        int dark = 1, rounded = 2;
        DwmSetWindowAttribute(Handle, 20, ref dark, 4);
        DwmSetWindowAttribute(Handle, 33, ref rounded, 4);
    }

    protected override void WndProc(ref Message message)
    {
        const int WmNcCalcSize = 0x83, WmNcHitTest = 0x84, WmDeviceChange = 0x219, WmHotkey = 0x312;
        switch (message.Msg)
        {
            case WmNcCalcSize when message.WParam != 0:
                if (WindowState == FormWindowState.Maximized)
                {
                    var area = Screen.FromHandle(Handle).WorkingArea;
                    Marshal.WriteInt32(message.LParam, 0, area.Left);
                    Marshal.WriteInt32(message.LParam, 4, area.Top);
                    Marshal.WriteInt32(message.LParam, 8, area.Right);
                    Marshal.WriteInt32(message.LParam, 12, area.Bottom);
                }
                message.Result = 0;
                return;
            case WmNcHitTest when WindowState == FormWindowState.Normal:
                var pos = PointToClient(new Point(unchecked((short)(long)message.LParam),
                    unchecked((short)((long)message.LParam >> 16))));
                int x = pos.X < 6 ? -1 : pos.X >= ClientSize.Width - 6 ? 1 : 0;
                int y = pos.Y < 6 ? -1 : pos.Y >= ClientSize.Height - 6 ? 1 : 0;
                message.Result = (x, y) switch
                {
                    (-1, -1) => 13, (1, -1) => 14, (-1, 1) => 16, (1, 1) => 17,
                    (-1, 0) => 10, (1, 0) => 11, (0, -1) => 12, (0, 1) => 15, _ => 1
                };
                return;
            case WmHotkey when (int)message.WParam == Integration.ShortcutId:
                Reveal();
                Push("navigate", "search");
                return;
            case WmDeviceChange:
                refreshDevicesAt = Environment.TickCount64 + 1200;
                break;
        }
        base.WndProc(ref message);
    }
}
