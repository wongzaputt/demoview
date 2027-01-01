using System.Runtime.InteropServices;

namespace DemoView.Interop;

// An MP4 file with H.264 video and AAC sound, written by Windows' own Media
// Foundation. Picture and sound may come from two threads.
public sealed unsafe class MediaWriter : IDisposable
{
    [DllImport("mfplat.dll")] static extern int MFStartup(uint version, uint flags);
    [DllImport("mfplat.dll")] static extern int MFShutdown();
    [DllImport("mfplat.dll")] static extern int MFCreateAttributes(nint* attributes, uint size);
    [DllImport("mfplat.dll")] static extern int MFCreateMediaType(nint* type);
    [DllImport("mfplat.dll")] static extern int MFCreateSample(nint* sample);
    [DllImport("mfplat.dll")] static extern int MFCreateMemoryBuffer(uint bytes, nint* buffer);
    [DllImport("mfreadwrite.dll", CharSet = CharSet.Unicode)] static extern int MFCreateSinkWriterFromURL(string file, nint stream, nint attributes, nint* writer);

    static readonly Guid MajorType = new("48eba18e-f8c9-4687-bf11-0a74c9f96a8f"), Subtype = new("f7e34c9a-42e8-4714-b74b-cb29d72c35e5");
    static readonly Guid Video = new("73646976-0000-0010-8000-00AA00389B71"), Audio = new("73647561-0000-0010-8000-00AA00389B71");
    static readonly Guid H264 = new("34363248-0000-0010-8000-00aa00389b71"), Nv12 = new("3231564e-0000-0010-8000-00aa00389b71");
    static readonly Guid Aac = new("00001610-0000-0010-8000-00aa00389b71"), Pcm = new("00000001-0000-0010-8000-00aa00389b71");
    static readonly Guid BitRate = new("20332624-fb0d-4d9e-bd0d-cbf6786c102e"), FrameSize = new("1652c33d-d6b2-4012-b834-72030849a37d");
    static readonly Guid FrameRate = new("c459a2e8-3d2c-4e44-b132-fee5156c7bb0"), PixelShape = new("c6376a1e-8d0a-4027-be45-6d9a0ad39bb6");
    static readonly Guid Interlace = new("e2724bb8-e676-4806-b4b2-a8d6efb44ccd"), Profile = new("ad76a80b-2d5c-4e0b-b375-64e520137036");
    static readonly Guid Matrix = new("3e23d450-2c75-4d25-a00e-b91670d12327"), Primaries = new("dbfbe4d7-0740-4ee0-8192-850ab0e21935");
    static readonly Guid Transfer = new("5fb0fce9-be5c-4935-a811-ec838f8eed93"), Range = new("c21b8ee5-b956-4071-8daf-325edf5cab11");
    static readonly Guid KeyEvery = new("c16eb52b-73a1-476f-8d62-839d6a020652");
    static readonly Guid Rate = new("5faeeae7-0290-4c31-9e8a-c534f68d9dba"), Channels = new("37e48bf5-645e-4c5b-89de-ada9e29b696a");
    static readonly Guid Bits = new("f2deb57f-40fa-4764-aa33-ed4f2d1ff669"), BytesPerSecond = new("1aab75c8-cfef-451c-ab95-ac034b8e1731"), Block = new("322de230-9eeb-43bd-ab7a-ff412251541d");
    static readonly Guid Container = new("150ff23f-4abc-478b-ac4f-e1916fba1cca"), FragmentedMp4 = new("9ba876f1-419f-4b77-a1e0-35959d9d4004");
    static readonly Guid UseGraphicsCard = new("a634a91c-822b-41b9-a494-4de4643612b0"), NoWaiting = new("08b845d8-2b74-4afe-9d53-be16d2d5ae4f");

