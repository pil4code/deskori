using System.Diagnostics;
using System.Runtime.InteropServices;
using NAudio.CoreAudioApi;

namespace Deskori.Windows;

internal record Endpoint(string Id, string Name, bool Input, bool Primary, int Volume, bool Muted);
internal record MixerChannel(string Id, string Name, bool Active, int Volume, bool Muted,
    [property: System.Text.Json.Serialization.JsonIgnore] uint Owner);
internal record AudioSnapshot(Endpoint[] Devices, MixerChannel[] Sessions, string? Error = null)
{
    internal Endpoint? Output => Devices.FirstOrDefault(x => x.Primary && !x.Input);
    internal Endpoint? Input => Devices.FirstOrDefault(x => x.Primary && x.Input);
}

/// <summary>Take short-lived snapshots. Never record or open a microphone stream.</summary>
internal static class Audio
{
    private static readonly object Gate = new();
    private static int Level(float value) => (int)Math.Round(Math.Clamp(value, 0, 1) * 100);

    private static string? DefaultId(MMDeviceEnumerator enumerator, DataFlow flow)
    {
        try
        {
            using var device = enumerator.GetDefaultAudioEndpoint(flow, Role.Multimedia);
            return device.ID;
        }
        catch (COMException) { return null; }
    }

    // Windows needs around 50 ms of work for one name, and the mixer reads every second or two.
    private static readonly Dictionary<string, (string Name, long Until)> Names = [];
    private static string NameOf(MMDevice device)
    {
        string id = device.ID;
        long now = Environment.TickCount64;
        if (Names.TryGetValue(id, out var known) && now < known.Until) return known.Name;
        string name = device.FriendlyName;
        Names[id] = (name, now + 300000);
        return name;
    }
    /// <summary>Devices changed or someone asked for fresh data, so read the names again.</summary>
    public static void ForgetNames() { lock (Gate) Names.Clear(); }

    private static string AppName(AudioSessionControl channel)
    {
        if (channel.IsSystemSoundsSession) return "System sounds";
        try
        {
            using var process = Process.GetProcessById((int)channel.GetProcessID);
            var name = process.ProcessName;
            return name.Length > 0 ? char.ToUpperInvariant(name[0]) + name[1..] : "Audio session";
        }
        catch { return "Audio session"; }
    }

    private static void ForChannels(MMDevice output, Action<AudioSessionControl> action)
    {
        var channels = output.AudioSessionManager.Sessions;
        for (int i = 0; i < channels.Count; ++i)
        {
            try
            {
                using var channel = channels[i];
                if ((int)channel.State != 2 && channel.SimpleAudioVolume != null)
                    action(channel);
            }
            catch (Exception e) when (e is COMException or InvalidComObjectException or ArgumentOutOfRangeException)
            { /* an audio client exited during enumeration */ }
        }
    }

    public static AudioSnapshot Read(bool mixer = false)
    {
        lock (Gate)
        {
            List<Endpoint> devices = [];
            List<MixerChannel> sessions = [];
            try
            {
                using var enumerator = new MMDeviceEnumerator();
                foreach (var flow in new[] { DataFlow.Render, DataFlow.Capture })
                {
                    var primary = DefaultId(enumerator, flow);
                    foreach (var device in enumerator.EnumerateAudioEndPoints(flow, DeviceState.Active))
                    using (device)
                    {
                        try
                        {
                            var volume = device.AudioEndpointVolume;
                            devices.Add(new(device.ID, NameOf(device), flow == DataFlow.Capture,
                                device.ID == primary, Level(volume.MasterVolumeLevelScalar), volume.Mute));
                            if (mixer && primary == device.ID && flow == DataFlow.Render)
                                ForChannels(device, c => sessions.Add(new(c.GetSessionInstanceIdentifier,
                                    AppName(c), (int)c.State == 1, Level(c.SimpleAudioVolume.Volume), c.SimpleAudioVolume.Mute, c.GetProcessID)));
                        }
                        catch (Exception e) when (e is COMException or InvalidComObjectException)
                        { /* disconnected endpoint */ }
                    }
                }
                return new([..devices.OrderByDescending(x => x.Primary).ThenBy(x => x.Name)],
                    [..sessions.OrderByDescending(x => x.Active).ThenBy(x => x.Name)]);
            }
            catch (Exception e)
            {
                Debug.WriteLine(e);
                return new([..devices], [..sessions], "Windows Audio is unavailable. Check your devices in Sound settings.");
            }
        }
    }

    public static void Set(string target, string id, int? level = null, bool? mute = null)
    {
        if (level is < 0 or > 100 || (level == null) == (mute == null)) throw new ArgumentException("Invalid volume change.");
        lock (Gate)
        {
            using var enumerator = new MMDeviceEnumerator();
            if (target == "session")
            {
                using var output = enumerator.GetDefaultAudioEndpoint(DataFlow.Render, Role.Multimedia);
                bool found = false;
                ForChannels(output, c =>
                {
                    if (c.GetSessionInstanceIdentifier != id) return;
                    if (level is { } v) c.SimpleAudioVolume.Volume = v / 100f;
                    else c.SimpleAudioVolume.Mute = mute!.Value;
                    found = true;
                });
                if (!found) throw new InvalidOperationException("The audio session is no longer available.");
                return;
            }
            if (target != "device") throw new ArgumentException("Invalid audio target.");
            using var device = enumerator.GetDevice(id);
            if (device.State != DeviceState.Active) throw new InvalidOperationException("This device is disconnected.");
            if (level is { } value) device.AudioEndpointVolume.MasterVolumeLevelScalar = value / 100f;
            else device.AudioEndpointVolume.Mute = mute!.Value;
        }
    }

    // PolicyConfig is an optional, undocumented Windows interface. Only the default endpoint
    // slot is called. Leave communications defaults untouched, and offer Sound settings on failure.
    [ComImport, Guid("f8679f50-850a-41cf-9c72-430f290290c8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IPolicyConfig
    {
        void Slot0(); void Slot1(); void Slot2(); void Slot3(); void Slot4();
        void Slot5(); void Slot6(); void Slot7(); void Slot8(); void Slot9();
        [PreserveSig] int SetDefaultEndpoint([MarshalAs(UnmanagedType.LPWStr)] string endpoint, int role);
    }

    public static void Choose(string id)
    {
        lock (Gate)
        {
            using var enumerator = new MMDeviceEnumerator();
            using var device = enumerator.GetDevice(id);
            if (device.State != DeviceState.Active) throw new InvalidOperationException("This device is disconnected.");
            object? client = null;
            try
            {
                var type = Type.GetTypeFromCLSID(new("870af99c-171d-4f9e-af0d-e63df40c2bc9"), true)!;
                client = Activator.CreateInstance(type)!;
                var policy = (IPolicyConfig)client;
                Marshal.ThrowExceptionForHR(policy.SetDefaultEndpoint(device.ID, (int)Role.Console));
                Marshal.ThrowExceptionForHR(policy.SetDefaultEndpoint(device.ID, (int)Role.Multimedia));
            }
            catch (Exception e)
            {
                throw new InvalidOperationException("Windows could not switch this device. Choose it in Sound settings.", e);
            }
            finally { if (client != null) Marshal.ReleaseComObject(client); }
        }
    }
}
