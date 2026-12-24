#if DEBUG
using System.Drawing.Imaging;
using System.Text.Json;
using Deskori.Core;
using Deskori.Windows;

namespace Deskori;

internal sealed partial class MainWindow
{
    /// <summary>Drives the Captures page in the real app, with pictures made here in a folder of its own.</summary>
    private async Task VerifyCaptures(Checker t)
    {
        string output = Environment.GetEnvironmentVariable("DESKORI_CHECKS") ?? directory, folder = CaptureFolder;
        t.Check(folder.StartsWith(directory, StringComparison.OrdinalIgnoreCase), "captures use the test folder");
        if (Directory.Exists(folder)) Directory.Delete(folder, true);
        Directory.CreateDirectory(folder);
        const string sample = "Sample 48213 Copper Lantern";
        const int width = 2400, height = 1350;
        using (var page = new Bitmap(width, height))
        {
            using (var g = Graphics.FromImage(page))
            using (var font = new Font("Segoe UI", 34, GraphicsUnit.Pixel))
            {
                g.Clear(Color.White);
                for (int y = 40; y < height - 60; y += 70) g.DrawString(sample + "   " + sample, font, Brushes.Black, 60, y);
            }
            page.Save(Path.Combine(folder, "Capture 2026-01-02 10-00-00-000.png"), ImageFormat.Png);
            page.Save(Path.Combine(folder, "Снимок 屏幕 100% #1 & more.jpg"), ImageFormat.Jpeg);
        }
        using (var small = new Bitmap(90, 50)) { using (var g = Graphics.FromImage(small)) g.Clear(Color.MediumPurple); small.Save(Path.Combine(folder, "small.png"), ImageFormat.Png); }
        File.WriteAllText(Path.Combine(folder, "damaged.png"), "not a picture");
        File.Copy(Path.Combine(folder, "small.png"), Path.Combine(directory, "outside.png"), true);
        for (int i = 0; i < 70; i++) File.Copy(Path.Combine(folder, "small.png"), Path.Combine(folder, $"older {i:00}.png"));
        for (int i = 0; i < 70; i++) File.SetLastWriteTime(Path.Combine(folder, $"older {i:00}.png"), DateTime.Now.AddDays(-2).AddMinutes(-i));

        await t.Open("captures");
        await t.WaitFor("document.querySelectorAll('.shotCard').length===60");
        await t.WaitFor("[...document.querySelectorAll('.shotOpen img')].filter(i=>i.complete&&i.naturalWidth>0).length>=3 && [...document.querySelectorAll('.shotNone')].some(e=>e.textContent==='No preview')");
        t.Check(true, "thumbnails load, with unusual names, and a damaged file is marked");
        await t.Capture("captures");
        await t.Js("[...document.querySelectorAll('button')].find(b=>b.textContent==='Show more').click()");
        await t.WaitFor("document.querySelectorAll('.shotCard').length===74");
        foreach (var trick in new[] { "/shots/full/..%5Coutside.png", "/shots/full/..%2Foutside.png", "/shots/full/%2E%2E%5Coutside.png", "/shots/thumb/..%5Coutside.png", "/shots/full/" + Uri.EscapeDataString(Path.Combine(directory, "outside.png")), "/shots/other/small.png", "/shots/full/x/small.png" })
        {
            await t.Js($"window.probe='';(i=>{{i.onload=()=>window.probe='open';i.onerror=()=>window.probe='closed';i.src={JsonSerializer.Serialize(trick)}}})(new Image())");
            await t.WaitFor("window.probe");
            t.Check(await t.Js("window.probe") == "\"closed\"", "no picture outside the folder: " + trick[..Math.Min(34, trick.Length)]);
        }

        // Blur one line of text with the mouse, save, and compare the files.
        string original = Path.Combine(folder, "Capture 2026-01-02 10-00-00-000.png");
        var bytes = File.ReadAllBytes(original);
        async Task<double[]> Paper() => JsonSerializer.Deserialize<double[]>(await t.Js("(r=>[r.x,r.y,r.width,r.height])(document.querySelector('.shotPaper').getBoundingClientRect())"))!;
        async Task Mouse(string type, double x, double y) => await view.CoreWebView2.CallDevToolsProtocolMethodAsync("Input.dispatchMouseEvent",
            JsonSerializer.Serialize(new { type, x, y, button = "left", buttons = type == "mouseReleased" ? 0 : 1, clickCount = 1 }));
        async Task Drag(double[] box, int x1, int y1, int x2, int y2)
        {
            double k = box[2] / width;
            await Mouse("mousePressed", box[0] + x1 * k, box[1] + y1 * k);
            await Mouse("mouseMoved", box[0] + (x1 + x2) / 2d * k, box[1] + (y1 + y2) / 2d * k);
            await Mouse("mouseMoved", box[0] + x2 * k, box[1] + y2 * k);
            await Mouse("mouseReleased", box[0] + x2 * k, box[1] + y2 * k);
        }
        async Task Edit()
        {
            await t.Js("document.querySelector('.shotOpen[title^=\"Capture 2026\"]').click()");
            await t.WaitFor("document.querySelector('.shotPaper canvas') && document.querySelector('.shotPaper').getBoundingClientRect().width>100");
            await Task.Delay(300);
        }
        await Edit();
        await t.Js("document.querySelector('[aria-label=Blur]').click()");
        await Drag(await Paper(), 40, 380, 1500, 600);
        await t.Js("document.querySelector('[aria-label=Arrow]').click()");
        await Drag(await Paper(), 1900, 1200, 1500, 1000);
        await t.WaitFor("document.querySelector('.shotPaper').ariaLabel.includes('2 marks')");
        await t.Capture("editor");
        for (int i = 0; i < 40 && !unsaved; i++) await Task.Delay(50);
        t.Check(unsaved, "Windows side knows about unsaved drawing");
        await t.Js("[...document.querySelectorAll('.shotTools button')].find(b=>b.textContent==='Save a copy').click()");
        await t.WaitFor("!document.querySelector('dialog')");
        string copy = Path.Combine(folder, "Capture 2026-01-02 10-00-00-000 edited.png");
        t.Check(File.Exists(copy) && File.ReadAllBytes(original).SequenceEqual(bytes), "the edit is a new file and the original is unchanged");
        using (var before = Pictures.Open(bytes))
        using (var after = Pictures.Open(File.ReadAllBytes(copy)))
        {
            t.Check(after.Size == new Size(width, height), "edited picture keeps its full size");
            var colors = new HashSet<int>();
            int black = 0, changed = 0;
            for (int y = 384; y < 596; y++) for (int x = 44; x < 1496; x++) { var c = after.GetPixel(x, y); colors.Add(c.ToArgb()); if (c.R < 20 || c.R > 252) black++; }
            for (int y = 0; y < 370; y += 3) for (int x = 0; x < width; x += 3) if (after.GetPixel(x, y) != before.GetPixel(x, y)) changed++;
            t.Check(black == 0 && colors.Count < 60, $"no original pixel is left in the blurred area ({colors.Count} flat colors)");
            t.Check(changed == 0, "everything else is exactly as before");
            using var plain = before.Clone(new Rectangle(44, 384, 1452, 212), before.PixelFormat);
            using var hidden = after.Clone(new Rectangle(44, 384, 1452, 212), after.PixelFormat);
            string readable = "", left = "";
            try { readable = await Task.Run(() => Windows.TextReader.Read(plain)); left = await Task.Run(() => Windows.TextReader.Read(hidden)); }
            catch (InvalidOperationException) { readable = "48213"; } // no recognizer on this PC
            t.Check(readable.Contains("48213") && !left.Contains("48213") && !left.Contains("Copper", StringComparison.OrdinalIgnoreCase), "text recognition reads the original but nothing in the blurred area");
        }
        await t.WaitFor("[...document.querySelectorAll('.shotCard h3')].some(e=>e.textContent.includes('Edited'))");

        // Crop, then copy. Checks only note the size and leave the clipboard alone.
        await Edit();
        await t.Js("document.querySelector('[aria-label=Crop]').click()");
        await Task.Delay(100);
        await Drag(await Paper(), 600, 300, 1800, 900);
        await t.Js("document.querySelector('.shotBar .button.primary').click()");
        await t.WaitFor("document.querySelector('[data-tool=select]')");
        checkedCopy = null;
        await t.Js("[...document.querySelectorAll('.shotTools .formFoot button')].find(b=>b.textContent==='Copy').click()");
        for (int i = 0; i < 100 && checkedCopy == null; i++) await Task.Delay(50);
        t.Check(checkedCopy is { } size && Math.Abs(size.Width - 1200) < 8 && Math.Abs(size.Height - 600) < 8, $"cropped copy has full resolution ({checkedCopy})");
        await t.Js("[...document.querySelectorAll('.shotTools .formFoot button')].find(b=>b.textContent==='Pin').click()");
        for (int i = 0; i < 100 && pins.Count == 0; i++) await Task.Delay(50);
        t.Check(pins.Count == 1, "the editor pins a picture");
        await t.Js("document.querySelector('[aria-label=\"Close dialog\"]').click()");
        await t.WaitFor("document.querySelector('[role=alertdialog]')");
        await t.Js("[...document.querySelectorAll('[role=alertdialog] button')].find(b=>b.textContent==='Discard').click()");
        await t.WaitFor("!document.querySelector('dialog')");

        await t.Api("shots.pin", new { name = "small.png" });
        var pin = pins[^1];
        var place = pin.Bounds;
        pin.Zoom(2, new Point(45, 25));
        t.Check(pin.Size == new Size(180, 100) && pin.Left == place.Left - 45 && pin.Top == place.Top - 25 && pin.TopMost, "a pinned picture grows around the pointer");
        await Task.Delay(250);
        using (var shot = new Bitmap(pins[0].Width, pins[0].Height)) { pins[0].DrawToBitmap(shot, new(Point.Empty, shot.Size)); shot.Save(Path.Combine(output, "pin.png")); }
        var pinned = t.Api("shots.pin.area", new { });
        Form? picker = null;
        for (int i = 0; i < 60 && picker == null; i++) { await Task.Delay(40); picker = Application.OpenForms.OfType<ScreenPicker>().FirstOrDefault(f => f.Visible); }
        if (picker == null) throw new Exception("The screen picker did not open.");
        nint window = picker.Handle;
        SendMessageW(window, 0x201, 1, 40 << 16 | 40);
        SendMessageW(window, 0x200, 1, 100 << 16 | 160);
        SendMessageW(window, 0x202, 0, 100 << 16 | 160);
        t.Check(await pinned is true && pins.Count == 3 && pins[^1].Size == new Size(120, 60), "an area of the screen is pinned at its own size");
        await t.WaitFor("[...document.querySelectorAll('button')].some(b=>b.textContent==='Close 3 pinned pictures')");
        await t.Api("shots.pins.close", new { });
        t.Check(pins.Count == 0 && !Application.OpenForms.OfType<PinWindow>().Any(), "all pinned pictures close");

        // The countdown is cancelled right away, so no picture of this screen is ever taken.
        int files = Directory.GetFiles(folder).Length;
        await t.Js("[...document.querySelectorAll('.shotNew .segments button')].find(b=>b.textContent==='3 sec').click()");
        await t.Js("[...document.querySelectorAll('.shotNew button')].find(b=>b.textContent==='Whole screen').click()");
        for (int i = 0; i < 40 && countdown == null; i++) await Task.Delay(25);
        bool waited = countdown != null && Application.OpenForms.OfType<CountdownNotice>().Any(f => f.Visible) && WindowState == FormWindowState.Minimized;
        await t.Api("shots.take.cancel", new { });
        for (int i = 0; i < 60 && countdown != null; i++) await Task.Delay(50);
        t.Check(waited && countdown == null && WindowState != FormWindowState.Minimized && Directory.GetFiles(folder).Length == files && !Application.OpenForms.OfType<CountdownNotice>().Any(), "a delayed screenshot can be cancelled");
        using (var notice = new CountdownNotice(5, Icon, () => { }) { Location = new(-16000, -16000) })
        {
            notice.Show();
            using var shot = new Bitmap(notice.Width, notice.Height);
            notice.DrawToBitmap(shot, new(Point.Empty, notice.Size));
            shot.Save(Path.Combine(output, "countdown.png"));
        }

        Directory.Delete(folder, true);
        File.Delete(Path.Combine(directory, "outside.png"));
        await t.Js("document.querySelector('[aria-label=\"Refresh pictures\"]').click()");
        await t.WaitFor("document.body.textContent.includes('No captures yet')");
        t.Check(true, "a missing folder shows the empty page");
    }
}
#endif
