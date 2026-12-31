using System.Diagnostics;
using DemoView.Capture;
using DemoView.Interop;

namespace DemoView;

// The view thread: fetches the main screen, follows the mouse, draws. It owns
// the graphics card objects; the window belongs to the UI thread.
public sealed class ViewLoop
{
    readonly nint _window;
    readonly Rectangle _main;
    readonly Size _output;
    readonly bool _pattern;
    readonly Action<Exception> _failed;
    readonly Thread _thread;
    volatile bool _stop, _paused, _hidden;
    volatile Motion _motion;
    nint _mirror;
    double _zoom;

    public double Zoom { get => Volatile.Read(ref _zoom); set => Volatile.Write(ref _zoom, value); }

    // The audience keeps seeing the same picture. Paused from the start: black,
    // never the live screen, until the presenter goes on.
    public bool Paused { set => _paused = value; }
    // The window cannot be seen: keep up with the main screen, draw nothing.
    public bool Hidden { set => _hidden = value; }

    // How softly the view follows the mouse.
    public Motion Motion { set => _motion = value; }

    // A window on the main screen that shows the same picture; 0 = none.
    public nint Mirror { set => Volatile.Write(ref _mirror, value); }

    // failed is called on the view thread, after everything was let go.
    public ViewLoop(nint window, Rectangle main, Size output, double zoom, Motion motion, bool paused, bool hidden, bool pattern, Action<Exception> failed)
    {
        (_motion, _paused, _hidden) = (motion, paused, hidden);
        (_window, _main, _output, _zoom, _pattern, _failed) = (window, main, output, zoom, pattern, failed);
        _thread = new Thread(Run) { IsBackground = true, Name = "view", Priority = ThreadPriority.AboveNormal };
        _thread.Start();
    }

    public void Stop()
    {
        _stop = true;
        if (!_thread.Join(3000)) Log.Write("The view thread did not stop in time");
    }

    void Run()
    {
        try { Loop(); }
        catch (Exception e) when (!_stop)
        {
            Log.Write("View stopped: " + e.Message);
            _failed(e);
        }
        catch (Exception e) { Log.Write("While stopping: " + e.Message); }
    }

    void Loop()
    {
        using var gpu = new Gpu(_window, _output.Width, _output.Height);
        using IFrameSource source = _pattern
            ? new PatternSource(gpu, _main.Width, _main.Height)
            : new ScreenSource(gpu, Native.MonitorOf(_main));

        double mouseX = _main.Width / 2.0, mouseY = _main.Height / 2.0;
        var follow = new Follow(gpu.PictureWidth, gpu.PictureHeight, _output.Width, _output.Height);
        var last = Stopwatch.GetTimestamp();
        View view = default, shown = default;
        bool hasPicture = false, frozen = false, dirty = false;
        nint mirror = 0;
        while (!_stop)
        {
            if (Volatile.Read(ref _mirror) is var wanted && wanted != mirror)
            {
                gpu.SetMirror(mirror = wanted);
                dirty = true;
            }

            // Before the next frame is fetched: what stays is what was seen last.
            if (_paused != frozen)
            {
                frozen = !frozen;
                if (frozen) gpu.Freeze(black: !hasPicture); else gpu.Unfreeze();
                follow.Restart();
                dirty = true;
            }

            var fresh = source.Update();
            hasPicture |= fresh;

            // On the extra screen the mouse does not move the view: it stays
            // where the mouse left the main screen.
            if (Native.GetCursorPos(out var p) && _main.Contains(p.X, p.Y))
                (mouseX, mouseY) = (p.X - _main.X, p.Y - _main.Y);

            // A long wait (locked PC) must not count as one long step.
            var now = Stopwatch.GetTimestamp();
            var seconds = Math.Min(0.1, Stopwatch.GetElapsedTime(last, now).TotalSeconds);
            last = now;
            if (!frozen || view == default) view = follow.Step(Zoom, mouseX, mouseY, seconds, _motion);
            dirty |= (fresh && !frozen) || view != shown;
            if (_hidden)
            {
                dirty = true;
                Thread.Sleep(15);
            }
            else if (dirty && (hasPicture || frozen))
            {
                shown = view;
                dirty = !gpu.Draw(view); // not visible right now: try again
                if (dirty) Thread.Sleep(100);
            }
            else WaitForRefresh();
        }
    }

    // Nothing to draw: sleep until Windows has composed the next frame.
    static void WaitForRefresh()
    {
        var start = Stopwatch.GetTimestamp();
        if (Native.DwmFlush() < 0 || Stopwatch.GetElapsedTime(start).TotalMilliseconds < 1) Thread.Sleep(2);
    }
}
