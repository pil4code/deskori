using Deskori.Core;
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
    catch (Exception ex) when (ex is InvalidOperationException or ArgumentException or JsonException or InvalidDataException)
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
var skipped = new Workspace { Reminders = [new("early", "Early", winter.AddMinutes(-390), "daily")] };
skipped = Scheduler.Tick(skipped, winter, eastern);
Check(skipped.Reminders[0].Due.Hour == 3, "a daily reminder in the skipped hour comes at the first valid minute");
skipped = Scheduler.Tick(skipped, skipped.Reminders[0].Due, eastern);
Check(skipped.Reminders[0].Due.TimeOfDay == new TimeSpan(2, 30, 0), "and goes back to its own time the next day");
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
var list = Change(ws, "note.save", new { id = ws.Notes[0].Id, title = "Task", body = "Buy\n- [ ] milk\n- [x] tea", pinned = false });
list = Change(list, "note.check", new { id = list.Notes[0].Id, line = 1 });
list = Change(list, "note.check", new { id = list.Notes[0].Id, line = 2 });
Check(list.Notes[0].Body == "Buy\n- [x] milk\n- [ ] tea", "tick and untick list items");
Reject(() => Change(list, "note.check", new { id = list.Notes[0].Id, line = 0 }), "refuse to tick a line that is not a list item");
Reject(() => Change(ws, "preset.save", new { name = "Loud", color = "aqua", volume = 101 }), "validate profile levels");
Reject(() => Change(ws, "preset.save", new { name = "Mic", color = "iris", micMute = false }), "prevent profile microphone unmute");
ws = ws with { Shortcuts = [new("game", "Game", "test.exe", "play")] };
ws = Change(ws, "preset.delete", new { id = "play" });
Check(ws.Shortcuts[0].ProfileId == null, "deleting profiles clears launcher links");
for (int i = 0; i < 250; i++) ws = ws.Notify("system", i.ToString(), "", start);
Check(ws.Alerts.Length == 200 && ws.Alerts[0].Title == "249", "notification history stays bounded");
var directory = Path.Combine(Path.GetTempPath(), "deskori-test-" + Guid.NewGuid().ToString("N"));
var store = new LocalStore(directory);
store.Commit(ws);
store.Commit(ws with { Notes = [] });
Check(new LocalStore(directory).Current.Notes.Length == 0, "reopen committed workspace");
var before = store.Current;
using (File.Open(Path.Combine(directory, "workspace.json"), FileMode.Open, FileAccess.Read, FileShare.None))
{
    store.Keep(before with { Pins = ["kept"] });
    Check(store.Unsaved && store.Current.Pins.Length == 1 && !store.Save(), "background changes survive a failed save");
}
Check(store.Save() && !store.Unsaved && new LocalStore(directory).Current.Pins.Length == 1, "and are saved once the disk works again");
store.Commit(ws);
store.Commit(before);
File.WriteAllText(Path.Combine(directory, "workspace.json"), "{");
var backup = new LocalStore(directory).Current;
Check(backup.Notes.Single().Body == "✓ updated" && backup.Alerts[0].Title == "Workspace recovered", "recover last valid workspace after damage");
foreach (var file in new[] { "workspace.json", "workspace.json.bak" }) File.WriteAllText(Path.Combine(directory, file), "{");
Check(new LocalStore(directory).Current.Alerts.Single().Title == "Workspace could not be read" && Directory.GetFiles(directory, "*.invalid").Length == 3, "start fresh and keep both files when both are damaged");
File.WriteAllText(Path.Combine(directory, "workspace.json"), """{"version":2,"notes":"new format"}""");
try { _ = new LocalStore(directory); throw new Exception("Opened a newer workspace"); }
catch (InvalidDataException) { Check(File.Exists(Path.Combine(directory, "workspace.json")), "leave a newer workspace untouched"); }
File.Delete(Path.Combine(directory, "workspace.json"));
var exported = Path.Combine(directory, "backup.json");
var mine = new Workspace { Notes = [new("n", "Kept", "Body", false, start)], Active = new("play", null, null, null, null, null, false, false, start) };
LocalStore.Export(mine, exported);
var imported = LocalStore.Import(exported, new Workspace());
Check(imported.Notes.Single().Title == "Kept" && imported.Active == null, "back up and restore without the running profile");
Check(LocalStore.Import(exported, mine with { Presets = [new("play", "Mine", "iris", Quiet: true)] }).Presets.Count(p => p is { Id: "play", Name: "Mine" }) == 1, "restoring keeps the profile in use");
File.WriteAllText(exported, """{"version":1,"settings":{"quiet":true},"reminders":[],"notes":[null,{"id":"x"}],"rules":[{"id":"r","name":"Bad","enabled":true,"when":"app","value":"a","do":"launch"}],"presets":[{"id":"p","name":"Loud","color":"iris","volume":900}],"colors":["red;","#112233"]}""");
var repaired = LocalStore.Import(exported, new Workspace());
Check(repaired.Notes.Length == 0 && repaired.Rules.Length == 0 && repaired.Presets.Length == 0 && !repaired.Settings.Quiet && repaired.Colors.Single() == "#112233", "drop invalid parts of a backup");
LocalStore.Export(new Workspace { Notes = [new("n", "First", "", false, start), new("n", "Again", "", false, start)], Reminders = [new("r", "One", start, "none"), new("r", "Two", start, "none")] }, exported);
Check(LocalStore.Import(exported, new Workspace()) is { Notes: [{ Title: "First" }], Reminders: [{ Title: "One" }] }, "two items with one ID in a backup become one");
File.WriteAllText(exported, """{"name":"demo","private":true}""");
Reject(() => LocalStore.Import(exported, mine), "refuse an unrelated JSON file");
File.WriteAllText(exported, "[1,2]");
Reject(() => LocalStore.Import(exported, new Workspace()), "refuse a file that is not a backup");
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

