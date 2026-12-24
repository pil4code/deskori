using System.Reflection;
using Microsoft.Web.WebView2.Core;

namespace Deskori;

internal static class LocalContent
{
    public const string Start = "https://deskori.invalid/index.html";
    public const string Panel = Start + "#panel";
    private const string Policy = "default-src 'none'; script-src 'self'; style-src 'self' 'unsafe-inline'; " +
        "font-src 'self'; img-src 'self' data:; connect-src 'none'; frame-src 'none'; frame-ancestors 'none'; " +
        "base-uri 'none'; form-action 'none'; object-src 'none'";

    public static bool IsHome(string? location) => location is Start or Panel;

    /// <param name="pictures">Finds the capture behind /shots/kind/name, or null when the page may not have it.</param>
    public static void Install(CoreWebView2 web, Func<string, Task<(byte[] Data, string Kind)?>>? pictures = null)
    {
        var settings = web.Settings;
        settings.IsNonClientRegionSupportEnabled = true;
        settings.IsWebMessageEnabled = true;
        settings.AreHostObjectsAllowed = false;
        settings.AreDevToolsEnabled = false;
        settings.AreBrowserAcceleratorKeysEnabled = false;
        settings.AreDefaultContextMenusEnabled = false;
        settings.AreDefaultScriptDialogsEnabled = false;
        settings.IsZoomControlEnabled = false;
        settings.IsPinchZoomEnabled = false;
        settings.IsStatusBarEnabled = false;
        settings.IsGeneralAutofillEnabled = false;
        settings.IsPasswordAutosaveEnabled = false;
        web.NavigationStarting += (_, e) => e.Cancel = !IsHome(e.Uri);
        web.FrameNavigationStarting += (_, e) => e.Cancel = true;
        web.NewWindowRequested += (_, e) => e.Handled = true;
        web.PermissionRequested += (_, e) => e.State = CoreWebView2PermissionState.Deny;
        web.DownloadStarting += (_, e) => e.Cancel = true;
        web.AddWebResourceRequestedFilter("*", CoreWebView2WebResourceContext.All);
        web.WebResourceRequested += (_, e) =>
        {
            var uri = new Uri(e.Request.Uri);
            var key = "ui/" + uri.AbsolutePath.TrimStart('/');
            Stream? file = null;
            bool own = uri.Scheme == "https" && uri.Authority == "deskori.invalid" && e.Request.Method == "GET";
            if (own && pictures != null && uri.AbsolutePath.StartsWith("/shots/", StringComparison.Ordinal))
            {
                _ = Send(web, e, pictures(uri.AbsolutePath[7..]));
                return;
            }
            if (own)
                file = Assembly.GetExecutingAssembly().GetManifestResourceStream(key);
            var mime = Path.GetExtension(key) switch
            {
                ".html" => "text/html; charset=utf-8",
                ".js" => "text/javascript; charset=utf-8",
                ".css" => "text/css; charset=utf-8",
                ".woff2" => "font/woff2",
                ".svg" => "image/svg+xml",
                ".png" => "image/png",
                _ => "application/octet-stream"
            };
            e.Response = file == null ? web.Environment.CreateWebResourceResponse(null, 404, "Missing", "")
                : web.Environment.CreateWebResourceResponse(file, 200, "OK",
                    $"Content-Type: {mime}\r\nX-Content-Type-Options: nosniff\r\nCache-Control: no-store\r\nContent-Security-Policy: {Policy}");
        };
    }

    private static async Task Send(CoreWebView2 web, CoreWebView2WebResourceRequestedEventArgs e, Task<(byte[] Data, string Kind)?> reading)
    {
        var wait = e.GetDeferral();
        try
        {
            var found = await reading;
            e.Response = found is not { } picture ? web.Environment.CreateWebResourceResponse(null, 404, "Missing", "")
                : web.Environment.CreateWebResourceResponse(new MemoryStream(picture.Data), 200, "OK",
                    $"Content-Type: {picture.Kind}\r\nX-Content-Type-Options: nosniff\r\nCache-Control: no-store\r\nContent-Security-Policy: {Policy}");
            wait.Complete();
        }
        catch (Exception error) when (error is InvalidOperationException or System.Runtime.InteropServices.COMException) { System.Diagnostics.Debug.WriteLine(error); } // the page closed meanwhile
    }
}
