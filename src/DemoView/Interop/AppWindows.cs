using System.Runtime.InteropServices;

namespace DemoView.Interop;

// The windows a presenter can choose from, and where one is on the screen.
public static unsafe class AppWindows
{
    [StructLayout(LayoutKind.Sequential)] struct RECT { public int Left, Top, Right, Bottom; }

    [DllImport("user32.dll")] static extern bool EnumWindows(delegate* unmanaged<nint, nint, int> each, nint list);
    [DllImport("user32.dll")] static extern bool IsWindowVisible(nint h);
    [DllImport("user32.dll")] static extern bool IsWindow(nint h);
    [DllImport("user32.dll")] static extern bool IsIconic(nint h);
    [DllImport("user32.dll")] static extern nint GetWindow(nint h, uint which);
    [DllImport("user32.dll")] static extern int GetWindowLongW(nint h, int index);
    [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(nint h, out uint process);
    [DllImport("user32.dll")] static extern int GetWindowTextW(nint h, char* text, int size);
    [DllImport("user32.dll")] static extern int GetWindowTextLengthW(nint h);
    [DllImport("user32.dll")] static extern nint GetShellWindow();
    [DllImport("user32.dll")] static extern nint GetForegroundWindow();
    [DllImport("user32.dll")] static extern nint WindowFromPoint(Native.POINT p);
    [DllImport("user32.dll")] static extern nint GetAncestor(nint h, uint which);
    [DllImport("dwmapi.dll")] static extern int DwmGetWindowAttribute(nint h, uint what, void* value, int size);

    [UnmanagedCallersOnly]
    static int Add(nint h, nint list)
    {
        ((List<nint>)GCHandle.FromIntPtr(list).Target!).Add(h);
        return 1;
    }

    // Front to back. Titles are for the menu only: never log them.
    public static List<(nint Window, string Title)> All()
    {
        var found = new List<nint>();
        var handle = GCHandle.Alloc(found);
        try { EnumWindows(&Add, GCHandle.ToIntPtr(handle)); }
        finally { handle.Free(); }

        var all = new List<(nint, string)>();
        var text = stackalloc char[256];
        foreach (var h in found)
        {
            if (!ToChoose(h)) continue;
            var length = GetWindowTextW(h, text, 256);
            if (length > 0) all.Add((h, new string(text, 0, length)));
        }
        return all;
    }

    // A main window of another program, not the desktop or the taskbar.
    static bool ToChoose(nint h)
    {
        const uint owner = 4;
        const int exStyle = -20, toolWindow = 0x80;
        if (!IsWindowVisible(h) || IsIconic(h) || h == GetShellWindow() || GetWindow(h, owner) != 0) return false;
        if ((GetWindowLongW(h, exStyle) & toolWindow) != 0 || Cloaked(h)) return false;
        GetWindowThreadProcessId(h, out var process);
        return process != Environment.ProcessId && GetWindowTextLengthW(h) > 0;
    }

    // The window being worked in; in one of its dialogs: the window it belongs
    // to. 0 = none to choose from (the desktop, the taskbar, this program).
    public static nint Active()
    {
        const uint owner = 4;
        var h = GetForegroundWindow();
        for (var i = 0; i < 20 && h != 0; i++)
        {
            if (ToChoose(h)) return h;
            h = GetWindow(h, owner);
        }
        return 0;
    }

    // The one in front, when none is active. Not one that always stays on top:
    // that is seldom the one being worked in.
    public static nint InFront()
    {
        const int exStyle = -20, onTop = 8;
        return All().Find(w => (GetWindowLongW(w.Window, exStyle) & onTop) == 0).Window;
    }

    // Dialogs, menus, drop-down lists and tips of a window, front to back. Not
    // another main window of the same program, and not the taskbar.
    public static List<nint> BelongingTo(nint window)
    {
        var found = new List<nint>();
        var handle = GCHandle.Alloc(found);
        try { EnumWindows(&Add, GCHandle.ToIntPtr(handle)); }
        finally { handle.Free(); }
        const int style = -16, caption = 0x00C00000, popup = unchecked((int)0x80000000);
        var thread = GetWindowThreadProcessId(window, out _);
        found.RemoveAll(h =>
        {
            if (h == window || !IsWindowVisible(h) || IsIconic(h)) return true;
            if (!OwnedBy(h, window))
            {
                var s = GetWindowLongW(h, style);
                if (GetWindowThreadProcessId(h, out _) != thread || (s & popup) == 0 || (s & caption) == caption) return true;
            }
            if (Cloaked(h)) return true;
            var b = Bounds(h);
            return b.Width < 2 || b.Height < 2;
        });
        return found;
    }

    // Directly or through other windows. (GetAncestor misses the dialogs of .NET
    // programs, which are not popup windows.)
    static bool OwnedBy(nint h, nint window)
    {
        const uint owner = 4;
        for (var i = 0; i < 20 && h != 0; i++)
            if ((h = GetWindow(h, owner)) == window) return true;
        return false;
    }

    // On another virtual desktop, or a store app that sleeps.
    static bool Cloaked(nint h)
    {
        int cloaked;
        return DwmGetWindowAttribute(h, 14, &cloaked, 4) >= 0 && cloaked != 0;
    }

    // The window at this place, whole: not the button or text field in it.
    public static nint At(int x, int y) => GetAncestor(WindowFromPoint(new Native.POINT { X = x, Y = y }), 2);

    public static bool Exists(nint h) => IsWindow(h);
    public static bool Minimized(nint h) => IsIconic(h);

    // Without the invisible border, as Windows.Graphics.Capture sees it.
    public static Rectangle Bounds(nint h)
    {
        RECT r;
        return DwmGetWindowAttribute(h, 9, &r, sizeof(RECT)) >= 0 ? Rectangle.FromLTRB(r.Left, r.Top, r.Right, r.Bottom) : Rectangle.Empty;
    }
}
