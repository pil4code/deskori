using System.Diagnostics;
using Deskori.Core;
using Deskori.Windows;

namespace Deskori;

internal sealed partial class MainWindow
{
    private HashSet<string>? running;
    private DateTime lastRuleTime = DateTime.Now;
    private long nextProcessCheck;
    private bool checkingProcesses;
    private readonly Dictionary<string, (Rule Rule, Action Undo)> undo = [];

    private void AutomationStep(long time)
    {
        var rules = store.Current.Rules;
        var now = DateTime.Now;
        foreach (var rule in Automation.DueTimes(rules, lastRuleTime, now)) RunRule(rule);
        lastRuleTime = now;
        bool watching = rules.Any(r => r is { Enabled: true, When: "app" }) || undo.Values.Any(u => u.Rule.When == "app");
        if (!watching) running = null; // start from a fresh baseline when a rule is added
        else if (time >= nextProcessCheck && !checkingProcesses)
        {
            nextProcessCheck = time + 3000;
            _ = CheckProcesses();
        }
    }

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
            foreach (var (id, item) in undo.ToArray())
                if (item.Rule.When == "app" && !names.Contains(item.Rule.Value)) UndoRule(id);
            if (before == null) return; // apps that were already open do not count as opened
            var opened = names.Except(before, StringComparer.OrdinalIgnoreCase).ToHashSet(StringComparer.OrdinalIgnoreCase);
            foreach (var rule in Automation.AppRules(store.Current.Rules, opened)) RunRule(rule);
        }
        catch (Exception e) { Report(e); }
        finally { checkingProcesses = false; }
    }

    private void DevicesChanged(Hardware[] added, Hardware[] removed, Hardware[] present)
    {
        foreach (var rule in Automation.DeviceRules(store.Current.Rules, [.. added.Select(d => d.Name)])) RunRule(rule);
        if (removed.Length == 0) return;
        foreach (var (id, item) in undo.ToArray())
            if (item.Rule.When == "device" && !present.Any(d => d.Name.Contains(item.Rule.Value, StringComparison.OrdinalIgnoreCase))) UndoRule(id);
    }

    private void RunRule(Rule rule)
    {
        if (undo.ContainsKey(rule.Id)) return; // one device can announce itself more than once
        try
        {
            var state = store.Current;
            Action? back = null;
            string result;
            switch (rule.Do)
            {
                case "profile":
                    var profile = state.Presets.SingleOrDefault(p => p.Id == rule.Target) ?? throw new InvalidOperationException("Its profile was deleted.");
                    if (state.Active != null)
                    {
                        if (state.Active.ProfileId == rule.Target) return;
                        throw new InvalidOperationException("Another profile is active. Restore it first.");
                    }
                    profiles.Activate(rule.Target);
                    var started = store.Current.Active?.Started;
                    back = () => { if (store.Current.Active is { } a && a.Started == started) profiles.Restore(); };
                    result = profile.Name + " profile applied";
                    break;
                case "quiet":
                    if (state.Settings.Quiet) return;
                    store.Commit(state with { Settings = state.Settings with { Quiet = true } });
                    back = () => store.Commit(store.Current with { Settings = store.Current.Settings with { Quiet = false } });
                    result = "Quiet mode is on";
                    break;
                case "awake":
                    if (Power.Awake) return;
                    Power.KeepAwake(true);
                    back = () => Power.KeepAwake(false);
                    result = "Keeping your PC awake";
                    break;
                case "mic":
                    var input = Audio.Read().Input ?? throw new InvalidOperationException("No microphone is connected.");
                    if (input.Muted) return;
                    Audio.Set("device", input.Id, mute: true);
                    back = () => Audio.Set("device", input.Id, mute: false);
                    result = "Microphone muted";
                    break;
                case "focus":
                    if (state.Clock != null) return;
                    store.Commit(Scheduler.Timer(state, "start", "focus", int.Parse(rule.Target), DateTimeOffset.Now));
                    result = rule.Target + " minute focus session started";
                    break;
                default: result = rule.Target; break;
            }
            if (rule.Undo && back != null) undo[rule.Id] = (rule, back);
            Tell(rule.Name, result, rule.Do == "quiet");
        }
        catch (Exception e) { Tell(rule.Name + " could not run", e.Message, false); }
    }

    private void UndoRule(string id)
    {
        if (!undo.Remove(id, out var item)) return;
        try
        {
            item.Undo();
            Tell(item.Rule.Name, "Previous settings restored", false);
        }
        catch (Exception e) { Tell(item.Rule.Name + " could not be undone", e.Message, false); }
    }

    private void Tell(string title, string body, bool silent)
    {
        store.Commit(store.Current.Notify("automation", title, body, DateTimeOffset.Now));
        SyncProfile();
        if (!silent) Announce(store.Current.Alerts[0]);
    }

    // Quiet mode is saved and a muted mic outlives the app, so undo both before leaving.
    private void UndoBeforeQuit()
    {
        foreach (var (id, item) in undo.ToArray())
            if (item.Rule.Do is "quiet" or "mic") { undo.Remove(id); try { item.Undo(); } catch (Exception e) { Debug.WriteLine(e); } }
    }
}
