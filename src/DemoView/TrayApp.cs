using System.Diagnostics;
using System.Globalization;
using DemoView.Interop;
using Microsoft.Win32;

namespace DemoView;

// The tray icon, the hotkeys, and when the view starts and stops.
public sealed class TrayApp : ApplicationContext
{
    readonly Options _options;
    readonly Control _ui = new();
    readonly NotifyIcon _icon = new();
    readonly ToolStripMenuItem _status = new() { Enabled = false };
    readonly List<ToolStripMenuItem> _zoomItems = [];
    readonly Hotkeys _keys = new();
    readonly System.Windows.Forms.Timer _restart = new();
    readonly System.Windows.Forms.Timer _mouse = new() { Interval = 200 };
    readonly System.Windows.Forms.Timer _quitOnce = new() { Interval = 2000 };
    readonly ToolStripMenuItem _hideItem, _pauseItem, _lockItem, _mirrorItem;
    readonly ToolStripMenuItem _opacityItem = new("ความทึบของหน้าต่างตัวอย่าง");
    readonly ToolStripMenuItem _smoothItem = new("ความนุ่มของการเลื่อน"), _quietItem;
    int _opacity; // per cent
    readonly Icon _live = TrayIcon(Color.FromArgb(60, 170, 255)), _pausedIcon = TrayIcon(Color.FromArgb(255, 150, 40)), _hiddenIcon = TrayIcon(Color.Gray);
    readonly System.Windows.Forms.Timer _save = new() { Interval = 1000 };
    readonly List<string> _taken;
    Settings _settings = SettingsFile.Load();
    HelpForm? _help;
    MirrorForm? _mirror;
    Rectangle _main;
    Size _output = new(1920, 1080);
    string _state = "";
    bool _hidden, _paused, _lock, _mouseKept;
    Size? _preview;
    double _zoom;
    OutputForm? _form;
    ViewLoop? _loop;
    long _startedAt;
    int _failures;
    bool _closing;

    public TrayApp(Options options)
    {
        _options = options;
        (_preview, _zoom) = (options.Preview, options.Zoom ?? _settings.Zoom);
        (_lock, _opacity) = (_settings.LockMouse, _settings.MirrorOpacity);
        _ui.CreateControl();
        _ = _ui.Handle; // so BeginInvoke works from the view thread

        _hideItem = new("ซ่อนภาพบนจอเสริม", null, (_, _) => ToggleHidden()) { ShortcutKeyDisplayString = "Ctrl+Alt+H" };
        _pauseItem = new("หยุดภาพชั่วคราว", null, (_, _) => TogglePaused()) { ShortcutKeyDisplayString = "Ctrl+Alt+P" };
        _lockItem = new("ล็อกเมาส์ไว้ในจอหลัก", null, (_, _) => ToggleLock()) { ShortcutKeyDisplayString = "Ctrl+Alt+L" };
        _mirrorItem = new("แสดงตัวอย่างจอเสริมบนจอหลัก", null, (_, _) => ToggleMirror());
        foreach (var (name, level) in new[] { ("ปิด (ตามเมาส์ทันที)", 0), ("น้อย", 1), ("กลาง", 2), ("มาก", 3) })
            _smoothItem.DropDownItems.Add(new ToolStripMenuItem(name, null, (_, _) => SetMotion(level, _settings.QuietZone)) { Tag = level });
        _quietItem = new("โซนนิ่ง (เลื่อนเมื่อเมาส์ใกล้ขอบภาพ)", null, (_, _) => SetMotion(_settings.Smooth, !_settings.QuietZone));
        foreach (var percent in new[] { 100, 90, 80, 70, 60, 50, 40 })
            _opacityItem.DropDownItems.Add(new ToolStripMenuItem(percent + "%" + (percent == 100 ? " (ทึบ)" : percent == 40 ? " (จางที่สุด)" : ""), null, (_, _) => SetOpacity(percent)) { Tag = percent });
        BuildMenu();
        _taken = AddKeys();
        _save.Tick += (_, _) => SaveNow();
        _mouse.Tick += (_, _) => KeepMouse();
        _quitOnce.Tick += (_, _) => { _quitOnce.Stop(); Balloon("ถ้าต้องการออกจากโปรแกรม ให้กด Ctrl+Alt+X สองครั้งติดกัน"); };
        _restart.Tick += (_, _) => { _restart.Stop(); StartView(false); };
        SystemEvents.DisplaySettingsChanged += OnDisplayChanged;
        _icon.Visible = true;
        // After Application.Run has begun, so that Quit works from here too.
        _ui.BeginInvoke(() =>
        {
            StartView(true);
            if (!_closing && _settings.Mirror && _preview == null) ToggleMirror();
            if (!_closing && _taken.Count > 0) Balloon("ปุ่มลัดถูกโปรแกรมอื่นใช้อยู่: " + string.Join(", ", _taken) + "\nใช้เมนูที่ไอคอนนี้แทนได้");
        });
    }

