using Switchboard.Core;
using System.Text.Json;

int passes = 0;
void Check(bool ok, string description)
{
    if (!ok) throw new Exception(description);
    Console.WriteLine("PASS  " + description);
    passes++;
}
void Reject(Action action, string description)
{
    try { action(); }
    catch (Exception ex) when (ex is InvalidOperationException or ArgumentException or JsonException)
    {
        Check(true, description);
        return;
    }
    throw new Exception("Invalid request accepted: " + description);
}
var start = new DateTimeOffset(2026, 12, 18, 8, 0, 0, TimeSpan.Zero);
Workspace Change(Workspace state, string type, object data) => Changes.Apply(state, type, JsonSerializer.SerializeToElement(data), start);
var ws = new Workspace();
var due = start.AddMinutes(2);
Reject(() => Change(ws, "reminder.save", new { title = "Past", due = start, repeat = "none" }), "reject past dates");
Reject(() => Change(ws, "reminder.save", new { title = "  ", due, repeat = "none" }), "reject empty reminders");
ws = Change(ws, "reminder.save", new { title = "Stand up", due, repeat = "none" });
var id = ws.Reminders.Single().Id;
Check(ReferenceEquals(ws, Scheduler.Tick(ws, due.AddSeconds(-1))), "idle tick does no disk work");
ws = Scheduler.Tick(ws, due);
Check(ws.Reminders.Single().Fired && ws.Alerts.Single().Related == id, "fire at due time");
Check(Scheduler.Tick(ws, due.AddDays(1)).Alerts.Length == 1, "missed ticks never duplicate a single alert");
ws = Changes.Apply(ws, "reminder.snooze", JsonSerializer.SerializeToElement(new { id, minutes = 10 }), due);
Check(ws.Alerts.Single().Read && Scheduler.Tick(ws, due.AddMinutes(9)).Alerts.Length == 1, "snooze reads the old alert");
ws = Scheduler.Tick(ws, due.AddMinutes(10));
Check(ws.Alerts.Length == 2 && ws.Reminders.Single().SnoozeUntil == null, "wake exactly once after snooze");
ws = Change(ws, "reminder.done", new { id });
Check(ws.Reminders.Single().Done && ws.Alerts.All(a => a.Read), "completion marks related alerts read");
ws = Change(ws, "alert.clear", new { });
Check(ws.Alerts.Length == 0, "clear read alerts");
ws = Change(ws, "reminder.delete", new { id });
Check(ws.Reminders.Length == 0, "delete a reminder");
Check(Scheduler.Next(due, due, "weekdays", TimeZoneInfo.Utc) == due.AddDays(3), "Friday rolls to Monday");
Check(Scheduler.Next(due, due.AddDays(90), "weekly", TimeZoneInfo.Utc) == due.AddDays(91), "preserve weekday after long absence");
var eastern = TimeZoneInfo.FindSystemTimeZoneById("Eastern Standard Time");
var winter = new DateTimeOffset(2026, 3, 7, 9, 0, 0, TimeSpan.FromHours(-5));
var spring = Scheduler.Next(winter, winter, "daily", eastern);
Check(spring.Hour == 9 && (spring - winter).TotalHours == 23, "preserve local time across spring transition");
Check(Scheduler.Next(winter.AddMinutes(-390), winter, "daily", eastern).Hour == 3, "handle nonexistent local times");
var autumn = new DateTimeOffset(2026, 10, 31, 9, 0, 0, TimeSpan.FromHours(-4));
Check((Scheduler.Next(autumn, autumn, "daily", eastern) - autumn).TotalHours == 25, "preserve local time across fall transition");
ws = Change(ws, "reminder.save", new { title = "Daily", due, repeat = "daily" });
ws = Scheduler.Tick(ws, due.AddDays(7), TimeZoneInfo.Utc);
Check(ws.Reminders.Single().Due == due.AddDays(8) && ws.Alerts.Length == 1, "coalesce missed recurrences");
var timer = Scheduler.Timer(ws, "start", "focus", 25, start);
timer = Scheduler.Timer(timer, "pause", "", 0, start.AddMinutes(15));
Check(timer.Clock is { Remaining: 600, End: null }, "pause saves remaining time");
timer = Scheduler.Timer(timer, "resume", "", 0, start.AddMinutes(30));
timer = Scheduler.Tick(timer, start.AddMinutes(41));
Check(timer.Clock == null && timer.Sessions.Single().Seconds == 1500, "focus completes once after resuming");
Check(Scheduler.Tick(timer, start.AddMinutes(42)).Sessions.Length == 1, "completed focus sessions stay unique");
Reject(() => Change(ws, "timer", new { action = "start", mode = "focus", minutes = 0 }), "reject invalid timer");
ws = Change(ws, "note.save", new { title = "Task", body = "Line 1\nLine 2", pinned = true });
ws = Change(ws, "note.save", new { id = ws.Notes[0].Id, title = "Task", body = "✓ updated", pinned = false });
Check(ws.Notes.Length == 1 && ws.Notes.Single().Body == "✓ updated", "edit notes in place");
Reject(() => Change(ws, "preset.save", new { name = "Loud", color = "aqua", volume = 101 }), "validate profile levels");
Reject(() => Change(ws, "preset.save", new { name = "Mic", color = "iris", micMute = false }), "prevent profile microphone unmute");
ws = ws with { Shortcuts = [new("game", "Game", "test.exe", "play")] };
ws = Change(ws, "preset.delete", new { id = "play" });
Check(ws.Shortcuts[0].ProfileId == null, "deleting profiles clears launcher links");
for (int i = 0; i < 250; i++) ws = ws.Notify("system", i.ToString(), "", start);
Check(ws.Alerts.Length == 200 && ws.Alerts[0].Title == "249", "notification history stays bounded");
var directory = Path.Combine(Path.GetTempPath(), "switchboard-test-" + Guid.NewGuid().ToString("N"));
var store = new LocalStore(directory);
store.Commit(ws);
store.Commit(ws with { Notes = [] });
Check(new LocalStore(directory).Current.Notes.Length == 0, "reopen committed workspace");
File.WriteAllText(Path.Combine(directory, "workspace.json"), "{");
var backup = new LocalStore(directory).Current;
Check(backup.Notes.Single().Body == "✓ updated" && backup.Alerts[0].Title == "Workspace recovered", "recover last valid workspace after damage");
var steam = Path.Combine(directory, "Steam");
var steamApps = Path.Combine(steam, "steamapps");
var library = Path.Combine(directory, "More Games");
Directory.CreateDirectory(steamApps);
Directory.CreateDirectory(Path.Combine(library, "steamapps"));
File.WriteAllText(Path.Combine(steamApps, "libraryfolders.vdf"), "\"path\" \"" + library.Replace(@"\", @"\\") + "\"");
File.WriteAllText(Path.Combine(library, "steamapps", "appmanifest_42.acf"), "\"appid\" \"42\"\n\"name\" \"Local Game\"");
File.WriteAllText(Path.Combine(steamApps, "appmanifest_34.acf"), "\"appid\" \"47\"\n\"name\" \"Not a match\"");
File.WriteAllText(Path.Combine(steamApps, "appmanifest_228980.acf"), "\"appid\" \"228980\"\n\"name\" \"Shared runtime\"");
Check(SteamCatalog.Scan(steam).Single() == new SteamEntry(42, "Local Game"), "read secondary Steam library, reject mismatched entries and runtimes");
Check(SteamCatalog.IsTarget(SteamCatalog.Target(123), out var gameId) && gameId == 123, "numeric Steam game links");
Check(!SteamCatalog.IsTarget("steam://rungameid/123 -extra", out _) && !SteamCatalog.IsTarget("steam://install/3", out _), "reject unrecognized launcher actions");
Console.WriteLine($"{passes} checks passed.");
