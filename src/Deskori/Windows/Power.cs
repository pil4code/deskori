using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Text;

namespace Deskori.Windows;

internal record PowerPlan(Guid Id, string Name, bool Current);

internal static class Power
{
    /// <summary>Percent left, or 101 while plugged in or without a battery.</summary>
    public static int BatteryLevel()
    {
        var power = System.Windows.Forms.SystemInformation.PowerStatus;
        return power.PowerLineStatus != System.Windows.Forms.PowerLineStatus.Offline || power.BatteryLifePercent is < 0 or > 1 ? 101 : (int)Math.Round(power.BatteryLifePercent * 100);
    }

    [DllImport("powrprof.dll")]
    private static extern uint PowerEnumerate(nint root, nint scheme, nint subgroup, int access, uint index, out Guid result, ref uint size);
    [DllImport("powrprof.dll")]
    private static extern uint PowerReadFriendlyName(nint root, ref Guid scheme, nint group, nint setting, [Out] byte[] value, ref uint size);
    [DllImport("powrprof.dll")]
    private static extern uint PowerGetActiveScheme(nint root, out nint guid);
    [DllImport("powrprof.dll")]
    private static extern uint PowerSetActiveScheme(nint root, ref Guid scheme);
    [DllImport("kernel32.dll")]
    private static extern nint LocalFree(nint memory);
    [DllImport("kernel32.dll")]
    private static extern uint SetThreadExecutionState(uint flags);

    [DllImport("powrprof.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.U1)]
    private static extern bool SetSuspendState([MarshalAs(UnmanagedType.U1)] bool hibernate, [MarshalAs(UnmanagedType.U1)] bool force, [MarshalAs(UnmanagedType.U1)] bool noWake);

    /// <summary>Returns after the PC wakes again, so never call it from the interface thread.</summary>
    public static void Sleep()
    {
        if (!SetSuspendState(false, false, false)) throw new InvalidOperationException("Windows could not put this PC to sleep.");
    }

    /// <summary>Without force, so an app with unsaved work can still stop it.</summary>
    public static void ShutDown()
    {
        using var process = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(
            Path.Combine(Environment.SystemDirectory, "shutdown.exe"), "/s /t 0") { UseShellExecute = false, CreateNoWindow = true });
        if (process?.WaitForExit(10000) == true && process.ExitCode != 0) throw new InvalidOperationException("Windows refused to shut down this PC.");
    }

    public static bool Awake { get; private set; }

    // The request is tied to this thread. Always call from the Windows message thread.
    public static void KeepAwake(bool enable)
    {
        if (SetThreadExecutionState(enable ? 0x80000003u : 0x80000000u) == 0)
            throw new InvalidOperationException("Windows could not change the sleep request.");
        Awake = enable;
    }

    public static Guid? Current()
    {
        if (PowerGetActiveScheme(0, out var address) != 0 || address == 0) return null;
        try { return Marshal.PtrToStructure<Guid>(address); }
        finally { LocalFree(address); }
    }

    public static PowerPlan[] Plans()
    {
        List<PowerPlan> plans = [];
        Guid? current = Current();
        for (uint i = 0; i < 128; i++)
        {
            uint size = 16;
            if (PowerEnumerate(0, 0, 0, 16, i, out var id, ref size) != 0) break;
            byte[] name = new byte[2048];
            size = (uint)name.Length;
            if (PowerReadFriendlyName(0, ref id, 0, 0, name, ref size) == 0)
                plans.Add(new(id, Encoding.Unicode.GetString(name, 0, (int)size).TrimEnd('\0'), id == current));
        }
        return [..plans];
    }

    public static void Choose(Guid id)
    {
        if (!Plans().Any(p => p.Id == id)) throw new InvalidOperationException("That power plan is no longer installed.");
        var error = PowerSetActiveScheme(0, ref id);
        if (error != 0) throw new Win32Exception((int)error);
    }
}
