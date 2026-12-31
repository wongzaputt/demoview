using System.Runtime.InteropServices;
using System.Text;

namespace DemoView.Interop;

[StructLayout(LayoutKind.Sequential)]
public struct TextureDesc
{
    public uint Width, Height, MipLevels, ArraySize, Format, SampleCount, SampleQuality, Usage, BindFlags, CpuAccess, Misc;
}

// The little of Direct3D 11 this program needs: one picture (the main screen)
// drawn on one swap chain (the extra screen). Used from one thread only.
public sealed unsafe class Gpu : IDisposable
{
    public const uint FormatBgra8 = 87; // DXGI_FORMAT_B8G8R8A8_UNORM

    static readonly Guid IID_Texture2D = new("6f15aaf2-d208-4e89-9ab4-489535d34f9c");
    static readonly Guid IID_DxgiDevice1 = new("77db970f-6276-48ba-ba28-070143b4392c");
    static readonly Guid IID_DxgiFactory2 = new("50c83a1c-e072-4c48-87b0-3630fa36a6d0");
    static readonly Guid IID_Multithread = new("9b7e4e00-342c-4106-a19f-4f2704f689f0");

    [DllImport("d3d11.dll")]
    static extern int D3D11CreateDevice(nint adapter, int driverType, nint software, uint flags, nint levels, uint nLevels,
        uint sdk, nint* device, int* level, nint* context);
    [DllImport("d3dcompiler_47.dll")]
    static extern int D3DCompile(byte* src, nint size, nint name, nint defines, nint include,
        [MarshalAs(UnmanagedType.LPStr)] string entry, [MarshalAs(UnmanagedType.LPStr)] string target,
        uint flags1, uint flags2, nint* code, nint* errors);

    [StructLayout(LayoutKind.Sequential)]
    struct SwapChainDesc { public uint W, H, Format; public int Stereo; public uint SampleCount, SampleQuality, Usage, Buffers, Scaling, Effect, Alpha, Flags; }
    [StructLayout(LayoutKind.Sequential)]
    struct BufferDesc { public uint Bytes, Usage, Bind, Cpu, Misc, Stride; }
    [StructLayout(LayoutKind.Sequential)]
    struct SamplerDesc { public uint Filter, U, V, W; public float LodBias; public uint MaxAniso, Compare; public float B0, B1, B2, B3, MinLod, MaxLod; }
    [StructLayout(LayoutKind.Sequential)]
    struct Viewport { public float X, Y, W, H, Near, Far; }
    [StructLayout(LayoutKind.Sequential)]
    struct Part { public float U, V, UW, VH; }

    // One triangle that covers the viewport; "part" picks the piece of the picture.
    const string Shader = """
        cbuffer C : register(b0) { float4 part; };
        Texture2D pic : register(t0);
        SamplerState smp : register(s0);
        struct P { float4 pos : SV_Position; float2 uv : TEXCOORD0; };
        P vs(uint id : SV_VertexID)
        {
            float2 t = float2((id << 1) & 2, id & 2);
            P o;
            o.pos = float4(t.x * 2 - 1, 1 - t.y * 2, 0, 1);
            o.uv = part.xy + t * part.zw;
            return o;
        }
        // For the small mirror: the average of 4x4 points, so that text does not flicker.
        float4 small(P i) : SV_Target
        {
            float2 size = float2(ddx(i.uv.x), ddy(i.uv.y));
            float3 sum = 0;
            [unroll] for (int y = 0; y < 4; y++)
                [unroll] for (int x = 0; x < 4; x++)
                    sum += pic.SampleLevel(smp, i.uv + ((float2(x, y) + 0.5) / 4 - 0.5) * size, 0).rgb;
            return float4(sum / 16, 1);
        }
        float4 ps(P i) : SV_Target { return float4(pic.Sample(smp, i.uv).rgb, 1); }
        """;

    nint _device, _context, _dxgi, _swap, _target, _vs, _ps, _constants, _sharp, _smooth, _picture, _pictureView, _frozen, _frozenView;
    nint _mirror, _mirrorTarget, _psSmall;
    int _width, _height, _mirrorScale;

    public nint DxgiDevice => _dxgi;
    public int PictureWidth { get; private set; }
    public int PictureHeight { get; private set; }

    public Gpu(nint window, int width, int height)
    {
        try { Create(window, width, height); }
        catch { Dispose(); throw; }
    }

