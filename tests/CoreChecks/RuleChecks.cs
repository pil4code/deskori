using Deskori.Core;
using System.Text.Json;

/// <summary>Triggers and actions that came after the first version of rules.</summary>
static class RuleChecks
{
    public static void Run(Action<bool, string> check, Action<Action, string> reject)
    {
        var now = DateTimeOffset.Now;
        var moved = now.AddDays(1);
        Workspace routine = new() { Reminders = [new("r", "Old", moved, "daily", At: new(2, 30, 0))] };
        Workspace Edit(DateTimeOffset due, string repeat) => Changes.Apply(routine, "reminder.save", JsonSerializer.SerializeToElement(new { id = "r", title = "New", due, repeat }), now);
        check(Edit(moved, "daily").Reminders[0] is { Title: "New", At: not null }, "renaming a routine keeps its own time after a clock change");
        check(Edit(moved.AddHours(1), "daily").Reminders[0].At == null && Edit(moved, "none").Reminders[0].At == null, "a new time replaces it");
        Workspace ws = new()
        {
            Layouts = [new("l", "Work", now, [])],
            Shortcuts = [new("s", "Editor", @"C:\Apps\editor.exe")]
        };
        Workspace Save(object rule) => Changes.Apply(ws, "rule.save", JsonSerializer.SerializeToElement(rule, Workspace.Json), now);
        object Make(string when, string value, string what, string target = "", bool undo = true) => new { name = "x", enabled = true, when, value, @do = what, target, undo };
        check(Save(Make("away", "010", "quiet")).Rules[0] is { Value: "10", Undo: true }, "a rule for being away");
        check(Save(Make("battery", "20", "brightness", "30")).Rules[0] is { Value: "20", Undo: false }, "a rule for a low battery");
        check(Save(Make("start", "x", "quiet")).Rules[0] is { Value: "", Undo: false }, "a rule for when Deskori starts");
        reject(() => Save(Make("away", "0", "quiet")), "reject no time away");
        reject(() => Save(Make("battery", "100", "quiet")), "reject impossible battery levels");
        reject(() => Save(Make("start", "", "sleep")), "reject sleeping at every start");
        reject(() => Save(Make("app", "a", "layout", "gone")), "reject a missing layout");
        reject(() => Save(Make("app", "a", "open", @"C:\Windows\System32\cmd.exe")), "rules open only apps from the Game hub");

        ws = Save(Make("app", "a", "layout", "l"));
        ws = Save(Make("app", "b", "open", "s"));
        check(ws.Rules.All(r => r.Enabled), "rules for layouts and apps");
        var less = WindowLayouts.Delete(ws, "l");
        check(!less.Rules[0].Enabled && less.Rules[1].Enabled, "deleting a layout pauses its rules");
        less = Changes.Apply(ws, "shortcut.delete", JsonSerializer.SerializeToElement(new { id = "s" }), now);
        check(less.Rules[0].Enabled && !less.Rules[1].Enabled, "deleting an app pauses its rules");

        Rule[] away = [new("a", "A", true, "away", "10", "quiet"), new("b", "B", false, "away", "10", "quiet"), new("c", "C", true, "battery", "20", "quiet")];
        check(Automation.AwayRules(away, 598, 601).Single().Id == "a", "stepping away runs the rule once");
        check(Automation.AwayRules(away, 601, 604).Length == 0 && Automation.AwayRules(away, 598, 0).Length == 0, "not again while away, and not when back");
        check(Automation.AwayRules(away, 30, 9000).Length == 0, "waking the PC up is not stepping away");
        check(Automation.BatteryRules(away, 21, 20).Single().Id == "c" && Automation.BatteryRules(away, 20, 19).Length == 0, "a low battery runs the rule once");
        check(Automation.BatteryRules(away, 101, 15).Length == 1 && Automation.BatteryRules(away, -1, 15).Length == 0, "unplugging at a low level counts, starting Deskori does not");

        check(!Automation.Charged("20", 25) && Automation.Charged("20", 26) && Automation.Charged("20", 101) && Automation.Charged("95", 100) && !Automation.Charged("95", 96), "charging counts, also when it was not seen");

        string file = Path.Combine(Path.GetTempPath(), "deskori-rules-" + Workspace.Id() + ".json");
        try
        {
            LocalStore.Export(ws with { Layouts = [] }, file);
            var back = LocalStore.Import(file, new());
            check(back.Rules is [{ Enabled: false, Do: "layout" }, { Enabled: true, Do: "open" }], "a backup keeps rules whose layout is gone, switched off");
        }
        finally { File.Delete(file); }
    }
}
