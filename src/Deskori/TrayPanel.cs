using System.Runtime.InteropServices;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;

namespace Deskori;

/// <summary>The small control center above the tray icon. Created on first use.</summary>
internal sealed class TrayPanel : Form
{
    public readonly WebView2 View = new() { Dock = DockStyle.Fill, AllowExternalDrop = false };
    public long HiddenAt { get; private set; }

    private readonly bool unseen;
    protected override bool ShowWithoutActivation => unseen;

    /// <param name="unseen">For checks on a PC someone is using: stays off every screen and never takes the focus.</param>
    public TrayPanel(Color surface, bool unseen)
    {
        this.unseen = unseen;
        AutoScaleMode = AutoScaleMode.None;
        FormBorderStyle = FormBorderStyle.None;
        StartPosition = FormStartPosition.Manual;
        ShowInTaskbar = false;
        TopMost = !unseen;
        BackColor = surface;
        View.DefaultBackgroundColor = surface;
        Controls.Add(View);
    }

    public async Task Start(CoreWebView2Environment environment, EventHandler<CoreWebView2WebMessageReceivedEventArgs> receive, Action failed)
    {
        await View.EnsureCoreWebView2Async(environment);
        LocalContent.Install(View.CoreWebView2);
        View.CoreWebView2.WebMessageReceived += receive;
        View.CoreWebView2.ProcessFailed += (_, e) =>
        {
            if (e.ProcessFailedKind is CoreWebView2ProcessFailedKind.RenderProcessExited or CoreWebView2ProcessFailedKind.BrowserProcessExited) BeginInvoke(failed);
        };
        View.CoreWebView2.Navigate(LocalContent.Panel);
    }

    private int wanted = 604;

    /// <summary>The page reports how tall its content is, so nothing is cut off while there is room.</summary>
    public void Fit(int height)
    {
        height = Math.Clamp(height, 240, 1000);
        if (height == wanted) return;
        wanted = height;
        Place();
    }

    private void Place()
    {
        var area = Screen.PrimaryScreen!.WorkingArea;
        float scale = DeviceDpi / 96f;
        int gap = (int)(12 * scale);
        Size = new(Math.Min((int)(384 * scale), area.Width), Math.Min((int)(wanted * scale), area.Height - 2 * gap));
        Location = unseen ? new(-20000, -20000) : new(area.Right - Width - gap, area.Bottom - Height - gap);
    }

    public void Popup()
    {
        Place();
        Show();
        if (unseen) return;
        Activate();
        View.Focus();
    }

    protected override void OnDeactivate(EventArgs e) { base.OnDeactivate(e); Hide(); }
    protected override void OnVisibleChanged(EventArgs e) { base.OnVisibleChanged(e); if (!Visible) HiddenAt = Environment.TickCount64; }
    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        if (e.CloseReason == CloseReason.UserClosing) { e.Cancel = true; Hide(); }
        base.OnFormClosing(e);
    }

    [DllImport("dwmapi.dll")] private static extern int DwmSetWindowAttribute(nint window, int attribute, ref int value, int size);
    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        int dark = 1, rounded = 2;
        DwmSetWindowAttribute(Handle, 20, ref dark, 4);
        DwmSetWindowAttribute(Handle, 33, ref rounded, 4);
    }
}
