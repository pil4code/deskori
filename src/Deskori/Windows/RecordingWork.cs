using global::Windows.Media.MediaProperties;
using global::Windows.Media.Transcoding;
using global::Windows.Storage;
using NAudio.Wave;
using Deskori.Core;
using StorageFile = global::Windows.Storage.StorageFile;

namespace Deskori.Windows;

/// <summary>Small pictures, waveforms and shorter copies of finished recordings. The original is only ever read.</summary>
internal static class RecordingWork
{
    /// <summary>The picture Explorer shows for a video as a JPEG or PNG, or null when there is none.</summary>
    public static async Task<byte[]?> Picture(string path)
    {
        var file = await StorageFile.GetFileFromPathAsync(path);
        using var found = await file.GetThumbnailAsync(global::Windows.Storage.FileProperties.ThumbnailMode.SingleItem, 480);
        if (found is not { Type: global::Windows.Storage.FileProperties.ThumbnailType.Image, Size: > 0 and < 20_000_000 }) return null;
        using var stream = found.AsStreamForRead();
        using var copy = new MemoryStream();
        await stream.CopyToAsync(copy);
        return copy.ToArray();
    }

    /// <summary>How loud each part of a recording is, from 0 to 100.</summary>
    public static int[] Waveform(string path, int bars, CancellationToken stop = default)
    {
        using var file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        using var sound = new StreamMediaFoundationReader(file, new() { RequestFloatOutput = true });
        var peaks = new float[bars];
        double total = Math.Max(1, sound.TotalTime.TotalSeconds * sound.WaveFormat.AverageBytesPerSecond);
        var data = new byte[sound.WaveFormat.BlockAlign * 8192];
        long at = 0;
        for (int read; (read = sound.Read(data, 0, data.Length)) > 0; at += read)
        {
            stop.ThrowIfCancellationRequested();
            var values = System.Runtime.InteropServices.MemoryMarshal.Cast<byte, float>(data.AsSpan(0, read));
            for (int i = 0; i < values.Length; i++)
            {
                int bar = Math.Min(bars - 1, (int)((at + i * 4L) / total * bars));
                float v = Math.Abs(values[i]);
                if (v > peaks[bar]) peaks[bar] = v;
            }
        }
        // Quiet speech is still visible, because ears do not hear in straight lines either.
        return [.. peaks.Select(p => (int)Math.Round(Math.Sqrt(Math.Min(1, p)) * 100))];
    }

    /// <summary>Saves the part between two moments as a new file and returns its full name.</summary>
    public static async Task<string> Trim(string path, TimeSpan from, TimeSpan to, IProgress<double> progress, CancellationToken stop)
    {
        string kind = Path.GetExtension(path).ToLowerInvariant(), stem = Path.GetFileNameWithoutExtension(path);
        if (stem.Length > Recordings.LongestName) stem = Recordings.Clean(stem);
        var source = await StorageFile.GetFileFromPathAsync(path);
        var profile = await MediaEncodingProfile.CreateFromFileAsync(source);
        if (profile.Audio is { } sound) profile.Audio = AudioEncodingProperties.CreateAac(sound.SampleRate, sound.ChannelCount, 192000);
        var (file, final) = Recordings.Begin(Path.GetDirectoryName(path)!, stem + " trimmed", kind);
        try
        {
            using (file)
            {
                using var input = await source.OpenAsync(FileAccessMode.Read);
                var cutter = new MediaTranscoder { TrimStartTime = from, TrimStopTime = to, AlwaysReencode = true };
                var ready = await cutter.PrepareStreamTranscodeAsync(input, file.AsRandomAccessStream(), profile);
                if (!ready.CanTranscode) throw new InvalidOperationException("Windows cannot trim this file.");
                await ready.TranscodeAsync().AsTask(stop, progress);
                file.Flush(true);
            }
            return Recordings.Finish(final);
        }
        catch
        {
            // Only the incomplete copy made just now.
            try { File.Delete(final + Recordings.Unfinished); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
            throw;
        }
    }
}
