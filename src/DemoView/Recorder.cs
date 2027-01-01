using System.Collections.Concurrent;
using System.Diagnostics;
using System.Runtime.InteropServices;
using DemoView.Interop;

namespace DemoView;

// One recording: what the audience sees, and the microphone. Lives longer than
// a ViewLoop: when the extra screen is unplugged the last picture stays.
public sealed class Recorder
{
    public enum News { Saved, Failed, NoMicrophone, MicrophoneBack, DiskFull }

    // What is on the screen reaches the program this much later (measured: 25 ms).
    const long Behind = 250_000;

    readonly string _file;
    readonly Func<ISound>? _openSound;
    readonly Action<News, string> _tell;
    readonly BlockingCollection<(long Number, byte[] Picture)> _pictures = new(6);
    readonly ConcurrentBag<byte[]> _spare = [];
    readonly Thread _thread;
    volatile bool _stop;
    long _start = -1, _end = long.MaxValue, _asked = -1; // in 100 ns, see Clock
    int _dropped;
    readonly Cuts _cuts = new();

    readonly int _bitRate;

    public Size Size { get; }
    public string File => _file;
    public TimeSpan Elapsed => Volatile.Read(ref _start) is var s && s < 0 ? TimeSpan.Zero : TimeSpan.FromTicks(Math.Max(0, _cuts.InFile(s, Clock())));

    // Neither picture nor sound go into the file; it goes on without a gap.
    public bool Paused => _cuts.Open;

    // openSound: null = without sound. tell: called on threads of the recorder;
    // Saved or Failed comes last.
    public Recorder(string file, Size size, int bitRate, Func<ISound>? openSound, Action<News, string> tell)
    {
        (_file, Size, _bitRate, _openSound, _tell) = (file, size, bitRate, openSound, tell);
        _thread = new Thread(Run) { IsBackground = false, Name = "record" }; // not cut off when the program ends
        _thread.Start();
    }

    // In 100 ns, the same clock that microphones use.
    public static long Clock() => (long)(Stopwatch.GetTimestamp() * (10_000_000.0 / Stopwatch.Frequency));
    public static long ToClock(long stopwatch) => (long)(stopwatch * (10_000_000.0 / Stopwatch.Frequency));

    // ---- for the view thread ----

    // Whether it is time for a picture, and its number.
    public bool Due(out long number)
    {
        number = 0;
        var start = Volatile.Read(ref _start);
        if (start < 0 || _stop) return false;
        number = Recording.PictureAt(Math.Max(0, _cuts.InFile(start, Clock() - Behind)));
        if (number <= _asked) return false;
        _asked = number;
        return true;
    }

    public byte[] Spare() => _spare.TryTake(out var b) ? b : new byte[Size.Width * Size.Height * 3 / 2];

    // Never waits: a picture too many is left out, the demonstration goes on.
    public void Add(long number, byte[] picture)
    {
        if (!_stop && _pictures.TryAdd((number, picture))) return;
        if (!_stop) Interlocked.Increment(ref _dropped);
        _spare.Add(picture);
    }

    // ---- for the UI thread ----

    public void TogglePause() { if (!_stop) _cuts.Toggle(Clock()); }

    // Returns at once; Saved or Failed follows.
    public void Stop()
    {
        if (_stop) return;
        Volatile.Write(ref _end, Clock());
        _stop = true;
    }

    public bool Wait(int ms) => _thread.Join(ms);

    // ---- its own threads ----

    void Run()
    {
        MediaWriter? writer = null;
        Thread? sound = null;
        Exception? soundError = null;
        var disk = false;
        try
        {
            writer = new MediaWriter(_file, Size, _bitRate, _openSound != null);
            var w = writer;
            Volatile.Write(ref _start, Clock());
            Log.Write($"Recording started, {Size.Width}x{Size.Height}, {_bitRate / 1e6:0.#} Mbit/s{(_openSound == null ? ", without sound" : "")}");
            if (_openSound != null)
            {
                sound = new Thread(() =>
                {
                    try { Sound(w); }
                    catch (Exception e) { soundError = e; Stop(); }
                }) { IsBackground = true, Name = "record sound", Priority = ThreadPriority.AboveNormal };
                sound.Start();
            }
            Pictures(writer, ref disk);
            sound?.Join();
            if (soundError != null) throw soundError;
            writer.Finish();
            Log.Write($"Recording saved, {TimeSpan.FromTicks(Length).TotalSeconds:F0} s, {_dropped} pictures left out");
            writer.Dispose();
            writer = null;
            _tell(disk ? News.DiskFull : News.Saved, "");
        }
        catch (Exception e)
        {
            Stop();
            sound?.Join();
            writer?.Dispose();
            Log.Write("Recording failed: " + e.GetType().Name + (e is COMException ? " " + e.Message : ""));
            _tell(News.Failed, e.Message);
        }
    }

    // Of the file. Stopped or paused before it began: not an empty one.
    long Length => _end == long.MaxValue ? long.MaxValue : Math.Max(2_000_000, _cuts.InFile(_start, _end));

