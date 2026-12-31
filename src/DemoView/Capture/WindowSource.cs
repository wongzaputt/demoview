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
        CaptureSession _capture = new(gpu, 0, window, room);
        nint _picture;
        Size _size;

        public nint Window => window;
        public Rectangle Bounds;

        public bool Update()
        {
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
            if (tooSmall)
            {
                var room = _capture.Room * 2;
                _capture.Dispose();
                _capture = new CaptureSession(gpu, 0, window, room);
            }
            return fresh;
        }

        public void Draw(Rectangle area)
        {
            if (_picture != 0) gpu.CopyToPicture(_picture, Bounds.X - area.X, Bounds.Y - area.Y, _size);
        }

        public void Dispose()
        {
            _capture.Dispose();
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
        if (!AppWindows.Exists(_window)) throw new WindowGoneException();
        if (AppWindows.Minimized(_window)) return false; // the last picture stays
        var changed = false;
        if (Stopwatch.GetElapsedTime(_looked).TotalMilliseconds > 30)
        {
            _looked = Stopwatch.GetTimestamp();
            changed = LookForOthers();
        }
        foreach (var layer in _layers)
        {
            changed |= layer.Update();
            var bounds = AppWindows.Bounds(layer.Window);
            if (bounds.Width < 1 || bounds == layer.Bounds) continue;
            layer.Bounds = bounds;
            changed = true;
        }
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
                try { layer = new Layer(_gpu, h, default) { Bounds = AppWindows.Bounds(h) }; }
                catch (COMException) { _refused.Add(h); continue; } // gone already, or not to be captured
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
    }

    public void Dispose()
    {
        foreach (var layer in _layers) layer.Dispose();
        _layers.Clear();
    }
}

public sealed class WindowGoneException() : Exception("The window was closed");
