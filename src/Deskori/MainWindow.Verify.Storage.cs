#if DEBUG
using Deskori.Core;

namespace Deskori;

internal sealed partial class MainWindow
{
    /// <summary>Drives the Storage map page in the real app, on made up files. Nothing reaches the person's Recycle Bin.</summary>
    private async Task VerifyStorage(Checker t)
    {
        string root = StorageScan.RealPath(Path.GetTempPath(), true).TrimEnd('\\') + @"\deskori-map-" + Workspace.Id();
        void Make(string path, int size) { path = Path.Combine(root, path); Directory.CreateDirectory(Path.GetDirectoryName(path)!); File.WriteAllBytes(path, new byte[size]); }
        Task Click(string text) => t.Js($"[...document.querySelectorAll('main button, dialog button')].filter(b=>(b.ariaLabel||b.textContent).startsWith('{text}')&&!b.disabled).at(-1).click()");
        var (real, realFolder) = (recycleFile, recycleFolder);
        List<string> bin = [];
        try
        {
            Make(@"Films\Lake.mp4", 6_000_000);
            Make(@"Films\Old\Forest.mkv", 3_000_000);
            Make(@"写真\海.jpg", 4_000_000);
            Make("Notes.pdf", 1_500_000);
            for (int i = 0; i < 130; i++) Make($@"Small\{i}.txt", 2_000 + i);
            storageFolder = root;
            await t.Open("storage");
            await t.WaitFor("document.querySelectorAll('.storagePlace').length>1");
            await t.Capture("storage-start");
            await Click("Scan " + Path.GetFileName(root));
            await t.WaitFor("document.querySelectorAll('.mapTile').length>=4");
            t.Check(stored is { Scan.Root: { Files: 134, Bytes: > 14_700_000 }, Bin: true } && storageJob == null, "the page scans a real folder");
            await t.Capture("storage");
            await t.Js("[...document.querySelectorAll('.mapTile')].find(b=>b.ariaLabel.startsWith('Films')).dispatchEvent(new MouseEvent('dblclick',{bubbles:true}))");
            await t.WaitFor("document.querySelector('.crumbs strong').textContent==='Films'");

            // A file that changed stays. An unchanged folder goes, but only to our own list here.
            recycleFile = _ => throw new Exception("A folder is not a file.");
            recycleFolder = path => { bin.Add(path); Directory.Move(path, root + "-gone"); };
            await t.Js("[...document.querySelectorAll('.mapTile')].find(b=>b.ariaLabel.startsWith('Lake')).click()");
            Make(@"Films\Lake.mp4", 6_000_001);
            await Click("Move to Recycle Bin");
            await t.WaitFor("document.querySelector('dialog[open]')");
            await Click("Move to Recycle Bin");
            await t.WaitFor("document.querySelector('.formError')?.textContent.includes('changed since the scan')");
            t.Check(bin.Count == 0, "a changed file is not moved");
            await Click("Cancel");
            await t.WaitFor("!document.querySelector('dialog')");
            await t.Js("[...document.querySelectorAll('.mapTile')].find(b=>b.ariaLabel.startsWith('Old')).click()");
            await t.WaitFor("document.querySelector('.storageDetails h3')?.textContent==='Old'");
            await Click("Move to Recycle Bin");
            await t.WaitFor("document.querySelector('dialog[open]')");
            await Click("Move to Recycle Bin");
            await t.WaitFor("!document.querySelector('dialog')&&![...document.querySelectorAll('.mapTile')].some(b=>b.ariaLabel.startsWith('Old'))");
            t.Check(bin.SequenceEqual([Path.Combine(root, "Films", "Old")]) && stored!.Scan.Root.Bytes < 11_900_000, "an unchanged folder leaves the map");

            Make("New.zip", 8_000_000);
            await Click("Scan again");
            await t.WaitFor("[...document.querySelectorAll('.growList li')].some(l=>l.textContent.includes('New.zip'))");
            t.Check(stored!.Growth is { Grew: [{ Name: "New.zip" }], Shrank: [{ Name: "Films" }] }, "the page shows what grew");
            t.Check(File.Exists(Path.Combine(directory, "storage-sizes.json")), "sizes are remembered in their own file");
            var guard = SafeStorage();
            foreach (var place in new[] { Environment.SpecialFolder.Windows, Environment.SpecialFolder.ProgramFiles, Environment.SpecialFolder.CommonApplicationData, Environment.SpecialFolder.UserProfile, Environment.SpecialFolder.LocalApplicationData, Environment.SpecialFolder.MyDocuments })
                t.Check(guard.Why(Environment.GetFolderPath(place)) != null, "stays: " + place);
            if (Windows.Places.Downloads() is { } downloads) t.Check(guard.Why(downloads) != null && guard.Why(SafeMove.Real(downloads)) != null, "stays: Downloads, wherever it is");
            fileJob = ("tidy", new());
            try { await t.Api("storage.recycle", new { id = stored!.Scan.View(null, _ => null).Items[0].Id }); throw new Exception("Moved during a file task."); } catch (InvalidOperationException) { }
            finally { fileJob = null; }
            t.Check(guard.Why(Path.Combine(directory, "workspace.json")) != null && guard.Why(Path.Combine(root, "New.zip")) == null, "Deskori's own data stays, other files may go");
            foreach (var bad in new object[] { new { id = "made-up" }, new { id = root } })
                try { await t.Api("storage.recycle", bad); throw new Exception("A made up item was accepted."); } catch (Exception e) when (e is InvalidOperationException or ArgumentException) { }
            try { await t.Api("storage.scan", new { drive = @"?:\" }); throw new Exception("A made up drive was accepted."); } catch (InvalidOperationException) { }
            t.Check(bin.Count == 1, "only listed items can be moved");
            await t.Api("storage.forget", new { });
            t.Check(!File.Exists(Path.Combine(directory, "storage-sizes.json")), "remembered sizes can be forgotten");
        }
        finally
        {
            (recycleFile, recycleFolder) = (real, realFolder);
            (stored, storageFolder) = (null, null);
            foreach (var folder in new[] { root, root + "-gone" }) if (Directory.Exists(folder)) Directory.Delete(folder, true);
        }
    }
}
#endif
