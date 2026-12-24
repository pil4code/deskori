using System.Text.Json;
using Deskori.Core;
using Deskori.Windows;

namespace Deskori;

/// <summary>Once a minute, also in the tray: a quick reading for the performance history and early warnings.</summary>
internal sealed partial class MainWindow
{
    private Trends trends = null!;
    private Telemetry? recorder; // its own counters, so each reading covers the whole minute
    private long nextTrend, lastTrend, nextTrendSave, nextMemoryNotice;
    private int fullMinutes;
    private bool recording;

    private void TrendStep(long time)
    {
        if (verify || recording || time < nextTrend) return;
        nextTrend = time + 60000;
        if (nextTrendSave == 0) nextTrendSave = time + 600000;
        _ = Record(time);
    }

    private async Task Record(long time)
    {
        recording = true;
        try
        {
            bool first = recorder == null;
            var (sample, disk) = await Task.Run(() =>
            {
                recorder ??= new Telemetry();
                var drive = new DriveInfo(Path.GetPathRoot(Environment.SystemDirectory)!); // always awake, unlike other drives
                return (recorder.Read(), (drive.Name, Free: drive.AvailableFreeSpace, Total: drive.TotalSize));
            });
            double seconds = (time - lastTrend) / 1000d, ram = sample.Ram == 0 ? 0 : 100d * (sample.Ram - sample.Available) / sample.Ram;
            lastTrend = time;
            if (first || quitting) return; // counters need two readings
            trends.Add(sample.At, sample.Cpu, sample.Gpu, ram, sample.Down * seconds, sample.Up * seconds);
            if (store.Current.Settings.HealthAlerts)
            {
                if (trends.DiskCheck(disk.Free, disk.Total, sample.At))
                    Warn("Storage is almost full", $"{disk.Name[..2]} has {disk.Free / 1073741824d:0.#} GB left. PC care can help you free some space.");
                fullMinutes = ram >= 92 ? fullMinutes + 1 : 0;
                if (fullMinutes >= 10 && time >= nextMemoryNotice)
                {
                    nextMemoryNotice = time + 6 * 3600000L;
                    var most = await Task.Run(() => recorder.Processes().MaxBy(p => p.Memory));
                    Warn("Memory is almost full", most == null ? "Closing a few apps or browser tabs helps." : $"{most.Name} uses the most, about {most.Memory / 1073741824d:0.#} GB. Closing it or a few tabs helps.");
                }
            }
            if (time >= nextTrendSave)
            {
                nextTrendSave = time + 600000;
                await Task.Run(trends.Saver());
            }
        }
        catch (Exception e) { System.Diagnostics.Debug.WriteLine(e); } // never interrupts anyone
        finally
        {
            recording = false;
            if (quitting) recorder?.Dispose();
        }
    }

    private void Warn(string title, string body)
    {
        Keep(store.Current.Notify("system", title, body, DateTimeOffset.Now));
        Announce(store.Current.Alerts[0]);
    }

    private object? TrendsFeature(string command, JsonElement p)
    {
        switch (command)
        {
            case "trends.get":
                return new { points = trends.View(p.Text("range") == "week", DateTimeOffset.Now), days = trends.Current.Days };
            case "trends.clear":
                trends.Clear();
                trends.Saver()();
                return null;
        }
        throw new ArgumentException("Unknown command.");
    }
}
