using System.Text.Json;
using Deskori.Core;
using Deskori.Windows;

namespace Deskori;

/// <summary>Screen time and break reminders. Every two seconds a light look at what is in front, and only while one of them is on.</summary>
internal sealed partial class MainWindow
{
    private ScreenTime? screen;
    private ScreenTime Usage
    {
        get
        {
            if (screen == null) (screen = new(directory)).Load();
            return screen;
        }
    }
    private long nextUsage, nextUsageSave, nextUsageLoad;
    private bool readingUsage;
    // Checks put their own here, so they never look at what the person does.
    private Func<bool, ScreenReading>? usageSource;
    private Func<bool> usageBusy = FrontApps.Busy;
    private Action<Alert>? usageHeard;

    private void UsageStep(long time)
    {
        if (time < nextUsage || readingUsage || verify && usageSource == null) return;
        nextUsage = time + 2000;
        var usage = Usage;
        if (usage.Blocked && time >= nextUsageLoad)
        {
            nextUsageLoad = time + 60000;
            usage.Load();
        }
        if (usage.On || usage.Breaks || usage.Eyes) _ = ReadUsage(time);
    }

    private async Task ReadUsage(long time)
    {
        readingUsage = true;
        try
        {
            var usage = Usage;
            var (read, busy, pauses) = (usageSource ?? FrontApps.Read, usageBusy, usage.Breaks || usage.Eyes);
            bool counting = usage.Counting(DateTimeOffset.Now);
            var (reading, full) = await Task.Run(() => (read(counting), pauses && busy()));
            if (quitting || IsDisposed) return;
            var state = store.Current;
            foreach (var notice in usage.Step(reading, full || state.Settings.Quiet || state.Clock is { End: not null })) TellUsage(notice);
            if (nextUsageSave == 0) nextUsageSave = time + 300000;
            if (usage.Dirty && time >= nextUsageSave)
            {
                nextUsageSave = time + 300000;
                var save = usage.Saver();
                await Task.Run(save);
            }
        }
        catch (Exception e) { System.Diagnostics.Debug.WriteLine(e); } // never interrupts anyone
        finally { readingUsage = false; }
    }

    private void TellUsage(ScreenNotice notice)
    {
        var alert = new Alert(Workspace.Id(), "usage", notice.Title, notice.Body, DateTimeOffset.Now, notice.App);
        if (notice.Kind == "limit") // a missed break is no news later, so only limits stay in Notifications
        {
            Keep(store.Current.Notify(alert.Kind, alert.Title, alert.Body, alert.At, alert.Related));
            alert = store.Current.Alerts[0];
        }
        usageHeard?.Invoke(alert);
        if (verify || store.Current.Settings.Quiet || !store.Current.Settings.Banners) return;
        if (ready && Visible && ContainsFocus && WindowState != FormWindowState.Minimized) Push("banner", alert);
        else Balloon(7000, alert.Title, alert.Body, "usage");
    }

    /// <summary>Before closing. The last minutes are lost when the disk refuses, and that must not stop anyone.</summary>
    private void SaveUsage()
    {
        if (screen is not { Dirty: true }) return;
        try { screen.Saver()(); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { System.Diagnostics.Debug.WriteLine(e); }
    }

    /// <summary>Forgotten time also leaves Notifications.</summary>
    private void DropUsageAlerts(Func<Alert, bool> which)
    {
        var left = store.Current.Alerts.Where(a => a.Kind != "usage" || !which(a)).ToArray();
        if (left.Length != store.Current.Alerts.Length) Commit(store.Current with { Alerts = left });
    }

    private async Task<object?> UsageFeature(string command, JsonElement p)
    {
        var (usage, now) = (Usage, DateTimeOffset.Now);
        switch (command)
        {
            case "usage.get":
            {
                string day = usage.Choose(p.Text("day", 10, false), now);
                bool week = p.Text("range", 5, false) == "week";
                return new
                {
                    usage.On, usage.Until, usage.Blocked, usage.Breaks, usage.Every, usage.Eyes, usage.First, today = usage.Today(now), shown = day,
                    day = week ? null : usage.Day(day), week = week ? usage.Week(day, now) : null,
                    skipped = usage.Skipped.Select(a => new { a.Id, a.Name })
                };
            }
            case "usage.app": return usage.App(p.Text("id", 300), now);
            case "usage.icons":
                // Only apps from the list, so the page cannot ask for other files.
                var ids = p.GetProperty("ids").EnumerateArray().Take(100).Select(x => x.GetString() ?? "").ToHashSet();
                return await FrontApps.Pictures([.. usage.Names.Where(a => ids.Contains(a.Id))]);
            case "usage.on": usage.Switch(p.GetProperty("value").GetBoolean()); break;
            case "usage.pause":
                usage.PauseUntil(p.Text("until", 10) switch
                {
                    "now" => null,
                    "quarter" => now.AddMinutes(15),
                    "hour" => now.AddHours(1),
                    "tomorrow" => new DateTimeOffset(DateTime.Today.AddDays(1)),
                    "later" => DateTimeOffset.MaxValue,
                    _ => throw new ArgumentException("Choose a listed time.")
                });
                break;
            case "usage.breaks": usage.SetBreaks(p.GetProperty("on").GetBoolean(), p.GetProperty("every").GetInt32(), p.GetProperty("eyes").GetBoolean()); break;
            case "usage.set": usage.Set(p.Text("id", 300), p.Text("kind", 10), p.GetProperty("limit").GetInt32()); break;
            case "usage.skip":
            {
                var id = p.Text("id", 300);
                usage.Skip(id, p.GetProperty("value").GetBoolean());
                DropUsageAlerts(a => a.Related == id);
                break;
            }
            case "usage.forget":
            {
                var day = p.Text("day", 10);
                usage.DeleteDay(day);
                DropUsageAlerts(a => usage.Today(a.At) == day);
                break;
            }
            case "usage.clear":
                usage.Clear();
                DropUsageAlerts(_ => true);
                break;
            default: throw new ArgumentException("This action is not available.");
        }
        nextUsage = 0;
        return null;
    }
}
