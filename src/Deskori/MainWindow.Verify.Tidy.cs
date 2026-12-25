#if DEBUG
using System.Text.Json;
using Deskori.Core;
using Deskori.Windows;

namespace Deskori;

internal sealed partial class MainWindow
{
    /// <summary>Drives the Tidy up page in the real app, with made up files in the separate test folder.</summary>
    private async Task VerifyTidy(Checker t)
    {
        string root = Path.Combine(directory, "tidy-check");
        if (Directory.Exists(root)) Directory.Delete(root, true);
        string Folder(string name) => Directory.CreateDirectory(Path.Combine(root, name)).FullName;
        string downloads = Folder("Downloads"), desktop = Folder("Desktop"), away = Folder("away"), target = Folder("target");
        string[] Tree(string at) => [.. Directory.EnumerateFiles(at, "*", SearchOption.AllDirectories).Select(f => Path.GetRelativePath(at, f) + "=" + File.ReadAllText(f)).Order(StringComparer.Ordinal)];
        Task Click(string text) => t.Js($"[...document.querySelectorAll('main button, dialog button')].filter(b=>b.textContent.startsWith('{text}')&&!b.disabled).at(-1).click()");
        Task Ready(string text) => t.WaitFor($"[...document.querySelectorAll('main button, dialog button')].some(b=>b.textContent.startsWith('{text}')&&!b.disabled)");
        async Task Until(Func<bool> done, string what) { for (int i = 0; i < 100 && !done(); i++) await Task.Delay(50); t.Check(done(), what); }

        t.Check(Places.Downloads() is { } real && Path.IsPathFullyQualified(real), "Windows says where Downloads is");
        var (findPlace, copy) = (tidyPlace, copyFiles); // from here on the person's own folders and clipboard are out of reach
        string[] copied = [];
        tidyPlace = place => place == "downloads" ? downloads : desktop;
        copyFiles = paths => copied = paths;
        try
        {
            foreach (var n in new[] { "Lake.jpg", "写真.png", "Invoice.pdf", "Photos.zip", "film.mp4.crdownload" }) File.WriteAllText(Path.Combine(downloads, n), n);
            Directory.CreateDirectory(Path.Combine(downloads, "Pictures"));
            File.WriteAllText(Path.Combine(downloads, "Pictures", "Lake.jpg"), "theirs");
            var before = Tree(downloads);
            await t.Open("tidy");
            t.Check(view.AllowExternalDrop, "this page takes dropped files");
            await Ready("Downloads");
            await Click("Downloads");
            await Ready("Tidy 4 files");
            t.Check(Tree(downloads).SequenceEqual(before), "a preview moves nothing");
            await t.Capture("tidy");
            await Click("Tidy 4 files");
            await Until(() => fileJob == null && File.Exists(Path.Combine(downloads, "Archives", "Photos.zip")), "the page tidies real files");
            t.Check(File.ReadAllText(Path.Combine(downloads, "Pictures", "Lake.jpg")) == "theirs" && File.ReadAllText(Path.Combine(downloads, "Pictures", "Lake (2).jpg")) == "Lake.jpg" &&
                File.Exists(Path.Combine(downloads, "film.mp4.crdownload")), "nothing is replaced and unfinished downloads stay");
            await t.WaitFor("document.querySelector('.fileNote')?.textContent.includes('Tidied 4 files')");
            await t.Capture("tidy-done");
            await Click("Undo");
            await t.WaitFor("document.querySelector('dialog[open]')");
            await Click("Undo");
            await Until(() => fileJob == null && !File.Exists(TidyUndoFile) && Tree(downloads).SequenceEqual(before), "undo puts every file back");
            t.Check(!Directory.Exists(Path.Combine(downloads, "Archives")) && Directory.Exists(Path.Combine(downloads, "Pictures")), "and removes only the folders it made");

            // The desktop keeps its shortcuts, and places that are not the person's own files are refused.
            File.WriteAllText(Path.Combine(desktop, "App.lnk"), "");
            File.WriteAllText(Path.Combine(desktop, "a.txt"), "a");
            JsonElement Json(object? value) => JsonSerializer.SerializeToElement(value, Workspace.Json);
            var plan = Json(await t.Api("tidy.plan", new { place = "desktop", by = "kind", shortcuts = false }));
            t.Check(plan.GetProperty("rows").GetArrayLength() == 1 && plan.GetProperty("left").GetProperty("shortcuts").GetInt32() == 1, "shortcuts on the desktop stay");
            async Task Refused(string command, object data, string what) { bool no = false; try { await t.Api(command, data); } catch (Exception e) when (e is InvalidOperationException or ArgumentException) { no = true; } t.Check(no, what); }
            await Refused("tidy.run", new { plan = "made-up", off = Array.Empty<int>() }, "a made up plan is refused");
            foreach (var bad in new[] { Environment.GetFolderPath(Environment.SpecialFolder.Windows), Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), Path.GetPathRoot(root)!, Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles) })
            {
                tidyPicked = ("x", bad);
                await Refused("tidy.plan", new { place = "folder", by = "kind", shortcuts = false }, "a protected folder is refused");
            }
            tidyPicked = null;
            await Refused("tidy.rule.save", new { id = "", when = "name", value = "a", to = "", folder = away }, "the page cannot name a path itself");
            tidyRuleFolder = ("chosen", away);
            await t.Api("tidy.rule.save", new { id = "", when = "ending", value = "zip", to = "", folder = "chosen" });
            plan = Json(await t.Api("tidy.plan", new { place = "downloads", by = "rules", shortcuts = false }));
            t.Check(plan.GetProperty("stay").GetInt32() == 3 && plan.GetProperty("folders")[0].GetProperty("name").GetString() == away, "a rule can send files to a chosen folder");

