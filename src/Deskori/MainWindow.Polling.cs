using Deskori.Core;
using Deskori.Windows;

namespace Deskori;

internal sealed partial class MainWindow
{
    private Telemetry? monitor;
    private HostInfo? info;
    private Hardware[]? devices;
    private AudioSnapshot? sound;
    private long nextSample, nextAudio, nextDrives, refreshDevicesAt, nextTasks, nextMedia;
    private NowPlaying? playing;
    private int audioRevision;
    private bool readingMedia, sampling, readingAudio, readingDevices, readingInfo;
    private bool VisibleDashboard => PanelOpen || Visible && WindowState != FormWindowState.Minimized;

    private void Step()
    {
        long time = Environment.TickCount64;
        // Each part on its own, so one that fails never stops the others.
        Guard(() =>
        {
            var prior = store.Current;
            var now = DateTimeOffset.Now;
            var state = Bills.Tick(Clocks.Tick(Habits.Tick(Scheduler.Tick(prior, now), now), now), now);
            if (ReferenceEquals(prior, state)) return;
            Keep(state);
            var known = prior.Alerts.Select(a => a.Id).ToHashSet();
            var fresh = state.Alerts.TakeWhile(a => !known.Contains(a.Id)).ToArray();
            if (fresh.Length == 1) Announce(fresh[0]);
            else if (fresh.Length > 1) // Windows shows one banner at a time, so name them all in it
                Announce(fresh[0] with { Title = fresh.Length + " new alerts", Body = string.Join(", ", fresh.Reverse().Select(a => a.Title)) });
        });
        Guard(() => FeatureStep(time));
        Guard(() => AutomationStep(time));
        Guard(() => SaveAgain(time));
        Guard(() => TrendStep(time));
        Guard(() => UsageStep(time));
        Guard(() => StorageStep(time));
        Guard(() => TidyStep(time));
        if (refreshDevicesAt != 0 && time >= refreshDevicesAt && !readingDevices)
        {
            refreshDevicesAt = 0;
            _ = GetDevices();
        }
        if (resumeDisplaysAt != 0 && time >= resumeDisplaysAt)
        {
            resumeDisplaysAt = 0;
            profiles.Resume(true);
        }
        Guard(() =>
        {
            if (!ready || !VisibleDashboard) return;
            if (staleInfo && !readingInfo)
            {
                staleInfo = false;
                _ = GetInfo();
            }
            if (time >= nextSample && !sampling)
            {
                nextSample = time + (PanelOpen || page is "home" or "performance" or "network" or "gaming" ? 1400 : 4500);
                _ = SampleAsync(time);
            }
            if (time >= nextAudio && !readingAudio && (PanelOpen || page is "home" or "sound" or "gaming" or "recorder"))
            {
                nextAudio = time + (page == "sound" ? 1600 : 2900);
                _ = GetAudio();
            }
            if (time >= nextMedia && !readingMedia && !verify && (PanelOpen || page is "home" or "sound"))
            {
                nextMedia = time + 2000;
                _ = GetMedia();
            }
        });
    }

    private void Guard(Action part)
    {
        try { part(); }
        catch (Exception e) { Report(e); }
    }

    private long nextSave, resumeDisplaysAt;
    private bool warnedUnsaved;
    private void SaveAgain(long time)
    {
        if (!store.Unsaved) { warnedUnsaved = false; return; }
        if (!warnedUnsaved)
        {
            warnedUnsaved = true;
            nextSave = time + 30000;
            if (!verify) Balloon(10000, "Deskori cannot save", "The disk may be full. Reminders and rules still run, and saving is tried again every 30 seconds.", "settings", ToolTipIcon.Warning);
        }
        else if (time >= nextSave)
        {
            nextSave = time + 30000;
            store.Save();
        }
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

    private async Task GetMedia()
    {
        readingMedia = true;
        try
        {
            var latest = await Media.Read();
            if (latest == playing) return;
            if (latest != null && playing != null && latest with { Position = playing.Position } == playing)
            {
                playing = latest;
                Push("mediaTime", latest.Position); // the cover image is large, so do not repeat it
                return;
            }
            playing = latest;
            Push("media", latest);
        }
        catch (Exception e)
        {
            // Players come and go mid-read. An empty card is better than an error message.
            System.Diagnostics.Debug.WriteLine(e.Message);
            if (playing != null) Push("media", playing = null);
        }
        finally { readingMedia = false; }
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
            if (devices == null && latest.Length != 0 && !quitting) ReleaseDeviceHolds(latest);
            if (devices != null && latest.Length != 0 && !quitting)
            {
                var added = latest.ExceptBy(devices.Select(d => d.Id), d => d.Id).ToArray();
                var removed = devices.ExceptBy(latest.Select(d => d.Id), d => d.Id).ToArray();
                await DevicesChanged(added, removed, latest);
                var changed = added.Concat(removed).Where(x => x.Group != "System").ToArray();
                if (changed.Length > 0 && store.Current.Settings.DeviceAlerts)
                {
                    string title = changed.Length > 1 ? "Connected devices changed" :
                        added.Contains(changed[0]) ? "Device connected" : "Device disconnected";
                    string body = changed[0].Name + (changed.Length > 1 ? $" and {changed.Length - 1} more" : "");
                    Keep(store.Current.Notify("device", title, body, DateTimeOffset.Now));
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
