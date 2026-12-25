using System.Runtime.InteropServices;
using System.Runtime.InteropServices.WindowsRuntime;
using global::Windows.Graphics;
using global::Windows.Graphics.Capture;
using global::Windows.Graphics.DirectX;
using global::Windows.Graphics.DirectX.Direct3D11;
using WinRT;
using Deskori.Core;

namespace Deskori.Windows;

/// <summary>
/// The live picture of one display or window, kept on the graphics card. Windows sends a picture only when something changed,
/// so the last one is kept and drawn whenever the recording needs a frame. Safe from every thread.
/// </summary>
internal sealed class ScreenPictures : IDisposable
{
    // Only the few Direct3D calls needed here, each found by its place in the interface, which never changes.
    private static T Call<T>(nint com, int slot) where T : Delegate =>
        Marshal.GetDelegateForFunctionPointer<T>(Marshal.ReadIntPtr(Marshal.ReadIntPtr(com), slot * nint.Size));
    private static nint As(nint com, string id)
    {
        var guid = new Guid(id);
        Marshal.ThrowExceptionForHR(Marshal.QueryInterface(com, in guid, out nint found));
        return found;
    }
    private static void Free(ref nint com) { if (com != 0) Marshal.Release(com); com = 0; }

    [StructLayout(LayoutKind.Sequential)] private struct TextureShape { public int Width, Height, Mips, Slices, Format, Samples, Quality, Usage, Bind, Access, Misc; }
    [StructLayout(LayoutKind.Sequential)] private struct View { public nint Data; public int Row, Slice; }
    [StructLayout(LayoutKind.Sequential)] private struct Box { public int Left, Top, Front, Right, Bottom, Back; }
    [StructLayout(LayoutKind.Sequential)] private struct Rect { public int Left, Top, Right, Bottom; }
    [StructLayout(LayoutKind.Sequential)] private struct Content { public int Format, InRate, InBase, InWidth, InHeight, OutRate, OutBase, OutWidth, OutHeight, Usage; }
    [StructLayout(LayoutKind.Sequential)] private struct InView { public int Code, Dimension, Mip, Slice; }
    [StructLayout(LayoutKind.Sequential)] private struct OutView { public int Dimension, Mip, Slice, Slices; }
    [StructLayout(LayoutKind.Sequential)] private struct Layer { public int Enable, Index, Field, Past, Future; public nint PastViews, View, FutureViews, PastRight, Right, FutureRight; }

    private delegate int CreateTexture(nint self, in TextureShape shape, nint data, out nint texture);
    private delegate int CreateTarget(nint self, nint texture, nint shape, out nint view);
    private delegate void GetContext(nint self, out nint context);
    private delegate int GetReason(nint self);
    private delegate void CopyPart(nint self, nint to, int toPart, int x, int y, int z, nint from, int fromPart, in Box area);
    private delegate int Open(nint self, nint texture, int part, int how, int flags, out View view);
    private delegate void Shut(nint self, nint texture, int part);
    private delegate void ClearTarget(nint self, nint view, [In] float[] color);
    private delegate int Protect(nint self, int on);
    private delegate int GetNative(nint self, in Guid kind, out nint found);
    private delegate int CreateList(nint self, in Content shape, out nint list);
    private delegate int CreateScaler(nint self, nint list, int rate, out nint scaler);
    private delegate int CreateIn(nint self, nint texture, nint list, in InView shape, out nint view);
    private delegate int CreateOut(nint self, nint texture, nint list, in OutView shape, out nint view);
    private delegate void SetArea(nint self, nint scaler, int stream, int on, in Rect area);
    private delegate void SetPlain(nint self, nint scaler, int stream, int on);
    private delegate int Scale(nint self, nint scaler, nint view, int frame, int streams, in Layer layer);
    private delegate int ItemFor(nint self, nint target, in Guid kind, out nint item);

    [DllImport("d3d11.dll")] private static extern int D3D11CreateDevice(nint adapter, int driver, nint software, int flags, nint levels, int count, int version, out nint device, out int level, nint context);
    [DllImport("d3d11.dll")] private static extern int CreateDirect3D11DeviceFromDXGIDevice(nint dxgi, out nint device);
    [DllImport("combase.dll")] private static extern int WindowsCreateString([MarshalAs(UnmanagedType.LPWStr)] string text, int length, out nint made);
    [DllImport("combase.dll")] private static extern int WindowsDeleteString(nint text);
    [DllImport("combase.dll")] private static extern int RoGetActivationFactory(nint name, in Guid kind, out nint factory);

