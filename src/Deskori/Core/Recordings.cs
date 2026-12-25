using System.Buffers.Binary;

namespace Deskori.Core;

/// <summary>How the person likes to record. The microphone stays off until it is switched on.</summary>
public sealed record RecorderChoices(int Fps = 30, string Quality = "normal", bool Pointer = true, bool Sound = true, bool Mic = false)
{
    public static RecorderChoices Validate(RecorderChoices? c) =>
        c is { Fps: 30 or 60, Quality: "small" or "normal" or "high" } ? c : throw new ArgumentException("Choose a listed recording option.");
}

public sealed record RecordedFile(string Name, DateTimeOffset At, long Size, bool Online);

/// <summary>Recordings in Videos and Music. The page only knows bare file names, and every name is checked here.</summary>
public static class Recordings
{
    public const string Video = ".mp4", Voice = ".m4a";
    /// <summary>A file still being written ends in this, so nothing takes it for a finished one.</summary>
    public const string Unfinished = ".unfinished";
    public const int LongestName = 120;

    public static bool Safe(string? name) => CaptureFiles.Safe(name, [Video, Voice]);
    public static bool IsVideo(string name) => name.EndsWith(Video, StringComparison.OrdinalIgnoreCase);

    /// <summary>The full path of a recording directly in its folder. Links that lead somewhere else are refused.</summary>
    public static string Find(string folder, string? name)
    {
        if (!Safe(name)) throw new ArgumentException("Choose a recording from the list.");
        var file = new FileInfo(Path.Combine(Path.GetFullPath(folder), name!));
        if (!file.Exists) throw new InvalidOperationException("That recording has moved or was deleted.");
        if (CaptureFiles.Link(file)) throw new InvalidOperationException("That file is only a link to another place.");
        return file.FullName;
    }

    public static RecordedFile[] List(string folder, string kind) => !Directory.Exists(folder) ? [] :
        [.. new DirectoryInfo(folder).EnumerateFiles().Where(f => Safe(f.Name) && f.Extension.Equals(kind, StringComparison.OrdinalIgnoreCase) && !f.Attributes.HasFlag(FileAttributes.Hidden) && !CaptureFiles.Link(f))
            .Select(f => new RecordedFile(f.Name, new DateTimeOffset(f.LastWriteTimeUtc).ToLocalTime(), f.Length, CaptureFiles.Online(f)))];

    /// <summary>What a crash or a power cut left behind.</summary>
    public static string[] Leftovers(string folder) => !Directory.Exists(folder) ? [] :
        [.. new DirectoryInfo(folder).EnumerateFiles("*" + Unfinished).Where(f => Safe(f.Name[..^Unfinished.Length]) && !CaptureFiles.Link(f)).Select(f => f.FullName)];

