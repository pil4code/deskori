#if DEBUG
using System.Diagnostics;
using System.Runtime.InteropServices;
using Deskori.Core;
using Deskori.Windows;

namespace Deskori;

internal sealed partial class MainWindow
{
    [DllImport("user32.dll")] private static extern uint GetGuiResources(nint process, uint kind);

    /// <summary>
    /// What Deskori costs while nobody uses it. Runs instead of the checks when DESKORI_IDLE holds a number of seconds for each state.
    /// Everything that ticks is on. The app in front is not looked at.
    /// </summary>
    private async Task MeasureIdle(int seconds, string file)
    {
        List<string> lines = [];
        var self = Process.GetCurrentProcess();
        (double Host, double Browser, long HostMemory, long BrowserMemory, long BrowserUse, int Handles, uint Gdi, uint User) Look()
        {
            self.Refresh();
            double cpu = 0;
            long memory = 0, use = 0;
            foreach (var part in environment!.GetProcessInfos())
                try { using var process = Process.GetProcessById(part.ProcessId); cpu += process.TotalProcessorTime.TotalMilliseconds; memory += process.PrivateMemorySize64; use += process.WorkingSet64; }
                catch (Exception e) when (e is ArgumentException or InvalidOperationException) { }
            return (self.TotalProcessorTime.TotalMilliseconds, cpu, self.PrivateMemorySize64, memory, use, self.HandleCount, GetGuiResources(self.Handle, 0), GetGuiResources(self.Handle, 1));
        }
        async Task State(string name)
        {
            await Task.Delay(4000);
            var before = Look();
            var watch = Stopwatch.StartNew();
            await Task.Delay(seconds * 1000);
            var after = Look();
            double time = watch.Elapsed.TotalMilliseconds;
            lines.Add($"{name}: host {(after.Host - before.Host) / time * 100:0.00}% of one core, browser {(after.Browser - before.Browser) / time * 100:0.00}%; private MB {after.HostMemory >> 20} + {after.BrowserMemory >> 20}, browser in RAM {after.BrowserUse >> 20}; handles {before.Handles} > {after.Handles}, GDI {before.Gdi} > {after.Gdi}, USER {before.User} > {after.User}");
            File.WriteAllLines(file, lines);
        }
        usageSource = _ => FrontApps.Read(false);
        var now = DateTimeOffset.Now;
        Commit(new Workspace
        {
            Rules = [new("app", "App", true, "app", "no-such-app", "quiet"), new("away", "Away", true, "away", "240", "quiet"), new("low", "Low", true, "battery", "5", "quiet")],
            Reminders = [.. Enumerable.Range(0, 50).Select(i => new Reminder(Workspace.Id(), "Sample " + i, now.AddDays(1 + i), "daily"))],
            Notes = [.. Enumerable.Range(0, 100).Select(i => new Note(Workspace.Id(), "Sample " + i, new string('a', 2000), false, now))],
            Clocks = new() { Timers = [new("t", "Sample", 80000, 80000, now.AddSeconds(80000))] }
        });
        Usage.SetBreaks(true, 180, true);
        await State("Overview open");
        HideToTray();
        await State("in the tray");
        for (int i = 0; i < 20; i++) await Record(Environment.TickCount64);
        await State("in the tray, after 20 history readings");
        lines.Add("the page knows it is hidden: " + await view.CoreWebView2.ExecuteScriptAsync("document.hidden"));
        async Task Opened(string name, Microsoft.Web.WebView2.Core.CoreWebView2 page, Action show)
        {
            await page.ExecuteScriptAsync("window.drawn=0;requestAnimationFrame(()=>requestAnimationFrame(()=>window.drawn=1))");
            var open = Stopwatch.StartNew();
            show();
            while (await page.ExecuteScriptAsync("window.drawn") != "1" && open.ElapsedMilliseconds < 10000) await Task.Delay(5);
            lines.Add($"{name} drawn {open.ElapsedMilliseconds} ms after opening");
        }
        await Opened("window", view.CoreWebView2, Reveal);
        TogglePanel();
        await Task.Delay(3000);
        panel!.Hide();
        HideToTray();
        await State("in the tray, with a panel that was used");
        await Opened("tray panel", panel.View.CoreWebView2, panel.Popup);
        panel.Hide();
        var many = Look();
        await Task.Run(() =>
        {
            for (int i = 0; i < 200; i++) { Audio.ForgetNames(); if (i < 20) Audio.Read(true); FrontApps.Read(false); FrontApps.Busy(); ProcessNames(); recorder!.Read(); recorder.Processes(); }
            GC.Collect(); GC.WaitForPendingFinalizers(); GC.Collect();
        });
        var later = Look();
        lines.Add($"200 readings: handles {many.Handles} > {later.Handles}, GDI {many.Gdi} > {later.Gdi}, USER {many.User} > {later.User}, private MB {many.HostMemory >> 20} > {later.HostMemory >> 20}");
        var write = Stopwatch.StartNew();
        for (int i = 0; i < 20; i++) Keep(store.Current.Notify("system", "Sample", "Sample", DateTimeOffset.Now));
        lines.Add($"one change: {write.Elapsed.TotalMilliseconds / 20:0.0} ms for a workspace of {new FileInfo(Path.Combine(directory, "workspace.json")).Length >> 10} KB");
        var step = Stopwatch.StartNew();
        for (int i = 0; i < 1000; i++) Step();
        lines.Add($"one tick in the tray: {step.Elapsed.TotalMilliseconds / 1000:0.000} ms");
        File.WriteAllLines(file, lines);
    }
}
#endif
