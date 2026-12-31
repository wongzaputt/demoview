using DemoView.Interop;

namespace DemoView.Capture;

// --pattern: a made-up main screen, to test the drawing where there is no
// capture (Wine, a remote session). The colour of a pixel tells where it is:
// blue = x, green = y (low 8 bits), red = the high bits of both.
public sealed class PatternSource : IFrameSource
{
    readonly Gpu _gpu;
    bool _done;

    public Rectangle Area { get; }

    public PatternSource(Gpu gpu, Rectangle main)
    {
        _gpu = gpu;
        Area = main;
        gpu.CreatePicture(main.Width, main.Height);
    }

    public bool Update()
    {
        if (_done) return false;
        int w = _gpu.PictureWidth, h = _gpu.PictureHeight;
        var px = new uint[w * h];
        for (var y = 0; y < h; y++)
            for (var x = 0; x < w; x++)
                px[y * w + x] = 0xFF000000u | (uint)((x >> 8) | ((y >> 8) << 4)) << 16 | (uint)(y & 255) << 8 | (uint)(x & 255);
        _gpu.FillPicture(px);
        return _done = true;
    }

    public void Dispose() { }
}