    void Create(nint window, int width, int height)
    {
        nint device = 0, context = 0;
        const uint bgraSupport = 0x20;
        var hr = D3D11CreateDevice(0, 1, 0, bgraSupport, 0, 0, 7, &device, null, &context); // the graphics card
        if (hr < 0)
        {
            Log.Write($"No graphics card device (0x{hr:X8}), drawing on the CPU (WARP)");
            Com.Check(D3D11CreateDevice(0, 5, 0, bgraSupport, 0, 0, 7, &device, null, &context), "D3D11CreateDevice");
        }
        _device = device; _context = context;

        // Windows.Graphics.Capture copies into our textures on a thread of its own.
        var mt = Com.TryQuery(_context, IID_Multithread);
        if (mt != 0)
        {
            ((delegate* unmanaged[Stdcall]<nint, int, int>)Com.Table(mt)[5])(mt, 1);
            Com.Release(ref mt);
        }

        _dxgi = Com.Query(_device, IID_DxgiDevice1);
        ((delegate* unmanaged[Stdcall]<nint, uint, int>)Com.Table(_dxgi)[12])(_dxgi, 1); // at most one frame waiting

        (_width, _height) = (width, height);
        (_swap, _target) = CreateSwapChain(window, width, height);
        CreatePipeline();
    }

    (nint swap, nint target) CreateSwapChain(nint window, int width, int height)
    {
        nint adapter = 0, factory = 0, swap = 0, back = 0, target = 0;
        try
        {
            Com.Check(((delegate* unmanaged[Stdcall]<nint, nint*, int>)Com.Table(_dxgi)[7])(_dxgi, &adapter), "GetAdapter");
            var iid = IID_DxgiFactory2;
            Com.Check(((delegate* unmanaged[Stdcall]<nint, Guid*, nint*, int>)Com.Table(adapter)[6])(adapter, &iid, &factory), "GetParent");
            var d = new SwapChainDesc
            {
                W = (uint)width, H = (uint)height, Format = FormatBgra8, SampleCount = 1,
                Usage = 0x20,   // render target
                Buffers = 2,
                Scaling = 0,    // stretched to the window: the preview and the mirror differ in size
                Effect = 4,     // flip discard
                Alpha = 3,      // ignore
            };
            Com.Check(((delegate* unmanaged[Stdcall]<nint, nint, nint, SwapChainDesc*, void*, nint, nint*, int>)Com.Table(factory)[15])
                (factory, _device, window, &d, null, 0, &swap), "CreateSwapChainForHwnd");
            iid = IID_Texture2D;
            Com.Check(((delegate* unmanaged[Stdcall]<nint, uint, Guid*, nint*, int>)Com.Table(swap)[9])(swap, 0, &iid, &back), "GetBuffer");
            Com.Check(((delegate* unmanaged[Stdcall]<nint, nint, void*, nint*, int>)Com.Table(_device)[9])(_device, back, null, &target), "CreateRenderTargetView");
            return (swap, target);
        }
        catch { Com.Release(ref swap); throw; }
        finally { Com.Release(ref back); Com.Release(ref factory); Com.Release(ref adapter); }
    }

    // A second, small window that shows the same as the extra screen. 0 = none.
    // The audience's picture matters more: a mirror that fails is only logged.
    public void SetMirror(nint window)
    {
        if (_mirror != 0)
        {
            Com.Release(ref _mirrorTarget); Com.Release(ref _mirror);
            ((delegate* unmanaged[Stdcall]<nint, void>)Com.Table(_context)[110])(_context); // ClearState
            ((delegate* unmanaged[Stdcall]<nint, void>)Com.Table(_context)[111])(_context); // Flush: the window is free again
        }
        if (window == 0) return;
        _mirrorScale = Math.Max(1, (int)Math.Round(_width / 960.0));
        try { (_mirror, _mirrorTarget) = CreateSwapChain(window, _width / _mirrorScale, _height / _mirrorScale); }
        catch (COMException e) { Log.Write("No mirror on the main screen: " + e.Message); }
    }

