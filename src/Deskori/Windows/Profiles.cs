using Deskori.Core;

namespace Deskori.Windows;

internal sealed class Profiles(LocalStore store)
{
    /// <summary>Reports a display that did not accept its brightness. Raised where the profile was changed.</summary>
    public event Action<Exception>? Problem;
    /// <summary>Ends when all brightness changes asked for so far are done.</summary>
    public Task Idle { get; private set; } = Task.CompletedTask;

    // Counts manual changes per display, so queued work never overrides what someone chose meanwhile.
    private readonly System.Collections.Concurrent.ConcurrentDictionary<string, int> manual = new();

    // Displays can take seconds to answer, so they are changed in order in the background.
    private async Task<(int Done, List<string> Failed)> Dim(Task earlier, Dictionary<string, int>? levels, int everywhere = 0, bool restoring = false, bool quiet = false)
    {
        var before = manual.ToDictionary();
        bool Overruled(string key) => manual.GetValueOrDefault(key) != before.GetValueOrDefault(key);
        await earlier;
        List<string> failed = [];
        HashSet<string> done = [];
        int skipped = 0; // chosen by hand meanwhile
        try
        {
            await Task.Run(() =>
            {
                int level;
                foreach (var screen in Displays.Read())
                    if (Overruled(Displays.Key(screen.Id))) skipped++;
                    else if (levels == null ? (level = everywhere) >= 0 && screen.Brightness != null : levels.TryGetValue(Displays.Key(screen.Id), out level))
                        try { Displays.EnsureBrightness(screen.Id, level, () => Overruled(Displays.Key(screen.Id))); done.Add(Displays.Key(screen.Id)); }
                        catch (Exception e) when (e is InvalidOperationException or System.Management.ManagementException) { failed.Add(screen.Name); }
            });
        }
        catch (Exception e) { System.Diagnostics.Debug.WriteLine(e); failed.Add("a display"); }
        try
        {
            // A display that is off or unplugged stays on the list for when it returns.
            if ((restoring || levels == null) && store.Current.Dimmed is { } waiting)
            {
                var left = waiting.Where(d => !(done.Contains(d.Key) && (levels == null || levels.GetValueOrDefault(d.Key) == d.Value))).ToDictionary();
                store.Keep(store.Current with { Dimmed = left.Count > 0 ? left : null });
            }
            if (failed.Count > 0 && !quiet) Problem?.Invoke(new InvalidOperationException($"Could not {(restoring ? "restore" : "set")} the brightness of {string.Join(" and ", failed)}. You can set it in Displays."));
        }
        catch (Exception e) { System.Diagnostics.Debug.WriteLine(e); }
        return (done.Count + skipped, failed);
    }

    private static Dictionary<string, int>? Pending(Dictionary<string, int>? older, Dictionary<string, int>? newer)
    {
        if (older == null || newer == null) return newer ?? older;
        var both = new Dictionary<string, int>(older);
        foreach (var (display, level) in newer) both[display] = level;
        return both;
    }

    private static Dictionary<string, int>? Without(Dictionary<string, int>? waiting, Dictionary<string, int>? taken)
    {
        if (waiting == null || taken == null) return waiting;
        var left = waiting.Where(d => !taken.ContainsKey(d.Key)).ToDictionary();
        return left.Count > 0 ? left : null;
    }

    /// <summary>Someone set this display by hand, so nothing should change it back later.</summary>
    public void Chosen(string id)
    {
        manual.AddOrUpdate(Displays.Key(id), 1, (_, n) => n + 1);
        if (store.Current.Dimmed is not { } waiting || !waiting.ContainsKey(Displays.Key(id))) return;
        var left = waiting.Where(d => d.Key != Displays.Key(id)).ToDictionary();
        store.Keep(store.Current with { Dimmed = left.Count > 0 ? left : null });
    }

    /// <summary>Finishes a brightness restore that was cut short by quitting or by a display that was off.</summary>
    public void Resume(bool quiet = false)
    {
        if (store.Current.Dimmed is { } levels) Idle = Dim(Idle, levels, restoring: true, quiet: quiet);
    }

    /// <summary>Changes every display that allows it.</summary>
    public async Task SetBrightness(int level)
    {
        var change = Dim(Idle, null, level, quiet: true);
        Idle = change;
        var (done, failed) = await change;
        if (failed.Count > 0) throw new InvalidOperationException("Could not set the brightness of " + string.Join(" and ", failed) + ".");
        if (done == 0) throw new InvalidOperationException("None of your displays accept brightness changes.");
    }

    private bool starting;
    public async Task Start(string id)
    {
        if (starting) throw new InvalidOperationException("Another profile is still being applied. Try again in a moment.");
        starting = true;
        try
        {
            bool dims = store.Current.Presets.SingleOrDefault(x => x.Id == id)?.Brightness != null;
            Activate(id, dims ? await Task.Run(Displays.Read) : []);
        }
        finally { starting = false; }
    }

