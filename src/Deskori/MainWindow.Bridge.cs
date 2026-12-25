using System.Runtime.InteropServices;
using System.Text.Json;
using Microsoft.Web.WebView2.Core;
using Deskori.Core;
using Deskori.Windows;

namespace Deskori;

internal sealed partial class MainWindow
{
    private SteamEntry[] games = [];
    private object Runtime() => new
    {
        awake = Power.Awake, startup = !verify && Integration.LaunchAtLogin(),
        maximized = WindowState == FormWindowState.Maximized,
        sleepTimer = bedtime == null ? null : new { bedtime.Action, bedtime.At },
        firstRun = store.Fresh && !verify, packaged = Inbox.Packaged, version = Application.ProductVersion.Split('+')[0]
    };

    private void Send(object message)
    {
        if (quitting || IsDisposed || pages.Count == 0) return;
        string json = JsonSerializer.Serialize(message, Workspace.Json);
        pages.RemoveWhere(target =>
        {
            try { Post(target, json); return false; }
            catch (Exception e) when (e is InvalidOperationException or COMException) { return true; } // its browser process is gone
        });
    }
    // Every page that has said hello: the main window, and the tray panel once opened.
    private readonly HashSet<CoreWebView2> pages = [];
    private static void Post(CoreWebView2 target, string json)
    {
        if (LocalContent.IsHome(target.Source)) target.PostWebMessageAsJson(json);
    }
    private void Reply(CoreWebView2 target, object message)
    {
        if (quitting || IsDisposed) return;
        try { Post(target, JsonSerializer.Serialize(message, Workspace.Json)); }
        catch (Exception e) when (e is InvalidOperationException or COMException) { pages.Remove(target); }
    }
    private void Push(string type, object? data) => Send(new { type, data });
    private void Commit(Workspace state)
    {
        store.Commit(state);
        Push("state", store.Current);
        SyncStickies();
    }

    /// <summary>For changes made in the background. They carry on even when the disk is full.</summary>
    private void Keep(Workspace state)
    {
        store.Keep(state);
        Push("state", store.Current);
        SyncStickies();
    }

    private long nextError;
    private void Report(Exception error)
    {
        System.Diagnostics.Debug.WriteLine(error);
        if (Environment.TickCount64 < nextError) return;
        nextError = Environment.TickCount64 + 15000;
        Push("error", error.Message);
    }

    private async void Receive(object? sender, CoreWebView2WebMessageReceivedEventArgs args)
    {
        if (!LocalContent.IsHome(args.Source) || quitting || sender is not CoreWebView2 origin) return;
        int id = 0;
        try
        {
            string json = args.WebMessageAsJson;
            if (json.Length > 240000) throw new ArgumentException("Message is too long.");
            using var doc = JsonDocument.Parse(json, new JsonDocumentOptions { MaxDepth = 12 });
            var request = doc.RootElement;
            id = request.GetProperty("id").GetInt32();
            var command = request.Text("command", 40);
            var data = request.GetProperty("data");
            if (data.ValueKind != JsonValueKind.Object) throw new ArgumentException("Invalid input.");
            if (command == "init")
            {
                pages.Add(origin);
                if (origin == view.CoreWebView2) unsaved = false; // the tray panel has no forms
            }
            // Dropped files only come along with the message itself.
            var result = command == "tidy.shelf.drop" && origin == view.CoreWebView2 ? await DropOnShelf(args.AdditionalObjects) : await Dispatch(command, data);
            Reply(origin, new { type = "reply", id, result });
        }
        catch (Exception error)
        {
            string message = error is JsonException or KeyNotFoundException or FormatException ?
                "Check the selected options and try again." : error.Message;
            Reply(origin, new { type = "reply", id, error = message });
        }
    }

