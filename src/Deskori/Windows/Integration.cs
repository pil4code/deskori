using System.Diagnostics;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using Microsoft.Win32;
using Deskori.Core;
using Shortcut = Deskori.Core.Shortcut;

namespace Deskori.Windows;

internal static class Integration
{
    // A renderer can only name entries in this list. It cannot provide URLs, arguments or scripts.
    private static readonly Dictionary<string, string> Settings = new()
    {
        ["sound"] = "sound", ["mixer"] = "apps-volume", ["bluetooth"] = "bluetooth",
        ["notification"] = "notifications", ["listener"] = "privacy-notifications",
        ["display"] = "display", ["night"] = "nightlight", ["camera"] = "camera",
        ["mouse"] = "mousetouchpad", ["storage"] = "storagesense", ["network"] = "network-status",
        ["wifi"] = "network-wifi", ["gaming"] = "gaming-gamemode", ["graphics"] = "display-advancedgraphics",
        ["capture"] = "gaming-gamedvr", ["power"] = "powersleep", ["updates"] = "windowsupdate",
        ["apps"] = "appsfeatures", ["startup"] = "startupapps", ["printers"] = "printers",
        ["focus"] = "quiethours", ["devices"] = "connecteddevices", ["system"] = "about"
    };

    private static void Shell(string file, string? arguments = null)
    {
        using var process = Process.Start(new ProcessStartInfo(file) { UseShellExecute = true, Arguments = arguments ?? "" });
    }

    public static void Open(string key)
    {
        if (Settings.TryGetValue(key, out var settings)) { Shell("ms-settings:" + settings); return; }
        string sys = Environment.SystemDirectory;
        switch (key)
        {
            case "manager": Shell(Path.Combine(sys, "mmc.exe"), "devmgmt.msc"); break;
            case "tasks": Shell(Path.Combine(sys, "Taskmgr.exe")); break;
            case "plans": Shell(Path.Combine(sys, "control.exe"), "powercfg.cpl"); break;
            case "files": Shell(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "explorer.exe"), "shell:MyComputerFolder"); break;
            case "legacySound": Shell(Path.Combine(sys, "control.exe"), "mmsys.cpl"); break;
            default: throw new ArgumentException("Unknown Windows tool.");
        }
    }

    public static void OpenDrive(string root)
    {
        if (root.Length != 3 || !char.IsAsciiLetter(root[0]) || root[1..] != @":\" ||
            !Telemetry.Drives().Any(x => x.Root == root))
            throw new InvalidOperationException("The selected drive is no longer available.");
        Shell(root);
    }

    private static string Explorer => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "explorer.exe");
    public static void OpenFolder(string path) => Shell(Explorer, $"\"{path}\"");
    public static void RevealFile(string path)
    {
        if (!File.Exists(path)) throw new InvalidOperationException("That file has moved or was deleted.");
        Shell(Explorer, $"/select,\"{path}\"");
    }
    public static void Recycle(string path)
    {
        if (!File.Exists(path)) throw new InvalidOperationException("That file has moved or was deleted.");
        Microsoft.VisualBasic.FileIO.FileSystem.DeleteFile(path, Microsoft.VisualBasic.FileIO.UIOption.OnlyErrorDialogs,
            Microsoft.VisualBasic.FileIO.RecycleOption.SendToRecycleBin, Microsoft.VisualBasic.FileIO.UICancelOption.ThrowException);
    }

    public static void TestSound() => System.Media.SystemSounds.Asterisk.Play();

    private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    public static bool LaunchAtLogin()
    {
        using var key = Registry.CurrentUser.OpenSubKey(RunKey);
        return (key?.GetValue("Deskori") as string) == $"\"{Environment.ProcessPath}\" --tray";
    }
    public static void LaunchAtLogin(bool enable)
    {
        using var key = Registry.CurrentUser.CreateSubKey(RunKey);
        if (enable) key.SetValue("Deskori", $"\"{Environment.ProcessPath}\" --tray");
        else if (LaunchAtLogin()) key.DeleteValue("Deskori", false);
    }

    [DllImport("user32.dll")] private static extern bool RegisterHotKey(nint window, int id, uint modifiers, uint key);
    [DllImport("user32.dll")] private static extern bool UnregisterHotKey(nint window, int id);
    public static bool Register(nint window, int id, uint modifiers, uint key) => RegisterHotKey(window, id, modifiers, key);
    public static void Unregister(nint window, int id) => UnregisterHotKey(window, id);
    public const int ShortcutId = 1279;
    public static void SetHotkey(nint window, bool enabled)
    {
        if (!enabled) UnregisterHotKey(window, ShortcutId);
        else if (!RegisterHotKey(window, ShortcutId, 0x4003, 0x20)) // Ctrl+Alt+Space, no repeat
            throw new InvalidOperationException("Ctrl + Alt + Space is already in use.");
    }

    public static Shortcut? Browse(IWin32Window owner)
    {
        using var picker = new OpenFileDialog
        {
            Title = "Choose a game or app", Filter = "Applications (*.exe)|*.exe",
            Multiselect = false, CheckFileExists = true, RestoreDirectory = true,
            DereferenceLinks = true
        };
        if (picker.ShowDialog(owner) != DialogResult.OK) return null;
        string path = Path.GetFullPath(picker.FileName);
        ValidateExecutable(path);
        string? icon = null;
        try
        {
            using var extracted = Icon.ExtractAssociatedIcon(path);
            if (extracted != null)
            {
                using var buffer = new MemoryStream();
                using var image = extracted.ToBitmap();
                image.Save(buffer, ImageFormat.Png);
                icon = "data:image/png;base64," + Convert.ToBase64String(buffer.ToArray());
            }
        }
        catch (Exception ex) { Debug.WriteLine(ex.Message); }
        return new(Workspace.Id(), Path.GetFileNameWithoutExtension(path), path, Icon: icon);
    }

    public static SteamEntry[] LocalGames()
    {
        var path = Registry.GetValue(@"HKEY_CURRENT_USER\Software\Valve\Steam", "SteamPath", null) as string
            ?? Registry.GetValue(@"HKEY_LOCAL_MACHINE\SOFTWARE\WOW6432Node\Valve\Steam", "InstallPath", null) as string;
        return string.IsNullOrEmpty(path) ? [] : SteamCatalog.Scan(path);
    }

    public static void ValidateExecutable(string path)
    {
        if (!Path.IsPathFullyQualified(path) || path.StartsWith(@"\\", StringComparison.Ordinal) ||
            !Path.GetExtension(path).Equals(".exe", StringComparison.OrdinalIgnoreCase) || !File.Exists(path) ||
            new DriveInfo(Path.GetPathRoot(path)!).DriveType == DriveType.Network)
            throw new InvalidOperationException("Choose an existing .exe on a local drive.");
    }

    public static void Launch(Shortcut item)
    {
        if (SteamCatalog.IsTarget(item.Target, out var appId))
        {
            Shell(SteamCatalog.Target(appId));
            return;
        }
        ValidateExecutable(item.Target);
        using var process = Process.Start(new ProcessStartInfo(item.Target)
        {
            UseShellExecute = true,
            WorkingDirectory = Path.GetDirectoryName(item.Target)
        });
    }
}
