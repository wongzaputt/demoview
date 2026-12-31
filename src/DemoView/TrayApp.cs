using System.Diagnostics;
using System.Globalization;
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
        (_preview, _zoom) = (options.Preview, options.Zoom);
        _ui.CreateControl();
        _ = _ui.Handle; // so BeginInvoke works from the view thread

        BuildMenu();
        var taken = AddKeys();
        _restart.Tick += (_, _) => { _restart.Stop(); StartView(false); };
        SystemEvents.DisplaySettingsChanged += OnDisplayChanged;
        _icon.Visible = true;
        // After Application.Run has begun, so that Quit works from here too.
        _ui.BeginInvoke(() =>
        {
            StartView(true);
            if (!_closing && taken.Count > 0) Balloon("ปุ่มลัดถูกโปรแกรมอื่นใช้อยู่: " + string.Join(", ", taken) + "\nใช้เมนูที่ไอคอนนี้แทนได้");
        });
    }

    void BuildMenu()
    {
        var menu = new ContextMenuStrip();
        menu.Items.Add(_status);
        menu.Items.Add(new ToolStripSeparator());
        foreach (var z in ViewMath.ZoomSteps)
        {
            var item = new ToolStripMenuItem("ซูม " + ZoomText(z), null, (_, _) => SetZoom(z)) { Tag = z };
            if (z == 1) item.ShortcutKeyDisplayString = "Ctrl+Alt+0";
            _zoomItems.Add(item);
            menu.Items.Add(item);
        }
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add(new ToolStripMenuItem("ออกจากโปรแกรม", null, (_, _) => Quit()) { ShortcutKeyDisplayString = "Ctrl+Alt+End" });
        _icon.ContextMenuStrip = menu;
        _icon.Icon = TrayIcon();
        _icon.Text = "DemoView";
        ShowZoom();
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
        Add("End", Quit, Keys.End);
        return taken;
    }

    static string ZoomText(double z) => z.ToString("0.##", CultureInfo.InvariantCulture) + "x";

    void SetZoom(double zoom)
    {
        _zoom = zoom;
        if (_loop != null) _loop.Zoom = zoom;
        ShowZoom();
    }

    void ShowZoom()
    {
        foreach (var i in _zoomItems) i.Checked = Math.Abs((double)i.Tag! - _zoom) < 0.001;
    }

    void StartView(bool first)
    {
        StopView();
        var main = Screen.PrimaryScreen!;
        var extra = Screen.AllScreens.FirstOrDefault(s => !s.Primary);
        if (_preview == null && extra == null)
        {
            Status("ไม่พบจอเสริม กำลังรอ…");
            if (!first) return; // it was unplugged: come back when it is plugged in
            var answer = MessageBox.Show(
                "ไม่พบจอเสริม\n\nถ้าต่อจอไว้แล้ว ให้กด Win+P แล้วเลือก \"ขยาย\" (Extend)\n\n" +
                "ต้องการทดลองโดยเปิดหน้าต่างจำลองจอเสริมขนาด 1920x1080 หรือไม่?\n(ตอบ \"ไม่\" โปรแกรมจะรอจนกว่าจะต่อจอเสริม)",
                "DemoView", MessageBoxButtons.YesNoCancel, MessageBoxIcon.Information);
            if (answer == DialogResult.Cancel) { Quit(); return; }
            if (answer == DialogResult.Yes) _preview = new Size(1920, 1080);
            StartView(false); // a screen may have been plugged in meanwhile
            return;
        }

        var output = _preview is { } size ? new Rectangle(Point.Empty, size) : extra!.Bounds;
        Log.Write($"Start: main {main.Bounds}, extra {output}{(_preview != null ? " (preview)" : "")}, zoom {ZoomText(_zoom)}");
        var form = new OutputForm(output, _preview != null);
        form.FormClosed += (_, _) => { if (ReferenceEquals(form, _form)) Quit(); }; // the preview's X
        _form = form;
        form.Show();
        _startedAt = Stopwatch.GetTimestamp();
        _loop = new ViewLoop(form.Handle, main.Bounds, output.Size, _zoom, _options.Pattern,
            e => _ui.BeginInvoke(() => { if (ReferenceEquals(form, _form)) OnFailed(e); }));
        Status($"จอหลัก {main.Bounds.Width}x{main.Bounds.Height} → {(_preview != null ? "จำลอง" : "จอเสริม")} {output.Width}x{output.Height}");
    }

    void StopView()
    {
        _loop?.Stop();
        _loop = null;
        var form = _form;
        _form = null; // first, so closing it is not taken for the user's X
        form?.Close();
        form?.Dispose();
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
        Quit();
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
        _status.Text = text;
        var tip = "DemoView — " + text;
        _icon.Text = tip.Length > 120 ? tip[..120] : tip;
    }

    void Balloon(string text) => _icon.ShowBalloonTip(5000, "DemoView", text, ToolTipIcon.Info);

    void Quit()
    {
        if (_closing) return;
        _closing = true;
        _restart.Stop();
        SystemEvents.DisplaySettingsChanged -= OnDisplayChanged;
        StopView();
        _keys.Dispose();
        _icon.Visible = false;
        _icon.Dispose();
        Log.Write("Quit");
        ExitThread();
    }

    // Two screens, the small one lit. Drawn here: no file to ship.
    static Icon TrayIcon()
    {
        using var bmp = new Bitmap(32, 32);
        using (var g = Graphics.FromImage(bmp))
        {
            using var dark = new SolidBrush(Color.FromArgb(38, 50, 70));
            using var light = new SolidBrush(Color.FromArgb(60, 170, 255));
            using var edge = new Pen(Color.White, 2);
            g.FillRectangle(dark, 1, 3, 24, 17);
            g.DrawRectangle(edge, 1, 3, 24, 17);
            g.FillRectangle(light, 13, 14, 17, 13);
            g.DrawRectangle(edge, 13, 14, 17, 13);
        }
        return Icon.FromHandle(bmp.GetHicon()); // lives as long as the program
    }
}
