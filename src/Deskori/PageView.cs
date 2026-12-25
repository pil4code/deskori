using System.Runtime.InteropServices;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;

namespace Deskori;

/// <summary>A page that rests while nobody can see it. Its scripts, messages and sounds go on.</summary>
internal sealed class PageView : WebView2
{
    /// <summary>
    /// Call when the window around it was shown or hidden, and when its page has loaded.
    /// Windows Forms does not tell a control that its window was hidden, so without this the browser goes on drawing in the tray.
    /// </summary>
    public void Seen(bool seen)
    {
        if (IsDisposed) return;
        try
        {
            if (!seen && !Visible) OnVisibleChanged(EventArgs.Empty);
            if (CoreWebView2 is { } page) page.MemoryUsageTargetLevel = seen ? CoreWebView2MemoryUsageTargetLevel.Normal : CoreWebView2MemoryUsageTargetLevel.Low;
        }
        catch (Exception e) when (e is InvalidOperationException or COMException or NotImplementedException) { System.Diagnostics.Debug.WriteLine(e.Message); } // its browser is gone, or older
    }
}
