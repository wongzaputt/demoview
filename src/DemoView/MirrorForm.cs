using DemoView.Interop;

namespace DemoView;

// A small window on the main screen that shows what the audience sees. Windows
// leaves it out of the capture, so it never appears on the extra screen.
// Closing only hides it: the view thread may be drawing on it.
public sealed class MirrorForm : Form
{
    readonly Panel _picture = new() { BackColor = Color.Black };
    readonly Label _words = new() { ForeColor = Color.White, TextAlign = ContentAlignment.MiddleCenter, Dock = DockStyle.Fill, Font = new Font("Segoe UI", 11) };
    Size _output;

    // Moved or resized by the presenter.
    public event Action? Placed;

    // False: Windows would film this window. Then it must not be shown.
    public bool LeftOut { get; private set; }

    // Where the view thread draws.
    public nint Picture => _picture.Handle;

    // bounds: where it was the last time.
    public MirrorForm(Icon icon, Size output, Rectangle? bounds)
    {
        _output = output;
        Icon = icon;
        AutoScaleMode = AutoScaleMode.None;
        BackColor = Color.Black;
        TopMost = true;
        ShowInTaskbar = false;
        FormBorderStyle = FormBorderStyle.SizableToolWindow;
        StartPosition = FormStartPosition.Manual;
        Controls.Add(_picture);
        Controls.Add(_words);
        _ = Handle; // sets LeftOut
        var area = Screen.PrimaryScreen!.WorkingArea;
        var width = Math.Min(480 * DeviceDpi / 96, area.Width / 3);
        ClientSize = new Size(width, width * output.Height / output.Width);
        MinimumSize = new Size(240, 140);
        Location = new Point(area.Right - Width - 16, area.Bottom - Height - 16);
        if (bounds is { } b) Bounds = b;
        StayOnMain();
    }

    // Never on the extra screen: there it would cover the audience's picture.
    public void StayOnMain()
    {
        var inside = Settings.Inside(Bounds, Screen.PrimaryScreen!.WorkingArea);
        if (inside != Bounds) Bounds = inside;
    }

    protected override void OnResizeEnd(EventArgs e) // the mouse let go of it
    {
        base.OnResizeEnd(e);
        StayOnMain();
        Placed?.Invoke();
    }

    // Moved by the keyboard (Win+Shift+arrow) or by Windows.
    protected override void OnMove(EventArgs e)
    {
        base.OnMove(e);
        if (Visible && MouseButtons == MouseButtons.None) BeginInvoke(StayOnMain);
    }

    protected override bool ShowWithoutActivation => true;

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        LeftOut = Native.SetWindowDisplayAffinity(Handle, 0x11); // WDA_EXCLUDEFROMCAPTURE
        if (!LeftOut) Log.Write("Windows cannot leave the mirror out of the capture");
    }

    // live = false: words instead of a picture.
    public void ShowPicture(bool live, Size output, string words, string state)
    {
        Text = "ผู้ชมเห็น — " + state;
        _words.Text = words;
        if (_output != output)
        {
            _output = output;
            ClientSize = new Size(ClientSize.Width, ClientSize.Width * output.Height / output.Width);
        }
        Fit();
        _picture.Visible = live;
        _words.Visible = !live;
    }

    protected override void OnResize(EventArgs e)
    {
        base.OnResize(e);
        Fit();
    }

    // As large as fits, in the shape of the extra screen.
    void Fit()
    {
        var c = ClientSize;
        var w = Math.Min(c.Width, c.Height * _output.Width / _output.Height);
        var h = Math.Min(c.Height, c.Width * _output.Height / _output.Width);
        _picture.Bounds = new Rectangle((c.Width - w) / 2, (c.Height - h) / 2, w, h);
    }

    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        if (e.CloseReason == CloseReason.UserClosing) { e.Cancel = true; Hide(); }
        base.OnFormClosing(e);
    }
}