var nap = SleepTimer.Start("shutdown", 30, start);
Check(SleepTimer.Step(nap, start.AddMinutes(28)).Signal == SleepTimer.Signal.None, "sleep timer waits");
var (warned, warning) = SleepTimer.Step(nap, start.AddMinutes(29));
Check(warning == SleepTimer.Signal.Warn && SleepTimer.Step(warned, start.AddMinutes(29.5)).Signal == SleepTimer.Signal.None, "sleep timer warns once, a minute before");
Check(SleepTimer.Step(warned, start.AddMinutes(30)) is (null, SleepTimer.Signal.Run), "sleep timer runs once");
Check(SleepTimer.Step(nap, start.AddHours(9)) is (null, SleepTimer.Signal.Missed) && SleepTimer.Step(warned, start.AddHours(9)) is (null, SleepTimer.Signal.Missed), "a PC that slept past the timer never shuts down later");
Check(SleepTimer.Step(nap, start.AddMinutes(30).AddSeconds(5)) is ({ Warned: true }, SleepTimer.Signal.Warn), "never shut down without a warning");
Reject(() => SleepTimer.Start("restart", 30, start), "reject unknown sleep timer actions");
Reject(() => SleepTimer.Start("sleep", 0, start), "reject an immediate shutdown");
var clips = ClipHistory.Add([], "first", "notepad", start);
clips = ClipHistory.Add(clips, "second", null, start);
clips = ClipHistory.Pin(clips, clips[1].Id);
Check(ReferenceEquals(clips, ClipHistory.Add(clips, "second", null, start)), "repeated copies do not rewrite history");
clips = ClipHistory.Add(clips, "first", null, start.AddMinutes(1));
Check(clips.Length == 2 && clips[0] is { Text: "first", Pinned: true, App: "notepad" }, "copying old text moves it to the top and keeps its pin");
for (int i = 0; i < 150; i++) clips = ClipHistory.Add(clips, "item " + i, null, start);
Check(clips.Length == ClipHistory.Limit + 1 && clips.Any(c => c.Pinned), "clipboard history stays bounded and keeps pins");
Check(ReferenceEquals(clips, ClipHistory.Add(clips, "  \n", null, start)) && ReferenceEquals(clips, ClipHistory.Add(clips, new string('a', 100_001), null, start)), "skip blank and huge copies");
Check(ClipHistory.Clear(clips).Single().Text == "first", "clearing keeps pinned clips");

