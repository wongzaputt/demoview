using System.Runtime.InteropServices;

namespace DemoView.Interop;

public interface ISound : IDisposable
{
    // One packet of samples, and when its first one was heard: in 100 ns of the
    // clock that Stopwatch reads, or -1 when that is not known. 0 = none now.
    int Read(short[] samples, out long heard);
}

// A microphone through WASAPI, as one channel of 48000 samples a second;
// Windows converts from whatever the microphone has.
public sealed unsafe class Microphone : ISound
{
    static readonly Guid CLSID_Enumerator = new("BCDE0395-E52F-467C-8E3D-C4579291692E"), IID_Enumerator = new("A95664D2-9614-4F35-A746-DE8DB63617E6");
    static readonly Guid IID_AudioClient = new("1CB9AD4C-DBFA-4c32-B178-C2F568A703B2"), IID_CaptureClient = new("C8ADBD64-E71E-48a0-A4DE-185C395CD317");

    [DllImport("ole32.dll")] static extern int CoCreateInstance(Guid* cls, nint outer, uint where, Guid* iid, nint* made);
    [DllImport("ole32.dll")] static extern int PropVariantClear(PropVariant* v);

    [StructLayout(LayoutKind.Sequential)] struct PropertyKey { public Guid Format; public uint Id; }
    [StructLayout(LayoutKind.Sequential)] struct PropVariant { public ushort Type, R1, R2, R3; public nint Value, More; }
    [StructLayout(LayoutKind.Sequential, Pack = 1)] struct WaveFormat { public ushort Tag, Channels; public uint Rate, BytesPerSecond; public ushort Block, Bits, Extra; }

    const int Capture = 1;
    nint _client, _capture;

    // id: null = the one Windows uses.
    public Microphone(string? id)
    {
        WinRt.Init();
        nint all = 0, device = 0, p;
        try
        {
            all = Enumerator();
            var t = Com.Table(all);
            if (id == null) Com.Check(((delegate* unmanaged[Stdcall]<nint, int, int, nint*, int>)t[4])(all, Capture, 0, &device), "GetDefaultAudioEndpoint");
            else fixed (char* name = id) Com.Check(((delegate* unmanaged[Stdcall]<nint, char*, nint*, int>)t[5])(all, name, &device), "GetDevice");
            var iid = IID_AudioClient;
            Com.Check(((delegate* unmanaged[Stdcall]<nint, Guid*, uint, nint, nint*, int>)Com.Table(device)[3])(device, &iid, 1, 0, &p), "Activate");
            _client = p;
            var f = new WaveFormat { Tag = 1, Channels = 1, Rate = Recording.SoundRate, BytesPerSecond = Recording.SoundRate * 2, Block = 2, Bits = 16 };
            const uint convert = 0x80000000, goodQuality = 0x08000000;
            Com.Check(((delegate* unmanaged[Stdcall]<nint, int, uint, long, long, WaveFormat*, Guid*, int>)Com.Table(_client)[3])
                (_client, 0, convert | goodQuality, 10_000_000, 0, &f, null), "AudioClient.Initialize");
            iid = IID_CaptureClient;
            Com.Check(((delegate* unmanaged[Stdcall]<nint, Guid*, nint*, int>)Com.Table(_client)[14])(_client, &iid, &p), "GetService");
            _capture = p;
            Com.Check(((delegate* unmanaged[Stdcall]<nint, int>)Com.Table(_client)[10])(_client), "AudioClient.Start");
        }
        catch { Dispose(); throw; }
        finally { Com.Release(ref device); Com.Release(ref all); }
    }

    static nint Enumerator()
    {
        nint p;
        Guid cls = CLSID_Enumerator, iid = IID_Enumerator;
        Com.Check(CoCreateInstance(&cls, 0, 1, &iid, &p), "MMDeviceEnumerator");
        return p;
    }

    public int Read(short[] samples, out long heard)
    {
        heard = -1;
        var t = Com.Table(_capture);
        byte* data; uint count, flags; ulong position, time;
        var hr = ((delegate* unmanaged[Stdcall]<nint, byte**, uint*, uint*, ulong*, ulong*, int>)t[3])(_capture, &data, &count, &flags, &position, &time);
        Com.Check(hr, "GetBuffer"); // the microphone was unplugged
        const int empty = 0x08890001; // AUDCLNT_S_BUFFER_EMPTY
        if (hr == empty || count == 0) return 0;
        const uint silent = 2, noTime = 4;
        var n = (int)Math.Min(count, (uint)samples.Length);
        if ((flags & silent) != 0) Array.Clear(samples, 0, n);
        else new ReadOnlySpan<short>(data, n).CopyTo(samples);
        if ((flags & noTime) == 0) heard = (long)time;
        Com.Check(((delegate* unmanaged[Stdcall]<nint, uint, int>)t[4])(_capture, count), "ReleaseBuffer");
        return n;
    }

    // Those that are connected. Names are for the menu only: never log them.
    public static List<(string Id, string Name)> All()
    {
        var found = new List<(string, string)>();
        nint all = 0, list = 0;
        try
        {
            all = Enumerator();
            uint count;
            Com.Check(((delegate* unmanaged[Stdcall]<nint, int, uint, nint*, int>)Com.Table(all)[3])(all, Capture, 1, &list), "EnumAudioEndpoints");
            Com.Check(((delegate* unmanaged[Stdcall]<nint, uint*, int>)Com.Table(list)[3])(list, &count), "GetCount");
            for (uint i = 0; i < count; i++)
            {
                nint device = 0, store = 0, id = 0;
                PropVariant name = default;
                try
                {
                    if (((delegate* unmanaged[Stdcall]<nint, uint, nint*, int>)Com.Table(list)[4])(list, i, &device) < 0) continue;
                    if (((delegate* unmanaged[Stdcall]<nint, nint*, int>)Com.Table(device)[5])(device, &id) < 0) continue;
                    var key = new PropertyKey { Format = new("a45c254e-df1c-4efd-8020-67d146a850e0"), Id = 14 }; // friendly name
                    if (((delegate* unmanaged[Stdcall]<nint, uint, nint*, int>)Com.Table(device)[4])(device, 0, &store) >= 0)
                        ((delegate* unmanaged[Stdcall]<nint, PropertyKey*, PropVariant*, int>)Com.Table(store)[5])(store, &key, &name);
                    found.Add((Marshal.PtrToStringUni(id)!, name.Type == 31 ? Marshal.PtrToStringUni(name.Value)! : "ไมโครโฟน"));
                }
                finally
                {
                    Marshal.FreeCoTaskMem(id);
                    PropVariantClear(&name);
                    Com.Release(ref store); Com.Release(ref device);
                }
            }
        }
        catch (COMException e) { Log.Write("Microphones not listed: " + e.Message); }
        finally { Com.Release(ref list); Com.Release(ref all); }
        return found;
    }

    public void Dispose()
    {
        if (_client != 0) ((delegate* unmanaged[Stdcall]<nint, int>)Com.Table(_client)[11])(_client);
        Com.Release(ref _capture); Com.Release(ref _client);
    }
}
