namespace DemoView;

// Which part of the main screen is shown, and where it goes on the extra
// screen. Src* is in main-screen pixels, Dst* in extra-screen pixels.
public readonly record struct View(
    double SrcX, double SrcY, double SrcW, double SrcH,
    int DstX, int DstY, int DstW, int DstH, double Zoom);

public static class ViewMath
{
    public static readonly double[] ZoomSteps = [1, 1.25, 1.5, 2, 3];

    // mouseX/mouseY are measured from the main screen's top left corner.
    // The view is centred on the mouse and stops at the edges and corners.
    public static View Compute(int mainW, int mainH, int outW, int outH, double zoom, double mouseX, double mouseY)
    {
        var z = Effective(mainW, mainH, outW, outH, zoom);

        var srcW = Math.Min(mainW, outW / z);
        var srcH = Math.Min(mainH, outH / z);
        var dstW = Math.Min(outW, (int)Math.Round(srcW * z));
        var dstH = Math.Min(outH, (int)Math.Round(srcH * z));

        return new View(
            Place(mouseX, srcW, mainW, z), Place(mouseY, srcH, mainH, z), srcW, srcH,
            (outW - dstW) / 2, (outH - dstH) / 2, dstW, dstH, z);
    }

    // An extra screen with more pixels than the main one: enlarge just enough
    // to fill it in one direction; the rest is a black border.
    public static double Effective(int mainW, int mainH, int outW, int outH, double zoom) =>
        Math.Max(zoom, Math.Min((double)outW / mainW, (double)outH / mainH));

    static double Place(double mouse, double size, double whole, double zoom)
    {
        // Snapped to whole pixels of the extra screen, so text stays equally
        // sharp while the view moves (at zoom 1: whole main-screen pixels).
        var at = Math.Round((mouse - size / 2) * zoom, MidpointRounding.AwayFromZero) / zoom;
        return Math.Clamp(at, 0, whole - size);
    }

    // The next zoom step up (+1) or down (-1); stays at the ends.
    public static double Step(double zoom, int direction)
    {
        if (direction > 0)
        {
            foreach (var z in ZoomSteps) if (z > zoom + 0.001) return z;
            return ZoomSteps[^1];
        }
        for (var i = ZoomSteps.Length - 1; i >= 0; i--) if (ZoomSteps[i] < zoom - 0.001) return ZoomSteps[i];
        return ZoomSteps[0];
    }
}
