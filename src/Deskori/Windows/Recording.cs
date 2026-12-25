using System.Runtime.InteropServices;
using System.Runtime.InteropServices.WindowsRuntime;
using global::Windows.Media.Core;
using global::Windows.Media.MediaProperties;
using global::Windows.Media.Transcoding;
using Deskori.Core;

namespace Deskori.Windows;

/// <summary>
/// Writes one MP4 or M4A file with the encoders Windows brings along. The encoder asks for the next frame or piece of sound and waits
/// until its moment has come, so a slow PC skips pictures instead of filling the memory, and nothing drifts apart: both follow one clock.
/// </summary>
internal sealed class Recording
{
    private const int Rate = 48000, Piece = 960;
    /// <summary>Sound arrives a little after it was heard, so it is written this much later.</summary>
    private const long Late = 2_500_000;
    public static long Now => (long)(System.Diagnostics.Stopwatch.GetTimestamp() * (10_000_000d / System.Diagnostics.Stopwatch.Frequency));

    private readonly ScreenPictures? pictures;
    private readonly (ISoundSource Source, SoundTrack Track)[] sounds;
    private readonly int fps;
    private readonly RecordingClock clock = new();
    private readonly FileStream file;
    private readonly string final;
    private readonly MediaEncodingProfile profile;
    private readonly object gate = new();
    private MediaStreamSourceSampleRequest? askedPicture, askedSound;
    private MediaStreamSourceSampleRequestDeferral? waitPicture, waitSound;
    private long nextPicture, nextSound, end = long.MaxValue;
    private volatile bool finished;
    private Exception? error;
    /// <summary>A recording keeps the screen on right now, so that says nothing about someone watching.</summary>
    public static bool Lit => lit > 0;
    private static int lit;

    /// <summary>Set when the recording ended by itself.</summary>
    public string? Reason { get; private set; }
    public TimeSpan Length => new(Math.Min(clock.At(Now), Interlocked.Read(ref end)));
    public long Size { get { try { return finished ? 0 : file.Length; } catch (ObjectDisposedException) { return 0; } } }
    public float Peak => sounds.Length == 0 ? 0 : sounds.Max(s => s.Track.Peak);
    /// <summary>Bytes per second the file grows at most.</summary>
    public double Growth { get; }
    public bool Stopping => Interlocked.Read(ref end) != long.MaxValue;
    public int Skipped { get; private set; }

    /// <summary>Takes over the pictures and sounds and closes them at the end, also when this fails.</summary>
    public Recording(ScreenPictures? pictures, ISoundSource[] sounds, string folder, string stem, int fps = 30, string quality = "normal")
    {
        this.pictures = pictures;
        this.fps = fps;
        this.sounds = [.. sounds.Select(s => (s, new SoundTrack(Rate)))];
        try
        {
            if (pictures is { Size: var size })
            {
                profile = MediaEncodingProfile.CreateMp4(VideoEncodingQuality.HD1080p);
                var video = profile.Video;
                (video.Width, video.Height) = ((uint)size.Width, (uint)size.Height);
                (video.FrameRate.Numerator, video.FrameRate.Denominator) = ((uint)fps, 1);
                (video.PixelAspectRatio.Numerator, video.PixelAspectRatio.Denominator) = (1, 1);
                video.Bitrate = Recordings.Rate(size.Width, size.Height, fps, quality);
                profile.Audio = sounds.Length > 0 ? AudioEncodingProperties.CreateAac(Rate, 2, 192000) : null;
                Growth = (video.Bitrate + 192000) / 8d;
            }
            else
            {
                profile = MediaEncodingProfile.CreateM4a(AudioEncodingQuality.High);
                profile.Audio = AudioEncodingProperties.CreateAac(Rate, 2, 160000);
                Growth = 20000;
            }
            (file, final) = Recordings.Begin(folder, stem, pictures != null ? Recordings.Video : Recordings.Voice);
        }
        catch { Release(); throw; }
    }

    private void Release()
    {
        foreach (var (source, _) in sounds) source.Dispose();
        pictures?.Dispose();
    }

