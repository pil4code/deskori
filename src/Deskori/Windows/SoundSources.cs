using System.Runtime.InteropServices;
using NAudio.CoreAudioApi;
using NAudio.Wave;

namespace Deskori.Windows;

/// <summary>Where the sound of a recording comes from. Checks use one that makes its own tone.</summary>
internal interface ISoundSource : IDisposable
{
    /// <summary>Opens the device, or explains why that is not possible. The pieces are 48000 stereo frames per second, with the moment
    /// the first frame was heard, in units of 100 nanoseconds of the PC's clock.</summary>
    void Start(Action<long, float[], int> heard);
}

/// <summary>The microphone, or everything the PC plays. Follows Windows when another device becomes the default one.</summary>
internal sealed class DeviceSound(bool microphone) : ISoundSource
{
    private readonly ManualResetEvent stop = new(false);
    private Thread? thread;

    public void Start(Action<long, float[], int> heard)
    {
        var opened = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        thread = new Thread(() => Run(heard, opened)) { IsBackground = true, Name = microphone ? "Microphone" : "PC sound", Priority = ThreadPriority.AboveNormal };
        thread.SetApartmentState(ApartmentState.MTA);
        thread.Start();
        opened.Task.GetAwaiter().GetResult();
    }

    private void Run(Action<long, float[], int> heard, TaskCompletionSource opened)
    {
        do
        {
            try { Listen(heard, opened); }
            catch (Exception e)
            {
                bool refused = e is UnauthorizedAccessException || e.HResult == unchecked((int)0x80070005);
                string what = refused && microphone ? "Windows does not let apps use the microphone. Allow it in Windows Settings, under Privacy and security, Microphone." :
                    microphone ? "The microphone could not be opened. Check that one is connected." : "The PC sound could not be opened. Check that speakers or headphones are connected.";
                if (opened.TrySetException(new InvalidOperationException(what, e))) return;
                System.Diagnostics.Debug.WriteLine(e); // unplugged meanwhile: silence until there is a device again
            }
        } while (!stop.WaitOne(1000));
    }

    private void Listen(Action<long, float[], int> heard, TaskCompletionSource opened)
    {
        var flow = microphone ? DataFlow.Capture : DataFlow.Render;
        using var all = new MMDeviceEnumerator();
        using var device = all.GetDefaultAudioEndpoint(flow, Role.Multimedia);
        using var client = device.AudioClient;
        // Windows converts to one format, so every device fits the encoder.
        client.Initialize(AudioClientShareMode.Shared, AudioClientStreamFlags.AutoConvertPcm | AudioClientStreamFlags.SrcDefaultQuality | (microphone ? 0 : AudioClientStreamFlags.Loopback),
            2_000_000, 0, WaveFormat.CreateIeeeFloatWaveFormat(48000, 2), Guid.Empty);
        using var reader = client.AudioCaptureClient;
        client.Start();
        opened.TrySetResult();
        var data = new float[9600];
        long look = Environment.TickCount64 + 2000;
        try
        {
            while (!stop.WaitOne(8))
            {
                while (reader.GetNextPacketSize() > 0)
                {
                    nint from = reader.GetBuffer(out int frames, out var flags, out _, out long when);
                    if (data.Length < frames * 2) data = new float[frames * 2];
                    if (flags.HasFlag(AudioClientBufferFlags.Silent)) Array.Clear(data, 0, frames * 2);
                    else if (frames > 0) Marshal.Copy(from, data, 0, frames * 2);
                    reader.ReleaseBuffer(frames);
                    if (flags.HasFlag(AudioClientBufferFlags.TimestampError) || when <= 0) when = Recording.Now - frames * 10_000_000L / 48000;
                    if (frames > 0) heard(when, data, frames);
                }
                if (Environment.TickCount64 < look) continue;
                look = Environment.TickCount64 + 2000;
                using var current = all.GetDefaultAudioEndpoint(flow, Role.Multimedia);
                if (current.ID != device.ID) return; // opened again on the new one
            }
        }
        finally { client.Stop(); }
    }

    public void Dispose()
    {
        stop.Set();
        thread?.Join(3000);
    }
}
