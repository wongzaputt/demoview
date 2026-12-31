using System.Drawing;

namespace DemoView;

public static class Recording
{
    public const int PicturesPerSecond = 30, SoundRate = 48000;

    // The size of the video: the extra screen's shape, at most 1920x1080 and
    // never enlarged. Even numbers, which the video format asks for.
    public static Size VideoSize(Size screen)
    {
        var k = Math.Min(1, Math.Min(1920.0 / screen.Width, 1080.0 / screen.Height));
        return new Size(Math.Max(2, (int)Math.Round(screen.Width * k / 2) * 2), Math.Max(2, (int)Math.Round(screen.Height * k / 2) * 2));
    }

    // Picture number to time, in 100 ns, without adding up rounding errors.
    public static long TimeOf(long picture) => picture * 10_000_000 / PicturesPerSecond;
    public static long PictureAt(long time) => time * PicturesPerSecond / 10_000_000;

    // Other than the length: the same sound, a little faster or slower.
    public static void Stretch(ReadOnlySpan<short> from, Span<short> to)
    {
        if (from.Length == to.Length) { from.CopyTo(to); return; }
        if (from.Length == 0) { to.Clear(); return; }
        var step = to.Length > 1 ? (from.Length - 1.0) / (to.Length - 1) : 0;
        for (var i = 0; i < to.Length; i++)
        {
            var at = i * step;
            var a = Math.Min((int)at, from.Length - 1);
            var b = Math.Min(a + 1, from.Length - 1);
            to[i] = (short)Math.Round(from[a] + (from[b] - from[a]) * (at - a));
        }
    }
}

// Keeps the sound at the same time as the picture. A microphone has a clock of
// its own, which is never exactly right: after an hour it can be a good part of
// a second off. Every packet says when it was heard; from that the sound is
// stretched by at most half a per cent, which nobody hears. Holes are filled
// with silence. Everything in samples since the start of the recording.
public sealed class SoundTrack(int rate)
{
    double _late;
    bool _correcting, _started;

    public long Written { get; private set; }

    // To write: so much silence, then the packet without its first Skip samples,
    // stretched to Length.
    public (int Silence, int Skip, int Length) Next(long at, int count)
    {
        var gap = at - Written;
        if (!_started || Math.Abs(gap) > rate / 10)
        {
            _started = true;
            (_late, _correcting) = (0, false);
            var silence = (int)Math.Clamp(gap, 0, int.MaxValue);
            var skip = (int)Math.Clamp(-gap, 0, count);
            Written += silence + count - skip;
            return (silence, skip, count - skip);
        }
        // Averaged: single packets are told a little early or late.
        _late += (gap - _late) * 0.02;
        if (Math.Abs(_late) > rate * 0.005) _correcting = true;
        else if (Math.Abs(_late) < rate * 0.0005) _correcting = false;
        var most = Math.Max(1, count / 200);
        var step = _correcting ? (int)Math.Round(Math.Clamp(_late, -most, most)) : 0;
        var length = Math.Max(0, count + step);
        _late -= length - count;
        Written += length;
        return (0, 0, length);
    }

    // No sound arrives: so much silence, up to this time.
    public int FillTo(long at)
    {
        var silence = (int)Math.Clamp(at - Written, 0, int.MaxValue);
        Written += silence;
        return silence;
    }
}
