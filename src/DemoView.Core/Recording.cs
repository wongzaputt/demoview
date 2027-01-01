using System.Drawing;

namespace DemoView;

public static class Recording
{
    public const int PicturesPerSecond = 30, SoundRate = 48000, SoundBitRate = 128_000;

    // Always full HD, as video sites want it. Another shape gets black borders.
    public static readonly Size VideoSize = new(1920, 1080);

    // The usual file and a small one. This decides how large a file gets; a
    // still picture takes less. The order is in the settings.
    public static readonly int[] BitRates = [8_000_000, 4_000_000];

    // At most, with the sound.
    public static double GigabytesPerHour(int bitRate) => (bitRate + SoundBitRate) * 3600.0 / 8 / 1e9;

    // How many pixels of the picture become one of the video.
    public static double Scale(Size picture) => Math.Max((double)picture.Width / VideoSize.Width, (double)picture.Height / VideoSize.Height);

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