    private const string Resource = "dc8e63f3-d12b-4952-b47b-5e45026a862d", Texture = "6f15aaf2-d208-4e89-9ab4-489535d34f9c", DxgiDevice = "54ec77fa-1377-44e6-8c32-88fd5f44c84c",
        Threads = "9b7e4e00-342c-4106-a19f-4f2704f689f0", Access = "a9b3d012-3df2-4ee3-b8d1-8695f457d3c1",
        VideoDevice = "10ec4d5b-975a-4689-b9e4-d0aac30fe333", VideoContext = "61f21c45-3c0e-4a74-9cea-67100d9ad5e4";

    /// <summary>One frame on its way to the encoder.</summary>
    public sealed class Frame
    {
        internal byte[] Data = [];
        public global::Windows.Storage.Streams.IBuffer Buffer => Data.AsBuffer();
        internal volatile bool Busy;
        public void Done() => Busy = false;
    }

    private nint device, context, last, canvas, paint, shelf, videoDevice, videoContext, list, scaler, input;
    private IDirect3DDevice? shared;
    private GraphicsCaptureItem item = null!;
    private Direct3D11CaptureFramePool? pool;
    private GraphicsCaptureSession? session;
    private readonly Rectangle? area;
    private readonly List<Frame> frames = [];
    private readonly object gate = new();
    private SizeInt32 size, lastSize;
    private bool closed;

    public Size Size { get; private set; }
    public bool Ready { get { lock (gate) return last != 0; } }
    public Exception? Error { get; private set; }
    /// <summary>The window was closed or the display is gone.</summary>
    public event Action? Gone;

    private ScreenPictures(nint target, bool window, Rectangle? area, bool pointer)
    {
        this.area = area;
        try
        {
            const int Bgra = 0x20, Video = 0x800;
            if (D3D11CreateDevice(0, 1, 0, Bgra | Video, 0, 0, 7, out device, out _, 0) < 0 && D3D11CreateDevice(0, 1, 0, Bgra, 0, 0, 7, out device, out _, 0) < 0)
                Marshal.ThrowExceptionForHR(D3D11CreateDevice(0, 5, 0, Bgra, 0, 0, 7, out device, out _, 0)); // no graphics card
            Call<GetContext>(device, 40)(device, out context);
            nint threads = As(context, Threads);
            Call<Protect>(threads, 5)(threads, 1);
            Free(ref threads);
            nint dxgi = As(device, DxgiDevice), made = 0;
            try { Marshal.ThrowExceptionForHR(CreateDirect3D11DeviceFromDXGIDevice(dxgi, out made)); shared = MarshalInspectable<IDirect3DDevice>.FromAbi(made); }
            finally { Free(ref made); Free(ref dxgi); }

            item = Item(target, window);
            size = item.Size;
            if (size.Width < 1 || size.Height < 1) throw new InvalidOperationException("There is nothing to record there.");
            var spot = area is { } part ? Rectangle.Intersect(part, new(0, 0, size.Width, size.Height)) : new(0, 0, size.Width, size.Height);
            if (spot.Width < 1 || spot.Height < 1) throw new InvalidOperationException("There is nothing to record there.");
            var fit = Recordings.Fit(spot.Width, spot.Height);
            Size = new(fit.Width, fit.Height);
            pool = Direct3D11CaptureFramePool.CreateFreeThreaded(shared, DirectXPixelFormat.B8G8R8A8UIntNormalized, 2, size);
            pool.FrameArrived += Arrived;
            session = pool.CreateCaptureSession(item);
            if (!pointer) session.IsCursorCaptureEnabled = false;
            item.Closed += Closed;
        }
        catch { Dispose(); throw; }
    }

    private void Closed(GraphicsCaptureItem _, object __) => Gone?.Invoke();
    public static bool Supported => GraphicsCaptureSession.IsSupported();
    public static ScreenPictures OfWindow(nint window, bool pointer) => new(window, true, null, pointer);
    /// <param name="area">Part of the display, counted from its own corner.</param>
    public static ScreenPictures OfDisplay(nint display, Rectangle? area, bool pointer) => new(display, false, area, pointer);
    public void Start() => session!.StartCapture();

