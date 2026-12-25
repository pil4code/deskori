using System.Diagnostics;
using Deskori.Core;
using Deskori.Windows;

namespace Deskori;

internal sealed partial class MainWindow
{
    private HashSet<string>? running;
    private DateTimeOffset lastRuleTime = DateTimeOffset.Now;
    private readonly SemaphoreSlim oneRule = new(1);
    private long nextProcessCheck;
    private bool checkingProcesses;
    private long nextUndoRetry;

    private void AutomationStep(long time)
    {
        var rules = store.Current.Rules;
        var now = DateTimeOffset.Now;
        var due = Automation.DueTimes(rules, lastRuleTime, now);
        lastRuleTime = now; // first, so a failing rule can never run twice
        if (due.Length > 0) _ = RunRules(due);
        bool watching = rules.Any(r => r is { Enabled: true, When: "app" }) || store.Current.Holds.Any(h => h.When == "app");
        if (!watching) running = null; // start from a fresh baseline when a rule is added
        else if (time >= nextProcessCheck && !checkingProcesses)
        {
            nextProcessCheck = time + 3000;
            _ = CheckProcesses();
        }
        if (time >= nextPresence || awayTimer != null) CheckPresence(time); // a PC about to sleep must notice someone at once
        if (!started)
        {
            started = true;
            if (!verify) _ = RunRules([.. rules.Where(r => r is { Enabled: true, When: "start" })]);
        }
    }

    private long nextPresence, nextPresenceRetry;
    private bool started;
    private double lastAway;
    private int lastCharge = -1; // unknown, so the first reading is only a baseline
    private SleepTimer? awayTimer; // started because the person was away, so it ends when they return

    /// <summary>Stepping away and coming back, and the battery level.</summary>
    private void CheckPresence(long time)
    {
        nextPresence = time + 3000;
        var state = store.Current;
        bool retry = Environment.TickCount64 >= nextPresenceRetry && state.Holds.Any(h => h.Failed && h.When is "away" or "battery");
        if (retry) nextPresenceRetry = Environment.TickCount64 + 60000;
        void End(string when, Func<Hold, bool> over)
        {
            foreach (var hold in state.Holds.Reverse()) if (hold.When == when && (retry || !hold.Failed) && over(hold)) UndoRule(hold);
        }
        bool Watching(string when) => state.Holds.Any(h => h.When == when) || state.Rules.Any(r => r.Enabled && r.When == when);
        if (awayTimer != null || Watching("away"))
        {
            double away = secondsAway();
            // Read before the change below, so coming back is noticed even when it was short.
            bool back = away < lastAway;
            var due = Automation.AwayRules(state.Rules, lastAway, away);
            lastAway = away;
            if (back || away < 5)
            {
                if (awayTimer != null && bedtime != null && bedtime.Action == awayTimer.Action) CancelBedtime();
                awayTimer = null;
                End("away", _ => true);
            }
            else if (due.Length > 0) _ = RunRules(due);
        }
        else lastAway = double.MaxValue; // a new rule starts with a fresh baseline
        if (!Watching("battery")) { lastCharge = -1; return; }
        int charge = batteryLevel();
        var low = Automation.BatteryRules(state.Rules, lastCharge, charge);
        lastCharge = charge;
        End("battery", h => Automation.Charged(h.Value, charge));
        if (low.Length > 0) _ = RunRules(low);
    }
    private Func<double> secondsAway = Integration.SecondsAway;
    private Func<int> batteryLevel = Power.BatteryLevel;

    private static HashSet<string> ProcessNames()
    {
        HashSet<string> names = new(StringComparer.OrdinalIgnoreCase);
        foreach (var process in Process.GetProcesses())
            using (process) names.Add(process.ProcessName);
        return names;
    }

    private async Task CheckProcesses()
    {
        checkingProcesses = true;
        try
        {
            var names = await Task.Run(ProcessNames);
            if (quitting) return;
            var before = running;
            running = names;
            bool retry = Environment.TickCount64 >= nextUndoRetry;
            if (retry) nextUndoRetry = Environment.TickCount64 + 60000;
            foreach (var hold in store.Current.Holds.Reverse())
                if ((retry || !hold.Failed) && hold.When == "app" && !names.Contains(hold.Value)) UndoRule(hold);
            if (before == null) return; // apps that were already open do not count as opened
            var opened = names.Except(before, StringComparer.OrdinalIgnoreCase).ToHashSet(StringComparer.OrdinalIgnoreCase);
            await RunRules(Automation.AppRules(store.Current.Rules, opened));
        }
        catch (Exception e) { Report(e); }
        finally { checkingProcesses = false; }
    }

