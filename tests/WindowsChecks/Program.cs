using Deskori.Core;
using Deskori.Windows;
using NAudio.Wave;
using System.Diagnostics;

static void Check(bool success, string name)
{
    if (!success) throw new Exception("Check failed: " + name);
    Console.WriteLine("PASS  " + name);
}
// Only this part, which leaves the real clipboard alone.
if (args.Contains("--clipboard")) { ClipboardChecks.Run(Check); return; }
// Nothing here reaches the Recycle Bin unless asked for with --recycle, which leaves one tiny folder in it.
{
    string place = Path.Combine(Path.GetFullPath(Path.GetTempPath()), "deskori-bin-check-" + Workspace.Id()), file = Path.Combine(place, "tiny.txt");
    Directory.CreateDirectory(place);
    File.WriteAllText(file, "Made by a Deskori check. Safe to delete.");
    bool Refused(string path, bool folder) { try { StartMenu.OnShellThread(() => { Integration.Recycle(path, folder); return true; }).GetAwaiter().GetResult(); return false; } catch (InvalidOperationException) { return true; } }
    try
    {
        Check(Refused(place, false) && Refused(file, true) && Directory.Exists(place) && File.Exists(file), "a folder is only recycled when a folder is meant");
        Check(Refused(place + ".", true) && Refused(place + " ", true) && Refused(place + "\\", true) && Refused(file + ".", false) && File.Exists(file), "a path that Windows would read as another one is refused");
        if (args.Contains("--recycle"))
        {
            Check(!Refused(place, true) && !Directory.Exists(place), "a real folder goes to the real Recycle Bin");
            Console.WriteLine("Now in the Recycle Bin: " + place);
            return;
        }
    }
    finally { if (Directory.Exists(place)) Directory.Delete(place, true); }
}
var watch = Stopwatch.StartNew();
using var monitor = new Telemetry();
var audio = Audio.Read(true);
Console.WriteLine("Audio endpoints: {0}, sessions: {1} ({2} ms)", audio.Devices.Length, audio.Sessions.Length, watch.ElapsedMilliseconds);
Check(audio.Error == null && audio.Devices.All(x => x.Volume is >= 0 and <= 100), "Core Audio enumeration");
Check(audio.Sessions.All(x => x.Volume is >= 0 and <= 100 && !string.IsNullOrEmpty(x.Id)), "session mixer levels");
watch.Restart();
var devices = Devices.Read();
Console.WriteLine("PnP device count: {0} ({1} ms)", devices.Length, watch.ElapsedMilliseconds);
Check(devices.Length > 0 && devices.All(d => !string.IsNullOrWhiteSpace(d.Id)), "PnP device IDs");
Check(devices.Select(d => d.Id).Distinct().Count() == devices.Length, "unique device IDs");
Check(devices.Any(d => d.Driver.Length > 0), "driver version");
watch.Restart();
var host = Telemetry.Info();
Console.WriteLine("Drives: {0}, GPUs: {1}, power plans: {2} ({3} ms)", host.Disks.Length, host.Gpus.Length, host.Plans.Length, watch.ElapsedMilliseconds);
Check(host.Disks.Any(d => d.Total > 0 && d.Free >= 0 && d.Free <= d.Total), "storage capacity");
Check(host.Plans.Count(x => x.Current) == 1, "active power scheme");
_ = monitor.Processes();
Thread.Sleep(1200);
watch.Restart();
var sample = monitor.Read();
Console.WriteLine("CPU: {0}%, GPU: {1}%, adapters: {2} ({3} ms)", sample.Cpu, sample.Gpu?.ToString() ?? "n/a", sample.Adapters.Length, watch.ElapsedMilliseconds);
Check(sample.Cpu is >= 0 and <= 100 && sample.Gpu is null or >= 0 and <= 100, "counter bounds");
Check(sample.Ram > 0 && sample.Available <= sample.Ram, "physical memory");
Check(sample.Down >= 0 && sample.Up >= 0, "network traffic");
Check(monitor.Processes().Any(p => p.Memory > 0), "process working set");
watch.Restart();
for (var index = 0; index < 5; index++) Check(Audio.Read(index % 2 == 0).Error == null, "audio refresh " + index);
Console.WriteLine("Mean audio refresh: {0} ms", watch.ElapsedMilliseconds / 5);

