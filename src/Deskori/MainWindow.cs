using System.Runtime.InteropServices;
using Microsoft.Web.WebView2.Core;
using Deskori.Core;
using Deskori.Windows;

namespace Deskori;

internal sealed partial class MainWindow : Form
{
    private PageView view = new() { Dock = DockStyle.Fill, AllowExternalDrop = false };
    private readonly NotifyIcon tray = new();
    private readonly System.Windows.Forms.Timer tick = new() { Interval = 500 };
    private readonly LocalStore store;
    private readonly Profiles profiles;
    private readonly string directory;
    private readonly bool verify, startHidden;
    private bool wasMaximized, ready, quitting, hotkey, notifiedTray;
    private string page = "home";
    private FormWindowState lastVisibleState = FormWindowState.Normal;
    private Color Surface => Color.FromArgb(17, 18, 24);

    public MainWindow(string folder, LocalStore saves, bool hidden, bool verifyMode)
    {
        directory = folder;
        store = saves;
        clips = new(folder);
        trends = new(folder);
        profiles = new(saves);
        profiles.Problem += e =>
        {
            Keep(store.Current.Notify("system", "Brightness not changed", e.Message, DateTimeOffset.Now));
            Announce(store.Current.Alerts[0]);
        };
        startHidden = hidden;
        verify = ScreenPicker.Unseen = verifyMode;
        Text = "Deskori";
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
            bool large = WindowState == FormWindowState.Maximized;
            if (ready && large != wasMaximized) Push("runtime", Runtime());
            wasMaximized = large;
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
                    store.Keep(current
                        .Notify("system", "Shortcut unavailable", ex.Message, DateTimeOffset.Now));
                }
            }

            if (!verify)
            {
                clips.Load();
                trends.Load();
                WatchClipboard(store.Current.Settings.ClipboardHistory);
                string[] keys = [.. (store.Current.Settings.Hotkeys ?? []).Where(Shortcuts.ContainsKey)]; // another version may know more of them
                var taken = SyncHotkeys(keys, keys);
                if (taken.Length > 0) store.Keep(store.Current.Notify("system", "Shortcut unavailable",
                    string.Join(", ", taken) + " is in use by another app. Deskori tries again next time it starts.", DateTimeOffset.Now));
                ResumeAutomation();
                profiles.Resume();
                refreshDevicesAt = 1; // device rules work even before the page has loaded
            }

            SyncStickies();
            tick.Start();
            await OpenPage();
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

    protected override bool ShowWithoutActivation => verify;
    [DllImport("user32.dll")] private static extern bool ShowWindow(nint window, int how);
    private void Fold(bool away)
    {
        // Checks run while someone may be typing, so there the focus stays where it is.
        if (verify) ShowWindow(Handle, away ? 7 : 4);
        else WindowState = away ? FormWindowState.Minimized : lastVisibleState;
    }

    public void Reveal()
    {
        if (IsDisposed) return;
        
        Opacity = 1;
        Show();
        if (WindowState == FormWindowState.Minimized) Fold(false);
        // The display it was on may have been unplugged while it was hidden.
        if (!verify && WindowState == FormWindowState.Normal && !Screen.AllScreens.Any(s => Rectangle.Intersect(s.WorkingArea, Bounds) is { Width: >= 160, Height: >= 80 }))
        {
            var area = Screen.PrimaryScreen?.WorkingArea ?? Screen.FromHandle(Handle).WorkingArea;
            var size = new Size(Math.Min(Width, area.Width), Math.Min(Height, area.Height));
            Bounds = new(area.X + (area.Width - size.Width) / 2, area.Y + (area.Height - size.Height) / 2, size.Width, size.Height);
        }
        if (!verify) Activate();
        if (pageMissing) { pageMissing = false; ReplacePage(); }
        else if (!verify) view.Focus();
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
        menu.Items.Add("Open Deskori", null, (_, _) => Reveal());
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add("Sound mixer", null, (_, _) => Go("sound"));
        menu.Items.Add("New reminder", null, (_, _) => Go("newReminder"));
        menu.Items.Add("Focus timer", null, (_, _) => Go("focus"));
        menu.Items.Add("Notifications", null, (_, _) => Go("alerts"));
        menu.Items.Add(new ToolStripSeparator());
        var stay = menu.Items.Add("Cancel sleep timer", null, (_, _) => CancelBedtime());
        menu.Opening += (_, _) => stay.Visible = bedtime != null;
        menu.Items.Add("Quit Deskori", null, (_, _) => Quit());
        tray.ContextMenuStrip = menu;
        tray.Icon = Icon;
        tray.Text = "Deskori";
        tray.MouseClick += (_, e) => { if (e.Button == MouseButtons.Left) TogglePanel(); };
        tray.MouseDoubleClick += (_, e) => { if (e.Button == MouseButtons.Left) { panel?.Hide(); Reveal(); } };
        tray.BalloonTipClicked += (_, _) => Go(balloonPage);
        tray.Visible = true;
    }

    private async Task OpenPage()
    {
        // Focus sounds also start with a rule while Deskori is in the tray, before anyone has clicked in the page.
        environment = await CoreWebView2Environment.CreateAsync(null, Path.Combine(directory, "WebView"), new("--autoplay-policy=no-user-gesture-required"));
        await view.EnsureCoreWebView2Async(environment);
        var browser = view.CoreWebView2;
        LocalContent.Install(browser, ShotPicture, RecordingPart);
        browser.WebMessageReceived += Receive;
        var owner = view;
        browser.ProcessFailed += (_, e) =>
        {
            if (owner != view) return;
            if (e.ProcessFailedKind == CoreWebView2ProcessFailedKind.RenderProcessExited)
            { ready = false; browser.Reload(); }
            else if (e.ProcessFailedKind == CoreWebView2ProcessFailedKind.BrowserProcessExited) BeginInvoke(ReplacePage);
        };
#if DEBUG
        if (verify) await browser.AddScriptToExecuteOnDocumentCreatedAsync("window.silent=new AudioContext()"); // scripts sent later count as a click
#endif
        browser.Navigate(LocalContent.Start);
    }

    /// <summary>The whole browser died. Reminders and rules keep running while a new page is opened.</summary>
    private async void ReplacePage()
    {
        if (quitting || IsDisposed || replacing) return;
        replacing = true;
        pageMissing = false;
        try
        {
            foreach (int wait in new[] { 500, 2000, 5000, 15000 })
            {
                ready = false;
                pages.Clear();
                ClosePanel();
                var old = view; // a control whose browser died cannot be used again
                view = new() { Dock = DockStyle.Fill, AllowExternalDrop = false, DefaultBackgroundColor = BackColor };
                Controls.Remove(old);
                Controls.Add(view);
                old.Dispose();
                await Task.Delay(wait);
                if (quitting || IsDisposed) return;
                try
                {
                    await OpenPage();
                    for (int i = 0; i < 150 && !ready && !quitting; i++) await Task.Delay(100);
                    if (ready || quitting) return;
                }
                catch (Exception e) { System.Diagnostics.Debug.WriteLine(e); }
            }
            if (quitting || IsDisposed) return;
            pageMissing = true;
            Balloon(7000, "Deskori could not reopen its window", "Reminders and rules still run. Open Deskori from the tray to try again.", "home", ToolTipIcon.Warning);
        }
        finally { replacing = false; }
    }
    private bool pageMissing, replacing;

    private void ClosePanel()
    {
        var old = panel;
        panel = null;
        if (old == null) return;
        try { if (old.View.CoreWebView2 is { } dead) pages.Remove(dead); }
        catch (InvalidOperationException) { }
        old.Dispose();
    }

    private CoreWebView2Environment? environment;
    private TrayPanel? panel;
    private bool PanelOpen => panel is { Visible: true };

    private async void TogglePanel()
    {
        if (environment == null || picking) return;
        try
        {
            if (panel == null)
            {
                panel = new TrayPanel(BackColor, verify);
                panel.Popup();
                try { await panel.Start(environment, Receive, ClosePanel); }
                catch { ClosePanel(); throw; }
                return;
            }
            // Clicking the icon takes focus first, which has just closed an open panel.
            if (panel.Visible || Environment.TickCount64 - panel.HiddenAt < 250) { panel.Hide(); return; }
            panel.Popup();
            Push("displays", "refresh");
            nextAudio = nextSample = nextMedia = 0;
        }
        catch (Exception e) { Report(e); }
    }

    private void HideToTray()
    {
        Hide();
        // The visibility of this form gates sensor polling. Scheduling stays active.
    }

    protected override void OnVisibleChanged(EventArgs e)
    {
        base.OnVisibleChanged(e);
        view.Seen(Visible);
    }

    private string balloonPage = "alerts";
    /// <summary>A Windows banner that opens the matching page when clicked.</summary>
    private void Balloon(int time, string title, string body, string page, ToolTipIcon icon = ToolTipIcon.Info)
    {
        balloonPage = page;
        if (verify) return; // no banners while checking
        tray.ShowBalloonTip(time, title, body, icon);
    }

    private readonly Banners banners = new();
    private void Announce(Alert alert, string page = "alerts")
    {
        if (!verify && store.Current.Settings is { Quiet: false, Banners: true }) banners.Add(alert, page);
    }

    private void BannerStep(long time)
    {
        if (store.Current.Settings is not { Quiet: false, Banners: true }) { banners.Clear(); return; } // turned on meanwhile
        if (banners.Take(time) is not { } next) return;
        if (ready && Visible && ContainsFocus && WindowState != FormWindowState.Minimized) Push("banner", next.Alert);
        else Balloon(7000, next.Alert.Title, next.Alert.Body, next.Page);
    }

    private bool unsaved; // the page has an open form with edits
    private long askedAt; // zero once the page has answered

    /// <summary>The page asks, then quits by itself once the form is saved or discarded. False when there is no need, or a frozen page cannot answer.</summary>
    private bool AskBeforeQuit()
    {
        if (!unsaved || !ready || askedAt != 0 && Environment.TickCount64 - askedAt > 5000) return false;
        if (askedAt == 0) askedAt = Environment.TickCount64;
        Reply(view.CoreWebView2, new { type = "askClose", data = true }); // never the tray panel
        return true;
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
                Balloon(5000, "Deskori is in the tray", "Reminders stay active. Right-click the tray icon to quit.", "home");
                notifiedTray = true;
            }
            return;
        }
        bool leaving = quitting;
        quitting = false; // messages are not sent while quitting
        if (!verify && e.CloseReason == CloseReason.UserClosing && AskBeforeQuit())
        {
            e.Cancel = true;
            Reveal();
            return;
        }
        if (HoldForTape(e)) return;
        quitting = leaving;
        FlushStickies();
        // Windows can still cancel a shutdown after asking, so only save here and keep running.
        if (!verify) trends.Saver()();
        SaveUsage();
        if (clips.Dirty && !verify) try { clips.Save(); } catch (Exception error) { System.Diagnostics.Debug.WriteLine(error); }
        base.OnFormClosing(e);
    }

    protected override void OnFormClosed(FormClosedEventArgs e)
    {
        if (modeTrial != null) try { RevertMode(); } catch (InvalidOperationException) { }
        UndoBeforeQuit();
        EndStickies();
        store.Save();
        quitting = true;
        ready = false;
        tick.Stop();
        if (Power.Awake) Power.KeepAwake(false);
        if (hotkey) Integration.SetHotkey(Handle, false);
        SyncHotkeys([], []);
        WatchClipboard(false);
        EndCaptures();
        EndTape();
        notice?.Dispose();
        panel?.Dispose();
        tray.Visible = false;
        base.OnFormClosed(e);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            tick.Dispose();
            tray.ContextMenuStrip?.Dispose();
            tray.Dispose();
            if (!sampling) monitor?.Dispose();
            if (!recording) recorder?.Dispose();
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
        const int WmNcCalcSize = 0x83, WmNcHitTest = 0x84, WmDeviceChange = 0x219, WmHotkey = 0x312, WmDisplayChange = 0x7E, WmClipboard = 0x31D, WmTimeChange = 0x1E;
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
                if (picking) return; // Deskori would come up inside the picture
                Reveal();
                Push("navigate", "search");
                return;
            case WmHotkey:
                OnHotkey((int)message.WParam);
                return;
            case WmClipboard:
                // Apps often write several formats in a row. Read once they settle.
                nextClipTry = Environment.TickCount64 + 120;
                return;
            case WmDisplayChange:
                if (ready) Push("displays", "refresh");
                resumeDisplaysAt = Environment.TickCount64 + 4000; // a display that missed its brightness may be back
                break;
            case WmTimeChange:
                TimeZoneInfo.ClearCachedData(); // .NET otherwise keeps the old time zone until the app restarts
                break;
            case WmDeviceChange:
                refreshDevicesAt = Environment.TickCount64 + 1200;
                break;
        }
        base.WndProc(ref message);
    }
}
