using System.Runtime.InteropServices;
using Deskori.Core;

static class FilesChecks
{
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] private static extern bool CreateHardLinkW(string link, string file, nint security);

    public static void Run(Action<bool, string> check, Action<Action, string> reject)
    {
        var folder = Path.Combine(Path.GetTempPath(), "deskori-files-" + Workspace.Id());
        Directory.CreateDirectory(folder);
        try { Names(check, reject); Renames(folder, check, reject); Same(folder, check, reject); Reads(folder, check); }
        finally { Directory.Delete(folder, true); }
    }

    private static void Names(Action<bool, string> check, Action<Action, string> reject)
    {
        var day = new DateTime(2026, 3, 9, 14, 5, 6);
        void Name(string from, RenameRules rules, string to, int number = 1, DateTime? date = null) =>
            check(BatchRename.NewName(from, rules, number, date) == to, $"rename {from} to {to}");
        Name("IMG_01.JPG", new(Find: "img_", Replace: "Beach "), "Beach 01.JPG");
        Name("IMG_01.JPG", new(Find: "img_", Replace: "x", MatchCase: true), "IMG_01.JPG");
        Name("jpg.jpg", new(Find: "jpg", Replace: "a"), "a.jpg");
        Name("a.b.c", new(Find: ".", Replace: "-"), "a-b.c");
        Name(".settings", new(Before: "old "), "old .settings");
        Name("  two   words .txt", new(Trim: true), "two words.txt");
        Name("tHE big_file.txt", new(Case: "title"), "The Big_File.txt");
        Name("éCOLE Été.txt", new(Case: "first"), "École été.txt");
        Name("Ünï.TXT", new(Case: "upper"), "ÜNÏ.TXT");
        Name("a.txt", new(Before: "x ", After: " y", Number: "end", Digits: 3), "x a 007 y.txt", 7);
        Name("a.txt", new(Before: "Trip ", Number: "only", Digits: 2), "Trip 120.txt", 120);
        Name("a.txt", new(Number: "start", Digits: 1), "5 a.txt", 5);
        Name("a.txt", new(Date: "taken"), "2026-03-09 a.txt", 1, day);
        Name("a.txt", new(Date: "modified", DatePlace: "end", Time: true, Number: "end"), "a 01 2026-03-09 14.05.06.txt", 1, day);
        Name("日本語 写真.png", new(Find: "写真", Replace: "旅"), "日本語 旅.png");

        const string at = @"C:\Photos";
        foreach (var bad in new[] { "a?.txt", "a:b.txt", "a/b", "tab\t.txt", "CON", "con.txt", "nul.tar.gz", "COM1", "lpt¹.txt", "aux .txt", "a.", "a ", " .txt", "", new string('a', 256), new string('a', 250) })
            check(BatchRename.Problem(at, bad) != null, "refuse the name " + (bad.Length > 30 ? bad.Length + " letters" : bad.Replace("\t", "<tab>")));
        foreach (var good in new[] { "a.txt", "console.txt", "COM10", "com.txt", ".settings", "über 100%.png", "a  b", "😀.png", new string('a', 249) })
            check(BatchRename.Problem(at, good) == null, "accept the name " + (good.Length > 30 ? good.Length + " letters" : good));
        reject(() => BatchRename.Validate(new(Case: "odd")), "refuse unknown rename options");
        reject(() => BatchRename.Validate(new(Digits: 7)), "refuse too many digits");
        reject(() => BatchRename.Validate(new(Find: new('a', 121))), "refuse very long text");
        check(BatchRename.Validate(new(Find: null!, After: null!)) is { Find: "", After: "" }, "missing text counts as empty");

        RenameFile[] Files(params string[] names) => [.. names.Select((n, i) => new RenameFile(n, Path.Combine(at, n), day.AddDays(-i), i == 1 ? null : day))];
        bool Listed(RenameFile[] files, string path, params string[] more) => files.Any(f => f.Path.Equals(path, StringComparison.OrdinalIgnoreCase)) || more.Any(m => Path.Combine(at, m).Equals(path, StringComparison.OrdinalIgnoreCase));
        string[] Order(string order) => [.. BatchRename.Sort(Files("p10.jpg", "p2.jpg", "P1.jpg"), order).Select(f => f.Id)];
        check(Order("name").SequenceEqual(["P1.jpg", "p2.jpg", "p10.jpg"]), "2 comes before 10");
        check(Order("oldest")[0] == "p2.jpg" && Order("newest")[^1] == "p2.jpg", "sort by date");
        var files = Files("a1.txt", "a2.txt", "b.txt");
        var plan = BatchRename.Plan(files, new(Find: "1", Replace: "2"), p => Listed(files, p));
        check(plan[0].Problem != null && plan[1].Problem == null, "a name used by a file that stays is a clash");
        plan = BatchRename.Plan(files, new(Before: "x", Find: "b", Replace: "B"), p => Listed(files, p, "XB.TXT"));
        check(plan.Count(r => r.Problem != null) == 1 && plan[2].Problem != null, "clash with another file in the folder, ignoring case");
        plan = BatchRename.Plan(Files("1.txt", "2.txt"), new(Find: "1", Replace: "2"), _ => true);
        check(plan[0].Problem != null, "clash with an unchanged file");
        plan = BatchRename.Plan(Files("aa.txt", "ab.txt"), new(Number: "none", Find: "a", Replace: ""), p => p.EndsWith("aa.txt") || p.EndsWith("ab.txt"));
        check(plan[0].Problem != null && plan[1] is { To: "b.txt", Problem: null }, "an empty name is refused, the others stay fine");
        plan = BatchRename.Plan(Files("x1.jpg", "x2.jpg"), new(Date: "taken", Number: "only"), p => p.Contains(@"\x"));
        check(plan[0] is { To: "2026-03-09 01.jpg", Problem: null } && plan[1].Problem != null, "a missing date is told, not guessed");
        plan = BatchRename.Plan(Files("1.txt", "2.txt", "3.txt"), new(Number: "only", Digits: 1, Start: 2), p => Listed(files, p) || p.Contains(@"\1.") || p.Contains(@"\2.") || p.Contains(@"\3."));
        check(plan.All(r => r.Problem == null) && plan[2].To == "4.txt", "names that move out of the way are free");
        check(BatchRename.Plan(Files("gone.txt"), new(Before: "x"), _ => false)[0].Problem != null, "a file that is gone is told");
        var many = new RenameFile[2000];
        for (int i = 0; i < many.Length; i++) many[i] = new("f" + i, Path.Combine(at, $"f{i}.txt"), day);
        var watch = System.Diagnostics.Stopwatch.StartNew();
        plan = BatchRename.Plan(many, new(Number: "only", Digits: 4), p => p.Contains(@"\f"));
        check(plan.All(r => r.Problem == null) && watch.ElapsedMilliseconds < 1500, "plan 2000 files quickly");
        reject(() => RenameLog.Rename("none", BatchRename.Plan(Files("gone.txt"), new(Before: "x"), _ => false), default, (_, _) => { }, (_, _) => { }, default), "never start with a problem in the list");

        // Every order must only ever move onto a free name, whatever the mix of chains and circles.
        var random = new Random(42);
        for (int round = 0; round < 300; round++)
        {
            int count = random.Next(1, 9);
            var sources = Enumerable.Range(0, 12).OrderBy(_ => random.Next()).Take(count).ToArray();
            var targets = Enumerable.Range(0, 12).OrderBy(_ => random.Next()).Take(count).ToArray();
            var disk = sources.Select((s, i) => (Name: $@"C:\{s}", i)).ToDictionary(x => x.Name, x => x.i);
            int temp = 0;
            foreach (var step in BatchRename.Steps([.. sources.Select((s, i) => (i, $@"C:\{s}", $@"C:\{targets[i]}")).Where(m => m.Item2 != m.Item3)], _ => $@"C:\t{temp++}"))
            {
                if (disk[step.From] != step.File || !disk.TryAdd(step.To, step.File)) throw new Exception("Bad rename order");
                disk.Remove(step.From);
            }
            if (disk.Count != count || targets.Where((t, i) => disk[$@"C:\{t}"] != i).Any()) throw new Exception("Wrong rename result");
        }
        check(true, "300 random mixes of swaps and chains end up right");
    }

    private static void Renames(string root, Action<bool, string> check, Action<Action, string> reject)
    {
        string folder = Path.Combine(root, "names"), log = Path.Combine(root, "undo.json");
        void Fresh(params string[] names)
        {
            if (Directory.Exists(folder)) Directory.Delete(folder, true);
            Directory.CreateDirectory(folder);
            foreach (var n in names) File.WriteAllText(Path.Combine(folder, n), n);
        }
        string Now() => string.Join(" ", new DirectoryInfo(folder).GetFiles().OrderBy(f => f.Name, StringComparer.Ordinal).Select(f => f.Name + "=" + File.ReadAllText(f.FullName)));
        RenameRow Row(string from, string to) => new(from, Path.Combine(folder, from), from, to, null);
        void Move(string from, string to) => File.Move(from, to);
        RenameReport Rename(Action<string, string> move, params RenameRow[] rows) => RenameLog.Rename(log, rows, DateTimeOffset.Now, move, (_, _) => { }, default);
        RenameReport Undo(Action<string, string>? move = null) => RenameLog.Load(log, File.Exists)!.Undo(File.Exists, move ?? Move, (_, _) => { }, default);

        Fresh("a", "b", "c", "d", "e");
        var before = Now();
        var report = Rename(Move, Row("a", "b"), Row("b", "a"), Row("c", "d"), Row("d", "f"), Row("e", "E"));
        check(report is { Done: 5, Total: 5, Stopped: null } && Now() == "E=e a=b b=a d=c f=d", "swap, chain and capitals in one batch");
        check(RenameLog.Load(log, File.Exists)!.Count(File.Exists) == 5, "the batch can be undone after a restart");
        report = Undo();
        check(report is { Done: 5, Left.Length: 0 } && Now() == before && !File.Exists(log), "undo puts every name back");
        Fresh("a", "b", "c");
        Rename(Move, Row("a", "b"), Row("b", "c"), Row("c", "a"));
        check(Now() == "a=c b=a c=b", "a circle of three");
        Undo();
        check(Now() == "a=a b=b c=c", "undo a circle");

        Fresh("a", "b", "c", "d");
        report = Rename((f, t) => { if (f.EndsWith("\\c")) throw new IOException("busy", unchecked((int)0x80070020)); Move(f, t); }, Row("a", "x"), Row("b", "y"), Row("c", "z"), Row("d", "w"));
        check(report is { Done: 2, Total: 4, File: "c", Stopped: "It is open in another app." } && Now() == "c=c d=d x=a y=b", "stop safely at a file in use");
        check(Undo().Done == 2 && Now() == "a=a b=b c=c d=d", "undo a batch that stopped halfway");

        Fresh("a", "b");
        int calls = 0;
        report = Rename((f, t) => { if (++calls == 3) throw new UnauthorizedAccessException(); Move(f, t); }, Row("a", "b"), Row("b", "a"));
        check(report is { Done: 0, Stopped: not null } && Now() == "a=a b=b" && !File.Exists(log), "a swap that fails halfway is put back");
        File.Move(Path.Combine(folder, "b"), Path.Combine(folder, "a2"));
        report = Rename((f, t) => { File.WriteAllText(t, "new"); Move(f, t); }, Row("a", "x"));
        check(report.Done == 0 && Now() == "a=a a2=b x=new", "never replace a file that appeared meanwhile");

        // The app ends in the middle of a swap, first after and then before the move itself.
        foreach (var moved in new[] { true, false })
        {
            Fresh("a", "b");
            calls = 0;
            try { Rename((f, t) => { if (++calls == 2) { if (moved) Move(f, t); throw new OutOfMemoryException(); } Move(f, t); }, Row("a", "b"), Row("b", "a")); }
            catch (OutOfMemoryException) { }
            // Drop the note that a real crash could not have written.
            var lines = File.ReadAllLines(log);
            File.WriteAllLines(log, lines.Where(l => !l.Contains("\"Sure\":true")));
            File.AppendAllText(log, "{\"File\":0,\"To");
            check(Undo().Left.Length == 0 && Now() == "a=a b=b", "undo after a crash " + (moved ? "just after" : "just before") + " a move");
        }

        Fresh("a", "b", "c");
        Rename(Move, Row("a", "x"), Row("b", "y"), Row("c", "z"));
        File.WriteAllText(Path.Combine(folder, "a"), "other");
        File.Delete(Path.Combine(folder, "y"));
        report = Undo();
        check(report is { Done: 1, Total: 2 } && report.Left.SequenceEqual(["x"]) && Now() == "a=other c=c x=a", "undo leaves a name that is used again");
        File.Delete(Path.Combine(folder, "a"));
        check(Undo().Done == 1 && Now() == "a=a c=c", "and can finish later");

        Fresh("a", "b");
        using var stop = new CancellationTokenSource();
        report = RenameLog.Rename(log, [Row("a", "x"), Row("b", "y")], default, Move, (_, _) => stop.Cancel(), stop.Token);
        check(report is { Done: 1, Stopped: not null } && Undo().Done == 1, "stop a batch and undo it");
        // The last file of a batch gets its old name used again. It was still renamed.
        Fresh("a", "b");
        Rename(Move, Row("a", "x"), Row("b", "y"));
        File.WriteAllText(Path.Combine(folder, "b"), "other");
        check(RenameLog.Load(log, File.Exists)!.Count(File.Exists) == 2, "a new file with an old name does not hide a rename");
        report = Undo();
        check(report is { Done: 1, Total: 2 } && report.Left.SequenceEqual(["y"]) && Now() == "a=a b=other y=b", "undo tells about the last file too");

        // A renamed file is deleted, and undo gives its place to another file of the batch.
        Fresh("a", "b", "d");
        Rename(Move, Row("a", "b"), Row("b", "c"), Row("d", "e"));
        File.Delete(Path.Combine(folder, "b"));
        File.WriteAllText(Path.Combine(folder, "d"), "other");
        Undo();
        check(Now() == "b=b d=other e=d", "undo around a deleted file");
        File.Delete(Path.Combine(folder, "d"));
        Undo();
        check(Now() == "b=b d=d", "a second undo never renames a file that is already right");

        // Nothing changes in a second batch, so the first one can still be undone.
        Fresh("a", "b");
        Rename(Move, Row("a", "x"));
        report = Rename((_, _) => throw new UnauthorizedAccessException(), Row("b", "y"));
        check(report.Done == 0 && RenameLog.Load(log, File.Exists)?.Count(File.Exists) == 1, "a batch that changed nothing keeps the earlier undo");
        File.AppendAllText(log, "{\"File\":0,\"To"); // cut off by a crash
        Undo((_, _) => throw new UnauthorizedAccessException());
        check(File.ReadAllLines(log).Count(l => l.StartsWith("{\"File\"") && l.EndsWith('}')) == 3, "a line cut off by a crash does not swallow the next one");
        Undo();
        check(Now() == "a=a b=b", "and the earlier batch is undone");

        // A swap stops halfway and the way back is closed as well.
        Fresh("a", "b");
        calls = 0;
        report = Rename((f, t) => { if (++calls > 1) throw new UnauthorizedAccessException(); Move(f, t); }, Row("a", "b"), Row("b", "a"));
        check(report is { Done: 0, Left.Length: 1 } && report.Left[0].StartsWith('~'), "a temporary name that stays is told");
        Undo();
        check(Now() == "a=a b=b", "undo removes the temporary name");

        foreach (var bad in new[] { "", "not json", "{\"Version\":2,\"Files\":[\"C:\\\\a\"]}", "{\"Version\":1,\"Files\":[\"a\"]}", "{\"Version\":1,\"Files\":[null]}" })
        {
            File.WriteAllText(log, bad);
            check(RenameLog.Load(log, File.Exists) == null, "ignore a damaged undo file");
        }
        File.WriteAllText(log, "{\"Version\":1,\"At\":\"2026-01-01T00:00:00Z\",\"Files\":[\"C:\\\\a\\\\b\"]}\n{\"File\":0,\"To\":\"C:\\\\other\\\\b\"}\n{\"File\":9,\"To\":\"C:\\\\a\\\\c\"}\n");
        check(RenameLog.Load(log, _ => true)!.Count(_ => true) == 0, "undo never leaves the folder of a file");
        File.Delete(log);
        reject(() => Rename(Move, Row("a", "a")), "nothing to rename");
    }

    private static void Same(string root, Action<bool, string> check, Action<Action, string> reject)
    {
        string folder = Path.Combine(root, "same"), skipped = Path.Combine(folder, "skip");
        Directory.CreateDirectory(Path.Combine(folder, "deep"));
        Directory.CreateDirectory(skipped);
        string At(string name) => Path.Combine(folder, name);
        var big = new byte[300_000];
        new Random(1).NextBytes(big);
        var middle = (byte[])big.Clone();
        middle[150_000]++; // same size, start and end
        File.WriteAllBytes(At("one.bin"), big);
        File.WriteAllBytes(At("deep\\two.bin"), big);
        File.WriteAllBytes(At("three.bin"), big);
        File.WriteAllBytes(At("middle.bin"), middle);
        File.WriteAllBytes(At("skip\\four.bin"), big);
        File.WriteAllBytes(At("hidden.bin"), big);
        File.SetAttributes(At("hidden.bin"), FileAttributes.Hidden);
        File.WriteAllBytes(At("cloud.bin"), big);
        File.SetAttributes(At("cloud.bin"), FileAttributes.Offline);
        File.WriteAllText(At("s1.txt"), "same");
        File.WriteAllText(At("s2.txt"), "same");
        File.WriteAllText(At("s3.txt"), "diff");
        File.WriteAllText(At("empty1"), "");
        File.WriteAllText(At("empty2"), "");
        check(CreateHardLinkW(At("link.bin"), At("one.bin"), 0), "hard link fixture");
        File.SetLastWriteTimeUtc(At("three.bin"), new DateTime(2020, 1, 1, 0, 0, 0, DateTimeKind.Utc));
        SameScan Scan(long minimum = 0) => Duplicates.Find(folder, minimum, [skipped], _ => { }, default);
        var scan = Scan();
        check(scan.Groups.Length == 2 && scan.Groups[0].Files.Length == 3 && scan.Groups[1].Size == 4, "find equal files, largest waste first");
        check(scan.Groups[0].Files[0].Path == At("three.bin"), "oldest copy first");
        check(!scan.Groups.SelectMany(g => g.Files).Any(f => f.Path.Contains("skip") || f.Path.Contains("hidden") || f.Path.Contains("cloud") || f.Path.Contains("middle")), "leave out other content, skipped folders, hidden and online files");
        check(scan.Groups[0].Files.Count(f => f.Path == At("one.bin") || f.Path == At("link.bin")) == 1, "two names of one file are not duplicates");
        check(Scan(1000).Groups.Length == 1, "respect the smallest size");
        try { Duplicates.Find(folder, 0, [], _ => { }, new(true)); throw new Exception("Scan ignored cancel"); } catch (OperationCanceledException) { check(true, "stop a duplicate scan"); }
        using (File.Open(At("s2.txt"), FileMode.Open, FileAccess.Read, FileShare.None)) check(Scan() is { Unread: 1, Groups.Length: 1 }, "tell about files in use");
        check(Duplicates.Inside(@"C:\Windows\Temp", [@"C:\windows\"]) && !Duplicates.Inside(@"C:\Windows2", [@"C:\Windows"]) && Duplicates.Inside(@"C:\Windows", [@"C:\Windows"]), "tell folders apart");

        var group = scan.Groups[0].Files;
        List<string> bin = [];
        void Bin(string path) { bin.Add(path); File.Move(path, path + ".gone"); }
        RecycleReport Recycle(params string[] ids) => Duplicates.Recycle(scan.Groups, ids.ToHashSet(), Bin, _ => { }, default);
        reject(() => Recycle(group.Select(f => f.Id).ToArray()), "never remove every copy");
        reject(() => Recycle(), "nothing chosen to remove");
        reject(() => Recycle("unknown"), "only listed files can be removed");
        check(bin.Count == 0, "a refused choice removes nothing");
        var keep = group[0];
        File.WriteAllBytes(keep.Path, middle);
        var result = Recycle(group[1].Id, group[2].Id);
        check(bin.Count == 0 && result is { Moved: 0, Problems.Length: 2 }, "nothing goes when the copy that stays has changed");
        File.SetLastWriteTimeUtc(keep.Path, keep.Modified);
        result = Recycle(group[1].Id, group[2].Id);
        check(bin.Count == 0 && result.Moved == 0, "content is checked again even when size and date look the same");
        File.WriteAllBytes(keep.Path, big);
        File.SetLastWriteTimeUtc(keep.Path, keep.Modified);
        File.AppendAllText(group[1].Path, "more");
        result = Recycle(group[1].Id, group[2].Id);
        check(bin.SequenceEqual([group[2].Path]) && result is { Moved: 1, Bytes: 300_000, Problems.Length: 1, Groups.Length: 2 }, "a changed copy stays, an equal one goes");
        check(result.Groups[0].Files.Length == 2, "removed files leave the list");
        using (File.Open(scan.Groups[1].Files[0].Path, FileMode.Open, FileAccess.Read, FileShare.None))
            check(Recycle(scan.Groups[1].Files[1].Id).Moved == 0, "nothing goes when the copy that stays cannot be read");
        // Someone swaps the copy for a second name of the file that stays.
        var (stays, goes) = (scan.Groups[1].Files[0], scan.Groups[1].Files[1]);
        File.Delete(goes.Path);
        check(CreateHardLinkW(goes.Path, stays.Path, 0), "second hard link fixture");
        var linked = scan.Groups[1] with { Files = [stays, goes with { Modified = stays.Modified }] };
        check(Duplicates.Recycle([linked], new HashSet<string> { goes.Id }, Bin, _ => { }, default) is { Moved: 0, Problems.Length: 1 }, "a hard link to the kept file is not a copy");
    }

    private static void Reads(string root, Action<bool, string> check)
    {
        string file = Path.Combine(root, "abc");
        File.WriteAllText(file, "abc");
        check(FileReads.Sums(file, _ => { }, default) == new Checksums("ba7816bf8f01cfea414140de5dae2223b00361a396177a9cb410ff61f20015ad", "a9993e364706816aba3e25717850c26c9cd0d89d", "900150983cd24fb0d6963f7d28e17f72"), "known checksums");
        check(PictureSize.Fit(4000, 3000, "width", 1000) == (1000, 750) && PictureSize.Fit(4000, 3000, "height", 1000) == (1333, 1000) && PictureSize.Fit(3000, 4000, "longest", 1000) == (750, 1000), "fit pictures");
        check(PictureSize.Fit(800, 600, "width", 1000) == (800, 600) && PictureSize.Fit(4000, 3000, "none", 100) == (4000, 3000) && PictureSize.Fit(10000, 1, "width", 10) == (10, 1), "never enlarge or vanish");
        check(PictureSize.Free(@"C:\x", "a", ".jpg", p => p is @"C:\x\a.jpg" or @"C:\x\a (2).jpg") == @"C:\x\a (3).jpg", "find a free name");
    }
}