ws = new Workspace();
object Timed(string time, int[] days) => new { name = "Evening", enabled = true, when = "time", value = time, @do = "quiet", target = "", days };
Reject(() => Change(ws, "rule.save", Timed("25:00", [1])), "reject impossible rule times");
Reject(() => Change(ws, "rule.save", Timed("20:00", [])), "reject schedules without days");
Reject(() => Change(ws, "rule.save", new { name = "x", enabled = true, when = "app", value = "a.exe", @do = "profile", target = "gone" }), "reject rules for missing profiles");
Reject(() => Change(ws, "rule.save", new { name = "x", enabled = true, when = "app", value = "a.exe", @do = "launch", target = "cmd" }), "reject unknown rule actions");
Reject(() => Change(ws, "rule.save", new { name = "x", enabled = true, when = "app", value = "a.exe", @do = "volume", target = "101" }), "reject impossible rule levels");
Check(Change(ws, "rule.save", new { name = "x", enabled = true, when = "app", value = "a.exe", @do = "brightness", target = "0", undo = true }).Rules[0] is { Target: "0", Undo: false }, "accept rule levels from zero");
ws = Change(ws, "rule.save", Timed("20:00", [5, 5, 9]));
Check(ws.Rules.Single().Days!.SequenceEqual([5]), "tidy rule days");
var friday = new DateTime(2026, 12, 18, 20, 0, 0);
Check(Automation.DueTimes(ws.Rules, friday.AddSeconds(-1), friday).Length == 1, "run a scheduled rule on time");
Rule Night(string time) => new("n", "Night", true, "time", time, "quiet", Days: [0, 1, 2, 3, 4, 5, 6]);
var springs = new DateTimeOffset(2026, 3, 8, 7, 0, 0, TimeSpan.Zero); // 2:00 jumps to 3:00 in New York
Check(Automation.DueTimes([Night("02:30")], springs.AddSeconds(-1), springs, eastern).Length == 1, "a rule in the skipped hour runs at the first valid minute");
var falls = new DateTimeOffset(2026, 11, 1, 5, 30, 0, TimeSpan.Zero); // 1:30 happens twice
Check(Automation.DueTimes([Night("01:30")], falls.AddSeconds(-1), falls, eastern).Length == 1 &&
      Automation.DueTimes([Night("01:30")], falls.AddHours(1).AddSeconds(-1), falls.AddHours(1), eastern).Length == 0, "a rule in the repeated hour runs once");
Check(Automation.DueTimes(ws.Rules, friday, friday.AddSeconds(1)).Length == 0, "run a scheduled rule once");
Check(Automation.DueTimes(ws.Rules, friday.AddHours(-3), friday.AddHours(2)).Length == 0, "skip schedules missed while asleep");
Check(Automation.DueTimes(ws.Rules, friday.AddDays(1).AddSeconds(-1), friday.AddDays(1)).Length == 0, "respect rule days");
var late = ws.Rules[0] with { Value = "23:58" };
Check(Automation.DueTimes([late], friday.Date.AddHours(23), friday.Date.AddDays(1).AddMinutes(2)).Length == 1, "a short sleep across midnight still runs the rule");
ws = Change(ws, "rule.save", new { name = "Play", enabled = true, when = "app", value = "Game.exe", @do = "profile", target = "play", undo = true });
Check(Automation.AppRules(ws.Rules, new HashSet<string>(["game"], StringComparer.OrdinalIgnoreCase)).Single().Name == "Play", "match apps by process name");
ws = Change(ws, "preset.delete", new { id = "play" });
Check(!ws.Rules[1].Enabled, "deleting a profile pauses its rules");
Reject(() => Change(ws, "rule.toggle", new { id = ws.Rules[1].Id }), "a rule with a deleted profile cannot be turned on");
Check(Change(ws, "rule.delete", new { id = ws.Rules[1].Id }).Rules.Length == 1, "delete a rule");

// Rules, profiles and people can all want the same setting. Whoever is last decides.
Hold Quiet(string id) => new(id, id, "app", id, "quiet");
ws = new Workspace { Settings = new(Quiet: true) };
ws = Holds.Add(Holds.Add(ws, Quiet("a")), Quiet("b"));
var (one, early) = Holds.Remove(ws, Quiet("a"));
Check(!early && one.Settings.Quiet, "keep a shared change while another rule needs it");
var (none, last) = Holds.Remove(one, Quiet("b"));
Check(last && !none.Settings.Quiet && none.Holds.Length == 0, "the last rule takes the change back");
var point = new RestorePoint("play", null, null, null, null, null, true, true, start);
var (during, stop) = Holds.Remove(ws with { Holds = [Quiet("a")], Active = point }, Quiet("a"));
Check(!stop && during.Settings.Quiet && !during.Active!.Quiet, "a profile started later keeps quiet on, then restores it to off");
Check(!Holds.Remove(ws with { Holds = [Quiet("a") with { Do = "awake" }], Active = point }, Quiet("a") with { Do = "awake" }).Next.Active!.WasAwake, "restoring a profile does not bring back a finished keep awake rule");
Check(!Holds.Remove(ws with { Active = point }, new("p", "p", "app", "p", "profile", "another time")).Release, "leave a profile that the person started alone");
var quietly = new Workspace { Presets = [new("q", "Q", "iris", Quiet: true, KeepAwake: true)], Active = new("q", null, null, null, null, null, false, true, start) };
Check(Holds.FromProfile(quietly, "quiet") && !Holds.FromProfile(quietly, "awake") && !Holds.FromProfile(new(), "quiet"), "a rule can outlast a profile, but not the person's own choice");
var picture = new ClipImage("h", 1, 1, "");
Check(ClipHistory.AddImage(ClipHistory.Add([], "later", null, start.AddSeconds(2)), "i", picture, null, start)[1].Image == picture, "a slow picture stays below newer copies");
Check(!Holds.Shared(new Workspace { Settings = new(Quiet: true) }, "quiet"), "never take over quiet mode the person turned on");

