namespace Deskori.Core;

/// <summary>Puts the PC to sleep or shuts it down later. Kept in memory only, so a restart always cancels it.</summary>
/// <param name="Action">sleep or shutdown</param>
public record SleepTimer(string Action, DateTimeOffset At, bool Warned = false)
{
    public enum Signal { None, Warn, Run, Missed }
    public static readonly TimeSpan Notice = TimeSpan.FromMinutes(1);

    public static SleepTimer Start(string action, int minutes, DateTimeOffset now)
    {
        if (action is not ("sleep" or "shutdown")) throw new ArgumentException("Choose sleep or shut down.");
        if (minutes is < 2 or > 720) throw new ArgumentException("Choose a time from 2 minutes to 12 hours.");
        return new(action, now.AddMinutes(minutes));
    }

    /// <summary>The PC may have slept past the end, or its clock may have changed. Then nothing happens, however late it is.</summary>
    public static (SleepTimer? Next, Signal Signal) Step(SleepTimer? timer, DateTimeOffset now)
    {
        if (timer == null) return (null, Signal.None);
        if (now - timer.At > TimeSpan.FromSeconds(30)) return (null, Signal.Missed);
        if (now >= timer.At) return timer.Warned ? (null, Signal.Run) : (timer with { At = now + Notice, Warned = true }, Signal.Warn);
        return !timer.Warned && timer.At - now <= Notice ? (timer with { Warned = true }, Signal.Warn) : (timer, Signal.None);
    }
}