    void BuildMenu()
    {
        var menu = new ContextMenuStrip();
        menu.Items.Add(_status);
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.AddRange(new ToolStripItem[] { _hideItem, _pauseItem, _lockItem, _mirrorItem, _opacityItem });
        menu.Items.Add(new ToolStripSeparator());
        foreach (var z in ViewMath.ZoomSteps)
        {
            var item = new ToolStripMenuItem("ซูม " + ZoomText(z), null, (_, _) => SetZoom(z)) { Tag = z };
            if (z == 1) item.ShortcutKeyDisplayString = "Ctrl+Alt+0";
            _zoomItems.Add(item);
            menu.Items.Add(item);
        }
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.AddRange(new ToolStripItem[] { _smoothItem, _quietItem });
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add(new ToolStripMenuItem("คู่มือการใช้", null, (_, _) => ShowHelp()));
        menu.Items.Add(new ToolStripMenuItem("ออกจากโปรแกรม", null, (_, _) => Quit("menu")) { ShortcutKeyDisplayString = "Ctrl+Alt+X สองครั้ง" });
        _icon.ContextMenuStrip = menu;
        ShowState();
        ShowZoom();
        ShowMotion();
    }

    List<string> AddKeys()
    {
        var taken = new List<string>();
        void Add(string name, Action action, params Keys[] keys)
        {
            // One working key of the pair (main keys / number pad) is enough.
            var ok = false;
            foreach (var k in keys) ok |= _keys.Add(k, action);
            if (!ok) taken.Add("Ctrl+Alt+" + name);
        }
        Add("+", () => SetZoom(ViewMath.Step(_zoom, +1)), Keys.Oemplus, Keys.Add);
        Add("-", () => SetZoom(ViewMath.Step(_zoom, -1)), Keys.OemMinus, Keys.Subtract);
        Add("0", () => SetZoom(1), Keys.D0, Keys.NumPad0);
        Add("H", ToggleHidden, Keys.H);
        Add("P", TogglePaused, Keys.P);
        Add("L", ToggleLock, Keys.L);
        Add("X", QuitKey, Keys.X); // not Q: that is NgernKao's
        return taken;
    }

    static string ZoomText(double z) => z.ToString("0.##", CultureInfo.InvariantCulture) + "x";

    void SetZoom(double zoom)
    {
        _zoom = zoom;
        if (_loop != null) _loop.Zoom = zoom;
        ShowZoom();
        _settings = _settings with { Zoom = zoom }; // here only: --zoom is for one run
        Remember();
    }

    Motion MotionNow => new(Motion.Levels[_settings.Smooth], _settings.QuietZone);

    void SetMotion(int smooth, bool quiet)
    {
        _settings = _settings with { Smooth = smooth, QuietZone = quiet };
        if (_loop != null) _loop.Motion = MotionNow;
        ShowMotion();
        Remember();
    }

    void ShowMotion()
    {
        foreach (ToolStripMenuItem i in _smoothItem.DropDownItems) i.Checked = (int)i.Tag! == _settings.Smooth;
        _quietItem.Checked = _settings.QuietZone;
    }

    void ShowZoom()
    {
        foreach (var i in _zoomItems) i.Checked = Math.Abs((double)i.Tag! - _zoom) < 0.001;
    }

    void ToggleHidden()
    {
        _hidden = !_hidden;
        if (_hidden) _form?.Hide();
        if (_loop != null) _loop.Hidden = _hidden;
        if (!_hidden) _form?.Show();
        ShowState();
        KeepMouse();
    }

    void TogglePaused()
    {
        _paused = !_paused;
        if (_loop != null) _loop.Paused = _paused;
        ShowState();
    }

