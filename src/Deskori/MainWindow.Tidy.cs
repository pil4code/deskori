using System.Collections.Specialized;
using System.Text.Json;
using Microsoft.Web.WebView2.Core;
using Deskori.Core;
using Deskori.Windows;

namespace Deskori;

internal sealed partial class MainWindow
{
    private Func<string, string?> tidyPlace = place => place == "downloads" ? Places.Downloads() : Places.Desktop(); // checks use folders of their own
    private Action<string[]> copyFiles = paths => { var list = new StringCollection(); list.AddRange(paths); Clipboard.SetFileDropList(list); };
    private (string Id, string Path)? tidyPicked, tidyRuleFolder; // folders chosen in a Windows dialog
    private (string Id, string Folder, TidyRow[] Rows)? tidyPlan;
    private CancellationTokenSource? tidyLook;
    private string? tidied, shelfSent;
    private string TidyUndoFile => Path.Combine(directory, "tidy-undo.json");

    private async Task<object?> TidyFeature(string command, JsonElement p)
    {
        switch (command)
        {
            case "tidy.state":
            {
                var (log, shelf, picked) = (TidyUndoFile, store.Current.Tidy.Shelf, tidyPicked?.Path);
                var (undo, items) = await Task.Run(() => (TidyUndoInfo(log), ShelfView(shelf)));
                return new { Busy = fileJob?.Kind, Undo = undo, Shelf = items, Folder = picked };
            }
            case "tidy.cancel": fileJob?.Stop.Cancel(); return null;

            case "tidy.pick":
            {
                if (await PickFolder("Choose a folder to tidy", false) is not { } folder) return null;
                folder = await Task.Run(() => TidyFolder(folder));
                tidyPicked = (Workspace.Id(), folder);
                return folder;
            }
            case "tidy.plan": return await PlanTidy(p.Text("place"), p.Text("by"), p.GetProperty("shortcuts").GetBoolean());
            case "tidy.run":
            {
                // Exactly the files that were on screen, without those the person took out.
                if (tidyPlan is not { } plan || p.Text("plan", 64) != plan.Id) throw new InvalidOperationException("The preview is out of date. Look at it again first.");
                NotBusy();
                if (p.GetProperty("off").GetArrayLength() > Tidy.Most) throw new ArgumentException("Too many files.");
                var off = p.GetProperty("off").EnumerateArray().Select(x => x.GetInt32()).ToHashSet();
                var rows = plan.Rows.Where(r => r.Problem == null && !off.Contains(r.Id)).ToArray();
                if (rows.Length == 0) throw new InvalidOperationException("Choose at least one file.");
                tidyPlan = null;
                string log = TidyUndoFile;
                var (report, places) = await RunFileJob("tidy", (progress, stop) =>
                {
                    // Every check is made again for every file, because folders can be swapped for links meanwhile.
                    if (!string.Equals(TidyFolder(plan.Folder), plan.Folder, StringComparison.OrdinalIgnoreCase)) throw new InvalidOperationException("That folder leads somewhere else now. Look at it again first.");
                    var at = DateTimeOffset.Now;
                    string? Check(TidyRow row) => TidyTarget(plan.Folder, row.Folder) ?? StillSame(row);
                    var done = TidyLog.Run(log, plan.Folder, rows, at, SafeMove.Move, Check, (n, total) => progress(new("tidy", n, total)), stop);
                    return (done, TidyLog.Load(log) is { } last && last.At == at ? last.Places : []);
                });
                if (report.Done > 0) tidied = plan.Folder;
                Follow([.. places.Select(x => (x.Key, x.Value))]);
                return new { report, Undo = await Task.Run(() => TidyUndoInfo(log)) };
            }
            case "tidy.undo":
            {
                string log = TidyUndoFile;
                var (report, places) = await RunFileJob("tidyUndo", (progress, stop) =>
                {
                    var last = TidyLog.Load(log) ?? throw new InvalidOperationException("There is nothing to undo.");
                    var before = last.Places;
                    var done = last.Undo(Path.Exists, SafeMove.Move, SafeMove.Busy, (n, total) => progress(new("undo", n, total)), stop);
                    var after = last.Places;
                    return (done, before.Where(x => !after.ContainsKey(x.Key)).Select(x => (x.Value, x.Key)).ToArray());
                });
                tidyPlan = null;
                Follow(places);
                return new { report, Undo = await Task.Run(() => TidyUndoInfo(log)) };
            }
            case "tidy.open":
                if (tidied == null || !Directory.Exists(tidied)) throw new InvalidOperationException("That folder has moved or was deleted.");
                Integration.OpenFolder(tidied);
                return null;

            case "tidy.rule.folder":
            {
                if (await PickFolder("Choose where these files go", true) is not { } folder) return null;
                if (await Task.Run(() => SendTarget(folder)) is { } problem) throw new InvalidOperationException(problem);
                tidyRuleFolder = (Workspace.Id(), folder);
                return new { tidyRuleFolder.Value.Id, tidyRuleFolder.Value.Path };
            }
            case "tidy.rule.save":
            {
                var set = store.Current.Tidy;
                string id = p.Text("id", 64, false), chosen = p.Text("folder", 64, false);
                var old = set.Rules.FirstOrDefault(r => r.Id == id);
                // The page never names a path. It only says which chosen folder it means.
                string? folder = chosen == "" ? null : chosen == "keep" ? old?.Folder : tidyRuleFolder is { } picked && picked.Id == chosen ? picked.Path : null;
                if (chosen != "" && folder == null) throw new InvalidOperationException("Choose the folder again.");
                SaveTidy(Tidy.Save(set, new(id, p.Text("when", 16), p.Text("value", 120), folder == null ? p.Text("to", 60) : "", folder, old?.Enabled ?? true)));
                return null;
            }
            case "tidy.rule.toggle":
            case "tidy.rule.delete":
            {
                var set = store.Current.Tidy;
                string id = p.Text("id", 64);
                if (!set.Rules.Any(r => r.Id == id)) throw new InvalidOperationException("That rule no longer exists.");
                SaveTidy(set with { Rules = command == "tidy.rule.delete" ? [.. set.Rules.Where(r => r.Id != id)] : [.. set.Rules.Select(r => r.Id == id ? r with { Enabled = !r.Enabled } : r)] });
                return null;
            }
            case "tidy.rule.shift": SaveTidy(Tidy.Shift(store.Current.Tidy, p.Text("id", 64), p.GetProperty("by").GetInt32())); return null;
            case "tidy.suggest":
            {
                int most = p.GetProperty("most").GetInt32();
                if (most is < 5 or > 1000) throw new ArgumentException("Choose a listed number.");
                Commit(store.Current with { Tidy = store.Current.Tidy with { Suggest = p.GetProperty("on").GetBoolean(), Most = most } });
                nextTidyCount = 0;
                return null;
            }

            case "tidy.shelf.add":
            {
                var chosen = await PickFiles("Choose files for the shelf", "All files (*.*)|*.*");
                return chosen.Length == 0 ? null : await PutOnShelf(chosen);
            }
            case "tidy.shelf.remove":
            {
                var drop = Ids(p, Tidy.MostShelf);
                Commit(store.Current with { Tidy = store.Current.Tidy with { Shelf = [.. store.Current.Tidy.Shelf.Where(s => !drop.Contains(s.Id))] } });
                return null;
            }
            case "tidy.shelf.copy":
            {
                var paths = store.Current.Tidy.Shelf.Select(s => s.Path).ToArray();
                var there = await Task.Run(() => paths.Where(File.Exists).ToArray());
                if (there.Length == 0) throw new InvalidOperationException("None of these files can be found.");
                try { copyFiles(there); }
                catch (System.Runtime.InteropServices.ExternalException) { throw new InvalidOperationException("Another app is using the clipboard. Try again."); }
                return new { there.Length, Missing = paths.Length - there.Length };
            }
            case "tidy.shelf.send":
            {
                bool remove = p.GetProperty("move").GetBoolean();
                if (store.Current.Tidy.Shelf.Length == 0) throw new InvalidOperationException("The shelf is empty.");
                if (await PickFolder(remove ? "Choose where to move the files" : "Choose where to copy the files", true) is not { } folder) return null;
                return await SendShelf(folder, remove);
            }
            case "tidy.shelf.open":
                if (shelfSent == null || !Directory.Exists(shelfSent)) throw new InvalidOperationException("That folder has moved or was deleted.");
                Integration.OpenFolder(shelfSent);
                return null;
            case "tidy.shelf.reveal":
            {
                string id = p.Text("id", 64);
                Integration.RevealFile((store.Current.Tidy.Shelf.FirstOrDefault(s => s.Id == id) ?? throw new InvalidOperationException("That file is no longer on the shelf.")).Path);
                return null;
            }
        }
        throw new ArgumentException("Unknown command.");
    }

