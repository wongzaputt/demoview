using System.Runtime.InteropServices;

namespace DemoView.Interop;

public static class Native
{
    [StructLayout(LayoutKind.Sequential)] public struct POINT { public int X, Y; }
    [StructLayout(LayoutKind.Sequential)] struct RECT { public int Left, Top, Right, Bottom; }

    [StructLayout(LayoutKind.Sequential)] struct CURSORINFO { public int Size; public uint Flags; public nint Cursor; public POINT At; }

    [DllImport("user32.dll")] public static extern bool GetCursorPos(out POINT p);
    [DllImport("user32.dll")] static extern bool GetCursorInfo(ref CURSORINFO info);
    [DllImport("user32.dll")] static extern short GetAsyncKeyState(int key);
    [DllImport("user32.dll")] static extern int GetSystemMetrics(int what);
    [DllImport("user32.dll")] static extern nint MonitorFromPoint(POINT pt, uint flags);
    [DllImport("user32.dll")] public static extern bool RegisterHotKey(nint h, int id, uint mods, uint vk);
    [DllImport("user32.dll")] public static extern bool UnregisterHotKey(nint h, int id);
    [DllImport("user32.dll")] public static extern bool SetWindowDisplayAffinity(nint h, uint affinity);
    [DllImport("user32.dll")] public static extern bool SetWindowPos(nint h, nint after, int x, int y, int cx, int cy, uint flags);
    [DllImport("user32.dll")] static extern bool GetClipCursor(out RECT r);
    [DllImport("user32.dll")] static extern bool ClipCursor(in RECT r);
    [DllImport("user32.dll")] static extern bool ClipCursor(nint none);
    [DllImport("kernel32.dll")] static extern uint SetThreadExecutionState(uint flags);
    [DllImport("dwmapi.dll")] public static extern int DwmFlush();

    // Not while a program hides it: a film or slides in full screen.
    public static bool PointerVisible()
    {
        var info = new CURSORINFO { Size = Marshal.SizeOf<CURSORINFO>() };
        return GetCursorInfo(ref info) && (info.Flags & 1) != 0;
    }

    // Whether a mouse button is down, or was since the last look. Left and right
    // as the user knows them, also when they are swapped in Windows.
    public static (bool Left, bool Right) MouseButtons()
    {
        const int left = 1, right = 2, swapped = 23;
        bool a = GetAsyncKeyState(left) != 0, b = GetAsyncKeyState(right) != 0;
        return GetSystemMetrics(swapped) != 0 ? (b, a) : (a, b);
    }

    // Windows forgets this whenever another program comes to the front, so it is
    // called again and again. A smaller area set by another program is left alone.
    public static void KeepMouseIn(Rectangle area)
    {
        if (GetClipCursor(out var r) && area.Contains(Rectangle.FromLTRB(r.Left, r.Top, r.Right, r.Bottom))) return;
        ClipCursor(new RECT { Left = area.Left, Top = area.Top, Right = area.Right, Bottom = area.Bottom });
    }

    // Neither the PC nor its screens go to sleep by themselves. Belongs to the
    // thread that calls it, and ends with it.
    public static void KeepAwake(bool on)
    {
        const uint continuous = 0x80000000, system = 1, display = 2;
        SetThreadExecutionState(on ? continuous | system | display : continuous);
    }

    public static void FreeMouse() => ClipCursor(0);

    public static nint MonitorOf(Rectangle screen) =>
        MonitorFromPoint(new POINT { X = screen.Left + screen.Width / 2, Y = screen.Top + screen.Height / 2 }, 2); // nearest
}