    private async Task DevicesChanged(Hardware[] added, Hardware[] removed, Hardware[] present)
    {
        nextUndoRetry = nextPresenceRetry = 0; // a missing device may be back
        ReleaseDeviceHolds(present); // first, so a device that moved to another port starts its rule again
        foreach (var rule in Automation.DeviceRules(store.Current.Rules, [.. added.Select(d => d.Name)]))
            await RunRule(rule, added.First(d => d.Name.Contains(rule.Value, StringComparison.OrdinalIgnoreCase)).Id);
    }

    private void ReleaseDeviceHolds(Hardware[] present)
    {
        foreach (var hold in store.Current.Holds.Reverse())
            if (hold.When == "device" && !present.Any(d => hold.Device.Length > 0 ? d.Id == hold.Device : d.Name.Contains(hold.Value, StringComparison.OrdinalIgnoreCase))) UndoRule(hold);
    }

    /// <summary>Keeping the PC awake ends with the app, so ask again for what is still active after a restart.</summary>
    private void ResumeAutomation()
    {
        var state = store.Current;
        if (state.Holds.Any(h => h.Do == "awake") ||
            state.Active is { } active && state.Presets.Any(p => p.Id == active.ProfileId && p.KeepAwake)) Power.KeepAwake(true);
    }

    private async Task RunRules(Rule[] rules) { foreach (var rule in rules) await RunRule(rule); }

    private async Task RunRule(Rule rule, string device = "")
    {
        await oneRule.WaitAsync(); // reading displays takes a moment, so rules wait for each other
        try { if (!quitting) await Run(rule, device); }
        finally { oneRule.Release(); }
    }

    private async Task Run(Rule rule, string device)
    {
        if (store.Current.Holds.Any(h => h.RuleId == rule.Id)) return; // one device can announce itself more than once
        try
        {
            var state = store.Current;
            string? target = null; // set when the change can be taken back later
            string result;
            switch (rule.Do)
            {
                case "profile":
                    var profile = state.Presets.SingleOrDefault(p => p.Id == rule.Target) ?? throw new InvalidOperationException("Its profile was deleted.");
                    if (state.Active != null)
                    {
                        if (state.Active.ProfileId == rule.Target) { Join(rule, Holds.Stamp(state.Active), device); return; }
                        throw new InvalidOperationException("Another profile is active. Restore it first.");
                    }
                    await profiles.Start(rule.Target);
                    target = Holds.Stamp(store.Current.Active!);
                    result = profile.Name + " profile applied";
                    break;
                case "quiet":
                    if (state.Settings.Quiet) { Join(rule, "", device); return; }
                    store.Keep(state with { Settings = state.Settings with { Quiet = true } });
                    target = "";
                    result = "Quiet mode is on";
                    break;
                case "loud":
                    if (!state.Settings.Quiet) return;
                    store.Keep(Holds.Forget(state, "quiet") with { Settings = state.Settings with { Quiet = false } });
                    result = "Quiet mode is off";
                    break;
                case "awake":
                    if (Power.Awake) { Join(rule, "", device); return; }
                    Power.KeepAwake(true);
                    target = "";
                    result = "Keeping your PC awake";
                    break;
                case "mic":
                    var input = Audio.Read().Input ?? throw new InvalidOperationException("No microphone is connected.");
                    if (input.Muted) { Join(rule, input.Id, device); return; }
                    if (rule.Undo) store.Keep(Holds.Add(state, HoldFor(rule, input.Id, device))); // saved before the change, like a profile
                    try { Audio.Set("device", input.Id, mute: true); }
                    catch { store.Keep(state); throw; }
                    result = "Microphone muted";
                    break;
                case "volume":
                    var speaker = Audio.Read().Output ?? throw new InvalidOperationException("No sound output is connected.");
                    Audio.Set("device", speaker.Id, level: int.Parse(rule.Target));
                    nextAudio = 0;
                    result = "Volume set to " + rule.Target + "%";
                    break;
                case "brightness":
                    await profiles.SetBrightness(int.Parse(rule.Target));
                    result = "Brightness set to " + rule.Target + "%";
                    break;
                case "focus":
                    if (state.Clock != null) return;
                    store.Keep(Scheduler.Timer(state, "start", "focus", int.Parse(rule.Target), DateTimeOffset.Now));
                    result = rule.Target + " minute focus session started";
                    break;
                case "layout":
                    var layout = WindowLayouts.Find(state, rule.Target);
                    if (rule.When == "app") await Task.Delay(2500); // its window needs a moment to appear
                    nint self = Integration.Foreground() == Handle ? Handle : 0; // from the tray there is nothing to stay behind
                    var (moved, missing) = await Alone(() => OpenWindows.Restore(layout, self));
                    if (moved.Before.Length > 0) windowsBefore = moved.Before;
                    if (moved.Before.Length == 0) throw new InvalidOperationException(moved.Problems.FirstOrDefault() ?? "None of its windows are open.");
                    result = layout.Name + " layout restored" + (missing.Length > 0 ? $". {missing.Length} not open" : "");
                    break;
                case "open":
                    var app = state.Shortcuts.SingleOrDefault(a => a.Id == rule.Target) ?? throw new InvalidOperationException("That app was removed from your Game hub.");
                    if (!SteamCatalog.IsTarget(app.Target, out _)) Integration.ValidateExecutable(app.Target);
                    if (!verify) Integration.Launch(app);
                    result = app.Name + " opened";
                    break;
                case "sleep":
                    if (bedtime != null) return; // an earlier choice counts
                    if (rule.When == "away" && tapePhase != "idle") { result = "Your PC stays awake because a recording is running"; break; } // stepping away is normal then
                    bedtime = SleepTimer.Start("sleep", 5, DateTimeOffset.Now);
                    if (rule.When == "away") awayTimer = bedtime;
                    result = rule.When == "away" ? "Your PC goes to sleep in 5 minutes unless you come back" : "Your PC goes to sleep in 5 minutes. Cancel it in Tools or from the tray";
                    break;
                default: result = rule.Target; break;
            }
            if (rule.Undo && target != null) store.Keep(Holds.Add(store.Current, HoldFor(rule, target, device)));
            Tell(rule.Name, result, rule.Do == "quiet");
        }
        catch (Exception e) { Tell(rule.Name + " could not run", e.Message, false); }
    }

