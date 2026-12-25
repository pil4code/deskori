using Deskori.Core;

static class RecorderChecks
{
    public static void Run(Action<bool, string> check, Action<Action, string> reject)
    {
        // Choices and names.
        check(new RecorderChoices() is { Mic: false, Fps: 30 }, "the microphone is off until it is switched on");
        foreach (var bad in new RecorderChoices?[] { null, new(Fps: 25), new(Quality: "huge"), new(Quality: null!) }) reject(() => RecorderChoices.Validate(bad), "only listed recording options");
        foreach (var name in new[] { null, "", "a", "a.mp3", @"..\a.mp4", "../a.mp4", @"C:\a.mp4", "C:a.mp4", "a.mp4:x", "a.mp4.unfinished", "NUL.mp4", "a.mp4 ", "a\0.m4a", @"\\server\a.m4a" })
            check(!Recordings.Safe(name), "refuse the recording name " + name?.Replace('\0', '0'));
        foreach (var name in new[] { "a.mp4", "Überblick №1.M4A", "a..b.mp4" }) check(Recordings.Safe(name), "accept the recording name " + name);
        check(Recordings.Clean("  Team: week/3?  ") == "Team week 3" && Recordings.Clean("a. . ") == "a" && Recordings.Clean(new string('x', 400)).Length == 120, "a typed name becomes a file name");
        check(Recordings.Clean(new string('x', 119) + "😀😀") == new string('x', 119), "a long name is never cut inside a character");
        foreach (var name in new[] { null, "", "  ", "...", "???", "CON", "lpt1" }) reject(() => Recordings.Clean(name), "no name from " + name);

        string root = Path.Combine(Path.GetTempPath(), "deskori-recorder-" + Guid.NewGuid().ToString("N")), folder = Path.Combine(root, "in");
        check(Recordings.List(folder, ".mp4").Length == 0 && Recordings.Leftovers(folder).Length == 0, "no recordings folder yet");
        try
        {
            string Make(string stem, string text)
            {
                var (file, final) = Recordings.Begin(folder, stem, ".mp4");
                using (file) file.Write(System.Text.Encoding.UTF8.GetBytes(text));
                check(!File.Exists(final) && Recordings.Leftovers(folder).Length == 1 && Recordings.List(folder, ".mp4").All(f => f.Name != Path.GetFileName(final)), "an unfinished file is not a recording");
                return Recordings.Finish(final);
            }
            check(Path.GetFileName(Make("one", "1")) == "one.mp4" && Path.GetFileName(Make("one", "2")) == "one 2.mp4" && File.ReadAllText(Path.Combine(folder, "one.mp4")) == "1", "a new recording never replaces one");
            var (late, wanted) = Recordings.Begin(folder, "late", ".mp4");
            late.Dispose();
            File.WriteAllText(wanted, "someone else");
            check(Path.GetFileName(Recordings.Finish(wanted)) == "late (2).mp4" && File.ReadAllText(wanted) == "someone else", "also when the name was taken meanwhile");
            // A complete file that only kept its unfinished name, and one that was really cut off.
            string saved = Path.Combine(root, "saved");
            Directory.CreateDirectory(saved);
            byte[] index = [0, 0, 0, 116, .. "moov"u8, 0, 0, 0, 108, .. "mvhd"u8, .. new byte[12], 0, 0, 3, 232, 0, 0, 7, 208, .. new byte[80]];
            check(MovieInfo.Read(new MemoryStream(index)) is { Seconds: 2 }, "the sample has an index");
            File.WriteAllBytes(Path.Combine(saved, "whole.mp4" + Recordings.Unfinished), index);
            File.WriteAllBytes(Path.Combine(saved, "whole.mp4"), [1]);
            File.WriteAllText(Path.Combine(saved, "cut.mp4" + Recordings.Unfinished), "cut off");
            File.WriteAllBytes(Path.Combine(saved, "busy.mp4" + Recordings.Unfinished), index);
            using (new FileStream(Path.Combine(saved, "busy.mp4" + Recordings.Unfinished), FileMode.Open, FileAccess.ReadWrite, FileShare.Read)) Recordings.Rescue(saved);
            check(File.ReadAllBytes(Path.Combine(saved, "whole (2).mp4")).SequenceEqual(index) && new FileInfo(Path.Combine(saved, "whole.mp4")).Length == 1, "a complete recording gets its name back and replaces nothing");
            check(Recordings.Leftovers(saved).Length == 2 && File.Exists(Path.Combine(saved, "cut.mp4" + Recordings.Unfinished)), "a file that is cut off or still being written is left alone");
            var (scanned, slow) = Recordings.Begin(saved, "slow", ".mp4");
            scanned.Dispose();
            var scanner = new FileStream(slow + Recordings.Unfinished, FileMode.Open, FileAccess.Read, FileShare.Read);
            _ = Task.Delay(400).ContinueWith(_ => scanner.Dispose());
            check(Recordings.Finish(slow) == slow && File.Exists(slow), "a virus scanner that looks at the new file does not lose it");
            check(Tidy.Look(saved, false, default) is { Left.Unfinished: >= 2, Files: var loose } && loose.All(f => !f.Path.EndsWith(Recordings.Unfinished, StringComparison.Ordinal)), "Tidy up leaves unfinished recordings alone");
            File.WriteAllText(Path.Combine(folder, "note.m4a"), "x");
            File.WriteAllText(Path.Combine(folder, "note.txt"), "x");
            File.WriteAllText(Path.Combine(root, "secret.mp4"), "x");
            check(Recordings.List(folder, ".mp4").Length == 4 && Recordings.List(folder, ".m4a").Single().Name == "note.m4a", "each folder lists its own kind");
            reject(() => Recordings.Find(folder, @"..\secret.mp4"), "never leave the folder");
            reject(() => Recordings.Find(folder, "gone.mp4"), "a missing recording is explained");
            reject(() => Recordings.Rename(folder, "one.mp4", "ONE 2"), "a rename never replaces another recording");
            check(Recordings.Rename(folder, "one.mp4", "One") == "One.mp4" && Recordings.Rename(folder, "One.mp4", "Garden") == "Garden.mp4" && File.Exists(Path.Combine(folder, "Garden.mp4")), "rename, also only the capitals");
        }
        finally { if (Directory.Exists(root)) Directory.Delete(root, true); }

        // Sizes, disk room and parts of a file.
        check(Recordings.Fit(801, 601) == (800, 600) && Recordings.Fit(10, 10) == (192, 128) && Recordings.Fit(5120, 1440) is { Width: 4096, Height: 1152 } && Recordings.Fit(2160, 5000) is { Height: 2304, Width: var narrow } && narrow % 2 == 0, "every size fits the encoder");
        check(Recordings.Rate(1920, 1080, 30, "normal") is > 7_000_000 and < 9_000_000 && Recordings.Rate(192, 128, 30, "small") == 1_000_000 && Recordings.Rate(4096, 2304, 60, "high") <= 80_000_000, "bit rates stay sensible");
        check(Recordings.Room(100_000_000, 0) == "stop" && Recordings.Room(1_000_000_000, 1e6) == "low" && Recordings.Room(50_000_000_000, 1e6) == "ok" && Recordings.Room(5_000_000_000, 10e6) == "low" && Recordings.Room(250_000_000, 10e6) == "stop", "a recording ends before the disk is full");
        check(Recordings.Part(null, 1000, 300) == (0, 300) && Recordings.Part("bytes=100-", 1000, 300) == (100, 300) && Recordings.Part("bytes=0-0", 1000, 300) == (0, 1) && Recordings.Part("bytes=-50", 1000, 300) == (950, 50)
            && Recordings.Part("bytes=990-5000", 1000, 300) == (990, 10) && Recordings.Part("bytes=5000000000-", 6_000_000_000, 300) == (5_000_000_000, 300), "a player gets the part it asks for");
        foreach (var bad in new[] { "bytes=1000-", "bytes=5-2", "bytes=-0", "bytes=a-b", "bytes=1-2,4-5", "items=0-1", "bytes=", "bytes=--5", "bytes=99999999999999999999-" }) check(Recordings.Part(bad, 1000, 300) == null, "refuse the range " + bad);
        check(Recordings.Part(null, 0, 300) == null, "an empty file has no parts");

        // The clock stands still during a pause.
        const long Second = 10_000_000;
        var clock = new RecordingClock();
        check(clock.At(5 * Second) == 0 && !clock.Running, "nothing before the start");
        clock.Run(10 * Second);
        clock.Run(11 * Second);
        clock.Hold(12 * Second);
        clock.Hold(13 * Second);
        check(clock.At(9 * Second) == 0 && clock.At(11 * Second) == Second && clock.At(15 * Second) == 2 * Second && !clock.Running, "a pause does not count");
        clock.Run(20 * Second);
        check(clock.At(21 * Second) == 3 * Second && clock.At(12 * Second + 5) == 2 * Second && clock.At(11 * Second) == Second, "time goes on after a pause, and earlier moments stay right");
        check(clock.Cut(9 * Second, 480, 48000).Keep == 0 && clock.Cut(15 * Second, 480, 48000).Keep == 0, "sound from before the start or during a pause is left out");
        check(clock.Cut(10 * Second - 50_000, 480, 48000) == (240, 240, 0) && clock.Cut(12 * Second - 50_000, 480, 48000) == (0, 240, 95760) && clock.Cut(21 * Second, 480, 48000) == (0, 480, 144000), "sound at the edges is cut exactly");

        // Sound stays at its moment, whatever a device does.
        static float[] Tone(int frames, float value) => [.. Enumerable.Repeat(value, frames * 2)];
        var track = new SoundTrack(1000);
        track.Add(100, Tone(50, .5f));
        track.Add(500, Tone(50, .25f)); // silence in between was never sent
        var mix = new float[1200];
        track.Mix(0, mix);
        check(mix[198] == 0 && mix[200] == .5f && mix[298] == .5f && mix[300] == 0 && mix[998] == 0 && mix[1000] == .25f && mix[1098] == .25f && mix[1100] == 0, "sound after silence is not early");
        check(track.Peak == .5f && track.Peak == 0, "the level is the loudest moment since the last look");
        var drift = new SoundTrack(1000);
        for (int i = 0; i < 3000; i++) drift.Add((long)(i * 10 * 1.001), Tone(10, i == 2990 ? 1 : .1f)); // a clock that runs a thousandth slow
        var tail = new float[2000];
        drift.Mix(29_100, tail);
        int loud = Array.FindIndex(tail, v => v == 1) / 2 + 29_100;
        check(Math.Abs(loud - 29_929) <= 41, "a device clock that runs a little wrong is put right");
        var early = new SoundTrack(1000);
        early.Add(0, Tone(200, .1f));
        early.Add(50, Tone(200, .2f));
        var twice = new float[600];
        early.Mix(0, twice);
        check(twice[398] == .1f && twice[400] == .2f && twice[498] == .2f && twice[500] == 0, "sound sent twice is not heard twice");
        track.Add(600, [float.NaN, float.PositiveInfinity]);
        var odd = new float[2];
        track.Mix(600, odd);
        check(odd[0] == 0 && odd[1] == 0, "broken samples become silence");
        check(SoundTrack.Pack([2f, -2f, 0f]).SequenceEqual(new byte[] { 0xFF, 0x7F, 0x01, 0x80, 0, 0 }), "two loud sources do not wrap around");

        foreach (var data in new[] { Array.Empty<byte>(), "not a video"u8.ToArray(), new byte[5000], [0, 0, 0, 8, .. "moov"u8], [0, 0, 0, 0, .. "moov"u8], [0xFF, 0xFF, 0xFF, 0xFF, .. "moov"u8, .. new byte[40]], [0, 0, 0, 1, .. "mdat"u8, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF] })
            check(MovieInfo.Read(new MemoryStream(data)) == null, "a damaged video is recognized");
    }
}
