using System.Collections.Concurrent;
using System.Runtime.InteropServices;
using System.Text.Json;
using Microsoft.Win32;
using Deskori.Core;
using Deskori.Windows;

namespace Deskori;

internal sealed partial class MainWindow
{
    // Checks use folders of their own and never see or touch the person's recordings.
    private static string Known(Environment.SpecialFolder folder, string name) =>
        Path.Combine(Environment.GetFolderPath(folder) is { Length: > 0 } known ? known : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), name), "Deskori");
    private string VideoFolder => verify ? Path.Combine(directory, "recordings") : Known(Environment.SpecialFolder.MyVideos, "Videos");
    private string VoiceFolder => verify ? Path.Combine(directory, "voice memos") : Known(Environment.SpecialFolder.MyMusic, "Music");
    private string FolderOf(string? name) => name != null && !Recordings.IsVideo(name) ? VoiceFolder : VideoFolder;

    /// <summary>What is being recorded right now. "tape" everywhere, because the recorder of the performance history already has that name.</summary>
    private Recording? tape;
    private Task<string>? taping;
    private string tapePhase = "idle", tapeTitle = "";
    private bool tapeVoice, tapeSound, tapeMic, tapeLow, tapeLocked;
    private Func<bool>? tapeAlive;
    private CancellationTokenSource? tapeCountdown;
    private RecordingNotice? tapeNotice;
    private System.Windows.Forms.Timer? tapeTimer;
    private bool tapeWarned;
    private long tapeLook, tapeLevel;
    private (string Name, int Percent, CancellationTokenSource Stop)? trimming;
    private static readonly TimeSpan LongestTape = TimeSpan.FromHours(10);

    /// <summary>Checks put sounds they made themselves in the place of the real devices. True asks for the microphone.</summary>
    private Func<bool, ISoundSource>? openSound = null;
    /// <summary>Checks only ever see the window they made themselves.</summary>
    private Func<OpenWindow[]> tapeWindows = OpenWindows.Read;
    private Action? afterTape = null;
    private ISoundSource OpenSound(bool microphone) => openSound?.Invoke(microphone) ?? (verify ? throw new InvalidOperationException("Checks never listen.") : new DeviceSound(microphone));
    private string? checkedFile; // what a check would have copied

    private object TapeView()
    {
        bool running = tapePhase == "recording";
        return new
        {
            Phase = tapePhase, Title = tapeTitle, Voice = tapeVoice, Sound = tapeSound, Mic = tapeMic, Low = tapeLow, Locked = tapeLocked,
            Before = (long)(tape?.Length.TotalMilliseconds ?? 0), Since = running ? DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() : (long?)null,
            Trim = trimming is { } t ? new { t.Name, t.Percent } : null
        };
    }
    private void TellTape() => Push("recorder", TapeView());

    private async Task<object?> RecorderFeature(string command, JsonElement p)
    {
        string? name = p.TryGetProperty("name", out var given) && given.ValueKind == JsonValueKind.String ? given.GetString() : null;
        switch (command)
        {
            case "recorder.list":
            {
                string videos = VideoFolder, voices = VoiceFolder;
                return await Task.Run(() => ListTapes(videos, voices));
            }
            case "recorder.sources": return await Task.Run(TapeSources);
            case "recorder.choices":
            {
                // Only what was changed, so a quick second click never brings back an older microphone switch.
                var now = store.Current.Recorder;
                bool Is(string key, bool old) => p.TryGetProperty(key, out var given) ? given.GetBoolean() : old;
                Commit(store.Current with { Recorder = RecorderChoices.Validate(new(p.TryGetProperty("fps", out var fps) ? fps.GetInt32() : now.Fps, p.TryGetProperty("quality", out var quality) ? quality.GetString()! : now.Quality,
                    Is("pointer", now.Pointer), Is("sound", now.Sound), Is("mic", now.Mic))) });
                return null;
            }
            case "recorder.start": return await StartTape(p.Text("what", 10), p.Text("id", 200, false));
            case "recorder.cancel": tapeCountdown?.Cancel(); return null;
            case "recorder.pause": HoldTape(true); return null;
            case "recorder.resume": HoldTape(false); return null;
            case "recorder.stop": return await StopTape(null, p.Text("title", 200, false));
            case "recorder.name": // while it is typed, so it also counts when the recording ends some other way
                if (tapePhase is "recording" or "paused") tapeWish = p.Text("title", 200, false);
                return null;
            case "recorder.wave": return await TapeWave(Recordings.Find(VoiceFolder, name));
            case "recorder.rename":
            {
                NotTrimming(name);
                string title = p.GetProperty("title").GetString() ?? "", next = Recordings.Rename(FolderOf(name), name, title);
                Push("recordings", null);
                return next;
            }
            case "recorder.reveal": Integration.RevealFile(Recordings.Find(FolderOf(name), name)); return null;
            case "recorder.copy":
            {
                string path = Recordings.Find(FolderOf(name), name);
                if (verify) { checkedFile = path; return null; } // checks leave the clipboard alone
                try { Clipboard.SetFileDropList([path]); }
                catch (ExternalException) { throw new InvalidOperationException("Another app is using the clipboard. Try again."); }
                return null;
            }
            case "recorder.recycle":
            {
                NotTrimming(name);
                string path = Recordings.Find(FolderOf(name), name);
                await StartMenu.OnShellThread(() => { Integration.Recycle(path); return true; });
                Push("recordings", null);
                return null;
            }
            case "recorder.leftovers":
            {
                if (tapePhase != "idle" || trimming != null) throw new InvalidOperationException("Finish the current recording first.");
                string[] files = [.. Recordings.Leftovers(VideoFolder), .. Recordings.Leftovers(VoiceFolder)];
                await StartMenu.OnShellThread(() => { foreach (var file in files) Integration.Recycle(file); return true; });
                Push("recordings", null);
                return null;
            }
            case "recorder.trim": StartTrim(name, p.GetProperty("from").GetDouble(), p.GetProperty("to").GetDouble()); return null;
            case "recorder.trim.cancel": trimming?.Stop.Cancel(); return null;
            case "recorder.folder":
            {
                string folder = p.GetProperty("voice").GetBoolean() ? VoiceFolder : VideoFolder;
                Directory.CreateDirectory(folder);
                Integration.OpenFolder(folder);
                return null;
            }
        }
        throw new ArgumentException("Unknown command.");
    }

    // ---- The library ----

    private readonly ConcurrentDictionary<string, MovieInfo?> tapeInfos = new();
    private readonly ConcurrentDictionary<string, int[]> tapeWaves = new();
    private readonly ConcurrentDictionary<string, byte[]> tapePictures = new();
    private static string TapeKey(FileInfo file) => $"{file.LastWriteTimeUtc.Ticks}|{file.Length}|{file.Name}";
    private const int MostTapes = 300;

    private object ListTapes(string videos, string voices)
    {
        if (tapePhase == "idle" && trimming == null) foreach (var folder in new[] { videos, voices }) Recordings.Rescue(folder);
        var all = Recordings.List(videos, Recordings.Video).Concat(Recordings.List(voices, Recordings.Voice)).OrderByDescending(f => f.At).ThenByDescending(f => f.Name, StringComparer.Ordinal).ToArray();
        var items = all.Take(MostTapes).Select(f =>
        {
            MovieInfo? info = null;
            if (!f.Online) // reading an online-only file would download it
                try
                {
                    var file = new FileInfo(Path.Combine(Recordings.IsVideo(f.Name) ? videos : voices, f.Name));
                    string key = TapeKey(file);
                    if (!tapeInfos.TryGetValue(key, out info))
                    {
                        using var stream = new FileStream(file.FullName, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
                        if (tapeInfos.Count > 2000) tapeInfos.Clear();
                        tapeInfos[key] = info = MovieInfo.Read(stream);
                    }
                }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
            return new { f.Name, f.At, f.Size, f.Online, Video = Recordings.IsVideo(f.Name), Seconds = info?.Seconds, Width = info?.Width ?? 0, Height = info?.Height ?? 0, Sound = info?.Sound > 0 };
        }).ToArray();
        // The one being written right now is not left over.
        int leftovers = tapePhase == "idle" && trimming == null ? Recordings.Leftovers(videos).Length + Recordings.Leftovers(voices).Length : 0;
        return new { items, total = all.Length, leftovers };
    }

    private async Task<int[]> TapeWave(string path)
    {
        string key = TapeKey(new FileInfo(path));
        if (tapeWaves.TryGetValue(key, out var ready)) return ready;
        await drawing.WaitAsync();
        try { ready = await Task.Run(() => RecordingWork.Waveform(path, 64)); }
        catch (Exception e) when (e is COMException or IOException or UnauthorizedAccessException or InvalidOperationException or ArgumentException) { ready = []; }
        finally { drawing.Release(); }
        if (tapeWaves.Count > 600) tapeWaves.Clear();
        return tapeWaves[key] = ready;
    }

    /// <summary>Answers /recordings/thumb/name and /recordings/file/name for the page. A player gets the file in parts, so a long one never fills the memory.</summary>
    private async Task<LocalContent.Piece?> RecordingPart(string address, string? range)
    {
        var parts = address.Split('/');
        if (parts.Length != 2) return null;
        string name = Uri.UnescapeDataString(parts[1]);
        if (!Recordings.Safe(name)) return null;
        string folder = FolderOf(name);
        return await Task.Run(async () =>
        {
            try
            {
                string path = Recordings.Find(folder, name);
                if (parts[0] == "file")
                {
                    using var file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
                    if (Recordings.Part(range, file.Length, 4_000_000) is not { } wanted) return null;
                    var data = new byte[wanted.Count];
                    file.Position = wanted.From;
                    file.ReadExactly(data);
                    return new LocalContent.Piece(data, Recordings.IsVideo(name) ? "video/mp4" : "audio/mp4", wanted.From, file.Length);
                }
                if (parts[0] != "thumb" || !Recordings.IsVideo(name)) return null;
                string key = TapeKey(new FileInfo(path));
                if (tapePictures.TryGetValue(key, out var ready)) return new LocalContent.Piece(ready, "image/jpeg");
                await drawing.WaitAsync();
                try
                {
                    var picture = await RecordingWork.Picture(path).WaitAsync(TimeSpan.FromSeconds(15));
                    if (picture == null) return null;
                    ready = Pictures.Thumbnail(picture);
                }
                finally { drawing.Release(); }
                if (tapePictures.Count > 300) tapePictures.Clear();
                tapePictures[key] = ready;
                return new LocalContent.Piece(ready, "image/jpeg");
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidOperationException or ArgumentException or ExternalException or TimeoutException or OutOfMemoryException) { return null; }
        });
    }

    private void NotTrimming(string? name)
    {
        if (trimming is { } t && string.Equals(t.Name, name, StringComparison.OrdinalIgnoreCase)) throw new InvalidOperationException("This recording is being trimmed. Wait until that is done.");
    }

    private void StartTrim(string? name, double from, double to)
    {
        if (trimming != null) throw new InvalidOperationException("Another recording is being trimmed. Wait until that is done.");
        if (tapePhase != "idle") throw new InvalidOperationException("Finish the current recording first.");
        string path = Recordings.Find(FolderOf(name), name);
        MovieInfo info;
        using (var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
            info = MovieInfo.Read(stream) ?? throw new InvalidOperationException("This recording is damaged and cannot be trimmed.");
        if (!double.IsFinite(from) || !double.IsFinite(to) || from < 0 || to > info.Seconds + 1 || to - from < .5) throw new ArgumentException("Choose a part of at least half a second.");
        if (Free(path) < new FileInfo(path).Length + 400_000_000) throw new InvalidOperationException("There is not enough free space for another copy.");
        var stop = new CancellationTokenSource();
        trimming = (name!, 0, stop);
        TellTape();
        var progress = new Progress<double>(percent =>
        {
            if (trimming is not { } now || now.Stop != stop || (int)percent == now.Percent) return;
            trimming = now with { Percent = (int)Math.Clamp(percent, 0, 100) };
            TellTape();
        });
        // Nearly the end means the end, so nothing is lost to rounding.
        _ = Finish(Task.Run(() => RecordingWork.Trim(path, TimeSpan.FromSeconds(from), to > info.Seconds - .05 ? TimeSpan.Zero : TimeSpan.FromSeconds(to), progress, stop.Token)));

        async Task Finish(Task<string> work)
        {
            trimWork = work;
            try
            {
                string saved = Path.GetFileName(await work);
                if (quitting || IsDisposed) return;
                Push("recorderDone", new { name = saved, trimmed = true });
                TellIfHidden("Shorter copy saved", saved, "recorder");
            }
            catch (OperationCanceledException) { }
            catch (Exception e)
            {
                Push("error", e is InvalidOperationException ? e.Message : "The recording could not be trimmed. The original is unchanged.");
                System.Diagnostics.Debug.WriteLine(e);
            }
            finally
            {
                trimming = null;
                stop.Dispose();
                TellTape();
                Push("recordings", null);
            }
        }
    }
    private Task? trimWork;

    // ---- Recording ----

    [DllImport("user32.dll")] private static extern nint MonitorFromPoint(Point point, uint missing);
    [DllImport("user32.dll")] private static extern bool IsWindow(nint window);

    private object TapeSources() => new
    {
        supported = ScreenPictures.Supported,
        screens = OpenWindows.Screens().Select(s => new { s.Id, s.Name, s.Primary, s.Bounds.Width, s.Bounds.Height }),
        windows = (verify && tapeWindows == OpenWindows.Read ? [] : tapeWindows()).Where(w => w.State != "min").Select(w => new { w.Id, w.Name, w.Title })
    };

    /// <summary>Checks can say here how much room there is.</summary>
    private Func<string, long>? freeSpace = null;
    private long Free(string folder)
    {
        if (freeSpace != null) return freeSpace(folder);
        try { return new DriveInfo(Path.GetPathRoot(Path.GetFullPath(folder))!).AvailableFreeSpace; }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException) { return long.MaxValue; } // a network folder does not tell
    }
    private static bool OldDrive(string folder)
    {
        try { return new DriveInfo(Path.GetPathRoot(Path.GetFullPath(folder))!).DriveFormat is "FAT32" or "FAT"; }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException) { return false; }
    }

    private (nint Display, Rectangle Bounds) Display(string id)
    {
        var screen = OpenWindows.Screens().FirstOrDefault(s => s.Id == id) ?? throw new InvalidOperationException("That screen is no longer connected.");
        var bounds = new Rectangle(screen.Bounds.X, screen.Bounds.Y, screen.Bounds.Width, screen.Bounds.Height);
        return (MonitorFromPoint(new(bounds.X + bounds.Width / 2, bounds.Y + bounds.Height / 2), 2), bounds);
    }

    /// <returns>False when the person changed their mind.</returns>
    private async Task<object?> StartTape(string what, string id)
    {
        if (what is not ("screen" or "window" or "area" or "voice")) throw new ArgumentException("Choose what to record.");
        if (tapePhase != "idle") throw new InvalidOperationException("Finish the current recording first.");
        if (trimming != null) throw new InvalidOperationException("Wait until the other recording is trimmed.");
        if (countdown != null || picking) throw new InvalidOperationException("Finish the current screenshot first.");
        var choices = RecorderChoices.Validate(store.Current.Recorder);
        bool voice = what == "voice";
        if (verify && (what is "screen" or "area" || what == "window" && tapeWindows == OpenWindows.Read)) throw new InvalidOperationException("Checks never record a screen.");
        if (!voice && !ScreenPictures.Supported) throw new InvalidOperationException("This version of Windows does not let apps record the screen.");
        string folder = voice ? VoiceFolder : VideoFolder;
        if (Recordings.Room(Free(folder), 0) == "stop") throw new InvalidOperationException("The disk is almost full. Free some space first.");
        bool shown = Visible && WindowState != FormWindowState.Minimized, folded = false, running = false;
        (tapePhase, tapeTitle, tapeVoice, tapeSound, tapeMic, tapeLow, tapeLocked, tapeWarned) = ("starting", voice ? "Voice memo" : "", voice, !voice && choices.Sound, voice || choices.Mic, false, false, false);
        TellTape();
        SystemEvents.PowerModeChanged += TapePower;
        SystemEvents.SessionSwitch += TapeSession;
        try
        {
            Func<ScreenPictures>? pictures = null;
            var place = Screen.FromPoint(MousePosition).Bounds;
            tapeAlive = null;
            switch (what)
            {
                case "screen":
                {
                    var (display, bounds) = Display(id);
                    (tapeTitle, place, pictures) = ("Whole screen", bounds, () => ScreenPictures.OfDisplay(display, null, choices.Pointer));
                    tapeAlive = () => OpenWindows.Screens().Any(s => s.Id == id);
                    break;
                }
                case "area":
                {
                    Rectangle spot = default;
                    using (await WhileHidden(async () => { var found = await ScreenPicker.PickSpot(); spot = found?.Spot ?? default; return found?.Picture; })) { }
                    if (spot.IsEmpty) return false;
                    var screen = OpenWindows.Screens().MaxBy(s => { var part = Rectangle.Intersect(spot, new(s.Bounds.X, s.Bounds.Y, s.Bounds.Width, s.Bounds.Height)); return part.Width * part.Height; })
                        ?? throw new InvalidOperationException("No screen is connected.");
                    var (display, bounds) = Display(screen.Id);
                    var area = Rectangle.Intersect(spot, bounds);
                    if ((long)area.Width * area.Height < (long)spot.Width * spot.Height * 9 / 10) throw new InvalidOperationException("Choose an area on one screen only.");
                    area.Offset(-bounds.X, -bounds.Y);
                    (tapeTitle, place, pictures) = ("Screen area", bounds, () => ScreenPictures.OfDisplay(display, area, choices.Pointer));
                    tapeAlive = () => OpenWindows.Screens().Any(s => s.Id == screen.Id);
                    break;
                }
                case "window":
                {
                    var window = (await Task.Run(tapeWindows)).FirstOrDefault(w => w.Id == id) ?? throw new InvalidOperationException("That window was closed.");
                    if (window.State == "min") throw new InvalidOperationException("That window is minimized. Open it first.");
                    nint handle = (nint)long.Parse(window.Id, System.Globalization.CultureInfo.InvariantCulture);
                    place = Screen.FromHandle(handle).Bounds;
                    (tapeTitle, pictures) = (window.Name, () => ScreenPictures.OfWindow(handle, choices.Pointer));
                    tapeAlive = () => IsWindow(handle);
                    break;
                }
            }
            TellTape();
            if (!voice)
            {
                if (shown) { Fold(true); folded = true; }
                panel?.Hide();
                if (!await CountTape()) return false;
            }

            string stem = $"{(voice ? "Voice memo" : "Recording")} {DateTime.Now:yyyy-MM-dd HH-mm-ss}";
            bool wantsSound = tapeSound, wantsMic = tapeMic;
            var begun = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            var made = await Task.Run(() =>
            {
                List<ISoundSource> sounds = [];
                if (wantsSound) sounds.Add(OpenSound(false));
                if (wantsMic) sounds.Add(OpenSound(true));
                return new Recording(pictures?.Invoke(), [.. sounds], folder, stem, choices.Fps, choices.Quality);
            });
            tape = made;
            // On other threads from start to end, so the file is finished even when this one has to wait for it.
            var run = taping = Task.Run(() => made.Run(() => begun.TrySetResult()));
            _ = FollowTape(made, run, voice);
            running = true;
            await Task.WhenAny(begun.Task, run);
            if (run.IsFaulted) await run;
            if (run.IsCanceled) return false; // stopped before anything was recorded
            if (tape != made) return true; // already over
            tapePhase = "recording";
            (tapeLook, tapeLevel) = (0, 0);
            tapeNotice = new RecordingNotice(Icon, place, verify, tapeMic, () => HoldTape(tape?.Paused == false), () => StopTape());
            tapeNotice.Set(TimeSpan.Zero, false, false);
            tapeNotice.Show();
            tapeTimer = new() { Interval = 100 };
            tapeTimer.Tick += (_, _) => Guard(TapeStep);
            tapeTimer.Start();
            if (made.Stopping) StopTape();
            else if (tapeLocked) { HoldTape(true); tapeLocked = true; } // locked while it was starting
            TellTape();
            folded = false; // stays out of the way until the person comes back
            return true;
        }
        finally
        {
            if (!running) { tapePhase = "idle"; SystemEvents.PowerModeChanged -= TapePower; SystemEvents.SessionSwitch -= TapeSession; TellTape(); }
            else if (tape is { } hidden && tapeTimer is not { Enabled: true }) hidden.Stop(); // never without a sign that something is recorded
            if (folded && !quitting && !IsDisposed) Reveal();
        }
    }

    private async Task<bool> CountTape()
    {
        var source = tapeCountdown = new();
        try
        {
            using var count = new CountdownNotice(3, Icon, source.Cancel, "Recording soon");
            if (verify) count.Location = new(-16000, -16000);
            count.Show();
            long end = Environment.TickCount64 + 3000;
            for (long left; (left = end - Environment.TickCount64) > 0;)
            {
                count.Show((int)Math.Ceiling(left / 1000d));
                await Task.Delay((int)Math.Min(100, left), source.Token);
            }
            count.Hide();
            await Task.Delay(80, source.Token);
            return !quitting;
        }
        catch (OperationCanceledException) { return false; }
        finally { tapeCountdown = null; source.Dispose(); }
    }

    private void TapeStep()
    {
        if (tape is not { } now) return;
        tapeNotice?.Set(now.Length, now.Paused, tapePhase == "saving");
        long time = Environment.TickCount64;
        float peak = now.Peak;
        int level = tapePhase == "recording" ? (int)Math.Round(Math.Sqrt(peak) * 100) : 0;
        if ((level != 0 || tapeLevel != 0) && VisibleDashboard && page == "recorder") Push("recorderLevel", level);
        tapeLevel = level;
        if (time < tapeLook || tapePhase is not ("recording" or "paused")) return;
        tapeLook = time + 2000;
        if (tapeAlive?.Invoke() == false) { EndTapeEarly("gone"); return; }
        if (now.Length > LongestTape) { EndTapeEarly("long"); return; }
        string folder = tapeVoice ? VoiceFolder : VideoFolder;
        if (now.Size > 4_000_000_000 && OldDrive(folder)) { EndTapeEarly("large"); return; } // such a drive cannot hold more in one file
        string room = Recordings.Room(Free(folder), now.Growth);
        if (room == "stop") { EndTapeEarly("full"); return; }
        if (room == "low" == tapeLow) return;
        tapeLow = !tapeLow;
        TellTape();
        if (tapeLow && !tapeWarned && !verify && !store.Current.Settings.Quiet) Balloon(7000, "The disk is getting full", "Deskori saves the recording before no space is left.", "recorder", ToolTipIcon.Warning);
        tapeWarned |= tapeLow; // once is enough when the free space goes up and down
    }

    private void HoldTape(bool pause)
    {
        if (tape == null || tapePhase is not ("recording" or "paused") || tape.Stopping) throw new InvalidOperationException("Nothing is being recorded.");
        if (pause) tape.Pause(); else tape.Resume();
        tapeLocked = false;
        tapePhase = pause ? "paused" : "recording";
        tapeNotice?.Set(tape.Length, pause, false);
        TellTape();
    }

    private async void StopTape() { try { await StopTape(null); } catch (Exception e) { System.Diagnostics.Debug.WriteLine(e); } } // reported once by FollowTape
    private void EndTapeEarly(string reason) { tape?.Stop(reason); tapePhase = "saving"; TellTape(); }

    /// <param name="title">A name the person typed for it.</param>
    /// <returns>The file name, or null when it could not be saved. That is reported on its own.</returns>
    private async Task<string?> StopTape(string? reason, string title = "")
    {
        if (tape == null && tapePhase == "starting") { tapeCountdown?.Cancel(); return null; }
        if (tape == null || taping == null || tapePhase == "saving") throw new InvalidOperationException("Nothing is being recorded.");
        if (title.Length > 0) title = Recordings.Clean(title); // a name that cannot be used is refused while there is still time to change it
        if (title.Length > 0) tapeWish = title;
        tape.Stop(reason);
        tapePhase = "saving";
        tapeNotice?.Set(tape.Length, false, true);
        TellTape();
        return await tapeSaved!.Task;
    }
    private string tapeWish = "";
    private TaskCompletionSource<string?>? tapeSaved;

    /// <summary>Waits for the end, however it comes, and cleans up.</summary>
    private async Task FollowTape(Recording now, Task<string> run, bool voice)
    {
        var saved = tapeSaved = new(TaskCreationOptions.RunContinuationsAsynchronously);
        tapeWish = "";
        string? name = null;
        Exception? problem = null;
        try { name = Path.GetFileName(await run); }
        catch (Exception e) { problem = e; }
        bool begun = tapePhase != "starting"; // otherwise the page is told by its own question
        SystemEvents.PowerModeChanged -= TapePower;
        SystemEvents.SessionSwitch -= TapeSession;
        tapeTimer?.Dispose();
        tapeTimer = null;
        tapeNotice?.Dispose();
        tapeNotice = null;
        if (tape == now) { tape = null; taping = null; tapeAlive = null; tapePhase = "idle"; tapeLocked = false; }
        if (name != null && tapeWish.Length > 0)
            try { name = Recordings.Rename(voice ? VoiceFolder : VideoFolder, name, tapeWish); }
            catch (ArgumentException) { } // half a name, typed when the recording ended by itself
            catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidOperationException)
            {
                // The name is taken, so it keeps the one with the date.
                Push("error", $"Saved as “{name}”, because the other name is already in use.");
            }
        if (!quitting && !IsDisposed)
        {
            TellTape();
            Push("recordings", null);
            if (name != null)
            {
                Push("recorderDone", new { name, trimmed = false });
                string? why = now.Reason switch
                {
                    "gone" => "What was being recorded is gone, so the recording ended there. It is saved.",
                    "full" => "The disk is almost full, so the recording ended early. It is saved.",
                    "large" => "This drive cannot hold a larger file, so the recording ended early. It is saved.",
                    "long" => "The recording reached 10 hours and ended there. It is saved.",
                    "broken" => "The picture or sound stopped coming, so the recording ended there. It is saved up to that moment.",
                    "sleep" => "The PC went to sleep, so the recording ended there. It is saved.",
                    _ => null
                };
                if (why == null) TellIfHidden(voice ? "Voice memo saved" : "Recording saved", name, "recorder");
                else { Keep(store.Current.Notify("system", "Recording ended early", why, DateTimeOffset.Now)); Announce(store.Current.Alerts[0]); }
            }
            else if (begun && problem is not (null or OperationCanceledException))
            {
                Keep(store.Current.Notify("system", "Recording could not be saved", problem.Message, DateTimeOffset.Now));
                Announce(store.Current.Alerts[0]);
                Report(problem);
            }
        }
        saved.TrySetResult(name);
    }

    private void TapePower(object? sender, PowerModeChangedEventArgs e)
    {
        if (e.Mode != PowerModes.Suspend) return;
        tapeCountdown?.Cancel(); // or it would begin by surprise after waking up
        if (tape == null) return;
        EndTapeEarly("sleep");
        try { taping?.Wait(1800); } catch (AggregateException) { } // Windows only waits two seconds. If that is too short, it goes on after waking up.
    }

    private void TapeSession(object? sender, SessionSwitchEventArgs e)
    {
        // The lock screen cannot be recorded, so a video waits. A voice memo goes on.
        if (tapeVoice || tape is { Stopping: true }) return;
        bool away = e.Reason is SessionSwitchReason.SessionLock or SessionSwitchReason.ConsoleDisconnect, back = e.Reason is SessionSwitchReason.SessionUnlock or SessionSwitchReason.ConsoleConnect;
        if (tapePhase == "starting" && (away || back)) { tapeLocked = away; if (away) tapeCountdown?.Cancel(); }
        else if (away && tapePhase == "recording") { HoldTape(true); tapeLocked = true; TellTape(); }
        else if (back && tapeLocked && tapePhase == "paused") HoldTape(false);
    }

    /// <summary>Quitting waits until the file is complete. True when closing goes on later by itself.</summary>
    private bool HoldForTape(FormClosingEventArgs e)
    {
        tapeCountdown?.Cancel();
        trimming?.Stop.Cancel();
        if (tape is not { } now || taping is not { } run || tapeGivenUp) return false;
        now.Stop();
        if (e.CloseReason is CloseReason.WindowsShutDown or CloseReason.TaskManagerClosing)
        {
            try { run.Wait(4000); } catch (AggregateException) { }
            return false;
        }
        e.Cancel = true;
        tapePhase = "saving";
        tapeNotice?.Set(now.Length, false, true);
        TellTape();
        _ = Later();
        return true;
        async Task Later()
        {
            // A driver that never answers must not keep the app open for ever.
            try { await run.WaitAsync(TimeSpan.FromSeconds(60)); } catch (Exception error) { System.Diagnostics.Debug.WriteLine(error); }
            tapeGivenUp = !run.IsCompleted;
            if (!IsDisposed) BeginInvoke(afterTape ?? Quit);
        }
    }

    private bool tapeGivenUp;

    private void EndTape()
    {
        try { trimWork?.Wait(2000); } catch (AggregateException) { } // it only removes its own incomplete copy
        tapeTimer?.Dispose();
        tapeNotice?.Dispose();
        tapeNotice = null;
    }
}