    private async Task<object?> Dispatch(string command, JsonElement p)
    {
        FlushStickies(); // typing on the desktop comes first, so no command works with an older text
        var state = store.Current;
        var id = p.Text("id", 4096, false);
        switch (command)
        {
            case "init":
                ready = true;
                view.Seen(Visible); // it may have loaded while Deskori is in the tray
                nextSample = nextAudio = 0;
                Push("state", state);
                Push("runtime", Runtime());
                if (sound != null) Push("audio", sound);
                if (devices != null) Push("devices", devices);
                if (info != null) Push("info", info);
                Push("clips", ClipView());
                Push("media", playing);
                Push("recorder", TapeView());
                nextMedia = 0;
                _ = GetInfo();
                _ = GetDevices();
                Step();
                break;
            case "visit":
                page = p.Text("page", 24);
                view.AllowExternalDrop = page == "tidy"; // the shelf is the only place that takes files
                nextAudio = nextSample = nextTasks = nextMedia = 0;
                if (page == "sound") _ = GetAudio();
                break;
            case "unsaved": unsaved = p.GetProperty("value").GetBoolean(); break;
            case "asked": askedAt = 0; break;
            case "window":
                switch (p.Text("action"))
                {
                    case "minimize": WindowState = FormWindowState.Minimized; break;
                    case "maximize": WindowState = WindowState == FormWindowState.Maximized ? FormWindowState.Normal : FormWindowState.Maximized; break;
                    case "close": BeginInvoke(Close); break;
                    case "quit": BeginInvoke(Quit); break;
                    case "tray": HideToTray(); break;
                }
                break;
            case "open":
                Integration.Open(p.Text("key"));
                break;
            case "drive":
                Integration.OpenDrive(p.Text("root", 3));
                break;
            case "licences":
            {
                using var notices = typeof(MainWindow).Assembly.GetManifestResourceStream("third-party.txt");
                if (notices == null) return "See THIRD-PARTY-NOTICES.txt in the release archive.";
                using var reader = new StreamReader(notices);
                return reader.ReadToEnd();
            }
            case "copy":
                Clipboard.SetText(p.Text("text", 31000));
                break;
            case "refresh":
                nextAudio = nextSample = 0;
                await Task.WhenAll(GetDevices(), GetInfo(), GetAudio());
                break;
            case "properties":
                var hardware = devices?.SingleOrDefault(d => d.Id == id) ??
                    throw new InvalidOperationException("Refresh the device list and try again.");
                await Task.Yield(); // never open a dialog from inside a browser event
                Devices.Properties(Handle, hardware);
                _ = GetDevices();
                break;
            case "device.pin":
                if (!state.Pins.Contains(id) && devices?.Any(x => x.Id == id) != true) throw new InvalidOperationException("Select a connected device.");
                Commit(Changes.Apply(state, command, p, DateTimeOffset.Now));
                break;
            case "audio.test": Integration.TestSound(); break;
            case "audio.set":
            case "audio.default":
            {
                string target = command == "audio.default" ? "device" : p.Text("target");
                if (!(target == "device" && sound?.Devices.Any(x => x.Id == id) == true ||
                      target == "session" && sound?.Sessions.Any(x => x.Id == id) == true))
                    throw new InvalidOperationException("Refresh Sound and select an available device or app.");
                int? level = p.TryGetProperty("volume", out var v) ? v.GetInt32() : null;
                bool? muted = p.TryGetProperty("muted", out var m) ? m.GetBoolean() : null;
                audioRevision++;
                try
                {
                    await Task.Run(() =>
                    {
                        if (command == "audio.default") Audio.Choose(id);
                        else Audio.Set(target, id, level, muted);
                    });
                }
                finally
                {
                    audioRevision++;
                    nextAudio = Environment.TickCount64 + 100;
                }
                if (target == "device" && muted != null) Forget("mic", id);
                break;
            }
            case "settings":
            {
                var prefs = Changes.Validate(p.Read<Preferences>());
                bool changeKey = prefs.Hotkey != state.Settings.Hotkey && prefs.Hotkey != hotkey;
                if (changeKey) Integration.SetHotkey(Handle, prefs.Hotkey);
                var oldKeys = registered.ToArray();
                if (prefs.Quiet != state.Settings.Quiet) state = Holds.Forget(state, "quiet"); // the person decided, so rules let go
                try { SyncHotkeys(prefs.Hotkeys ?? [], state.Settings.Hotkeys ?? []); Commit(state with { Settings = prefs }); }
                catch
                {
                    if (changeKey) Integration.SetHotkey(Handle, hotkey);
                    SyncHotkeys(oldKeys, oldKeys);
                    throw;
                }
                if (changeKey) hotkey = prefs.Hotkey;
                if (prefs.ClipboardHistory != state.Settings.ClipboardHistory) WatchClipboard(prefs.ClipboardHistory);
                if (!prefs.ClipboardHistory || !prefs.ClipboardImages) clips.Cancel();
                break;
            }
            case "appearance":
                var color = ColorTranslator.FromHtml(p.Text("color", 7));
                BackColor = color;
                view.DefaultBackgroundColor = color;
                break;
            case "startup":
                if (verify || Inbox.Packaged) throw new InvalidOperationException("Use Windows Startup settings.");
                Integration.LaunchAtLogin(p.GetProperty("value").GetBoolean());
                Push("runtime", Runtime());
                break;
            case "banner.test":
                Commit(state.Notify("system", "Notifications are working", "Deskori will keep your reminders here.", DateTimeOffset.Now));
                Announce(store.Current.Alerts[0]);
                break;
            case "inbox.disconnect": return Inbox.Disconnect();
            case "inbox.read": return await Inbox.Read();
            case "inbox.request": return await Inbox.Read(true);
            case "inbox.dismiss": return await Inbox.Read(dismiss: p.GetProperty("notification").GetUInt32());
            case "awake":
                Power.KeepAwake(p.GetProperty("value").GetBoolean());
                Forget("awake");
                Push("runtime", Runtime());
                break;
            case "power":
                Power.Choose(Guid.Parse(id));
                _ = GetInfo();
                nextSample = 0;
                break;
            case "preset.activate":
            case "preset.restore":
            case "preset.forget":
            {
                try
                {
                    if (command == "preset.activate") await profiles.Start(id);
                    else if (command == "preset.restore") profiles.Restore();
                    else store.Commit(state with { Active = null });
                }
                finally { SyncProfile(); }
                break;
            }
            case "steam.list":
                games = await Task.Run(Integration.LocalGames);
                return games;
            case "steam.add":
            {
                var picks = p.GetProperty("ids").EnumerateArray().Select(x => x.GetUInt32()).ToHashSet();
                if (picks.Count == 0 || !picks.IsSubsetOf(games.Select(g => g.AppId)))
                    throw new ArgumentException("Choose a game from the local list.");
                var additions = games.Where(g => picks.Contains(g.AppId))
                    .Select(g => new Core.Shortcut(Workspace.Id(), g.Name, SteamCatalog.Target(g.AppId)))
                    .Where(g => !state.Shortcuts.Any(old => old.Target == g.Target));
                Commit(state with { Shortcuts = [..additions, ..state.Shortcuts] });
                games = [];
                break;
            }
            case "shortcut.add":
            {
                await Task.Yield();
                var item = Integration.Browse(this);
                if (item == null) return false;
                var current = store.Current;
                if (current.Shortcuts.Any(x => string.Equals(x.Target, item.Target, StringComparison.OrdinalIgnoreCase)))
                    throw new InvalidOperationException("That shortcut is already in your library.");
                Commit(current with { Shortcuts = [item, .. current.Shortcuts] });
                return true;
            }
            case "shortcut.launch":
            {
                var item = state.Shortcuts.Single(t => t.Id == id);
                if (!SteamCatalog.IsTarget(item.Target, out _)) Integration.ValidateExecutable(item.Target);
                bool activated = item.ProfileId != null && item.ProfileId != state.Active?.ProfileId;
                try
                {
                    if (activated) await profiles.Start(item.ProfileId!);
                    try { Integration.Launch(item); }
                    catch
                    {
                        if (activated) profiles.Restore();
                        throw;
                    }
                }
                finally { if (activated) SyncProfile(); }
                break;
            }
            case "net.check":
                using (var limit = new CancellationTokenSource(TimeSpan.FromSeconds(18)))
                {
                    try
                    {
                        var reading = await Task.Run(() => NetworkProbe.Run(limit.Token));
                        return new { reading, verdict = NetworkCheck.Judge(reading) };
                    }
                    catch (OperationCanceledException) { throw new InvalidOperationException("The check took too long. Try again."); }
                    catch (System.Net.NetworkInformation.NetworkInformationException) { throw new InvalidOperationException("Windows could not read your network adapters. Try again."); }
                }
            case var _ when command.StartsWith("trends."): return TrendsFeature(command, p);
            case var _ when command.StartsWith("wins."): return await WindowsFeature(command, p);
            case var _ when command.StartsWith("files."): return await FilesFeature(command, p);
            case var _ when command.StartsWith("text."): return await TextToolsFeature(command, p);
            case var _ when command.StartsWith("shots."): return await CapturesFeature(command, p);
            case var _ when command.StartsWith("tasks."): return await TasksFeature(command, p);
            case var _ when command.StartsWith("storage."): return await StorageFeature(command, p);
            case var _ when command.StartsWith("tidy."): return await TidyFeature(command, p);
            case var _ when command.StartsWith("recorder."): return await RecorderFeature(command, p);
            case var _ when command.StartsWith("usage."): return await UsageFeature(command, p);
            case var _ when command.StartsWith("bills."): return await BillsFeature(command, p);
            case var _ when command.StartsWith("sticky."): return StickyFeature(command, id);
            case var _ when command.StartsWith("clock."): return await ClockFeature(command, p);
            case var _ when command.Split('.')[0] is "sleep" or "clip" or "media" or "display" or "apps" or "capture" or "care" or "backup" or "panel" || command == "color.pick":
                return await Feature(command, p);
            default:
                Commit(Changes.Apply(state, command, p, DateTimeOffset.Now));
                break;
        }
        return null;
    }

    private void SyncProfile()
    {
        Push("state", store.Current);
        Push("runtime", Runtime());
        nextSample = nextAudio = 0;
        audioRevision++;
        staleInfo = true;
    }
    private bool staleInfo; // read again once someone looks, so a rule in the tray never wakes a sleeping drive
}
