using System.Diagnostics;
using System.Runtime.InteropServices;
using DemoView.Interop;

namespace DemoView.Capture;

// One Windows.Graphics.Capture session: a whole screen or one window, with the
// mouse pointer in it.
public sealed unsafe class CaptureSession : IDisposable
{
    static readonly Guid IID_ItemInterop = new("3628E81B-3CAC-4C60-B7F4-23CE0E0C3356");
    static readonly Guid IID_Item = new("79C3F95B-31F7-4EC2-A464-632EF5D30760");
    static readonly Guid IID_PoolStatics2 = new("589B103F-6BBC-5DF5-A991-02E28B3B66D5");
    static readonly Guid IID_Session3 = new("F2CDD966-22AE-5EA1-9596-3A289344C3BE");
    static readonly Guid IID_Session6 = new("D7419236-BE20-5E9F-BCD6-C4E98FD6AFDC");
    static readonly Guid IID_Direct3DDevice = new("A37624AB-8D5F-4650-9D3E-9EAE3D9BC670");
    static readonly Guid IID_DxgiAccess = new("A9B3D012-3DF2-4EE3-B8D1-8695F457D3C1");
    static readonly Guid IID_Texture2D = new("6f15aaf2-d208-4e89-9ab4-489535d34f9c");

    [DllImport("d3d11.dll")] static extern int CreateDirect3D11DeviceFromDXGIDevice(nint dxgi, nint* device);

    [StructLayout(LayoutKind.Sequential)] struct Size32 { public int W, H; }

    nint _item, _pool, _session;
    readonly long _born = Stopwatch.GetTimestamp();
    int _ended;

    // At the start. A window may change it: see Next.
    public Size Size { get; private set; }
    // The largest picture that fits. Larger than a window at first, because a
    // window that grows sends no complete picture until something in it changes.
    public Size Room { get; private set; }

    // monitor or window, the other is 0.
    public CaptureSession(Gpu gpu, nint monitor, nint window, Size room = default) : this(gpu.DxgiDevice, monitor, window, room) { }

    CaptureSession(nint dxgi, nint monitor, nint window, Size room)
    {
        try { Start(dxgi, monitor, window, room); }
        catch { Close(); throw; }
    }

    // A window's capture, begun on a thread of its own: Windows may let the
    // caller wait, and the picture must go on.
    public static Task<CaptureSession> Open(Gpu gpu, nint window, Size room)
    {
        var dxgi = gpu.DxgiDevice;
        Marshal.AddRef(dxgi); // the Gpu may be gone before this is done
        return Task.Factory.StartNew(() =>
        {
            try { return new CaptureSession(dxgi, 0, window, room); }
            finally { Marshal.Release(dxgi); }
        }, CancellationToken.None, TaskCreationOptions.LongRunning, TaskScheduler.Default);
    }

