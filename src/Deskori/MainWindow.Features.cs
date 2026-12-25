using System.Drawing.Imaging;
using System.Text.Json;
using Deskori.Core;
using Deskori.Windows;

namespace Deskori;

internal sealed partial class MainWindow
{
    private Clipboards clips = null!;
    private BigFile[] bigFiles = [];
    private CancellationTokenSource? fileScan;
    private (string Id, DisplayMode Previous, DisplayMode Wanted, long Deadline, int Tries)? modeTrial;
    private bool picking, savingClips;
    private long nextClipTry;
    private bool changingMode;
    private int clipTries;

    private const int LongestPreview = 1200;
    private object ClipView() => clips.Items.Select(c => new
    {
        c.Id, c.At, c.Pinned, c.App, Text = c.Text.Length > LongestPreview ? c.Text[..LongestPreview] : c.Text, Length = c.Text.Length,
        c.Image
    });
    private void SetClips(Clip[] items) { if (clips.Set(items)) Push("clips", ClipView()); }

    private async Task<object?> Feature(string command, JsonElement p)
    {
        var id = p.Text("id", 4096, false);
        switch (command)
        {
            case "clip.copy":
                var clip = clips.Items.SingleOrDefault(c => c.Id == id) ?? throw new InvalidOperationException("That item is no longer in your history.");
                if (clip.Image == null) { Clipboard.SetText(clip.Text); return null; }
                using (var stream = new MemoryStream(clips.Picture(id)))
                using (var picture = new Bitmap(stream)) Clipboard.SetImage(picture);
                return null;
            case "clip.search":
                var words = p.Text("text", 200);
                return clips.Items.Where(c => c.Text.Contains(words, StringComparison.OrdinalIgnoreCase)).Select(c => c.Id).ToArray();
            case "clip.pin": SetClips(ClipHistory.Pin(clips.Items, id)); return null;
            case "clip.delete": SetClips(ClipHistory.Remove(clips.Items, id)); return null;
            case "clip.clear": clips.Cancel(); SetClips(ClipHistory.Clear(clips.Items)); return null;

            case "media.control":
                await Media.Control(p.Text("action"));
                nextMedia = Environment.TickCount64 + 250;
                return null;

            case "display.list": return await Task.Run(Displays.Read);
            case "display.brightness":
            {
                int level = p.GetProperty("level").GetInt32();
                profiles.Chosen(id); // first, so a restore on its way to this display stops
                await Task.Run(() => Displays.SetBrightness(id, level));
                return null;
            }
            case "display.mode":
            {
                if (modeTrial != null || changingMode) throw new InvalidOperationException("Keep or undo the last display change first.");
                var wanted = p.GetProperty("mode").Read<DisplayMode>();
                changingMode = true; // a second change during the wait would lose the way back for the first
                try
                {
                    var screen = (await Task.Run(Displays.Read)).SingleOrDefault(d => d.Id == id) ?? throw new InvalidOperationException("That display is no longer connected.");
                    if (!screen.Modes.Contains(wanted)) throw new ArgumentException("Choose a listed display mode.");
                    if (screen.Current == wanted) return null;
                    Displays.SetMode(id, wanted, false);
                    modeTrial = (id, screen.Current, wanted, Environment.TickCount64 + 15500, 0);
                    return 15;
                }
                finally { changingMode = false; }
            }
            case "display.keep":
            {
                if (modeTrial is not { } trial) throw new InvalidOperationException("Windows already went back to the previous mode.");
                modeTrial = null; // claimed first, so the countdown cannot undo it halfway
                try { Displays.SetMode(trial.Id, trial.Wanted, true); }
                catch { modeTrial = trial; throw; }
                return null;
            }
            case "display.revert": RevertMode(); return null;

            case "apps.list": return await StartMenu.Read();
            case "apps.icons":
                return await AppIcons.Read([.. p.GetProperty("ids").EnumerateArray().Take(80).Select(x => x.GetString() ?? "").Where(StartMenu.Known)]);
            case "apps.running": return await Task.Run(() => ProcessNames().Order(StringComparer.OrdinalIgnoreCase).ToArray());
            case "apps.launch": StartMenu.Launch(id); return null;

            case "capture.area": return await CaptureScreen(false);
            case "capture.screen": return await CaptureScreen(true);
            case "capture.folder":
                Directory.CreateDirectory(CaptureFolder);
                Integration.OpenFolder(CaptureFolder);
                return null;
            case "sleep.start":
                bedtime = SleepTimer.Start(p.Text("action"), p.GetProperty("minutes").GetInt32(), DateTimeOffset.Now);
                awayTimer = null; // this one was chosen by hand
                CloseNotice();
                Push("runtime", Runtime());
                return null;
            case "sleep.cancel": CancelBedtime(); return null;
            case "capture.text": return await CopyText();
            case "color.pick": return await PickColor();

            case "care.startup": return await Task.Run(Care.Startup);
            case "care.startup.set":
                Care.SetStartup(id, p.GetProperty("value").GetBoolean());
                Push("runtime", Runtime()); // Deskori itself may be in this list
                return Care.Startup();
            case "care.scan": return await Task.Run(Care.Scan);
            case "care.clean":
            {
                var keys = p.GetProperty("keys").EnumerateArray().Select(k => k.GetString() ?? "").ToArray();
                return await Task.Run(() => Care.Clean(keys));
            }
            case "care.installed": return await Task.Run(Care.Installed);
            case "care.health": return await Task.Run(Care.Health);
            case "care.large": return await FindLargeFiles(p.Text("scope", 10));
            case "care.cancel": fileScan?.Cancel(); return null;
            case "care.reveal":
                Integration.RevealFile(KnownFile(id).Path);
                return null;
            case "care.recycle":
            {
                var file = KnownFile(id);
                var info = new FileInfo(file.Path);
                if (info.Exists && (info.Length != file.Size || info.LastWriteTime != file.Modified))
                    throw new InvalidOperationException("That file changed since the scan. Scan again first.");
                await StartMenu.OnShellThread(() => { Integration.Recycle(file.Path); return true; });
                bigFiles = [.. bigFiles.Where(f => f != file)];
                return bigFiles;
            }
            case "backup.save":
            {
                await Task.Yield();
                using var picker = new SaveFileDialog { Title = "Save a Deskori backup", Filter = "Deskori backup (*.json)|*.json", FileName = $"Deskori backup {DateTime.Now:yyyy-MM-dd}.json" };
                if (picker.ShowDialog(this) != DialogResult.OK) return false;
                LocalStore.Export(store.Current, picker.FileName);
                return true;
            }
            case "backup.folder": Integration.OpenFolder(directory); return null;
            case "backup.load":
            {
                await Task.Yield();
                using var picker = new OpenFileDialog { Title = "Choose a Deskori backup", Filter = "Deskori backup (*.json)|*.json" };
                if (picker.ShowDialog(this) != DialogResult.OK) return false;
                Restore(picker.FileName);
                return true;
            }
            case "panel.open":
                panel?.Hide();
                Go(p.Text("page", 24));
                return null;
            case "panel.size": panel?.Fit(p.GetProperty("height").GetInt32()); return null;
            case "panel.hide": panel?.Hide(); return null;
        }
        throw new ArgumentException("Unknown command.");
    }

