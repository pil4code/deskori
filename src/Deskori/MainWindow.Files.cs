using System.Collections.Concurrent;
using System.Text.Json;
using Deskori.Core;
using Deskori.Windows;

namespace Deskori;

internal sealed partial class MainWindow
{
    /// <summary>A file the person chose in a Windows dialog. The page only knows its id.</summary>
    private sealed record Picked(string Id, string Path);
    private const int MostPictures = 500;
    private Picked[] renames = [], pictures = [];
    private Picked? checking;
    private (string Folder, SameScan Scan)? same;
    private string? sameFolder;
    private RenameRow[]? renamePlan;
    private string renameToken = "";
    private string? converted; // folder of the last converted copy
    private readonly ConcurrentDictionary<string, DateTime?> taken = new(StringComparer.OrdinalIgnoreCase);
    private (string Kind, CancellationTokenSource Stop)? fileJob;
    private Action<string> recycleFile = path => StartMenu.OnShellThread(() => { Integration.Recycle(path); return true; }).GetAwaiter().GetResult();
    private Action<string> recycleFolder = path => StartMenu.OnShellThread(() => { Integration.Recycle(path, true); return true; }).GetAwaiter().GetResult();
    private string UndoFile => Path.Combine(directory, "rename-undo.json");

    private static object Show(Picked file)
    {
        var info = new FileInfo(file.Path);
        return new { file.Id, info.Name, Folder = info.DirectoryName, Size = info.Exists ? info.Length : -1 };
    }

