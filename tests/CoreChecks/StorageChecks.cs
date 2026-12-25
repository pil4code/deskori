using System.Diagnostics;
using Deskori.Core;

static class StorageChecks
{
    public static void Run(Action<bool, string> check, Action<Action, string> reject)
    {
        var root = StorageScan.RealPath(Path.GetTempPath(), true).TrimEnd('\\') + @"\deskori-storage-" + Workspace.Id();
        Directory.CreateDirectory(root);
        try { Tree(root, check, reject); Bounds(root, check); Changes(root, check, reject); Guard(root, check); History(root, check); }
        finally { Cmd($"rd /s /q \"\\\\?\\{root}\""); } // removes links without looking behind them
        check(!Directory.Exists(root), "storage: test files are gone");
    }
    private static void Cmd(string line)
    {
        using var run = Process.Start(new ProcessStartInfo("cmd.exe", "/c " + line) { CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true })!;
        run.StandardOutput.ReadToEnd();
        run.WaitForExit();
    }
    private static void Make(string path, int size)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllBytes(path, new byte[size]);
    }
    private static StorageScan Scan(string path, int most = StorageScan.MostKept) => StorageScan.Run(path, _ => { }, default, most);
    private static StorageView Open(StorageScan scan, string name)
    {
        var view = scan.View(null, _ => null);
        foreach (var part in name.Split('/')) view = scan.View(view.Items.Single(i => i.Name == part).Id, _ => null);
        return view;
    }

    private static void Tree(string root, Action<bool, string> check, Action<Action, string> reject)
    {
        string outside = Path.Combine(root, "outside"), place = Path.Combine(root, "place");
        Make(Path.Combine(outside, "big.bin"), 900_000);
        Make(Path.Combine(place, "Film.MP4"), 50_000);
        Make(Path.Combine(place, "empty.txt"), 0);
        Make(Path.Combine(place, "写真", "Отпуск", "été 🏖.jpg"), 20_000);
        Make(Path.Combine(place, "steamapps", "level.xyz"), 7_000);
        Make(Path.Combine(place, "level.xyz"), 3_000);
        string longFolder = place;
        for (int i = 0; i < 30; i++) longFolder = Path.Combine(longFolder, "a long folder name");
        Directory.CreateDirectory(@"\\?\" + longFolder);
        File.WriteAllBytes(@"\\?\" + longFolder + @"\deep.zip", new byte[1_000]);
        // Two names that only differ in a dot, which plain Windows calls mix up.
        foreach (var name in new[] { "dot", "dot." }) { Directory.CreateDirectory(@"\\?\" + Path.Join(place, name)); File.WriteAllBytes(@"\\?\" + Path.Join(place, name, name.Length + ".mp3"), new byte[name.Length * 100]); }
        Cmd($"mklink /J \"{Path.Combine(place, "junction")}\" \"{outside}\"");
        Cmd($"mklink /J \"{Path.Combine(place, "loop")}\" \"{place}\"");
        check(Directory.Exists(Path.Combine(place, "junction")) && Directory.Exists(Path.Combine(place, "loop")), "storage: junctions exist");
        var scan = Scan(place);
        var view = scan.View(null, _ => null);
        check(view.Bytes == 81_700 && view.Files == 8 && scan.Links == 2 && scan.Denied == 0, "storage: junctions are not followed and nothing counts twice");
        check(view.Items.Take(2).Select(i => i.Name).SequenceEqual(["Film.MP4", "写真"]) && view.Items[1] is { Folder: true, Kind: "pictures", Files: 1 }, "storage: largest first, any script");
        check(view.Kinds["video"] == 50_000 && view.Kinds["pictures"] == 20_000 && view.Kinds["archives"] == 1_000 && view.Kinds["apps"] == 7_000 && view.Kinds["other"] == 3_000 && view.Kinds["music"] == 700 && view.Kinds.Values.Sum() == view.Bytes, "storage: sorted by kind");
        check(view.Rest == 0 && view.RestFiles == 1 && view.Items.All(i => i.Name != "empty.txt"), "storage: empty files are only counted");
        check(Open(scan, "写真/Отпуск").Items.Single().Name == "été 🏖.jpg" && Open(scan, "dot.").Bytes == 400 && Open(scan, "dot").Bytes == 300, "storage: open folders by id");
        var deep = Open(scan, string.Join('/', Enumerable.Repeat("a long folder name", 30)));
        check(deep.Items.Single().Name == "deep.zip" && deep.Path == longFolder && deep.Crumbs.Length == 31, "storage: very long paths");
        check(view.Items[1].Inside.Single() is { Name: "Отпуск", Folder: true, Bytes: 20_000 }, "storage: a look inside");
        reject(() => scan.View(view.Items[0].Id, _ => null), "storage: a file does not open as a folder");
        reject(() => scan.View("made-up", _ => null), "storage: unknown ids are refused");
        reject(() => Scan(place).Find(view.Items[0].Id), "storage: ids of an older scan are refused");
        reject(() => Scan(Path.Combine(root, "missing")), "storage: a missing folder says so");

        string denied = Path.Combine(root, "denied");
        Make(Path.Combine(denied, "closed", "secret.txt"), 500);
        Make(Path.Combine(denied, "open.txt"), 700);
        Cmd($"icacls \"{Path.Combine(denied, "closed")}\" /deny *S-1-1-0:(RX)");
        try { var partial = Scan(denied); check(partial is { Denied: 1, Root.Bytes: 700 }, "storage: denied folders are skipped and counted"); }
        finally { Cmd($"icacls \"{Path.Combine(denied, "closed")}\" /remove:d *S-1-1-0"); }

        string sparse = Path.Combine(root, "sparse");
        Make(Path.Combine(sparse, "disk.vhdx"), 10);
        Cmd($"fsutil sparse setflag \"{Path.Combine(sparse, "disk.vhdx")}\"");
        using (var file = File.OpenWrite(Path.Combine(sparse, "disk.vhdx"))) file.SetLength(500_000_000);
        if (File.GetAttributes(Path.Combine(sparse, "disk.vhdx")).HasFlag(FileAttributes.SparseFile)) check(Scan(sparse).Root.Bytes < 1_000_000, "storage: only real space counts");
        Make(Path.Combine(root, "cloud", "online.mp4"), 5_000);
        File.SetAttributes(Path.Combine(root, "cloud", "online.mp4"), FileAttributes.Offline);
        check(Scan(Path.Combine(root, "cloud")) is { Online: 1, Root: { Bytes: 0, Files: 1 } }, "storage: cloud files take no space here");
    }

    private static void Bounds(string root, Action<bool, string> check)
    {
        string many = Path.Combine(root, "many");
        for (int i = 0; i < 300; i++) Make(Path.Combine(many, "flat", i + ".txt"), i + 1);
        var flat = Open(Scan(many), "flat");
        check(flat.Items.Length == 100 && flat.Items[0].Name == "299.txt" && flat.RestFiles == 200 && flat.Rest == 200 * 201 / 2 && flat.Bytes == 300 * 301 / 2, "storage: only the largest files keep their names");
        for (int i = 0; i < 120; i++) Make(Path.Combine(many, "deep", "f" + i % 12, "g" + i, "x.bin"), i == 77 ? 60_000 : 500);
        var full = Scan(many);
        var tight = Scan(many, 60);
        check(tight.Root.Bytes == full.Root.Bytes && tight.Root.Files == full.Root.Files && tight.Root.Kinds.SequenceEqual(full.Root.Kinds), "storage: little memory gives the same sums");
        int kept = 0;
        void Count(StorageFolder f) { kept += 1 + f.Largest.Length; f.Inside.ForEach(Count); }
        Count(tight.Root);
        check(kept <= 60 && Open(tight, "deep/f5/g77").Items.Single().Bytes == 60_000, "storage: the largest thing survives: " + kept);
        bool Adds(StorageFolder f) => f.Bytes == f.Small + f.Inside.Sum(x => x.Bytes) + f.Largest.Sum(x => x.Bytes) && f.Files == f.SmallFiles + f.Inside.Sum(x => x.Files) + f.Largest.Length && f.Inside.All(Adds);
        check(Adds(tight.Root) && Adds(full.Root), "storage: every folder adds up");

        using var stop = new CancellationTokenSource();
        bool stopped = false;
        try { StorageScan.Run(many, _ => stop.Cancel(), stop.Token); } catch (OperationCanceledException) { stopped = true; }
        check(stopped, "storage: a scan can be stopped");
        // Folders that vanish while the scan runs.
        bool gone = false;
        var after = StorageScan.Run(many, _ => { if (!gone) { gone = true; Directory.Delete(Path.Combine(many, "deep"), true); } }, default);
        check(after is { Denied: 0 } && after.Root.Bytes >= flat.Bytes, "storage: survives folders that vanish");
    }

    private static void Changes(string root, Action<bool, string> check, Action<Action, string> reject)
    {
        string place = Path.Combine(root, "change"), one = Path.Combine(place, "sub", "one.zip");
        Make(one, 4_000);
        Make(Path.Combine(place, "sub", "two.mp4"), 3_000);
        Make(Path.Combine(place, "sub", "in", "three.mp4"), 2_000);
        Make(Path.Combine(place, "four.txt"), 1_000);
        var scan = Scan(place);
        string Id(string folder, string name) => (folder.Length == 0 ? scan.View(null, _ => null) : Open(scan, folder)).Items.Single(i => i.Name == name).Id;
        string file = Id("sub", "one.zip"), sub = Id("", "sub"), inner = Id("sub", "in");
        check(scan.Unchanged(file, default) == one && scan.Unchanged(sub, default) == Path.Combine(place, "sub"), "storage: an unchanged item may go");
        File.AppendAllText(one, "x");
        reject(() => scan.Unchanged(file, default), "storage: a changed file stays");
        reject(() => scan.Unchanged(sub, default), "storage: a changed folder stays");
        // The same place now leads somewhere else.
        string real = Path.Combine(root, "elsewhere");
        Directory.Move(Path.Combine(place, "sub"), real);
        Cmd($"mklink /J \"{Path.Combine(place, "sub")}\" \"{real}\"");
        reject(() => scan.Unchanged(inner, default), "storage: a link put in the way is noticed");
        reject(() => scan.Unchanged(sub, default), "storage: a folder that became a link stays");
        Directory.Delete(Path.Combine(place, "sub"));
        reject(() => scan.Unchanged(sub, default), "storage: a missing item says so");
        string home = scan.Remove(file);
        var view = scan.View(home, _ => null);
        check(view is { Name: "sub", Bytes: 5_000, Files: 2 } && view.Kinds["archives"] == 0 && scan.Root.Bytes == 6_000, "storage: a removed file leaves every sum");
        scan.Remove(sub);
        check(scan.Root is { Bytes: 1_000, Files: 1 } && scan.Root.Kinds[0] == 0, "storage: a removed folder leaves every sum");
        reject(() => scan.Find(inner), "storage: nothing in a removed folder can be used");
        reject(() => scan.Remove(scan.View(null, _ => null).Id), "storage: the place itself stays");
    }

    private static void Guard(string root, Action<bool, string> check)
    {
        var guard = new StorageGuard([@"C:\Windows", @"C:\Program Files", @"C:\ProgramData", @"C:\Users\Sam\AppData\Local\Deskori"], [@"C:\Users\Sam", @"C:\Users\Public", @"C:\Users\Sam\AppData\Local", @"D:\Files\Documents"]);
        foreach (var path in new[] { @"C:\", @"C:\Windows", @"c:\windows\Temp\a.tmp", @"C:\Program Files\App", @"C:\ProgramData\x", @"C:\Users", @"C:\Users\Sam", @"C:\Users\Public", @"C:\Users\Sam\AppData", @"C:\Users\Sam\AppData\Local",
            @"C:\Users\Sam\AppData\Local\Deskori", @"C:\Users\Sam\AppData\Local\Deskori\workspace.json", @"D:\", @"D:\Program Files\Game", @"D:\WindowsApps", @"D:\$RECYCLE.BIN\x", @"C:\pagefile.sys", @"D:\Files", @"D:\Files\Documents",
            @"\\server\share\x", @"relative\x", @"C:\Data\..\Windows\x", @"D:\name.", @"D:\name ", @"C:\Windows.\x", @"D:\" + new string('x', 260) })
            check(guard.Why(path) != null, "storage: stays: " + path[..Math.Min(60, path.Length)]);
        foreach (var path in new[] { @"C:\Users\Sam\Videos\clip.mp4", @"C:\Users\Sam\AppData\Local\OldApp", @"C:\Windows.old", @"D:\Games", @"D:\Files\Documents\Taxes", @"C:\Users\Sam\AppData\Local\Deskori2" })
            check(guard.Why(path) == null, "storage: may go: " + path);
    }

    private static void History(string root, Action<bool, string> check)
    {
        const long MB = 1 << 20;
        var history = new StorageHistory(root);
        var day = new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);
        check(history.Replace(StorageHistory.Summary(@"D:\", day, 100 * MB, [new("Games", 50 * MB), new("Old", 40 * MB), new("Same", 10 * MB)])) == null, "storage: nothing to compare the first time");
        var growth = history.Replace(StorageHistory.Summary(@"d:\", day.AddDays(2), 190 * MB, [new("Games", 90 * MB), new("New", 70 * MB), new("Same", 10 * MB + 5)]))!;
        check(growth.At == day && growth.Before == 100 * MB && growth.Grew.Select(c => c.Name).SequenceEqual(["New", "Games"]) && growth.Shrank.Single() is { Name: "Old", After: 0 }, "storage: what grew the most");
        var many = StorageHistory.Summary(@"E:\", day, 1, [.. Enumerable.Range(1, 150).Select(i => new PlaceItem("i" + i, i * MB))]);
        check(many.Items.Length == 100 && many.Cut == 50 * MB, "storage: long lists are cut");
        check(StorageHistory.Compare(many, many with { Items = [new("late", 52 * MB)], Cut = 0 }).Grew.Single() is { Name: "late", Before: 50 * MB }, "storage: something that was not listed is never called larger than known");
        for (int i = 0; i < 20; i++) history.Replace(many with { Path = @"F:\" + i, At = day.AddDays(i) });
        check(history.Load().Length == StorageHistory.MostPlaces && history.Load()[0].Path == @"F:\19", "storage: a limited number of places");
        File.WriteAllText(Path.Combine(root, "storage-sizes.json"), """{"version":1,"places":[null,{"path":"X","items":[null]},{"path":"Y","bytes":-4,"items":[]}]}""");
        check(history.Load().Length == 0, "storage: damaged history is ignored");
        File.WriteAllText(Path.Combine(root, "storage-sizes.json"), "{oops");
        check(history.Load().Length == 0, "storage: unreadable history is ignored");
        history.Clear();
        check(history.Load().Length == 0 && Directory.GetFiles(root, "storage-sizes*").Length == 0, "storage: history can be forgotten");
    }
}
