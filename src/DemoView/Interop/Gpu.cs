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
public sealed unsafe partial class Gpu : IDisposable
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
    struct Part { public float U, V, UW, VH; public Marks Marks; }

    // What is drawn over the picture, in pixels of the extra screen from the
    // top left of the view. Same order as in the shader.
    public struct Marks
    {
        public float W, H, Soft, Line;              // the view's size, the width of soft edges, of lines
        public float RingX, RingY, RingR, RingA;    // centre, radius, strength (0 = none)
        public float Red, Green, Blue, None;
        public fixed float Click[4 * Clicks.Most];  // x, y, radius, strength
        public fixed float Right[4 * Clicks.Most];  // first of each: 1 = the right button

        public void SetClick(int i, double x, double y, double radius, double strength, bool right)
        {
            (Click[4 * i], Click[4 * i + 1], Click[4 * i + 2], Click[4 * i + 3]) = ((float)x, (float)y, (float)radius, (float)strength);
            Right[4 * i] = right ? 1 : 0;
        }

        public readonly bool Same(in Marks other)
        {
            fixed (Marks* a = &this, b = &other) return new ReadOnlySpan<byte>(a, sizeof(Marks)).SequenceEqual(new ReadOnlySpan<byte>(b, sizeof(Marks)));
        }
    }

    // One triangle that covers the viewport; "part" picks the piece of the picture.
    const string Shader = """
        cbuffer C : register(b0) { float4 part; float4 view; float4 ring; float4 colour; float4 click[4]; float4 right[4]; };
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
        // 1 on a circle's line of this width, 0 beside it.
        float circle(float away, float radius, float width) { return 1 - smoothstep(width / 2 - view.z / 2, width / 2 + view.z / 2, abs(away - radius)); }
        // The ring and the clicks. A dark edge keeps them visible on white.
        float4 marked(float3 c, float2 uv)
        {
            float2 at = (uv - part.xy) / part.zw * view.xy;
            float line_ = view.w;
            if (ring.w > 0)
            {
                float away = distance(at, ring.xy);
                c = lerp(c, colour.rgb, 0.22 * ring.w * (1 - smoothstep(ring.z - view.z, ring.z, away)));
                c = lerp(c, 0, 0.35 * ring.w * circle(away, ring.z, line_ * 1.9));
                c = lerp(c, colour.rgb, ring.w * circle(away, ring.z, line_));
            }
            [unroll] for (int i = 0; i < 4; i++)
            {
                if (click[i].w > 0)
                {
                    float d = distance(at, click[i].xy);
                    float on = circle(d, click[i].z, line_ * 1.6);
                    // Right button: two circles.
                    if (right[i].x > 0) on = max(on, circle(d, click[i].z * 0.6, line_ * 1.6));
                    float edge = circle(d, click[i].z, line_ * 2.8);
                    c = lerp(c, 0, 0.35 * click[i].w * edge);
                    c = lerp(c, colour.rgb, click[i].w * on);
                }
            }
            return float4(c, 1);
        }
        // For the small mirror and a picture made smaller: the average of 4x4 points, so that text does not flicker.
        float4 small(P i) : SV_Target
        {
            float2 size = float2(ddx(i.uv.x), ddy(i.uv.y));
            float3 sum = 0;
            [unroll] for (int y = 0; y < 4; y++)
                [unroll] for (int x = 0; x < 4; x++)
                    sum += pic.SampleLevel(smp, i.uv + ((float2(x, y) + 0.5) / 4 - 0.5) * size, 0).rgb;
            return marked(sum / 16, i.uv);
        }
        // For the recording: brightness, and colour at half the size. BT.709,
        // 16 to 235, as MediaWriter says in the file.
        float bright(float3 c) { return dot(c, float3(0.2126, 0.7152, 0.0722)); }
        float4 light(P i) : SV_Target { return (16 + 219 * bright(pic.Load(int3(i.pos.xy, 0)).rgb)) / 255; }
        float4 tint(P i) : SV_Target
        {
            float3 c = pic.Sample(smp, i.uv).rgb;
            float y = bright(c);
            return float4((128 + 224 * (c.b - y) / 1.8556) / 255, (128 + 224 * (c.r - y) / 1.5748) / 255, 0, 1);
        }
        float4 ps(P i) : SV_Target { return marked(pic.Sample(smp, i.uv).rgb, i.uv); }
        """;

    nint _device, _context, _dxgi, _swap, _target, _vs, _ps, _constants, _sharp, _smooth, _picture, _pictureView, _frozen, _frozenView;
    nint _black, _mirror, _mirrorTarget, _psSmall, _card, _cardView;
    int _width, _height, _mirrorScale, _frozenWidth, _frozenHeight;

    public nint DxgiDevice => _dxgi;
    public int PictureWidth { get; private set; }
    public int PictureHeight { get; private set; }

    // window 0 = none: only a recording and the mirror get the picture.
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
        if (window != 0) (_swap, _target) = CreateSwapChain(window, width, height);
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

    // The picture that is drawn: our own copy of what is captured, so a captured
    // frame goes back to Windows at once and the view can move without a new one.
    public void CreatePicture(int width, int height)
    {
        Com.Release(ref _pictureView); Com.Release(ref _picture);
        Com.Release(ref _black);
        _picture = NewTexture(width, height);
        _pictureView = NewView(_picture);
        PictureWidth = width; PictureHeight = height;
    }

    // To be released by the caller.
    public nint NewTexture(int width, int height)
    {
        nint texture;
        var d = new TextureDesc { Width = (uint)width, Height = (uint)height, MipLevels = 1, ArraySize = 1, Format = FormatBgra8, SampleCount = 1, BindFlags = 8 }; // shader resource
        Com.Check(((delegate* unmanaged[Stdcall]<nint, TextureDesc*, void*, nint*, int>)Com.Table(_device)[5])(_device, &d, null, &texture), "CreateTexture2D");
        return texture;
    }

    nint NewView(nint texture)
    {
        nint view;
        Com.Check(((delegate* unmanaged[Stdcall]<nint, nint, void*, nint*, int>)Com.Table(_device)[7])(_device, texture, null, &view), "CreateShaderResourceView");
        return view;
    }

    // From now on a copy of the picture is drawn, while the picture
    // itself goes on being updated. So Unfreeze shows the present at once.
    public void Freeze()
    {
        Unfreeze();
        (_frozenWidth, _frozenHeight) = (PictureWidth, PictureHeight);
        _frozen = NewTexture(PictureWidth, PictureHeight);
        _frozenView = NewView(_frozen);
        Copy(_frozen, _picture);
    }

    public void Unfreeze() { Com.Release(ref _frozenView); Com.Release(ref _frozen); }

    // Shown in place of every picture, a frozen one too, until null. It has the
    // size of the whole output.
    public void SetCard(uint[]? pixels)
    {
        Com.Release(ref _cardView); Com.Release(ref _card);
        if (pixels == null) return;
        _card = NewTexture(_width, _height);
        fixed (uint* data = pixels)
            ((delegate* unmanaged[Stdcall]<nint, nint, uint, void*, void*, uint, uint, void>)Com.Table(_context)[48])
                (_context, _card, 0, null, data, (uint)_width * 4, 0);
        _cardView = NewView(_card);
    }

    public void BlackPicture()
    {
        if (_black == 0)
        {
            _black = NewTexture(PictureWidth, PictureHeight);
            Fill(_black, new uint[PictureWidth * PictureHeight]);
        }
        Copy(_picture, _black);
    }

    // The part that falls outside the picture is left out.
    public void CopyToPicture(nint texture, int x, int y, Size size)
    {
        int cutX = Math.Max(0, -x), cutY = Math.Max(0, -y);
        var w = Math.Min(size.Width, PictureWidth - x) - cutX;
        var h = Math.Min(size.Height, PictureHeight - y) - cutY;
        if (w > 0 && h > 0) CopyPart(_picture, x + cutX, y + cutY, texture, new Size(w, h), cutX, cutY);
    }

    // from: an ID3D11Texture2D of the same format; everything must fit.
    public void CopyPart(nint to, int x, int y, nint from, Size size, int fromX = 0, int fromY = 0)
    {
        var box = stackalloc uint[6] { (uint)fromX, (uint)fromY, 0, (uint)(fromX + size.Width), (uint)(fromY + size.Height), 1 };
        ((delegate* unmanaged[Stdcall]<nint, nint, uint, uint, uint, uint, nint, uint, uint*, void>)Com.Table(_context)[46])
            (_context, to, 0, (uint)x, (uint)y, 0, from, 0, box); // CopySubresourceRegion
    }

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
    public bool Draw(in View v, in Marks marks)
    {
        var hr = 0;
        if (_swap != 0)
        {
            // Smaller than the original: averaged, or thin lines would vanish.
            if (v.Zoom < 0.999) Render(v, marks, _target, 1, _psSmall, _smooth);
            else Render(v, marks, _target, 1, _ps, SamplerFor(v));
            hr = Present(_swap, 1);
            Com.Check(hr, "Present"); // the graphics card was removed or reset
        }
        if (_mirror != 0)
        {
            Render(v, marks, _mirrorTarget, _mirrorScale, _psSmall, _smooth);
            Present(_mirror, 0); // does not wait: the extra screen sets the pace
        }
        const int occluded = 0x087A0001;
        return hr != occluded;
    }

    // Whole-number zoom: nearest pixel keeps text sharp. In between: smooth.
    nint SamplerFor(in View v) => Math.Abs(v.Zoom - Math.Round(v.Zoom)) < 0.001 ? _sharp : _smooth;

    static int Present(nint swap, uint interval) => ((delegate* unmanaged[Stdcall]<nint, uint, uint, int>)Com.Table(swap)[8])(swap, interval, 0);

    void Render(in View v, in Marks marks, nint target, float scale, nint shader, nint sampler, float x = 0, float y = 0)
    {
        var (w, h) = _card != 0 ? (_width, _height) : _frozen != 0 ? (_frozenWidth, _frozenHeight) : ((double)PictureWidth, (double)PictureHeight);
        var part = new Part
        {
            U = (float)(v.SrcX / w), V = (float)(v.SrcY / h),
            UW = (float)(v.SrcW / w), VH = (float)(v.SrcH / h),
            Marks = marks,
        };
        (part.Marks.W, part.Marks.H, part.Marks.Soft) = (v.DstW, v.DstH, 1.5f * scale);
        part.Marks.Line = Math.Max(marks.Line, scale); // not thinner than a pixel of the mirror
        var vp = new Viewport { X = x + v.DstX / scale, Y = y + v.DstY / scale, W = v.DstW / scale, H = v.DstH / scale, Far = 1 };
        Clear(target);
        Paint(part, target, vp, shader, sampler, _cardView != 0 ? _cardView : _frozenView != 0 ? _frozenView : _pictureView);
    }

    void Clear(nint target)
    {
        var black = stackalloc float[4] { 0, 0, 0, 1 };
        ((delegate* unmanaged[Stdcall]<nint, nint, float*, void>)Com.Table(_context)[50])(_context, target, black);
    }

    void Paint(Part part, nint target, Viewport vp, nint shader, nint sampler, nint pic)
    {
        var c = _context;
        var t = Com.Table(c);
        var constants = _constants;
        ((delegate* unmanaged[Stdcall]<nint, nint, uint, void*, void*, uint, uint, void>)t[48])(c, _constants, 0, null, &part, 0, 0);

        // A flip-model swap chain lets go of the target at every Present, so it is set each time.
        ((delegate* unmanaged[Stdcall]<nint, uint, nint*, nint, void>)t[33])(c, 1, &target, 0);
        ((delegate* unmanaged[Stdcall]<nint, uint, Viewport*, void>)t[44])(c, 1, &vp);
        ((delegate* unmanaged[Stdcall]<nint, int, void>)t[24])(c, 4); // triangle list
        ((delegate* unmanaged[Stdcall]<nint, nint, nint*, uint, void>)t[11])(c, _vs, null, 0);
        ((delegate* unmanaged[Stdcall]<nint, uint, uint, nint*, void>)t[7])(c, 0, 1, &constants);
        ((delegate* unmanaged[Stdcall]<nint, nint, nint*, uint, void>)t[9])(c, shader, null, 0);
        ((delegate* unmanaged[Stdcall]<nint, uint, uint, nint*, void>)t[16])(c, 0, 1, &constants);
        ((delegate* unmanaged[Stdcall]<nint, uint, uint, nint*, void>)t[8])(c, 0, 1, &pic);
        ((delegate* unmanaged[Stdcall]<nint, uint, uint, nint*, void>)t[10])(c, 0, 1, &sampler);
        ((delegate* unmanaged[Stdcall]<nint, uint, uint, void>)t[13])(c, 3, 0);
    }

    public void Dispose()
    {
        if (_context != 0) ((delegate* unmanaged[Stdcall]<nint, void>)Com.Table(_context)[110])(_context); // ClearState
        SetRecording(default);
        Com.Release(ref _psLight); Com.Release(ref _psTint);
        Unfreeze();
        SetCard(null);
        Com.Release(ref _black); Com.Release(ref _pictureView); Com.Release(ref _picture);
        Com.Release(ref _sharp); Com.Release(ref _smooth); Com.Release(ref _constants);
        Com.Release(ref _ps); Com.Release(ref _psSmall); Com.Release(ref _vs);
        Com.Release(ref _mirrorTarget); Com.Release(ref _mirror);
        Com.Release(ref _target); Com.Release(ref _swap);
        if (_context != 0) ((delegate* unmanaged[Stdcall]<nint, void>)Com.Table(_context)[111])(_context); // Flush: the window is free again
        Com.Release(ref _dxgi); Com.Release(ref _context); Com.Release(ref _device);
    }
}
