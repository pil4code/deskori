using System.Globalization;
using System.Management;
using System.Runtime.InteropServices;
using Deskori.Core;
using Microsoft.Win32;

namespace Deskori.Windows;

internal record StartupApp(string Id, string Name, string Command, bool Enabled, bool Editable, string Source);
internal record CleanupItem(string Key, string Name, string Detail, long Bytes, int Files);
internal record InstalledApp(string Name, string Version, string Publisher, long Size, string Installed);
internal record DriveHealth(string Name, string Kind, string Health, long Size);

internal static class Care
{
    private const string Run = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string Run32 = @"Software\WOW6432Node\Microsoft\Windows\CurrentVersion\Run";
    private const string Approved = @"Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\";

    // Windows stores the switch in StartupApproved, so Task Manager shows the same state.
    private static bool Enabled(RegistryKey hive, string list, string name)
    {
        using var key = hive.OpenSubKey(Approved + list);
        return key?.GetValue(name) is not byte[] { Length: > 0 } flags || (flags[0] & 1) == 0;
    }

    public static StartupApp[] Startup()
    {
        List<StartupApp> items = [];
        void FromRun(RegistryKey hive, string path, string list, string scope, bool editable)
        {
            using var key = hive.OpenSubKey(path);
            foreach (var name in key?.GetValueNames() ?? [])
                if (name.Length > 0 && key!.GetValue(name) is string command && command.Length > 0)
                    items.Add(new($"{scope}|{list}|{name}", name, command, Enabled(hive, list, name), editable, editable ? "Your account" : "All users"));
        }
        void FromFolder(Environment.SpecialFolder place, RegistryKey hive, string scope, bool editable)
        {
            var folder = Environment.GetFolderPath(place);
            if (folder.Length == 0 || !Directory.Exists(folder)) return;
            foreach (var file in Directory.EnumerateFiles(folder))
            {
                var name = Path.GetFileName(file);
                if (name.Equals("desktop.ini", StringComparison.OrdinalIgnoreCase)) continue;
                items.Add(new($"{scope}|StartupFolder|{name}", Path.GetFileNameWithoutExtension(file), file,
                    Enabled(hive, "StartupFolder", name), editable, editable ? "Startup folder" : "All users"));
            }
        }
        FromRun(Registry.CurrentUser, Run, "Run", "user", true);
        FromRun(Registry.LocalMachine, Run, "Run", "pc", false);
        FromRun(Registry.LocalMachine, Run32, "Run32", "pc", false);
        FromFolder(Environment.SpecialFolder.Startup, Registry.CurrentUser, "user", true);
        FromFolder(Environment.SpecialFolder.CommonStartup, Registry.LocalMachine, "pc", false);
        return [.. items.OrderByDescending(x => x.Enabled).ThenBy(x => x.Name, StringComparer.CurrentCultureIgnoreCase)];
    }