    void Start(nint dxgi, nint monitor, nint window, Size room)
    {
        WinRt.Init();
        nint interop = 0, inspectable = 0, device = 0, statics = 0, p;
        try
        {
            interop = WinRt.Factory("Windows.Graphics.Capture.GraphicsCaptureItem", IID_ItemInterop);
            var iid = IID_Item;
            Com.Check(((delegate* unmanaged[Stdcall]<nint, nint, Guid*, nint*, int>)Com.Table(interop)[window != 0 ? 3 : 4])
                (interop, window != 0 ? window : monitor, &iid, &p), window != 0 ? "CreateForWindow" : "CreateForMonitor");
            _item = p;
            Size32 size;
            Com.Check(((delegate* unmanaged[Stdcall]<nint, Size32*, int>)Com.Table(_item)[7])(_item, &size), "Item.Size");
            Size = new Size(size.W, size.H);
            Room = new Size(Math.Max(Math.Max(1, size.W), room.Width), Math.Max(Math.Max(1, size.H), room.Height));
            size = new Size32 { W = Room.Width, H = Room.Height };

            Com.Check(CreateDirect3D11DeviceFromDXGIDevice(dxgi, &p), "CreateDirect3D11DeviceFromDXGIDevice");
            inspectable = p;
            device = Com.Query(inspectable, IID_Direct3DDevice);

            // Free-threaded: frames are fetched by the view loop, no message queue needed.
            statics = WinRt.Factory("Windows.Graphics.Capture.Direct3D11CaptureFramePool", IID_PoolStatics2);
            Com.Check(((delegate* unmanaged[Stdcall]<nint, nint, int, int, Size32, nint*, int>)Com.Table(statics)[6])
                (statics, device, (int)Gpu.FormatBgra8, 2, size, &p), "CreateFreeThreaded");
            _pool = p;
            Com.Check(((delegate* unmanaged[Stdcall]<nint, nint, nint*, int>)Com.Table(_pool)[10])(_pool, _item, &p), "CreateCaptureSession");
            _session = p;

            // Windows 11: no yellow border around what is captured.
            var s3 = Com.TryQuery(_session, IID_Session3);
            var hr = s3 == 0 ? -1 : ((delegate* unmanaged[Stdcall]<nint, byte, int>)Com.Table(s3)[7])(s3, 0);
            if (hr < 0) Log.Write($"The yellow capture border stays (0x{hr:X8})");
            Com.Release(ref s3);

            // Windows 11 24H2 takes menus along by itself; WindowSource adds the
            // rest, and does it alone on an older Windows.
            if (window != 0)
            {
                var s6 = Com.TryQuery(_session, IID_Session6);
                if (s6 != 0) ((delegate* unmanaged[Stdcall]<nint, byte, int>)Com.Table(s6)[7])(s6, 1);
                Com.Release(ref s6);
            }

            Com.Check(((delegate* unmanaged[Stdcall]<nint, int>)Com.Table(_session)[6])(_session), "StartCapture");
        }
        finally
        {
            Com.Release(ref statics); Com.Release(ref device); Com.Release(ref inspectable); Com.Release(ref interop);
        }
    }

    // Hands over the newest frame: a texture, and how much of it (from the top
    // left) is filled. False = nothing new.
    public bool Next(Action<nint, Size> use)
    {
        nint newest = 0;
        try
        {
            while (true)
            {
                nint f = 0;
                Com.Check(((delegate* unmanaged[Stdcall]<nint, nint*, int>)Com.Table(_pool)[7])(_pool, &f), "TryGetNextFrame");
                if (f == 0) break;
                WinRt.CloseAndRelease(ref newest);
                newest = f;
            }
            if (newest == 0) return false;

            Size32 size;
            Com.Check(((delegate* unmanaged[Stdcall]<nint, Size32*, int>)Com.Table(newest)[8])(newest, &size), "ContentSize");
            nint surface = 0, access = 0, texture = 0;
            try
            {
                Com.Check(((delegate* unmanaged[Stdcall]<nint, nint*, int>)Com.Table(newest)[6])(newest, &surface), "Frame.Surface");
                access = Com.Query(surface, IID_DxgiAccess);
                var iid = IID_Texture2D;
                Com.Check(((delegate* unmanaged[Stdcall]<nint, Guid*, nint*, int>)Com.Table(access)[3])(access, &iid, &texture), "GetInterface");
                use(texture, new Size(size.W, size.H));
            }
            finally { Com.Release(ref texture); Com.Release(ref access); Com.Release(ref surface); }
            return true;
        }
        finally { WinRt.CloseAndRelease(ref newest); }
    }

    // Ending a capture can wait in Windows for ever. Seen with windows that are
    // there for a moment, such as tips: about one in a hundred. So it is done on
    // a thread of its own, which may stay stuck, and not right after the start.
    public void Dispose()
    {
        if (Interlocked.Exchange(ref _ended, 1) != 0) return;
        var end = new Thread(() =>
        {
            WinRt.Init();
            var wait = 1000 - Stopwatch.GetElapsedTime(_born).TotalMilliseconds;
            if (wait > 0) Thread.Sleep((int)wait);
            Close();
        }) { IsBackground = true, Name = "end capture" };
        end.Start();
    }

    void Close()
    {
        WinRt.CloseAndRelease(ref _session);
        WinRt.CloseAndRelease(ref _pool);
        Com.Release(ref _item);
    }
}
