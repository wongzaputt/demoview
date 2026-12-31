using System.Runtime.InteropServices;
using DemoView.Interop;

namespace DemoView.Capture;

// Windows.Graphics.Capture of a whole screen, with the mouse pointer in it.
public sealed unsafe class ScreenSource : IFrameSource
{
    static readonly Guid IID_ItemInterop = new("3628E81B-3CAC-4C60-B7F4-23CE0E0C3356");
    static readonly Guid IID_Item = new("79C3F95B-31F7-4EC2-A464-632EF5D30760");
    static readonly Guid IID_PoolStatics2 = new("589B103F-6BBC-5DF5-A991-02E28B3B66D5");
    static readonly Guid IID_Session3 = new("F2CDD966-22AE-5EA1-9596-3A289344C3BE");
    static readonly Guid IID_Direct3DDevice = new("A37624AB-8D5F-4650-9D3E-9EAE3D9BC670");
    static readonly Guid IID_DxgiAccess = new("A9B3D012-3DF2-4EE3-B8D1-8695F457D3C1");
    static readonly Guid IID_Texture2D = new("6f15aaf2-d208-4e89-9ab4-489535d34f9c");

    [DllImport("d3d11.dll")] static extern int CreateDirect3D11DeviceFromDXGIDevice(nint dxgi, nint* device);

    [StructLayout(LayoutKind.Sequential)] struct Size32 { public int W, H; }

    readonly Gpu _gpu;
    nint _item, _pool, _session;

    public ScreenSource(Gpu gpu, nint monitor)
    {
        _gpu = gpu;
        try { Start(monitor); }
        catch { Dispose(); throw; }
    }

    void Start(nint monitor)
    {
        WinRt.Init();
        nint interop = 0, inspectable = 0, device = 0, statics = 0, p;
        try
        {
            interop = WinRt.Factory("Windows.Graphics.Capture.GraphicsCaptureItem", IID_ItemInterop);
            var iid = IID_Item;
            Com.Check(((delegate* unmanaged[Stdcall]<nint, nint, Guid*, nint*, int>)Com.Table(interop)[4])(interop, monitor, &iid, &p), "CreateForMonitor");
            _item = p;
            Size32 size;
            Com.Check(((delegate* unmanaged[Stdcall]<nint, Size32*, int>)Com.Table(_item)[7])(_item, &size), "Item.Size");
            _gpu.CreatePicture(size.W, size.H);

            Com.Check(CreateDirect3D11DeviceFromDXGIDevice(_gpu.DxgiDevice, &p), "CreateDirect3D11DeviceFromDXGIDevice");
            inspectable = p;
            device = Com.Query(inspectable, IID_Direct3DDevice);

            // Free-threaded: frames are fetched by the view loop, no message queue needed.
            statics = WinRt.Factory("Windows.Graphics.Capture.Direct3D11CaptureFramePool", IID_PoolStatics2);
            Com.Check(((delegate* unmanaged[Stdcall]<nint, nint, int, int, Size32, nint*, int>)Com.Table(statics)[6])
                (statics, device, (int)Gpu.FormatBgra8, 2, size, &p), "CreateFreeThreaded");
            _pool = p;
            Com.Check(((delegate* unmanaged[Stdcall]<nint, nint, nint*, int>)Com.Table(_pool)[10])(_pool, _item, &p), "CreateCaptureSession");
            _session = p;

            // Windows 11: no yellow border around the main screen.
            var s3 = Com.TryQuery(_session, IID_Session3);
            var hr = s3 == 0 ? -1 : ((delegate* unmanaged[Stdcall]<nint, byte, int>)Com.Table(s3)[7])(s3, 0);
            if (hr < 0) Log.Write($"The yellow capture border stays (0x{hr:X8})");
            Com.Release(ref s3);

            Com.Check(((delegate* unmanaged[Stdcall]<nint, int>)Com.Table(_session)[6])(_session), "StartCapture");
            Log.Write($"Capture started, {size.W}x{size.H}");
        }
        finally
        {
            Com.Release(ref statics); Com.Release(ref device); Com.Release(ref inspectable); Com.Release(ref interop);
        }
    }

    public bool Update()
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
            if (size.W != _gpu.PictureWidth || size.H != _gpu.PictureHeight)
                throw new ScreenChangedException($"The main screen is now {size.W}x{size.H}");
            Copy(newest);
            return true;
        }
        finally { WinRt.CloseAndRelease(ref newest); }
    }

    void Copy(nint frame)
    {
        nint surface = 0, access = 0, texture = 0;
        try
        {
            Com.Check(((delegate* unmanaged[Stdcall]<nint, nint*, int>)Com.Table(frame)[6])(frame, &surface), "Frame.Surface");
            access = Com.Query(surface, IID_DxgiAccess);
            var iid = IID_Texture2D;
            Com.Check(((delegate* unmanaged[Stdcall]<nint, Guid*, nint*, int>)Com.Table(access)[3])(access, &iid, &texture), "GetInterface");
            _gpu.CopyToPicture(texture);
        }
        finally { Com.Release(ref texture); Com.Release(ref access); Com.Release(ref surface); }
    }

    public void Dispose()
    {
        WinRt.CloseAndRelease(ref _session);
        WinRt.CloseAndRelease(ref _pool);
        Com.Release(ref _item);
    }
}

public sealed class ScreenChangedException(string message) : Exception(message);
