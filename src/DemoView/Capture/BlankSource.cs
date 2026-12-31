using DemoView.Interop;

namespace DemoView.Capture;

// Nothing to show: the chosen window is gone. Black, because going back to the
// whole screen by itself could show what the presenter wants to keep private.
public sealed class BlankSource : IFrameSource
{
    public BlankSource(Gpu gpu, Size size) => gpu.CreatePicture(size.Width, size.Height);
    public Rectangle Area => Rectangle.Empty;
    public bool Update() => false;
    public void Dispose() { }
}
