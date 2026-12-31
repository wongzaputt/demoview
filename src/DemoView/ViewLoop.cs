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
    volatile bool _stop;
    double _zoom;

    public double Zoom { get => Volatile.Read(ref _zoom); set => Volatile.Write(ref _zoom, value); }

    // failed is called on the view thread, after everything was let go.
    public ViewLoop(nint window, Rectangle main, Size output, double zoom, bool pattern, Action<Exception> failed)
    {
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
        var shown = default(View);
        var hasPicture = false;
        while (!_stop)
        {
            var fresh = source.Update();
            hasPicture |= fresh;

            // On the extra screen the mouse does not move the view: it stays
            // where the mouse left the main screen.
            if (Native.GetCursorPos(out var p) && _main.Contains(p.X, p.Y))
                (mouseX, mouseY) = (p.X - _main.X, p.Y - _main.Y);

            var view = ViewMath.Compute(gpu.PictureWidth, gpu.PictureHeight, _output.Width, _output.Height, Zoom, mouseX, mouseY);
            if (hasPicture && (fresh || view != shown))
            {
                shown = view;
                if (!gpu.Draw(view)) Thread.Sleep(100);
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
