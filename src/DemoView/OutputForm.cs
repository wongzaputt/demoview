using DemoView.Interop;

namespace DemoView;

// The window on the extra screen: covers it, never takes the focus. In a
// preview it is an ordinary small window on the main screen instead.
public sealed class OutputForm : Form
{
    readonly Rectangle _screen;
    readonly bool _preview;

    public OutputForm(Rectangle screen, bool preview)
    {
        (_screen, _preview) = (screen, preview);
        AutoScaleMode = AutoScaleMode.None;
        BackColor = Color.Black;
        TopMost = true;
        SetStyle(ControlStyles.Opaque | ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint, true);
        if (preview)
        {
            Text = $"DemoView — จำลองจอเสริม {screen.Width}x{screen.Height}";
            FormBorderStyle = FormBorderStyle.FixedToolWindow;
            var area = Screen.PrimaryScreen!.WorkingArea;
            var scale = Math.Min(0.5, Math.Min(area.Width * 0.45 / screen.Width, area.Height * 0.6 / screen.Height));
            ClientSize = new Size((int)(screen.Width * scale), (int)(screen.Height * scale));
            StartPosition = FormStartPosition.Manual;
            Location = new Point(area.Right - Width - 16, area.Bottom - Height - 16);
        }
        else
        {
            Text = "DemoView";
            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.Manual;
            Bounds = screen;
        }
    }

    protected override bool ShowWithoutActivation => true;

    protected override CreateParams CreateParams
    {
        get
        {
            const int noActivate = 0x08000000, toolWindow = 0x80;
            var p = base.CreateParams;
            if (!_preview) p.ExStyle |= noActivate | toolWindow;
            return p;
        }
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        // The preview is on the captured screen: keep it out of its own picture.
        if (_preview && !Native.SetWindowDisplayAffinity(Handle, 0x11)) Log.Write("The preview window shows up in the capture");
    }

    // Until the first picture, which takes its place: else Windows shows white.
    protected override void OnPaint(PaintEventArgs e) => e.Graphics.Clear(Color.Black);

    protected override void OnShown(EventArgs e)
    {
        base.OnShown(e);
        if (!_preview) Native.SetWindowPos(Handle, -1, _screen.X, _screen.Y, _screen.Width, _screen.Height, 0x10); // topmost, no activate
    }

    protected override void WndProc(ref Message m)
    {
        const int mouseActivate = 0x21, dpiChanged = 0x2E0;
        if (!_preview)
        {
            if (m.Msg == mouseActivate) { m.Result = 3; return; } // a click does not take the focus
            if (m.Msg == dpiChanged) return;                      // the size is in real pixels, whatever the scale
        }
        base.WndProc(ref m);
    }
}
