using Deskori.Core;

static class CapturesChecks
{
    public static void Run(Action<bool, string> check, Action<Action, string> reject)
    {
        string root = Path.Combine(Path.GetTempPath(), "deskori-captures-" + Guid.NewGuid().ToString("N")), folder = Path.Combine(root, "in"), secret = Path.Combine(root, "secret.png");
        check(CaptureFiles.Page(folder, 0, 60) is { Items.Length: 0, Total: 0 }, "a missing captures folder is just empty");
        Directory.CreateDirectory(folder);
        File.WriteAllText(secret, "secret");
        try
        {
            foreach (var name in new[] { "", " ", null, "..", @"..\secret.png", "../secret.png", secret, @"C:secret.png", "a.png:stream", "a.png::$DATA", "a.png.", "a.png ", "a.exe", "a", ".", "CON.png", "com1.png", "LPT¹.png", "nul.a.png",
                "a\0.png", "a?.png", @"sub\a.png", @"\\server\a.png", new string('x', 300) + ".png", "a.svg", "a.html" })
                check(!CaptureFiles.Safe(name), "refuse the capture name " + name?[..Math.Min(20, name.Length)].Replace('\0', '0'));
            foreach (var name in new[] { "Capture 2026-01-02 03-04-05-678.png", "Снимок 屏幕 é.PNG", "a..b.jpg", ".png", "100% #1 & more.jpeg", "x.bmp", "Comp.png", "lpta.jpg" })
                check(CaptureFiles.Safe(name), "accept the capture name " + name);
            reject(() => CaptureFiles.Find(folder, @"..\secret.png"), "never leave the captures folder");
            reject(() => CaptureFiles.Find(folder, "missing.png"), "a missing capture is explained");

            var start = new DateTime(2026, 1, 1, 12, 0, 0, DateTimeKind.Utc);
            for (int i = 0; i < 1500; i++)
            {
                string path = Path.Combine(folder, $"p{i:0000}.png");
                File.WriteAllBytes(path, []);
                File.SetLastWriteTimeUtc(path, start.AddMinutes(i));
            }
            File.WriteAllText(Path.Combine(folder, "notes.txt"), "no");
            Directory.CreateDirectory(Path.Combine(folder, "folder.png"));
            var first = CaptureFiles.Page(folder, 0, 60);
            check(first.Total == 1500 && first.Items.Length == 60 && first.Items[0].Name == "p1499.png" && first.Items[59].Name == "p1440.png", "thousands of captures come in pages, newest first");
            check(CaptureFiles.Page(folder, 1490, 60).Items.Length == 10 && CaptureFiles.Page(folder, 9000, 60).Items.Length == 0 && CaptureFiles.Page(folder, -5, 100000).Items.Length == 200, "paging stays in range");

            byte[] png = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 0, 0, 0, 13, 0x49, 0x48, 0x44, 0x52, 0, 0, 0, 7, 0, 0, 0, 5, .. new byte[60]];
            File.WriteAllText(Path.Combine(folder, "a.png"), "original");
            check(CaptureFiles.SaveCopy(folder, "a.png", png) == "a edited.png" && CaptureFiles.SaveCopy(folder, "a.png", png) == "a edited 2.png" && CaptureFiles.SaveCopy(folder, "a edited.png", png) == "a edited 3.png",
                "each edited picture is a new file");
            check(File.ReadAllText(Path.Combine(folder, "a.png")) == "original" && File.ReadAllBytes(Path.Combine(folder, "a edited 3.png")).SequenceEqual(png), "the original is never changed");
            check(CaptureFiles.SaveCopy(folder, new string('n', 240) + ".png", png).Length < 140, "very long names are shortened");
            reject(() => CaptureFiles.SaveCopy(folder, @"..\b.png", png), "an edited picture cannot be saved elsewhere");

            var upload = new PictureUpload(png.Length, 7, 5);
            upload.Add(0, Convert.ToBase64String(png[..30]));
            reject(() => upload.Finish(), "a half picture is refused");
            reject(() => upload.Add(0, Convert.ToBase64String(png[30..])), "pieces arrive in order");
            upload.Add(1, Convert.ToBase64String(png[30..]));
            check(upload.Finish().SequenceEqual(png), "a picture arrives in pieces");
            reject(() => upload.Add(2, "AAAA"), "nothing can be added past the end");
            var other = new PictureUpload(png.Length, 8, 5);
            other.Add(0, Convert.ToBase64String(png));
            reject(() => other.Finish(), "the size has to match the announced one");
            reject(() => new PictureUpload(CaptureFiles.LongestFile + 1, 7, 5), "too many bytes");
            reject(() => new PictureUpload(1000, 16000, 16000), "too many pixels");
            reject(() => new PictureUpload(1000, -1, 5), "sizes are positive");
        }
        finally { Directory.Delete(root, true); }
    }
}