    private static Hold HoldFor(Rule rule, string target, string device) =>
        new(rule.Id, rule.Name, rule.When, rule.Value, rule.Do, target, Device: device);

    /// <summary>Someone changed this by hand, so no rule should change it back later.</summary>
    private void Forget(string what, string target = "")
    {
        if (Holds.Shared(store.Current, what, target)) store.Keep(Holds.Forget(store.Current, what, target));
    }

    /// <summary>The setting is already on. Share it when another rule turned it on, and leave the person's own choice alone.</summary>
    private void Join(Rule rule, string target, string device)
    {
        var state = store.Current;
        if (!Holds.Shared(state, rule.Do, target) && !(rule.Undo && Holds.FromProfile(state, rule.Do, target))) return;
        store.Keep(rule.Undo ? Holds.Add(state, HoldFor(rule, target, device)) : Holds.Forget(state, rule.Do, target));
    }

    private void UndoRule(Hold hold)
    {
        var (next, release) = Holds.Remove(store.Current, hold);
        try
        {
            if (release && hold.Do == "mic") Audio.Set("device", hold.Target, mute: false);
            if (release && hold.Do == "awake") Power.KeepAwake(false);
            if (release && hold.Do == "profile") { profiles.Restore(); next = Holds.Remove(store.Current, hold).Next; }
            store.Keep(next);
            if (release) Tell(hold.Name, "Previous settings restored", false);
        }
        catch (Exception e)
        {
            // Keep it and try again later, for example when an unplugged microphone returns. Say so only once.
            if (hold.Failed) return;
            store.Keep(store.Current with { Holds = store.Current.Holds.Select(h => h == hold ? h with { Failed = true } : h).ToArray() });
            Tell(hold.Name + " could not be undone yet", e.Message, false);
        }
    }

    private void Tell(string title, string body, bool silent)
    {
        store.Keep(store.Current.Notify("automation", title, body, DateTimeOffset.Now));
        SyncProfile();
        if (!silent) Announce(store.Current.Alerts[0]);
    }

    // Quiet mode is saved and a muted mic outlives the app, so undo both before leaving.
    private void UndoBeforeQuit()
    {
        foreach (var hold in store.Current.Holds.Reverse())
            if (hold.Do is "quiet" or "mic") try { UndoRule(hold); } catch (Exception e) { Debug.WriteLine(e); }
    }
}
