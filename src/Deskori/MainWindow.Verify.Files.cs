#if DEBUG
using Deskori.Core;
using Deskori.Windows;
using Windows.Foundation;
using Windows.Graphics.Imaging;

namespace Deskori;

internal sealed partial class MainWindow
{
    /// <summary>Drives the Files page in the real app, with made up files in the separate test folder.</summary>
    private async Task VerifyFiles(Checker t)
    {
        string root = Path.Combine(directory, "file-tools");
        if (Directory.Exists(root)) Directory.Delete(root, true);
        string Folder(string name) => Directory.CreateDirectory(Path.Combine(root, name)).FullName;
        string names = Folder("names"), copies = Folder("copies"), images = Folder("images");
        Task Click(string text) => t.Js($"[...document.querySelectorAll('main button, dialog button')].filter(b=>b.textContent.startsWith('{text}')&&!b.disabled).at(-1).click()");
        Task Ready(string text) => t.WaitFor($"[...document.querySelectorAll('main button, dialog button')].some(b=>b.textContent.startsWith('{text}')&&!b.disabled)");
        Task Type(string label, string value) => t.Js($$"""
            (()=>{const field=[...document.querySelectorAll('main .field')].find(f=>f.firstChild.textContent==='{{label}}').querySelector('input,select')
            Object.getOwnPropertyDescriptor(Object.getPrototypeOf(field),'value').set.call(field,'{{value}}');field.dispatchEvent(new Event(field.matches('select')?'change':'input',{bubbles:true}))})()
            """);
        async Task Reopen() { await t.Open("home"); await t.Open("files"); }
        async Task Unless(Func<bool> done, string what) { for (int i = 0; i < 100 && !done(); i++) await Task.Delay(50); t.Check(done(), what); }

        // Names: the page plans with the real host, renames real files and puts them back.
        foreach (var n in new[] { "IMG_1.txt", "IMG_2.txt", "IMG_10.txt", "日本語.txt" }) File.WriteAllText(Path.Combine(names, n), n);
        string[] Listed() => [.. Directory.GetFiles(names).Select(f => Path.GetFileName(f)!).Order(StringComparer.Ordinal)];
        var before = Listed();
        renames = Merge([], Directory.GetFiles(names));
        await Reopen();
        await t.WaitFor("document.querySelectorAll('.renameList li').length===4");
        await Type("Find", "img_");
        await Type("Replace with", "Trip ");
        await Type("Numbers", "end");
        await Ready("Rename 4 files");
        await t.Capture("files-rename");
        await Click("Rename 4 files");
        await Unless(() => fileJob == null && Listed().SequenceEqual(["Trip 1 01.txt", "Trip 10 03.txt", "Trip 2 02.txt", "日本語 04.txt"]), "the page renames real files");
        t.Check(File.Exists(UndoFile) && renames.All(f => File.Exists(f.Path)), "the rename can be undone and the list follows");
        await Ready("Undo");
        await Click("Undo");
        await t.WaitFor("document.querySelector('dialog[open]')");
        await Click("Undo");
        await Unless(() => fileJob == null && Listed().SequenceEqual(before) && !File.Exists(UndoFile), "undo puts the real names back");
        try { await t.Api("files.rename.run", new { plan = "made-up" }); throw new Exception("A made up plan ran."); } catch (InvalidOperationException) { }

        // Duplicates: everything but the last step is real. Nothing reaches the person's Recycle Bin.
        var content = new byte[3_000_000];
        Random.Shared.NextBytes(content);
        foreach (var n in new[] { "Film.mp4", "Film copy.mp4", "Film (1).mp4" }) File.WriteAllBytes(Path.Combine(copies, n), content);
        content[1_500_000]++;
        File.WriteAllBytes(Path.Combine(copies, "Other film.mp4"), content);
        t.Check(SafeFolder(copies) == copies, "a normal folder can be searched");
        foreach (var bad in new[] { Environment.GetFolderPath(Environment.SpecialFolder.Windows), Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), @"\\server\share" })
            try { SafeFolder(bad); throw new Exception("A protected folder was accepted."); } catch (InvalidOperationException) { }
        sameFolder = copies;
        var real = recycleFile;
        List<string> bin = [];
        recycleFile = path => { bin.Add(path); File.Move(path, path + ".gone"); };
        try
        {
            await Reopen();
            await Click("Find duplicates");
            await t.WaitFor("document.querySelector('.sameSearch')");
            await Click("Find duplicates");
            await t.WaitFor("document.querySelectorAll('.sameGroup .listRow').length===3");
            await Click("Keep the oldest");
            await t.Capture("files-same");
            await Click("Remove 2");
            await t.WaitFor("document.querySelector('dialog[open]')");
            await Click("Move to Recycle Bin");
            await Unless(() => fileJob == null && bin.Count == 2, "the page removes the chosen copies");
            t.Check(Directory.GetFiles(copies, "Film*.mp4").Length == 1 && same?.Scan.Groups.Length == 0, "one copy stays");
        }
        finally { recycleFile = real; }