watch.Restart();
var displays = Displays.Read();
Console.WriteLine("Displays: {0} ({1} ms), brightness: {2}", displays.Length, watch.ElapsedMilliseconds, string.Join(", ", displays.Select(d => d.Brightness?.ToString() ?? "n/a")));
Check(displays.Length > 0 && displays.Count(d => d.Primary) == 1 && displays.All(d => d.Modes.Contains(d.Current)), "display modes");
watch.Restart();
var startup = Care.Startup();
Console.WriteLine("Startup apps: {0}, on: {1} ({2} ms)", startup.Length, startup.Count(s => s.Enabled), watch.ElapsedMilliseconds);
Check(startup.Select(s => s.Id).Distinct().Count() == startup.Length, "unique startup IDs");
watch.Restart();
var junk = Care.Scan();
Console.WriteLine("Cleanup scan: {0} MB ({1} ms)", junk.Sum(j => j.Bytes) / 1_000_000, watch.ElapsedMilliseconds);
Check(junk.Length >= 4 && junk.All(j => j.Bytes >= 0), "cleanup sizes");
watch.Restart();
Check(Care.Installed().Length > 0, "installed apps");
var drives = Care.Health();
Console.WriteLine("Physical drives: {0} ({1} ms)", drives.Length, watch.ElapsedMilliseconds);
watch.Restart();
var apps = StartMenu.Read().Result;
Console.WriteLine("Start menu apps: {0} ({1} ms)", apps.Length, watch.ElapsedMilliseconds);
Check(apps.Length > 0 && apps.All(a => a.Name.Length > 0), "start menu apps");
watch.Restart();
var icons = AppIcons.Read([.. apps.Take(40).Select(a => a.Id)]).Result;
Console.WriteLine("App icons: {0} of {1}, {2} KB ({3} ms)", icons.Values.Count(i => i != null), icons.Count, icons.Values.Sum(i => i?.Length ?? 0) / 1000, watch.ElapsedMilliseconds);
Check(icons.Values.Any(i => i != null), "app icons");
watch.Restart();
var media = Media.Read().Result;
Console.WriteLine("Media session: {0} ({1} ms)", media == null ? "none" : "found", watch.ElapsedMilliseconds);
Check(media == null || media.Position <= media.Duration, "media session");

// Only adjust this test process's own silent session. Never write to a device, microphone or other app.
if (args.Contains("--silent-session") && audio.Output != null)
{
    using var player = new WasapiOut();
    player.Init(new SilenceProvider(new WaveFormat(48000, 16, 2)));
    player.Play();
    Thread.Sleep(500);
    var mine = Audio.Read(true).Sessions.Single(s => s.Owner == Environment.ProcessId && s.Active);
    MixerChannel ReadMine() => Audio.Read(true).Sessions.Single(x => x.Id == mine.Id && x.Owner == Environment.ProcessId);
    try
    {
        int level = mine.Volume == 32 ? 28 : 32;
        Audio.Set("session", mine.Id, level: level);
        Check(ReadMine().Volume == level, "write and read back silent session volume");
        Audio.Set("session", mine.Id, mute: !mine.Muted);
        Check(ReadMine().Muted != mine.Muted, "write and read back silent session mute");
    }
    finally
    {
        Audio.Set("session", mine.Id, level: mine.Volume);
        Audio.Set("session", mine.Id, mute: mine.Muted);
        Check(ReadMine().Volume == mine.Volume && ReadMine().Muted == mine.Muted, "restore test session");
        player.Stop();
    }
}

