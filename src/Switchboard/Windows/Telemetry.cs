using System.Diagnostics;
using System.Management;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using Microsoft.Win32;

namespace Switchboard.Windows;

internal record Disk(string Root, string Name, long Total, long Free, string Format, string Type);
internal record Adapter(string Name, string Description, string Kind, long Speed, string[] Addresses,
    string[] Dns, string? Gateway, long Received, long Sent);
internal record HostInfo(string Computer, string Os, string Cpu, int Threads, string[] Gpus, Disk[] Disks, PowerPlan[] Plans);
internal record ResourceUse(string Name, int Instances, long Memory, double Cpu);
internal record Sample(DateTimeOffset At, double? Cpu, double? Gpu, long Ram, long Available, double Down,
    double Up, long Uptime, Adapter[] Adapters, Guid? Scheme, int? Battery, bool Plugged);

internal sealed class Telemetry : IDisposable
{
    [StructLayout(LayoutKind.Sequential)]
    private struct Memory
    {
        public uint Size, Load;
        public ulong Total, Available, TotalPageFile, AvailPageFile, TotalVirtual, AvailVirtual, Extended;
    }
    [DllImport("kernel32.dll")]
    private static extern bool GlobalMemoryStatusEx(ref Memory data);
    [DllImport("kernel32.dll")]
    private static extern bool GetSystemTimes(out long idle, out long kernel, out long user);
    private readonly GraphicsCounter gpu = new();
    private readonly Dictionary<string, (long Received, long Sent)> traffic = [];
    private long lastTotal, lastIdle, lastTime, lastProcesses;
    private Dictionary<int, double> lastCpu = [];

    public Telemetry()
    {
        CpuUsage();
        ReadAdapters(out _, out _);
    }

    private double? CpuUsage()
    {
        if (!GetSystemTimes(out long idle, out long kernel, out long user)) return null;
        long total = kernel + user, elapsed = total - lastTotal, rest = idle - lastIdle;
        bool valid = lastTotal != 0 && elapsed > 0;
        lastTotal = total;
        lastIdle = idle;
        return valid ? Math.Round(Math.Clamp((elapsed - rest) * 100d / elapsed, 0, 100), 1) : null;
    }

    private Adapter[] ReadAdapters(out double down, out double up)
    {
        var time = Environment.TickCount64;
        double seconds = Math.Max(0.1, (time - lastTime) / 1000d);
        lastTime = time;
        down = up = 0;
        List<Adapter> active = [];
        HashSet<string> ids = [];
        foreach (var adapter in NetworkInterface.GetAllNetworkInterfaces())
        {
            if (adapter.OperationalStatus != OperationalStatus.Up ||
                adapter.NetworkInterfaceType is NetworkInterfaceType.Loopback or NetworkInterfaceType.Tunnel) continue;
            try
            {
                var ip = adapter.GetIPProperties();
                var addresses = ip.UnicastAddresses.Where(x => x.Address.AddressFamily == AddressFamily.InterNetwork)
                    .Select(x => x.Address.ToString()).ToArray();
                var gateway = ip.GatewayAddresses.FirstOrDefault(x => x.Address.AddressFamily == AddressFamily.InterNetwork)?.Address.ToString();
                if (addresses.Length == 0 && ip.GatewayAddresses.Count == 0) continue;
                var counts = adapter.GetIPStatistics();
                long received = counts.BytesReceived, sent = counts.BytesSent;
                if (traffic.TryGetValue(adapter.Id, out var previous))
                {
                    down += Math.Max(0, received - previous.Received) / seconds;
                    up += Math.Max(0, sent - previous.Sent) / seconds;
                }
                traffic[adapter.Id] = (received, sent);
                ids.Add(adapter.Id);
                var kind = adapter.NetworkInterfaceType switch
                {
                    NetworkInterfaceType.Wireless80211 => "Wi-Fi",
                    NetworkInterfaceType.Ethernet or NetworkInterfaceType.GigabitEthernet => "Ethernet",
                    _ => adapter.NetworkInterfaceType.ToString()
                };
                active.Add(new(adapter.Name, adapter.Description, kind, Math.Max(0, adapter.Speed), addresses,
                    ip.DnsAddresses.Select(x => x.ToString()).ToArray(), gateway, received, sent));
            }
            catch (Exception e) when (e is NetworkInformationException or InvalidOperationException) { }
        }
        foreach (var key in traffic.Keys.Where(id => !ids.Contains(id)).ToArray()) traffic.Remove(key);
        return [..active.OrderByDescending(a => a.Gateway != null).ThenByDescending(a => a.Received)];
    }

    public Sample Read()
    {
        Memory memory = new() { Size = (uint)Marshal.SizeOf<Memory>() };
        GlobalMemoryStatusEx(ref memory);
        var adapters = ReadAdapters(out double down, out double up);
        var power = SystemInformation.PowerStatus;
        int? charge = power.BatteryChargeStatus is BatteryChargeStatus.NoSystemBattery or BatteryChargeStatus.Unknown ||
            power.BatteryLifePercent is < 0 or > 1 ? null : (int)Math.Round(power.BatteryLifePercent * 100);
        return new(DateTimeOffset.Now, CpuUsage(), gpu.Read(), (long)memory.Total, (long)memory.Available,
            Math.Round(down), Math.Round(up), Environment.TickCount64 / 1000, adapters, Power.Current(), charge,
            power.PowerLineStatus == PowerLineStatus.Online);
    }

