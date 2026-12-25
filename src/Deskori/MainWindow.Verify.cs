#if DEBUG
using System.Text.Json;
using Microsoft.Web.WebView2.Core;
using Deskori.Core;

namespace Deskori;

internal sealed partial class MainWindow
{
    [System.Runtime.InteropServices.DllImport("user32.dll")] private static extern nint SendMessageW(nint window, int message, nint wide, nint data);

    // This path is compiled out of the release binary. The test only uses our own WebView,
    // a separate data folder, and read-only Windows queries.
    private async Task VerifyAsync()
    {
        string output = Environment.GetEnvironmentVariable("DESKORI_CHECKS") ?? directory;
        Directory.CreateDirectory(output);
        if (int.TryParse(Environment.GetEnvironmentVariable("DESKORI_IDLE"), out int idle))
        {
            for (int i = 0; i < 100 && !ready; i++) await Task.Delay(100);
            await MeasureIdle(idle, Path.Combine(output, "idle.txt"));
            Quit();
            return;
        }
        var browser = view.CoreWebView2;
        async Task<string> Js(string js) => await browser.ExecuteScriptAsync(js);
        async Task WaitFor(string js)
        {
            for (var i = 0; i < 150; i++)
            {
                if (await Js($"Boolean({js})") == "true") return;
                await Task.Delay(100);
            }
            throw new Exception("Timed out waiting for " + js + ". Title: " + await Js("document.title") +
                ". Resource names: " + string.Join(", ", GetType().Assembly.GetManifestResourceNames()));
        }
        var stats = new List<string>();
        async Task Capture(string key)
        {
            await Task.Delay(430);
            await using var stream = File.Create(Path.Combine(output, key + ".png"));
            await browser.CapturePreviewAsync(CoreWebView2CapturePreviewImageFormat.Png, stream);
            var dimensions = await Js("""
                (()=> {
                  const content=document.querySelector('.content'), main=document.querySelector('main')
                  return {page:document.querySelector('h1')?.textContent,
                    width:innerWidth,height:innerHeight,
                    scroll:main.scrollHeight-main.clientHeight,
                    clip:main.scrollWidth-main.clientWidth,
                    nav:document.querySelector('nav').scrollHeight-document.querySelector('nav').clientHeight}
                })()
                """);
            stats.Add(key + " " + dimensions);
            File.WriteAllLines(Path.Combine(output, "checks.txt"), stats);
        }
        void Check(bool success, string message)
        {
            if (!success) throw new Exception(message);
            stats.Add("PASS " + message);
        }
        Task<object?> Api(string name, object value) => Dispatch(name, JsonSerializer.SerializeToElement(value, Workspace.Json));
        await WaitFor("document.querySelector('main .metrics')");
        await WaitFor("window.silent.state==='running'");
        Check(true, "sounds may start without a click");
        await Js("window.silent.close(),0");
        Commit(new Workspace());
        await WaitFor("document.querySelector('.endpoint') || document.querySelector('.noDevice') || document.querySelector('.errorText')");
        await WaitFor("document.querySelector('.metricChart svg')");
        await Task.Delay(1800);
        await Capture("home");
        foreach (var (target, key) in new (string, string)[] {
            ("Sound","sound"), ("Displays","displays"), ("PC care","care"), ("Automation","automation"), ("Clipboard","clipboard"), ("Tools","tools"), ("Devices","devices"), ("Performance","performance"),
            ("Network & storage","network"), ("Game hub","gaming"), ("Reminders","reminders"),
            ("Focus timer","focus"), ("Notes","notes"), ("Notifications","alerts"), ("Settings","settings")
        })
        {
            await Js($"document.querySelector('.navLink[aria-label=\"{target}\"]').click()");
            await WaitFor($"document.querySelector('.{key}Page')");
            if (key == "devices") await WaitFor("document.querySelector('.deviceRow')");
            if (key == "performance") await WaitFor("document.querySelector('.processRow')");
            if (key == "network") await WaitFor("document.querySelector('.drive')");
            if (key == "displays") await WaitFor("document.querySelector('.modeFields')");
            if (key == "care") await WaitFor("document.querySelector('.listRow')");
            if (key == "tools") await WaitFor("document.querySelector('.appGrid')");
            if (key == "sound") await Task.Delay(1150);
            await Capture(key);
        }
        await Js("document.querySelector('.navLink[aria-label=\"Overview\"]').click()");
        await WaitFor("document.querySelector('.homePage')");
        await Capture("warm");
        await Js("document.querySelector('.navRow:has([data-page=\"tasks\"]) .navStar').click()");
        await WaitFor("document.querySelector('[data-favorite] [data-page=\"tasks\"]')");
        for (int i = 0; i < 20 && store.Current.Settings.Favorites is not ["tasks"]; i++) await Task.Delay(50);
        Check(store.Current.Settings.Favorites is ["tasks"], "a page pinned in the sidebar is saved");
        await Capture("favorites");
        await Js("document.querySelector('[data-favorite] .navStar').click()");
        await WaitFor("!document.querySelector('[data-favorite]')");
        await Js("document.querySelector('.plus').click()");
        await WaitFor("document.querySelector('dialog[open]')");
        await Capture("dialog");
        await Js("document.querySelector('dialog .iconButton').click()");
        await WaitFor("!document.querySelector('dialog')");
        Size = new Size((int)(920 * DeviceDpi / 96d), (int)(660 * DeviceDpi / 96d));
        await Capture("compact");
        var now = DateTimeOffset.Now;
        Commit(new Workspace
        {
            Reminders = [new(Workspace.Id(), "Review weekly goals", now.AddMinutes(25), "none")],
            Settings = new(Theme: "light")
        });
        await Capture("light");
        Commit(new Workspace());
        stats.Add("PASS all pages, local web resources, live data, dialog, compact and light modes");
        await Api("note.save", new { title = "Sample", body = "Multiline\nnote", pinned = true });
        Check(new LocalStore(directory).Current.Notes.Single().Pinned, "native note save/reload");
        await Api("timer", new { action = "start", mode = "focus", minutes = 1 });
        await Api("timer", new { action = "pause" });
        Check(store.Current.Clock is { End: null, Remaining: > 0 }, "native focus pause");
        await Api("timer", new { action = "resume" });
        Check(store.Current.Clock?.End > DateTimeOffset.Now, "native focus resume");
        await Api("timer", new { action = "stop" });
        await Api("preset.save", new { name = "Test only", color = "aqua", quiet = true });
        await Api("preset.activate", new { id = store.Current.Presets[0].Id });
        Check(store.Current.Active != null && store.Current.Settings.Quiet, "quiet-only profile applied");
        await Api("preset.restore", new { });
        Check(store.Current.Active == null && !store.Current.Settings.Quiet, "profile rollback");
        await Api("reminder.save", new { title = "Wake", repeat = "none", due = DateTimeOffset.Now.AddSeconds(1.2) });
        string alarm = store.Current.Reminders.Single().Id;
        await Api("window", new { action = "tray" });
        Check(!Visible, "hide to tray");
        await WaitFor("document.hidden");
        await Js("(window.silent=new AudioContext()).resume(),0");
        await WaitFor("window.silent.state==='running'");
        await Js("window.silent.close(),0");
        Check(view.CoreWebView2.MemoryUsageTargetLevel == CoreWebView2MemoryUsageTargetLevel.Low, "in the tray the page rests, and sounds still play");
        for (int i = 0; i < 40 && store.Current.Alerts.Length == 0; i++) await Task.Delay(100);
        Check(store.Current.Alerts.Single().Related == alarm, "hidden window reminder delivery");
        await Api("reminder.snooze", new { id = alarm, minutes = 10 });
        Check(new LocalStore(directory).Current.Reminders.Single().SnoozeUntil > DateTimeOffset.Now, "persist snoozed reminders");
        await Api("reminder.done", new { id = alarm });
        Check(store.Current.Reminders.Single().Done, "complete reminder");
        Show();
        await WaitFor("document.querySelector('.emptyUpcoming')");
        await WaitFor("!document.hidden");
        Check(Visible && view.CoreWebView2.MemoryUsageTargetLevel == CoreWebView2MemoryUsageTargetLevel.Normal, "reopen after tray");
        var consent = await Api("inbox.read", new { });
        Check(consent is Windows.InboxResult { Status: "ask" or "portable", Items.Length: 0 }, "no Windows inbox reads before consent");
        Commit(new Workspace());
        await Api("rule.save", new { name = "Notice", enabled = true, when = "app", value = "example", @do = "quiet", target = "", undo = true });
        var rule = store.Current.Rules.Single();
        await RunRule(rule);
        Check(store.Current.Settings.Quiet && store.Current.Alerts[0].Kind == "automation", "automation rule applied");
        await Api("rule.save", new { name = "Second", enabled = true, when = "app", value = "other", @do = "quiet", target = "", undo = true });
        await RunRule(store.Current.Rules[1]);
        Check(new LocalStore(directory).Current.Holds.Length == 2, "active rules survive a restart");
        UndoRule(store.Current.Holds[0]);
        Check(store.Current.Settings.Quiet, "quiet mode stays while another rule needs it");
        UndoRule(store.Current.Holds[0]);
        Check(!store.Current.Settings.Quiet, "automation rule undone");
        var network = JsonSerializer.SerializeToElement(await Dispatch("net.check", JsonSerializer.SerializeToElement(new { })), Workspace.Json);
        Check(network.GetProperty("verdict").GetProperty("state").GetString() is "good" or "warn" or "bad", "the connection check finishes: " + network.GetProperty("verdict").GetProperty("title").GetString());

        // Being away and the battery are simulated, everything after that is real.
        Commit(new Workspace { Rules = [new("away", "Away", true, "away", "1", "quiet", Undo: true), new("rest", "Rest", true, "away", "1", "sleep"), new("low", "Low", true, "battery", "20", "quiet", Undo: true)] });
        double gone = 58;
        int battery = 60;
        (secondsAway, batteryLevel) = (() => gone, () => battery);
        lastAway = 0; lastCharge = -1;
        CheckPresence(0); CheckPresence(0);
        Check(!store.Current.Settings.Quiet && bedtime == null, "a short break changes nothing");
        gone = 61; CheckPresence(0);
        for (int i = 0; i < 30 && bedtime == null; i++) await Task.Delay(50);
        Check(store.Current.Settings.Quiet && bedtime is { Action: "sleep" }, "stepping away runs its rules");
        gone = 1; CheckPresence(0);
        Check(!store.Current.Settings.Quiet && bedtime == null, "coming back undoes them and cancels the sleep timer");
        battery = 20; CheckPresence(0);
        for (int i = 0; i < 30 && !store.Current.Settings.Quiet; i++) await Task.Delay(50);
        Check(store.Current.Settings.Quiet, "a low battery runs its rule");
        battery = 101; CheckPresence(0);
        Check(!store.Current.Settings.Quiet && store.Current.Holds.Length == 0, "plugging in undoes it");
        battery = 20; CheckPresence(0);
        for (int i = 0; i < 30 && !store.Current.Settings.Quiet; i++) await Task.Delay(50);
        battery = 21; CheckPresence(0);
        Check(store.Current.Settings.Quiet, "a reading that is a little higher is not charging");
        battery = 90; CheckPresence(0);
        Check(!store.Current.Settings.Quiet && store.Current.Holds.Length == 0, "charging while the PC slept undoes it too");
        Commit(store.Current with { Settings = store.Current.Settings with { Quiet = true }, Holds = [new("away", "Away", "away", "1", "quiet", Failed: true)] });
        gone = 1; CheckPresence(0);
        Check(!store.Current.Settings.Quiet && store.Current.Holds.Length == 0, "an undo that failed is tried again");
        async Task Leave()
        {
            gone = 58; CheckPresence(0);
            gone = 61; CheckPresence(0);
            for (int i = 0; i < 30 && awayTimer == null; i++) await Task.Delay(50);
        }
        await Leave();
        (gone, nextPresence) = (0, long.MaxValue);
        AutomationStep(Environment.TickCount64);
        Check(bedtime == null, "coming back in the last second still cancels the sleep timer");
        nextPresence = 0;
        await Leave();
        await Api("sleep.start", new { action = "sleep", minutes = 30 });
        gone = 0; CheckPresence(0);
        Check(bedtime?.At > DateTimeOffset.Now.AddMinutes(20), "a sleep timer the person starts is not cancelled by coming back");
        CancelBedtime();
        (secondsAway, batteryLevel) = (Windows.Integration.SecondsAway, Windows.Power.BatteryLevel);
        Check(secondsAway() >= 0 && batteryLevel() is >= 0 and <= 101, "input and battery are readable");
        Commit(new Workspace());
        SetClips(ClipHistory.Add(clips.Items, "Encrypted sample", "check", DateTimeOffset.Now));
        clips.Save();
        var reopened = new Windows.Clipboards(directory);
        reopened.Load();
        Check(reopened.Items.Single().Text == "Encrypted sample" && !File.ReadAllText(Path.Combine(directory, "clipboard.dat")).Contains("Encrypted"), "clipboard history is saved encrypted");
        Commit(new Workspace());
        // A real process starts and ends; only Deskori's own quiet mode changes.
        Commit(new Workspace { Rules = [new("ping", "Ping", true, "app", "PING", "quiet", Undo: true)] });
        await Task.Delay(3500); // the first scan is only a baseline
        using (var process = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("ping.exe", "-n 6 127.0.0.1") { CreateNoWindow = true, UseShellExecute = false })!)
        {
            for (int i = 0; i < 45 && !store.Current.Settings.Quiet; i++) await Task.Delay(100);
            Check(store.Current.Settings.Quiet, "app rule runs when the app opens");
            await process.WaitForExitAsync();
        }
        for (int i = 0; i < 80 && store.Current.Settings.Quiet; i++) await Task.Delay(100);
        Check(!store.Current.Settings.Quiet && store.Current.Holds.Length == 0, "app rule is undone when the app closes");
        Commit(new Workspace());
        TogglePanel();
        for (int i = 0; i < 100 && (panel == null || panel.View.CoreWebView2 == null || !pages.Contains(panel.View.CoreWebView2)); i++) await Task.Delay(100);
        await Task.Delay(1500); // real brightness and audio arrive after the page
        await using (var stream = File.Create(Path.Combine(output, "tray.png")))
            await panel!.View.CoreWebView2.CapturePreviewAsync(CoreWebView2CapturePreviewImageFormat.Png, stream);
        Check(await panel!.View.CoreWebView2.ExecuteScriptAsync("(e=>e.scrollHeight-e.clientHeight)(document.querySelector('.trayView'))") == "0", "tray panel fits its content");
        panel.Hide();
        for (int i = 0; i < 50 && await panel.View.CoreWebView2.ExecuteScriptAsync("document.hidden") != "true"; i++) await Task.Delay(50);
        Check(await panel.View.CoreWebView2.ExecuteScriptAsync("document.hidden") == "true", "a closed tray panel rests too");
        ClosePanel();