    [StructLayout(LayoutKind.Sequential)]
    struct Statistics
    {
        public uint Size;
        public long LastReceived, LastEncoded, LastProcessed, LastTick, LastRequest;
        public ulong Received, Encoded, Processed, Ticks;
        public uint BytesQueued;
        public ulong BytesProcessed;
        public uint Requests, RateReceived, RateEncoded, RateProcessed;
    }

    nint _writer;
    uint _video, _audio;
    bool _started;

    public MediaWriter(string file, Size size, int bitRate, bool sound)
    {
        WinRt.Init();
        Com.Check(MFStartup(0x00020070, 0), "MFStartup");
        _started = true;
        try
        {
            // Some graphics cards refuse a size: then the processor does it.
            try { Start(file, size, bitRate, sound, true); }
            catch (COMException e)
            {
                Log.Write("Recording without the graphics card's encoder: " + e.Message);
                Com.Release(ref _writer);
                Start(file, size, bitRate, sound, false);
            }
        }
        catch { Dispose(); throw; }
    }

    void Start(string file, Size size, int bitRate, bool sound, bool graphicsCard)
    {
        nint attributes = 0, video = 0, picture = 0, aac = 0, pcm = 0, writer;
        try
        {
            Com.Check(MFCreateAttributes(&attributes, 3), "MFCreateAttributes");
            Set(attributes, UseGraphicsCard, graphicsCard ? 1u : 0);
            Set(attributes, NoWaiting, 1); // else a missing stream holds up the other one
            // In pieces that are complete by themselves: after a power cut only
            // the last seconds are lost, not the whole file.
            Set(attributes, Container, FragmentedMp4);
            Com.Check(MFCreateSinkWriterFromURL(file, 0, attributes, &writer), "MFCreateSinkWriterFromURL");
            _writer = writer;

            Com.Check(MFCreateMediaType(&video), "MFCreateMediaType");
            Picture(video, H264, size);
            Set(video, BitRate, (uint)bitRate);
            Set(video, Profile, 100); // High
            Set(video, KeyEvery, Recording.PicturesPerSecond * 2); // jumping in the video lands within 2 s
            _video = AddStream(video);
            Com.Check(MFCreateMediaType(&picture), "MFCreateMediaType");
            Picture(picture, Nv12, size);
            Input(_video, picture, "the picture");

            if (sound)
            {
                Com.Check(MFCreateMediaType(&aac), "MFCreateMediaType");
                Sound(aac, Aac);
                Set(aac, BytesPerSecond, Recording.SoundBitRate / 8);
                _audio = AddStream(aac);
                Com.Check(MFCreateMediaType(&pcm), "MFCreateMediaType");
                Sound(pcm, Pcm);
                Set(pcm, Block, 2);
                Set(pcm, BytesPerSecond, Recording.SoundRate * 2);
                Input(_audio, pcm, "the sound");
            }
            Com.Check(((delegate* unmanaged[Stdcall]<nint, int>)Com.Table(_writer)[5])(_writer), "BeginWriting");
        }
        finally { Com.Release(ref attributes); Com.Release(ref video); Com.Release(ref picture); Com.Release(ref aac); Com.Release(ref pcm); }
    }

    static void Picture(nint type, Guid format, Size size)
    {
        Set(type, MajorType, Video);
        Set(type, Subtype, format);
        Set(type, FrameSize, (ulong)size.Width << 32 | (uint)size.Height);
        Set(type, FrameRate, (ulong)Recording.PicturesPerSecond << 32 | 1);
        Set(type, PixelShape, 1ul << 32 | 1);
        Set(type, Interlace, 2); // progressive
        // BT.709, 16 to 235: as the shader in Gpu makes it.
        Set(type, Matrix, 1); Set(type, Primaries, 2); Set(type, Transfer, 5); Set(type, Range, 2);
    }

    static void Sound(nint type, Guid format)
    {
        Set(type, MajorType, Audio);
        Set(type, Subtype, format);
        Set(type, Rate, Recording.SoundRate);
        Set(type, Channels, 1);
        Set(type, Bits, 16);
    }