    public ResourceUse[] Processes()
    {
        var time = Environment.TickCount64;
        double elapsed = (time - lastProcesses) * Environment.ProcessorCount;
        var current = new Dictionary<int, double>();
        var processes = new List<(string Name, long Ram, double Cpu)>();
        foreach (var process in Process.GetProcesses())
        using (process)
        {
            if (process.Id is 0 or 4) continue;
            try
            {
                double used = process.TotalProcessorTime.TotalMilliseconds;
                current[process.Id] = used;
                double percent = elapsed > 0 && lastCpu.TryGetValue(process.Id, out var previous)
                    ? Math.Clamp((used - previous) / elapsed * 100, 0, 100) : 0;
                processes.Add((process.ProcessName, process.WorkingSet64, percent));
            }
            catch (Exception e) when (e is System.ComponentModel.Win32Exception or InvalidOperationException or NotSupportedException) { }
        }
        lastCpu = current;
        lastProcesses = time;
        return [..processes.GroupBy(p => p.Name, StringComparer.OrdinalIgnoreCase)
            .Select(g => new ResourceUse(g.Key, g.Count(), g.Sum(p => p.Ram), Math.Round(g.Sum(p => p.Cpu), 1)))
            .OrderByDescending(x => x.Memory)];
    }

    public static Disk[] Drives()
    {
        List<Disk> disks = [];
        foreach (var drive in DriveInfo.GetDrives())
        {
            if (drive.DriveType is not (DriveType.Fixed or DriveType.Removable)) continue;
            try
            {
                if (!drive.IsReady || drive.TotalSize == 0) continue;
                var label = drive.VolumeLabel;
                disks.Add(new(drive.Name, string.IsNullOrWhiteSpace(label) ? "Local disk" : label,
                    drive.TotalSize, drive.AvailableFreeSpace, drive.DriveFormat, drive.DriveType.ToString()));
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        }
        return [..disks];
    }

    public static HostInfo Info()
    {
        var processor = Registry.GetValue(@"HKEY_LOCAL_MACHINE\HARDWARE\DESCRIPTION\System\CentralProcessor\0",
            "ProcessorNameString", null)?.ToString()?.Trim() ?? "Processor";
        var version = Environment.OSVersion.Version;
        var windows = version.Build >= 22000 ? "Windows 11" : "Windows 10";
        var build = Registry.GetValue(@"HKEY_LOCAL_MACHINE\SOFTWARE\Microsoft\Windows NT\CurrentVersion",
            "DisplayVersion", null)?.ToString() ?? version.Build.ToString();
        List<string> graphics = [];
        try
        {
            using var search = new ManagementObjectSearcher("SELECT Name FROM Win32_VideoController");
            search.Options.Timeout = TimeSpan.FromSeconds(4);
            using var entries = search.Get();
            foreach (var entry in entries)
            using (entry)
                if (entry["Name"] is string name) graphics.Add(name);
        }
        catch (Exception e) { Debug.WriteLine(e.Message); }
        return new(Environment.MachineName, windows + " · " + build, processor, Environment.ProcessorCount,
            [..graphics], Drives(), Power.Plans());
    }

    public void Dispose() => gpu.Dispose();
}

/// <summary>Report the busiest physical engine, summed across its processes.</summary>
internal sealed class GraphicsCounter : IDisposable
{
    [DllImport("pdh.dll")] private static extern uint PdhOpenQueryW(nint data, nuint user, out nint query);
    [DllImport("pdh.dll", CharSet = CharSet.Unicode)] private static extern uint PdhAddEnglishCounterW(
        nint query, string path, nuint user, out nint counter);
    [DllImport("pdh.dll")] private static extern uint PdhCollectQueryData(nint query);
    [DllImport("pdh.dll")] private static extern uint PdhGetFormattedCounterArrayW(
        nint counter, uint format, ref uint bytes, out uint count, nint data);
    [DllImport("pdh.dll")] private static extern uint PdhCloseQuery(nint query);
    [StructLayout(LayoutKind.Sequential)]
    private struct Reading { public nint Name; public uint Status; public double Value; }

    private nint query, counter;
    public GraphicsCounter()
    {
        if (PdhOpenQueryW(0, 0, out query) == 0 &&
            PdhAddEnglishCounterW(query, @"\GPU Engine(*)\Utilization Percentage", 0, out counter) == 0)
            PdhCollectQueryData(query);
    }

    public double? Read()
    {
        if (counter == 0 || PdhCollectQueryData(query) != 0) return null;
        uint size = 0;
        PdhGetFormattedCounterArrayW(counter, 0x200, ref size, out _, 0);
        if (size == 0 || size > 16 * 1024 * 1024) return null;
        var buffer = Marshal.AllocHGlobal((int)size);
        try
        {
            if (PdhGetFormattedCounterArrayW(counter, 0x200, ref size, out var count, buffer) != 0) return null;
            var engines = new Dictionary<string, double>();
            int stride = Marshal.SizeOf<Reading>();
            for (int i = 0; i < count && (long)(i + 1) * stride <= size; i++)
            {
                var item = Marshal.PtrToStructure<Reading>(buffer + i * stride);
                if (item.Status > 1 || !double.IsFinite(item.Value)) continue;
                var name = Marshal.PtrToStringUni(item.Name);
                if (name == null) continue;
                int start = name.IndexOf("luid_", StringComparison.OrdinalIgnoreCase);
                if (start < 0) continue;
                string engine = name[start..].Split('#')[0];
                engines[engine] = engines.GetValueOrDefault(engine) + item.Value;
            }
            return engines.Count == 0 ? null : Math.Round(Math.Clamp(engines.Values.Max(), 0, 100), 1);
        }
        finally { Marshal.FreeHGlobal(buffer); }
    }

    public void Dispose()
    {
        if (query != 0) PdhCloseQuery(query);
        counter = query = 0;
    }
}