        // Drive the real full-screen picker with mouse messages. Nothing is saved or copied.
        async Task Drag(int x1, int y1, int x2, int y2)
        {
            Form? picker = null;
            for (int i = 0; i < 50 && picker == null; i++) { await Task.Delay(40); picker = Application.OpenForms.OfType<Windows.ScreenPicker>().FirstOrDefault(f => f.Visible); }
            if (picker == null) throw new Exception("The screen picker did not open.");
            nint window = picker.Handle;
            nint At(int x, int y) => y << 16 | x & 0xFFFF;
            SendMessageW(window, 0x201, 1, At(x1, y1));
            SendMessageW(window, 0x200, 1, At(x2, y2));
            SendMessageW(window, 0x202, 0, At(x2, y2));
        }
        var area = Windows.ScreenPicker.PickArea();
        await Drag(140, 120, 60, 70);
        using (var picture = await area) Check(picture is { Width: 80, Height: 50 }, "area capture, dragged backwards");
        var color = Windows.ScreenPicker.PickColor();
        await Drag(30, 30, 30, 30);
        Check(await color != null, "color picker returns a pixel");
        int free = 0;
        foreach (var (id, key) in Shortcuts.Values)
            if (Windows.Integration.Register(Handle, id, 0x4007, (uint)key)) { free++; Windows.Integration.Unregister(Handle, id); }
        stats.Add($"INFO {free} of {Shortcuts.Count} global shortcuts are available");

