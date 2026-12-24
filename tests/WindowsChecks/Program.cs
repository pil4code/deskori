using Deskori.Windows;
using NAudio.Wave;
using System.Diagnostics;

static void Check(bool success, string name)
{
    if (!success) throw new Exception("Check failed: " + name);
    Console.WriteLine("PASS  " + name);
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

// Repairs brightness by hand after an interrupted run: --brightness=20,86
if (args.FirstOrDefault(a => a.StartsWith("--brightness=")) is { } wantedLevels)
{
    foreach (var (display, level) in displays.Zip(wantedLevels[13..].Split(',').Select(int.Parse))) Displays.SetBrightness(display.Id, level);
    Thread.Sleep(1000);
    Console.WriteLine("Brightness now: " + string.Join(", ", Displays.Read().Select(d => d.Brightness)));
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
            try { Displays.SetBrightness(id, level); return; }
            catch (InvalidOperationException) when (i < 5) { Thread.Sleep(1000); }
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
        Undo("brightness profile", () => profiles.Activate("dim"), () => Check(Levels().All(l => Math.Abs(l - 50) <= 1), "profile sets every display"),
            () => { try { profiles.Restore(); } catch { foreach (var d in dimmed) PutBack(d.Id, d.Brightness!.Value); throw; } }, () => Check(Levels().Zip(dimmed).All(x => Math.Abs(x.First - x.Second.Brightness!.Value) <= 1) && store.Current.Active == null, "profile restores each display"));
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