    private async Task<object?> FilesFeature(string command, JsonElement p)
    {
        switch (command)
        {
            case "files.state":
            {
                var (log, shown, one) = (UndoFile, pictures, checking);
                var (undo, list, single, formats) = await Task.Run(() => (UndoInfo(log), shown.Select(Show).ToArray(), one == null ? null : Show(one), PictureCopies.Formats));
                return new { Busy = fileJob?.Kind, Renames = renames.Length, Undo = undo, Pictures = list, Check = single, Formats = formats, Folder = sameFolder, Scan = same?.Scan, Converted = converted != null };
            }
            case "files.cancel": fileJob?.Stop.Cancel(); return null;

            case "files.rename.pick":
            {
                var chosen = await PickFiles("Choose files to rename", "All files (*.*)|*.*");
                if (chosen.Length == 0) return false;
                var next = Merge(p.GetProperty("add").GetBoolean() ? renames : [], chosen);
                if (next.Length > BatchRename.Most) throw new InvalidOperationException($"Rename up to {BatchRename.Most} files at a time.");
                (renames, renamePlan) = (next, null);
                return true;
            }
            case "files.rename.remove":
                NotBusy();
                var drop = Ids(p, BatchRename.Most);
                (renames, renamePlan) = ([.. renames.Where(f => !drop.Contains(f.Id))], null);
                return null;
            case "files.rename.plan": return await PlanRename(p.GetProperty("rules").Read<RenameRules>());
            case "files.rename.run":
            {
                // Exactly the names that were on screen, nothing worked out anew.
                if (renamePlan is not { } plan || p.Text("plan", 64) != renameToken) throw new InvalidOperationException("The list changed. Check the new names first.");
                renamePlan = null;
                string log = UndoFile;
                var (report, places) = await RunFileJob("rename", (progress, stop) =>
                {
                    var now = DateTimeOffset.Now;
                    var done = RenameLog.Rename(log, plan, now, File.Move, (n, total) => progress(new("rename", n, total)), stop);
                    return (done, RenameLog.Load(log, File.Exists) is { } last && last.At == now ? last.Places : null); // not those of an earlier batch
                });
                Follow(places ?? []);
                return new { report, Undo = await Task.Run(() => UndoInfo(log)) };
            }
            case "files.rename.undo":
            {
                string log = UndoFile;
                var (report, places) = await RunFileJob("undo", (progress, stop) =>
                {
                    var last = RenameLog.Load(log, File.Exists) ?? throw new InvalidOperationException("There is nothing to undo.");
                    var before = last.Places;
                    var done = last.Undo(File.Exists, File.Move, (n, total) => progress(new("undo", n, total)), stop);
                    return (done, before.Zip(last.Places, (b, a) => (b.To, a.To)).ToArray());
                });
                renamePlan = null;
                Follow(places);
                return new { report, Undo = await Task.Run(() => UndoInfo(log)) };
            }

            case "files.same.pick":
            {
                NotBusy();
                await Task.Yield(); // never open a dialog from inside a browser event
                using var picker = new FolderBrowserDialog { Description = "Choose a folder to search for duplicates", UseDescriptionForTitle = true, ShowNewFolderButton = false };
                if (picker.ShowDialog(this) != DialogResult.OK) return false;
                string folder = await Task.Run(() => SafeFolder(picker.SelectedPath));
                NotBusy();
                (sameFolder, same) = (folder, null);
                return true;
            }
            case "files.same.find":
            {
                string folder = sameFolder ?? throw new InvalidOperationException("Choose a folder first.");
                long minimum = p.GetProperty("minimum").GetInt64();
                if (minimum is < 0 or > 1L << 40) throw new ArgumentException("Choose a listed size.");
                same = null;
                try
                {
                    var scan = await RunFileJob("same", (progress, stop) => Duplicates.Find(SafeFolder(folder), minimum, SystemFolders(), progress, stop));
                    same = (folder, scan);
                    return scan;
                }
                catch (OperationCanceledException) { return null; }
            }
            case "files.same.recycle":
            {
                var ids = Ids(p, Duplicates.MostGroups * Duplicates.MostFiles);
                var (folder, scan) = same ?? throw new InvalidOperationException("Scan again first.");
                Duplicates.Check(scan.Groups, ids);
                var report = await RunFileJob("recycle", (progress, stop) => Duplicates.Recycle(scan.Groups, ids, recycleFile, progress, stop));
                same = (folder, scan with { Groups = report.Groups });
                return report;
            }
            case "files.same.reveal":
            {
                string id = p.Text("id", 64);
                var file = same?.Scan.Groups.SelectMany(g => g.Files).FirstOrDefault(f => f.Id == id) ?? throw new InvalidOperationException("Scan again and choose a listed file.");
                Integration.RevealFile(file.Path);
                return null;
            }

            case "files.pictures.pick":
            {
                var chosen = await PickFiles("Choose pictures", "Pictures|" + string.Join(";", PictureCopies.Endings.Select(e => "*" + e)));
                if (chosen.Length == 0) return false;
                if (chosen.Any(f => !PictureCopies.Endings.Contains(Path.GetExtension(f), StringComparer.OrdinalIgnoreCase))) throw new InvalidOperationException("Choose only pictures.");
                var next = Merge(p.GetProperty("add").GetBoolean() ? pictures : [], chosen);
                if (next.Length > MostPictures) throw new InvalidOperationException($"Convert up to {MostPictures} pictures at a time.");
                pictures = next;
                return true;
            }
            case "files.pictures.remove":
                NotBusy();
                var without = Ids(p, MostPictures);
                pictures = [.. pictures.Where(f => !without.Contains(f.Id))];
                return null;
            case "files.pictures.run": return await ConvertPictures(p.Read<PictureOptions>());
            case "files.pictures.open":
                if (converted == null || !Directory.Exists(converted)) throw new InvalidOperationException("That folder has moved or was deleted.");
                Integration.OpenFolder(converted);
                return null;

            case "files.check.pick":
            {
                var chosen = await PickFiles("Choose a file to check", "All files (*.*)|*.*", false);
                if (chosen.Length == 0) return false;
                checking = new(Workspace.Id(), chosen[0]);
                return true;
            }
            case "files.check.run":
            {
                string path = (checking ?? throw new InvalidOperationException("Choose a file first.")).Path;
                try
                {
                    return await RunFileJob("check", (progress, stop) =>
                    {
                        try
                        {
                            long done = 0, total = new FileInfo(path).Length;
                            return FileReads.Sums(path, n => progress(new("check", done += n, total)), stop);
                        }
                        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { throw new InvalidOperationException("Could not read this file. " + FileReads.Why(e)); }
                    });
                }
                catch (OperationCanceledException) { return null; }
            }
        }
        throw new ArgumentException("Unknown command.");
    }

