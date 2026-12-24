using Switchboard.Core;

namespace Switchboard.Windows;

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
        var restore = new RestorePoint(selected.Id, scheme, output?.Volume, output?.Id, input?.Muted, input?.Id,
            state.Settings.Quiet, Power.Awake, DateTimeOffset.Now);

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
        if (preset.KeepAwake) Attempt("sleep settings", () => Power.KeepAwake(previous.WasAwake));

        if (errors.Count != 0)
            throw new InvalidOperationException("Could not restore " + string.Join(", ", errors) + ". Reconnect missing devices and retry.");
        store.Commit(state with
        {
            Active = null, Settings = state.Settings with { Quiet = preset.Quiet.HasValue ? previous.Quiet : state.Settings.Quiet }
        });
    }
}