    /// <summary>A leftover that is complete after all, because only its name was missing, becomes a recording again. One still being written is in use.</summary>
    public static void Rescue(string folder)
    {
        foreach (var path in Leftovers(folder))
            try
            {
                if (CaptureFiles.Online(new FileInfo(path))) continue;
                using (var file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.None)) if (MovieInfo.Read(file) == null) continue;
                Finish(path[..^Unfinished.Length], 0);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidOperationException) { }
    }

    /// <summary>What a person typed, as a file name without its ending.</summary>
    public static string Clean(string? text)
    {
        string name = new string([.. (text ?? "").Select(c => c < 32 || "\\/:*?\"<>|".Contains(c) ? ' ' : c)]).Trim().TrimEnd('.', ' ');
        while (name.Contains("  ")) name = name.Replace("  ", " ");
        if (name.Length > LongestName) name = name[..(char.IsHighSurrogate(name[LongestName - 1]) ? LongestName - 1 : LongestName)].TrimEnd('.', ' ');
        if (name.Length == 0) throw new ArgumentException("Type a name.");
        if (!Safe(name + Video)) throw new ArgumentException("Windows keeps that name for itself. Choose another one.");
        return name;
    }

    /// <summary>Starts a new file under its unfinished name. The final name is free at this moment.</summary>
    public static (FileStream File, string Final) Begin(string folder, string stem, string kind)
    {
        Directory.CreateDirectory(folder);
        for (int i = 1; i < 1000; i++)
        {
            string final = Path.Combine(folder, stem + (i == 1 ? "" : " " + i) + kind);
            if (Path.Exists(final) || Path.Exists(final + Unfinished)) continue;
            try { return (new FileStream(final + Unfinished, FileMode.CreateNew, FileAccess.ReadWrite, FileShare.Read, 1 << 16), final); }
            catch (IOException) when (Path.Exists(final + Unfinished)) { }
        }
        throw new InvalidOperationException("There are already too many recordings with this name.");
    }

    /// <summary>Gives a finished file its real name, or the next free one. Nothing is ever replaced.</summary>
    /// <param name="patience">How often to try again when something else, such as a virus scanner, looks at the new file.</param>
    public static string Finish(string final, int patience = 30)
    {
        string kind = Path.GetExtension(final), stem = final[..^kind.Length];
        for (int i = 1; i < 1000; i++)
        {
            string to = stem + (i == 1 ? "" : $" ({i})") + kind;
            if (Path.Exists(to)) continue;
            try { File.Move(final + Unfinished, to, false); return to; }
            catch (IOException) when (Path.Exists(to)) { }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException && patience-- > 0 && File.Exists(final + Unfinished)) { i--; Thread.Sleep(100); }
        }
        throw new InvalidOperationException("There are already too many recordings with this name.");
    }

    public static string Rename(string folder, string? name, string? title)
    {
        string from = Find(folder, name), next = Clean(title) + Path.GetExtension(from), to = Path.Combine(Path.GetDirectoryName(from)!, next);
        if (next == name) return next;
        // Changing only capitals keeps the same file, so the name is not taken by someone else.
        if (!next.Equals(name, StringComparison.OrdinalIgnoreCase) && Path.Exists(to)) throw new InvalidOperationException("Another recording already has this name.");
        File.Move(from, to, false);
        return next;
    }

    /// <summary>The size of the picture in the file: even numbers, no larger than every H.264 encoder can do, never tiny.</summary>
    public static (int Width, int Height) Fit(int width, int height)
    {
        double scale = Math.Min(1, Math.Min(4096d / width, 2304d / height));
        return (Math.Max(192, (int)(width * scale) & ~1), Math.Max(128, (int)(height * scale) & ~1));
    }

    /// <summary>Bits per second for the picture. About 8 million for Full HD at 30 frames.</summary>
    public static uint Rate(int width, int height, int fps, string quality) =>
        (uint)Math.Clamp((double)width * height * 30 * 0.13 * (fps == 60 ? 1.5 : 1) * quality switch { "small" => .5, "high" => 2, _ => 1 }, 1_000_000, 80_000_000);

    /// <summary>Whether there is still room. A stop always leaves enough to finish the file.</summary>
    /// <param name="rate">Bytes per second.</param>
    public static string Room(long free, double rate) =>
        free < Math.Max(400e6, rate * 30) ? "stop" : free < Math.Max(2e9, rate * 600) ? "low" : "ok";

    /// <summary>The part of a request like "bytes=100-" that is sent, or null when it makes no sense for this file.</summary>
    public static (long From, int Count)? Part(string? range, long length, int most)
    {
        if (length <= 0) return null;
        if (string.IsNullOrEmpty(range)) return (0, (int)Math.Min(most, length));
        if (!range.StartsWith("bytes=", StringComparison.OrdinalIgnoreCase)) return null;
        var ends = range[6..].Split('-');
        if (ends.Length != 2) return null;
        static bool Number(string text, out long value) => long.TryParse(text.Trim(), System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out value);
        long from, to = length - 1;
        if (ends[0].Trim().Length == 0)
        {
            if (!Number(ends[1], out long last) || last == 0) return null;
            from = Math.Max(0, length - last);
        }
        else if (!Number(ends[0], out from) || ends[1].Trim().Length > 0 && !Number(ends[1], out to)) return null;
        to = Math.Min(to, length - 1);
        return from > to ? null : (from, (int)Math.Min(most, to - from + 1));
    }
}