// Text recognition on a drawn picture, at normal screen text size.
{
    using var page = new Bitmap(420, 70);
    using (var g = Graphics.FromImage(page))
    using (var font = new Font("Segoe UI", 12))
    {
        g.Clear(Color.White);
        g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
        g.DrawString("Meeting moved to Friday\nRoom 204", font, Brushes.Black, 6, 6);
    }
    var clock = System.Diagnostics.Stopwatch.StartNew();
    var text = Deskori.Windows.TextReader.Read(page).GetAwaiter().GetResult();
    Console.WriteLine($"Text recognition ({clock.ElapsedMilliseconds} ms): {text.ReplaceLineEndings(" | ")}");
    Check(text.ReplaceLineEndings("\n") == "Meeting moved to Friday\nRoom 204", "text is read from a picture");
    Check(Deskori.Windows.TextReader.Likely("Meeting moved to Friday") == 1 && Deskori.Windows.TextReader.Likely("BcTpeqa nepeHeceHa") < 0.3, "text read in the wrong language is noticed");
    if (global::Windows.Media.Ocr.OcrEngine.AvailableRecognizerLanguages.Any(l => l.LanguageTag.StartsWith("ru")))
    {
        using (var g = Graphics.FromImage(page))
        using (var font = new Font("Segoe UI", 12))
        {
            g.Clear(Color.White);
            g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
            g.DrawString("Встреча перенесена", font, Brushes.Black, 6, 6);
        }
        var second = Deskori.Windows.TextReader.Read(page).GetAwaiter().GetResult();
        Console.WriteLine("Second language: " + second);
        Check(second == "Встреча перенесена", "text in a second installed language is read");
    }
    using var blank = new Bitmap(3, 2);
    Check(Deskori.Windows.TextReader.Read(blank).GetAwaiter().GetResult() == "", "a tiny blank area has no text");
}

// Clipboard reading with made-up data. The real clipboard is never touched.
{
    var folder = Path.Combine(AppContext.BaseDirectory, "clipboard test", Guid.NewGuid().ToString("N"));
    Directory.CreateDirectory(folder);
    var clips = new Clipboards(folder);
    DataObject Picture(Color color)
    {
        var bitmap = new Bitmap(800, 600);
        using (var g = Graphics.FromImage(bitmap)) g.Clear(color);
        var data = new DataObject();
        data.SetData(DataFormats.Bitmap, false, bitmap);
        return data;
    }
    bool Copy(DataObject data, bool images = true, bool wanted = true) => clips.Read(data, "test", images, () => wanted).GetAwaiter().GetResult();
    int Files() => Directory.Exists(Path.Combine(folder, "clipboard images")) ? Directory.GetFiles(Path.Combine(folder, "clipboard images")).Length : 0;

    Check(Copy(new DataObject(DataFormats.UnicodeText, "hello")) && clips.Items.Single().Text == "hello", "copied text is kept");
    var hidden = new DataObject(DataFormats.UnicodeText, "secret");
    hidden.SetData("ExcludeClipboardContentFromMonitorProcessing", false, new MemoryStream([1]));
    var optedOut = new DataObject(DataFormats.UnicodeText, "secret");
    optedOut.SetData("CanIncludeInClipboardHistory", false, new MemoryStream(new byte[4]));
    Check(!Copy(hidden) && !Copy(optedOut) && clips.Items.Length == 1, "text marked private is skipped");
    Check(!Copy(Picture(Color.Red), images: false) && Files() == 0, "images are skipped unless turned on");
    Check(!Copy(Picture(Color.Red), wanted: false) && Files() == 0, "turning history off while reading leaves nothing behind");
    var slow = clips.Read(Picture(Color.Red), "test", true, () => true);
    clips.Cancel();
    Check(!slow.GetAwaiter().GetResult() && Files() == 0, "clearing drops an image that is still being stored");
    Check(Copy(Picture(Color.Red)) && clips.Items[0].Image is { Width: 800, Height: 600 } && Files() == 1, "copied image is kept");
    var file = Directory.GetFiles(Path.Combine(folder, "clipboard images")).Single();
    var red = clips.Items[0];
    Check(File.ReadAllBytes(file).AsSpan().IndexOf("IHDR"u8) < 0, "image file is encrypted");
    using (var stream = new MemoryStream(clips.Picture(red.Id)))
    using (var bitmap = new Bitmap(stream))
    {
        Check(bitmap.Width == 800 && bitmap.GetPixel(5, 5).ToArgb() == Color.Red.ToArgb(), "image reads back unchanged");
        var again = new DataObject();
        again.SetData(DataFormats.Bitmap, false, new Bitmap(bitmap));
        Check(!Copy(again) && Files() == 1, "copying a saved image again adds nothing");
    }
    for (int i = 0; i < ClipHistory.ImageLimit + 3; i++) Copy(Picture(Color.FromArgb(i, 90, 90)));
    Check(clips.Items.Count(c => c.Image != null) == ClipHistory.ImageLimit && Files() == ClipHistory.ImageLimit, "old images and their files expire");
    clips.Save();
    var reopened = new Clipboards(folder);
    reopened.Load();
    Check(reopened.Items.Length == clips.Items.Length && reopened.Picture(clips.Items[0].Id).Length > 0, "images survive a restart");
    reopened.Set(ClipHistory.Clear(reopened.Items));
    Check(Files() == 0, "clearing history removes the image files");
}

