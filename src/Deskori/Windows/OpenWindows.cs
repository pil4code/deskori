using System.Collections.Concurrent;
using System.Diagnostics;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Text;
using Deskori.Core;

namespace Deskori.Windows;

internal record WindowScreen(string Id, string Name, bool Primary, Area Bounds, Area Work);
/// <param name="Admin">Runs with more rights than Deskori, so Windows refuses every change.</param>
/// <param name="Bounds">What the eye sees, without the invisible border. For minimized windows: where it comes back.</param>
internal record OpenWindow(string Id, string App, string Name, string Title, string Icon, string Screen, string State, bool Top, bool Admin, Area Bounds);
/// <summary>Where a window was before an arrangement. The bounds include the invisible border.</summary>
internal record WindowSpot(nint Window, uint Process, string State, Area Bounds);

/// <summary>
/// Reads and moves the windows of other apps. Never call this on the interface thread.
/// Nothing here waits for another app without a limit: changes are posted, and titles come from Windows itself.
/// </summary>
internal static class OpenWindows
{
    [StructLayout(LayoutKind.Sequential)] private struct Rect { public int Left, Top, Right, Bottom; }
    [StructLayout(LayoutKind.Sequential)] private struct Placement { public int Length, Flags, Show, MinX, MinY, MaxX, MaxY; public Rect Normal; }
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct MonitorInfo
    {
        public int Size;
        public Rect Bounds, Work;
        public int Flags;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string Device;
    }
    private delegate bool WindowCallback(nint window, nint data);
    private delegate bool MonitorCallback(nint monitor, nint dc, nint area, nint data);

