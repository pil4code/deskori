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