    private void Activate(string id, DisplayInfo[] displays)
    {
        var state = store.Current;
        if (state.Active != null) throw new InvalidOperationException("Restore the active profile before starting another.");
        var selected = state.Presets.Single(x => x.Id == id);
        var audio = selected.Volume != null || selected.MicMute == true ? Audio.Read() : null;
        var output = selected.Volume == null ? null : audio?.Output ?? throw new InvalidOperationException("Connect a default output device first.");
        var input = selected.MicMute != true ? null : audio?.Input ?? throw new InvalidOperationException("Connect a default microphone first.");
        var scheme = selected.Scheme.HasValue ? Power.Current() : null;
        if (selected.Scheme.HasValue && scheme == null) throw new InvalidOperationException("The active power scheme is unavailable.");
        var screens = selected.Brightness == null ? null : displays.Where(d => d.Brightness != null).ToArray();
        if (screens is { Length: 0 }) throw new InvalidOperationException("None of your displays accept brightness changes.");
        var restore = new RestorePoint(selected.Id, scheme, output?.Volume, output?.Id, input?.Muted, input?.Id,
            state.Settings.Quiet, Power.Awake, DateTimeOffset.Now,
            screens?.DistinctBy(d => Displays.Key(d.Id)).ToDictionary(d => Displays.Key(d.Id),
                // A restore may still be on its way to this display. Its old level is the one to come back to.
                d => state.Dimmed?.TryGetValue(Displays.Key(d.Id), out int old) == true ? old : d.Brightness!.Value));

        // Write the recovery data before the very first Windows change, even if the app later exits.
        store.Commit(state with
        {
            // The new restore point now remembers any level still waiting to be put back.
            Dimmed = Without(state.Dimmed, restore.Brightness), Active = restore, Settings = state.Settings with { Quiet = selected.Quiet ?? state.Settings.Quiet }
        });
        try
        {
            if (selected.Scheme is { } plan) Power.Choose(plan);
            if (selected.KeepAwake) Power.KeepAwake(true);
            if (output != null) Audio.Set("device", output.Id, level: selected.Volume);
            if (input != null && !input.Muted) Audio.Set("device", input.Id, mute: true);
            if (restore.Brightness is { } old) Idle = Dim(Idle, old.ToDictionary(d => d.Key, _ => selected.Brightness!.Value));
        }
        catch (Exception error)
        {
            try { Restore(); }
            catch { throw new InvalidOperationException("Some settings could not be restored. Reconnect missing devices and choose Restore."); }
            throw new InvalidOperationException("Profile could not start. Previous settings restored. " + error.Message);
        }
    }

    public void Restore()
    {
        var state = store.Current;
        if (state.Active is not { } previous) return;
        var preset = state.Presets.Single(p => p.Id == previous.ProfileId);
        List<string> errors = [];
        void Attempt(string name, Action action)
        {
            try { action(); } catch { errors.Add(name); }
        }
        if (previous.Scheme is { } scheme) Attempt("power plan", () => Power.Choose(scheme));
        if (previous.Volume is { } volume && previous.OutputId != null)
            Attempt("output volume", () => Audio.Set("device", previous.OutputId, level: volume));
        // A rule that still needs one of these keeps it on. Its own undo switches it off later.
        if (previous.MicMute is { } muted && previous.InputId != null && (muted || !Holds.Shared(state, "mic", previous.InputId)))
            Attempt("microphone", () => Audio.Set("device", previous.InputId, mute: muted));
        if (preset.KeepAwake && !previous.SleepDone && !Holds.Shared(state, "awake")) Attempt("sleep settings", () => Power.KeepAwake(previous.WasAwake));

        if (errors.Count != 0)
        {
            // Remember only what is still to do, so trying again never undoes changes made in the meantime.
            store.Keep(state with { Dimmed = Pending(state.Dimmed, previous.Brightness), Active = previous with
            {
                Scheme = errors.Contains("power plan") ? previous.Scheme : null,
                Volume = errors.Contains("output volume") ? previous.Volume : null,
                MicMute = errors.Contains("microphone") ? previous.MicMute : null,
                Brightness = null,
                SleepDone = !errors.Contains("sleep settings")
            } });
            if (previous.Brightness != null) Resume();
            throw new InvalidOperationException("Could not restore " + string.Join(", ", errors.Distinct()) + ". Reconnect missing devices and retry.");
        }
        store.Keep(state with
        {
            Active = null, Dimmed = Pending(state.Dimmed, previous.Brightness),
            Settings = state.Settings with { Quiet = preset.Quiet.HasValue ? previous.Quiet || Holds.Shared(state, "quiet") : state.Settings.Quiet }
        });
        if (previous.Brightness != null) Resume();
    }
}