    private static GraphicsCaptureItem Item(nint target, bool window)
    {
        Marshal.ThrowExceptionForHR(WindowsCreateString("Windows.Graphics.Capture.GraphicsCaptureItem", 44, out nint name));
        nint factory = 0, found = 0;
        try
        {
            Marshal.ThrowExceptionForHR(RoGetActivationFactory(name, new Guid("3628e81b-3cac-4c60-b7f4-23ce0e0c3356"), out factory));
            if (Call<ItemFor>(factory, window ? 3 : 4)(factory, target, new Guid("79c3f95b-31f7-4ec2-a464-632ef5d30760"), out found) < 0)
                throw new InvalidOperationException(window ? "Windows does not let apps record that window." : "That screen is no longer connected.");
            return MarshalInspectable<GraphicsCaptureItem>.FromAbi(found);
        }
        finally { Free(ref found); Free(ref factory); WindowsDeleteString(name); }
    }

    private static TextureShape Shape(int width, int height) => new() { Width = width, Height = height, Mips = 1, Slices = 1, Format = 87, Samples = 1, Bind = 0x20 | 0x8 };
    private nint Make(int width, int height)
    {
        Check(Call<CreateTexture>(device, 5)(device, Shape(width, height), 0, out nint made));
        return made;
    }
    private void Check(int result)
    {
        if (result >= 0) return;
        if (device != 0 && Call<GetReason>(device, 39)(device) < 0) throw new InvalidOperationException("The graphics card was reset.");
        Marshal.ThrowExceptionForHR(result);
    }

    private void Arrived(Direct3D11CaptureFramePool sender, object _)
    {
        lock (gate)
        {
            if (closed) return;
            try
            {
                SizeInt32 now;
                using (var frame = sender.TryGetNextFrame())
                {
                    if (frame == null) return;
                    now = frame.ContentSize;
                    // Never larger than the texture: right after a change the old one is still in use.
                    var part = new SizeInt32 { Width = Math.Min(now.Width, size.Width), Height = Math.Min(now.Height, size.Height) };
                    if (part.Width < 1 || part.Height < 1) return;
                    if (last == 0 || part != lastSize)
                    {
                        FreeScaler();
                        Free(ref last);
                        last = Make(part.Width, part.Height);
                        lastSize = part;
                    }
                    nint native = ((IWinRTObject)frame.Surface).NativeObject.ThisPtr, access = As(native, Access), texture = 0;
                    try
                    {
                        Marshal.ThrowExceptionForHR(Call<GetNative>(access, 3)(access, new Guid(Texture), out texture));
                        Copy(last, 0, 0, texture, new(0, 0, part.Width, part.Height));
                    }
                    finally { Free(ref texture); Free(ref access); }
                }
                if (now == size || now.Width < 1 || now.Height < 1) return;
                size = now;
                sender.Recreate(shared, DirectXPixelFormat.B8G8R8A8UIntNormalized, 2, size);
            }
            catch (Exception e) { Error ??= e; }
        }
    }

    private void Copy(nint to, int x, int y, nint from, Rectangle part) =>
        Call<CopyPart>(context, 46)(context, to, 0, x, y, 0, from, 0, new Box { Left = part.Left, Top = part.Top, Right = part.Right, Bottom = part.Bottom, Back = 1 });

    /// <summary>The newest picture as a frame of the recording, or null while the encoder still holds all of them.</summary>
    public Frame? Draw()
    {
        lock (gate)
        {
            if (Error != null) throw Error;
            if (closed || last == 0) return null;
            var frame = frames.FirstOrDefault(f => !f.Busy);
            if (frame == null)
            {
                if (frames.Count >= 8) return null;
                frames.Add(frame = new() { Data = GC.AllocateUninitializedArray<byte>(Size.Width * Size.Height * 4, true) });
            }
            if (canvas == 0)
            {
                canvas = Make(Size.Width, Size.Height);
                Check(Call<CreateTarget>(device, 9)(device, canvas, 0, out paint));
                var shape = Shape(Size.Width, Size.Height) with { Usage = 3, Bind = 0, Access = 0x20000 };
                Check(Call<CreateTexture>(device, 5)(device, shape, 0, out shelf));
            }
            var whole = new Rectangle(0, 0, lastSize.Width, lastSize.Height);
            var part = area is { } wanted ? Rectangle.Intersect(wanted, whole) : whole;
            if (part.Width - Size.Width is not (0 or 1) || part.Height - Size.Height is not (0 or 1)) Call<ClearTarget>(context, 50)(context, paint, [0, 0, 0, 1]);
            if (part.Width < 1 || part.Height < 1) return Read(frame);
            // A window that became smaller stays sharp in the middle, one that became larger is made to fit.
            if (part.Width <= Size.Width + 1 && part.Height <= Size.Height + 1)
            {
                part = part with { Width = Math.Min(part.Width, Size.Width), Height = Math.Min(part.Height, Size.Height) };
                Copy(canvas, (Size.Width - part.Width) / 2, (Size.Height - part.Height) / 2, last, part);
            }
            else Shrink(canvas, part);
            return Read(frame);
        }
    }