    void CreatePipeline()
    {
        nint p;
        var code = Compile("vs", "vs_4_0");
        try
        {
            Com.Check(((delegate* unmanaged[Stdcall]<nint, nint, nint, nint, nint*, int>)Com.Table(_device)[12])(_device, BlobData(code), BlobSize(code), 0, &p), "CreateVertexShader");
            _vs = p;
        }
        finally { Com.Release(ref code); }
        _ps = PixelShader("ps");
        _psSmall = PixelShader("small");

        var b = new BufferDesc { Bytes = (uint)sizeof(Part), Bind = 4 }; // constant buffer
        Com.Check(((delegate* unmanaged[Stdcall]<nint, BufferDesc*, void*, nint*, int>)Com.Table(_device)[3])(_device, &b, null, &p), "CreateBuffer");
        _constants = p;
        _sharp = Sampler(0);     // nearest pixel
        _smooth = Sampler(0x15); // linear
    }

    nint PixelShader(string entry)
    {
        nint p, code = Compile(entry, "ps_4_0");
        try { Com.Check(((delegate* unmanaged[Stdcall]<nint, nint, nint, nint, nint*, int>)Com.Table(_device)[15])(_device, BlobData(code), BlobSize(code), 0, &p), "CreatePixelShader"); }
        finally { Com.Release(ref code); }
        return p;
    }

    nint Sampler(uint filter)
    {
        nint p;
        var s = new SamplerDesc { Filter = filter, U = 3, V = 3, W = 3, MaxAniso = 1, Compare = 1, MaxLod = float.MaxValue }; // clamp
        Com.Check(((delegate* unmanaged[Stdcall]<nint, SamplerDesc*, nint*, int>)Com.Table(_device)[23])(_device, &s, &p), "CreateSamplerState");
        return p;
    }

    static nint Compile(string entry, string target)
    {
        nint code = 0, errors = 0;
        var src = Encoding.ASCII.GetBytes(Shader);
        int hr;
        fixed (byte* s = src) hr = D3DCompile(s, src.Length, 0, 0, 0, entry, target, 0, 0, &code, &errors);
        var text = errors != 0 ? Marshal.PtrToStringAnsi(BlobData(errors)) : "";
        Com.Release(ref errors);
        Com.Check(hr, "D3DCompile " + text);
        return code;
    }

    static nint BlobData(nint b) => ((delegate* unmanaged[Stdcall]<nint, nint>)Com.Table(b)[3])(b);
    static nint BlobSize(nint b) => ((delegate* unmanaged[Stdcall]<nint, nint>)Com.Table(b)[4])(b);

    // The picture that is drawn: our own copy of the main screen, so a captured
    // frame goes back to Windows at once and the view can move without a new one.
    public void CreatePicture(int width, int height)
    {
        Unfreeze();
        Com.Release(ref _pictureView); Com.Release(ref _picture);
        (_picture, _pictureView) = NewTexture(width, height);
        PictureWidth = width; PictureHeight = height;
    }

    (nint texture, nint view) NewTexture(int width, int height)
    {
        nint texture, view;
        var d = new TextureDesc { Width = (uint)width, Height = (uint)height, MipLevels = 1, ArraySize = 1, Format = FormatBgra8, SampleCount = 1, BindFlags = 8 }; // shader resource
        Com.Check(((delegate* unmanaged[Stdcall]<nint, TextureDesc*, void*, nint*, int>)Com.Table(_device)[5])(_device, &d, null, &texture), "CreateTexture2D");
        var hr = ((delegate* unmanaged[Stdcall]<nint, nint, void*, nint*, int>)Com.Table(_device)[7])(_device, texture, null, &view);
        if (hr < 0) Com.Release(ref texture);
        Com.Check(hr, "CreateShaderResourceView");
        return (texture, view);
    }

    // From now on a copy of the picture is drawn (or black), while the picture
    // itself goes on being updated. So Unfreeze shows the present at once.
    public void Freeze(bool black)
    {
        Unfreeze();
        (_frozen, _frozenView) = NewTexture(PictureWidth, PictureHeight);
        if (black) Fill(_frozen, new uint[PictureWidth * PictureHeight]);
        else Copy(_frozen, _picture);
    }

    public void Unfreeze() { Com.Release(ref _frozenView); Com.Release(ref _frozen); }

    // texture: an ID3D11Texture2D of the same size and format as the picture.
    public void CopyToPicture(nint texture) => Copy(_picture, texture);

    void Copy(nint to, nint from) =>
        ((delegate* unmanaged[Stdcall]<nint, nint, nint, void>)Com.Table(_context)[47])(_context, to, from);

    public void FillPicture(uint[] bgra) => Fill(_picture, bgra);