var junk = Path.Combine(directory, "junk");
var outside = Path.Combine(directory, "outside");
Directory.CreateDirectory(Path.Combine(junk, "old", "deep"));
Directory.CreateDirectory(outside);
string oldFile = Path.Combine(junk, "old", "deep", "a.tmp"), newFile = Path.Combine(junk, "new.tmp"), locked = Path.Combine(junk, "locked.tmp"), safe = Path.Combine(outside, "keep.txt");
foreach (var file in new[] { oldFile, newFile, locked, safe }) File.WriteAllText(file, "12345");
foreach (var file in new[] { oldFile, locked, safe }) { File.SetCreationTimeUtc(file, DateTime.UtcNow.AddDays(-9)); File.SetLastWriteTimeUtc(file, DateTime.UtcNow.AddDays(-9)); }
Check(FileCare.Measure(junk, DateTime.UtcNow.AddDays(-2)) == new Usage(0, 0), "an old file that arrived today is not junk");
foreach (var file in new[] { oldFile, locked, safe }) FileAge.Set(file, DateTime.UtcNow.AddDays(-9));
using (var link = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("cmd.exe", $"/c mklink /J \"{Path.Combine(junk, "link")}\" \"{outside}\"") { CreateNoWindow = true })!) link.WaitForExit();
Check(Directory.Exists(Path.Combine(junk, "link")), "link fixture exists");
var cutoff = DateTime.UtcNow.AddDays(-2);
Check(FileCare.Measure(junk, cutoff) == new Usage(10, 2), "measure only old files and never follow links");
using (File.Open(locked, FileMode.Open, FileAccess.Read, FileShare.None))
    Check(FileCare.Clean(junk, cutoff) == new Usage(5, 1), "report only what was removed");
Check(File.Exists(safe) && File.Exists(newFile) && File.Exists(locked) && !File.Exists(oldFile), "cleanup keeps linked, new and in-use files");
Check(FileCare.Measure(@"C:\", cutoff) == new Usage(0, 0) && FileCare.Clean("relative", cutoff) == new Usage(0, 0), "never clean a drive root or relative path");
File.WriteAllText(newFile, new string('x', 50));
var largest = FileCare.Largest(directory, 1, 20, CancellationToken.None, outside);
Check(largest.Length == 1 && largest[0].Size >= 50, "find the largest files");
try { FileCare.Largest(directory, 1, 1, new CancellationToken(true)); throw new Exception("Scan ignored cancel"); }
catch (OperationCanceledException) { Check(true, "stop a file scan"); }
TrendChecks.Run(Check);
CapturesChecks.Run(Check, Reject);
Directory.Delete(Path.Combine(junk, "link"));
Directory.Delete(directory, true);
WindowsChecks.Run(Check, Reject);
RuleChecks.Run(Check, Reject);
NetworkCheckChecks.Run(Check);
HabitsChecks.Run(Check, Reject);
TasksChecks.Run(Check, Reject);
BillsChecks.Run(Check, Reject);
StickiesChecks.Run(Check, Reject);
ClockChecks.Run(Check, Reject);
TextToolsChecks.Run(Check, Reject);
FilesChecks.Run(Check, Reject);
UsageChecks.Run(Check, Reject);
StorageChecks.Run(Check, Reject);
TidyChecks.Run(Check, Reject);
RecorderChecks.Run(Check, Reject);
FavoritesChecks.Run(Check);
BannerChecks.Run(Check);
Console.WriteLine($"{passes} checks passed.");

/// <summary>Also sets the hidden "changed" time, which normal file calls cannot.</summary>
static class FileAge
{
    private struct Times { public long Created, Accessed, Written, Changed; public uint Attributes; }
    [System.Runtime.InteropServices.DllImport("kernel32.dll")]
    private static extern bool SetFileInformationByHandle(Microsoft.Win32.SafeHandles.SafeFileHandle file, int kind, ref Times times, int size);
    public static void Set(string path, DateTime when)
    {
        long time = when.ToFileTimeUtc();
        var times = new Times { Created = time, Accessed = time, Written = time, Changed = time };
        using var handle = File.OpenHandle(path, FileMode.Open, FileAccess.ReadWrite);
        if (!SetFileInformationByHandle(handle, 0, ref times, System.Runtime.InteropServices.Marshal.SizeOf<Times>())) throw new IOException("Could not age the test file.");
    }
}
