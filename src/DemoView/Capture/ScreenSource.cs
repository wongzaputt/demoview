using DemoView.Interop;

namespace DemoView.Capture;

// The whole main screen.
public sealed class ScreenSource : IFrameSource
{
    readonly Gpu _gpu;
    readonly CaptureSession _capture;

    public Rectangle Area { get; }

    public ScreenSource(Gpu gpu, Rectangle screen)
    {
        (_gpu, Area) = (gpu, screen);
        _capture = new CaptureSession(gpu, Native.MonitorOf(screen), 0);
        gpu.CreatePicture(_capture.Size.Width, _capture.Size.Height);
        Log.Write($"Capture started, {_capture.Size.Width}x{_capture.Size.Height}");
    }

    public bool Update() => _capture.Next((texture, size) =>
    {
        if (size.Width != _gpu.PictureWidth || size.Height != _gpu.PictureHeight)
            throw new ScreenChangedException($"The main screen is now {size.Width}x{size.Height}");
        _gpu.CopyToPicture(texture, 0, 0, size);
    });

    public void Dispose() => _capture.Dispose();
}

public sealed class ScreenChangedException(string message) : Exception(message);
