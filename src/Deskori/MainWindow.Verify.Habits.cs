#if DEBUG
using Deskori.Core;

namespace Deskori;

internal sealed partial class MainWindow
{
    /// <summary>Drives the Habits page in the real app.</summary>
    private async Task VerifyHabits(Checker t)
    {
        async Task Until(Func<bool> done, string message)
        {
            for (int i = 0; i < 60 && !done(); i++) await Task.Delay(50);
            t.Check(done(), message);
        }
        Habit[] Saved() => new LocalStore(directory).Current.Habits;
        await t.Open("habits");
        await t.WaitFor("document.querySelector('.empty')");
        await t.Api("habit.save", new { name = "Drink water", icon = "water", accent = "blue", days = new[] { 0, 1, 2, 3, 4, 5, 6 }, target = 2, nudge = "" });
        await t.WaitFor("document.querySelector('[aria-label=\"One more for Drink water\"]')");
        var today = DateTime.Now.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);
        await t.Js("document.querySelector('[aria-label=\"One more for Drink water\"]').click()");
        await Until(() => Saved() is [{ } h] && h.Log.GetValueOrDefault(today) == 1, "the page counts a habit and it is saved");
        await t.Js("document.querySelector('.habitDays button').click()");
        await Until(() => Saved()[0].Log.Count == 2, "the page fills in a day of last week");
        await t.Capture("habits");

        // The real loop raises the nudge. The time is midnight, so it has always passed.
        Commit(store.Current with { Habits = [store.Current.Habits[0] with { Nudge = "00:00", Nudged = null }] });
        await Until(() => store.Current.Alerts.Count(a => a.Kind == "habit") == 1, "an open habit nudges");
        await t.Js("document.querySelector('[aria-label=\"One more for Drink water\"]').click()");
        await Until(() => store.Current.Alerts[0].Read, "a finished habit marks its nudge as read");
        await Task.Delay(1100);
        t.Check(store.Current.Alerts.Count(a => a.Kind == "habit") == 1, "a nudge comes once");
        await t.Open("home");
        await t.WaitFor("document.querySelector('.habitStrip .done')");
        await t.Capture("habits-home");
    }
}
#endif
