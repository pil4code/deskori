using System.ComponentModel;
using System.Management;
using System.Runtime.InteropServices;

namespace Deskori.Windows;

internal record DisplayMode(int Width, int Height, int Hz);
internal record DisplayInfo(string Id, string Name, bool Primary, DisplayMode Current, DisplayMode[] Modes, int? Brightness);

/// <summary>Brightness uses DDC/CI for monitors and WMI for built-in panels.</summary>
internal static class Displays
{
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct Mode
    {
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string DeviceName;
        public short SpecVersion, DriverVersion, Size, DriverExtra;
        public int Fields, X, Y, Orientation, FixedOutput;
        public short Color, Duplex, YResolution, TTOption, Collate;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string FormName;
        public short LogPixels;
        public int BitsPerPel, Width, Height, Flags, Frequency, IcmMethod, IcmIntent, MediaType, DitherType, Reserved1, Reserved2, PanWidth, PanHeight;
    }
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct Adapter
    {
        public int Size;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string DeviceName;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string DeviceString;
        public int StateFlags;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string DeviceId;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string DeviceKey;
    }
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct Physical
    {
        public nint Handle;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string Description;
    }
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct MonitorInfo
    {
        public int Size, Left, Top, Right, Bottom, WorkLeft, WorkTop, WorkRight, WorkBottom, Flags;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string Device;
    }
    private delegate bool MonitorCallback(nint monitor, nint dc, nint area, nint data);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern bool EnumDisplayDevicesW(string? device, uint index, ref Adapter info, uint flags);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern bool EnumDisplaySettingsW(string device, int index, ref Mode mode);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int ChangeDisplaySettingsExW(string device, ref Mode mode, nint window, uint flags, nint param);
    [DllImport("user32.dll")] private static extern bool EnumDisplayMonitors(nint dc, nint clip, MonitorCallback callback, nint data);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern bool GetMonitorInfoW(nint monitor, ref MonitorInfo info);
    [DllImport("dxva2.dll")] private static extern bool GetNumberOfPhysicalMonitorsFromHMONITOR(nint monitor, out uint count);
    [DllImport("dxva2.dll")] private static extern bool GetPhysicalMonitorsFromHMONITOR(nint monitor, uint count, [Out] Physical[] list);
    [DllImport("dxva2.dll")] private static extern bool DestroyPhysicalMonitors(uint count, Physical[] list);
    [DllImport("dxva2.dll")] private static extern bool GetMonitorBrightness(nint monitor, out uint low, out uint now, out uint high);
    [DllImport("dxva2.dll")] private static extern bool SetMonitorBrightness(nint monitor, uint value);

    private static readonly object Gate = new();
    private static Mode NewMode() => new() { Size = (short)Marshal.SizeOf<Mode>() };

    private static Mode CurrentMode(string id)
    {
        var mode = NewMode();
        if (!EnumDisplaySettingsW(id, -1, ref mode)) throw new InvalidOperationException("That display is no longer connected.");
        return mode;
    }

    private static T OnMonitor<T>(string id, Func<nint, T> action, T missing)
    {
        nint found = 0;
        EnumDisplayMonitors(0, 0, (monitor, _, _, _) =>
        {
            var info = new MonitorInfo { Size = Marshal.SizeOf<MonitorInfo>() };
            if (GetMonitorInfoW(monitor, ref info) && info.Device == id) found = monitor;
            return found == 0;
        }, 0);
        if (found == 0 || !GetNumberOfPhysicalMonitorsFromHMONITOR(found, out var count) || count == 0) return missing;
        var list = new Physical[count];
        if (!GetPhysicalMonitorsFromHMONITOR(found, count, list)) return missing;
        try { return action(list[0].Handle); }
        finally { DestroyPhysicalMonitors(count, list); }
    }

    // "\\?\DISPLAY#GSM5B7F#5&abc#{guid}" and WMI's "DISPLAY\GSM5B7F\5&abc_0" name the same monitor.
    private static string Instance(string device)
    {
        var bits = device.Split('#');
        return bits.Length >= 3 ? $"DISPLAY\\{bits[1]}\\{bits[2]}" : "";
    }

    private static List<ManagementObject> Wmi(string query)
    {
        try
        {
            using var search = new ManagementObjectSearcher(@"root\wmi", query);
            using var results = search.Get();
            return [.. results.Cast<ManagementObject>()];
        }
        catch (Exception e) when (e is ManagementException or COMException or UnauthorizedAccessException) { return []; }
    }

    private static bool Matches(ManagementObject item, string instance) => instance.Length > 0 &&
        item["InstanceName"] is string name && name.StartsWith(instance, StringComparison.OrdinalIgnoreCase);

    /// <summary>Names the monitor itself. Windows can give "DISPLAY1" to another screen after a restart.</summary>
    public static string Key(string id) => InstanceFor(id) is { Length: > 0 } instance ? instance : id;

    private static string InstanceFor(string id)
    {
        var monitor = new Adapter { Size = Marshal.SizeOf<Adapter>() };
        return EnumDisplayDevicesW(id, 0, ref monitor, 1) ? Instance(monitor.DeviceId) : "";
    }

    private static readonly HashSet<string> Silent = []; // guarded by Gate

    private static int? Level(string id) => OnMonitor<int?>(id, h => GetMonitorBrightness(h, out var low, out var now, out var high) && high > low
        ? (int)Math.Round((now - low) * 100d / (high - low)) : null, null);

