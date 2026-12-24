using Switchboard.Core;
using Switchboard.Windows;

namespace Switchboard;

internal sealed partial class MainWindow
{
    private Telemetry? monitor;
    private HostInfo? info;
    private Hardware[]? devices;
    private AudioSnapshot? sound;
    private long nextSample, nextAudio, nextDrives, refreshDevicesAt, nextTasks;
    private int audioRevision;
    private bool sampling, readingAudio, readingDevices, readingInfo;
    private bool VisibleDashboard => Visible && WindowState != FormWindowState.Minimized;

    private void Step()
    {
        try
        {
            var prior = store.Current;
            var state = Scheduler.Tick(prior, DateTimeOffset.Now);
            if (!ReferenceEquals(prior, state))
            {
                Commit(state);
                if (state.Alerts.Length > 0) Announce(state.Alerts[0]);
            }
            if (!ready) return;
            long time = Environment.TickCount64;
            if (refreshDevicesAt != 0 && time >= refreshDevicesAt && !readingDevices)
            {
                refreshDevicesAt = 0;
                _ = GetDevices();
            }
            if (!VisibleDashboard) return;
            if (time >= nextSample && !sampling)
            {
                nextSample = time + (page is "home" or "performance" or "network" or "gaming" ? 1400 : 4500);
                _ = SampleAsync(time);
            }
            if (time >= nextAudio && !readingAudio && page is "home" or "sound" or "gaming")
            {
                nextAudio = time + (page == "sound" ? 1600 : 2900);
                _ = GetAudio();
            }
        }
        catch (Exception e) { Report(e); }
    }

    private async Task SampleAsync(long time)
    {
        sampling = true;
        try
        {
            bool processes = page == "performance" && time >= nextTasks;
            bool drives = info != null && time >= nextDrives;
            if (drives) nextDrives = time + 30000;
            if (processes) nextTasks = time + 3000;
            var data = await Task.Run(() =>
            {
                monitor ??= new Telemetry();
                return (metrics: monitor.Read(), tasks: processes ? monitor.Processes() : null,
                    disks: drives ? Telemetry.Drives() : null);
            });
            Push("sample", data.metrics);
            if (data.tasks != null) Push("processes", data.tasks);
            if (data.disks != null && info != null)
            {
                info = info with { Disks = data.disks };
                Push("info", info);
            }
        }
        catch (Exception e) { Report(e); }
        finally
        {
            sampling = false;
            if (quitting) monitor?.Dispose();
        }
    }

    private async Task GetInfo()
    {
        if (readingInfo) return;
        readingInfo = true;
        try
        {
            info = await Task.Run(Telemetry.Info);
            nextDrives = Environment.TickCount64 + 30000;
            Push("info", info);
        }
        catch (Exception e) { Report(e); }
        finally { readingInfo = false; }
    }

    private async Task GetDevices()
    {
        if (readingDevices) return;
        readingDevices = true;
        try
        {
            var latest = await Task.Run(Devices.Read);
            if (devices != null && store.Current.Settings.DeviceAlerts && latest.Length != 0)
            {
                var added = latest.ExceptBy(devices.Select(d => d.Id), d => d.Id).ToArray();
                var removed = devices.ExceptBy(latest.Select(d => d.Id), d => d.Id).ToArray();
                var changed = added.Concat(removed).Where(x => x.Group != "System").ToArray();
                if (changed.Length > 0 && !quitting)
                {
                    string title = changed.Length > 1 ? "Connected devices changed" :
                        added.Contains(changed[0]) ? "Device connected" : "Device disconnected";
                    string body = changed[0].Name + (changed.Length > 1 ? $" and {changed.Length - 1} more" : "");
                    Commit(store.Current.Notify("device", title, body, DateTimeOffset.Now));
                    Announce(store.Current.Alerts[0]);
                }
            }
            devices = latest;
            Push("devices", devices);
            nextAudio = 0;
            nextDrives = 0;
        }
        catch (Exception e) { Report(e); }
        finally { readingDevices = false; }
    }

    private async Task GetAudio()
    {
        if (readingAudio) return;
        readingAudio = true;
        int revision = audioRevision;
        bool mixer = page == "sound";
        try
        {
            var latest = await Task.Run(() => Audio.Read(mixer));
            if (revision == audioRevision && (mixer || page != "sound"))
            {
                sound = latest;
                Push("audio", latest);
            }
            else nextAudio = 0;
        }
        catch (Exception e) { Report(e); }
        finally { readingAudio = false; }
    }
}