    private static object? UndoInfo(string file)
    {
        if (RenameLog.Load(file, File.Exists) is not { } log || log.Count(File.Exists) is var count && count == 0) return null;
        var (from, to) = log.Example(File.Exists);
        return new { Count = count, log.At, From = from, To = to };
    }

    private void NotBusy()
    {
        if (fileJob != null || storageMoving) throw new InvalidOperationException("Wait until the current file task is done, or stop it first.");
    }

    /// <summary>Runs one file task at a time, away from the window. The page gets its progress a few times a second.</summary>
    private async Task<T> RunFileJob<T>(string kind, Func<Action<FileProgress>, CancellationToken, T> work)
    {
        NotBusy();
        using var stop = new CancellationTokenSource();
        fileJob = (kind, stop);
        Task<T>? running = null;
        // Quitting ends the process. Wait a moment, so no file is left halfway, such as under the temporary name of a swap.
        void Leave(object? sender, FormClosedEventArgs e)
        {
            stop.Cancel();
            try { running?.Wait(3000); } catch (AggregateException) { }
        }
        FormClosed += Leave;
        IProgress<FileProgress> page = new Progress<FileProgress>(step => { if (fileJob?.Stop == stop) Push("files", new { Kind = kind, step.Stage, step.Done, step.Total }); });
        long next = 0;
        void Step(FileProgress step)
        {
            if (Environment.TickCount64 < next) return;
            next = Environment.TickCount64 + 120;
            page.Report(step);
        }
        try { return await (running = Task.Run(() => work(Step, stop.Token))); }
        finally
        {
            FormClosed -= Leave;
            fileJob = null;
            Push("files", new { Kind = "idle" });
        }
    }

    private async Task<string[]> PickFiles(string title, string filter, bool several = true)
    {
        NotBusy();
        await Task.Yield(); // never open a dialog from inside a browser event
        using var picker = new OpenFileDialog { Title = title, Filter = filter, Multiselect = several, CheckFileExists = true, RestoreDirectory = true, DereferenceLinks = false };
        if (picker.ShowDialog(this) != DialogResult.OK) return [];
        NotBusy();
        return [.. picker.FileNames.Select(Path.GetFullPath)];
    }

    private static Picked[] Merge(Picked[] old, string[] paths) =>
        [.. old, .. paths.Where(p => !old.Any(o => o.Path.Equals(p, StringComparison.OrdinalIgnoreCase))).Distinct(StringComparer.OrdinalIgnoreCase).Select(p => new Picked(Workspace.Id(), p))];
    private static HashSet<string> Ids(JsonElement p, int most)
    {
        var list = p.GetProperty("ids");
        if (list.GetArrayLength() > most) throw new ArgumentException("Too many files.");
        return [.. list.EnumerateArray().Select(x => x.GetString() ?? "")];
    }

    /// <summary>The chosen list keeps pointing at the same files after a rename.</summary>
    private void Follow((string From, string To)[] places)
    {
        var map = places.Where(p => p.From != p.To).ToDictionary(p => p.From, p => p.To, StringComparer.OrdinalIgnoreCase);
        renames = [.. renames.Select(f => map.TryGetValue(f.Path, out var now) ? f with { Path = now } : f)];
        pictures = [.. pictures.Select(f => map.TryGetValue(f.Path, out var now) ? f with { Path = now } : f)];
        FollowShelf(map);
        if (checking != null && map.TryGetValue(checking.Path, out var moved)) checking = checking with { Path = moved };
        taken.Clear();
    }

