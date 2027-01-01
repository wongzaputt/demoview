using DemoView.Interop;

namespace DemoView;

// A small window on the main screen that shows what the audience sees, or what
// goes into the video when that is another picture. Windows leaves it out of the
// capture, so it is never on the extra screen or in the video.
// Closing only hides it: the view thread may be drawing on it.
public sealed class MirrorForm : Form
{
    // One for each view loop: a window can have one flip-model swap chain only, and
    // the loops cannot hand it over at a moment that both know.
    readonly Panel[] _pictures = [NewPicture(), NewPicture()];
    readonly Label _words = new() { ForeColor = Color.White, TextAlign = ContentAlignment.MiddleCenter, Dock = DockStyle.Fill, Font = new Font("Segoe UI", 11) };
    Size _output;
    (Size Output, Rectangle Bounds, Rectangle Left) _before; // the last change of shape

    // Moved or resized by the presenter.
    public event Action? Placed;

    // False: Windows would film this window. Then it must not be shown.
    public bool LeftOut { get; private set; }

    static Panel NewPicture() => new() { BackColor = Color.Black, Visible = false };

    // Where the view thread draws: the audience's loop, or the video's.
    public nint Picture(bool video) => _pictures[video ? 1 : 0].Handle;

    // For a new loop. The one before may hang and never let go of the old place.
    public void Renew(bool video)
    {
        ref var place = ref _pictures[video ? 1 : 0];
        Controls.Remove(place);
        place.Dispose();
        Controls.Add(place = NewPicture());
    }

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
        Controls.AddRange(_pictures);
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

    // live = false: words instead of a picture. video: whose picture it is.
    public void ShowPicture(bool live, bool video, Size output, string words, string title)
    {
        Text = title;
        _words.Text = words;
        if (_output != output)
        {
            var (area, was, frame) = (Screen.PrimaryScreen!.WorkingArea, (_output, Bounds), Height - ClientSize.Height);
            // Not touched since the change before: exactly where it was. Around
            // the middle of the screen WithHeight alone would not come back.
            var back = output == _before.Output && Bounds == _before.Left;
            _output = output;
            Bounds = back ? Settings.Inside(_before.Bounds, area) : Settings.WithHeight(Bounds, frame + ClientSize.Width * output.Height / output.Width, area);
            _before = (was._output, was.Bounds, Bounds);
        }
        Fit();
        (_pictures[0].Visible, _pictures[1].Visible) = (live && !video, live && video);
        _words.Visible = !live;
    }

    protected override void OnResize(EventArgs e)
    {
        base.OnResize(e);
        Fit();
    }

    // As large as fits, in the shape of the picture.
    void Fit()
    {
        var c = ClientSize;
        var w = Math.Min(c.Width, c.Height * _output.Width / _output.Height);
        var h = Math.Min(c.Height, c.Width * _output.Height / _output.Width);
        foreach (var p in _pictures) p.Bounds = new Rectangle((c.Width - w) / 2, (c.Height - h) / 2, w, h);
    }

    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        if (e.CloseReason == CloseReason.UserClosing) { e.Cancel = true; Hide(); }
        base.OnFormClosing(e);
    }
}
