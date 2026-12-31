using DemoView;

// Exit code 0 = all passed.
int failed = 0, passed = 0;
void Equal<T>(T want, T got, string what)
{
    if (Equals(want, got)) passed++;
    else { failed++; Console.WriteLine($"FAIL: {what}\n  want {want}\n  got  {got}"); }
}
void True(bool ok, string what) => Equal(true, ok, what);

// ---- 3440x1440 main, 1920x1080 extra, zoom 1 ----
View At(double x, double y, double zoom = 1) => ViewMath.Compute(3440, 1440, 1920, 1080, zoom, x, y);
Equal(new View(760, 180, 1920, 1080, 0, 0, 1920, 1080, 1), At(1720, 720), "middle: centred on the mouse");
Equal((0.0, 0.0), (At(0, 0).SrcX, At(0, 0).SrcY), "top left corner");
Equal((1520.0, 360.0), (At(3439, 1439).SrcX, At(3439, 1439).SrcY), "bottom right corner");
Equal(0.0, At(960, 720).SrcX, "still at the left edge at half a view");
Equal(1.0, At(961, 720).SrcX, "starts to move one pixel later");
Equal((0.0, 180.0), (At(5, 720).SrcX, At(5, 720).SrcY), "left edge: only up and down moves");

// ---- the same size: a plain duplicate, until zoomed ----
View Same(double zoom, double x, double y) => ViewMath.Compute(1920, 1080, 1920, 1080, zoom, x, y);
Equal(Same(1, 0, 0), Same(1, 1919, 1079), "same size at zoom 1 never moves");
Equal(new View(480, 270, 960, 540, 0, 0, 1920, 1080, 2), Same(2, 960, 540), "zoom 2 shows half");
Equal((960.0, 540.0), (Same(2, 1919, 1079).SrcX, Same(2, 1919, 1079).SrcY), "zoom 2 bottom right");

// ---- the extra screen is larger, or of another shape ----
Equal(new View(0, 0, 1920, 1080, 0, 0, 2560, 1440, 2560 / 1920.0), ViewMath.Compute(1920, 1080, 2560, 1440, 1, 500, 500), "larger extra screen: enlarged to fill");
Equal(new View(0, 0, 1920, 1080, 0, 60, 1920, 1080, 1), ViewMath.Compute(1920, 1080, 1920, 1200, 1, 9, 9), "16:10 extra screen: black border above and below");
Equal(1080, ViewMath.Compute(2560, 1440, 1080, 1920, 1, 9, 9).DstW, "portrait extra screen is filled across");

// ---- never outside the main screen, always on the extra screen's pixel grid ----
foreach (var (mw, mh) in new[] { (1920, 1080), (2560, 1440), (3440, 1440), (1366, 768) })
    foreach (var z in ViewMath.ZoomSteps)
        for (var i = 0; i <= 200; i++)
        {
            var v = ViewMath.Compute(mw, mh, 1920, 1080, z, mw * i / 200.0, mh * i / 200.0);
            True(v.SrcX >= 0 && v.SrcY >= 0 && v.SrcX + v.SrcW <= mw + 1e-6 && v.SrcY + v.SrcH <= mh + 1e-6, $"{mw}x{mh} zoom {z} step {i} inside");
            True(v.DstX >= 0 && v.DstY >= 0 && v.DstX + v.DstW <= 1920 && v.DstY + v.DstH <= 1080, $"{mw}x{mh} zoom {z} step {i} fits");
            var px = v.SrcX * v.Zoom;
            True(v.SrcX >= mw - v.SrcW - 1e-6 || Math.Abs(px - Math.Round(px)) < 1e-6, $"{mw}x{mh} zoom {z} step {i} on the grid");
        }

// ---- zoom steps ----
Equal(1.25, ViewMath.Step(1, +1), "up from 1");
Equal(3.0, ViewMath.Step(3, +1), "up stays at the top");
Equal(1.5, ViewMath.Step(2, -1), "down from 2");
Equal(1.0, ViewMath.Step(1, -1), "down stays at 1");

// ---- settings ----
var kept = new Settings { Zoom = 1.5, LockMouse = false, Mirror = true, MirrorOpacity = 60, MirrorBounds = [10, 20, 480, 270] };
var back = Settings.FromJson(kept.ToJson());
Equal((1.5, false, true, 60, "10,20,480,270"), (back.Zoom, back.LockMouse, back.Mirror, back.MirrorOpacity, string.Join(",", back.MirrorBounds!)), "settings: written and read back");
Equal(new Settings(), Settings.FromJson("{}"), "settings: an empty file gives the usual ones");
Equal(new Settings(), Settings.FromJson("{\"Unknown\": 5}"), "settings: names from another version are ignored");
var odd = Settings.FromJson("{\"Zoom\": 99, \"MirrorOpacity\": 0, \"MirrorBounds\": [1, 2, 0, 5]}");
Equal((3.0, 40), (odd.Zoom, odd.MirrorOpacity), "settings: values out of range are corrected");
True(odd.MirrorBounds == null, "settings: a window without a size is ignored");
Equal(1.25, Settings.FromJson("{\"Zoom\": 1.3}").Zoom, "settings: zoom goes to the nearest step");
Equal(100, Settings.FromJson("{\"MirrorOpacity\": 97}").MirrorOpacity, "settings: opacity goes to the nearest step");
var area = new System.Drawing.Rectangle(0, 0, 1920, 1040);
System.Drawing.Rectangle Box(int x, int y, int w, int h) => new(x, y, w, h);
Equal(Box(100, 100, 480, 270), Settings.Inside(Box(100, 100, 480, 270), area), "mirror inside stays");
Equal(Box(1440, 100, 480, 270), Settings.Inside(Box(2500, 100, 480, 270), area), "mirror on the extra screen comes back");
Equal(Box(0, 770, 480, 270), Settings.Inside(Box(-300, 5000, 480, 270), area), "mirror far away comes back");
Equal(Box(0, 0, 1920, 1040), Settings.Inside(Box(int.MaxValue, int.MinValue, 9000, 9000), area), "mirror larger than the screen is shrunk");

Console.WriteLine($"{passed} passed, {failed} failed");
return failed == 0 ? 0 : 1;