    void Fill(nint texture, uint[] bgra)
    {
        fixed (uint* data = bgra)
            ((delegate* unmanaged[Stdcall]<nint, nint, uint, void*, void*, uint, uint, void>)Com.Table(_context)[48])
                (_context, texture, 0, null, data, (uint)PictureWidth * 4, 0);
    }

    // Draws the view and waits for the screen's refresh. False = the window
    // cannot be seen right now (locked PC, screen off).
    public bool Draw(in View v)
    {
        // Whole-number zoom: nearest pixel keeps text sharp. In between: smooth.
        var sampler = Math.Abs(v.Zoom - Math.Round(v.Zoom)) < 0.001 ? _sharp : _smooth;
        Render(v, _target, 1, _ps, sampler);
        var hr = Present(_swap, 1);
        Com.Check(hr, "Present"); // the graphics card was removed or reset
        if (_mirror != 0)
        {
            Render(v, _mirrorTarget, _mirrorScale, _psSmall, _smooth);
            Present(_mirror, 0); // does not wait: the extra screen sets the pace
        }
        const int occluded = 0x087A0001;
        return hr != occluded;
    }

    static int Present(nint swap, uint interval) => ((delegate* unmanaged[Stdcall]<nint, uint, uint, int>)Com.Table(swap)[8])(swap, interval, 0);

    void Render(in View v, nint target, float scale, nint shader, nint sampler)
    {
        var c = _context;
        var t = Com.Table(c);
        var part = new Part
        {
            U = (float)(v.SrcX / PictureWidth), V = (float)(v.SrcY / PictureHeight),
            UW = (float)(v.SrcW / PictureWidth), VH = (float)(v.SrcH / PictureHeight),
        };
        ((delegate* unmanaged[Stdcall]<nint, nint, uint, void*, void*, uint, uint, void>)t[48])(c, _constants, 0, null, &part, 0, 0);

        var black = stackalloc float[4] { 0, 0, 0, 1 };
        nint constants = _constants, pic = _frozenView != 0 ? _frozenView : _pictureView;
        var vp = new Viewport { X = v.DstX / scale, Y = v.DstY / scale, W = v.DstW / scale, H = v.DstH / scale, Far = 1 };

        // A flip-model swap chain lets go of the target at every Present, so it is set each time.
        ((delegate* unmanaged[Stdcall]<nint, uint, nint*, nint, void>)t[33])(c, 1, &target, 0);
        ((delegate* unmanaged[Stdcall]<nint, nint, float*, void>)t[50])(c, target, black);
        ((delegate* unmanaged[Stdcall]<nint, uint, Viewport*, void>)t[44])(c, 1, &vp);
        ((delegate* unmanaged[Stdcall]<nint, int, void>)t[24])(c, 4); // triangle list
        ((delegate* unmanaged[Stdcall]<nint, nint, nint*, uint, void>)t[11])(c, _vs, null, 0);
        ((delegate* unmanaged[Stdcall]<nint, uint, uint, nint*, void>)t[7])(c, 0, 1, &constants);
        ((delegate* unmanaged[Stdcall]<nint, nint, nint*, uint, void>)t[9])(c, shader, null, 0);
        ((delegate* unmanaged[Stdcall]<nint, uint, uint, nint*, void>)t[8])(c, 0, 1, &pic);
        ((delegate* unmanaged[Stdcall]<nint, uint, uint, nint*, void>)t[10])(c, 0, 1, &sampler);
        ((delegate* unmanaged[Stdcall]<nint, uint, uint, void>)t[13])(c, 3, 0);
    }

    public void Dispose()
    {
        if (_context != 0) ((delegate* unmanaged[Stdcall]<nint, void>)Com.Table(_context)[110])(_context); // ClearState
        Unfreeze();
        Com.Release(ref _pictureView); Com.Release(ref _picture);
        Com.Release(ref _sharp); Com.Release(ref _smooth); Com.Release(ref _constants);
        Com.Release(ref _ps); Com.Release(ref _psSmall); Com.Release(ref _vs);
        Com.Release(ref _mirrorTarget); Com.Release(ref _mirror);
        Com.Release(ref _target); Com.Release(ref _swap);
        if (_context != 0) ((delegate* unmanaged[Stdcall]<nint, void>)Com.Table(_context)[111])(_context); // Flush: the window is free again
        Com.Release(ref _dxgi); Com.Release(ref _context); Com.Release(ref _device);
    }
}
