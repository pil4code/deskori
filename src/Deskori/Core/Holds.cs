namespace Deskori.Core;

/// <summary>A change an automation rule will take back. Saved, so a restart or crash cannot strand it.</summary>
/// <param name="Device">The device that started the rule. Paired Bluetooth devices keep a second entry while away.</param>
/// <param name="Target">The microphone ID, or the start time of the profile.</param>
public record Hold(string RuleId, string Name, string When, string Value, string Do, string Target = "", bool Failed = false, string Device = "");

public static class Holds
{
    private static bool Same(Hold a, Hold b) => a.Do == b.Do && a.Target == b.Target;

    /// <summary>Another rule may join a change that a rule made, but never one the person made.</summary>
    public static bool Shared(Workspace s, string what, string target = "") => s.Holds.Any(h => h.Do == what && h.Target == target);

    /// <summary>The active profile switched this on. A rule that also needs it must outlast the profile.</summary>
    public static bool FromProfile(Workspace s, string what, string target = "") =>
        s.Active is { } active && s.Presets.FirstOrDefault(p => p.Id == active.ProfileId) is { } profile && what switch
        {
            "quiet" => profile.Quiet == true && !active.Quiet,
            "awake" => profile.KeepAwake && !active.WasAwake,
            "mic" => profile.MicMute == true && active.MicMute == false && active.InputId == target,
            _ => false
        };

    public static Workspace Add(Workspace s, Hold hold) => s with { Holds = [.. s.Holds.Where(h => h.RuleId != hold.RuleId), hold] };

    /// <summary>A rule without undo makes the change permanent, so earlier rules no longer take it back.</summary>
    public static Workspace Forget(Workspace s, string what, string target = "") =>
        s with { Holds = s.Holds.Where(h => h.Do != what || h.Target != target).ToArray() };

    /// <summary>
    /// Removes a hold. Release is true when the setting should really be switched off now: no other rule needs it
    /// and the active profile does not either. The profile's restore point stops remembering the rule's change.
    /// </summary>
    public static (Workspace Next, bool Release) Remove(Workspace s, Hold hold)
    {
        s = s with { Holds = s.Holds.Where(h => h.RuleId != hold.RuleId).ToArray() };
        if (s.Holds.Any(h => Same(h, hold))) return (s, false);
        if (hold.Do == "profile") return (s, s.Active != null && Stamp(s.Active) == hold.Target);
        var profile = s.Active is { } a ? s.Presets.FirstOrDefault(p => p.Id == a.ProfileId) : null;
        bool needed = hold.Do switch
        {
            "quiet" => profile?.Quiet == true,
            "awake" => profile?.KeepAwake == true,
            "mic" => profile?.MicMute == true && s.Active!.InputId == hold.Target,
            _ => false
        };
        if (s.Active is { } active) s = s with
        {
            Active = hold.Do switch
            {
                "quiet" => active with { Quiet = false },
                "awake" => active with { WasAwake = false },
                "mic" when active.InputId == hold.Target => active with { MicMute = false },
                _ => active
            }
        };
        if (hold.Do == "quiet" && !needed) s = s with { Settings = s.Settings with { Quiet = false } };
        return (s, !needed);
    }

    public static string Stamp(RestorePoint point) => point.Started.ToString("O");
}
