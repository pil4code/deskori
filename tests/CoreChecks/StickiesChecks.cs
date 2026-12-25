using System.Drawing;
using System.Text.Json;
using Deskori.Core;

static class StickiesChecks
{
    public static void Run(Action<bool, string> check, Action<Action, string> reject)
    {
        var now = new DateTimeOffset(2026, 3, 11, 10, 0, 0, TimeSpan.FromHours(1));
        Rectangle main = new(0, 0, 1920, 1040), side = new(1920, -200, 1280, 1024);
        Workspace Do(Workspace s, string command, object data) => Changes.Apply(s, command, JsonSerializer.SerializeToElement(data), now);
        Workspace s = new() { Notes = [.. Enumerable.Range(0, 14).Select(i => new Note("n" + i, "Note " + i, "text " + i, false, now.AddDays(-1)))] };

        reject(() => Stickies.Open(s, "gone", main, 1), "refuse a missing note");
        for (int i = 0; i < Stickies.Most; i++) s = Stickies.Open(s, "n" + i, main, 1);
        check(s.Stickies.Select(k => (k.X, k.Y)).Distinct().Count() == Stickies.Most && s.Stickies.All(k => Stickies.Fit(new(k.X, k.Y, k.Width, k.Height), [main]) == new Rectangle(k.X, k.Y, k.Width, k.Height)), "each note gets its own visible place");
        reject(() => Stickies.Open(s, "n12", main, 1), "keep at most 12 notes on the desktop");
        check(ReferenceEquals(Stickies.Open(s, "n0", main, 1), s), "a note is on the desktop once");
        check(Stickies.Close(s, "n0") is { Stickies.Length: 11, Notes.Length: 14 }, "taking it off keeps the note");
        check(Do(s, "note.delete", new { id = "n0" }) is { Stickies.Length: 11, Notes.Length: 13 }, "deleting the note takes it off");
        var changed = Stickies.Change(s, "n1", k => k with { Width = 5, Height = 99999, Color = "red", Id = "other" }).Stickies[1];
        check(changed is { Id: "n1", Width: Stickies.LeastWidth, Height: Stickies.MostSide, Color: "peach" }, "sizes and colors stay sensible");
        check(ReferenceEquals(Stickies.Change(s, "n1", k => k), s) && ReferenceEquals(Stickies.Change(s, "n13", k => k with { Front = true }), s), "nothing changes without a reason");

        // Screens come and go.
        Rectangle there = new(2100, 100, 270, 250);
        check(Stickies.Fit(there, [main, side]) == there, "a note stays on the second screen");
        check(Stickies.Fit(there, [main]) == new Rectangle(1650, 100, 270, 250), "it moves over when that screen is gone");
        check(Stickies.Fit(new(500, -3000, 270, 250), [main, side]) == new Rectangle(500, 0, 270, 250), "a note above the screen comes back down");
        check(Stickies.Fit(new(500, 1030, 270, 250), [main]).Bottom == 1040, "the top must stay in reach");
        check(Stickies.Fit(new(-200, 500, 270, 250), [main]) == new Rectangle(0, 500, 270, 250) && Stickies.Fit(new(-150, 500, 270, 250), [main]).X == -150, "partly outside is fine while enough can be grabbed");
        check(Stickies.Fit(new(int.MaxValue - 5, int.MinValue, 5000, 5000), [main]) is { Width: 1920, Height: 1040 }, "damaged places are repaired");

        // Two editors of one note.
        var edited = Stickies.Write(s, "n2", "from the desktop", now);
        check(edited.Notes[2] is { Id: "n2", Title: "Note 2", Body: "from the desktop" } w && w.Updated == now, "typing on the desktop changes the note in place");
        check(ReferenceEquals(Stickies.Write(s, "n2", "text 2", now), s) && ReferenceEquals(Stickies.Write(s, "gone", "x", now), s) && ReferenceEquals(Stickies.Write(s, "n2", new('x', 30001), now), s), "no change without new text");
        var both = Do(edited, "note.save", new { id = "n2", title = "Trip", body = "from the page", pinned = true, @base = "text 2" });
        check(both.Notes.Length == 15 && both.Notes[0] is { Id: "n2", Body: "from the page", Pinned: true } && both.Notes[1] is { Title: "Note 2 (desktop text)", Body: "from the desktop", Pinned: false }, "the last one to save wins and the other text is kept as a note");
        check(Do(edited, "note.save", new { id = "n2", title = "Trip", body = "from the page", pinned = true, @base = "from the desktop" }).Notes.Length == 14, "no copy when the editor had seen the text");
        check(Do(edited, "note.save", new { id = "n2", title = "Trip", body = "from the desktop and more", pinned = true, @base = "text 2" }).Notes.Length == 14, "no copy when nothing would be lost");
        check(Do(edited, "note.save", new { id = "n2", title = "Trip", body = "new", pinned = true }).Notes.Length == 14, "an editor that does not tell works as before");
        check(Stickies.Overtaken(new("a", new('T', 120), "b", false, now), "a", "c", now)!.Title.Length == 120, "a long title still fits");

        var onlyTitle = Do(edited, "note.save", new { id = "n2", title = "Trip", body = "text 2", pinned = true, @base = "text 2" });
        check(onlyTitle.Notes.Length == 14 && onlyTitle.Notes[0] is { Title: "Trip", Body: "from the desktop" }, "a new title alone never brings back an older text");
        // The page shows a line that typing on the desktop has just moved.
        Workspace boxes = new() { Notes = [new("c", "", "- [ ] new\n- [ ] milk\n- [ ] same\n- [ ] same", false, now)] };
        check(Do(boxes, "note.check", new { id = "c", line = 0, text = "- [ ] milk" }).Notes[0].Body.StartsWith("- [ ] new\n- [x] milk"), "a tick follows its line");
        check(Do(boxes, "note.check", new { id = "c", line = 3, text = "- [ ] same" }).Notes[0].Body.EndsWith("- [ ] same\n- [x] same"), "lines with the same text are told apart by their place");
        reject(() => Do(boxes, "note.check", new { id = "c", line = 0, text = "- [ ] same" }), "refuse to guess between equal lines");
        reject(() => Do(boxes, "note.check", new { id = "c", line = 0, text = "- [ ] gone" }), "refuse a line that is gone");
        Rectangle little = new(0, 0, 800, 560);
        Workspace crowded = new() { Notes = s.Notes };
        for (int i = 0; i < Stickies.Most; i++) crowded = Stickies.Open(crowded, "n" + i, little, 1.5);
        check(crowded.Stickies.Length == Stickies.Most, "a small screen still takes every note");

        const string saved = "Trip\n- [ ] tent\n- [x] map\n - [ ] not a box\n- [] nor this";
        check(Stickies.Show(saved) == "Trip\n☐ tent\n☑ map\n - [ ] not a box\n- [] nor this" && Stickies.Save(Stickies.Show(saved)) == saved, "checklists are shown as boxes and saved as before");
        check(Stickies.Save("☐\n☑done\r\nx ☐") == "- [ ] \n- [x] done\nx ☐", "boxes typed by hand become a checklist");

        // Saving, backups and old files.
        var folder = Path.Combine(Path.GetTempPath(), "DeskoriStickies" + Workspace.Id());
        try
        {
            var store = new LocalStore(folder);
            store.Commit(Stickies.Change(s, "n3", k => k with { Front = true, X = -500, Color = "pink" }));
            check(new LocalStore(folder).Current.Stickies[3] is { Id: "n3", X: -500, Front: true, Color: "pink" }, "place and color survive a restart");
            var file = Path.Combine(folder, "backup.json");
            LocalStore.Export(s with { Notes = s.Notes[..5] }, file);
            check(JsonDocument.Parse(File.ReadAllText(file)).RootElement.GetProperty("stickies").GetArrayLength() == 0, "a backup has no window places");
            check(LocalStore.Import(file, s).Stickies.Select(k => k.Id).SequenceEqual(["n0", "n1", "n2", "n3", "n4"]), "a restored backup keeps the windows whose notes are still there");
            File.WriteAllText(Path.Combine(folder, "workspace.json"), "{\"version\":1}");
            check(new LocalStore(folder).Current.Stickies.Length == 0, "older files have no notes on the desktop");
        }
        finally { Directory.Delete(folder, true); }
    }
}