    static void Set(nint a, Guid key, uint value) => Com.Check(((delegate* unmanaged[Stdcall]<nint, Guid*, uint, int>)Com.Table(a)[21])(a, &key, value), "SetUINT32");
    static void Set(nint a, Guid key, ulong value) => Com.Check(((delegate* unmanaged[Stdcall]<nint, Guid*, ulong, int>)Com.Table(a)[22])(a, &key, value), "SetUINT64");
    static void Set(nint a, Guid key, Guid value) => Com.Check(((delegate* unmanaged[Stdcall]<nint, Guid*, Guid*, int>)Com.Table(a)[24])(a, &key, &value), "SetGUID");

    uint AddStream(nint type)
    {
        uint index;
        Com.Check(((delegate* unmanaged[Stdcall]<nint, nint, uint*, int>)Com.Table(_writer)[3])(_writer, type, &index), "AddStream");
        return index;
    }

    void Input(uint stream, nint type, string what) =>
        Com.Check(((delegate* unmanaged[Stdcall]<nint, uint, nint, nint, int>)Com.Table(_writer)[4])(_writer, stream, type, 0), "SetInputMediaType for " + what);

    // Pictures that wait for the encoder.
    public long Waiting
    {
        get
        {
            var s = new Statistics { Size = (uint)sizeof(Statistics) };
            return ((delegate* unmanaged[Stdcall]<nint, uint, Statistics*, int>)Com.Table(_writer)[13])(_writer, _video, &s) < 0 ? 0 : (long)(s.Received - s.Encoded);
        }
    }

    // Times in 100 ns since the start.
    public void WritePicture(ReadOnlySpan<byte> nv12, long time, long length) => Write(_video, nv12, time, length);

    public void WriteSound(ReadOnlySpan<short> samples, long first)
    {
        const long second = 10_000_000;
        var time = first * second / Recording.SoundRate;
        Write(_audio, MemoryMarshal.AsBytes(samples), time, (first + samples.Length) * second / Recording.SoundRate - time);
    }

    void Write(uint stream, ReadOnlySpan<byte> data, long time, long length)
    {
        nint buffer = 0, sample = 0;
        try
        {
            Com.Check(MFCreateMemoryBuffer((uint)data.Length, &buffer), "MFCreateMemoryBuffer");
            byte* to;
            Com.Check(((delegate* unmanaged[Stdcall]<nint, byte**, uint*, uint*, int>)Com.Table(buffer)[3])(buffer, &to, null, null), "Lock");
            data.CopyTo(new Span<byte>(to, data.Length));
            ((delegate* unmanaged[Stdcall]<nint, int>)Com.Table(buffer)[4])(buffer);
            ((delegate* unmanaged[Stdcall]<nint, uint, int>)Com.Table(buffer)[6])(buffer, (uint)data.Length);
            Com.Check(MFCreateSample(&sample), "MFCreateSample");
            var t = Com.Table(sample);
            Com.Check(((delegate* unmanaged[Stdcall]<nint, nint, int>)t[42])(sample, buffer), "AddBuffer");
            ((delegate* unmanaged[Stdcall]<nint, long, int>)t[36])(sample, time);
            ((delegate* unmanaged[Stdcall]<nint, long, int>)t[38])(sample, length);
            Com.Check(((delegate* unmanaged[Stdcall]<nint, uint, nint, int>)Com.Table(_writer)[6])(_writer, stream, sample), "WriteSample");
        }
        finally { Com.Release(ref sample); Com.Release(ref buffer); }
    }

    // Writes what is still waiting. Without it the end is missing.
    public void Finish() => Com.Check(((delegate* unmanaged[Stdcall]<nint, int>)Com.Table(_writer)[11])(_writer), "Finalize");

    public void Dispose()
    {
        Com.Release(ref _writer);
        if (_started) MFShutdown();
        _started = false;
    }
}
