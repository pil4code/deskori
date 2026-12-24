#if DEBUG
using System.Text.Json;
using Microsoft.Web.WebView2.Core;
using Deskori.Core;

namespace Deskori;

internal sealed partial class MainWindow
{
    // This path is compiled out of the release binary. The test only uses our own WebView,
    // a separate data folder, and read-only Windows queries.
    private async Task VerifyAsync()
    {
        string output = Environment.GetEnvironmentVariable("DESKORI_CHECKS") ?? directory;
        Directory.CreateDirectory(output);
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
        for (int i = 0; i < 40 && store.Current.Alerts.Length == 0; i++) await Task.Delay(100);
        Check(store.Current.Alerts.Single().Related == alarm, "hidden window reminder delivery");
        await Api("reminder.snooze", new { id = alarm, minutes = 10 });
        Check(new LocalStore(directory).Current.Reminders.Single().SnoozeUntil > DateTimeOffset.Now, "persist snoozed reminders");
        await Api("reminder.done", new { id = alarm });
        Check(store.Current.Reminders.Single().Done, "complete reminder");
        Show();
        await WaitFor("document.querySelector('.emptyUpcoming')");
        Check(Visible, "reopen after tray");
        var consent = await Api("inbox.read", new { });
        Check(consent is Windows.InboxResult { Status: "ask" or "portable", Items.Length: 0 }, "no Windows inbox reads before consent");
        Commit(new Workspace());
        await Api("rule.save", new { name = "Notice", enabled = true, when = "app", value = "example", @do = "quiet", target = "", undo = true });
        var rule = store.Current.Rules.Single();
        RunRule(rule);
        Check(store.Current.Settings.Quiet && store.Current.Alerts[0].Kind == "automation", "automation rule applied");
        await Api("rule.save", new { name = "Second", enabled = true, when = "app", value = "other", @do = "quiet", target = "", undo = true });
        RunRule(store.Current.Rules[1]);
        Check(new LocalStore(directory).Current.Holds.Length == 2, "active rules survive a restart");
        UndoRule(store.Current.Holds[0]);
        Check(store.Current.Settings.Quiet, "quiet mode stays while another rule needs it");
        UndoRule(store.Current.Holds[0]);
        Check(!store.Current.Settings.Quiet, "automation rule undone");
        SetClips(ClipHistory.Add(clips.Items, "Encrypted sample", "check", DateTimeOffset.Now));
        clips.Save();
        var reopened = new Windows.Clipboards(directory);
        reopened.Load();
        Check(reopened.Items.Single().Text == "Encrypted sample" && !File.ReadAllText(Path.Combine(directory, "clipboard.dat")).Contains("Encrypted"), "clipboard history is saved encrypted");
        Commit(new Workspace());
        TogglePanel();
        for (int i = 0; i < 100 && (panel == null || panel.View.CoreWebView2 == null || !pages.Contains(panel.View.CoreWebView2)); i++) await Task.Delay(100);
        await Task.Delay(1500); // real brightness and audio arrive after the page
        await using (var stream = File.Create(Path.Combine(output, "tray.png")))
            await panel!.View.CoreWebView2.CapturePreviewAsync(CoreWebView2CapturePreviewImageFormat.Png, stream);
        Check(await panel.View.CoreWebView2.ExecuteScriptAsync("(e=>e.scrollHeight-e.clientHeight)(document.querySelector('.trayView'))") == "0", "tray panel fits its content");
        ClosePanel();
        File.WriteAllLines(Path.Combine(output, "checks.txt"), stats);
        Quit();
    }
}
#endif