    /// <summary>Records until <see cref="Stop"/>. Returns the full name of the finished file.</summary>
    /// <param name="started">Called once the first picture and every device are there.</param>
    public async Task<string> Run(Action started)
    {
        bool saved = false;
        MediaStreamSource? source = null;
        try
        {
            if (pictures != null)
            {
                pictures.Gone += () => Stop("gone");
                pictures.Start();
                for (int i = 0; !pictures.Ready; i++)
                {
                    if (pictures.Error != null) throw pictures.Error;
                    if (i > 300) throw new InvalidOperationException("No picture arrived. A minimized window cannot be recorded.");
                    await Task.Delay(10);
                }
            }
            await Task.Run(() => { foreach (var (device, track) in sounds) device.Start((when, data, frames) => Hear(track, when, data, frames)); });

            var descriptors = new List<IMediaStreamDescriptor>();
            if (pictures is { Size: var size })
            {
                var raw = VideoEncodingProperties.CreateUncompressed(MediaEncodingSubtypes.Bgra8, (uint)size.Width, (uint)size.Height);
                (raw.FrameRate.Numerator, raw.FrameRate.Denominator) = ((uint)fps, 1);
                raw.Properties[new("644b4e48-1e02-4516-b0eb-c01ca9d49ac6")] = (uint)size.Width * 4; // rows from top to bottom, where Windows expects the opposite
                descriptors.Add(new VideoStreamDescriptor(raw));
            }
            if (sounds.Length > 0) descriptors.Add(new AudioStreamDescriptor(AudioEncodingProperties.CreatePcm(Rate, 2, 16)));
            source = descriptors.Count == 2 ? new MediaStreamSource(descriptors[0], descriptors[1]) : new MediaStreamSource(descriptors[0]);
            source.BufferTime = TimeSpan.Zero;
            source.Starting += Begin;
            source.SampleRequested += Asked;
            var ready = await new MediaTranscoder { HardwareAccelerationEnabled = true }.PrepareMediaStreamSourceTranscodeAsync(source, file.AsRandomAccessStream(), profile);
            if (!ready.CanTranscode)
            {
                var first = ready.FailureReason;
                ready = await new MediaTranscoder { HardwareAccelerationEnabled = false }.PrepareMediaStreamSourceTranscodeAsync(source, file.AsRandomAccessStream(), profile);
                if (!ready.CanTranscode) throw new InvalidOperationException($"Windows has no video encoder for this ({first}).");
            }
            if (Stopping) throw Reason == "gone" ? new InvalidOperationException("What you wanted to record is gone.") : new OperationCanceledException(); // ended before it began
            clock.Run(Now);
            var pump = new Thread(Pump) { IsBackground = true, Name = "Recording", Priority = ThreadPriority.AboveNormal };
            pump.Start();
            started();
            bool written = false;
            try { await ready.TranscodeAsync(); written = true; }
            catch (Exception e) { error ??= e; }
            finished = true;
            await Task.Run(pump.Join);
            if (written) file.Flush(true);
            // When only the pictures or the sound broke off, the encoder still finished the file with everything up to there.
            if (error != null && !(written && nextPicture + nextSound > 0 && MovieInfo.Read(file) != null))
                throw new InvalidOperationException(error.HResult is unchecked((int)0x80070070) or unchecked((int)0x80070027) ? "The disk is full, so the recording could not be finished." :
                    "The recording stopped because of a problem and could not be finished." + (error is InvalidOperationException ? " " + error.Message : ""), error);
            saved = true;
        }
        finally
        {
            finished = true;
            // Windows would otherwise keep this whole recording in memory until the app ends.
            if (source != null) { source.Starting -= Begin; source.SampleRequested -= Asked; }
            await Task.Run(Release);
            file.Dispose();
            // Nothing was recorded yet, so what is left is an empty file made a moment ago.
            if (!saved && nextPicture == 0 && nextSound == 0) try { File.Delete(final + Recordings.Unfinished); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        }
        return Recordings.Finish(final);
    }

    private static void Begin(MediaStreamSource _, MediaStreamSourceStartingEventArgs e) => e.Request.SetActualStartPosition(TimeSpan.Zero);
    private void Asked(MediaStreamSource _, MediaStreamSourceSampleRequestedEventArgs e)
    {
        lock (gate)
        {
            if (finished) return;
            if (e.Request.StreamDescriptor is VideoStreamDescriptor) (askedPicture, waitPicture) = (e.Request, e.Request.GetDeferral());
            else (askedSound, waitSound) = (e.Request, e.Request.GetDeferral());
        }
    }

    private void Hear(SoundTrack track, long when, float[] data, int frames)
    {
        var (skip, keep, at) = clock.Cut(when, frames, Rate);
        if (keep > 0) track.Add(at, data.AsSpan(skip * 2, keep * 2));
    }

    public void Pause() => clock.Hold(Now);
    public void Resume() { if (!Stopping) clock.Run(Now); }
    public bool Paused => !clock.Running;

    /// <summary>Ends the recording. The file is complete when <see cref="Run"/> returns.</summary>
    public void Stop(string? reason = null)
    {
        lock (gate)
        {
            if (Stopping) return;
            long now = Now;
            Reason = reason;
            clock.Hold(now);
            Interlocked.Exchange(ref end, Math.Max(1, clock.At(now)));
            stopped = now;
        }
    }
    private long stopped;

    // ---- Answers for the encoder ----

    [DllImport("kernel32.dll")] private static extern nint CreateWaitableTimerExW(nint security, nint name, uint flags, uint access);
    [DllImport("kernel32.dll")] private static extern bool SetWaitableTimer(nint timer, in long due, int period, nint done, nint data, bool resume);
    [DllImport("kernel32.dll")] private static extern uint WaitForSingleObject(nint handle, uint time);
    [DllImport("kernel32.dll")] private static extern bool CloseHandle(nint handle);
    [DllImport("kernel32.dll")] private static extern uint SetThreadExecutionState(uint flags);

    private void Pump()
    {
        nint timer = CreateWaitableTimerExW(0, 0, 2, 0x1F0003); // the usual timer is too coarse for 60 frames per second
        bool light = false;
        SetThreadExecutionState(0x80000001); // no falling asleep meanwhile. Ends with this thread.
        void Light(bool on)
        {
            if (light == on) return;
            light = on;
            Interlocked.Add(ref lit, on ? 1 : -1);
            SetThreadExecutionState(0x80000001 | (on ? 2u : 0));
        }
        try
        {
            while (!finished)
            {
                long pause = -20_000;
                if (timer == 0 || !SetWaitableTimer(timer, in pause, 0, 0, 0, false) || WaitForSingleObject(timer, 100) != 0) Thread.Sleep(5);
                Light(pictures != null && clock.Running); // the screen may go dark during a pause, also behind the lock screen
                GivePicture();
                GiveSound();
            }
        }
        catch (Exception e)
        {
            // Without this the encoder would wait for ever. It finishes the file with what it has.
            error = e;
            Stop("broken");
            finished = true;
            try
            {
                Answer(ref askedPicture, ref waitPicture, null);
                Answer(ref askedSound, ref waitSound, null);
            }
            catch (Exception late) { System.Diagnostics.Debug.WriteLine(late); } // the encoder is gone too
        }
        finally
        {
            Light(false);
            SetThreadExecutionState(0x80000000);
            if (timer != 0) CloseHandle(timer);
        }
    }

    private void Answer(ref MediaStreamSourceSampleRequest? asked, ref MediaStreamSourceSampleRequestDeferral? wait, MediaStreamSample? sample)
    {
        MediaStreamSourceSampleRequest? request;
        MediaStreamSourceSampleRequestDeferral? deferral;
        lock (gate) { (request, deferral) = (asked, wait); asked = null; wait = null; } // the next question can come at once
        if (request == null) return;
        request.Sample = sample;
        deferral!.Complete();
    }

    private void GivePicture()
    {
        if (askedPicture == null) return;
        long now = clock.At(Now), step = 10_000_000 / fps, last = Interlocked.Read(ref end);
        long at = nextPicture * 10_000_000 / fps;
        if (at >= last && nextPicture > 0) { Answer(ref askedPicture, ref waitPicture, null); return; }
        if (at > now) return;
        long due = Math.Min(now, last - 1) / step;
        if (due > nextPicture + 1) { Skipped += (int)(due - nextPicture); nextPicture = due; at = nextPicture * 10_000_000 / fps; if (at >= last) at = last - 1; }
        var frame = pictures!.Draw();
        if (frame == null) // the encoder is busy, so this moment is skipped
        {
            if (Stopping && Now > stopped + 50_000_000) Answer(ref askedPicture, ref waitPicture, null); // it never gave one back
            return;
        }
        frame.Busy = true;
        var sample = MediaStreamSample.CreateFromBuffer(frame.Buffer, new(at));
        sample.Duration = new(step);
        sample.Processed += (_, _) => frame.Done();
        nextPicture++;
        Answer(ref askedPicture, ref waitPicture, sample);
    }

    private void GiveSound()
    {
        if (askedSound == null) return;
        long last = Interlocked.Read(ref end), total = last == long.MaxValue ? long.MaxValue : Math.Max(pictures == null ? 4096 : 1, last / 1000 * Rate / 10_000); // never nothing, because the encoder would ask for ever, and a memo needs a few pieces to be a file
        if (nextSound >= total && nextSound > 0) { Answer(ref askedSound, ref waitSound, null); return; }
        long heard = clock.At(Now - Late) * Rate / 10_000_000;
        int frames = (int)Math.Min(Piece, total - nextSound);
        if (nextSound + frames > heard && !(Stopping && Now > stopped + Late)) return;
        var mix = new float[frames * 2];
        foreach (var (_, track) in sounds) track.Mix(nextSound, mix);
        var sample = MediaStreamSample.CreateFromBuffer(SoundTrack.Pack(mix).AsBuffer(), new(nextSound * 10_000_000 / Rate));
        sample.Duration = new(frames * 10_000_000L / Rate);
        nextSound += frames;
        Answer(ref askedSound, ref waitSound, sample);
    }
}
