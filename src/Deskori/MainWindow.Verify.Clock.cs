#if DEBUG
using Deskori.Core;

namespace Deskori;

internal sealed partial class MainWindow
{
    /// <summary>Drives the Clock page in the real app.</summary>
    private async Task VerifyClock(Checker t)
    {
        async Task Until(Func<bool> done, string message)
        {
            for (int i = 0; i < 100 && !done(); i++) await Task.Delay(50);
            t.Check(done(), message);
        }
        Task Press(string text) => t.Js($"[...document.querySelectorAll('main button')].find(b=>b.textContent==='{text}').click()");
        await t.Open("clock");
        await Press("5 min");
        await t.WaitFor("document.querySelector('.timerCard [aria-label^=\"Pause\"]')");
        t.Check(new LocalStore(directory).Current.Clocks.Timers is [{ Seconds: 300, End: not null }], "the page starts a timer and it is saved");
        await t.Js("document.querySelector('.timerCard [aria-label^=\"Pause\"]').click()");
        await Until(() => store.Current.Clocks.Timers[0] is { End: null, Remaining: > 290 }, "the page pauses a timer");
        int before = store.Current.Alerts.Length;
        await t.Api("clock.start", new { name = "Short", seconds = 1 });
        HideToTray();
        await Until(() => store.Current.Alerts.Length == before + 1 && store.Current.Alerts[0].Title == "Short", "a timer rings while the window is hidden");
        Show();
        await t.WaitFor("document.querySelector('.timerCard.finished')");
        await t.Capture("clock");
        await Press("Stopwatch");
        await t.WaitFor("document.querySelector('.stopwatch')");
        await Press("Start");
        await Until(() => store.Current.Clocks.Watch.Since != null, "the page starts the stopwatch");
        await t.WaitFor("[...document.querySelectorAll('main button')].some(b=>b.textContent==='Lap')");
        await Press("Lap");
        await Until(() => store.Current.Clocks.Watch.Laps?.Length == 1, "the page records a lap");
        await t.Open("notes");
        await Task.Delay(1000);
        await t.Open("clock");
        await t.WaitFor("parseFloat(document.querySelector('.stopDigits').textContent.split(':').pop())>=1");
        await t.Capture("stopwatch");
        await t.Api("clock.watch", new { action = "stop" });
        await t.Api("clock.cities", new { cities = new[] { "Tokyo", "New York" } });
        await Press("World clock");
        await t.WaitFor("document.querySelectorAll('.cityTime').length===2");
        await t.Capture("world");
    }
}
#endif