    public static void SetStartup(string id, bool enable)
    {
        var item = Startup().SingleOrDefault(x => x.Id == id) ?? throw new InvalidOperationException("That startup app is no longer listed.");
        if (!item.Editable) throw new InvalidOperationException("This app starts for every user. Change it in Windows Startup settings.");
        var parts = id.Split('|', 3);
        using var key = Registry.CurrentUser.CreateSubKey(Approved + parts[1]);
        var value = new byte[12];
        value[0] = (byte)(enable ? 2 : 3);
        if (!enable) BitConverter.GetBytes(DateTime.UtcNow.ToFileTimeUtc()).CopyTo(value, 4);
        key.SetValue(parts[2], value, RegistryValueKind.Binary);
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct BinInfo { public int Size; public long Bytes, Items; }
    [DllImport("shell32.dll", CharSet = CharSet.Unicode)] private static extern int SHQueryRecycleBinW(string? root, ref BinInfo info);
    [DllImport("shell32.dll", CharSet = CharSet.Unicode)] private static extern int SHEmptyRecycleBinW(nint window, string? root, uint flags);

    private static readonly (string Key, string Name, string Detail, string Folder, int Days)[] Places =
    [
        ("temp", "Temporary files", "Left behind by apps, older than 2 days", "Temp", 2),
        ("crash", "Crash dumps", "Saved when apps crash, older than 7 days", "CrashDumps", 7),
        ("reports", "Error reports", "Windows problem reports, older than 7 days", @"Microsoft\Windows\WER", 7),
        ("shaders", "Graphics shader cache", "Rebuilt by games when needed, older than 30 days", "D3DSCache", 30)
    ];
    private static string Folder(string name) => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), name);

    public static CleanupItem[] Scan()
    {
        var items = Places.AsParallel().AsOrdered().Select(p =>
        {
            var usage = FileCare.Measure(Folder(p.Folder), DateTime.UtcNow.AddDays(-p.Days));
            return new CleanupItem(p.Key, p.Name, p.Detail, usage.Bytes, usage.Files);
        }).ToList();
        var bin = new BinInfo { Size = Marshal.SizeOf<BinInfo>() };
        if (SHQueryRecycleBinW(null, ref bin) == 0)
            items.Add(new("bin", "Recycle Bin", "Deleted files on every drive. Emptying cannot be undone.", bin.Bytes, (int)Math.Min(int.MaxValue, bin.Items)));
        return [.. items];
    }

    public static Cleaned Clean(string[] keys)
    {
        if (keys.Length == 0 || keys.Any(k => k != "bin" && !Places.Any(p => p.Key == k))) throw new ArgumentException("Choose what to clean.");
        long bytes = 0;
        int files = 0;
        bool binFailed = false;
        foreach (var place in Places.Where(p => keys.Contains(p.Key)))
        {
            var usage = FileCare.Clean(Folder(place.Folder), DateTime.UtcNow.AddDays(-place.Days));
            bytes += usage.Bytes;
            files += usage.Files;
        }
        if (keys.Contains("bin"))
        {
            var before = new BinInfo { Size = Marshal.SizeOf<BinInfo>() };
            if (SHQueryRecycleBinW(null, ref before) == 0 && before.Items > 0)
            {
                if (SHEmptyRecycleBinW(0, null, 7) != 0) binFailed = true;
                else
                {
                    bytes += before.Bytes;
                    files += (int)Math.Min(int.MaxValue, before.Items);
                }
            }
        }
        return new(bytes, files, binFailed);
    }

    public static InstalledApp[] Installed()
    {
        List<InstalledApp> items = [];
        const string list = @"Software\Microsoft\Windows\CurrentVersion\Uninstall";
        foreach (var (hive, path) in new[] { (Registry.LocalMachine, list), (Registry.LocalMachine, list.Replace(@"Software\", @"Software\WOW6432Node\")), (Registry.CurrentUser, list) })
        {
            using var root = hive.OpenSubKey(path);
            foreach (var child in root?.GetSubKeyNames() ?? [])
            {
                using var key = root!.OpenSubKey(child);
                if (key?.GetValue("DisplayName") is not string name || string.IsNullOrWhiteSpace(name) || key.GetValue("SystemComponent") is 1 ||
                    key.GetValue("ParentKeyName") is string) continue;
                string Text(string field) => (key.GetValue(field) as string ?? "").Trim();
                var date = DateTime.TryParseExact(Text("InstallDate"), "yyyyMMdd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var day) ? day.ToString("yyyy-MM-dd") : "";
                items.Add(new(name.Trim(), Text("DisplayVersion"), Text("Publisher"), key.GetValue("EstimatedSize") is int kb ? (uint)kb * 1024L : 0, date));
            }
        }
        return [.. items.DistinctBy(x => (x.Name, x.Version)).OrderBy(x => x.Name, StringComparer.CurrentCultureIgnoreCase)];
    }

    public static DriveHealth[] Health()
    {
        try
        {
            using var search = new ManagementObjectSearcher(@"root\Microsoft\Windows\Storage", "SELECT FriendlyName, MediaType, BusType, HealthStatus, Size FROM MSFT_PhysicalDisk");
            using var results = search.Get();
            return [.. results.Cast<ManagementObject>().Select(d =>
            {
                using (d)
                {
                    var bus = Convert.ToInt32(d["BusType"] ?? 0);
                    var media = Convert.ToInt32(d["MediaType"] ?? 0);
                    return new DriveHealth((d["FriendlyName"] as string ?? "Drive").Trim(),
                        bus == 17 ? "NVMe SSD" : bus == 7 ? "USB drive" : media == 4 ? "SSD" : media == 3 ? "Hard drive" : "Drive",
                        Convert.ToInt32(d["HealthStatus"] ?? 5) switch { 0 => "Healthy", 1 => "Warning", 2 => "Failing", _ => "Unknown" },
                        Convert.ToInt64(d["Size"] ?? 0));
                }
            })];
        }
        catch (Exception e) when (e is ManagementException or COMException or UnauthorizedAccessException) { return []; }
    }
}
