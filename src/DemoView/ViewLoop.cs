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
    volatile bool _stop, _paused, _hidden, _held;
    volatile BreakCard? _card;
    volatile Motion _motion;
    volatile MarkStyle _marks;
    volatile Recorder? _recorder;
    nint _mirror, _only;
    readonly Action<nint> _gone;
    double _zoom;

    public double Zoom { get => Volatile.Read(ref _zoom); set => Volatile.Write(ref _zoom, value); }

    // The audience keeps seeing the same picture. Paused from the start: black,
    // never the live screen, until the presenter goes on.
    public bool Paused { set => _paused = value; }
    // The window cannot be seen: keep up with the main screen, draw nothing.
    public bool Hidden { set => _hidden = value; }

    // The view stays where it is, whatever the mouse does. The picture goes on.
    public bool Held { set => _held = value; }

    // A break: this is shown in place of everything else, also a paused picture.
    // As large as the output; null = no break.
    public BreakCard? Card { set => _card = value; }

    // How softly the view follows the mouse.
    public Motion Motion { set => _motion = value; }

    // The ring around the mouse and the clicks.
    public MarkStyle Marks { set => _marks = value; }

    // Gets the audience's picture too; null = no recording.
    public Recorder? Recorder { set => _recorder = value; }

    // A window on the main screen that shows the same picture; 0 = none.
    public nint Mirror { set => Volatile.Write(ref _mirror, value); }

    // Only this window is shown; 0 = the whole main screen, NoWindow = black,
    // ActiveWindow = the one being worked in, always another one.
    public nint Window { set => Volatile.Write(ref _only, value); }
    public const nint NoWindow = -1, ActiveWindow = -2;

    // Something it called does not come back (Windows, a driver, an antivirus
    // program in between): it is to be given up, and another one started.
    // UI thread only.
    public bool Stuck => _thread.IsAlive && _still >= 5;

    // Once a second, from the UI thread. Looks are counted, not time: the time a
    // PC sleeps would count too, and the paused picture would be lost on waking.
    public void Look()
    {
        var turn = Volatile.Read(ref _turn);
        _still = turn == _seen ? _still + 1 : 0;
        _seen = turn;
    }
    long _turn, _seen = -1;
    int _still;

    // gone: the shown window was closed or cannot be shown; also on the view thread.
    // window: 0 = on no screen, only for a recording.
    // failed is called on the view thread, after everything was let go.
    public ViewLoop(nint window, Rectangle main, Size output, double zoom, Motion motion, MarkStyle marks, bool paused, bool hidden, BreakCard? card, bool pattern, nint only, Action<nint> gone, Action<Exception> failed)
    {
        (_only, _gone) = (only, gone);
        (_motion, _marks, _paused, _hidden, _card) = (motion, marks, paused, hidden, card); // before the first picture
        (_window, _main, _output, _zoom, _pattern, _failed) = (window, main, output, zoom, pattern, failed);
        _thread = new Thread(Run) { IsBackground = true, Name = "view", Priority = ThreadPriority.AboveNormal };
        _thread.Start();
    }

    public void Stop()
    {
        _stop = true;
        if (!_thread.Join(Stuck ? 0 : 3000)) Log.Write("The view thread did not stop in time");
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
        nint only = 0;
        IFrameSource? source = null;
        try { Loop(gpu, ref source, ref only); }
        finally { source?.Dispose(); }
    }

    // From a source that never fails for a window: then it is black.
    IFrameSource Open(Gpu gpu, nint only)
    {
        IFrameSource source;
        if (only == 0) source = _pattern ? new PatternSource(gpu, _main) : new ScreenSource(gpu, _main);
        else if (only == NoWindow) source = new BlankSource(gpu, _output);
        else
        {
            source = new WindowSource(gpu, only, _main.Size);
        }
        // Until the first frame: never what was there before.
        gpu.BlackPicture();
        return source;
    }

    void Loop(Gpu gpu, ref IFrameSource? source, ref nint only)
    {
        double mouseX = 0, mouseY = 0;
        Follow? follow = null;
        Size size = default;
        var last = Stopwatch.GetTimestamp();
        View view = default, shown = default;
        bool frozen = false, dirty = false;
        nint mirror = 0;
        Recorder? recorder = null;
        BreakCard? card = null;
        var whole = new View(0, 0, _output.Width, _output.Height, 0, 0, _output.Width, _output.Height, 1);
        var clicks = new Clicks();
        Gpu.Marks marks = default, shownMarks = default;
        var held = Native.MouseButtons();
        // For ActiveWindow: the one shown now, and since when the last picture is
        // kept until the next one has sent its first.
        nint active = 0;
        long looked = 0, holding = 0, failed = 0;
        while (!_stop)
        {
            Volatile.Write(ref _turn, _turn + 1);
            if (Volatile.Read(ref _mirror) is var wanted && wanted != mirror)
            {
                gpu.SetMirror(mirror = wanted);
                dirty = true;
            }

            if (_card is var wantedCard && wantedCard != card)
            {
                card = wantedCard;
                gpu.SetCard(card?.Pixels);
                dirty = true;
            }

            if (_recorder is var record && record != recorder)
            {
                recorder = record;
                gpu.SetRecording(recorder?.Size ?? default);
            }

            var window = Volatile.Read(ref _only);
            var following = window == ActiveWindow;
            if (following)
            {
                if (Stopwatch.GetElapsedTime(looked).TotalMilliseconds > 60)
                {
                    looked = Stopwatch.GetTimestamp();
                    var next = AppWindows.Active();
                    if (next == 0 && active == 0) next = AppWindows.InFront(); // begun from the tray menu
                    // None: the last one stays.
                    if (next != 0 && next != active) (active, failed) = (next, 0);
                    // One that could not be captured is tried again now and then.
                    else if (next != 0 && failed != 0 && Stopwatch.GetElapsedTime(failed).TotalSeconds > 2)
                    {
                        source?.Dispose();
                        (source, failed) = (null, 0);
                    }
                }
                window = active == 0 ? NoWindow : active;
            }
            if (following && !frozen && source is WindowSource { Ready: true } && window != only)
            {
                gpu.Freeze();
                (frozen, holding) = (true, Stopwatch.GetTimestamp());
            }
            if (source == null || window != only)
            {
                var asked = Stopwatch.GetTimestamp();
                if (source != null && !frozen)
                {
                    // At once, before anything that may take its time: the old
                    // picture may be what the presenter wants to hide.
                    gpu.BlackPicture();
                    if (!_hidden) gpu.Draw(card != null ? whole : view, default);
                }
                source?.Dispose();
                source = null;
                source = Open(gpu, only = window);
                if (Stopwatch.GetElapsedTime(asked).TotalMilliseconds is > 500 and var ms) Log.Write($"Slow change of what is shown: {ms:F0} ms");
                (mouseX, mouseY, follow) = (gpu.PictureWidth / 2.0, gpu.PictureHeight / 2.0, null);
                dirty = true;
            }

            // Before the next frame is fetched: what stays is what was seen last.
            if (holding != 0 && (source is WindowSource { Ready: true } || Stopwatch.GetElapsedTime(holding).TotalSeconds > 1)) holding = 0;
            if ((_paused || holding != 0) != frozen)
            {
                frozen = !frozen;
                if (frozen) gpu.Freeze(); else gpu.Unfreeze();
                follow?.Restart();
                clicks.Clear();
                for (var i = 0; i < Clicks.Most; i++) marks.SetClick(i, 0, 0, 0, 0, false); // the ring stays as it was
                dirty = true;
            }

            var fresh = false;
            try { fresh = source.Update(); }
            catch (WindowGoneException e)
            {
                Log.Write(e.Message + ": black");
                if (following && !frozen)
                {
                    // Another one becomes active in a moment, no need for a black picture between.
                    gpu.Freeze();
                    (frozen, holding) = (true, Stopwatch.GetTimestamp());
                }
                failed = Stopwatch.GetTimestamp();
                source.Dispose();
                source = new BlankSource(gpu, _output);
                gpu.BlackPicture();
                (follow, fresh) = (null, true);
                _gone(only);
            }

            // Outside (on the extra screen, beside the window) the mouse does not
            // move the view: it stays where the mouse left.
            var under = Native.GetCursorPos(out var p) && source.Under(p.X, p.Y);
            if (under) (mouseX, mouseY) = (p.X - source.Area.X, p.Y - source.Area.Y);

            // Another source, or the window has another size.
            if (follow == null || size != new Size(gpu.PictureWidth, gpu.PictureHeight))
            {
                size = new Size(gpu.PictureWidth, gpu.PictureHeight);
                follow = new Follow(size.Width, size.Height, _output.Width, _output.Height);
                clicks.Clear();
            }
            // A small window is enlarged to fill the screen; zoom counts from there.
            // In a video a large one is made smaller too: 1x is all of it.
            var fit = ViewMath.Fit(size.Width, size.Height, _output.Width, _output.Height);
            var zoom = Zoom * (only == 0 ? 1 : _window == 0 ? fit : Math.Max(1, fit));

            // A long wait (locked PC) must not count as one long step.
            var now = Stopwatch.GetTimestamp();
            var seconds = Math.Min(0.1, Stopwatch.GetElapsedTime(last, now).TotalSeconds);
            last = now;
            if (!frozen || view == default) view = follow.Step(zoom, mouseX, mouseY, seconds, _motion, _held);

            var style = _marks;
            var buttons = Native.MouseButtons();
            clicks.Step(seconds);
            if (under && style.Clicks && !frozen && !_hidden)
            {
                if (buttons.Left && !held.Left) clicks.Add(mouseX, mouseY, false);
                if (buttons.Right && !held.Right) clicks.Add(mouseX, mouseY, true);
            }
            held = buttons;
            if (!frozen) marks = Marked(view, style, under && style.Ring && Native.PointerVisible(), mouseX, mouseY, clicks);
            if (card == null) dirty |= (fresh && !frozen) || view != shown || !marks.Same(shownMarks);
            if (recorder != null)
            {
                while (gpu.TakeRecorded(recorder.Spare, out var number, out var picture)) recorder.Add(number, picture);
                if (recorder.Due(out var next)) gpu.Record(card != null ? whole : view, card != null ? default : marks, next, _hidden);
            }
            if (_hidden)
            {
                dirty = true;
                Thread.Sleep(15);
            }
            else if (dirty)
            {
                (shown, shownMarks) = (view, marks);
                dirty = !gpu.Draw(card != null ? whole : view, card != null ? default : marks); // not visible right now: try again
                if (dirty) Thread.Sleep(100);
                else if (_window == 0) WaitForRefresh(); // no screen sets the pace
            }
            else WaitForRefresh();
        }
    }

    // From places in the picture to places on the extra screen.
    Gpu.Marks Marked(in View v, MarkStyle style, bool ring, double mouseX, double mouseY, Clicks clicks)
    {
        var radius = MarkStyle.Radius(_output.Height, v.Zoom);
        var color = MarkStyle.Colors[style.Color];
        var m = new Gpu.Marks
        {
            Line = (float)(radius / 9),
            Red = (color >> 16 & 255) / 255f, Green = (color >> 8 & 255) / 255f, Blue = (color & 255) / 255f,
        };
        if (ring) (m.RingX, m.RingY, m.RingR, m.RingA) = ((float)((mouseX - v.SrcX) * v.Zoom), (float)((mouseY - v.SrcY) * v.Zoom), (float)radius, 1);
        for (var i = 0; i < clicks.Count; i++)
        {
            var (x, y, right, size, strength) = clicks[i];
            m.SetClick(i, (x - v.SrcX) * v.Zoom, (y - v.SrcY) * v.Zoom, radius * size, strength, right);
        }
        return m;
    }

    // Nothing to draw: sleep until Windows has composed the next frame.
    static void WaitForRefresh()
    {
        var start = Stopwatch.GetTimestamp();
        if (Native.DwmFlush() < 0 || Stopwatch.GetElapsedTime(start).TotalMilliseconds < 1) Thread.Sleep(2);
    }
}