    public static DisplayInfo[] Read()
    {
        lock (Gate)
        {
            var names = Wmi("SELECT InstanceName, UserFriendlyName FROM WmiMonitorID");
            var panels = Wmi("SELECT InstanceName, CurrentBrightness FROM WmiMonitorBrightness");
            List<DisplayInfo> result = [];
            for (uint i = 0; ; i++)
            {
                var adapter = new Adapter { Size = Marshal.SizeOf<Adapter>() };
                if (!EnumDisplayDevicesW(null, i, ref adapter, 0)) break;
                if ((adapter.StateFlags & 1) == 0) continue; // not part of the desktop
                string id = adapter.DeviceName, instance = InstanceFor(id);
                var monitor = new Adapter { Size = Marshal.SizeOf<Adapter>() };
                string name = EnumDisplayDevicesW(id, 0, ref monitor, 0) ? monitor.DeviceString : adapter.DeviceString;
                if (names.FirstOrDefault(n => Matches(n, instance))?["UserFriendlyName"] is ushort[] letters)
                {
                    var friendly = new string([.. letters.TakeWhile(c => c != 0).Select(c => (char)c)]).Trim();
                    if (friendly.Length > 0) name = friendly;
                }
                var current = CurrentMode(id);
                HashSet<DisplayMode> modes = [];
                var mode = NewMode();
                for (int n = 0; EnumDisplaySettingsW(id, n, ref mode); n++)
                    if (mode.BitsPerPel == current.BitsPerPel && mode.Width >= 800 && mode.Height >= 600) modes.Add(new(mode.Width, mode.Height, mode.Frequency));
                modes.Add(new(current.Width, current.Height, current.Frequency));
                int? level = panels.FirstOrDefault(p => Matches(p, instance))?["CurrentBrightness"] is byte b ? b : null;
                level ??= Level(id);
                // A monitor stays silent for a moment after a command. Ask again, unless it did not answer last time either.
                string key = instance.Length > 0 ? instance : id;
                for (int tries = 0; level == null && tries < 5 && !Silent.Contains(key); tries++)
                {
                    Thread.Sleep(150);
                    level = Level(id);
                }
                if (level != null) Silent.Remove(key);
                else Silent.Add(key); // off, or without DDC/CI: do not wait for it every time
                result.Add(new(id, name, (adapter.StateFlags & 4) != 0, new(current.Width, current.Height, current.Frequency),
                    [.. modes.OrderByDescending(m => m.Width * m.Height).ThenByDescending(m => m.Width).ThenByDescending(m => m.Hz)], level));
            }
            foreach (var item in names.Concat(panels)) item.Dispose();
            return [.. result.OrderByDescending(d => d.Primary)];
        }
    }

    /// <summary>Sets a level and makes sure the monitor really followed. Slower, for changes nobody is watching.</summary>
    public static void EnsureBrightness(string id, int level, Func<bool>? cancelled = null)
    {
        for (int tries = 0; ; tries++)
        {
            if (cancelled?.Invoke() == true) return;
            SetBrightness(id, level, cancelled);
            int? now = null;
            for (int reads = 0; reads < 8 && now == null; reads++)
            {
                Thread.Sleep(150);
                lock (Gate) now = Level(id);
            }
            // Built-in panels are not read this way, and some monitors round to their own steps.
            if (now == null || Math.Abs(now.Value - level) <= 2 || cancelled?.Invoke() == true) return;
            if (tries < 3) continue;
            if (Math.Abs(now.Value - level) <= 10) return;
            throw new InvalidOperationException("This display did not follow the brightness change. Its picture mode may lock the level.");
        }
    }

    public static void SetBrightness(string id, int level, Func<bool>? cancelled = null)
    {
        if (level is < 0 or > 100) throw new ArgumentException("Choose a brightness from 0 to 100.");
        // Checked inside the lock, so a cancelled change can never follow the newer one.
        lock (Gate)
        {
            if (cancelled?.Invoke() == true) return;
            var instance = InstanceFor(id);
            foreach (var panel in Wmi("SELECT * FROM WmiMonitorBrightnessMethods"))
                using (panel)
                    if (Matches(panel, instance)) { panel.InvokeMethod("WmiSetBrightness", [0u, (byte)level]); return; }
        }
        // Monitors often ignore a command that follows another one too closely, so ask again before giving up.
        for (int wait = 60; ; wait *= 2)
        {
            lock (Gate)
            {
                if (cancelled?.Invoke() == true) return;
                if (OnMonitor(id, h => GetMonitorBrightness(h, out var low, out _, out var high) && high > low &&
                        SetMonitorBrightness(h, low + (uint)Math.Round((high - low) * level / 100d)), false)) return;
            }
            if (wait > 480) throw new InvalidOperationException("This display does not accept brightness changes. Check that DDC/CI is on in its menu.");
            Thread.Sleep(wait);
        }
    }

    /// <summary>Unsaved changes are undone by Windows itself after a restart.</summary>
    public static void SetMode(string id, DisplayMode wanted, bool save)
    {
        lock (Gate)
        {
            var mode = CurrentMode(id);
            mode.Width = wanted.Width;
            mode.Height = wanted.Height;
            mode.Frequency = wanted.Hz;
            mode.Fields = 0x80000 | 0x100000 | 0x400000; // width, height, frequency
            const uint update = 1, test = 2;
            if (ChangeDisplaySettingsExW(id, ref mode, 0, test, 0) != 0) throw new InvalidOperationException("This display does not support that mode.");
            int result = ChangeDisplaySettingsExW(id, ref mode, 0, save ? update : 0, 0);
            if (result != 0) throw new InvalidOperationException(result == 1 ? "Windows needs a restart to use that mode." : "Windows could not change the display mode.");
        }
    }
}
