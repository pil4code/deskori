using System.ComponentModel;
using System.Runtime.InteropServices;

namespace Deskori.Windows;

/// <summary>Copies passwords so that Deskori, Windows clipboard history, cloud sync and other clipboard managers skip them.</summary>
internal static class PrivateClipboard
{
    [DllImport("user32.dll", SetLastError = true)] private static extern bool OpenClipboard(nint window);
    [DllImport("user32.dll", SetLastError = true)] private static extern bool EmptyClipboard();
    [DllImport("user32.dll")] private static extern bool CloseClipboard();
    [DllImport("user32.dll", SetLastError = true)] private static extern nint SetClipboardData(uint format, nint memory);
    [DllImport("user32.dll")] private static extern nint GetClipboardOwner();
    [DllImport("user32.dll")] private static extern uint GetClipboardSequenceNumber();
    [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)] private static extern uint RegisterClipboardFormatW(string name);
    [DllImport("kernel32.dll", SetLastError = true)] private static extern nint GlobalAlloc(uint flags, nuint size);
    [DllImport("kernel32.dll")] private static extern nint GlobalFree(nint memory);
    [DllImport("kernel32.dll")] private static extern nint GlobalLock(nint memory);
    [DllImport("kernel32.dll")] private static extern bool GlobalUnlock(nint memory);

    /// <summary>Each one holds the number 0, which means no.</summary>
    private static readonly string[] Marks = ["ExcludeClipboardContentFromMonitorProcessing", "CanIncludeInClipboardHistory", "CanUploadToCloudClipboard"];

    /// <summary>Changes with every copy in any app.</summary>
    public static uint Number => GetClipboardSequenceNumber();

    private static void Put(uint format, byte[] bytes)
    {
        nint memory = format == 0 ? 0 : GlobalAlloc(2, (nuint)bytes.Length); // movable, as the clipboard wants it
        if (memory == 0) throw new Win32Exception();
        nint data = GlobalLock(memory);
        if (data == 0) { GlobalFree(memory); throw new Win32Exception(); }
        Marshal.Copy(bytes, 0, data, bytes.Length);
        GlobalUnlock(memory);
        // From here on Windows owns the memory, unless it refuses.
        if (SetClipboardData(format, memory) == 0) { int error = Marshal.GetLastWin32Error(); GlobalFree(memory); throw new Win32Exception(error); }
    }

    /// <summary>Returns the number that identifies this content, for <see cref="Clear"/>.</summary>
    public static uint Set(nint window, string text)
    {
        for (int i = 0; !OpenClipboard(window); i++)
        {
            if (i == 9) throw new InvalidOperationException("Another app is using the clipboard. Try again.");
            Thread.Sleep(20);
        }
        try
        {
            if (!EmptyClipboard()) throw new Win32Exception();
            try
            {
                // The marks come first, so the text is never there without them.
                foreach (var mark in Marks) Put(RegisterClipboardFormatW(mark), new byte[4]);
                Put(13, System.Text.Encoding.Unicode.GetBytes(text + '\0'));
            }
            catch { EmptyClipboard(); throw; }
        }
        catch (Win32Exception e) { throw new InvalidOperationException("Windows could not copy this. Try again.", e); }
        finally { CloseClipboard(); }
        return Number;
    }

    /// <summary>Empties the clipboard if it still holds that content. False when another app is using it, so try again.</summary>
    public static bool Clear(nint window, uint number)
    {
        if (Number != number) return true;
        if (!OpenClipboard(window)) return Number != number;
        // Checked again while no other app can change it.
        try { return Number != number || GetClipboardOwner() != window || EmptyClipboard(); }
        finally { CloseClipboard(); }
    }

    /// <summary>The same marks for content that is copied through Windows Forms.</summary>
    public static DataObject Mark(DataObject data)
    {
        foreach (var mark in Marks) data.SetData(mark, false, new MemoryStream(new byte[4]));
        return data;
    }
}
