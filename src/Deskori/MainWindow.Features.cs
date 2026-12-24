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
    private (string Id, DisplayMode Previous, long Deadline)? modeTrial;
    private bool picking, savingClips;
    private long nextClipTry;
    private int clipTries;

    private const int LongestPreview = 1200;
    private object ClipView() => clips.Items.Select(c => new
    {
        c.Id, c.At, c.Pinned, c.App, Text = c.Text.Length > LongestPreview ? c.Text[..LongestPreview] : c.Text, Length = c.Text.Length
    });
    private void SetClips(Clip[] items) { if (clips.Set(items)) Push("clips", ClipView()); }

    private async Task<object?> Feature(string command, JsonElement p)
    {
        var id = p.Text("id", 4096, false);
        switch (command)
        {
            case "clip.copy":
                Clipboard.SetText((clips.Items.SingleOrDefault(c => c.Id == id) ?? throw new InvalidOperationException("That item is no longer in your history.")).Text);
                return null;
            case "clip.pin": SetClips(ClipHistory.Pin(clips.Items, id)); return null;
            case "clip.delete": SetClips(ClipHistory.Remove(clips.Items, id)); return null;
            case "clip.clear": SetClips(ClipHistory.Clear(clips.Items)); return null;

            case "media.control":
                await Media.Control(p.Text("action"));
                nextMedia = Environment.TickCount64 + 250;
                return null;

            case "display.list": return await Task.Run(Displays.Read);
            case "display.brightness":
            {
                int level = p.GetProperty("level").GetInt32();
                await Task.Run(() => Displays.SetBrightness(id, level));
                return null;
            }
            case "display.mode":
            {
                if (modeTrial != null) throw new InvalidOperationException("Keep or undo the last display change first.");
                var wanted = p.GetProperty("mode").Read<DisplayMode>();
                var screen = (await Task.Run(Displays.Read)).SingleOrDefault(d => d.Id == id) ?? throw new InvalidOperationException("That display is no longer connected.");
                if (!screen.Modes.Contains(wanted)) throw new ArgumentException("Choose a listed display mode.");
                if (screen.Current == wanted) return null;
                Displays.SetMode(id, wanted, false);
                modeTrial = (id, screen.Current, Environment.TickCount64 + 15000);
                return 15;
            }
            case "display.keep":
            {
                if (modeTrial is not { } trial) throw new InvalidOperationException("Windows already went back to the previous mode.");
                var now = (await Task.Run(Displays.Read)).Single(d => d.Id == trial.Id).Current;
                modeTrial = null;
                Displays.SetMode(trial.Id, now, true);
                return null;
            }
            case "display.revert": RevertMode(); return null;

            case "apps.list": return await StartMenu.Read();
            case "apps.running": return await Task.Run(() => ProcessNames().Order(StringComparer.OrdinalIgnoreCase).ToArray());
            case "apps.launch": StartMenu.Launch(id); return null;

            case "capture.area": return await CaptureScreen(false);
            case "capture.screen": return await CaptureScreen(true);
            case "capture.folder":
                Directory.CreateDirectory(CaptureFolder);
                Integration.OpenFolder(CaptureFolder);
                return null;
            case "color.pick": return await PickColor();

            case "care.startup": return await Task.Run(Care.Startup);
            case "care.startup.set":
                Care.SetStartup(id, p.GetProperty("value").GetBoolean());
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
                await Task.Run(() => Integration.Recycle(file.Path));
                bigFiles = [.. bigFiles.Where(f => f != file)];
                return bigFiles;
            }
            case "panel.open":
                panel?.Hide();
                Go(p.Text("page", 24));
                return null;
            case "panel.hide": panel?.Hide(); return null;
        }
        throw new ArgumentException("Unknown command.");
    }

    private BigFile KnownFile(string path) => bigFiles.SingleOrDefault(f => f.Path == path) ??
        throw new InvalidOperationException("Scan again and choose a listed file.");

    private async Task<BigFile[]> FindLargeFiles(string scope)
    {
        string folder = scope == "user" ? Environment.GetFolderPath(Environment.SpecialFolder.UserProfile) :
            Telemetry.Drives().Any(d => d.Root == scope) ? scope : throw new ArgumentException("Choose a drive.");
        fileScan?.Cancel();
        var source = fileScan = new CancellationTokenSource();
        try
        {
            string[] skip = [Environment.GetFolderPath(Environment.SpecialFolder.Windows), Path.Combine(folder, "$Recycle.Bin"), Path.Combine(folder, "System Volume Information")];
            var found = await Task.Run(() => FileCare.Largest(folder, 60, 50_000_000, source.Token, skip));
            return bigFiles = found;
        }
        catch (OperationCanceledException) { throw new InvalidOperationException("Scan stopped."); }
        finally
        {
            if (fileScan == source) fileScan = null;
            source.Dispose();
        }
    }

    private static string CaptureFolder => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyPictures), "Deskori");

    private async Task<T> WhileHidden<T>(Func<Task<T>> action)
    {
        if (picking) throw new InvalidOperationException("Finish the current screen selection first.");
        picking = true;
        bool shown = Visible && WindowState != FormWindowState.Minimized;
        panel?.Hide();
        try
        {
            if (shown) Opacity = 0;
            await Task.Delay(shown ? 220 : 90); // let the window leave the screen first
            return await action();
        }
        finally
        {
            picking = false;
            if (shown) { Opacity = 1; Activate(); }
        }
    }

    private async Task<object?> CaptureScreen(bool whole)
    {
        using var picture = await WhileHidden(async () => whole ? ScreenPicker.Grab(Screen.FromPoint(MousePosition).Bounds) : await ScreenPicker.PickArea());
        if (picture == null) return null;
        Directory.CreateDirectory(CaptureFolder);
        string file = Path.Combine(CaptureFolder, $"Capture {DateTime.Now:yyyy-MM-dd HH-mm-ss-fff}.png");
        picture.Save(file, ImageFormat.Png);
        try { Clipboard.SetImage(picture); }
        catch (System.Runtime.InteropServices.ExternalException) { return new { name = Path.GetFileName(file), copied = false }; }
        return new { name = Path.GetFileName(file), copied = true };
    }

    private async Task<string?> PickColor()
    {
        if (await WhileHidden(ScreenPicker.PickColor) is not { } color) return null;
        string hex = $"#{color.R:X2}{color.G:X2}{color.B:X2}";
        Commit(store.Current with { Colors = [hex, .. store.Current.Colors.Where(c => c != hex).Take(17)] });
        try { Clipboard.SetText(hex); } catch (System.Runtime.InteropServices.ExternalException) { }
        return hex;
    }

    private void RevertMode()
    {
        if (modeTrial is not { } trial) return;
        modeTrial = null;
        Displays.SetMode(trial.Id, trial.Previous, false);
        Push("displays", null);
    }

    private void FeatureStep(long time)
    {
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

    private void ReadClipboard()
    {
        nextClipTry = 0;
        if (!store.Current.Settings.ClipboardHistory) return;
        if (clips.Capture(out bool changed)) clipTries = 0;
        else if (clipTries++ < 4) nextClipTry = Environment.TickCount64 + 150;
        else clipTries = 0;
        if (changed) Push("clips", ClipView());
    }

    // Three modifiers keep these clear of AltGr letters on European keyboards.
    private static readonly Dictionary<string, (int Id, Keys Key)> Shortcuts = new()
    {
        ["clipboard"] = (1281, Keys.V), ["capture"] = (1282, Keys.S), ["color"] = (1283, Keys.C), ["mic"] = (1284, Keys.M)
    };
    private readonly HashSet<string> registered = [];

    private void SyncHotkeys(string[] wanted)
    {
        if (verify) return;
        foreach (var key in registered.Except(wanted).ToArray())
        {
            Integration.Unregister(Handle, Shortcuts[key].Id);
            registered.Remove(key);
        }
        foreach (var key in wanted.Except(registered).ToArray())
        {
            if (!Integration.Register(Handle, Shortcuts[key].Id, 0x4007, (uint)Shortcuts[key].Key))
                throw new InvalidOperationException($"Ctrl + Alt + Shift + {Shortcuts[key].Key} is already in use.");
            registered.Add(key);
        }
    }

    private async void OnHotkey(int id)
    {
        try
        {
            switch (Shortcuts.FirstOrDefault(s => s.Value.Id == id).Key)
            {
                case "clipboard": Go("clipboard"); break;
                case "capture": if (!picking) await CaptureScreen(false); break;
                case "color": if (!picking) await PickColor(); break;
                case "mic":
                    var input = (await Task.Run(() => Audio.Read())).Input ?? throw new InvalidOperationException("Connect a microphone first.");
                    await Task.Run(() => Audio.Set("device", input.Id, mute: !input.Muted));
                    nextAudio = 0;
                    if (!store.Current.Settings.Quiet)
                        tray.ShowBalloonTip(2000, input.Muted ? "Microphone on" : "Microphone muted", input.Name, ToolTipIcon.Info);
                    break;
            }
        }
        catch (Exception e) { Report(e); }
    }
}