        // Pictures: a turned photo with a place and a camera, and a drawing with see-through parts.
        string photo = Path.Combine(images, "Photo.jpg"), drawing = Path.Combine(images, "Drawing.png");
        var day = new DateTimeOffset(2024, 5, 6, 7, 8, 9, TimeZoneInfo.Local.GetUtcOffset(new DateTime(2024, 5, 6, 7, 8, 9)));
        using (var stream = File.Create(photo))
        using (var target = stream.AsRandomAccessStream())
        {
            var encoder = await BitmapEncoder.CreateAsync(BitmapEncoder.JpegEncoderId, target);
            var pixels = new byte[400 * 200 * 4];
            for (int i = 0; i < pixels.Length; i += 4) pixels[i / 4 % 400 < 200 ? i + 2 : i] = 255; // left red, right blue
            encoder.SetPixelData(BitmapPixelFormat.Bgra8, BitmapAlphaMode.Ignore, 400, 200, 96, 96, pixels);
            await encoder.BitmapProperties.SetPropertiesAsync(new Dictionary<string, BitmapTypedValue>
            {
                ["System.Photo.Orientation"] = new((ushort)6, PropertyType.UInt16), ["System.Photo.CameraModel"] = new("Sample camera", PropertyType.String),
                ["System.Photo.DateTaken"] = new(day, PropertyType.DateTime), ["System.GPS.LatitudeRef"] = new("N", PropertyType.String),
                ["System.GPS.LatitudeNumerator"] = new(new uint[] { 10, 20, 30 }, PropertyType.UInt32Array), ["System.GPS.LatitudeDenominator"] = new(new uint[] { 1, 1, 1 }, PropertyType.UInt32Array)
            });
            await encoder.FlushAsync();
        }
        using (var picture = new Bitmap(300, 300))
        {
            using (var g = Graphics.FromImage(picture)) g.FillEllipse(Brushes.SeaGreen, 100, 100, 100, 100);
            picture.Save(drawing, System.Drawing.Imaging.ImageFormat.Png);
        }
        t.Check(await PictureCopies.Taken(photo) == day.LocalDateTime && await PictureCopies.Taken(drawing) == null, "read when a photo was taken");
        async Task<Dictionary<string, object>> About(string path)
        {
            using var stream = File.OpenRead(path);
            using var source = stream.AsRandomAccessStream();
            var decoder = await BitmapDecoder.CreateAsync(source);
            var found = new Dictionary<string, object> { ["size"] = $"{decoder.PixelWidth}x{decoder.PixelHeight}" };
            foreach (var key in new[] { "System.Photo.CameraModel", "System.Photo.DateTaken", "System.GPS.LatitudeNumerator", "System.Photo.Orientation" })
                try { foreach (var (name, value) in await decoder.BitmapProperties.GetPropertiesAsync([key])) found[name] = value.Value; } catch (Exception e) when (e is not OutOfMemoryException) { }
            return found;
        }
        var original = File.ReadAllBytes(photo);
        t.Check(PictureCopies.Formats.Contains("jpeg") && PictureCopies.Formats.Contains("png"), "picture formats on this PC: " + string.Join(", ", PictureCopies.Formats));
        foreach (var format in PictureCopies.Formats)
        {
            var kept = await PictureCopies.Convert(photo, new(format, 85, "longest", 100, false), default);
            var cleaned = await PictureCopies.Convert(photo, new(format, 85, "height", 200, true), default);
            var (full, clean) = (await About(kept.Path), await About(cleaned.Path));
            t.Check((string)full["size"] == "50x100" && (string)clean["size"] == "100x200" && !clean.ContainsKey("System.Photo.Orientation"), format + " copies stand upright and fit");
            t.Check(!clean.ContainsKey("System.Photo.CameraModel") && !clean.ContainsKey("System.GPS.LatitudeNumerator"), format + " copies without place and camera");
            using (var shown = new Bitmap(cleaned.Path)) t.Check(shown.GetPixel(50, 20) is { R: > 200, B: < 60 } && shown.GetPixel(50, 180) is { B: > 200, R: < 60 }, format + " copies are turned the right way");
            t.Check(cleaned.Path != kept.Path && cleaned.Path.Contains("(2)"), format + " copies never replace each other");
            if (format == "jpeg") t.Check(full.ContainsKey("System.Photo.CameraModel") && full.ContainsKey("System.GPS.LatitudeNumerator"), "details stay when wanted");
            t.Check(await PictureCopies.Taken(cleaned.Path) == day.LocalDateTime, format + " copies keep the date taken");
        }
        var flat = await PictureCopies.Convert(drawing, new("jpeg", 95, "none", 0, true), default);
        using (var shown = new Bitmap(flat.Path)) t.Check(shown.GetPixel(5, 5) is { R: > 250, G: > 250, B: > 250 } && shown.Width == 300, "see-through parts turn white in JPEG");
        var small = await PictureCopies.Convert(drawing, new("png", 85, "width", 150, true), default);
        using (var shown = new Bitmap(small.Path)) t.Check(shown.GetPixel(2, 2).A == 0 && shown is { Width: 150, Height: 150 }, "see-through parts stay in PNG");
        t.Check(File.ReadAllBytes(photo).SequenceEqual(original), "the original picture is untouched");
        string broken = Path.Combine(images, "Broken.jpg");
        File.WriteAllText(broken, "not a picture");
        int had = Directory.GetFiles(Path.Combine(images, PictureCopies.Folder)).Length;
        pictures = Merge([], [photo, drawing, broken]);
        await Reopen();
        await t.Js("[...document.querySelectorAll('.segments button')].find(b=>b.textContent==='Convert pictures').click()");
        await Ready("Convert");
        await t.Js("[...document.querySelectorAll('.panelTitle .button.primary')].find(b=>b.textContent==='Convert').click()");
        await t.WaitFor("document.querySelector('.fileNote')?.textContent.includes('Saved 2 copies')");
        t.Check(await t.Js("document.querySelector('.fileNote').textContent.includes('Broken.jpg: Windows cannot read this picture.')") == "true" &&
            Directory.GetFiles(Path.Combine(images, PictureCopies.Folder)).Length == had + 2, "the page converts pictures and names the one that failed");
        await t.Capture("files-pictures");

