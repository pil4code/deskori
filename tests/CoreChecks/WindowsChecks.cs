using Deskori.Core;

static class WindowsChecks
{
    public static void Run(Action<bool, string> check, Action<Action, string> reject)
    {
        var work = new Area(-1921, 30, 1921, 1051); // odd sizes, left of the main screen
        var own = new Area(0, 0, 800, 600);
        Area At(string zone) => WindowLayouts.Place(work, zone, own);
        check(At("left") == new Area(-1921, 30, 960, 1051) && At("right").X == At("left").Right && At("right").Right == 0, "halves touch and fill an odd screen");
        check(At("thirdLeft").Right == At("thirdMiddle").X && At("thirdMiddle").Right == At("thirdRight").X && At("thirdRight").Right == 0 &&
              At("twoThirdsLeft").Right == At("thirdRight").X && At("twoThirdsRight").X == At("thirdLeft").Right, "thirds and two thirds share their edges");
        check(At("bottomRight") == new Area(At("right").X, At("bottom").Y, At("right").Width, At("bottom").Height) && At("full") == work, "quarters and full size");
        check(At("center") is { Width: 800, Height: 600, X: -1361, Y: 255 }, "center keeps the window size");
        check(WindowLayouts.Place(work, "center", new(0, 0, 5000, 5000)) == work, "center never leaves the screen");
        reject(() => WindowLayouts.Place(work, "elsewhere", own), "reject unknown window positions");

        foreach (int count in new[] { 2, 3, 4, 5, 6 })
            foreach (var screen in new[] { work, new Area(0, 0, 1080, 1881) })
            {
                var parts = WindowLayouts.Arrange(screen, "grid", count);
                long filled = parts.Sum(p => (long)p.Width * p.Height);
                bool apart = parts.All(a => parts.All(b => a == b || a.Right <= b.X || b.Right <= a.X || a.Bottom <= b.Y || b.Bottom <= a.Y));
                check(parts.Length == count && filled == (long)screen.Width * screen.Height && apart, $"a grid of {count} fills {(screen.Height > screen.Width ? "a tall" : "a wide")} screen without overlap");
            }
        check(WindowLayouts.Arrange(work, "stack", 2)[1] == At("bottom"), "two windows above each other");
        reject(() => WindowLayouts.Arrange(work, "side", 3), "side by side needs two windows");
        reject(() => WindowLayouts.Arrange(work, "grid", 7), "limit the grid");

        var hd = new Area(0, 0, 1920, 1040);
        check(WindowLayouts.Map(new(-7, 0, 974, 1047), hd, hd) == new Area(-7, 0, 974, 1047), "an unchanged screen gives the same place");
        check(WindowLayouts.Map(new(960, 0, 960, 1040), hd, new(1920, 0, 3840, 2080)) == new Area(3840, 0, 1920, 2080), "a larger screen scales the layout");
        var lost = WindowLayouts.Map(new(90000, 90000, 500, 400), hd, hd);
        check(lost.X <= hd.Right - 120 && lost.Y <= hd.Bottom - 60, "a window is never put out of reach");

        SavedWindow Saved(string app, string title) => new(app, app, title, "normal", new(0, 0, 500, 400), hd, "one");
        var match = WindowLayouts.Match([Saved("editor", "Plan - Editor"), Saved("editor", "Budget - Editor"), Saved("chat", "Chat"), Saved("browser", "Mail - Browser")],
            [("Browser", "News - Browser"), ("editor", "Budget 2 - Editor"), ("editor", "Plan - Editor"), ("music", "Chat")]);
        check(match.SequenceEqual([2, 1, -1, 0]), "match by app first, then by the closest title");
        check(WindowLayouts.Match([Saved("a", "x"), Saved("a", "x")], [("a", "x")]).SequenceEqual([0, -1]), "each open window is used once");

        var now = new DateTimeOffset(2026, 12, 18, 8, 0, 0, TimeSpan.Zero);
        var state = WindowLayouts.Save(new Workspace(), "", "Work", [Saved("editor", "Plan")], now);
        string id = state.Layouts.Single().Id;
        reject(() => WindowLayouts.Save(state, "", "work", [Saved("a", "b")], now), "layout names are unique");
        reject(() => WindowLayouts.Save(state, "", "Empty", [], now), "an empty layout is not saved");
        check(WindowLayouts.Save(state, id, "Home", null, now.AddDays(1)).Layouts.Single() is { Name: "Home", Windows.Length: 1 } renamed && renamed.Saved == now, "renaming keeps the windows");
        check(WindowLayouts.Save(state, id, "Work", [Saved("a", "1"), Saved("b", "2")], now.AddDays(1)).Layouts.Single().Windows.Length == 2, "replace a layout");
        check(WindowLayouts.Delete(state, id).Layouts.Length == 0, "delete a layout");
        reject(() => WindowLayouts.Delete(state, "gone"), "reject missing layouts");

        var folder = Path.Combine(Path.GetTempPath(), "deskori-layouts-" + Workspace.Id());
        try
        {
            Directory.CreateDirectory(folder);
            var file = Path.Combine(folder, "backup.json");
            var bad = new WindowLayout("bad", "Bad", now, [Saved("", "x"), Saved("a", "x") with { State = "odd" }, Saved("a", "x") with { Work = new(0, 0, 0, 0) }, Saved("a", "x") with { Bounds = null! }, null!]);
            LocalStore.Export(state with { Layouts = [.. state.Layouts, bad, null!, new("x", "No list", now, null!)] }, file);
            var back = LocalStore.Import(file, new Workspace());
            check(back.Layouts.Single().Windows.Single() == state.Layouts[0].Windows[0], "backups keep good layouts and drop damaged ones");
            File.WriteAllText(Path.Combine(folder, "workspace.json"), """{"version":1,"settings":{},"notes":[],"reminders":[],"presets":[]}""");
            check(new LocalStore(folder).Current.Layouts.Length == 0, "older files without layouts still load");
        }
        finally { Directory.Delete(folder, true); }
    }
}
