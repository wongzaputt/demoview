using DemoView.Interop;

namespace DemoView;

// Key combinations that work anywhere in Windows.
public sealed class Hotkeys : NativeWindow, IDisposable
{
    const int Trial = 0x1000;

    readonly List<(string Name, Action Do)> _actions = [];
    readonly HashSet<int> _registered = [];
    IReadOnlyDictionary<string, Chord?> _chords = new Dictionary<string, Chord?>();

    public Hotkeys() => CreateHandle(new CreateParams { Parent = -3 }); // message-only window

    public void Add(string name, Action action) => _actions.Add((name, action));

    // Actions whose combination another program has.
    public List<string> Taken { get; } = [];

    public void Set(IReadOnlyDictionary<string, Chord?> chords)
    {
        foreach (var id in _registered) Native.UnregisterHotKey(Handle, id);
        _registered.Clear();
        _chords = chords;
        Retry();
    }

    // Again for the missing ones: the other program may have been closed.
    public void Retry()
    {
        Taken.Clear();
        for (var i = 0; i < _actions.Count; i++)
        {
            if (_chords[_actions[i].Name] is not { } chord) continue;
            // One working key of a pair (main keys / number pad) is enough.
            int id = 2 * i + 1;
            if (!_registered.Contains(id) && Register(id, chord, chord.Key)) _registered.Add(id);
            if (chord.Twin != 0 && !_registered.Contains(id + 1) && Register(id + 1, chord, chord.Twin)) _registered.Add(id + 1);
            if (!_registered.Contains(id) && !_registered.Contains(id + 1)) Taken.Add(_actions[i].Name);
        }
    }

    // Whether another program has it, found out by asking for it for a moment.
    // Windows does not tell which program.
    public bool IsFree(Chord chord)
    {
        for (var i = 0; i < _actions.Count; i++)
            if (_chords[_actions[i].Name] == chord && (_registered.Contains(2 * i + 1) || _registered.Contains(2 * i + 2))) return true; // ours
        return Try(chord.Key) || (chord.Twin != 0 && Try(chord.Twin));

        bool Try(int key)
        {
            if (!Register(Trial, chord, key)) return false;
            Native.UnregisterHotKey(Handle, Trial);
            return true;
        }
    }

    bool Register(int id, Chord c, int key)
    {
        const uint alt = 1, control = 2, shift = 4, noRepeat = 0x4000;
        return Native.RegisterHotKey(Handle, id, (c.Alt ? alt : 0) | (c.Ctrl ? control : 0) | (c.Shift ? shift : 0) | noRepeat, (uint)key);
    }

    protected override void WndProc(ref Message m)
    {
        if (m.Msg == 0x0312)
        {
            // Not one that was given up a moment ago and was still on its way.
            if (_registered.Contains((int)m.WParam)) _actions[((int)m.WParam - 1) / 2].Do();
        }
        else base.WndProc(ref m);
    }

    public void Dispose()
    {
        foreach (var id in _registered) Native.UnregisterHotKey(Handle, id);
        _registered.Clear();
        DestroyHandle();
    }
}
