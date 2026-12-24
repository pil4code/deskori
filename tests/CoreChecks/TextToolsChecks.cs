using System.Globalization;
using System.Text.Json;
using Deskori.Core;

static class TextToolsChecks
{
    public static void Run(Action<bool, string> check, Action<Action, string> reject)
    {
        Workspace Do(Workspace s, string command, object data) => Snippets.Apply(s, command, JsonSerializer.SerializeToElement(data));
        object Item(string name, string text, string group = "", string id = "", bool pinned = false) => new { id, name, text, group, pinned };

        var ws = Do(new(), "text.save", Item(" Reply ", "  Hello\n{date}\n", "Work"));
        var first = ws.Snippets.Single();
        check(first is { Name: "Reply", Text: "  Hello\n{date}\n", Group: "Work", Pinned: false }, "a snippet keeps its spaces and lines");
        ws = Do(ws, "text.save", Item("Second", "Grüße, İstanbul 👋", "work"));
        check(ws.Snippets[0].Group == "Work", "the same group in other letters is one group");
        ws = Do(ws, "text.save", Item("Renamed", "New", "Home", first.Id));
        check(ws.Snippets.Length == 2 && ws.Snippets[1] == first with { Name = "Renamed", Text = "New", Group = "Home" }, "editing a snippet keeps its place");
        ws = Do(ws, "text.pin", new { id = first.Id });
        check(ws.Snippets[1].Pinned && !Do(ws, "text.pin", new { id = first.Id }).Snippets[1].Pinned, "pin and unpin a snippet");
        check(Do(ws, "text.delete", new { id = first.Id }).Snippets.Single().Name == "Second", "delete a snippet");
        reject(() => Do(ws, "text.save", Item("", "Text")), "a snippet needs a name");
        reject(() => Do(ws, "text.save", Item("Name", " \n ")), "a snippet needs text");
        reject(() => Do(ws, "text.save", Item("Name", new string('x', 20_001))), "a snippet has a longest text");
        reject(() => Do(ws, "text.save", Item(new string('x', 81), "Text")), "a snippet has a longest name");
        reject(() => Do(ws, "text.save", Item("Name", "a\0b")), "a snippet is only text");
        reject(() => Do(ws, "text.save", Item("Name", "Text", "", "gone")), "a deleted snippet cannot be saved over");
        reject(() => Do(ws, "text.delete", new { id = "" }), "deleting needs a snippet");
        var many = new Workspace { Snippets = [.. Enumerable.Range(0, Snippets.Most).Select(i => new Snippet("n" + i, "N", "T"))] };
        reject(() => Do(many, "text.save", Item("One more", "Text")), "the number of snippets has a limit");
        check(Do(many, "text.save", Item("Edited", "Text", "", "n3")).Snippets.Length == Snippets.Most, "a full list can still be edited");
        var heavy = new Workspace { Snippets = [.. Enumerable.Range(0, 20).Select(i => new Snippet("n" + i, "N", new string('x', 20_000)))] };
        reject(() => Do(heavy, "text.save", Item("One more", "T")), "all snippets together have a limit");
        check(Do(heavy, "text.save", Item("Shorter", "T", "", "n0")).Snippets.Length == 20, "a full list can be shortened");

        var time = new DateTime(2026, 3, 9, 17, 5, 0);
        string Fill(string text, string copied = "", bool day = true, string culture = "en-US") => Snippets.Fill(text, time, day, CultureInfo.GetCultureInfo(culture), copied);
        check(Fill("{date} {time}") == "3/9/2026 17:05" && Fill("{DATE} {Time}", day: false) == "3/9/2026 5:05 PM", "fill in date and time");
        check(Fill("{date}", culture: "de-DE") == "09.03.2026", "the date is written the way Windows writes it");
        check(Fill("<{clipboard}> {name} {", "{date} $1 👋") == "<{date} $1 👋> {name} {", "copied text is never filled in again");
        check(Snippets.NeedsClipboard("a {Clipboard}") && !Snippets.NeedsClipboard("{date} clipboard"), "know when copied text is needed");

        check(Snippets.ForClipboard("a\nb\r\nc\n") == "a\r\nb\r\nc\r\n", "copied lines end the way Windows expects");

        string folder = Path.Combine(Path.GetTempPath(), "deskori-snippets-" + Workspace.Id()), file = Path.Combine(folder, "backup.json");
        Directory.CreateDirectory(folder);
        try
        {
            LocalStore.Export(ws, file);
            check(LocalStore.Import(file, new()).Snippets.SequenceEqual(ws.Snippets), "snippets are part of a backup");
            var store = new LocalStore(folder);
            store.Commit(ws);
            check(new LocalStore(folder).Current.Snippets.SequenceEqual(ws.Snippets), "snippets are saved");
            File.WriteAllText(file, """{"version":1,"settings":{},"notes":[],"reminders":[],"presets":[]}""");
            check(LocalStore.Import(file, new()).Snippets.Length == 0, "an older backup has no snippets");
            File.WriteAllText(file, """
                {"version":1,"settings":{},"notes":[],"reminders":[],"presets":[],"snippets":[null,{"id":"a","name":"Good","text":"Text","group":null},
                {"id":"a","name":"Twice","text":"Text"},{"id":"b","name":"","text":"Text"},{"id":"c","name":"No text"},{"id":"d","name":"Fine","text":"Text","group":"G"}]}
                """);
            check(LocalStore.Import(file, new()).Snippets.SequenceEqual([new Snippet("a", "Good", "Text"), new("d", "Fine", "Text", "G")]), "damaged snippets in a backup are left out");
            check(Snippets.Clean([.. many.Snippets, new("x", "N", "T")]).Length == Snippets.Most && Snippets.Clean([.. heavy.Snippets, new("x", "N", "T")]).Length == 20, "a backup cannot pass the limits");
        }
        finally { Directory.Delete(folder, true); }

        string[] Rows(object value) => QrRows.Read(JsonSerializer.SerializeToElement(value));
        var rows = Enumerable.Repeat(new string('1', 21), 21).ToArray();
        check(Rows(rows).Length == 21, "accept a QR code");
        foreach (var (bad, name) in new (object, string)[] {
            ("text", "text"), (rows[1..], "a wrong size"), (Enumerable.Repeat("1", 21), "short rows"), (Enumerable.Repeat(new string('2', 21), 21), "other characters"),
            (Enumerable.Repeat(1, 21), "numbers"), (Enumerable.Repeat(new string('1', 181), 181), "a huge code") })
            reject(() => Rows(bad), "reject " + name + " as a QR code");
    }
}
