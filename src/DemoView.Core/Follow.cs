namespace DemoView;

// How the view follows the mouse. Seconds: 0 = at once, more = softer.
// Quiet: the view rests while the mouse is in the middle part of it.
public sealed record Motion(double Seconds, bool Quiet)
{
    public static readonly double[] Levels = [0, 0.12, 0.25, 0.45]; // off, little, medium, much
}

// The movement of the view over time. Where it should be is one thing (the
// target), where it is another: a spring without overshoot pulls it there, so
// it starts and stops gently. Pure arithmetic; the caller tells the time.
public sealed class Follow(int mainW, int mainH, int outW, int outH)
{
    const double QuietPart = 0.6; // of the view's width and height
    const double MousePart = 0.9; // the mouse never gets out of this part, however soft

    Spring _x, _y, _zoom; // the centre in main-screen pixels; the zoom as a logarithm
    double _targetX, _targetY, _targetZoom;
    bool _started;

    // The next step is a jump: after a pause there is nothing to glide from.
    public void Restart() => _started = false;

    public View Step(double zoom, double mouseX, double mouseY, double seconds, Motion motion)
    {
        zoom = ViewMath.Effective(mainW, mainH, outW, outH, zoom);
        var (halfW, halfH) = Half(zoom);
        if (!_started || zoom != _targetZoom || !motion.Quiet) (_targetX, _targetY) = (mouseX, mouseY);
        _targetZoom = zoom;
        _targetX = Inside(Near(_targetX, mouseX, halfW * QuietPart), halfW, mainW);
        _targetY = Inside(Near(_targetY, mouseY, halfH * QuietPart), halfH, mainH);

        var time = _started ? motion.Seconds : 0;
        _started = true;
        _zoom.Move(Math.Log(zoom), seconds, time, 0.0005);
        var now = _zoom.At == Math.Log(zoom) ? zoom : Math.Exp(_zoom.At);
        _x.Move(_targetX, seconds, time, 0.05);
        _y.Move(_targetY, seconds, time, 0.05);

        (halfW, halfH) = Half(now);
        _x.At = Inside(Near(_x.At, mouseX, halfW * MousePart), halfW, mainW);
        _y.At = Inside(Near(_y.At, mouseY, halfH * MousePart), halfH, mainH);
        return ViewMath.Compute(mainW, mainH, outW, outH, now, _x.At, _y.At);
    }

    (double, double) Half(double zoom) => (Math.Min(mainW, outW / zoom) / 2, Math.Min(mainH, outH / zoom) / 2);

    static double Near(double at, double mouse, double reach) => Math.Clamp(at, mouse - reach, mouse + reach);
    static double Inside(double at, double half, double whole) => Math.Clamp(at, half, Math.Max(half, whole - half));

    // Critically damped: as fast as possible without swinging past the target.
    // Exact for any step, so 60 and 144 pictures a second move alike.
    struct Spring
    {
        public double At;
        double _speed;

        public void Move(double target, double seconds, double time, double close)
        {
            if (time <= 0) { (At, _speed) = (target, 0); return; }
            var pull = 2 / time;
            var away = At - target;
            var push = (_speed + pull * away) * seconds;
            var fade = Math.Exp(-pull * seconds);
            _speed = (_speed - pull * push) * fade;
            At = target + (away + push) * fade;
            if (Math.Abs(At - target) < close && Math.Abs(_speed) < close * 10) (At, _speed) = (target, 0);
        }
    }
}
