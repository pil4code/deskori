using System.Runtime.InteropServices;

namespace Deskori.Windows;

internal static class Places
{
    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    private static extern int SHGetKnownFolderPath(in Guid id, uint flags, nint token, out nint path);

    /// <summary>Where Windows keeps downloads now, also when the person moved the folder. Null when it cannot tell.</summary>
    public static string? Downloads()
    {
        int failed = SHGetKnownFolderPath(new Guid("374DE290-123F-4565-9164-39C4925E467B"), 0x4000, 0, out nint text); // only look, never create
        try { return failed == 0 ? Marshal.PtrToStringUni(text) : null; }
        finally { Marshal.FreeCoTaskMem(text); }
    }
    public static string? Desktop() => Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory) is { Length: > 0 } path ? path : null;
}