    void Pictures(MediaWriter writer, ref bool disk)
    {
        var last = new byte[Size.Width * Size.Height * 3 / 2]; // black
        last.AsSpan(0, Size.Width * Size.Height).Fill(16);
        last.AsSpan(Size.Width * Size.Height).Fill(128);
        // "last" is shown since picture number "since", 0 at first: both streams
        // must begin together. It is written when it is known how long it stays:
        // the file adds up lengths, so a hole would move everything after it
        // against the sound.
        long since = 0, looked = 0;
        void Until(long number)
        {
            if (number <= since) return;
            writer.WritePicture(last, Recording.TimeOf(since), Recording.TimeOf(number) - Recording.TimeOf(since));
            since = number;
        }

        while (true)
        {
            if (_pictures.TryTake(out var p, _stop ? 0 : 50))
            {
                var late = writer.Waiting > 45;
                if (late) _dropped++;
                if (p.Number >= since && !late && Recording.TimeOf(p.Number) < Length)
                {
                    Until(p.Number);
                    (last, var old) = (p.Picture, last);
                    _spare.Add(old);
                }
                else _spare.Add(p.Picture);
            }
            else if (_stop) break;
            // Nothing comes: no extra screen. The last picture goes on.
            else if (Recording.PictureAt(_cuts.InFile(_start, Clock())) is var now && now > since + 9 && writer.Waiting <= 45) Until(now - 5);

            if (Clock() - looked > 50_000_000) // every 5 s
            {
                looked = Clock();
                if (!disk && Free(_file) < 300_000_000) { disk = true; Log.Write("Recording stopped: the disk is full"); Stop(); }
            }
        }
        Until(Math.Max(since + 1, Recording.PictureAt(Length)));
    }

    void Sound(MediaWriter writer)
    {
        var track = new SoundTrack(Recording.SoundRate);
        var packet = new short[Recording.SoundRate];
        var made = new short[Recording.SoundRate + 1000];
        var silence = new short[Recording.SoundRate / 10];
        ISound? sound = null;
        long arrived = Clock(), tried = 0;
        var told = false;
        long Samples(long clock) => _cuts.InFile(_start, clock) * Recording.SoundRate / 10_000_000;
        long End() => Length is var l && l == long.MaxValue ? l : l * Recording.SoundRate / 10_000_000; // not stopped yet: no end
        void Silence(int count)
        {
            for (var at = track.Written - count; count > 0;)
            {
                var n = Math.Min(count, silence.Length);
                writer.WriteSound(silence.AsSpan(0, n), at);
                at += n;
                count -= n;
            }
        }

        try
        {
            while (true)
            {
                var stopping = _stop;
                if (sound == null && !stopping && Clock() - tried > 20_000_000)
                {
                    tried = Clock();
                    try
                    {
                        sound = _openSound!();
                        arrived = Clock();
                        if (told) { Log.Write("The microphone is back"); _tell(News.MicrophoneBack, ""); }
                        told = false;
                    }
                    catch (COMException e) { Lost(e); }
                }
                var count = 0;
                long heard = -1;
                if (sound != null)
                {
                    try { count = sound.Read(packet, out heard); }
                    catch (COMException e) { sound.Dispose(); sound = null; Lost(e); }
                }
                if (count > 0)
                {
                    arrived = Clock();
                    var from = heard < 0 ? arrived - count * 10_000_000L / Recording.SoundRate : heard;
                    var over = false;
                    // A pause may begin or end inside a packet.
                    for (int done = 0, n; done < count && !over; done += n)
                    {
                        var time = from + done * 10_000_000L / Recording.SoundRate;
                        var (left, end) = _cuts.Piece(time);
                        n = end == long.MaxValue ? count - done : (int)Math.Clamp((end - time) * Recording.SoundRate / 10_000_000 + 1, 1, count - done);
                        if (!left) over = !Write(heard < 0 ? track.Written : Samples(time), packet.AsSpan(done, n));
                    }
                    if (over) break;
                    continue;
                }
                // The last packets take a moment to arrive.
                if (stopping && (sound == null || Clock() - _end > 3_000_000)) break;
                if (Clock() - arrived > 5_000_000) Silence(track.FillTo(Samples(Clock() - 4_000_000)));
                Thread.Sleep(8);
            }
            Silence(track.FillTo(End()));
        }
        finally { sound?.Dispose(); }

        // False when it is after the end.
        bool Write(long at, ReadOnlySpan<short> heard)
        {
            if (at >= End()) return false;
            heard = heard[..(int)Math.Min(heard.Length, End() - at)];
            var before = track.Written;
            var (hole, skip, length) = track.Next(at, heard.Length);
            // Written counts the packet too: the silence comes before it.
            for (int done = 0, n; done < hole; done += n)
                writer.WriteSound(silence.AsSpan(0, n = Math.Min(hole - done, silence.Length)), before + done);
            if (length > 0)
            {
                Recording.Stretch(heard[skip..], made.AsSpan(0, length));
                writer.WriteSound(made.AsSpan(0, length), before + hole);
            }
            return true;
        }

        void Lost(COMException e)
        {
            if (told) return;
            told = true;
            Log.Write("No sound from the microphone: " + e.Message);
            _tell(News.NoMicrophone, "");
        }
    }

    // Bytes free where the file is; plenty when Windows does not tell.
    public static long Free(string file)
    {
        try { return new DriveInfo(Path.GetPathRoot(Path.GetFullPath(file))!).AvailableFreeSpace; }
        catch (Exception e) when (e is ArgumentException or IOException or UnauthorizedAccessException) { return long.MaxValue; }
    }
}