    /// <summary>Hands the picture over in normal memory. Sharing it on the graphics card looks quicker, but with some drivers the encoder then sees old or empty pictures.</summary>
    private Frame Read(Frame frame)
    {
        Copy(shelf, 0, 0, canvas, new(Point.Empty, Size));
        Check(Call<Open>(context, 14)(context, shelf, 0, 1, 0, out var view));
        int row = Size.Width * 4;
        for (int y = 0; y < Size.Height; y++) Marshal.Copy(view.Data + y * view.Row, frame.Data, y * row, row);
        Call<Shut>(context, 15)(context, shelf, 0);
        return frame;
    }

    private void Shrink(nint to, Rectangle part)
    {
        if (scaler == 0)
        {
            if (videoDevice == 0) { videoDevice = As(device, VideoDevice); videoContext = As(context, VideoContext); }
            var shape = new Content { InRate = 60, InBase = 1, InWidth = lastSize.Width, InHeight = lastSize.Height, OutRate = 60, OutBase = 1, OutWidth = Size.Width, OutHeight = Size.Height, Usage = 0 };
            Check(Call<CreateList>(videoDevice, 10)(videoDevice, shape, out list));
            Check(Call<CreateScaler>(videoDevice, 4)(videoDevice, list, 0, out scaler));
            Check(Call<CreateIn>(videoDevice, 8)(videoDevice, last, list, new InView { Dimension = 1 }, out input));
            Call<SetPlain>(videoContext, 37)(videoContext, scaler, 0, 0); // no "improvements" by the driver
        }
        double by = Math.Min((double)Size.Width / part.Width, (double)Size.Height / part.Height);
        int w = Math.Max(1, (int)Math.Round(part.Width * by)), h = Math.Max(1, (int)Math.Round(part.Height * by)), x = (Size.Width - w) / 2, y = (Size.Height - h) / 2;
        Call<SetArea>(videoContext, 30)(videoContext, scaler, 0, 1, new Rect { Left = part.Left, Top = part.Top, Right = part.Right, Bottom = part.Bottom });
        Call<SetArea>(videoContext, 31)(videoContext, scaler, 0, 1, new Rect { Left = x, Top = y, Right = x + w, Bottom = y + h });
        Check(Call<CreateOut>(videoDevice, 9)(videoDevice, to, list, new OutView { Dimension = 1 }, out nint output));
        try { Check(Call<Scale>(videoContext, 53)(videoContext, scaler, output, 0, 1, new Layer { Enable = 1, View = input })); }
        finally { Free(ref output); }
    }
    private void FreeScaler() { Free(ref input); Free(ref scaler); Free(ref list); }

    /// <summary>No new pictures. Frames the encoder still holds stay valid until <see cref="Dispose"/>.</summary>
    public void Stop()
    {
        lock (gate) { if (closed) return; closed = true; }
        // Outside the lock, because a picture may be arriving on another thread right now.
        if (item != null) item.Closed -= Closed; // Windows would otherwise keep all of this in memory
        if (pool != null) pool.FrameArrived -= Arrived;
        session?.Dispose();
        pool?.Dispose();
    }

    public void Dispose()
    {
        Stop();
        lock (gate)
        {
            frames.Clear();
            FreeScaler();
            Free(ref last); Free(ref paint); Free(ref canvas); Free(ref shelf); Free(ref videoContext); Free(ref videoDevice); Free(ref context);
            shared?.Dispose();
            shared = null;
            Free(ref device);
        }
    }
}
