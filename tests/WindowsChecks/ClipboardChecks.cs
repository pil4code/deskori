using System.ComponentModel;
using System.Runtime.InteropServices;
using Deskori.Windows;

/// <summary>Real clipboard calls in a separate, invisible window station. It has its own clipboard, so the person's stays untouched.</summary>
static class ClipboardChecks
{
    [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)] private static extern nint CreateWindowStationW(string? name, uint flags, uint access, nint security);
    [DllImport("user32.dll", SetLastError = true)] private static extern bool SetProcessWindowStation(nint station);
    [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)] private static extern nint CreateDesktopW(string name, nint device, nint mode, uint flags, uint access, nint security);
    [DllImport("user32.dll", SetLastError = true)] private static extern bool SetThreadDesktop(nint desktop);
    [DllImport("user32.dll")] private static extern uint RegisterClipboardFormatW([MarshalAs(UnmanagedType.LPWStr)] string name);
    [DllImport("user32.dll")] private static extern bool IsClipboardFormatAvailable(uint format);

    [DllImport("kernel32.dll", SetLastError = true)] private static extern nint CreateThread(nint security, nuint stack, Entry start, nint data, uint flags, out uint id);
    [DllImport("kernel32.dll")] private static extern uint WaitForSingleObject(nint handle, uint time);
    [DllImport("ole32.dll")] private static extern int OleInitialize(nint reserved);
    private delegate uint Entry(nint data);

    public static void Run(Action<bool, string> check)
    {
        nint station = CreateWindowStationW(null, 0, 0x37F, 0);
        if (station == 0 || !SetProcessWindowStation(station)) throw new Win32Exception();
        Exception? problem = null;
        // A .NET thread already owns a hidden window, and then Windows no longer lets it change desktop.
        Entry start = _ =>
        {
            try
            {
                nint desktop = CreateDesktopW("checks", 0, 0, 0, 0x1FF, 0);
                if (desktop == 0 || !SetThreadDesktop(desktop)) throw new Win32Exception();
                if (OleInitialize(0) < 0) throw new Exception("OLE did not start.");
                Inside(check);
            }
            catch (Exception e) { problem = e; }
            return 0;
        };
        nint thread = CreateThread(0, 0, start, 0, 0, out _);
        if (thread == 0) throw new Win32Exception();
        WaitForSingleObject(thread, 30000);
        GC.KeepAlive(start);
        if (problem != null) throw new Exception(problem.Message, problem);
    }

    private static void Inside(Action<bool, string> check)
    {
        check(!Clipboard.ContainsText(), "the test clipboard starts empty, so it is not the real one");
        using var window = new Form();
        nint handle = window.Handle;
        var folder = Path.Combine(Path.GetTempPath(), "deskori-clipboard-" + Guid.NewGuid().ToString("N"));
        var history = new Clipboards(folder);
        bool Saved() => history.Capture(true, () => true)?.Result ?? throw new Exception("The clipboard was busy.");

        Clipboard.SetText("Ordinary text");
        check(Saved() && history.Items.Single().Text == "Ordinary text", "ordinary text goes into the history");
        const string secret = "Tst-ß👋-2468";
        uint number = PrivateClipboard.Set(handle, secret);
        check(Clipboard.GetText() == secret, "a password can be pasted, letter for letter");
        foreach (var mark in new[] { "ExcludeClipboardContentFromMonitorProcessing", "CanIncludeInClipboardHistory", "CanUploadToCloudClipboard" })
            check(IsClipboardFormatAvailable(RegisterClipboardFormatW(mark)) && Clipboard.GetDataObject()!.GetData(mark) is MemoryStream { Length: >= 4 } data && BitConverter.ToInt32(data.ToArray(), 0) == 0, mark + " is set to no");
        check(!Saved() && history.Items.Single().Text == "Ordinary text", "a password never enters the history");
        check(PrivateClipboard.Number == number, "pasting does not change which copy it is");
        check(PrivateClipboard.Clear(handle, number) && Clipboard.GetText() == "" && Clipboard.GetDataObject()?.GetFormats().Length is null or 0, "a password is cleared");

        number = PrivateClipboard.Set(handle, secret);
        Clipboard.SetText("Copied later");
        check(PrivateClipboard.Clear(handle, number) && Clipboard.GetText() == "Copied later", "something copied later is left alone");
        number = PrivateClipboard.Set(handle, secret);
        uint second = PrivateClipboard.Set(handle, secret + "2");
        check(number != second && PrivateClipboard.Clear(handle, number) && Clipboard.GetText() == secret + "2", "a newer password is left alone too");

        Clipboard.SetDataObject(PrivateClipboard.Mark(new DataObject(DataFormats.UnicodeText, "Marked")), true);
        check(Clipboard.GetText() == "Marked" && !Saved(), "marked text stays out of the history");
        var rows = Enumerable.Range(0, 21).Select(y => string.Concat(Enumerable.Range(0, 21).Select(x => (x * y + x) % 3 == 0 ? '1' : '0'))).ToArray();
        using (var picture = QrPicture.Draw(rows))
        {
            var data = new DataObject();
            data.SetImage(picture);
            Clipboard.SetDataObject(PrivateClipboard.Mark(data), true);
        }
        using (var pasted = Clipboard.GetImage()) check(pasted is { Width: > 900 } && pasted.Width == pasted.Height && !Saved(), "a marked picture can be pasted and stays out of the history");
        Clipboard.Clear();
        if (Directory.Exists(folder)) Directory.Delete(folder, true);
    }
}