    private void SaveTidy(TidySet set)
    {
        Commit(store.Current with { Tidy = set });
        tidyPlan = null; // made with the old rules
    }

    private async Task<string?> PickFolder(string title, bool create)
    {
        NotBusy();
        await Task.Yield(); // never open a dialog from inside a browser event
        using var picker = new FolderBrowserDialog { Description = title, UseDescriptionForTitle = true, ShowNewFolderButton = create };
        if (picker.ShowDialog(this) != DialogResult.OK) return null;
        NotBusy();
        return Path.GetFullPath(picker.SelectedPath);
    }

    // Tidying a folder

    private static object? TidyUndoInfo(string file) => TidyLog.Load(file) is { } log && log.Count(Path.Exists) is > 0 and var count ? new { Count = count, log.At, log.Folder } : null;

    /// <summary>The real folder, or an explanation why it is left alone.</summary>
    private static string TidyFolder(string path)
    {
        if (!Directory.Exists(path)) throw new InvalidOperationException("That folder has moved or was deleted.");
        path = SafeMove.Real(path);
        if (path.StartsWith(@"\\", StringComparison.Ordinal) || new DriveInfo(Path.GetPathRoot(path)!).DriveType is not (DriveType.Fixed or DriveType.Removable))
            throw new InvalidOperationException("Only folders on a drive of this PC can be tidied.");
        if (Tidy.Refuse(path, SafeMove.Real(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile)), SystemFolders()) is { } why) throw new InvalidOperationException(why);
        return path;
    }

    /// <summary>Why files may not go to this folder, or null.</summary>
    private static string? SendTarget(string folder)
    {
        try
        {
            if (File.Exists(folder)) return "A file already has the name of this folder.";
            if (!Directory.Exists(folder)) return "The chosen folder cannot be found.";
            return Duplicates.Inside(SafeMove.Real(folder), SystemFolders()) ? "That folder belongs to Windows or your apps." : null;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return "Windows does not allow access to this folder."; }
    }
    /// <summary>Folders inside the tidied one are made when needed. Chosen ones have to be there.</summary>
    private static string? TidyTarget(string root, string folder) => !Path.Exists(folder) && string.Equals(Path.GetDirectoryName(folder), root, StringComparison.OrdinalIgnoreCase) ? null :
        SendTarget(folder) ?? (Leads(folder, root) ? "That folder leads back to the one you tidy." : null);
    private static bool Leads(string folder, string root) => SafeMove.WithReal([folder]).Contains(root, StringComparer.OrdinalIgnoreCase);

    private static string? StillSame(TidyRow row)
    {
        var info = new FileInfo(row.Path);
        if (!info.Exists) return "It was moved, renamed or deleted.";
        if (info.Length != row.Size || info.LastWriteTimeUtc != row.Modified) return "It changed since the preview.";
        if ((info.Attributes & (FileAttributes.Hidden | FileAttributes.System | FileReads.Online)) != 0) return "It is hidden or only online now.";
        return SafeMove.Busy(row.Path) ? "It is open in another app." : null;
    }

    private async Task<object> PlanTidy(string place, string by, bool shortcuts)
    {
        NotBusy();
        if (place is not ("downloads" or "desktop" or "folder")) throw new ArgumentException("Choose a folder.");
        tidyLook?.Cancel(); // the person already chose something else
        var look = tidyLook = new();
        tidyPlan = null;
        var (find, picked, rules) = (tidyPlace, tidyPicked?.Path, store.Current.Tidy.Rules);
        try
        {
            var (folder, desktop, files, left, plan) = await Task.Run(() =>
            {
                string folder = TidyFolder((place == "folder" ? picked : find(place)) ?? throw new InvalidOperationException("Windows does not say where this folder is."));
                bool desktop = find("desktop") is { } at && Directory.Exists(at) && string.Equals(SafeMove.Real(at), folder, StringComparison.OrdinalIgnoreCase);
                // A rule can name this very folder through a link. Its files are in place then.
                rules = [.. rules.Select(r => r is { Enabled: true, Folder: { } to } && by == "rules" && Leads(to, folder) ? r with { Folder = folder } : r)];
                try
                {
                    var (files, left) = Tidy.Look(folder, shortcuts || !desktop, look.Token);
                    return (folder, desktop, files, left, Tidy.Plan(folder, files, by, rules, DateTime.UtcNow, to => TidyTarget(folder, to), Path.Exists));
                }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException) { throw new InvalidOperationException("Could not read this folder. " + FileReads.Why(e)); }
            });
            look.Token.ThrowIfCancellationRequested();
            NotBusy();
            tidyPlan = (Workspace.Id(), folder, plan.Rows);
            string[] folders = [.. plan.Rows.Select(r => r.Folder).Distinct()];
            var turn = folders.Select((f, i) => (f, i)).ToDictionary(x => x.f, x => x.i);
            bool EndsWith(string ending) => files.Any(f => f.Path.EndsWith(ending, StringComparison.OrdinalIgnoreCase));
            return new
            {
                Plan = tidyPlan.Value.Id, Folder = folder, Desktop = desktop, Left = left, plan.Stay, App = EndsWith(".exe") && EndsWith(".dll"),
                Folders = folders.Select(f => string.Equals(Path.GetDirectoryName(f), folder, StringComparison.OrdinalIgnoreCase) ? new { Name = Path.GetFileName(f), Inside = true } : new { Name = f, Inside = false }),
                Rows = plan.Rows.Select(r => new { r.Id, Name = Path.GetFileName(r.Path), To = turn[r.Folder], As = r.Name == Path.GetFileName(r.Path) ? null : r.Name, r.Size, r.Modified, r.Problem })
            };
        }
        catch (OperationCanceledException) { throw new InvalidOperationException("Another folder was chosen."); }
        finally
        {
            if (tidyLook == look) tidyLook = null;
            look.Dispose();
        }
    }

    // The shelf

    private static object[] ShelfView(ShelfItem[] shelf) => [.. shelf.Select(s =>
    {
        var info = new FileInfo(s.Path);
        return (object)new { s.Id, Name = Path.GetFileName(s.Path), Folder = Path.GetDirectoryName(s.Path), Size = info.Exists ? info.Length : -1 };
    })];

    private async Task<object?> PutOnShelf(string[] paths)
    {
        var there = await Task.Run(() => paths.Where(x => x.Length is > 0 and <= 32000 && Path.IsPathFullyQualified(x) && File.Exists(x) && Path.GetFullPath(x).EndsWith(Path.GetFileName(x), StringComparison.Ordinal)).Select(Path.GetFullPath).ToArray());
        int before = store.Current.Tidy.Shelf.Length;
        var set = Tidy.Shelve(store.Current.Tidy, there, DateTimeOffset.Now);
        if (set != store.Current.Tidy) Commit(store.Current with { Tidy = set });
        return new { Added = set.Shelf.Length - before, Refused = paths.Length - there.Length };
    }

    /// <summary>The page cannot see paths. WebView2 hands over the files that were really dropped.</summary>
    private Task<object?> DropOnShelf(IReadOnlyList<object>? dropped)
    {
        // Read before anything waits, the list belongs to the event.
        string[] paths = [.. (dropped ?? []).OfType<CoreWebView2File>().Take(Tidy.MostShelf + 1).Select(f => f.Path ?? "")];
        if (paths.Length == 0) throw new InvalidOperationException("Only files from this PC can go on the shelf.");
        return PutOnShelf(paths);
    }

    private void FollowShelf(Dictionary<string, string> places)
    {
        var set = Tidy.Follow(store.Current.Tidy, places);
        if (set != store.Current.Tidy) Keep(store.Current with { Tidy = set });
    }

    private async Task<object> SendShelf(string folder, bool remove)
    {
        var items = store.Current.Tidy.Shelf;
        var (report, places) = await RunFileJob("shelf", (progress, stop) =>
        {
            if (SendTarget(folder) is { } refused) throw new InvalidOperationException(refused);
            SafeMove.Sweep([folder]);
            List<TidyTrouble> problems = [];
            List<(string, string)> places = [];
            var sizes = items.Select(s => new FileInfo(s.Path) is { Exists: true } f ? f.Length : 0).ToArray();
            long bytes = 0, before = 0, total = sizes.Sum();
            int done = 0;
            bool stopped = false;
            for (int i = 0; i < items.Length && !stopped; before += sizes[i++])
            {
                string from = items[i].Path, name = Path.GetFileName(from);
                void Step(long n) => progress(new("bytes", before + Math.Min(n, sizes[i]), total));
                Step(0);
                try
                {
                    if (!File.Exists(from)) throw new FileNotFoundException();
                    if (remove && string.Equals(SafeMove.Real(Path.GetDirectoryName(from)!), SafeMove.Real(folder), StringComparison.OrdinalIgnoreCase)) { problems.Add(new(name, "It is in this folder already.")); continue; }
                    if (remove && SafeMove.Busy(from)) { problems.Add(new(name, "It is open in another app.")); continue; }
                    string to = Path.Combine(folder, Tidy.Free(folder, name, Path.Exists));
                    if (BatchRename.Problem(folder, Path.GetFileName(to)) is { } bad) { problems.Add(new(name, bad)); continue; }
                    if (remove) SafeMove.Move(from, to, Step, stop);
                    else SafeMove.Copy(from, to, false, Step, stop);
                    if (remove) places.Add((from, to));
                    done++;
                    bytes += sizes[i];
                }
                catch (OperationCanceledException) { stopped = true; }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidOperationException or ArgumentException) { problems.Add(new(name, FileReads.Why(e))); }
            }
            return (new TidyReport(done, items.Length, bytes, [.. problems.Take(20)], problems.Count, stopped), places.ToArray());
        });
        if (report.Done > 0) shelfSent = folder;
        Follow(places);
        return report;
    }

    // Suggestions

    private long nextTidyCount;
    private bool countingTidy;
    private void TidyStep(long time)
    {
        if (verify || countingTidy || time < nextTidyCount) return;
        nextTidyCount = time + 3600000;
        if (Tidy.Due(store.Current.Tidy, DateTimeOffset.Now) && !store.Current.Settings.Quiet) _ = SuggestTidy();
    }

    private async Task SuggestTidy()
    {
        countingTidy = true;
        try
        {
            var find = tidyPlace;
            int count = await Task.Run(() => find("downloads") is { } folder && Directory.Exists(folder) ? Tidy.Count(folder) : 0);
            var state = store.Current;
            if (quitting || count <= state.Tidy.Most || state.Settings.Quiet || !Tidy.Due(state.Tidy, DateTimeOffset.Now)) return;
            Keep((state with { Tidy = state.Tidy with { Suggested = DateTimeOffset.Now } })
                .Notify("tidy", "Time for a tidy?", $"Downloads has {count} loose files. Tidy up shows you where they could go. Nothing moves until you say so.", DateTimeOffset.Now));
            var alert = store.Current.Alerts[0];
            if (verify || !state.Settings.Banners) return;
            if (ready && Visible && ContainsFocus && WindowState != FormWindowState.Minimized) Push("banner", alert);
            else Balloon(7000, alert.Title, alert.Body, "tidy");
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { System.Diagnostics.Debug.WriteLine(e); } // never interrupts anyone
        finally { countingTidy = false; }
    }
}
