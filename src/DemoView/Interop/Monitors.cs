using System.Runtime.InteropServices;

namespace DemoView.Interop;

// The name on the monitor, and an id that stays the same when it is unplugged
// and plugged in again (\\.\DISPLAY2 does not).
public static unsafe class Monitors
{
    // Sizes and offsets from wingdi.h (DISPLAYCONFIG_*).
    const int PathSize = 72, ModeSize = 64, SourceNameSize = 84, TargetNameSize = 420;

    [DllImport("user32.dll")] static extern int GetDisplayConfigBufferSizes(uint flags, out uint paths, out uint modes);
    [DllImport("user32.dll")] static extern int QueryDisplayConfig(uint flags, ref uint paths, byte* path, ref uint modes, byte* mode, nint topology);
    [DllImport("user32.dll")] static extern int DisplayConfigGetDeviceInfo(byte* packet);

    // Key: Screen.DeviceName. Empty when Windows does not tell.
    public static Dictionary<string, (string Id, string Name)> All()
    {
        var all = new Dictionary<string, (string, string)>();
        const uint activeOnly = 2;
        if (GetDisplayConfigBufferSizes(activeOnly, out var paths, out var modes) != 0) return all;
        var path = new byte[Math.Max(1, paths) * PathSize];
        var mode = new byte[Math.Max(1, modes) * ModeSize];
        var s = stackalloc byte[SourceNameSize];
        var t = stackalloc byte[TargetNameSize];
        fixed (byte* p = path, m = mode)
        {
            if (QueryDisplayConfig(activeOnly, ref paths, p, ref modes, m, 0) != 0) return all;
            for (var i = 0; i < paths; i++)
            {
                var source = p + i * PathSize; // adapter (8 bytes), id
                var target = source + 20;      // the same
                if (!Ask(s, 1, SourceNameSize, source) || !Ask(t, 2, TargetNameSize, target)) continue;
                all.TryAdd(Text(s + 20, 32), (Text(t + 164, 128), Text(t + 36, 64)));
            }
        }
        return all;
    }

    static bool Ask(byte* packet, int type, int size, byte* adapterAndId)
    {
        new Span<byte>(packet, size).Clear();
        ((int*)packet)[0] = type;
        ((int*)packet)[1] = size;
        Buffer.MemoryCopy(adapterAndId, packet + 8, 12, 12);
        return DisplayConfigGetDeviceInfo(packet) == 0;
    }

    static string Text(byte* at, int length)
    {
        var s = new ReadOnlySpan<char>(at, length);
        var end = s.IndexOf('\0');
        return new string(end < 0 ? s : s[..end]);
    }
}
