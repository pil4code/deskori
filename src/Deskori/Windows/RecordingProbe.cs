#if DEBUG
using System.Runtime.InteropServices;
using NAudio.MediaFoundation;

namespace Deskori.Windows;

/// <summary>For checks: a window of its own, off every screen, that switches between black and white. Windows only draws it out there because it is layered.</summary>
internal sealed class ProbeWindow : Form
{
    private readonly System.Windows.Forms.Timer flip = new() { Interval = 500 };
    public volatile bool White;

    public ProbeWindow(int width, int height)
    {
        Text = "Deskori check";
        FormBorderStyle = FormBorderStyle.None;
        StartPosition = FormStartPosition.Manual;
        AutoScaleMode = AutoScaleMode.None;
        ShowInTaskbar = false;
        DoubleBuffered = true;
        Bounds = new(-16000, -16000, width, height);
        flip.Tick += (_, _) => { White = !White; Refresh(); };
    }
    protected override bool ShowWithoutActivation => true;
    protected override CreateParams CreateParams { get { var p = base.CreateParams; p.ExStyle |= 0x08080080; return p; } } // no focus, layered, no taskbar button
    protected override void OnHandleCreated(EventArgs e) { base.OnHandleCreated(e); Opacity = .999; }
    protected override void OnShown(EventArgs e) { base.OnShown(e); flip.Start(); }
    protected override void Dispose(bool disposing) { if (disposing) flip.Dispose(); base.Dispose(disposing); }
    protected override void OnPaint(PaintEventArgs e)
    {
        e.Graphics.Clear(White ? Color.White : Color.Black);
        e.Graphics.FillRectangle(Brushes.Red, 0, 0, 40, 40);
        e.Graphics.FillRectangle(Brushes.Blue, Width - 40, Height - 40, 40, 40);
    }
}

/// <summary>For checks: a tone made here, in the place of a real device. It sends nothing at all while the window is black, like Windows during silence.</summary>
internal sealed class ProbeTone(ProbeWindow window, int hertz = 440) : ISoundSource
{
    private volatile bool stop;
    private Thread? thread;

    public void Start(Action<long, float[], int> heard)
    {
        thread = new Thread(() =>
        {
            const int Frames = 480;
            long next = Recording.Now, count = 0;
            for (var data = new float[Frames * 2]; !stop; Thread.Sleep(5))
                for (; next + 100_000 <= Recording.Now; next += 100_000)
                {
                    if (!window.White) continue;
                    for (int i = 0; i < Frames; i++, count++) data[i * 2] = data[i * 2 + 1] = (float)Math.Sin(count * 2 * Math.PI * hertz / 48000) * .5f;
                    heard(next, data, Frames);
                }
        }) { IsBackground = true };
        thread.Start();
    }
    public void Dispose() { stop = true; thread?.Join(); }
}

/// <summary>For checks: reads a finished file again with the decoders of Windows.</summary>
internal static class RecordingProbe
{
    /// <summary>The time, color of the middle, and colors of the first and last corner of each picture.</summary>
    public static List<(double Time, Color Middle, Color First, Color Last)> Pictures(string path)
    {
        List<(double, Color, Color, Color)> found = [];
        Read(path, unchecked((int)0xFFFFFFFC), MediaTypes.MFMediaType_Video, new("00000016-0000-0010-8000-00aa00389b71"), (time, data, width, height) =>
        {
            Color At(int x, int y) { int i = (y * width + x) * 4; return Color.FromArgb(data[i + 2], data[i + 1], data[i]); }
            found.Add((time, At(width / 2, height / 2), At(3, 3), At(width - 4, height - 4)));
        });
        return found;
    }

    /// <summary>When the tone starts and ends.</summary>
    public static List<(double Time, bool On)> Tones(string path)
    {
        List<(double, bool)> found = [];
        bool on = false;
        double quiet = 0;
        Read(path, unchecked((int)0xFFFFFFFD), MediaTypes.MFMediaType_Audio, AudioSubtypes.MFAudioFormat_Float, (time, data, rate, channels) =>
        {
            var values = MemoryMarshal.Cast<byte, float>(data);
            for (int i = 0; i < values.Length; i += channels)
            {
                double now = time + (double)i / channels / rate;
                if (Math.Abs(values[i]) > .2) { quiet = now; if (!on) found.Add((now, on = true)); }
                else if (on && now - quiet > .005) found.Add((quiet, on = false));
            }
        });
        return found;
    }

    private static void Read(string path, int stream, Guid major, Guid format, Action<double, byte[], int, int> seen)
    {
        MediaFoundationApi.Startup();
        var options = MediaFoundationApi.CreateAttributes(1);
        options.SetUINT32(new("fb394f3d-ccf1-42ee-bbb3-f9b845d5681d"), 1); // also converts colors
        MediaFoundationInterop.MFCreateSourceReaderFromURL(path, options, out var reader);
        try
        {
            reader.SetStreamSelection(unchecked((int)0xFFFFFFFE), false);
            reader.SetStreamSelection(stream, true);
            var wanted = MediaFoundationApi.CreateMediaType();
            wanted.SetGUID(MediaFoundationAttributes.MF_MT_MAJOR_TYPE, major);
            wanted.SetGUID(MediaFoundationAttributes.MF_MT_SUBTYPE, format);
            reader.SetCurrentMediaType(stream, 0, wanted);
            reader.GetCurrentMediaType(stream, out var type);
            int first, second;
            if (major == MediaTypes.MFMediaType_Video)
            {
                type.GetUINT64(new("1652c33d-d6b2-4012-b834-72030849a37d"), out long size);
                (first, second) = ((int)(size >> 32), (int)size);
            }
            else
            {
                type.GetUINT32(MediaFoundationAttributes.MF_MT_AUDIO_SAMPLES_PER_SECOND, out first);
                type.GetUINT32(MediaFoundationAttributes.MF_MT_AUDIO_NUM_CHANNELS, out second);
            }
            while (true)
            {
                reader.ReadSample(stream, 0, out _, out var flags, out ulong time, out var sample);
                if (sample != null)
                {
                    sample.ConvertToContiguousBuffer(out var buffer);
                    buffer.Lock(out nint from, out _, out int length);
                    var data = new byte[length];
                    Marshal.Copy(from, data, 0, length);
                    buffer.Unlock();
                    Marshal.ReleaseComObject(buffer);
                    Marshal.ReleaseComObject(sample);
                    seen(time / 1e7, data, first, second);
                }
                if (flags.HasFlag(MF_SOURCE_READER_FLAG.MF_SOURCE_READERF_ENDOFSTREAM)) return;
            }
        }
        finally { Marshal.ReleaseComObject(reader); }
    }
}
#endif
