using System.Diagnostics;
using System.Runtime.InteropServices;
using DemoView.Interop;

namespace DemoView.Capture;

// One window and what belongs to it. Dialogs, menus and drop-down lists are
// windows of their own, so each has its own capture, and the picture is put
// together from them. Whatever else is on the screen is never in it.
public sealed class WindowSource : IFrameSource
{
    // A captured window: its last picture, kept because the others change too.
    sealed class Layer(Gpu gpu, nint window, Size room) : IDisposable
    {
        Task<CaptureSession>? _opening = CaptureSession.Open(gpu, window, room);
        long _looked = Stopwatch.GetTimestamp();
        double _waited;
        CaptureSession? _capture;
        nint _picture;
        Size _size;

        public nint Window => window;
        public Rectangle Bounds;
        public bool Ready => _picture != 0;
        public bool Late => _picture == 0 && _waited > 5;

        // COMException: the window cannot be captured.
        public bool Update()
        {
            // Nobody looks while the window is minimized or the PC sleeps, and no
            // picture can come then: a long time between two looks hardly counts.
            var now = Stopwatch.GetTimestamp();
            _waited += Math.Min(0.2, Stopwatch.GetElapsedTime(_looked, now).TotalSeconds);
            _looked = now;
            if (_opening is { IsCompleted: true } done)
            {
                _opening = null;
                var opened = done.GetAwaiter().GetResult();
                _capture?.Dispose();
                _capture = opened;
            }
            if (_capture == null) return false;
            var tooSmall = false;
            var fresh = _capture.Next((texture, size) =>
            {
                if (size.Width < 1 || size.Height < 1) return;
                tooSmall = size.Width > _capture.Room.Width || size.Height > _capture.Room.Height;
                if (tooSmall) return;
                if (size != _size)
                {
                    Com.Release(ref _picture);
                    _picture = gpu.NewTexture(size.Width, size.Height);
                    _size = size;
                }
                gpu.CopyPart(_picture, 0, 0, texture, size);
            });
            if (tooSmall && _opening == null) _opening = CaptureSession.Open(gpu, window, _capture.Room * 2);
            return fresh;
        }

        public void Draw(Rectangle area)
        {
            if (_picture != 0) gpu.CopyToPicture(_picture, Bounds.X - area.X, Bounds.Y - area.Y, _size);
        }

        public void Dispose()
        {
            _capture?.Dispose();
            _opening?.ContinueWith(t => { if (t.IsCompletedSuccessfully) t.Result.Dispose(); else _ = t.Exception; }, TaskScheduler.Default);
            Com.Release(ref _picture);
        }
    }

    const int MostLayers = 12;

    readonly Gpu _gpu;
    readonly nint _window;
    readonly Size _room;
    readonly List<Layer> _layers = []; // from back to front; the chosen window first
    readonly HashSet<nint> _refused = [];
    long _looked;
    bool _covered = true;

    public Rectangle Area { get; private set; }

    // The window is in the picture.
    public bool Ready { get; private set; }

    // Not when another window lies over this one: what the presenter does there
    // is nothing for the audience.
    public bool Under(int x, int y) => Area.Contains(x, y) && AppWindows.At(x, y) is var h && _layers.Exists(l => l.Window == h);

    // room: the size of the main screen; most windows never get larger.
    public WindowSource(Gpu gpu, nint window, Size room)
    {
        (_gpu, _window, _room) = (gpu, window, room);
        var main = new Layer(gpu, window, room);
        _layers.Add(main);
        main.Bounds = Area = AppWindows.Bounds(window);
        if (Area.Width < 1 || Area.Height < 1 || AppWindows.Minimized(window)) Area = new Rectangle(0, 0, room.Width, room.Height);
        gpu.CreatePicture(Area.Width, Area.Height);
        Log.Write($"Capture started, one window, {Area.Width}x{Area.Height}");
    }

    public bool Update()
    {
        if (!AppWindows.Exists(_window)) throw new WindowGoneException("was closed");
        if (AppWindows.Minimized(_window)) return false; // the last picture stays
        var changed = false;
        if (Stopwatch.GetElapsedTime(_looked).TotalMilliseconds > 30)
        {
            _looked = Stopwatch.GetTimestamp();
            changed = LookForOthers();
        }
        foreach (var layer in _layers.ToArray())
        {
            try { changed |= layer.Update(); }
            catch (COMException e) when (layer != _layers[0]) // gone already, or not to be captured
            {
                Log.Write("A window of the shown one cannot be captured: " + e.Message);
                _refused.Add(layer.Window);
                _layers.Remove(layer);
                layer.Dispose();
                continue;
            }
            catch (COMException e) { throw new WindowGoneException("cannot be captured: " + e.Message); }
            var bounds = AppWindows.Bounds(layer.Window);
            if (bounds.Width < 1 || bounds == layer.Bounds) continue;
            layer.Bounds = bounds;
            changed = true;
        }
        if (_layers[0].Late) throw new WindowGoneException("sends no picture");
        if (changed) Compose();
        return changed;
    }

    // Dialogs and menus that came or went.
    bool LookForOthers()
    {
        var now = AppWindows.BelongingTo(_window); // front to back
        _refused.IntersectWith(now);
        now.RemoveAll(_refused.Contains);
        if (now.Count > MostLayers) now.RemoveRange(MostLayers, now.Count - MostLayers);
        now.Reverse();
        if (_layers.Skip(1).Select(l => l.Window).SequenceEqual(now)) return false;

        var before = _layers.Skip(1).ToDictionary(l => l.Window);
        _layers.RemoveRange(1, _layers.Count - 1);
        foreach (var h in now)
        {
            if (!before.Remove(h, out var layer))
            {
                layer = new Layer(_gpu, h, default) { Bounds = AppWindows.Bounds(h) };
            }
            _layers.Add(layer);
        }
        foreach (var gone in before.Values) gone.Dispose();
        return true;
    }

    void Compose()
    {
        var area = _layers[0].Bounds;
        foreach (var layer in _layers) area = Rectangle.Union(area, layer.Bounds);
        if (area.Width < 1 || area.Height < 1) return;
        if (area.Size != Area.Size) _gpu.CreatePicture(area.Width, area.Height);
        Area = area;
        // A dialog larger than the window leaves corners that nobody fills.
        var covered = area == _layers[0].Bounds;
        if (!covered || !_covered) _gpu.BlackPicture();
        _covered = covered;
        foreach (var layer in _layers) layer.Draw(area);
        Ready = _layers[0].Ready;
    }

    public void Dispose()
    {
        foreach (var layer in _layers) layer.Dispose();
        _layers.Clear();
    }
}

public sealed class WindowGoneException(string why) : Exception("The shown window " + why);