    private void Restore(string file)
    {
        FlushStickies();
        var now = store.Current;
        var saved = LocalStore.Import(file, now);
        LocalStore.Export(now, Path.Combine(directory, $"before-restore {DateTime.Now:yyyy-MM-dd HH-mm-ss-fff}.json"));
        // Shortcuts belong to this PC and are already registered, so they stay.
        Commit(saved with { Settings = saved.Settings with { Hotkey = now.Settings.Hotkey, Hotkeys = now.Settings.Hotkeys,
            Widgets = saved.Settings.Widgets ?? now.Settings.Widgets, Tiles = saved.Settings.Tiles ?? now.Settings.Tiles,
            Favorites = saved.Settings.Favorites ?? now.Settings.Favorites } }); // older backups have no layout
        WatchClipboard(store.Current.Settings.ClipboardHistory);
    }

    private BigFile KnownFile(string path) => bigFiles.SingleOrDefault(f => f.Path == path) ??
        throw new InvalidOperationException("Scan again and choose a listed file.");

    private async Task<BigFile[]?> FindLargeFiles(string scope)
    {
        string folder = scope == "user" ? Environment.GetFolderPath(Environment.SpecialFolder.UserProfile) :
            Telemetry.Drives().Any(d => d.Root == scope) ? scope : throw new ArgumentException("Choose a drive.");
        fileScan?.Cancel();
        var source = fileScan = new CancellationTokenSource();
        try
        {
            string[] skip = [Environment.GetFolderPath(Environment.SpecialFolder.Windows), Path.Combine(folder, "$Recycle.Bin"), Path.Combine(folder, "System Volume Information"),
                Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86),
                Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData)];
            var found = await Task.Run(() => FileCare.Largest(folder, 60, 50_000_000, source.Token, skip));
            return bigFiles = found;
        }
        catch (OperationCanceledException) { return null; }
        finally
        {
            if (fileScan == source) fileScan = null;
            source.Dispose();
        }
    }

    private async Task<T> WhileHidden<T>(Func<Task<T>> action)
    {
        if (picking) throw new InvalidOperationException("Finish the current screen selection first.");
        picking = true;
        bool shown = Visible && WindowState != FormWindowState.Minimized, front = ActiveForm == this;
        nint before = Integration.Foreground();
        bool fromPanel = panel != null && before == panel.Handle;
        panel?.Hide();
        try
        {
            if (shown) Opacity = 0;
            await Task.Delay(shown ? 220 : 90); // let the window leave the screen first
            if (fromPanel) before = Integration.Foreground();
            return await action();
        }
        finally
        {
            picking = false;
            if (shown) Opacity = 1;
            if (front) Activate();
            else Integration.Foreground(before); // a hotkey should not pull Deskori over the app in use
        }
    }

    private bool byShortcut;

    /// <summary>Hotkeys and the tray panel can finish with no window in front, so confirm with a Windows banner.</summary>
    private void TellIfHidden(string title, string body, string page = "tools")
    {
        if (verify || store.Current.Settings.Quiet || PanelOpen && !byShortcut) return;
        // The page confirms its own buttons, but it does not know about shortcuts.
        if (!byShortcut && Visible && ContainsFocus && WindowState != FormWindowState.Minimized) return;
        Balloon(3000, title, body, page);
    }

    private async Task<object?> CaptureScreen(bool whole)
    {
        using var picture = await WhileHidden(async () => whole ? ScreenPicker.Grab(Screen.FromPoint(MousePosition).Bounds) : await ScreenPicker.PickArea());
        if (picture == null) return null;
        Directory.CreateDirectory(CaptureFolder);
        string file = Path.Combine(CaptureFolder, $"Capture {DateTime.Now:yyyy-MM-dd HH-mm-ss-fff}.png");
        picture.Save(file, ImageFormat.Png);
        Push("shots", null);
        try { CopyPicture(picture); }
        catch (InvalidOperationException)
        {
            TellIfHidden("Screenshot saved", Path.GetFileName(file), "captures");
            return new { name = Path.GetFileName(file), copied = false };
        }
        TellIfHidden("Screenshot copied and saved", Path.GetFileName(file), "captures");
        return new { name = Path.GetFileName(file), copied = true };
    }

    /// <summary>Returns the copied text, an empty text when none was found, or null when cancelled.</summary>
    private async Task<string?> CopyText()
    {
        using var picture = await WhileHidden(ScreenPicker.PickArea);
        if (picture == null) return null;
        var text = await Task.Run(() => Windows.TextReader.Read(picture));
        if (text.Length == 0) { TellIfHidden("No text found", "Try a larger area around the text."); return ""; }
        try { Clipboard.SetText(text); }
        catch (System.Runtime.InteropServices.ExternalException) { throw new InvalidOperationException("Another app is using the clipboard. Try again."); }
        TellIfHidden("Text copied", text.Length > 120 ? text[..120] + "…" : text);
        return text;
    }

    private async Task<string?> PickColor()
    {
        if (await WhileHidden(ScreenPicker.PickColor) is not { } color) return null;
        string hex = $"#{color.R:X2}{color.G:X2}{color.B:X2}";
        Commit(store.Current with { Colors = [hex, .. store.Current.Colors.Where(c => c != hex).Take(17)] });
        try { Clipboard.SetText(hex); } catch (System.Runtime.InteropServices.ExternalException) { TellIfHidden("Color saved", hex + " is in your Tools page."); return hex; }
        TellIfHidden("Color copied", hex);
        return hex;
    }

    private void RevertMode()
    {
        if (modeTrial is not { } trial) return;
        // Try again shortly if Windows refuses, but give up on a display that is gone.
        modeTrial = trial.Tries < 5 ? trial with { Deadline = Environment.TickCount64 + 2000, Tries = trial.Tries + 1 } : null;
        Displays.SetMode(trial.Id, trial.Previous, false);
        modeTrial = null;
        Push("displays", null);
    }

    private SleepTimer? bedtime;
    private void CancelBedtime()
    {
        bedtime = null;
        CloseNotice();
        Push("runtime", Runtime());
    }

    private void BedtimeStep()
    {
        var (next, signal) = SleepTimer.Step(bedtime, DateTimeOffset.Now);
        if (bedtime is { Warned: true } last) notice?.Countdown(Math.Max(0, (int)Math.Ceiling((last.At - DateTimeOffset.Now).TotalSeconds)));
        if (signal == SleepTimer.Signal.None) return;
        bool sleep = bedtime!.Action == "sleep";
        bedtime = next; // first, so nothing can run twice
        Push("runtime", Runtime());
        if (signal == SleepTimer.Signal.Warn && !verify) // shown in quiet mode too, because work could be interrupted
        {
            notice?.Dispose();
            notice = new(sleep, Icon, CancelBedtime);
            notice.Show();
        }
        else if (signal is SleepTimer.Signal.Run or SleepTimer.Signal.Missed)
        {
            CloseNotice();
            if (signal == SleepTimer.Signal.Run && !verify) _ = Rest(sleep);
        }
    }

    private BedtimeNotice? notice;
    private void CloseNotice()
    {
        var old = notice;
        notice = null;
        if (old == null) return;
        old.Hide();
        BeginInvoke(old.Dispose); // the click on its own button may still be running
    }

    private async Task Rest(bool sleep)
    {
        try { await Task.Run(sleep ? Power.Sleep : Power.ShutDown); }
        catch (Exception e)
        {
            Keep(store.Current.Notify("system", "Sleep timer did not work", e.Message, DateTimeOffset.Now));
            Announce(store.Current.Alerts[0]);
        }
    }

    private void FeatureStep(long time)
    {
        BedtimeStep();
        if (modeTrial is { } trial && time >= trial.Deadline) RevertMode();
        if (nextClipTry != 0 && time >= nextClipTry) ReadClipboard();
        if (clips.Dirty && !savingClips) _ = SaveClips();
    }

    private async Task SaveClips()
    {
        savingClips = true;
        try { await Task.Run(clips.Save); }
        catch (Exception e) { Report(e); await Task.Delay(5000); }
        finally { savingClips = false; }
    }

    private void WatchClipboard(bool enable)
    {
        if (verify || !IsHandleCreated) return; // checks never read the real clipboard
        Clipboards.RemoveClipboardFormatListener(Handle);
        if (enable) Clipboards.AddClipboardFormatListener(Handle);
        nextClipTry = 0;
    }

    private async void ReadClipboard()
    {
        nextClipTry = 0;
        if (!store.Current.Settings.ClipboardHistory) return;
        var reading = clips.Capture(store.Current.Settings.ClipboardImages, () => store.Current.Settings is { ClipboardHistory: true, ClipboardImages: true });
        if (reading != null) clipTries = 0;
        else if (clipTries++ < 4) nextClipTry = Environment.TickCount64 + 150;
        else clipTries = 0;
        try { if (reading != null && await reading && !quitting && !IsDisposed) Push("clips", ClipView()); }
        catch (Exception e) { System.Diagnostics.Debug.WriteLine(e); } // an odd format or a full disk must not stop the app
    }

    // Three modifiers keep these clear of AltGr letters on European keyboards.
    private static readonly Dictionary<string, (int Id, Keys Key)> Shortcuts = new()
    {
        ["clipboard"] = (1281, Keys.V), ["capture"] = (1282, Keys.S), ["color"] = (1283, Keys.C), ["mic"] = (1284, Keys.M), ["text"] = (1285, Keys.T), ["record"] = (1286, Keys.R),
        ["winLeft"] = (1291, Keys.Left), ["winRight"] = (1292, Keys.Right), ["winFull"] = (1293, Keys.Up), ["winCenter"] = (1294, Keys.Down)
    };
    private readonly HashSet<string> registered = [];

    /// <param name="saved">Keys that were already on. A conflict with those is not a reason to refuse other settings.</param>
    private string[] SyncHotkeys(string[] wanted, string[] saved)
    {
        if (verify) return [];
        List<string> taken = [];
        foreach (var key in registered.Except(wanted).ToArray())
        {
            Integration.Unregister(Handle, Shortcuts[key].Id);
            registered.Remove(key);
        }
        foreach (var key in wanted.Except(registered).ToArray())
        {
            if (!Integration.Register(Handle, Shortcuts[key].Id, 0x4007, (uint)Shortcuts[key].Key))
            {
                if (!saved.Contains(key)) throw new InvalidOperationException($"Ctrl + Alt + Shift + {Shortcuts[key].Key} is already in use.");
                taken.Add($"Ctrl + Alt + Shift + {Shortcuts[key].Key}");
                continue;
            }
            registered.Add(key);
        }
        return [.. taken];
    }

    private async void OnHotkey(int id)
    {
        if (picking) return;
        try
        {
            byShortcut = true;
            switch (Shortcuts.FirstOrDefault(s => s.Value.Id == id).Key)
            {
                case "clipboard": Go("clipboard"); break;
                case "capture": await CaptureScreen(false); break;
                case "color": await PickColor(); break;
                case "text": await CopyText(); break;
                case "record": if (tapePhase != "idle") StopTape(); else Go("recorder"); break;
                case "winLeft": await PlaceActive("left"); break;
                case "winRight": await PlaceActive("right"); break;
                case "winFull": await PlaceActive("full"); break;
                case "winCenter": await PlaceActive("center"); break;
                case "mic":
                    var input = (await Task.Run(() => Audio.Read())).Input ?? throw new InvalidOperationException("Connect a microphone first.");
                    await Task.Run(() => Audio.Set("device", input.Id, mute: !input.Muted));
                    Forget("mic", input.Id);
                    nextAudio = 0;
                    if (!store.Current.Settings.Quiet)
                        Balloon(2000, input.Muted ? "Microphone on" : "Microphone muted", input.Name, "sound");
                    break;
            }
        }
        catch (Exception e)
        {
            byShortcut = false; // the page shows this one itself when it is in front
            Report(e);
            TellIfHidden("Deskori shortcut", e.Message);
        }
        finally { byShortcut = false; }
    }
}