/// <summary>Turns the clock of the PC into time inside the recording, which stands still during a pause. Safe from every thread.</summary>
/// <remarks>All moments are in units of 100 nanoseconds.</remarks>
public sealed class RecordingClock
{
    private readonly List<(long From, long Until, long Before)> runs = [];
    private readonly object gate = new();

    public bool Running { get { lock (gate) return runs.Count > 0 && runs[^1].Until == long.MaxValue; } }
    public void Run(long now) { lock (gate) if (!Running) runs.Add((Math.Max(now, runs.Count > 0 ? runs[^1].Until : now), long.MaxValue, Total(now))); }
    public void Hold(long now) { lock (gate) if (Running) runs[^1] = runs[^1] with { Until = Math.Max(now, runs[^1].From) }; }

    private long Total(long now) => runs.Count == 0 ? 0 : runs[^1].Before + Math.Max(0, Math.Min(now, runs[^1].Until) - runs[^1].From);

    /// <summary>How much had been recorded at that moment.</summary>
    public long At(long now)
    {
        lock (gate)
        {
            for (int i = runs.Count - 1; i >= 0; i--)
                if (now >= runs[i].From) return runs[i].Before + Math.Min(now, runs[i].Until) - runs[i].From;
            return 0;
        }
    }

    /// <summary>The part of a piece of sound that belongs in the recording: frames to skip, frames to keep, and where they go.</summary>
    public (int Skip, int Keep, long Frame) Cut(long start, int frames, int rate)
    {
        long length = frames * 10_000_000L / rate, a = At(start), b = At(start + length);
        int keep = (int)Math.Min(frames, ((b - a) * rate + 9_999_999) / 10_000_000);
        if (keep <= 0) return (0, 0, 0);
        bool late; // the piece began before the recording did, or during a pause
        lock (gate) late = !runs.Any(r => start >= r.From && start < r.Until);
        return (late ? frames - keep : 0, keep, (long)Math.Round(a * (double)rate / 10_000_000));
    }
}

/// <summary>
/// Sound of one device on the time line of the recording, in stereo. A device that sends nothing during silence leaves silence here,
/// and one whose clock runs a little fast or slow is put right again before anyone could notice. Safe from every thread.
/// </summary>
public sealed class SoundTrack(int rate = 48000)
{
    private readonly float[] ring = new float[rate * 2 * 8]; // eight seconds, far more than the encoder is ever behind
    private int Room => ring.Length / 2;
    private readonly int slack = rate / 25;
    private long next = -1;
    private readonly object gate = new();
    /// <summary>The loudest sample since the last look, from 0 to 1.</summary>
    public float Peak { get { lock (gate) { float p = peak; peak = 0; return p; } } }
    private float peak;

    public void Add(long frame, ReadOnlySpan<float> stereo)
    {
        lock (gate)
        {
            foreach (float v in stereo) if (Math.Abs(v) > peak) peak = Math.Min(1, Math.Abs(v)); // NaN never compares
            if (next < 0) next = Math.Max(0, frame);
            long gap = frame - next;
            if (gap > slack)
            {
                for (long i = Math.Max(next, frame - Room); i < frame; i++) Set(i, 0, 0);
                next = frame;
            }
            else if (gap < -slack) stereo = stereo[(int)Math.Min(stereo.Length, -gap * 2)..];
            for (int i = 0; i + 1 < stereo.Length; i += 2) Set(next++, stereo[i], stereo[i + 1]);
        }
    }
    private void Set(long frame, float left, float right)
    {
        int at = (int)(frame % Room) * 2;
        ring[at] = float.IsFinite(left) ? left : 0;
        ring[at + 1] = float.IsFinite(right) ? right : 0;
    }

    /// <summary>Adds this track to a mix. Whatever is missing is silence.</summary>
    public void Mix(long frame, Span<float> into)
    {
        lock (gate)
        {
            for (int i = 0; i + 1 < into.Length; i += 2, frame++)
            {
                if (frame < 0 || frame >= next || frame < next - Room) continue;
                int at = (int)(frame % Room) * 2;
                into[i] += ring[at];
                into[i + 1] += ring[at + 1];
            }
        }
    }

