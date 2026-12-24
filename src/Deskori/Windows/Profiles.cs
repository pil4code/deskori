using Deskori.Core;

namespace Deskori.Windows;

internal sealed class Profiles(LocalStore store)
{
    /// <summary>Reports a display that did not accept its brightness. Raised where the profile was changed.</summary>
    public event Action<Exception>? Problem;
    /// <summary>Ends when all brightness changes asked for so far are done.</summary>
    public Task Idle { get; private set; } = Task.CompletedTask;

    // Displays can take seconds to answer, so they are changed in order in the background.
    private async Task Dim(Task earlier, Dictionary<string, int>? levels, int everywhere = 0, bool restoring = false)
    {
        await earlier;
        List<string> failed = [];
        try
        {
            await Task.Run(() =>
            {
                int level;
                // A display that was unplugged since then keeps its own setting.
                foreach (var screen in Displays.Read())
                    if (levels == null ? (level = everywhere) >= 0 && screen.Brightness != null : levels.TryGetValue(Displays.Key(screen.Id), out level))
                        try { Displays.SetBrightness(screen.Id, level); }
                        catch (Exception e) when (e is InvalidOperationException or System.Management.ManagementException) { failed.Add(screen.Name); }
            });
        }
        catch (Exception e) { System.Diagnostics.Debug.WriteLine(e); failed.Add("a display"); }
        try
        {
            // One try per restore: never change a display again later, when the person may have set it.
            if (restoring && ReferenceEquals(store.Current.Dimmed, levels)) store.Commit(store.Current with { Dimmed = null });
            if (failed.Count > 0) Problem?.Invoke(new InvalidOperationException($"Could not {(restoring ? "restore" : "set")} the brightness of {string.Join(" and ", failed)}. You can set it in Displays."));
        }
        catch (Exception e) { System.Diagnostics.Debug.WriteLine(e); }
    }

    /// <summary>Finishes a brightness restore that was cut short by quitting.</summary>
    public void Resume()
    {
        if (store.Current.Dimmed is { } levels) Idle = Dim(Idle, levels, restoring: true);
    }

    /// <summary>Changes every display that allows it.</summary>
    public void SetBrightness(int level) => Idle = Dim(Idle, null, level);

    public void Activate(string id)
    {
        var state = store.Current;
        if (state.Active != null) throw new InvalidOperationException("Restore the active profile before starting another.");
        var selected = state.Presets.Single(x => x.Id == id);
        var audio = selected.Volume != null || selected.MicMute == true ? Audio.Read() : null;
        var output = selected.Volume == null ? null : audio?.Output ?? throw new InvalidOperationException("Connect a default output device first.");
        var input = selected.MicMute != true ? null : audio?.Input ?? throw new InvalidOperationException("Connect a default microphone first.");
        var scheme = selected.Scheme.HasValue ? Power.Current() : null;
        if (selected.Scheme.HasValue && scheme == null) throw new InvalidOperationException("The active power scheme is unavailable.");
        var screens = selected.Brightness == null ? null : Displays.Read().Where(d => d.Brightness != null).ToArray();
        if (screens is { Length: 0 }) throw new InvalidOperationException("None of your displays accept brightness changes.");
        var restore = new RestorePoint(selected.Id, scheme, output?.Volume, output?.Id, input?.Muted, input?.Id,
            state.Settings.Quiet, Power.Awake, DateTimeOffset.Now,
            screens?.DistinctBy(d => Displays.Key(d.Id)).ToDictionary(d => Displays.Key(d.Id),
                // A restore may still be on its way to this display. Its old level is the one to come back to.
                d => state.Dimmed?.TryGetValue(Displays.Key(d.Id), out int old) == true ? old : d.Brightness!.Value));

        // Write the recovery data before the very first Windows change, even if the app later exits.
        store.Commit(state with
        {
            Active = restore, Settings = state.Settings with { Quiet = selected.Quiet ?? state.Settings.Quiet }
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
            store.Commit(state with { Dimmed = previous.Brightness ?? state.Dimmed, Active = previous with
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
        store.Commit(state with
        {
            Active = null, Dimmed = previous.Brightness ?? state.Dimmed,
            Settings = state.Settings with { Quiet = preset.Quiet.HasValue ? previous.Quiet || Holds.Shared(state, "quiet") : state.Settings.Quiet }
        });
        if (previous.Brightness != null) Resume();
    }
}
