namespace DemoView.Interop;

// The same picture once more for the recording: drawn small, turned into the
// colours of video (NV12: brightness, then colour at half the size) on the
// graphics card, and read back a little later so that the view never waits.
public sealed unsafe partial class Gpu
{
    const uint FormatR8 = 61, FormatRg8 = 49;

    sealed class Shot { public nint Light, Color; public long Number; }

    Size _video;
    nint _small, _smallTarget, _smallView, _light, _lightTarget, _tint, _tintTarget, _psLight, _psTint;
    readonly Queue<Shot> _free = [], _underway = [];

    // Empty = no recording.
    public void SetRecording(Size size)
    {
        foreach (var s in _free.Concat(_underway)) { Com.Release(ref s.Light); Com.Release(ref s.Color); }
        _free.Clear(); _underway.Clear();
        Com.Release(ref _smallView); Com.Release(ref _smallTarget); Com.Release(ref _small);
        Com.Release(ref _lightTarget); Com.Release(ref _light);
        Com.Release(ref _tintTarget); Com.Release(ref _tint);
        _video = size;
        if (size.IsEmpty) return;
        if (_psLight == 0) _psLight = PixelShader("light");
        if (_psTint == 0) _psTint = PixelShader("tint");
        const uint target = 0x20, shaderToo = 0x28;
        var half = size / 2;
        _small = Texture(size, FormatBgra8, 0, shaderToo, 0);
        _smallView = NewView(_small);
        _smallTarget = NewTarget(_small);
        _light = Texture(size, FormatR8, 0, target, 0);
        _lightTarget = NewTarget(_light);
        _tint = Texture(half, FormatRg8, 0, target, 0);
        _tintTarget = NewTarget(_tint);
        for (var i = 0; i < 4; i++) _free.Enqueue(new Shot { Light = Texture(size, FormatR8, 3, 0, 0x20000), Color = Texture(half, FormatRg8, 3, 0, 0x20000) });
    }

    nint Texture(Size size, uint format, uint usage, uint bind, uint cpu)
    {
        nint texture;
        var d = new TextureDesc { Width = (uint)size.Width, Height = (uint)size.Height, MipLevels = 1, ArraySize = 1, Format = format, SampleCount = 1, Usage = usage, BindFlags = bind, CpuAccess = cpu };
        Com.Check(((delegate* unmanaged[Stdcall]<nint, TextureDesc*, void*, nint*, int>)Com.Table(_device)[5])(_device, &d, null, &texture), "CreateTexture2D for the recording");
        return texture;
    }

    nint NewTarget(nint texture)
    {
        nint target;
        Com.Check(((delegate* unmanaged[Stdcall]<nint, nint, void*, nint*, int>)Com.Table(_device)[9])(_device, texture, null, &target), "CreateRenderTargetView");
        return target;
    }

    // black: the audience does not see the picture now.
    public void Record(in View v, in Marks marks, long number, bool black)
    {
        if (_free.Count == 0) return; // the graphics card is busy: one picture less
        var scale = (float)Recording.Scale(new Size(_width, _height));
        if (black) Clear(_smallTarget);
        else if (Math.Abs(scale - 1) < 0.001 && v.Zoom > 0.999) Render(v, marks, _smallTarget, 1, _ps, SamplerFor(v));
        else Render(v, marks, _smallTarget, scale, scale / v.Zoom > 1 ? _psSmall : _ps, _smooth, (_video.Width - _width / scale) / 2, (_video.Height - _height / scale) / 2);

        var whole = new Part { UW = 1, VH = 1 };
        Paint(whole, _lightTarget, new Viewport { W = _video.Width, H = _video.Height, Far = 1 }, _psLight, _smooth, _smallView);
        Paint(whole, _tintTarget, new Viewport { W = _video.Width / 2, H = _video.Height / 2, Far = 1 }, _psTint, _smooth, _smallView);
        var shot = _free.Dequeue();
        Copy(shot.Light, _light);
        Copy(shot.Color, _tint);
        shot.Number = number;
        _underway.Enqueue(shot);
        ((delegate* unmanaged[Stdcall]<nint, void>)Com.Table(_context)[111])(_context); // Flush: begin now
    }

    // The oldest picture, when the graphics card is done with it.
    public bool TakeRecorded(Func<byte[]> room, out long number, out byte[] picture)
    {
        (number, picture) = (0, []);
        if (_underway.Count == 0) return false;
        var shot = _underway.Peek();
        Mapped color;
        if (!Map(shot.Color, &color)) return false; // the last one to be copied
        Mapped light;
        if (!Map(shot.Light, &light)) { Unmap(shot.Color); return false; }
        picture = room();
        number = shot.Number;
        int w = _video.Width, h = _video.Height;
        for (var y = 0; y < h; y++) new ReadOnlySpan<byte>(light.Data + y * light.Row, w).CopyTo(picture.AsSpan(y * w));
        for (var y = 0; y < h / 2; y++) new ReadOnlySpan<byte>(color.Data + y * color.Row, w).CopyTo(picture.AsSpan((h + y) * w));
        Unmap(shot.Light);
        Unmap(shot.Color);
        _free.Enqueue(_underway.Dequeue());
        return true;
    }

    struct Mapped { public byte* Data; public uint Row, Depth; }

    bool Map(nint texture, Mapped* mapped)
    {
        const int read = 1, stillDrawing = unchecked((int)0x887A000A);
        const uint doNotWait = 0x100000;
        var hr = ((delegate* unmanaged[Stdcall]<nint, nint, uint, int, uint, Mapped*, int>)Com.Table(_context)[14])(_context, texture, 0, read, doNotWait, mapped);
        if (hr == stillDrawing) return false;
        Com.Check(hr, "Map");
        return true;
    }

    void Unmap(nint texture) => ((delegate* unmanaged[Stdcall]<nint, nint, uint, void>)Com.Table(_context)[15])(_context, texture, 0);
}