        // Through the real page and bridge. In this mode the timer never reaches Windows.
        await Js("[...document.querySelectorAll('.navLink')].find(b=>b.ariaLabel==='Tools').click()");
        await WaitFor("document.querySelector('[aria-label=\"Shut down in 30 min\"],[aria-label=\"Sleep in 30 min\"]')");
        await Js("document.querySelector('[aria-label=\"Sleep in 30 min\"]').click()");
        await WaitFor("document.querySelector('[role=timer]')?.textContent.includes('goes to sleep in')");
        Check(bedtime is { Action: "sleep", Warned: false }, "the page starts the sleep timer");
        await Js("[...document.querySelectorAll('button')].find(b=>b.textContent==='Cancel timer').click()");
        await WaitFor("!document.querySelector('[role=timer]')");
        Check(bedtime == null, "the page cancels the sleep timer");
        using (var preview = new BedtimeNotice(false, Icon, () => { }) { Location = new(-16000, -16000) })
        {
            preview.Show();
            preview.Countdown(42);
            using var picture = new Bitmap(preview.Width, preview.Height);
            preview.DrawToBitmap(picture, new(Point.Empty, preview.Size));
            picture.Save(Path.Combine(output, "bedtime.png"));
        }

        // Opening the tray panel must not answer for the main window or clear its unsaved text.
        await Js("window.dispatchEvent(new KeyboardEvent('keydown',{key:'n',ctrlKey:true,bubbles:true}))");
        await WaitFor("document.querySelector('dialog form textarea, dialog form input')");
        await Js("document.querySelector('dialog form textarea, dialog form input').dispatchEvent(new Event('input',{bubbles:true}))");
        for (int i = 0; i < 50 && !unsaved; i++) await Task.Delay(50);
        Check(unsaved, "unsaved text is known");
        TogglePanel();
        for (int i = 0; i < 100 && pages.Count < 2; i++) await Task.Delay(100);
        await Task.Delay(500);
        Check(unsaved && pages.Count == 2, "opening the tray panel does not clear unsaved text");
        Check(AskBeforeQuit(), "quitting asks first");
        await WaitFor("document.querySelector('[role=alertdialog]')");
        await Task.Delay(400);
        Check(!quitting && askedAt == 0, "the main page answers and nothing quits by itself");
        await Js("[...document.querySelectorAll('[role=alertdialog] button')].find(b=>b.textContent==='Keep editing').click()");
        await Js("document.querySelector('dialog [aria-label=\"Close dialog\"]').click()");
        await WaitFor("document.querySelector('[role=alertdialog]')");
        await Js("[...document.querySelectorAll('[role=alertdialog] button')].find(b=>b.textContent==='Discard').click()");
        await WaitFor("!document.querySelector('dialog')");
        await Task.Delay(300);
        Check(!quitting && !unsaved, "discarding later only closes the form");
        ClosePanel();