    // What the audience sees, small, on the main screen. It is never in the
    // picture itself: if Windows cannot leave it out, it is not shown.
    void ToggleMirror()
    {
        if (_mirror == null)
        {
            Rectangle? last = _settings.MirrorBounds is [var x, var y, var w, var h] ? new Rectangle(x, y, w, h) : null;
            _mirror = new MirrorForm(_icon.Icon!, _output, last);
            _mirror.Placed += Remember;
            _mirror.VisibleChanged += (_, _) =>
            {
                if (_closing) return;
                ShowState();
                Remember();
            };
        }
        if (_mirror.Visible) _mirror.Hide();
        else if (_mirror.LeftOut) _mirror.Show();
        else Balloon("Windows เครื่องนี้กันหน้าต่างตัวอย่างออกจากจอเสริมไม่ได้ จึงไม่เปิดให้");
    }

    void SetOpacity(int percent)
    {
        _opacity = percent;
        UpdateMirror();
        Remember();
    }

    void UpdateMirror()
    {
        foreach (ToolStripMenuItem i in _opacityItem.DropDownItems) i.Checked = (int)i.Tag! == _opacity;
        _opacityItem.Enabled = _preview == null;
        _mirrorItem.Enabled = _preview == null; // the preview shows the same already
        _mirrorItem.Checked = _mirror?.Visible == true;
        if (_mirror == null) return;
        _mirror.Opacity = _opacity / 100.0;
        var live = _mirror.Visible && !_hidden && _loop != null && _preview == null;
        _mirror.ShowPicture(live, _output, _hidden ? "ซ่อนอยู่ ผู้ชมเห็นหน้าจอที่อยู่ข้างหลัง" : "ยังไม่ได้แสดงบนจอเสริม", _hidden ? "ซ่อนอยู่" : _paused ? "หยุดภาพอยู่" : live ? "แสดงสด" : "รอจอเสริม");
        if (_loop != null) _loop.Mirror = live ? _mirror.Picture : 0;
    }

    void ToggleLock()
    {
        _lock = !_lock;
        ShowState();
        KeepMouse();
        Remember();
    }

    // Written a second after the last change, so that nothing is lost when
    // Windows shuts down, and a row of changes is written once.
    void Remember()
    {
        _settings = _settings with
        {
            LockMouse = _lock, MirrorOpacity = _opacity,
            Mirror = _mirror?.Visible ?? _settings.Mirror,
            MirrorBounds = _mirror is { } m ? [m.Left, m.Top, m.Width, m.Height] : _settings.MirrorBounds,
        };
        _save.Stop();
        _save.Start();
    }

    void SaveNow()
    {
        _save.Stop();
        SettingsFile.Save(_settings);
    }

    // The mouse stays on the main screen while the picture is on the extra one.
    // Hidden, waiting for a screen or a preview: it may go anywhere.
    void KeepMouse()
    {
        var keep = _lock && !_hidden && _preview == null && _form != null;
        _mouse.Enabled = keep;
        if (keep) Native.KeepMouseIn(_main);
        else if (_mouseKept) Native.FreeMouse();
        _mouseKept = keep;
    }

    // One press by accident must not end a demonstration.
    void QuitKey()
    {
        if (_quitOnce.Enabled) Quit("hotkey");
        else _quitOnce.Start();
    }

    void ShowHelp()
    {
        if (_help == null)
        {
            _help = new HelpForm(_taken, _icon.Icon!);
            _help.FormClosed += (_, _) => _help = null;
            _help.Show();
        }
        _help.Activate();
    }

    void StartView(bool first)
    {
        StopView();
        var main = Screen.PrimaryScreen!;
        _main = main.Bounds;
        var extra = Screen.AllScreens.FirstOrDefault(s => !s.Primary);
        if (_preview == null && extra == null)
        {
            Status("ไม่พบจอเสริม กำลังรอ…");
            if (!first) return; // it was unplugged: come back when it is plugged in
            var answer = MessageBox.Show(
                "ไม่พบจอเสริม\n\nถ้าต่อจอไว้แล้ว ให้กด Win+P แล้วเลือก \"ขยาย\" (Extend)\n\n" +
                "ต้องการทดลองโดยเปิดหน้าต่างจำลองจอเสริมขนาด 1920x1080 หรือไม่?\n(ตอบ \"ไม่\" โปรแกรมจะรอจนกว่าจะต่อจอเสริม)",
                "DemoView", MessageBoxButtons.YesNoCancel, MessageBoxIcon.Information);
            if (answer == DialogResult.Cancel) { Quit("no extra screen, cancelled"); return; }
            if (answer == DialogResult.Yes) _preview = new Size(1920, 1080);
            StartView(false); // a screen may have been plugged in meanwhile
            return;
        }

        var output = _preview is { } size ? new Rectangle(Point.Empty, size) : extra!.Bounds;
        _output = output.Size;
        Log.Write($"Start: main {main.Bounds}, extra {output}{(_preview != null ? " (preview)" : "")}, zoom {ZoomText(_zoom)}");
        var form = new OutputForm(output, _preview != null);
        form.FormClosed += (_, e) => { if (ReferenceEquals(form, _form)) Quit("window closed, " + e.CloseReason); }; // the preview's X
        _form = form;
        if (!_hidden) form.Show();
        _startedAt = Stopwatch.GetTimestamp();
        _loop = new ViewLoop(form.Handle, main.Bounds, output.Size, _zoom, MotionNow, _paused, _hidden, _options.Pattern,
            e => _ui.BeginInvoke(() => { if (ReferenceEquals(form, _form)) OnFailed(e); }));
        Status($"จอหลัก {main.Bounds.Width}x{main.Bounds.Height} → {(_preview != null ? "จำลอง" : "จอเสริม")} {output.Width}x{output.Height}");
        KeepMouse();
    }

