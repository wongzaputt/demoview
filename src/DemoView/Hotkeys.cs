using DemoView.Interop;

namespace DemoView;

// Ctrl+Alt+key, anywhere in Windows. (Not Ctrl+Alt+Q: NgernKao uses it.)
public sealed class Hotkeys : NativeWindow, IDisposable
{
    readonly List<Action> _actions = [];

    public Hotkeys() => CreateHandle(new CreateParams { Parent = -3 }); // message-only window

    // False = another program has it already.
    public bool Add(Keys key, Action action)
    {
        const uint alt = 1, control = 2, noRepeat = 0x4000;
        _actions.Add(action);
        return Native.RegisterHotKey(Handle, _actions.Count, alt | control | noRepeat, (uint)key);
    }

    protected override void WndProc(ref Message m)
    {
        if (m.Msg == 0x0312 && (int)m.WParam is var id && id >= 1 && id <= _actions.Count) _actions[id - 1]();
        else base.WndProc(ref m);
    }

    public void Dispose()
    {
        for (var i = 1; i <= _actions.Count; i++) Native.UnregisterHotKey(Handle, i);
        DestroyHandle();
    }
}
