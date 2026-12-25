#if DEBUG
using Deskori.Core;
using Deskori.Windows;

namespace Deskori;

internal sealed partial class MainWindow
{
    /// <summary>Drives the Screen time page in the real app. The person at the PC is invented, so nothing real is counted, shown or logged.</summary>
    private async Task VerifyUsage(Checker t)
    {
        async Task Until(Func<bool> done, string message)
        {
            for (int i = 0; i < 100 && !done(); i++) await Task.Delay(50);
            t.Check(done(), message);
        }
        Task Click(string text) => t.Js($"[...document.querySelectorAll('.usagePage button, dialog button')].findLast(b=>b.textContent.trim()==={System.Text.Json.JsonSerializer.Serialize(text)}).click()");
        string file = Path.Combine(directory, "screentime.json");
        File.Delete(file);
        screen = null;
        Commit(new Workspace());

        await t.Open("usage");
        await t.WaitFor("document.querySelector('.empty')");
        await Task.Delay(1500);
        t.Check(!File.Exists(file) && !readingUsage && !Usage.On, "screen time is off and nothing is read or saved");
        await t.Capture("usage-off");

        // An invented day: the time runs 300 times faster than the clock on the wall.
        List<Alert> heard = [];
        usageHeard = heard.Add;
        usageBusy = () => false;
        long ticks = 0;
        var now = new DateTimeOffset(DateTime.Today.AddHours(9));
        FrontApp front = new("sample-editor", "Sample editor");
        bool asked = false;
        ScreenReading Fake(bool app)
        {
            asked = app;
            (ticks, now) = (ticks + 10000, now.AddSeconds(10));
            return new(now, ticks, app ? front : null, 0, false, false);
        }
        usageSource = Fake;
        await Click("Turn on screen time");
        await Until(() => Usage.On && Usage.Day(Usage.Today(now)).Seconds >= 10, "the page turns it on and the app in front is counted");
        t.Check(asked && File.Exists(file), "the choice is saved");
        void Pass(int seconds) { for (int i = 0; i < seconds / 10; i++) foreach (var notice in Usage.Step(Fake(true), false)) TellUsage(notice); }
        Pass(4200);
        front = new("sample-chat", "Sample chat");
        Pass(1500);
        await t.Js("[...document.querySelectorAll('.segments button')].find(b=>b.textContent==='Week').click()");
        await t.WaitFor("document.querySelector('.columnsAxis .strong')?.textContent==='Today'");
        await t.Js("[...document.querySelectorAll('.segments button')].find(b=>b.textContent==='Day').click()");
        await t.WaitFor("document.querySelectorAll('.usageApp').length===2 && document.querySelector('.columnsBars').childElementCount===24");
        await t.Capture("usage");

        await t.Js("document.querySelector('[data-app^=\"sample-chat\"]').click()");
        await t.WaitFor("document.querySelector('[aria-label=\"Daily limit\"]')");
        await t.Js("(e=>{e.value='30';e.dispatchEvent(new Event('change',{bubbles:true}))})(document.querySelector('[aria-label=\"Daily limit\"]'))");
        await Until(() => Usage.App("sample-chat|sample chat", now).App.Limit == 30, "the page sets a daily limit");
        Pass(600);
        t.Check(heard.Count == 2 && store.Current.Alerts.Count(a => a.Kind == "usage") == 2 && heard[1].Title == "Daily limit reached for Sample chat", "a limit is said twice and stays in Notifications");
        await t.Capture("usage-app");
        await Click("Do not track");
        await t.WaitFor("document.querySelector('dialog')");
        await Click("Do not track");
        await Until(() => Usage.Skipped.Length == 1 && store.Current.Alerts.All(a => a.Kind != "usage"), "an app that is not tracked leaves the list and Notifications");
        await Until(() => Directory.GetFiles(directory, "workspace.json*").All(f => !File.ReadAllText(f).Contains("Sample chat")), "its name is also gone from the older copy of the workspace");
        await t.WaitFor("document.querySelectorAll('.usageApp').length===1");

        await t.Js("document.querySelector('[role=switch][aria-label=\"Remind me to take a break\"]').click()");
        await Until(() => Usage.Breaks, "the page turns break reminders on");
        Pass(3000);
        t.Check(heard.Count == 3 && heard[2].Title == "Time for a short break" && store.Current.Alerts.Length == 0, "a break reminder comes and is not kept");
        await Click("Pause");
        await t.WaitFor("document.querySelector('.usagePauses')");
        await Click("Until I resume it");
        await Until(() => Usage.Until != null, "the page pauses");
        int still = Usage.Day(Usage.Today(now)).Seconds;
        await Until(() => !asked, "while paused the app in front is not even looked at");
        t.Check(Usage.Day(Usage.Today(now)).Seconds == still, "a pause counts nothing");

        await t.Js("[...document.querySelectorAll('.usagePage button')].findLast(b=>b.textContent==='Delete everything').click()");
        await t.WaitFor("document.querySelector('dialog')");
        await Click("Delete everything");
        await Until(() => Usage.First == null && !File.ReadAllText(file).Contains("sample-editor"), "delete everything empties the file");

        // The real Windows calls, only with a window of our own and without looking at anything else.
        usageSource = null;
        using (var own = new Form { Text = "Private title", ShowInTaskbar = false })
        {
            var found = FrontApps.Describe(own.Handle);
            t.Check(found is { Exe: "Deskori", Known: true } && !found.Name.Contains("Private"), "an app is known by its program, never by its title");
        }
        t.Check(FrontApps.Describe(0) == null, "no window in front is nobody");
        bool held = false, awake = Windows.Power.Awake;
        using (var hold = new ManualResetEventSlim())
        {
            // Another thread asks to keep the screen on, as a video player would.
            var player = new Thread(() => { SetThreadExecutionState(0x80000003); hold.Wait(); SetThreadExecutionState(0x80000000); });
            player.Start();
            await Task.Delay(300);
            held = FrontApps.Held();
            hold.Set();
            player.Join();
        }
        t.Check(held || awake, "a request to keep the screen on is noticed");
        var pictures = await FrontApps.Pictures([("deskori|" + "deskori", "Deskori"), ("nobody|nobody", "No such app here")]);
        t.Check(pictures.Count == 2 && pictures["nobody|nobody"] == null, "icons come for known apps only");
        _ = FrontApps.Away();
        _ = FrontApps.Busy();
        t.Say($"INFO name of a Store app is readable: {FrontApps.StoreName("Microsoft.WindowsCalculator_8wekyb3d8bbwe!App") != null}");

        usageHeard = null;
        usageBusy = FrontApps.Busy;
        screen = null;
        File.Delete(file);
        Commit(new Workspace());
    }
    [System.Runtime.InteropServices.DllImport("kernel32.dll")] private static extern uint SetThreadExecutionState(uint flags);
}
#endif