    void StopView()
    {
        _loop?.Stop();
        _loop = null;
        var form = _form;
        _form = null; // first, so closing it is not taken for the user's X
        form?.Close();
        form?.Dispose();
        KeepMouse();
        UpdateMirror();
    }

    // A changed resolution, a graphics card reset: start again. Give up only
    // when it keeps failing right away.
    void OnFailed(Exception e)
    {
        if (Stopwatch.GetElapsedTime(_startedAt).TotalSeconds > 10) _failures = 0;
        StopView();
        if (++_failures <= 5) { RestartIn(1000); return; }
        Status("แสดงภาพไม่ได้");
        MessageBox.Show($"แสดงภาพบนจอเสริมไม่ได้\n\n{e.Message}\n\nรายละเอียดอยู่ในไฟล์ {Log.File}", "DemoView", MessageBoxButtons.OK, MessageBoxIcon.Error);
        Quit("cannot show the picture");
    }

    // Plugged, unplugged, another resolution. The old window must go at once:
    // Windows moves it over the main screen when its screen is gone.
    void OnDisplayChanged(object? sender, EventArgs e) => _ui.BeginInvoke(() =>
    {
        if (_closing) return;
        if (_form == null && !_restart.Enabled && _preview == null && Screen.AllScreens.Length < 2) return; // still waiting
        Log.Write("Screens changed");
        StopView();
        RestartIn(800); // Windows sends several of these in a row
    });

    void RestartIn(int ms)
    {
        _restart.Stop();
        _restart.Interval = ms;
        _restart.Start();
    }

    void Status(string text)
    {
        _state = text;
        ShowState();
    }

    void ShowState()
    {
        (_hideItem.Checked, _pauseItem.Checked, _lockItem.Checked) = (_hidden, _paused, _lock);
        _status.Text = _state;
        _icon.Icon = _hidden ? _hiddenIcon : _paused ? _pausedIcon : _live;
        var tip = "DemoView — " + (_hidden ? "ซ่อนอยู่ — " : "") + (_paused ? "หยุดภาพอยู่ — " : "") + _state;
        _icon.Text = tip.Length > 120 ? tip[..120] : tip;
        UpdateMirror();
    }

    void Balloon(string text) => _icon.ShowBalloonTip(5000, "DemoView", text, ToolTipIcon.Info);

    void Quit(string why)
    {
        if (_closing) return;
        _closing = true;
        _restart.Stop();
        _quitOnce.Stop();
        if (_save.Enabled) SaveNow();
        _help?.Close();
        SystemEvents.DisplaySettingsChanged -= OnDisplayChanged;
        StopView();
        _mirror?.Dispose();
        _keys.Dispose();
        _icon.Visible = false;
        _icon.Dispose();
        Log.Write("Quit: " + why);
        ExitThread();
    }

    // Two screens, the small one lit: blue live, orange paused, grey hidden. Drawn here: no file to ship.
    static Icon TrayIcon(Color lit)
    {
        using var bmp = new Bitmap(32, 32);
        using (var g = Graphics.FromImage(bmp))
        {
            using var dark = new SolidBrush(Color.FromArgb(38, 50, 70));
            using var light = new SolidBrush(lit);
            using var edge = new Pen(Color.White, 2);
            g.FillRectangle(dark, 1, 3, 24, 17);
            g.DrawRectangle(edge, 1, 3, 24, 17);
            g.FillRectangle(light, 13, 14, 17, 13);
            g.DrawRectangle(edge, 13, 14, 17, 13);
        }
        return Icon.FromHandle(bmp.GetHicon()); // lives as long as the program
    }
}
