using System.Runtime.InteropServices;

namespace DemoView.Interop;

// COM without packages: a pointer to an interface starts with a pointer to its
// table of methods, and a method is called by its number in that table. The
// numbers come from the Windows headers (order of declaration, counting the
// base interfaces; IUnknown is 0-2, IInspectable adds 3-5).
public static unsafe class Com
{
    public static void** Table(nint p) => *(void***)p;

    public static nint Query(nint p, Guid iid)
    {
        nint got;
        Check(((delegate* unmanaged[Stdcall]<nint, Guid*, nint*, int>)Table(p)[0])(p, &iid, &got), "QueryInterface " + iid);
        return got;
    }

    // 0 when the object does not have the interface (an older Windows).
    public static nint TryQuery(nint p, Guid iid)
    {
        nint got;
        return ((delegate* unmanaged[Stdcall]<nint, Guid*, nint*, int>)Table(p)[0])(p, &iid, &got) >= 0 ? got : 0;
    }

    public static void Release(ref nint p)
    {
        if (p == 0) return;
        ((delegate* unmanaged[Stdcall]<nint, uint>)Table(p)[2])(p);
        p = 0;
    }

    public static void Check(int hr, string what)
    {
        if (hr < 0) throw new COMException($"{what}: 0x{hr:X8}", hr);
    }
}

public static unsafe class WinRt
{
    [DllImport("combase.dll")] static extern int RoInitialize(int type);
    [DllImport("combase.dll")] static extern int RoGetActivationFactory(nint name, Guid* iid, nint* factory);
    [DllImport("combase.dll", CharSet = CharSet.Unicode)] static extern int WindowsCreateString(string s, int length, nint* h);
    [DllImport("combase.dll")] static extern int WindowsDeleteString(nint h);
    static readonly Guid IID_IClosable = new("30D5A829-7FA4-4026-83BB-D75BAE4EA99E");

    // Once per thread; "already initialised" is fine.
    public static void Init() => RoInitialize(1);

    public static nint Factory(string className, Guid iid)
    {
        nint name, factory;
        Com.Check(WindowsCreateString(className, className.Length, &name), "WindowsCreateString");
        try { Com.Check(RoGetActivationFactory(name, &iid, &factory), className); }
        finally { WindowsDeleteString(name); }
        return factory;
    }

    // IClosable.Close, then the last reference.
    public static void CloseAndRelease(ref nint p)
    {
        if (p == 0) return;
        var c = Com.TryQuery(p, IID_IClosable);
        if (c != 0)
        {
            ((delegate* unmanaged[Stdcall]<nint, int>)Com.Table(c)[6])(c);
            Com.Release(ref c);
        }
        Com.Release(ref p);
    }
}
