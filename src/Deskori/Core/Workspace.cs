using System.Text.Json;

namespace Deskori.Core;

public record Preferences(
    bool CloseToTray = true,
    bool Banners = true,
    bool DeviceAlerts = true,
    bool Quiet = false,
    bool Hotkey = false,
    bool Use24Hour = false,
    bool ReducedMotion = false,
    string Accent = "iris",
    string Theme = "dark",
    int FocusMinutes = 25,
    int BreakMinutes = 5,
    bool ClipboardHistory = true,
    bool ClipboardImages = false,
    string[]? Hotkeys = null,
    string[]? Widgets = null,
    string[]? Tiles = null,
    bool HealthAlerts = true,
    string[]? Favorites = null);

/// <param name="At">Its own time of day, while the next one had to move because the clocks change.</param>
public record Reminder(string Id, string Title, DateTimeOffset Due, string Repeat,
    bool Done = false, bool Fired = false, DateTimeOffset? SnoozeUntil = null, TimeSpan? At = null);
public record Note(string Id, string Title, string Body, bool Pinned, DateTimeOffset Updated);
public record Alert(string Id, string Kind, string Title, string Body, DateTimeOffset At, string? Related = null, bool Read = false);
public record FocusClock(string Mode, int Seconds, int Remaining, DateTimeOffset? End);
public record Session(string Mode, int Seconds, DateTimeOffset At);
public record Shortcut(string Id, string Name, string Target, string? ProfileId = null, string? Icon = null);
public record Preset(string Id, string Name, string Color, Guid? Scheme = null, int? Volume = null,
    bool? MicMute = null, bool? Quiet = null, bool KeepAwake = false, int? Brightness = null);
public record RestorePoint(string ProfileId, Guid? Scheme, int? Volume, string? OutputId, bool? MicMute,
    string? InputId, bool Quiet, bool WasAwake, DateTimeOffset Started, Dictionary<string, int>? Brightness = null, bool SleepDone = false);

public record Workspace
{
    public int Version { get; init; } = 1;
    /// <summary>Brightness still to be put back after a profile. Saved, so quitting early cannot leave a display dimmed.</summary>
    public Dictionary<string, int>? Dimmed { get; init; }
    public Preferences Settings { get; init; } = new();
    public Reminder[] Reminders { get; init; } = [];
    public Note[] Notes { get; init; } = [];
    public Sticky[] Stickies { get; init; } = [];
    public Alert[] Alerts { get; init; } = [];
    public FocusClock? Clock { get; init; }
    public Session[] Sessions { get; init; } = [];
    public string[] Pins { get; init; } = [];
    public Dictionary<string, string> PinNames { get; init; } = [];
    public Shortcut[] Shortcuts { get; init; } = [];
    public Preset[] Presets { get; init; } = [
        new("play", "Gaming", "iris", Quiet: true, KeepAwake: true),
        new("deep", "Deep work", "aqua", MicMute: true, Quiet: true),
        new("night", "Late night", "peach", Volume: 15, MicMute: true)
    ];
    public Rule[] Rules { get; init; } = [];
    public Hold[] Holds { get; init; } = [];
    public string[] Colors { get; init; } = [];
    public WindowLayout[] Layouts { get; init; } = [];
    public Habit[] Habits { get; init; } = [];
    public TaskBook Tasks { get; init; } = new();
    public ClockSet Clocks { get; init; } = new();
    public BillBook Bills { get; init; } = new();
    public Snippet[] Snippets { get; init; } = [];
    public TidySet Tidy { get; init; } = new();
    public RecorderChoices Recorder { get; init; } = new();
    public RestorePoint? Active { get; init; }

    public static string Id() => Guid.NewGuid().ToString("N");
    public Workspace Notify(string kind, string title, string body, DateTimeOffset at, string? related = null) =>
        this with { Alerts = [new(Id(), kind, title, body, at, related), .. Alerts.Take(199)] };

    public static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        MaxDepth = 16
    };
}