// Repairs brightness by hand after an interrupted run: --brightness=20,86
if (args.FirstOrDefault(a => a.StartsWith("--brightness=")) is { } wantedLevels)
{
    foreach (var (display, level) in displays.Zip(wantedLevels[13..].Split(',').Select(int.Parse))) Displays.EnsureBrightness(display.Id, level);
    Thread.Sleep(1000);
    Console.WriteLine("Brightness now: " + string.Join(", ", Displays.Read().Select(d => d.Brightness)));
}

// Opt-in: how reliably and how fast do these monitors follow brightness commands?
if (args.Contains("--brightness-timing"))
{
    var usual = Displays.Read().Where(d => d.Brightness != null).ToDictionary(d => d.Id, d => d.Brightness!.Value);
    try
    {
        for (int round = 0; round < 8; round++)
        {
            int level = round % 2 == 0 ? 50 : 40;
            foreach (var id in usual.Keys) Displays.SetBrightness(id, level);
            var clock = System.Diagnostics.Stopwatch.StartNew();
            List<string> seen = [];
            while (clock.ElapsedMilliseconds < 2500)
            {
                var now = Displays.Read().Where(d => usual.ContainsKey(d.Id)).Select(d => d.Brightness).ToArray();
                seen.Add($"{clock.ElapsedMilliseconds}ms:{string.Join("/", now)}");
                if (now.All(b => b == level)) break;
                Thread.Sleep(150);
            }
            Console.WriteLine($"TIMING want {level}: " + string.Join("  ", seen));
        }
    }
    finally
    {
        foreach (var (id, level) in usual)
            for (int i = 0; i < 8 && Displays.Read().Single(d => d.Id == id).Brightness != level; i++)
            {
                try { Displays.SetBrightness(id, level); } catch (InvalidOperationException) { }
                Thread.Sleep(800);
            }
        Console.WriteLine("TIMING back to " + string.Join(", ", Displays.Read().Select(d => d.Brightness)));
    }
}

