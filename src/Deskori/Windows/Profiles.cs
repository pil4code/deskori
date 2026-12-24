using Deskori.Core;

namespace Deskori.Windows;

internal sealed class Profiles(LocalStore store)
{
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
            screens?.DistinctBy(d => Displays.Key(d.Id)).ToDictionary(d => Displays.Key(d.Id), d => d.Brightness!.Value));

        // Write the recovery data before the very first Windows change, even if the app later exits.
        store.Commit(state with
        {
            Active = restore, Settings = state.Settings with { Quiet = selected.Quiet ?? state.Settings.Quiet }
        });
        try
        {
            if (selected.Scheme is { } plan) Power.Choose(plan);
            if (selected.KeepAwake) Power.KeepAwake(true);
            foreach (var screen in screens ?? []) Displays.SetBrightness(screen.Id, selected.Brightness!.Value);
            if (output != null) Audio.Set("device", output.Id, level: selected.Volume);
            if (input != null && !input.Muted) Audio.Set("device", input.Id, mute: true);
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
        if (previous.MicMute is { } muted && previous.InputId != null)
            Attempt("microphone", () => Audio.Set("device", previous.InputId, mute: muted));
        // A display that was unplugged since then keeps its own setting and should not block the rest.
        if (previous.Brightness is { Count: > 0 } levels)
        {
            foreach (var screen in Displays.Read())
                if (levels.TryGetValue(Displays.Key(screen.Id), out int level)) Attempt("brightness", () => Displays.SetBrightness(screen.Id, level));
        }
        if (preset.KeepAwake) Attempt("sleep settings", () => Power.KeepAwake(previous.WasAwake));

        if (errors.Count != 0)
        {
            // Remember only what is still to do, so trying again never undoes changes made in the meantime.
            store.Commit(state with { Active = previous with
            {
                Scheme = errors.Contains("power plan") ? previous.Scheme : null,
                Volume = errors.Contains("output volume") ? previous.Volume : null,
                MicMute = errors.Contains("microphone") ? previous.MicMute : null,
                Brightness = errors.Contains("brightness") ? previous.Brightness : null
            } });
            throw new InvalidOperationException("Could not restore " + string.Join(", ", errors.Distinct()) + ". Reconnect missing devices and retry.");
        }
        store.Commit(state with
        {
            Active = null, Settings = state.Settings with { Quiet = preset.Quiet.HasValue ? previous.Quiet : state.Settings.Quiet }
        });
    }
}