    /// <summary>16-bit samples for the encoder.</summary>
    public static byte[] Pack(ReadOnlySpan<float> mix)
    {
        var data = new byte[mix.Length * 2];
        for (int i = 0; i < mix.Length; i++) BinaryPrimitives.WriteInt16LittleEndian(data.AsSpan(i * 2), (short)Math.Round(Math.Clamp(mix[i], -1, 1) * 32767));
        return data;
    }
}

/// <summary>Length and size from the index of an MP4 or M4A file. A file without a complete index is not a finished recording.</summary>
public sealed record MovieInfo(double Seconds, int Width, int Height, double Picture, double Sound)
{
    public static MovieInfo? Read(Stream file)
    {
        try
        {
            for (long at = 0; at + 8 <= file.Length;)
            {
                if (Box(file, at, file.Length) is not { } box) return null;
                if (box.Kind == "moov") return box.End - box.Body > 64_000_000 ? null : Index(Load(file, box.Body, box.End));
                at = box.End;
            }
        }
        catch (Exception e) when (e is EndOfStreamException or ArgumentException or IndexOutOfRangeException or OverflowException) { }
        return null;
    }

    private static byte[] Load(Stream file, long from, long to)
    {
        var data = new byte[to - from];
        file.Position = from;
        file.ReadExactly(data);
        return data;
    }

    private static (string Kind, long Body, long End)? Box(Stream file, long at, long limit)
    {
        if (at + 8 > limit) return null;
        Span<byte> head = stackalloc byte[16];
        file.Position = at;
        file.ReadExactly(head[..8]);
        long size = BinaryPrimitives.ReadUInt32BigEndian(head), body = at + 8;
        if (size == 1) { file.ReadExactly(head[8..]); size = BinaryPrimitives.ReadInt64BigEndian(head[8..]); body += 8; }
        if (size == 0) size = limit - at;
        return size < body - at || size > limit - at ? null : (System.Text.Encoding.Latin1.GetString(head[4..8]), body, at + size);
    }

    private static MovieInfo? Index(byte[] data)
    {
        var file = new MemoryStream(data);
        double length = 0, picture = 0, sound = 0;
        int width = 0, height = 0;
        void Walk(long at, long end, Action<string, long, long> found)
        {
            while (Box(file, at, end) is { } box) { found(box.Kind, box.Body, box.End); at = box.End; }
        }
        uint Number(long at) => BinaryPrimitives.ReadUInt32BigEndian(data.AsSpan((int)at));
        // A version byte, then two dates, the units per second and the length. Version 1 uses 64 bits.
        double Time(long at)
        {
            bool wide = data[at] == 1;
            double scale = Number(at + (wide ? 20 : 12)), value = wide ? BinaryPrimitives.ReadUInt64BigEndian(data.AsSpan((int)at + 24)) : Number(at + 16);
            return scale > 0 ? value / scale : 0;
        }
        Walk(0, data.Length, (kind, body, end) =>
        {
            if (kind == "mvhd") length = Time(body);
            if (kind != "trak") return;
            double seconds = 0;
            string type = "";
            int w = 0, h = 0;
            Walk(body, end, (part, from, to) =>
            {
                if (part == "tkhd") (w, h) = ((int)(Number(to - 8) >> 16), (int)(Number(to - 4) >> 16));
                if (part == "mdia") Walk(from, to, (leaf, start, _) =>
                {
                    if (leaf == "mdhd") seconds = Time(start);
                    if (leaf == "hdlr") type = System.Text.Encoding.Latin1.GetString(data, (int)start + 8, 4);
                });
            });
            if (type == "vide") (picture, width, height) = (Math.Max(picture, seconds), w, h);
            if (type == "soun") sound = Math.Max(sound, seconds);
        });
        return length > 0 && double.IsFinite(length) ? new(length, width, height, picture, sound) : null;
    }
}