    [DllImport("user32.dll")] private static extern bool EnumWindows(WindowCallback callback, nint data);
    [DllImport("user32.dll")] private static extern bool EnumChildWindows(nint parent, WindowCallback callback, nint data);
    [DllImport("user32.dll")] private static extern bool EnumDisplayMonitors(nint dc, nint clip, MonitorCallback callback, nint data);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern bool GetMonitorInfoW(nint monitor, ref MonitorInfo info);
    [DllImport("user32.dll")] private static extern nint MonitorFromWindow(nint window, uint missing);
    [DllImport("user32.dll")] private static extern nint MonitorFromRect(in Rect area, uint missing);
    [DllImport("user32.dll")] private static extern bool IsWindow(nint window);
    [DllImport("user32.dll")] private static extern bool IsWindowVisible(nint window);
    [DllImport("user32.dll")] private static extern bool IsIconic(nint window);
    [DllImport("user32.dll")] private static extern bool IsZoomed(nint window);
    [DllImport("user32.dll")] private static extern nint GetShellWindow();
    [DllImport("user32.dll")] private static extern nint GetWindow(nint window, uint relation);
    [DllImport("user32.dll", EntryPoint = "GetWindowLongPtrW")] private static extern nint GetWindowLong(nint window, int index);
    [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(nint window, out uint process);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int InternalGetWindowText(nint window, StringBuilder text, int size); // never asks the app
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int GetClassNameW(nint window, StringBuilder text, int size);
    [DllImport("user32.dll")] private static extern bool GetWindowRect(nint window, out Rect area);
    [DllImport("user32.dll")] private static extern bool GetWindowPlacement(nint window, ref Placement value);
    [DllImport("user32.dll", SetLastError = true)] private static extern bool SetWindowPos(nint window, nint after, int x, int y, int width, int height, uint flags);
    [DllImport("user32.dll")] private static extern bool ShowWindowAsync(nint window, int show);
    [DllImport("user32.dll")] private static extern bool SetForegroundWindow(nint window);
    [DllImport("user32.dll")] private static extern nint SendMessageTimeoutW(nint window, uint message, nint wide, nint data, uint flags, uint time, out nint result);
    [DllImport("dwmapi.dll")] private static extern int DwmGetWindowAttribute(nint window, int attribute, out Rect value, int size);
    [DllImport("dwmapi.dll")] private static extern int DwmGetWindowAttribute(nint window, int attribute, out int value, int size);
    [DllImport("kernel32.dll", SetLastError = true)] private static extern nint OpenProcess(uint access, bool inherit, uint id);
    [DllImport("kernel32.dll")] private static extern bool CloseHandle(nint handle);
    [DllImport("kernel32.dll")] private static extern nint GetCurrentProcess();
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] private static extern bool QueryFullProcessImageNameW(nint process, uint flags, StringBuilder path, ref int size);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] private static extern int GetApplicationUserModelId(nint process, ref int length, StringBuilder id);
    [DllImport("advapi32.dll", SetLastError = true)] private static extern bool OpenProcessToken(nint process, uint access, out nint token);
    [DllImport("advapi32.dll", SetLastError = true)] private static extern bool GetTokenInformation(nint token, int kind, byte[]? value, int size, out int needed);
    [DllImport("advapi32.dll")] private static extern nint GetSidSubAuthorityCount(nint sid);
    [DllImport("advapi32.dll")] private static extern nint GetSidSubAuthority(nint sid, uint index);

    private const int Style = -16, ExStyle = -20, AccessDenied = 5;
    private const long ThickFrame = 0x40000, MaximizeBox = 0x10000, Tool = 0x80, AppWindow = 0x40000, NoActivate = 0x08000000, Topmost = 8, ClickThrough = 0x80020;
    private const uint NoSize = 1, NoMove = 2, NoOrder = 4, Quietly = 0x10 | 0x200 | 0x4000; // no activation, leave the owner, post instead of wait

    private static Area From(Rect r) => new(r.Left, r.Top, r.Right - r.Left, r.Bottom - r.Top);
    private static long Long(nint window, int index) => GetWindowLong(window, index);
    private static Area Raw(nint window) => GetWindowRect(window, out var r) ? From(r) : throw Gone();
    private static Area Frame(nint window) => DwmGetWindowAttribute(window, 9, out Rect r, 16) == 0 && r.Right > r.Left ? From(r) : Raw(window);
    private static InvalidOperationException Gone() => new("That window was closed.");
    private static string Read(Func<StringBuilder, int, int> source, int size)
    {
        var text = new StringBuilder(size);
        source(text, size);
        return text.ToString();
    }
    private static string Title(nint window)
    {
        var text = Read((b, n) => InternalGetWindowText(window, b, n), 260);
        return new string([.. text.Where(c => !char.IsControl(c))]).Trim();
    }
    private static string Class(nint window) => Read((b, n) => GetClassNameW(window, b, n), 128);

    /// <summary>When set, only these windows exist for Deskori. The real-app checks use it, so they can never touch anything else.</summary>
    internal static ConcurrentDictionary<nint, bool>? Only;

    // ---- Screens ----

    private static List<(nint Monitor, WindowScreen Screen)> Monitors()
    {
        List<(nint Monitor, MonitorInfo Info)> found = [];
        EnumDisplayMonitors(0, 0, (monitor, _, _, _) =>
        {
            var info = new MonitorInfo { Size = Marshal.SizeOf<MonitorInfo>() };
            if (GetMonitorInfoW(monitor, ref info)) found.Add((monitor, info));
            return true;
        }, 0);
        return [.. found.OrderBy(m => m.Info.Bounds.Left).ThenBy(m => m.Info.Bounds.Top)
            .Select((m, i) => (m.Monitor, new WindowScreen(m.Info.Device, $"Screen {i + 1}", (m.Info.Flags & 1) != 0, From(m.Info.Bounds), From(m.Info.Work))))];
    }
    public static WindowScreen[] Screens() => [.. Monitors().Select(m => m.Screen)];

    private static WindowScreen ScreenOf(nint window, List<(nint Monitor, WindowScreen Screen)> all)
    {
        // A minimized window is parked far outside every screen, so look at where it comes back.
        var monitor = IsIconic(window) ? MonitorFromRect(Normal(window), 2) : MonitorFromWindow(window, 2);
        return (all.FirstOrDefault(m => m.Monitor == monitor).Screen ?? all.FirstOrDefault(m => m.Screen.Primary).Screen ?? all.FirstOrDefault().Screen) ??
            throw new InvalidOperationException("No screen is connected.");
    }

    private static Rect Normal(nint window)
    {
        var place = new Placement { Length = Marshal.SizeOf<Placement>() };
        if (!GetWindowPlacement(window, ref place)) throw Gone();
        // Windows counts these from the usable part of the screen, not from its corner.
        var info = new MonitorInfo { Size = Marshal.SizeOf<MonitorInfo>() };
        var area = place.Normal;
        if ((Long(window, ExStyle) & Tool) == 0 && GetMonitorInfoW(MonitorFromRect(area, 2), ref info))
        {
            int x = info.Work.Left - info.Bounds.Left, y = info.Work.Top - info.Bounds.Top;
            area = new() { Left = area.Left + x, Right = area.Right + x, Top = area.Top + y, Bottom = area.Bottom + y };
        }
        return area;
    }

    // ---- The list ----

    private sealed record App(uint Process, string Key, string Name, string Icon, bool Admin);
    private static readonly ConcurrentDictionary<nint, App> Apps = new();
    private static readonly ConcurrentDictionary<string, string?> Icons = new();
    private static readonly int OwnLevel = Level(GetCurrentProcess()) ?? 0;

    /// <summary>The trust level of a process, or null when Windows does not even let us ask.</summary>
    private static int? Level(nint process)
    {
        if (!OpenProcessToken(process, 8, out var token)) return null;
        try
        {
            GetTokenInformation(token, 25, null, 0, out int size);
            if (size is < 16 or > 1024) return null;
            var data = new byte[size];
            var pin = GCHandle.Alloc(data, GCHandleType.Pinned); // the answer points into itself
            try
            {
                if (!GetTokenInformation(token, 25, data, size, out _)) return null;
                nint sid = Marshal.ReadIntPtr(pin.AddrOfPinnedObject());
                return Marshal.ReadInt32(GetSidSubAuthority(sid, (uint)Marshal.ReadByte(GetSidSubAuthorityCount(sid)) - 1));
            }
            finally { pin.Free(); }
        }
        finally { CloseHandle(token); }
    }

    private static App Describe(nint window, uint process, string title)
    {
        if (Apps.TryGetValue(window, out var known) && known.Process == process) return known;
        uint real = process;
        bool frame = Class(window) == "ApplicationFrameWindow"; // Store apps live inside a window of Windows itself
        if (frame) EnumChildWindows(window, (child, _) =>
        {
            GetWindowThreadProcessId(child, out uint owner);
            if (owner == process || Class(child) != "Windows.UI.Core.CoreWindow") return true;
            real = owner;
            return false;
        }, 0);

        string path = "", store = "";
        bool admin = false;
        nint handle = OpenProcess(0x1000, false, real);
        if (handle == 0) admin = Marshal.GetLastWin32Error() == AccessDenied;
        else try
        {
            var text = new StringBuilder(1024);
            int size = text.Capacity;
            if (QueryFullProcessImageNameW(handle, 0, text, ref size)) path = text.ToString();
            size = 256;
            var id = new StringBuilder(size);
            if (GetApplicationUserModelId(handle, ref size, id) == 0) store = id.ToString();
            admin = (Level(handle) ?? int.MaxValue) > OwnLevel;
        }
        finally { CloseHandle(handle); }

        string key = Path.GetFileNameWithoutExtension(path), name = "";
        if (path.Length > 0)
            try { name = FileVersionInfo.GetVersionInfo(path).FileDescription?.Trim() ?? ""; }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException) { }
        if (name.Length is 0 or > 80 || name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)) name = frame ? title : key;
        if (key.Length == 0) key = name = title;
        if (name.Length > 80) name = name[..80];
        var app = new App(process, key.Length > 200 ? key[..200] : key, name, store.Length > 0 ? @"shell:AppsFolder\" + store : path, admin);
        if (!frame || real != process) Apps[window] = app; // the inner window can still be on its way
        return app;
    }

    /// <summary>What a person would call an open window: on the taskbar, on this desktop, with a title.</summary>
    private static OpenWindow? Look(nint window, List<(nint, WindowScreen)> screens, bool own = false)
    {
        if (!IsWindowVisible(window) || window == GetShellWindow()) return null;
        if (Only?.ContainsKey(window) == false) return null;
        GetWindowThreadProcessId(window, out uint process);
        if (process == 0 || process == Environment.ProcessId && !own && Only == null) return null;
        long extra = Long(window, ExStyle);
        if ((extra & Tool) != 0 || (extra & AppWindow) == 0 && ((extra & NoActivate) != 0 || (extra & ClickThrough) == ClickThrough || GetWindow(window, 4) is var owner && owner != 0 && IsWindowVisible(owner))) return null;
        if (DwmGetWindowAttribute(window, 14, out int cloaked, 4) == 0 && cloaked != 0) return null; // on another desktop, or a sleeping Store app
        string title = Title(window);
        if (title.Length == 0 || Class(window) is "Progman" or "WorkerW" or "Shell_TrayWnd" or "Shell_SecondaryTrayWnd") return null;
        try
        {
            string state = IsIconic(window) ? "min" : IsZoomed(window) ? "max" : "normal";
            var bounds = state == "min" ? From(Normal(window)) : Frame(window);
            if (bounds.Width < 40 || bounds.Height < 24) return null;
            var app = Describe(window, process, title);
            return new(window.ToString(CultureInfo.InvariantCulture), app.Key, app.Name, title, app.Icon, ScreenOf(window, screens).Id, state, (extra & Topmost) != 0, app.Admin, bounds);
        }
        catch (InvalidOperationException) { return null; } // closed while looking
    }

    /// <summary>All windows, the most recently used first.</summary>
    public static OpenWindow[] Read()
    {
        var screens = Monitors();
        if (screens.Count == 0) return [];
        List<nint> handles = [];
        EnumWindows((window, _) => { handles.Add(window); return true; }, 0);
        foreach (var old in Apps.Keys.Except(handles)) Apps.TryRemove(old, out _);
        return [.. handles.Select(w => Look(w, screens)).OfType<OpenWindow>().Take(100)];
    }

    /// <summary>Small pictures for apps that were just listed. Other files are never read.</summary>
    public static Task<Dictionary<string, string?>> Pictures(string[] wanted)
    {
        var known = Apps.Values.Select(a => a.Icon).Where(i => i.Length > 0).ToHashSet();
        return StartMenu.OnShellThread(() => wanted.Where(known.Contains).Distinct().ToDictionary(i => i, i => Icons.GetOrAdd(i, AppIcons.Draw)));
    }

    /// <summary>Checks everything again, because the page may be a moment behind.</summary>
    private static (nint Window, OpenWindow Info) Target(string id, bool own = false)
    {
        if (!long.TryParse(id, NumberStyles.None, CultureInfo.InvariantCulture, out long number) || !IsWindow((nint)number)) throw Gone();
        nint window = (nint)number;
        var info = Look(window, Monitors(), own) ?? throw new InvalidOperationException(own ? "Click a window first, then use the shortcut." : "That window is no longer available.");
        if (info.Admin) throw new InvalidOperationException($"{info.Name} runs as administrator, so Windows does not let Deskori change its window.");
        if (SendMessageTimeoutW(window, 0, 0, 0, 2, 600, out _) == 0) // gives up at once when Windows already knows that it hangs
            throw new InvalidOperationException(IsWindow(window) ? $"{info.Name} is not responding. Try again when it does." : "That window was closed.");
        return (window, info);
    }

    // ---- Changes ----

    private static bool Wait(Func<bool> done, int time)
    {
        for (var clock = Stopwatch.StartNew(); clock.ElapsedMilliseconds < time; Thread.Sleep(10)) if (done()) return true;
        return done();
    }

    private static void Unfold(nint window)
    {
        for (int tries = 0; tries < 4; tries++)
        {
            if (!IsIconic(window) && !IsZoomed(window)) return;
            ShowWindowAsync(window, tries % 2 == 0 ? 4 : 9); // first without taking the focus
            Wait(() => !IsIconic(window) && !IsZoomed(window), 500);
        }
        if (IsIconic(window) || IsZoomed(window)) throw new InvalidOperationException("That window did not open again.");
    }

    private static void Post(nint window, nint after, Area to, uint flags)
    {
        if (SetWindowPos(window, after, to.X, to.Y, to.Width, to.Height, flags | Quietly)) return;
        throw Marshal.GetLastWin32Error() == AccessDenied ? new InvalidOperationException("That app runs as administrator, so Windows does not let Deskori change its window.") :
            IsWindow(window) ? new InvalidOperationException("Windows could not change that window.") : Gone();
    }

    /// <param name="work">Set when the goal is what the eye sees. Then the invisible border is added, and a window that insists on its size stays on the screen.</param>
    /// <param name="behind">Put the window right behind this one.</param>
    /// <returns>False when the app keeps its own size.</returns>
    private static bool Put(nint window, Area goal, Area? work = null, nint behind = 0)
    {
        bool sizes = (Long(window, Style) & ThickFrame) != 0;
        uint order = behind == 0 || behind == window || (Long(window, ExStyle) & Topmost) != 0 ? NoOrder : 0;
        Area Wanted(out Area raw, out Area frame)
        {
            raw = Raw(window);
            frame = work == null ? raw : Frame(window);
            var to = goal;
            if (!sizes) to = work == null ? goal with { Width = frame.Width, Height = frame.Height } :
                new(goal.X + (goal.Width - frame.Width) / 2, goal.Y + (goal.Height - frame.Height) / 2, frame.Width, frame.Height);
            return new(to.X + raw.X - frame.X, to.Y + raw.Y - frame.Y, to.Width + raw.Width - frame.Width, to.Height + raw.Height - frame.Height);
        }
        // On a screen with another scale the window first resizes itself and its border changes, so look again until it fits.
        for (int tries = 0; tries < 5; tries++)
        {
            var want = Wanted(out var before, out _);
            if (want == before && (tries > 0 || order == NoOrder)) break;
            Post(window, behind, want, order | (sizes ? 0 : NoSize));
            Wait(() => Raw(window) == want, 260);
            if (Raw(window) == want) Wait(() => Wanted(out _, out _) == want, 60);
            else if (tries > 0 && Raw(window) == before) break; // the app has its own idea
        }
        Wanted(out var last, out var seen);
        if (work != null)
        {
            // Wider or taller than its place: keep the title bar and as much as possible on the screen.
            int x = Math.Max(work.X, Math.Min(seen.X, work.Right - seen.Width)), y = Math.Max(work.Y, Math.Min(seen.Y, work.Bottom - seen.Height));
            if (x != seen.X || y != seen.Y) Post(window, 0, last with { X = last.X + x - seen.X, Y = last.Y + y - seen.Y }, NoSize | NoOrder);
        }
        return sizes && Math.Abs(seen.Width - goal.Width) < 40 && Math.Abs(seen.Height - goal.Height) < 40; // terminals round to whole letters
    }

    private static WindowScreen Choose(string screen, WindowScreen fallback)
    {
        var all = Screens();
        return screen == "" ? fallback : all.FirstOrDefault(s => s.Id == screen) ?? throw new InvalidOperationException("That screen is no longer connected.");
    }

    private static WindowSpot Spot(nint window)
    {
        GetWindowThreadProcessId(window, out uint process);
        string state = IsIconic(window) ? "min" : IsZoomed(window) ? "max" : "normal";
        return new(window, process, state, state == "normal" ? Raw(window) : From(Normal(window)));
    }

    /// <summary>Maximizing raises a window, sometimes without giving it the focus. So the app in front gets the focus back and stays above it.</summary>
    /// <param name="behind">Put it right behind this one instead of the app in front.</param>
    private static void Maximize(nint window, nint behind = 0)
    {
        nint front = Integration.Foreground(), above = behind != 0 ? behind : front;
        ShowWindowAsync(window, 3);
        Wait(() => IsZoomed(window), 700);
        if (front == window) return;
        if (front != 0) { Wait(() => Integration.Foreground() == window, 80); Integration.Foreground(front); }
        if (above == window || above == 0) return;
        // Windows kept on top are above it anyway, and going right behind one would keep this one on top too.
        if (((Long(window, ExStyle) | Long(above, ExStyle)) & Topmost) == 0 && SetWindowPos(window, above, 0, 0, 0, 0, NoMove | NoSize | Quietly))
            Wait(() => GetWindow(window, 3) == above, 100);
    }

    /// <param name="screen">Empty: the screen the window is on.</param>
    /// <returns>Where it was, and whether it took the size.</returns>
    public static (WindowSpot Before, bool Fits, string Name) Place(string id, string zone, string screen, nint behind = 0, bool own = false)
    {
        if (!WindowLayouts.Known(zone)) throw new ArgumentException("Choose a listed position.");
        var (window, info) = Target(id, own);
        var target = Choose(screen, ScreenOf(window, Monitors()));
        var before = Spot(window);
        bool grows = (Long(window, Style) & MaximizeBox) != 0;
        if (zone == "full" && grows && before.State == "max" && info.Screen == target.Id) return (before, true, info.Name);
        Unfold(window);
        var goal = WindowLayouts.Place(target.Work, zone == "full" && grows ? "center" : zone, Frame(window));
        bool fits;
        if (zone == "full" && grows)
        {
            if (ScreenOf(window, Monitors()).Id != target.Id) Put(window, goal, target.Work, behind);
            Maximize(window, behind);
            fits = IsZoomed(window);
        }
        else fits = Put(window, goal, target.Work, behind) || zone == "center";
        return (before, fits, info.Name);
    }

    public record Outcome(WindowSpot[] Before, string[] Kept, string[] Problems);

    /// <summary>Several windows at once. One that refuses does not stop the others.</summary>
    private static Outcome Each<T>(IReadOnlyList<T> items, Func<T, (WindowSpot? Before, string? Kept)> move)
    {
        var spots = new WindowSpot?[items.Count];
        ConcurrentBag<string> kept = [], problems = [];
        Parallel.For(0, items.Count, new ParallelOptions { MaxDegreeOfParallelism = 6 }, i =>
        {
            try
            {
                var (before, own) = move(items[i]);
                spots[i] = before;
                if (own != null) kept.Add(own);
            }
            catch (InvalidOperationException e) { problems.Add(e.Message); }
        });
        return new([.. spots.OfType<WindowSpot>()], [.. kept.Distinct()], [.. problems.Distinct()]);
    }

    public static Outcome Arrange(string[] ids, string way, string screen, nint behind)
    {
        ids = [.. ids.Distinct()];
        var target = Choose(screen, Screens().FirstOrDefault(s => s.Primary) ?? throw new InvalidOperationException("No screen is connected."));
        var parts = WindowLayouts.Arrange(target.Work, way, ids.Length);
        return Each([.. ids.Zip(parts)], pair =>
        {
            var (window, info) = Target(pair.First);
            var before = Spot(window);
            Unfold(window);
            return (before, Put(window, pair.Second, target.Work, behind) ? null : info.Name);
        });
    }

    private static void Apply(nint window, string state, Area bounds)
    {
        if (state == "min")
        {
            if (!IsIconic(window)) { ShowWindowAsync(window, 7); Wait(() => IsIconic(window), 500); }
            return;
        }
        var place = new Rect { Left = bounds.X, Top = bounds.Y, Right = bounds.Right, Bottom = bounds.Bottom };
        if (state == "max" && IsZoomed(window) && MonitorFromRect(place, 2) == MonitorFromWindow(window, 2)) return;
        Unfold(window);
        Put(window, bounds);
        if (state == "max") Maximize(window);
    }

    /// <summary>Several windows that maximize at the same moment each take one of the others for the window in use, so give the focus back at the end.</summary>
    private static void KeepFront(nint front, IEnumerable<nint> moved)
    {
        nint now = Integration.Foreground();
        if (now != front && moved.Contains(now)) Integration.Foreground(front);
    }

    public static Outcome Undo(WindowSpot[] spots)
    {
        nint front = Integration.Foreground();
        var result = Each(spots, spot =>
        {
            GetWindowThreadProcessId(spot.Window, out uint process);
            if (process != spot.Process) throw Gone(); // closed meanwhile
            var (window, _) = Target(spot.Window.ToString(CultureInfo.InvariantCulture), true);
            Apply(window, spot.State, spot.Bounds);
            return (null, null);
        });
        KeepFront(front, spots.Select(s => s.Window));
        return result;
    }

    // ---- Saved layouts ----

    public static SavedWindow[] Save()
    {
        var screens = Monitors();
        Dictionary<string, string> keys = screens.ToDictionary(s => s.Screen.Id, s => Displays.Key(s.Screen.Id));
        List<SavedWindow> found = [];
        foreach (var item in Read())
            try
            {
                nint window = (nint)long.Parse(item.Id, CultureInfo.InvariantCulture);
                var spot = Spot(window);
                var screen = ScreenOf(window, screens);
                found.Add(new(item.App, item.Name, item.Title, spot.State, spot.Bounds, screen.Work, keys[screen.Id]));
            }
            catch (InvalidOperationException) { } // closed meanwhile
        return [.. found];
    }

    /// <summary>Moves what is open. Never starts an app.</summary>
    /// <param name="behind">Deskori, which stays in front.</param>
    public static (Outcome Result, SavedWindow[] Missing) Restore(WindowLayout layout, nint behind)
    {
        nint front = Integration.Foreground();
        var open = Read();
        var screens = Screens();
        var main = screens.FirstOrDefault(s => s.Primary) ?? throw new InvalidOperationException("No screen is connected.");
        var keys = screens.Select(s => (Key: Displays.Key(s.Id), Screen: s)).DistinctBy(s => s.Key).ToDictionary(s => s.Key, s => s.Screen);
        var match = WindowLayouts.Match(layout.Windows, [.. open.Select(w => (w.App, w.Title))]);
        var pairs = layout.Windows.Select((saved, i) => (Saved: saved, At: match[i])).ToArray();
        var result = Each([.. pairs.Where(p => p.At >= 0)], pair =>
        {
            var (window, _) = Target(open[pair.At].Id);
            var before = Spot(window);
            var screen = keys.GetValueOrDefault(pair.Saved.Screen, main);
            Apply(window, pair.Saved.State, WindowLayouts.Map(pair.Saved.Bounds, pair.Saved.Work, screen.Work));
            return (before, null);
        });
        // Maximizing brings a window to the top, where it would hide the ones that were above it. Layouts are saved from top to bottom.
        if (pairs.Any(p => p.At >= 0 && p.Saved.State == "max"))
        {
            var moved = result.Before.Select(b => b.Window).ToHashSet();
            KeepFront(front, moved);
            // Each goes behind the one before it. Then the order is right even when one of them is slow to follow.
            // An app in use that is not part of the layout stays above it, except the desktop itself, which is below everything.
            bool stays = behind == 0 && front != 0 && !moved.Contains(front) && (Long(front, ExStyle) & Topmost) == 0 && Class(front) is not ("Progman" or "WorkerW");
            nint above = stays ? front : behind;
            foreach (var pair in pairs.Where(p => p.At >= 0 && p.Saved.State != "min"))
            {
                nint window = (nint)long.Parse(open[pair.At].Id, CultureInfo.InvariantCulture);
                if (!moved.Contains(window) || (Long(window, ExStyle) & Topmost) != 0) continue;
                if (SetWindowPos(window, above, 0, 0, 0, 0, NoMove | NoSize | Quietly)) Wait(() => GetWindow(window, 3) == above, 100);
                above = window;
            }
        }
        return (result, [.. pairs.Where(p => p.At < 0).Select(p => p.Saved)]);
    }

    // ---- One window ----

    public static void KeepOnTop(string id, bool on)
    {
        var (window, _) = Target(id);
        Post(window, on ? -1 : -2, new(0, 0, 0, 0), NoMove | NoSize);
        if (!Wait(() => (Long(window, ExStyle) & Topmost) != 0 == on, 600)) throw new InvalidOperationException("That app decides this for itself.");
    }

    public static void Minimize(string id)
    {
        var (window, _) = Target(id);
        ShowWindowAsync(window, 6);
        if (!Wait(() => IsIconic(window), 700)) throw new InvalidOperationException("That window cannot be minimized.");
    }

    public static void Front(string id)
    {
        var (window, _) = Target(id);
        if (IsIconic(window)) { ShowWindowAsync(window, 9); Wait(() => !IsIconic(window), 700); }
        SetForegroundWindow(window);
    }

    /// <summary>The window used last, not counting Deskori. Windows kept on top always come first in the list, so they only count when there is no other.</summary>
    public static string Last() => Read().Where(w => w.State != "min").OrderBy(w => w.Top).FirstOrDefault()?.Id ?? throw new InvalidOperationException("No other window is open.");
}
