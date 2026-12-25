using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using Deskori.Core;

namespace Deskori.Windows;

/// <summary>Which app is in front, and whether someone is there. Never reads a window title. Not for the interface thread.</summary>
internal static class FrontApps
{
    private delegate bool WindowCallback(nint window, nint data);
    [DllImport("user32.dll")] private static extern bool EnumChildWindows(nint parent, WindowCallback callback, nint data);
    [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(nint window, out uint process);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int GetClassNameW(nint window, StringBuilder text, int size);
    [DllImport("kernel32.dll")] private static extern nint OpenProcess(uint access, bool inherit, uint id);
    [DllImport("kernel32.dll")] private static extern bool CloseHandle(nint handle);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] private static extern bool QueryFullProcessImageNameW(nint process, uint flags, StringBuilder path, ref int size);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] private static extern int GetApplicationUserModelId(nint process, ref int length, StringBuilder id);
    [DllImport("powrprof.dll")] private static extern uint CallNtPowerInformation(int level, nint input, uint inputSize, out uint output, uint outputSize);
    [DllImport("wtsapi32.dll", CharSet = CharSet.Unicode)] private static extern bool WTSQuerySessionInformationW(nint server, int session, int kind, out nint buffer, out int size);
    [DllImport("wtsapi32.dll")] private static extern void WTSFreeMemory(nint buffer);
    [DllImport("shell32.dll")] private static extern int SHQueryUserNotificationState(out int state);
    [ComImport, Guid("43826d1e-e718-42ee-bc55-a1e261c37bfe"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IItem
    {
        [PreserveSig] int BindToHandler(nint context, in Guid handler, in Guid type, out nint result);
        [PreserveSig] int GetParent(out nint parent);
        [PreserveSig] int GetDisplayName(int kind, out nint name);
    }
    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    private static extern int SHCreateItemFromParsingName(string path, nint context, in Guid type, [MarshalAs(UnmanagedType.Interface)] out IItem? item);

    /// <summary>Parts of Windows that cover the screen for a moment. Nobody "uses" them.</summary>
    private static readonly HashSet<string> Shell = new(StringComparer.OrdinalIgnoreCase)
    {
        "LockApp", "LogonUI", "SearchHost", "SearchApp", "StartMenuExperienceHost", "ShellExperienceHost", "ShellHost", "TextInputHost", "consent", "CredentialUIBroker", "PickerHost", "ScreenClippingHost", "dwm"
    };
    private static readonly Dictionary<(nint, uint), FrontApp?> Seen = [];
    /// <summary>Where icons of apps seen since the start are. Never saved, because a path can hold the person's name.</summary>
    private static readonly Dictionary<string, string> Places = new(StringComparer.OrdinalIgnoreCase);

    private static string Class(nint window)
    {
        var text = new StringBuilder(128);
        GetClassNameW(window, text, text.Capacity);
        return text.ToString();
    }

    /// <param name="app">False when only breaks are watched. Then the app in front is not looked at.</param>
    public static ScreenReading Read(bool app)
    {
        bool away = Away();
        return new(DateTimeOffset.Now, Environment.TickCount64, app && !away ? Describe(Integration.Foreground()) : null, Integration.SecondsAway(), Held(), away);
    }

    /// <summary>Something asks Windows to keep the screen on. While Deskori itself does that, nobody can tell.</summary>
    internal static bool Held() => !Power.Awake && !Recording.Lit && CallNtPowerInformation(16, 0, 0, out uint state, 4) == 0 && (state & 2) != 0;

    /// <summary>Locked, or this account is not the one on the screen.</summary>
    internal static bool Away()
    {
        if (!WTSQuerySessionInformationW(0, -1, 25, out nint buffer, out int size)) return false;
        try { return size >= 20 && Marshal.ReadInt32(buffer) == 1 && (Marshal.ReadInt32(buffer, 12) != 0 || Marshal.ReadInt32(buffer, 16) == 0); }
        finally { WTSFreeMemory(buffer); }
    }

    /// <summary>A full screen app, a game or a presentation is running, or Windows is holding messages back.</summary>
    public static bool Busy() => SHQueryUserNotificationState(out int state) == 0 && state != 5;

    internal static FrontApp? Describe(nint window)
    {
        if (window == 0) return null;
        GetWindowThreadProcessId(window, out uint process);
        if (process == 0) return null;
        lock (Seen)
        {
            if (Seen.TryGetValue((window, process), out var known)) return known;
            if (Seen.Count > 300) Seen.Clear();
            uint real = process;
            string kind = Class(window);
            if (kind == "ApplicationFrameWindow") // Store apps live inside a window of Windows itself
            {
                EnumChildWindows(window, (child, _) =>
                {
                    GetWindowThreadProcessId(child, out uint owner);
                    if (owner == process || Class(child) != "Windows.UI.Core.CoreWindow") return true;
                    real = owner;
                    return false;
                }, 0);
                if (real == process) return null; // still opening, so look again next time
            }
            return Seen[(window, process)] = Name(real, kind);
        }
    }

    private static FrontApp? Name(uint process, string kind)
    {
        string path = "", store = "";
        nint handle = OpenProcess(0x1000, false, process);
        if (handle != 0) try
        {
            var text = new StringBuilder(1024);
            int size = text.Capacity;
            if (QueryFullProcessImageNameW(handle, 0, text, ref size)) path = text.ToString();
            size = 256;
            var id = new StringBuilder(size);
            if (GetApplicationUserModelId(handle, ref size, id) == 0) store = id.ToString();
        }
        finally { CloseHandle(handle); }

        string exe = Path.GetFileNameWithoutExtension(path);
        if (exe.Length == 0) // more rights than Deskori. The list of programs still has its name.
            try { using var found = Process.GetProcessById((int)process); exe = found.ProcessName; }
            catch (Exception e) when (e is ArgumentException or InvalidOperationException or System.ComponentModel.Win32Exception) { return null; }
        if (exe.Length == 0 || Shell.Contains(exe) || path.EndsWith(".scr", StringComparison.OrdinalIgnoreCase)) return null;
        // The desktop, the taskbar and Alt + Tab belong to Explorer too.
        if (exe.Equals("explorer", StringComparison.OrdinalIgnoreCase))
        {
            if (kind is not ("CabinetWClass" or "ExploreWClass" or "OperationStatusWindow" or "#32770")) return null;
            return Remember(new("explorer", "File Explorer"), path);
        }
        if (store.Length > 0 && StoreName(store) is { } title) return Remember(new(store, title), @"shell:AppsFolder\" + store);
        if (path.Length == 0) return new(exe, exe, false);
        string name = "";
        try { name = FileVersionInfo.GetVersionInfo(path).FileDescription?.Trim() ?? ""; }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException) { }
        return Remember(new(exe, name.Length is 0 or > 80 || name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) ? exe : name), path);
    }
    private static FrontApp Remember(FrontApp app, string place)
    {
        lock (Places) Places[app.Exe + "|" + app.Name] = place;
        return app;
    }

    /// <summary>The name in the Start menu, for apps from the Store.</summary>
    internal static string? StoreName(string id) => StartMenu.OnShellThread(() =>
    {
        if (SHCreateItemFromParsingName(@"shell:AppsFolder\" + id, 0, typeof(IItem).GUID, out var item) != 0 || item == null) return null;
        try
        {
            if (item.GetDisplayName(0, out nint text) != 0) return null;
            try { return Marshal.PtrToStringUni(text) is { Length: > 0 } name ? name : null; }
            finally { Marshal.FreeCoTaskMem(text); }
        }
        finally { Marshal.ReleaseComObject(item); }
    }).GetAwaiter().GetResult();

    private static readonly System.Collections.Concurrent.ConcurrentDictionary<string, string> Icons = new();
    /// <summary>Icons of apps seen since the start, otherwise of the Start menu app with the same name.</summary>
    public static async Task<Dictionary<string, string?>> Pictures((string Id, string Name)[] wanted)
    {
        var missing = wanted.Where(w => !Icons.ContainsKey(w.Id)).ToArray();
        if (missing.Length > 0)
        {
            var menu = missing.Any(m => Place(m.Id) == null) ? await StartMenu.Read() : [];
            await StartMenu.OnShellThread(() =>
            {
                foreach (var (id, name) in missing)
                {
                    string? place = Place(id) ?? (menu.FirstOrDefault(a => a.Name.Equals(name, StringComparison.OrdinalIgnoreCase)) is { } found ? @"shell:AppsFolder\" + found.Id : null);
                    if (place != null && AppIcons.Draw(place) is { } picture) Icons[id] = picture;
                }
                return true;
            });
        }
        return wanted.DistinctBy(w => w.Id).ToDictionary(w => w.Id, w => Icons.GetValueOrDefault(w.Id));
    }
    private static string? Place(string id) { lock (Places) return Places.GetValueOrDefault(id); }
}
