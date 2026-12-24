using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Text;

namespace Switchboard.Windows;

internal record Hardware(string Id, string Name, string ClassName, string Group, string Maker,
    string Location, string Driver, uint? Problem);

internal static class Devices
{
    [StructLayout(LayoutKind.Sequential)]
    private struct DeviceInfo
    {
        public uint Size;
        public Guid ClassGuid;
        public uint DevInst;
        public nint Reserved;
    }
    [StructLayout(LayoutKind.Sequential)]
    private struct PropertyKey(Guid key, uint id)
    {
        public Guid Key = key;
        public uint Id = id;
    }

    [DllImport("setupapi.dll", SetLastError = true)]
    private static extern nint SetupDiGetClassDevsW(nint guid, nint enumerator, nint hwnd, uint flags);
    [DllImport("setupapi.dll", SetLastError = true)]
    private static extern bool SetupDiEnumDeviceInfo(nint set, uint index, ref DeviceInfo info);
    [DllImport("setupapi.dll", CharSet = CharSet.Unicode)]
    private static extern bool SetupDiGetDeviceInstanceIdW(nint set, ref DeviceInfo info, StringBuilder value, int size, out int used);
    [DllImport("setupapi.dll")]
    private static extern bool SetupDiGetDeviceRegistryPropertyW(nint set, ref DeviceInfo info, uint key,
        out uint type, [Out] byte[] value, int size, out int used);
    [DllImport("setupapi.dll")]
    private static extern bool SetupDiGetDevicePropertyW(nint set, ref DeviceInfo info, ref PropertyKey key,
        out uint type, [Out] byte[] value, int size, out int used, uint flags);
    [DllImport("setupapi.dll")]
    private static extern bool SetupDiDestroyDeviceInfoList(nint set);
    [DllImport("cfgmgr32.dll")]
    private static extern uint CM_Get_DevNode_Status(out uint status, out uint problem, uint devInst, uint flags);
    [DllImport("devmgr.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static extern void DeviceProperties_RunDLLW(nint owner, nint module, string command, int show);

    public static void Properties(nint owner, Hardware device)
    {
        if (device.Id.Contains('"') || device.Id.Contains('\0')) throw new ArgumentException("Invalid device.");
        DeviceProperties_RunDLLW(owner, 0, $"/DeviceId \"{device.Id}\"", 0);
    }

    private static string Group(string type) => type.ToLowerInvariant() switch
    {
        "audioendpoint" or "media" => "Audio",
        "bluetooth" => "Bluetooth",
        "camera" or "image" => "Cameras",
        "monitor" or "display" => "Displays",
        "keyboard" or "mouse" or "hidclass" => "Input",
        "diskdrive" or "cdrom" or "wpd" => "Storage",
        "net" => "Network",
        "printer" or "printqueue" => "Printers",
        "usb" or "usbdevice" => "USB",
        _ => "System"
    };

    public static Hardware[] Read()
    {
        var set = SetupDiGetClassDevsW(0, 0, 0, 0x02 | 0x04); // PRESENT | ALLCLASSES
        if (set == -1) throw new Win32Exception(Marshal.GetLastWin32Error());
        try
        {
            var items = new List<Hardware>();
            DeviceInfo info = new() { Size = (uint)Marshal.SizeOf<DeviceInfo>() };
            var buffer = new byte[4096];
            var id = new StringBuilder(512);
            var driverKey = new PropertyKey(new Guid("a8b865dd-2e3d-4094-ad97-e593a70c75d6"), 3);
            string Property(uint index) => SetupDiGetDeviceRegistryPropertyW(set, ref info, index, out _, buffer,
                buffer.Length, out int used) ? Encoding.Unicode.GetString(buffer, 0, used).TrimEnd('\0').Trim() : "";
            for (uint index = 0; SetupDiEnumDeviceInfo(set, index, ref info); ++index)
            {
                if (!SetupDiGetDeviceInstanceIdW(set, ref info, id.Clear(), id.Capacity, out _)) continue;
                string name = Property(12);
                if (name.Length == 0) name = Property(0);
                if (name.Length == 0) continue;
                string type = Property(7);
                var driver = SetupDiGetDevicePropertyW(set, ref info, ref driverKey, out _, buffer, buffer.Length,
                    out int used, 0) ? Encoding.Unicode.GetString(buffer, 0, used).TrimEnd('\0') : "";
                uint? issue = CM_Get_DevNode_Status(out _, out var problem, info.DevInst, 0) == 0 ? problem : null;
                items.Add(new(id.ToString(), name, type, Group(type), Property(11), Property(13), driver, issue));
            }
            return [..items.OrderByDescending(x => x.Problem > 0).ThenBy(x => x.Name, StringComparer.CurrentCultureIgnoreCase)];
        }
        finally { SetupDiDestroyDeviceInfoList(set); }
    }
}