        var checker = new Checker(Js, WaitFor, Check, Api, Capture, stats.Add);
        await VerifyWindows(checker);
        await VerifyFiles(checker);
        await VerifyTextTools(checker);
        await VerifyCaptures(checker);
        await VerifyHabits(checker);
        await VerifyClock(checker);
        await VerifyTasks(checker);
        await VerifyStorage(checker);
        await VerifyTidy(checker);
        await VerifyRecorder(checker);
        await VerifyUsage(checker);
        await VerifyBills(checker);
        await VerifyStickies(checker);
        await Record(Environment.TickCount64);
        Check(trends.Current.Points.Length == 0, "the first reading is only a baseline");
        await Task.Delay(1100);
        await Record(Environment.TickCount64);
        Check(trends.Current.Points.Single() is { Cpu: >= 0 and <= 100, Ram: > 0 and < 100 }, "performance history records this PC");
        await checker.Open("performance");
        await WaitFor("[...document.querySelectorAll('h3')].some(h=>h.textContent==='History starts now')");
        Commit(new Workspace());

        // End our own browser process. The page must come back by itself.
        using (var process = System.Diagnostics.Process.GetProcessById((int)view.CoreWebView2.BrowserProcessId)) process.Kill();
        for (int i = 0; i < 50 && ready; i++) await Task.Delay(100);
        bool noticed = !ready;
        var recovery = System.Diagnostics.Stopwatch.StartNew();
        while (!ready && recovery.ElapsedMilliseconds < 25000) await Task.Delay(100);
        long answered = recovery.ElapsedMilliseconds;
        // The page answers just before its first content is drawn.
        string drawn = "false";
        while (ready && drawn != "true" && recovery.ElapsedMilliseconds < answered + 5000)
        {
            drawn = await view.CoreWebView2.ExecuteScriptAsync("Boolean(document.querySelector('.shell'))");
            if (drawn != "true") await Task.Delay(50);
        }
        stats.Add($"INFO crash noticed: {noticed}, page answered: {ready} after {answered} ms, drawn: {drawn} after {recovery.ElapsedMilliseconds} ms");
        File.WriteAllLines(Path.Combine(output, "recovery.txt"), [stats[^1]]);
        Check(noticed && ready && drawn == "true", "interface recovers after a browser crash");
        File.WriteAllLines(Path.Combine(output, "checks.txt"), stats);
        Quit();
    }
}
#endif
