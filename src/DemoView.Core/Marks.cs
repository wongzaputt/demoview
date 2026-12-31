namespace DemoView;

// What the audience sees around the mouse. Drawn on the extra screen only.
public sealed record MarkStyle(bool Ring, int Color, bool Clicks)
{
    public static readonly uint[] Colors = [0xFFD21E, 0xFF3B30, 0x30D158, 0x32ADE6]; // yellow, red, green, blue

    // In pixels of the extra screen: the same share of any screen, and larger
    // when zoomed in, as the pointer is, but not as much.
    public static double Radius(int outH, double zoom) => 32 * outH / 1080.0 * Math.Sqrt(Math.Max(1, zoom));
}

// A circle that grows and fades where the mouse was clicked. It stays at that
// place of the picture while the view moves.
public sealed class Clicks
{
    public const int Most = 4;
    const double Life = 0.5; // seconds

    readonly List<(double X, double Y, bool Right, double Age)> _all = [];

    public int Count => _all.Count;

    public void Add(double x, double y, bool right)
    {
        if (_all.Count == Most) _all.RemoveAt(0);
        _all.Add((x, y, right, 0));
    }

    public void Step(double seconds)
    {
        for (var i = 0; i < _all.Count; i++) _all[i] = _all[i] with { Age = _all[i].Age + seconds };
        _all.RemoveAll(c => c.Age >= Life);
    }

    public void Clear() => _all.Clear();

    // Size: 1 = as large as the ring around the mouse. Strength: 1 to 0.
    public (double X, double Y, bool Right, double Size, double Strength) this[int i]
    {
        get
        {
            var (x, y, right, age) = _all[i];
            var left = 1 - age / Life;
            return (x, y, right, 1.7 - 1.3 * left * left, left);
        }
    }
}
