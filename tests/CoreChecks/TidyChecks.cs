using System.Text.Json;
using Deskori.Core;

static class TidyChecks
{
    private static readonly DateTime Day = new(2026, 3, 9, 12, 0, 0, DateTimeKind.Utc);

    public static void Run(Action<bool, string> check, Action<Action, string> reject)
    {
        var folder = Path.Combine(Path.GetTempPath(), "deskori-tidy-" + Workspace.Id());
        Directory.CreateDirectory(folder);
        try { Rules(check, reject); Places(check); Looking(folder, check); Planning(check, reject); Moves(folder, check, reject); Undoing(folder, check); Away(folder, check); Copies(folder, check); Shelf(folder, check, reject); Saved(folder, check); }
        finally
        {
            foreach (var f in Directory.EnumerateFiles(folder, "*", SearchOption.AllDirectories)) File.SetAttributes(f, FileAttributes.Normal);
            Directory.Delete(folder, true);
        }
    }

    private static void Rules(Action<bool, string> check, Action<Action, string> reject)
    {
        check(new[] { "a.JPG", "b.mkv", "c.flac", "d.pdf", "e.7z", "f.msi", "g.xyz", "none" }.Select(Tidy.Kind).SequenceEqual(["Pictures", "Videos", "Music", "Documents", "Archives", "Apps and installers", "Other", "Other"]), "files are grouped by kind");
        check(Tidy.Month(Day) == "2026-03 March", "month folders sort by name");
        LooseFile File(string name, long size = 1, int age = 0) => new(@"C:\D\" + name, size, Day.AddDays(-age));
        bool Match(string when, string value, LooseFile file) => Tidy.Matches(Tidy.Validate(new("", when, value, "X")), file, Day);
        check(Match("name", "INVOICE", File("my invoice 3.pdf")) && !Match("name", "pdf", File("my invoice 3.pdf")), "rules by name ignore capitals and the ending");
        check(Match("ending", "*.PDF; .docx tar.gz", File("a.pdf")) && Match("ending", "tar.gz", File("b.tar.gz")) && !Match("ending", "gz", File("agz")), "rules by ending take several");
        check(Match("older", "30", File("a", age: 31)) && !Match("older", "30", File("a", age: 30)), "rules by age");
        check(Match("larger", "2", File("a", 2097153)) && !Match("larger", "2", File("a", 2097152)), "rules by size");
        foreach (var bad in new TidyRule[] { new("", "path", "a", "X"), new("", "name", " ", "X"), new("", "name", "a", ""), new("", "name", "a", ".."), new("", "name", "a", @"..\up"), new("", "name", "a", "a/b"), new("", "name", "a", "CON"),
            new("", "older", "0", "X"), new("", "older", "1.5", "X"), new("", "larger", "-1", "X"), new("", "larger", "9999999", "X"), new("", "ending", "a/b", "X"), new("", "name", "a", "", "relative"), new("", "name", new string('a', 121), "X") })
            reject(() => Tidy.Validate(bad), "bad tidy rule refused: " + bad.When + " " + bad.To);
        var set = Tidy.Save(Tidy.Save(new(), new("", "name", "a", "A")), new("", "name", "b", "B"));
        var ids = set.Rules.Select(r => r.Id).ToArray();
        check(Tidy.Shift(set, ids[1], -1).Rules.Select(r => r.To).SequenceEqual(["B", "A"]) && Tidy.Shift(set, ids[0], -1) == set, "rules can be put in order");
        check(Tidy.Save(set, new(ids[0], "name", "c", "C")).Rules.Select(r => r.To).SequenceEqual(["C", "B"]), "an edited rule keeps its place");
        reject(() => Tidy.Save(set, new("gone", "name", "c", "C")), "a rule that is gone cannot be edited");
        reject(() => Tidy.Shift(set, ids[0], 5), "a rule moves one place at a time");
        var now = DateTimeOffset.Now;
        check(!Tidy.Due(new(), now) && Tidy.Due(new(true), now) && !Tidy.Due(new(true, 50, now.AddDays(-6)), now) && Tidy.Due(new(true, 50, now.AddDays(-7)), now) && Tidy.Due(new(true, 50, now.AddDays(90)), now), "a tidy is suggested once a week, and never unless asked for");
    }

    private static void Places(Action<bool, string> check)
    {
        string[] system = [@"C:\Windows", @"C:\Program Files", @"C:\Users\Sam\AppData"];
        string? Ask(string path) => Tidy.Refuse(path, @"C:\Users\Sam", system);
        foreach (var bad in new[] { @"C:\", @"D:\", @"C:\Windows", @"c:\windows\Temp", @"C:\Program Files\App", @"C:\Users", @"C:\Users\Sam", @"C:\Users\Sam\", @"C:\Users\Public", @"C:\Users\Sam\AppData\Local" })
            check(Ask(bad) != null, "never tidied: " + bad);
        foreach (var good in new[] { @"C:\Users\Sam\Downloads", @"C:\Users\Sam\Desktop", @"D:\Files", @"C:\WindowsStuff" }) check(Ask(good) == null, "may be tidied: " + good);
    }

    private static void Put(string path, string text = "x", DateTime? when = null) { File.WriteAllText(path, text); File.SetLastWriteTimeUtc(path, when ?? Day); }
    private static string New(string root, string name) => Directory.CreateDirectory(Path.Combine(root, name)).FullName;

    private static void Looking(string root, Action<bool, string> check)
    {
        string at = New(root, "look");
        New(at, "Folder");
        foreach (var n in new[] { "keep.txt", "film.mp4.crdownload", "zip.part", "x.tmp", "App.lnk", "Site.url", "busy.txt", "hidden.txt", "system.txt", "cloud.txt", "movie.mkv", "movie.mkv.aria2", "日本語.pdf" }) Put(Path.Combine(at, n));
        File.WriteAllText(Path.Combine(at, "zip.zip"), ""); // what a browser keeps next to its unfinished file
        File.WriteAllText(Path.Combine(at, "empty.txt"), "");
        File.SetAttributes(Path.Combine(at, "hidden.txt"), FileAttributes.Hidden);
        File.SetAttributes(Path.Combine(at, "system.txt"), FileAttributes.System);
        File.SetAttributes(Path.Combine(at, "cloud.txt"), FileAttributes.Offline);
        File.SetAttributes(Path.Combine(at, "keep.txt"), FileAttributes.ReadOnly);
        using (new FileStream(Path.Combine(at, "busy.txt"), FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
        {
            var (files, left) = Tidy.Look(at, false, default);
            check(files.Select(f => Path.GetFileName(f.Path)).ToHashSet().SetEquals(["keep.txt", "日本語.pdf", "empty.txt"]), "only finished, free and visible files are taken");
            check(left == new LeftAlone(1, 2, 6, 1, 2, 1, 0, 0), "the rest is counted: " + left);
            check(Tidy.Look(at, true, default).Files.Length == 5, "shortcuts only when wanted");
        }
        check(Tidy.Count(at) == 6, "loose files are counted without opening them");
        string program = Path.Combine(at, "run.exe");
        File.Copy(Path.Combine(Environment.SystemDirectory, "ping.exe"), program);
        using (var running = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(program, "-n 20 127.0.0.1") { CreateNoWindow = true, UseShellExecute = false, RedirectStandardOutput = true })!)
        {
            check(SafeMove.Busy(program), "a program that runs is in use");
            running.Kill();
            running.WaitForExit();
        }
        for (int i = 0; i < 40 && SafeMove.Busy(program); i++) Thread.Sleep(50);
        check(!SafeMove.Busy(program), "and free again after it ended");
        bool thrown = false;
        try { Tidy.Look(at, true, new(true)); } catch (OperationCanceledException) { thrown = true; }
        check(thrown, "looking at a folder can be stopped");
    }

    private static void Planning(Action<bool, string> check, Action<Action, string> reject)
    {
        LooseFile File(string name, long size = 1) => new(@"C:\D\" + name, size, Day);
        TidyPlan Plan(string by, TidyRule[] rules, LooseFile[] files, params string[] there) => Tidy.Plan(@"C:\D", files, by, rules, Day, f => f.EndsWith("No") ? "Not there." : null, p => there.Contains(p, StringComparer.OrdinalIgnoreCase));
        var plan = Plan("kind", [], [File("a.jpg"), File("b.jpg"), File("c")], @"C:\D\Pictures\a.jpg", @"C:\D\Pictures\a (2).jpg");
        check(plan.Rows.Select(r => r.Target).SequenceEqual([@"C:\D\Pictures\a (3).jpg", @"C:\D\Pictures\b.jpg", @"C:\D\Other\c"]) && plan.Rows.Select(r => r.Id).SequenceEqual([0, 1, 2]), "taken names get a number");
        check(Plan("month", [], [File("a")]).Rows[0].Folder == @"C:\D\2026-03 March", "sort by month");
        TidyRule[] rules = [new("1", "name", "off", "Off", Enabled: false), new("2", "name", "trip", "Trips"), new("3", "ending", "jpg", "", @"E:\Photos\"), new("4", "ending", "txt", "", @"C:\D"), new("5", "name", "bad", "No"), new("6", "name", "case", "trips")];
        plan = Plan("rules", rules, [File("trip.jpg"), File("off.jpg"), File("other.png"), File("note.txt"), File("bad.png"), File("case.png")]);
        check(plan.Rows.Select(r => r.Folder).SequenceEqual([@"C:\D\Trips", @"E:\Photos", @"C:\D\No", @"C:\D\Trips"]), "the first matching rule wins");
        check(plan.Stay == 2 && plan.Rows[2].Problem == "Not there.", "files without a rule stay, and a folder that cannot be used is named");
        // Two files with one name can meet in a chosen folder, so names are kept apart within the plan as well.
        plan = Tidy.Plan(@"C:\D", [File("x.txt"), new(@"C:\D\X.TXT", 1, Day)], "kind", [], Day, _ => null, _ => false);
        check(plan.Rows.Select(r => r.Name).SequenceEqual(["x.txt", "X (2).TXT"]), "no two files get the same name");
        check(Plan("kind", [], [File(new string('n', 249) + ".jpg")]).Rows[0].Problem != null, "a path that gets too long is named");
        reject(() => Plan("size", [], []), "unknown way to sort");
    }

    private static readonly Action<string, string, Action<long>, CancellationToken> Move = SafeMove.Move;
    private static TidyReport Tidied(string log, string at, Action<string, string, Action<long>, CancellationToken>? move = null, Func<TidyRow, bool>? only = null, CancellationToken stop = default) =>
        TidyLog.Run(log, at, [.. Tidy.Plan(at, Tidy.Look(at, false, default).Files, "kind", [], DateTime.UtcNow, _ => null, Path.Exists).Rows.Where(only ?? (_ => true))],
            DateTimeOffset.Now, move ?? Move, r => !File.Exists(r.Path) ? "Gone." : null, (_, _) => { }, stop);
    private static string[] Tree(string at) => [.. Directory.EnumerateFileSystemEntries(at, "*", SearchOption.AllDirectories).Select(f => Path.GetRelativePath(at, f) + (File.Exists(f) ? "=" + File.ReadAllText(f) : "")).Order(StringComparer.Ordinal)];

    private static void Moves(string root, Action<bool, string> check, Action<Action, string> reject)
    {
        string at = New(root, "moves"), log = Path.Combine(root, "moves.json");
        New(at, "Pictures");
        Put(Path.Combine(at, "Pictures", "a.jpg"), "theirs");
        foreach (var n in new[] { "a.jpg", "b.jpg", "c.pdf", "写真 ünï.png" }) Put(Path.Combine(at, n), n);
        var before = Tree(at);
        var report = Tidied(log, at);
        check(report is { Done: 4, Failed: 0, Stopped: false } && Tree(at).SequenceEqual(new[] { "Documents", "Documents\\c.pdf=c.pdf", "Pictures", "Pictures\\a (2).jpg=a.jpg", "Pictures\\a.jpg=theirs", "Pictures\\b.jpg=b.jpg", "Pictures\\写真 ünï.png=写真 ünï.png" }.Order(StringComparer.Ordinal)), "files are sorted and nothing is overwritten");
        check(File.GetLastWriteTimeUtc(Path.Combine(at, "Documents", "c.pdf")) == Day, "dates stay");
        var last = TidyLog.Load(log)!;
        check(last.Count(Path.Exists) == 4 && last.Folder == at, "the tidy is remembered on the disk");
        report = last.Undo(Path.Exists, Move, SafeMove.Busy, (_, _) => { }, default);
        check(report is { Done: 4, Failed: 0, Gone: 0 } && Tree(at).SequenceEqual(before) && !File.Exists(log), "undo brings everything back and removes the folders it made");

        // The name is taken between the preview and the move.
        int turn = 0;
        report = Tidied(log, at, (from, to, p, s) => { if (turn++ == 0) File.WriteAllText(to, "new"); SafeMove.Move(from, to, p, s); });
        check(report is { Done: 3, Failed: 1 } && report.Problems[0].Why.Contains("has that name") && File.ReadAllText(Path.Combine(at, "a.jpg")) == "a.jpg", "a move never replaces a file, even in the last moment");
        TidyLog.Load(log)!.Undo(Path.Exists, Move, SafeMove.Busy, (_, _) => { }, default);
        File.Delete(Path.Combine(at, "Pictures", "a (2).jpg"));
        check(Tree(at).SequenceEqual(before), "and undo works after it");

        // Nothing moved: the tidy before stays undoable.
        Tidied(log, at, only: r => r.Name == "c.pdf");
        var saved = File.ReadAllText(log);
        report = Tidied(log, at, (_, _, _, _) => throw new UnauthorizedAccessException());
        check(report is { Done: 0, Failed: 3 } && File.ReadAllText(log) == saved, "a tidy that moved nothing keeps the old undo");
        using var stop = new CancellationTokenSource();
        int moved = 0;
        report = Tidied(log, at, (from, to, p, s) => { SafeMove.Move(from, to, p, s); if (++moved == 1) stop.Cancel(); }, stop: stop.Token);
        check(report is { Done: 1, Stopped: true } && TidyLog.Load(log)!.Count(Path.Exists) == 1, "a stopped tidy can be undone");
        reject(() => TidyLog.Run(log, at, [], DateTimeOffset.Now, Move, _ => null, (_, _) => { }, default), "an empty choice is refused");
    }

    private static void Undoing(string root, Action<bool, string> check)
    {
        string at = New(root, "undo"), log = Path.Combine(root, "undo.json");
        foreach (var n in new[] { "a.txt", "b.txt", "c.txt", "d.txt" }) Put(Path.Combine(at, n), n);
        var before = Tree(at);
        // The process ends in the middle: once right before a move, once right after it.
        foreach (bool after in new[] { false, true })
        {
            byte[]? frozen = null;
            int turn = 0;
            Dictionary<string, string> snapshot = [];
            try
            {
                Tidied(log, at, (from, to, p, s) =>
                {
                    if (++turn == 3 && !after) { frozen = Shared(log); throw new Crash(); }
                    SafeMove.Move(from, to, p, s);
                    if (turn == 3) { frozen = Shared(log); throw new Crash(); }
                });
            }
            catch (Crash) { }
            File.WriteAllBytes(log, [.. frozen!, .. "\n{\"File\":3,\"To"u8]); // cut off
            var report = TidyLog.Load(log)!.Undo(Path.Exists, Move, SafeMove.Busy, (_, _) => { }, default);
            check(report.Done == (after ? 3 : 2) && report is { Failed: 0, Gone: 0 } && Tree(at).SequenceEqual(before), after ? "undo after a crash right behind a move" : "undo after a crash right before a move");
        }
        // Something new sits on an old name, one file is gone, one is open.
        Tidied(log, at);
        Put(Path.Combine(at, "a.txt"), "new");
        File.Delete(Path.Combine(at, "Documents", "b.txt"));
        using (File.Open(Path.Combine(at, "Documents", "c.txt"), FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
        {
            var report = TidyLog.Load(log)!.Undo(Path.Exists, Move, SafeMove.Busy, (_, _) => { }, default);
            check(report is { Done: 1, Failed: 2, Gone: 1 } && File.ReadAllText(Path.Combine(at, "a.txt")) == "new" && File.ReadAllText(Path.Combine(at, "Documents", "a.txt")) == "a.txt", "undo never replaces a newer file");
        }
        check(TidyLog.Load(log)!.Count(Path.Exists) == 2, "what is left can be tried again");
        File.Move(Path.Combine(at, "a.txt"), Path.Combine(at, "kept.txt"));
        check(TidyLog.Load(log)!.Undo(Path.Exists, Move, SafeMove.Busy, (_, _) => { }, default) is { Done: 2, Failed: 0 } && !File.Exists(log) && !Directory.Exists(Path.Combine(at, "Documents")), "and then finishes");
        foreach (var bad in new[] { "", "{}", "not json", "{\"Version\":1,\"Folder\":\"a\",\"Files\":[\"b\"],\"Made\":[]}", "{\"Version\":2,\"Folder\":\"C:\\\\a\",\"Files\":[\"C:\\\\b\"],\"Made\":[]}" })
        {
            File.WriteAllText(log, bad);
            check(TidyLog.Load(log) == null, "a damaged undo file is ignored");
        }
        File.Delete(log);
    }
    /// <summary>A rule sent files to a drive that is not connected when the person wants to undo.</summary>
    private static void Away(string root, Action<bool, string> check)
    {
        string at = New(root, "away"), drive = New(root, "stick"), log = Path.Combine(root, "away.json");
        Put(Path.Combine(at, "a.jpg"), "a"); Put(Path.Combine(at, "b.pdf"), "b");
        TidyRule[] rules = [new("1", "ending", "jpg", "", drive), new("2", "ending", "pdf", "Papers")];
        TidyLog.Run(log, at, Tidy.Plan(at, Tidy.Look(at, false, default).Files, "rules", rules, DateTime.UtcNow, _ => null, Path.Exists).Rows, DateTimeOffset.Now, Move, _ => null, (_, _) => { }, default);
        Directory.Move(drive, drive + "-out");
        var report = TidyLog.Load(log)!.Undo(Path.Exists, Move, SafeMove.Busy, (_, _) => { }, default);
        check(report is { Done: 1, Total: 2, Failed: 1, Gone: 0 } && report.Problems[0].Why.Contains("connect") && File.Exists(Path.Combine(at, "b.pdf")), "undo says that a drive is missing");
        check(TidyLog.Load(log)!.Count(Path.Exists) == 0, "nothing is offered while it is away");
        Directory.Move(drive + "-out", drive);
        check(TidyLog.Load(log) is { } again && again.Count(Path.Exists) == 1 && again.Undo(Path.Exists, Move, SafeMove.Busy, (_, _) => { }, default) is { Done: 1, Failed: 0 } && File.ReadAllText(Path.Combine(at, "a.jpg")) == "a" && !File.Exists(log), "and undo finishes once it is back");

        // Two names that only differ in capitals, from a folder that tells them apart.
        string both = JsonSerializer.Serialize(new { Version = 1, At = DateTimeOffset.Now, Folder = at, Files = new[] { Path.Combine(at, "x"), Path.Combine(at, "X") }, Made = Array.Empty<string>() });
        File.WriteAllLines(log, [both, JsonSerializer.Serialize(new { File = 0, To = Path.Combine(drive, "x"), Done = true }), JsonSerializer.Serialize(new { File = 1, To = Path.Combine(drive, "X (2)"), Done = true })]);
        check(TidyLog.Load(log)!.Places.Count == 1, "names that only differ in capitals are no reason to fail");
        File.Delete(log);
        check(BatchRename.Problem(@"C:\D", "a\ud83d.txt") != null && BatchRename.Problem(@"C:\D", "\udd25a.txt") != null && BatchRename.Problem(@"C:\D", "a\ud83d\udd25.txt") == null, "a name that the undo file cannot hold is left alone");
    }
    private sealed class Crash : Exception;
    private static byte[] Shared(string file)
    {
        using var stream = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
        var bytes = new byte[stream.Length];
        stream.ReadExactly(bytes);
        return bytes;
    }

    private static void Copies(string root, Action<bool, string> check)
    {
        void reject(Action action, string what) { bool failed = false; try { action(); } catch (IOException) { failed = true; } check(failed, what); }
        string at = New(root, "copies"), there = New(at, "there"), file = Path.Combine(at, "big.bin"), to = Path.Combine(there, "big.bin");
        void Make() { var data = new byte[3_000_000]; new Random(4).NextBytes(data); File.WriteAllBytes(file, data); File.WriteAllText(file + ":Zone.Identifier", "[ZoneTransfer]\nZoneId=3"); File.SetCreationTimeUtc(file, Day.AddDays(-5)); File.SetLastWriteTimeUtc(file, Day); File.SetAttributes(file, FileAttributes.ReadOnly); }
        Make();
        var content = File.ReadAllBytes(file);
        SafeMove.Copy(file, to, false, _ => { }, default);
        check(File.Exists(file) && File.ReadAllBytes(to).SequenceEqual(content), "copy a file to the same drive");
        reject(() => SafeMove.Copy(file, to, true, _ => { }, default), "a copy never replaces a file");
        check(File.Exists(file) && Directory.GetFiles(there).Length == 1, "and leaves nothing behind");
        File.SetAttributes(to, FileAttributes.Normal);
        File.Delete(to);
        SafeMove.Copy(file, to, true, _ => { }, default); // what a move to another drive does
        check(!File.Exists(file) && File.ReadAllBytes(to).SequenceEqual(content) && File.GetLastWriteTimeUtc(to) == Day && File.GetCreationTimeUtc(to) == Day.AddDays(-5) &&
            File.GetAttributes(to).HasFlag(FileAttributes.ReadOnly) && File.ReadAllText(to + ":Zone.Identifier").Contains("ZoneId=3"), "a move by copy keeps the content, dates and origin mark");
        File.SetAttributes(to, FileAttributes.Normal);
        File.Delete(to);
        Make();
        using (var stop = new CancellationTokenSource())
        {
            bool stopped = false;
            try { SafeMove.Copy(file, to, true, _ => stop.Cancel(), stop.Token); } catch (OperationCanceledException) { stopped = true; }
            check(stopped && File.Exists(file) && Directory.GetFiles(there).Length == 0, "a stopped copy leaves the original and no half file");
        }
        using (File.Open(file, FileMode.Open, FileAccess.Read, FileShare.Read)) // no right to delete it
        {
            reject(() => SafeMove.Copy(file, to, true, _ => { }, default), "a file in use is not moved to another drive");
            SafeMove.Copy(file, to, false, _ => { }, default);
            check(File.Exists(file) && File.Exists(to), "but it can be copied");
        }
        string odd = Path.Combine(at, "odd.txt"), plain = Path.Combine(at, "plain.txt"), moved = Path.Combine(there, "odd.txt");
        Put(odd); Put(plain);
        File.WriteAllText(odd + ":Zone.Identifier", "[ZoneTransfer]");
        check(SafeMove.KeepsExtras(odd, plain), "the origin mark may get lost on a drive without room for it");
        File.WriteAllText(odd + ":notes", "hidden");
        check(!SafeMove.KeepsExtras(odd, plain) && SafeMove.KeepsExtras(plain, odd), "lost hidden parts are noticed");
        SafeMove.Copy(odd, moved, true, _ => { }, default);
        check(!File.Exists(odd) && File.ReadAllText(moved + ":notes") == "hidden", "hidden parts move along");
        string aim = Path.Combine(at, "aim.txt"), pointer = Path.Combine(at, "pointer.txt");
        Put(aim, "aim");
        bool linked = true;
        try { File.CreateSymbolicLink(pointer, aim); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { linked = false; Console.WriteLine("INFO  SKIPPED file links, Windows does not allow making them here"); }
        if (linked)
        {
            bool refused = false;
            try { SafeMove.Copy(pointer, Path.Combine(there, "pointer.txt"), true, _ => { }, default); } catch (InvalidOperationException) { refused = true; }
            check(refused && File.ReadAllText(aim) == "aim" && !File.Exists(Path.Combine(there, "pointer.txt")), "moving a link to another drive never removes the file behind it");
            File.Delete(pointer);
        }
        string half = Path.Combine(there, "~0a1b2c3d" + SafeMove.Unfinished), mine = Path.Combine(there, "~notes" + SafeMove.Unfinished);
        Put(half); Put(mine);
        SafeMove.Sweep([there, Path.Combine(at, "gone")]);
        check(!File.Exists(half) && File.Exists(mine) && File.Exists(to), "only Deskori's own unfinished copies are swept up");
        check(SafeMove.Real(Path.Combine(at, "THERE", "new", "folder")) == Path.Combine(SafeMove.Real(there), "new", "folder"), "real paths of folders that do not exist yet");
        string link = Path.Combine(at, "link");
        using (var make = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("cmd.exe", $"/c mklink /J \"{link}\" \"{there}\"") { CreateNoWindow = true, UseShellExecute = false, RedirectStandardOutput = true })!) make.WaitForExit();
        check(SafeMove.Real(link) == SafeMove.Real(there), "links are followed to the real folder");
        check(SafeMove.WithReal(["", link]).SequenceEqual([link, SafeMove.Real(there)]) && SafeMove.WithReal([Path.Combine(at, "none")]).Length >= 1, "protected folders are known by both names");
        Directory.Delete(link);

        // A real second drive, when this PC has one.
        string other = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Temp");
        if (!Directory.Exists(other) || string.Equals(Path.GetPathRoot(other), Path.GetPathRoot(at), StringComparison.OrdinalIgnoreCase)) return;
        other = Path.Combine(other, "deskori-tidy-" + Workspace.Id());
        try
        {
            string far = Path.Combine(other, "big.bin");
            string log = Path.Combine(root, "far.json");
            var row = new TidyRow(0, file, content.Length, Day, other, "big.bin", null);
            check(TidyLog.Run(log, at, [row], DateTimeOffset.Now, Move, _ => null, (_, _) => { }, default) is { Done: 1 } && !File.Exists(file) && File.ReadAllBytes(far).SequenceEqual(content), "move to a real second drive");
            check(TidyLog.Load(log)!.Undo(Path.Exists, Move, SafeMove.Busy, (_, _) => { }, default) is { Done: 1 } && File.ReadAllBytes(file).SequenceEqual(content) && !Directory.Exists(other), "and back again");
        }
        finally { if (Directory.Exists(other)) Directory.Delete(other, true); }
    }

    private static void Shelf(string root, Action<bool, string> check, Action<Action, string> reject)
    {
        var now = DateTimeOffset.Now;
        var set = Tidy.Shelve(new(), [@"C:\a.txt", @"C:\A.TXT", @"C:\b.txt"], now);
        check(set.Shelf.Select(s => s.Path).SequenceEqual([@"C:\a.txt", @"C:\b.txt"]) && Tidy.Shelve(set, [@"C:\B.txt"], now) == set, "a file is on the shelf once");
        reject(() => Tidy.Shelve(set, Enumerable.Range(0, Tidy.MostShelf).Select(i => $@"C:\{i}"), now), "the shelf has a limit");
        var places = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase) { [@"c:\A.txt"] = @"C:\Documents\a.txt" };
        check(Tidy.Follow(set, places).Shelf[0] is { Path: @"C:\Documents\a.txt" } moved && moved.Id == set.Shelf[0].Id && Tidy.Follow(set, new Dictionary<string, string>()) == set, "the shelf follows a file that was tidied");
    }

    private static void Saved(string root, Action<bool, string> check)
    {
        string at = New(root, "saved"), backup = Path.Combine(root, "backup.json");
        var store = new LocalStore(at);
        var full = store.Current with { Tidy = Tidy.Shelve(Tidy.Save(new(true, 80, DateTimeOffset.Now), new("", "ending", "pdf", "Papers")), [@"C:\secret.txt"], DateTimeOffset.Now) };
        store.Commit(full);
        var again = new LocalStore(at).Current.Tidy;
        check(again is { Suggest: true, Most: 80, Rules: [{ To: "Papers" }], Shelf: [{ Path: @"C:\secret.txt" }] }, "tidy rules and shelf are saved");
        LocalStore.Export(full, backup);
        check(!File.ReadAllText(backup).Contains("secret"), "the shelf is not in backups");
        var here = new Workspace { Tidy = Tidy.Shelve(new(), [@"C:\here.txt"], DateTimeOffset.Now) };
        check(LocalStore.Import(backup, here).Tidy is { Suggest: true, Suggested: null, Rules.Length: 1, Shelf: [{ Path: @"C:\here.txt" }] }, "a backup brings rules and leaves the shelf");
        var text = File.ReadAllText(backup).Replace("Papers", "..\\\\..\\\\up");
        File.WriteAllText(backup, text);
        check(LocalStore.Import(backup, here).Tidy.Rules.Length == 0, "a changed backup cannot send files elsewhere");
        TidySet far = new() { Rules = [new("1", "name", "a", "", @"\\server\share"), new("2", "name", "b", "", @"D:\Files")] };
        check(Tidy.Restore(far, new()).Rules.Select(r => r.Enabled).SequenceEqual([false, true]) && Tidy.Restore(far, far).Rules.All(r => r.Enabled), "a backup cannot switch on a rule that sends files to another computer");
        check(Tidy.Clean(new() { Rules = [new("1", "name", "a", "", @"\\?\C:\x"), new("2", "name", "a", "", @"\\.\C:\x"), new("3", "name", "a", "", "//?/C:/x")] }).Rules.Length == 0, "device paths are refused");
        var old = JsonSerializer.SerializeToNode(here, Workspace.Json)!.AsObject();
        old.Remove("tidy");
        File.WriteAllText(backup, old.ToJsonString());
        check(LocalStore.Import(backup, full).Tidy.Rules.Length == 1, "an older backup keeps the rules here");
        File.WriteAllText(Path.Combine(at, "workspace.json"), old.ToJsonString());
        check(new LocalStore(at).Current.Tidy is { Suggest: false, Rules.Length: 0 }, "older files without tidy rules still open");
    }
}
