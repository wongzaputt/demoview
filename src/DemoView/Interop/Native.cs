using System.Runtime.InteropServices;

namespace DemoView.Interop;

public static class Native
{
    [StructLayout(LayoutKind.Sequential)] public struct POINT { public int X, Y; }
    [StructLayout(LayoutKind.Sequential)] struct RECT { public int Left, Top, Right, Bottom; }

    [DllImport("user32.dll")] public static extern bool GetCursorPos(out POINT p);
    [DllImport("user32.dll")] static extern nint MonitorFromPoint(POINT pt, uint flags);
    [DllImport("user32.dll")] public static extern bool RegisterHotKey(nint h, int id, uint mods, uint vk);
    [DllImport("user32.dll")] public static extern bool UnregisterHotKey(nint h, int id);
    [DllImport("user32.dll")] public static extern bool SetWindowDisplayAffinity(nint h, uint affinity);
    [DllImport("user32.dll")] public static extern bool SetWindowPos(nint h, nint after, int x, int y, int cx, int cy, uint flags);
    [DllImport("user32.dll")] static extern bool GetClipCursor(out RECT r);
    [DllImport("user32.dll")] static extern bool ClipCursor(in RECT r);
    [DllImport("user32.dll")] static extern bool ClipCursor(nint none);
    [DllImport("dwmapi.dll")] public static extern int DwmFlush();

    // Windows forgets this whenever another program comes to the front, so it is
    // called again and again. A smaller area set by another program is left alone.
    public static void KeepMouseIn(Rectangle area)
    {
        if (GetClipCursor(out var r) && area.Contains(Rectangle.FromLTRB(r.Left, r.Top, r.Right, r.Bottom))) return;
        ClipCursor(new RECT { Left = area.Left, Top = area.Top, Right = area.Right, Bottom = area.Bottom });
    }

    public static void FreeMouse() => ClipCursor(0);

    public static nint MonitorOf(Rectangle screen) =>
        MonitorFromPoint(new POINT { X = screen.Left + screen.Width / 2, Y = screen.Top + screen.Height / 2 }, 2); // nearest
}