            // The same folder under another name. Its files must not get a new name on every tidy.
            string loop = Path.Combine(root, "loop");
            using (var make = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("cmd.exe", $"/c mklink /J \"{loop}\" \"{downloads}\"") { CreateNoWindow = true, UseShellExecute = false, RedirectStandardOutput = true })!) make.WaitForExit();
            tidyRuleFolder = ("loop", loop);
            await t.Api("tidy.rule.save", new { id = "", when = "ending", value = "pdf", to = "", folder = "loop" });
            plan = Json(await t.Api("tidy.plan", new { place = "downloads", by = "rules", shortcuts = false }));
            t.Check(Directory.Exists(loop) && plan.GetProperty("stay").GetInt32() == 3 && plan.GetProperty("rows").GetArrayLength() == 1, "a rule that leads back to this folder leaves its files alone");
            // The chosen folder is swapped for a protected one between the preview and the move.
            Directory.Move(away, away + "-old");
            using (var make = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("cmd.exe", $"/c mklink /J \"{away}\" \"{Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData)}\"") { CreateNoWindow = true, UseShellExecute = false, RedirectStandardOutput = true })!) make.WaitForExit();
            var swapped = Json(await t.Api("tidy.run", new { plan = plan.GetProperty("plan").GetString(), off = Array.Empty<int>() })).GetProperty("report");
            Directory.Delete(away);
            Directory.Delete(loop);
            Directory.Move(away + "-old", away);
            t.Check(swapped.GetProperty("done").GetInt32() == 0 && File.Exists(Path.Combine(downloads, "Photos.zip")), "a folder that became a link to a protected place gets no files");
            File.WriteAllText(Path.Combine(away, "Dot.txt"), "");
            t.Check(Json(await PutOnShelf([Path.Combine(away, "Dot.txt.")])).GetProperty("refused").GetInt32() == 1 && store.Current.Tidy.Shelf.Length == 0, "a name that Windows reads as another file stays off the shelf");
            File.Delete(Path.Combine(away, "Dot.txt"));

            // The shelf: a real drop, through the browser, with real paths on the Windows side only.
            string one = Path.Combine(away, "One ü.txt"), two = Path.Combine(away, "Two.txt");
            File.WriteAllText(one, "1"); File.WriteAllText(two, "2");
            async Task Drop(params string[] files)
            {
                foreach (var kind in new[] { "dragEnter", "dragOver", "drop" })
                    await view.CoreWebView2.CallDevToolsProtocolMethodAsync("Input.dispatchDragEvent", JsonSerializer.Serialize(new { type = kind, x = 500, y = 400, data = new { items = Array.Empty<object>(), files, dragOperationsMask = 1 } }));
            }
            await t.Js("window.seen=null,window.addEventListener('drop',e=>{window.seen=[...e.dataTransfer.files].map(f=>f.path??f.name).join('|')},true),0");
            await Drop(one, two, target);
            await Until(() => store.Current.Tidy.Shelf.Length == 2, "dropped files land on the shelf");
            t.Check(store.Current.Tidy.Shelf.Select(s => s.Path).ToHashSet().SetEquals([one, two]), "with their real place, and folders stay out");
            t.Check(!(await t.Js("window.seen")).Contains("away"), "the page itself never sees a path");
            t.Check(LocalContent.IsHome(view.CoreWebView2.Source), "a drop never opens the file in the window");
            await t.WaitFor("document.querySelectorAll('.tidyDrop .listRow').length===2");
            await t.Capture("tidy-shelf");
            await t.Api("tidy.shelf.copy", new { });
            t.Check(copied.Length == 2, "copy all takes every file");
            await SendShelf(target, false);
            await SendShelf(target, true);
            t.Check(Tree(away).Length == 0 && Tree(target).SequenceEqual(new[] { "One ü.txt=1", "One ü (2).txt=1", "Two.txt=2", "Two (2).txt=2" }.Order(StringComparer.Ordinal)), "the shelf copies and moves without replacing");
            t.Check(store.Current.Tidy.Shelf.All(s => s.Path.StartsWith(target) && File.Exists(s.Path)), "the shelf follows moved files");
            await Refused("tidy.shelf.drop", new { }, "a drop without files is refused");
            await t.Api("tidy.shelf.remove", new { ids = store.Current.Tidy.Shelf.Select(s => s.Id).ToArray() });
            t.Check(store.Current.Tidy.Shelf.Length == 0 && Tree(target).Length == 4, "taking files off the shelf does not touch them");
            await t.Open("notes");
            t.Check(!view.AllowExternalDrop, "other pages take no files");

            Commit(store.Current with { Tidy = store.Current.Tidy with { Suggest = true, Most = 5 } });
            int alerts = store.Current.Alerts.Length;
            await SuggestTidy();
            t.Check(store.Current.Alerts.Length == alerts, "a few files are no reason to speak up");
            for (int i = 0; i < 4; i++) File.WriteAllText(Path.Combine(downloads, i + ".txt"), "");
            await SuggestTidy(); await SuggestTidy();
            t.Check(store.Current.Alerts.Length == alerts + 1 && store.Current.Alerts[0].Body.Contains("8 loose files"), "one suggestion, not two");
        }
        finally
        {
            (tidyPlace, copyFiles, tidyPicked, tidyRuleFolder, tidyPlan, tidied, shelfSent) = (findPlace, copy, null, null, null, null, null);
            Directory.Delete(root, true);
        }
        Commit(new Workspace());
    }
}
#endif
