#if DEBUG
using System.Diagnostics;
using System.Text.Json;
using Microsoft.Win32;
using Deskori.Core;
using Deskori.Windows;

namespace Deskori;

internal sealed partial class MainWindow
{
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
    private WeakReference Track() => new(tape);

    /// <summary>
    /// Drives the Recorder page in the real app. It only ever records a window made here, which stays off every screen,
    /// and a tone made here. No display, no other window, no microphone and no sound of the PC.
    /// </summary>
    private async Task VerifyRecorder(Checker t)
    {
        string output = Environment.GetEnvironmentVariable("DESKORI_CHECKS") ?? directory;
        foreach (var folder in new[] { VideoFolder, VoiceFolder })
        {
            t.Check(folder.StartsWith(directory, StringComparison.OrdinalIgnoreCase), "recordings use a test folder");
            if (Directory.Exists(folder)) Directory.Delete(folder, true);
        }
        async Task Refused(string command, object data, string what)
        {
            try { await t.Api(command, data); } catch (Exception e) when (e is InvalidOperationException or ArgumentException) { t.Check(true, what); return; }
            t.Check(false, what);
        }
        async Task Phase(string phase)
        {
            for (int i = 0; i < 200 && tapePhase != phase; i++) await Task.Delay(50);
            t.Check(tapePhase == phase, "the recorder is " + phase);
        }
        async Task Press(string text) => await t.Js($"[...document.querySelectorAll('.recorderPage button')].find(b=>b.textContent==={JsonSerializer.Serialize(text)}).click()");
        string Newest(string folder) => new DirectoryInfo(folder).GetFiles().OrderByDescending(f => f.CreationTimeUtc).First().FullName;
        MovieInfo Info(string path) { using var stream = File.OpenRead(path); return MovieInfo.Read(stream) ?? throw new Exception("The recording is not complete."); }

        await Refused("recorder.start", new { what = "screen", id = "any" }, "checks cannot record a display");
        await Refused("recorder.start", new { what = "area", id = "" }, "checks cannot record an area");
        await Refused("recorder.start", new { what = "window", id = "1" }, "checks cannot record another window");
        await Refused("recorder.start", new { what = "voice", id = "" }, "checks cannot use the microphone");
        t.Check(!store.Current.Recorder.Mic, "the microphone is off at first");

        using var probe = new ProbeWindow(640, 360);
        probe.Show();
        string id = probe.Handle.ToString(System.Globalization.CultureInfo.InvariantCulture);
        tapeWindows = () => [new(id, "", "Check window", "Check window", "", "", "normal", false, false, new(-16000, -16000, 640, 360))];
        openSound = _ => new ProbeTone(probe);
        Commit(store.Current with { Recorder = new(30, "normal", false, true, false) });

        // Start with the page, pause, go on, and stop.
        await t.Open("recorder");
        await t.WaitFor("document.querySelector('.tapeNew .segments')");
        await t.Js("[...document.querySelectorAll('.tapeNew .segments button')].find(b=>b.textContent==='Window').click()");
        await t.WaitFor("document.querySelector('.tapePick select option[value=\"" + id + "\"]')");
        await t.Js("(s=>{s.value='" + id + "';s.dispatchEvent(new Event('change',{bubbles:true}))})(document.querySelector('.tapePick select'))");
        await t.Capture("recorder-new");
        await Press("Start recording");
        await Phase("recording");
        var notice = Application.OpenForms.OfType<RecordingNotice>().Single();
        t.Check(notice.LeftOut && notice.Left == -16000, "the small window is left out of recordings");
        t.Check(Directory.GetFiles(VideoFolder).Single().EndsWith(Recordings.Unfinished, StringComparison.Ordinal), "an unfinished file does not look like a finished one");
        Fold(false); // in checks the page has to stay readable
        await Task.Delay(2600);
        await t.Capture("recorder-now");
        using (var picture = new Bitmap(notice.Width, notice.Height)) { notice.DrawToBitmap(picture, new(Point.Empty, notice.Size)); picture.Save(Path.Combine(output, "recording-notice.png")); }
        var length = tape!.Length;
        await Press("Pause");
        await Phase("paused");
        var held = tape!.Length;
        await Task.Delay(1200);
        t.Check(tape!.Length == held && held > length, "a pause stops the clock");
        await Press("Continue");
        await Phase("recording");
        await Task.Delay(1700);
        await Press("Stop and save");
        await Phase("idle");
        string movie = Newest(VideoFolder);
        var info = Info(movie);
        t.Check(movie.EndsWith(".mp4", StringComparison.Ordinal) && Directory.GetFiles(VideoFolder).Length == 1, "the finished file has its real name");
        t.Check(info is { Width: 640, Height: 360 } && Math.Abs(info.Picture - info.Sound) < .1 && info.Seconds > 4 && info.Seconds < held.TotalSeconds + 2.6, $"size and length are right, without the pause ({info.Seconds:0.00} s)");
        await Task.Run(() =>
        {
            var pictures = RecordingProbe.Pictures(movie);
            var tones = RecordingProbe.Tones(movie);
            t.Check(pictures[3].First is { R: > 200, G: < 60, B: < 60 } && pictures[3].Last is { B: > 200, R: < 60, G: < 60 }, "the picture is the right way up, with the right colors");
            double middle = held.TotalSeconds;
            var flips = pictures.Zip(pictures.Skip(1)).Where(p => p.First.Middle.R > 128 != p.Second.Middle.R > 128).Select(p => (p.Second.Time, On: p.Second.Middle.R > 128)).Where(f => Math.Abs(f.Time - middle) > .3 && f.Time > .3).ToArray();
            double worst = flips.Max(f => tones.Where(s => s.On == f.On).Select(s => Math.Abs(s.Time - f.Time)).DefaultIfEmpty(9).Min());
            t.Check(flips.Length >= 6 && worst < .12, $"picture and sound change together, {flips.Length} times, at most {worst * 1000:0} ms apart, also after silence and a pause");
        });

        // The list, the small picture and the player.
        await t.WaitFor("document.querySelector('.tapeCard .tapeFrame img')?.naturalWidth>0");
        t.Check(true, "the video is listed with a picture");
        string name = Path.GetFileName(movie);
        var whole = await RecordingPart("file/" + Uri.EscapeDataString(name), "bytes=100-199");
        t.Check(whole is { From: 100, Data.Length: 100 } && whole.Total == new FileInfo(movie).Length && whole.Data.SequenceEqual(File.ReadAllBytes(movie)[100..200]), "a player gets just the part it asks for");
        File.Copy(movie, Path.Combine(directory, "outside.mp4"), true);
        foreach (var trick in new[] { "file/..%5Coutside.mp4", "file/..%2Foutside.mp4", "file/" + Uri.EscapeDataString(Path.Combine(directory, "outside.mp4")), "file/data.json", "thumb/..%5Coutside.mp4", "else/" + Uri.EscapeDataString(name) })
        {
            t.Check(await RecordingPart(trick, null) == null, "nothing outside the folder: " + trick[..Math.Min(24, trick.Length)]);
            await t.Js($"window.probe='';(v=>{{v.onloadedmetadata=()=>window.probe='open';v.onerror=()=>window.probe='closed';v.src={JsonSerializer.Serialize("/recordings/" + trick)}}})(document.createElement('video'))");
            await t.WaitFor("window.probe");
            t.Check(await t.Js("window.probe") == "\"closed\"", "also not through the page");
        }
        await t.Js("document.querySelector('.tapeFrame').click()");
        await t.WaitFor("document.querySelector('.tapePlayer video')?.readyState>=1");
        await t.Js("(v=>{v.muted=true;v.currentTime=3.1})(document.querySelector('.tapePlayer video'))");
        await t.WaitFor("(v=>v.readyState>=2&&!v.seeking&&Math.abs(v.currentTime-3.1)<.1)(document.querySelector('.tapePlayer video'))");
        t.Check(true, "the player can jump to a moment");
        await t.Js("(v=>{v.currentTime=0;v.play()})(document.querySelector('.tapePlayer video'))");
        await t.WaitFor("(v=>v.currentTime>.5||v.error)(document.querySelector('.tapePlayer video'))");
        t.Check(await t.Js("document.querySelector('.tapePlayer video').error===null") == "true", "the video plays in the page");
        await t.Js("document.querySelector('.tapePlayer video').pause()");
        await t.Capture("recorder-player");
        await t.Js("[...document.querySelectorAll('dialog button')].find(b=>b.ariaLabel==='Close dialog').click()");

        // Rename, copy, trim.
        t.Check((string?)await t.Api("recorder.rename", new { name, title = "Check: one" }) == "Check one.mp4", "rename, with a name that Windows allows");
        File.Copy(movie = Path.Combine(VideoFolder, "Check one.mp4"), Path.Combine(VideoFolder, "Other.mp4"));
        await Refused("recorder.rename", new { name = "Check one.mp4", title = "other" }, "a rename never replaces another file");
        await Refused("recorder.rename", new { name = "..\\outside.mp4", title = "x" }, "only recordings can be renamed");
        await t.Api("recorder.copy", new { name = "Check one.mp4" });
        t.Check(checkedFile == movie, "copy as a file");
        var before = File.ReadAllBytes(movie);
        await Refused("recorder.trim", new { name = "Check one.mp4", from = 3d, to = 3.1 }, "a trimmed part has a sensible length");
        await t.Api("recorder.trim", new { name = "Check one.mp4", from = 1.25, to = 3d });
        t.Check(trimming != null, "trimming goes on in the background");
        await Refused("recorder.rename", new { name = "Check one.mp4", title = "x" }, "no rename while trimming");
        for (int i = 0; i < 300 && trimming != null; i++) await Task.Delay(50);
        string shorter = Path.Combine(VideoFolder, "Check one trimmed.mp4");
        var cut = Info(shorter);
        t.Check(cut.Seconds is > 1.65 and < 1.9 && cut is { Width: 640, Height: 360 } && File.ReadAllBytes(movie).SequenceEqual(before), $"trim saves a new file and keeps the original ({cut.Seconds:0.00} s)");
        await Task.Run(() =>
        {
            double Flip(string path, double after) => RecordingProbe.Tones(path).First(s => s.On && s.Time > after).Time;
            double there = Flip(movie, 1.3), here = Flip(shorter, .05);
            t.Check(Math.Abs(there - 1.25 - here) < .1, "the trimmed copy starts at the chosen moment");
            var pictures = RecordingProbe.Pictures(shorter);
            double shown = pictures.Zip(pictures.Skip(1)).First(p => p.First.Middle.R < 128 && p.Second.Middle.R > 128 && p.Second.Time > .05).Second.Time;
            t.Check(Math.Abs(shown - here) < .15, $"its picture and sound still belong together ({Math.Abs(shown - here) * 1000:0} ms)");
        });

        // A voice memo with a name, from the tone made here.
        await t.WaitFor("document.querySelector('.tapeRecord')");
        await t.Api("recorder.start", new { what = "voice", id = "" });
        await Phase("recording");
        await t.WaitFor("document.querySelector('.tapeName input')");
        await Task.Delay(2300);
        t.Check((string?)await t.Api("recorder.stop", new { title = "Check memo" }) == "Check memo.m4a", "a voice memo gets its name");
        await Phase("idle");
        var memo = Info(Path.Combine(VoiceFolder, "Check memo.m4a"));
        t.Check(memo is { Picture: 0, Sound: > 2 and < 4 }, $"the memo has sound only ({memo.Sound:0.00} s)");
        var wave = await TapeWave(Path.Combine(VoiceFolder, "Check memo.m4a"));
        t.Check(wave.Length == 64 && wave.Max() > 50 && wave.Min() < 5, "its waveform shows tone and silence");
        await t.WaitFor("document.querySelector('.tapeMemoRow audio')");
        await t.Js("(a=>{a.muted=true;document.querySelector('.tapeToggle').click()})(document.querySelector('.tapeMemoRow audio'))");
        await t.WaitFor("document.querySelector('.tapeMemoRow audio').currentTime>.4");
        t.Check(true, "the memo plays in the page");
        await t.Js("document.querySelector('.tapeToggle').click()");
        await t.Capture("recorder");

        // Endings nobody asked for. Each one leaves a complete file.
        async Task<string> Start()
        {
            await t.Api("recorder.start", new { what = "window", id });
            await Phase("recording");
            Fold(false);
            await Task.Delay(700);
            return "";
        }
        async Task Ended(string what)
        {
            await Phase("idle");
            var file = Info(Newest(VideoFolder));
            t.Check(file.Picture > .5 && !Directory.EnumerateFiles(VideoFolder, "*" + Recordings.Unfinished).Any(), what);
        }
        await Start();
        TapeSession(this, new(SessionSwitchReason.SessionLock));
        t.Check(tapePhase == "paused" && tapeLocked && tape!.Paused, "a locked PC pauses the video");
        TapeSession(this, new(SessionSwitchReason.SessionUnlock));
        t.Check(tapePhase == "recording" && !tape!.Paused, "and it goes on after unlocking");
        await Task.Delay(300);
        TapePower(this, new(PowerModes.Suspend));
        await Ended("going to sleep saves the recording");
        t.Check(store.Current.Alerts[0].Title == "Recording ended early", "and the person is told");
        await Start();
        tapeAlive = () => false; // like a display that was unplugged
        await Ended("a display that is gone ends the recording and saves it");
        await Start();
        var closing = new FormClosingEventArgs(CloseReason.WindowsShutDown, false);
        var clock = Stopwatch.StartNew();
        t.Check(!HoldForTape(closing) && !closing.Cancel && taping!.IsCompletedSuccessfully, $"Windows shutting down finishes the file first ({clock.ElapsedMilliseconds} ms)");
        await Ended("and the file is complete");
        await Start();
        bool left = false;
        afterTape = () => left = true;
        closing = new(CloseReason.UserClosing, false);
        t.Check(HoldForTape(closing) && closing.Cancel && !left, "quitting waits for the recording");
        for (int i = 0; i < 100 && !left; i++) await Task.Delay(50);
        afterTape = null;
        t.Check(left, "and goes on afterwards");
        await Ended("with a complete file");
        // Windows holds on to its own parts of a recording, which once kept all of it in memory until the app ended.
        await Start();
        var kept = Track();
        TapePower(this, new(PowerModes.Suspend));
        await Ended("one more recording");
        for (int i = 0; i < 20 && kept.IsAlive; i++) { await Task.Delay(100); GC.Collect(); GC.WaitForPendingFinalizers(); }
        t.Check(!kept.IsAlive, "a finished recording leaves the memory");

        // The graphics card was reset: everything up to there is kept.
        await Start();
        var pictures = (ScreenPictures)typeof(Recording).GetField("pictures", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!.GetValue(tape)!;
        typeof(ScreenPictures).GetProperty("Error")!.GetSetMethod(true)!.Invoke(pictures, [new InvalidOperationException("The graphics card was reset.")]);
        await Ended("a graphics card that was reset ends the recording and saves it");
        t.Check(store.Current.Alerts[0].Body.Contains("saved up to that moment"), "and the person is told that too");

        // The disk fills up. The free space is only made up here.
        freeSpace = _ => 1_000_000_000;
        await Start();
        for (int i = 0; i < 60 && !tapeLow; i++) await Task.Delay(50);
        t.Check(tapeLow && tapePhase == "recording", "little free space is said while it goes on");
        freeSpace = _ => 300_000_000;
        await Ended("a disk that is almost full ends the recording and saves it");
        await Refused("recorder.start", new { what = "window", id }, "and no other one starts");
        freeSpace = null;

        // Stopping before it began, in every way.
        int files = Directory.GetFiles(VideoFolder).Length;
        async Task Never(string what, Action act)
        {
            var start = t.Api("recorder.start", new { what = "window", id });
            for (int i = 0; i < 400 && tapeCountdown == null; i++) await Task.Delay(10);
            await Refused("recorder.start", new { what = "voice", id = "" }, "only one at a time");
            act();
            t.Check(await start.WaitAsync(TimeSpan.FromSeconds(10)) is false && tapePhase == "idle" && tape == null && tapeNotice == null && Directory.GetFiles(VideoFolder).Length == files, what);
            Fold(false);
        }
        await Never("the shortcut stops the countdown", () => OnHotkey(1286));
        await Never("locking the PC stops the countdown", () => TapeSession(this, new(SessionSwitchReason.SessionLock)));
        await Never("going to sleep stops the countdown", () => TapePower(this, new(PowerModes.Suspend)));

        // A name that was typed counts when the shortcut ends the memo.
        await t.Api("recorder.start", new { what = "voice", id = "" });
        await Phase("recording");
        t.Check(tapeNotice!.Controls.OfType<Label>().Any(l => l.AccessibleName == "The microphone is recorded"), "the small window shows that the microphone is recorded");
        using (var picture = new Bitmap(tapeNotice.Width, tapeNotice.Height)) { tapeNotice.DrawToBitmap(picture, new(Point.Empty, tapeNotice.Size)); picture.Save(Path.Combine(output, "recording-notice-microphone.png")); }
        await t.Api("recorder.name", new { title = "Typed name" });
        await Task.Delay(500);
        OnHotkey(1286);
        await Phase("idle");
        t.Check(File.Exists(Path.Combine(VoiceFolder, "Typed name.m4a")), "a typed name is kept when the shortcut ends the memo");

        await t.Api("recorder.choices", new { mic = true });
        await t.Api("recorder.choices", new { mic = false });
        await t.Api("recorder.choices", new { fps = 60 });
        t.Check(store.Current.Recorder is { Mic: false, Fps: 60, Sound: true }, "another option never switches the microphone back on");
        await t.Api("recorder.choices", new { fps = 30 });

        // Stepping away during a recording is normal, so that rule does not end it. The screen being lit by it does not count as someone watching.
        await Start();
        await Run(new Rule(Workspace.Id(), "Check away", true, "away", "10", "sleep"), "");
        t.Check(bedtime == null && awayTimer == null, "a rule for stepping away does not end a recording");
        t.Check(Recording.Lit && !FrontApps.Held(), "a lit screen during a recording is not screen time");
        probe.Close();
        await Ended("a closed window ends the recording and saves it");
        await Refused("recorder.stop", new { }, "nothing is left running");

        // A crash leaves a file that is only offered for removal.
        File.WriteAllText(Path.Combine(VideoFolder, "Recording 2026-01-02 03-04-05.mp4" + Recordings.Unfinished), "cut off");
        Push("recordings", null);
        await t.WaitFor("[...document.querySelectorAll('.tapeBusy')].some(e=>e.textContent.includes('cut off'))");
        t.Check(!(await t.Js("document.querySelector('.tapeGrid').textContent")).Contains("unfinished"), "an incomplete file is not shown as a recording");
        (tapeWindows, openSound) = (OpenWindows.Read, null);
        Commit(store.Current with { Recorder = new(), Alerts = [] });
    }
}
#endif