    private async Task<object> PlanRename(RenameRules rules)
    {
        NotBusy();
        rules = BatchRename.Validate(rules);
        var files = renames;
        var rows = await Task.Run(async () =>
        {
            if (rules.Date == "taken")
                await Parallel.ForEachAsync(files, new ParallelOptions { MaxDegreeOfParallelism = 4 }, async (f, _) =>
                {
                    if (!taken.ContainsKey(f.Path)) taken[f.Path] = await PictureCopies.Taken(f.Path);
                });
            return BatchRename.Plan(files.Select(f => new RenameFile(f.Id, f.Path, File.GetLastWriteTime(f.Path), rules.Date == "taken" ? taken.GetValueOrDefault(f.Path) : null)), rules, Path.Exists);
        });
        if (files != renames || fileJob != null) throw new InvalidOperationException("The list changed. Try again.");
        (renamePlan, renameToken) = (rows, Workspace.Id());
        return new { Plan = renameToken, Rows = rows.Select(r => new { r.Id, Folder = Path.GetDirectoryName(r.Path), r.From, r.To, r.Problem }) };
    }

    private static readonly Lazy<string[]> systemFolders = new(FindSystemFolders);
    private static string[] SystemFolders() => systemFolders.Value;
    private static string[] FindSystemFolders()
    {
        static string At(Environment.SpecialFolder place) => Environment.GetFolderPath(place);
        return SafeMove.WithReal(new[]
        {
            At(Environment.SpecialFolder.Windows), At(Environment.SpecialFolder.ProgramFiles), At(Environment.SpecialFolder.ProgramFilesX86), At(Environment.SpecialFolder.CommonApplicationData),
            Path.GetDirectoryName(At(Environment.SpecialFolder.ApplicationData)) ?? "" // app data, both kinds
        }.Where(f => f.Length > 3));
    }

    /// <summary>Only drives with a Recycle Bin, and never folders that belong to Windows or to programs.</summary>
    private static string SafeFolder(string path)
    {
        path = Path.GetFullPath(path);
        var info = new DirectoryInfo(path);
        if (!info.Exists) throw new InvalidOperationException("That folder has moved or was deleted.");
        if (path.StartsWith(@"\\", StringComparison.Ordinal) || new DriveInfo(Path.GetPathRoot(path)!).DriveType != DriveType.Fixed)
            throw new InvalidOperationException("That drive has no Recycle Bin. Choose a folder on a drive inside this PC.");
        if (info.LinkTarget != null) throw new InvalidOperationException("That is a link to another folder. Choose the real folder.");
        if (Duplicates.Inside(path, SystemFolders()) || Duplicates.Inside(SafeMove.Real(path), SystemFolders())) throw new InvalidOperationException("That folder belongs to Windows or your apps. Choose one with your own files.");
        return path;
    }

    private async Task<object> ConvertPictures(PictureOptions options)
    {
        if (!PictureCopies.Formats.Contains(options.Format) || options.Quality is < 30 or > 100 || options.Side is not ("none" or "width" or "height" or "longest") ||
            options.Side != "none" && options.Limit is < 16 or > 20000) throw new ArgumentException("Use a size from 16 to 20000 and a quality from 30 to 100.");
        var files = pictures;
        if (files.Length == 0) throw new InvalidOperationException("Choose pictures first.");
        var (copies, problems, stopped) = await RunFileJob("convert", (progress, stop) =>
        {
            List<PictureCopy> copies = [];
            List<string> problems = [];
            bool stopped = false;
            for (int i = 0; i < files.Length && !stopped; i++)
            {
                progress(new("convert", i, files.Length));
                try { copies.Add(PictureCopies.Convert(files[i].Path, options, stop).GetAwaiter().GetResult()); }
                catch (OperationCanceledException) { stopped = true; }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidOperationException or ArgumentException or System.Runtime.InteropServices.COMException or OutOfMemoryException)
                { problems.Add(Path.GetFileName(files[i].Path) + ": " + FileReads.Why(e)); }
            }
            return (copies, problems, stopped);
        });
        if (copies.Count > 0) converted = Path.GetDirectoryName(copies[^1].Path);
        return new
        {
            Saved = copies.Count, Total = files.Length, Before = copies.Sum(c => c.Before), After = copies.Sum(c => c.After), Animated = copies.Count(c => c.Animated),
            Problems = problems.Take(20), Failed = problems.Count, Stopped = stopped, Folder = converted == null ? null : PictureCopies.Folder,
            Folders = copies.Select(c => Path.GetDirectoryName(c.Path)).Distinct(StringComparer.OrdinalIgnoreCase).Count()
        };
    }
}