        // A checksum, and stopping a long read.
        string text = Path.Combine(root, "abc.txt");
        File.WriteAllText(text, "abc");
        checking = new(Workspace.Id(), text);
        await Reopen();
        await t.Js("[...document.querySelectorAll('.segments button')].find(b=>b.textContent==='Check a file').click()");
        await Ready("Read the checksums");
        await Click("Read the checksums");
        await t.WaitFor("document.querySelectorAll('.listRow .mono').length===3");
        await Type("Paste the checksum from the website", "BA7816BF 8F01CFEA 414140DE 5DAE2223 B00361A3 96177A9C B410FF61 F20015AD");
        await t.WaitFor("document.querySelector('.verdict.good')");
        await t.Capture("files-check");
        string large = Path.Combine(root, "large.bin");
        using (var stream = File.Create(large)) stream.SetLength(3L << 30); // takes no real reading from the disk, only time
        checking = new(Workspace.Id(), large);
        var reading = t.Api("files.check.run", new { });
        await Task.Delay(400);
        try { await t.Api("files.pictures.remove", new { ids = Array.Empty<string>() }); throw new Exception("Two file tasks at once."); } catch (InvalidOperationException) { }
        await t.Api("files.cancel", new { });
        t.Check(await reading == null && fileJob == null, "a long read can be stopped");
        (renames, pictures, checking, sameFolder, same, converted) = ([], [], null, null, null, null);
        Directory.Delete(root, true);
    }
}
#endif