// Opt-in only: briefly changes real settings and always puts them back. Never part of the normal checks.
if (args.Contains("--reversible"))
{
    void Undo(string name, Action change, Action verify, Action restore, Action verifyRestored)
    {
        try { change(); verify(); }
        finally { restore(); verifyRestored(); Console.WriteLine("BACK  " + name); }
    }

    // Never leave a monitor changed because one restore command was missed.
    void PutBack(string id, int level)
    {
        for (int i = 0; ; i++)
        {
            try
            {
                Displays.EnsureBrightness(id, level);
                if (Math.Abs((Displays.Read().Single(d => d.Id == id).Brightness ?? -99) - level) <= 1) return;
                if (i >= 8) throw new Exception($"COULD NOT RESTORE {id} TO {level}%");
            }
            catch (InvalidOperationException) when (i < 8) { }
            Thread.Sleep(1000);
        }
    }

    foreach (var display in displays.Where(d => d.Brightness != null))
    {
        int before = display.Brightness!.Value, level = before >= 15 ? before - 10 : before + 10;
        int Now() => Displays.Read().Single(d => d.Id == display.Id).Brightness ?? -1;
        void Near(int wanted, string name)
        {
            // Monitors need a moment to apply a DDC/CI command.
            for (int i = 0; i < 10 && Math.Abs(Now() - wanted) > 1; i++) Thread.Sleep(200);
            Check(Math.Abs(Now() - wanted) <= 1, name);
        }
        Undo("brightness", () => Displays.SetBrightness(display.Id, level), () => Near(level, "brightness change"),
            () => PutBack(display.Id, before), () => Near(before, "brightness restored"));
    }

    var dimmed = displays.Where(d => d.Brightness != null).ToArray();
    if (dimmed.Length > 0)
    {
        var folder = Path.Combine(AppContext.BaseDirectory, "profile test");
        var store = new Deskori.Core.LocalStore(folder);
        store.Commit(new Deskori.Core.Workspace { Presets = [new("dim", "Dim", "iris", Brightness: 50)] });
        var profiles = new Profiles(store);
        int[] Levels() { Thread.Sleep(700); return [.. dimmed.Select(d => Displays.Read().Single(x => x.Id == d.Id).Brightness ?? -1)]; }
        var usual = dimmed.ToDictionary(d => d.Id, d => d.Brightness!.Value);
        Undo("brightness rule", () => { profiles.SetBrightness(45).Wait(); }, () => Check(Levels().All(l => Math.Abs(l - 45) <= 1), "rule sets every display"),
            () => { foreach (var (id, level) in usual) PutBack(id, level); }, () => Check(Levels().Zip(dimmed).All(x => Math.Abs(x.First - x.Second.Brightness!.Value) <= 1), "brightness is back after the rule"));
        Undo("brightness profile", () => { profiles.Start("dim").Wait(); profiles.Idle.Wait(); }, () => Check(Levels().All(l => Math.Abs(l - 50) <= 1), "profile sets every display"),
            () => { try { profiles.Restore(); profiles.Idle.Wait(); } catch { foreach (var d in dimmed) PutBack(d.Id, d.Brightness!.Value); throw; } }, () => Check(Levels().Zip(dimmed).All(x => Math.Abs(x.First - x.Second.Brightness!.Value) <= 1) && store.Current is { Active: null, Dimmed: null }, "profile restores each display"));
    }

    if (audio.Output is { Volume: >= 5 } output)
    {
        Endpoint Now() => Audio.Read().Devices.Single(d => d.Id == output.Id);
        Undo("volume", () => Audio.Set("device", output.Id, level: output.Volume - 3), () => Check(Now().Volume == output.Volume - 3, "volume change"),
            () => Audio.Set("device", output.Id, level: output.Volume), () => Check(Now().Volume == output.Volume, "volume restored"));
    }

    string Default(NAudio.CoreAudioApi.Role role)
    {
        using var enumerator = new NAudio.CoreAudioApi.MMDeviceEnumerator();
        using var device = enumerator.GetDefaultAudioEndpoint(NAudio.CoreAudioApi.DataFlow.Render, role);
        return device.ID;
    }
    var other = audio.Devices.FirstOrDefault(d => !d.Input && !d.Primary);
    // Choose() moves two roles together, so only test when they already match and can both be restored.
    if (audio.Output is { } main && other != null && Default(NAudio.CoreAudioApi.Role.Console) == main.Id)
        Undo("default device", () => Audio.Choose(other.Id), () => Check(Audio.Read().Output?.Id == other.Id, "default device change"),
            () => Audio.Choose(main.Id), () => Check(Audio.Read().Output?.Id == main.Id && Default(NAudio.CoreAudioApi.Role.Console) == main.Id, "default device restored"));
    else Console.WriteLine("SKIP  default device (no second output, or mixed defaults)");

    // A tiny file made here goes to the Recycle Bin. Nothing else is touched.
    var scrap = Path.Combine(AppContext.BaseDirectory, $"deskori recycle test {Environment.ProcessId}.txt");
    File.WriteAllText(scrap, "Safe to delete.");
    long inBin = Care.Scan().Single(j => j.Key == "bin").Files;
    StartMenu.OnShellThread(() => { Integration.Recycle(scrap); return true; }).Wait();
    Check(!File.Exists(scrap) && Care.Scan().Single(j => j.Key == "bin").Files == inBin + 1, "file moved to the Recycle Bin");

    var plan = host.Plans.Single(p => p.Current);
    if (host.Plans.FirstOrDefault(p => !p.Current) is { } spare)
        Undo("power plan", () => Power.Choose(spare.Id), () => Check(Power.Current() == spare.Id, "power plan change"),
            () => Power.Choose(plan.Id), () => Check(Power.Current() == plan.Id, "power plan restored"));
    else Console.WriteLine("SKIP  power plan (only one installed)");
}
