namespace DemoView;

// "ตั้งหน้าพัก" in the tray menu: the words or the picture, and how it looks.
public sealed class BreakForm : Form
{
    readonly TextBox _text = new() { Multiline = true, AcceptsReturn = true, Width = 480, Height = 64, MaxLength = Settings.LongestBreakText };
    readonly Label _file = new() { AutoSize = false, Width = 480, Height = 26, AutoEllipsis = true, UseMnemonic = false, ForeColor = Color.DimGray, TextAlign = ContentAlignment.MiddleLeft };
    readonly Panel _look = new() { Width = 480, Height = 270, Margin = new Padding(3, 6, 3, 10) };
    readonly Button _none;
    string? _picture;
    Bitmap? _logo;

    public BreakForm(string text, string? picture, Action<string, string?> save, Icon icon)
    {
        SuspendLayout();
        Text = "ตั้งหน้าพัก DemoView";
        Icon = icon;
        Font = new Font("Segoe UI", 10);
        BackColor = Color.White;
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = MinimizeBox = false;
        StartPosition = FormStartPosition.CenterScreen;
        AutoScaleDimensions = new SizeF(96, 96);
        AutoScaleMode = AutoScaleMode.Dpi;
        AutoSize = true;
        AutoSizeMode = AutoSizeMode.GrowAndShrink;

        static Button Push(string words) => new() { Text = words, AutoSize = true, Padding = new Padding(8, 2, 8, 2) };
        static Label Words(string words) => new() { Text = words, AutoSize = true, Margin = new Padding(3, 8, 3, 4) };
        static FlowLayoutPanel Row(params Control[] controls)
        {
            var row = new FlowLayoutPanel { AutoSize = true, WrapContents = false };
            row.Controls.AddRange(controls);
            return row;
        }
        var choose = Push("เลือกรูป…");
        choose.Click += (_, _) => Choose();
        _none = Push("ไม่ใช้รูป");
        _none.Click += (_, _) => Use(null);
        var keep = Push("บันทึก");
        keep.Click += (_, _) => { save(_text.Text, _picture); Close(); };
        var cancel = Push("ยกเลิก");
        cancel.Click += (_, _) => Close();
        var buttons = Row(keep, cancel);
        buttons.Anchor = AnchorStyles.Right;

        var all = new FlowLayoutPanel { FlowDirection = FlowDirection.TopDown, WrapContents = false, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, Padding = new Padding(20, 12, 20, 16) };
        all.Controls.AddRange([Words("ข้อความ"), _text, Words("หรือรูป เช่น โลโก้ (แสดงแทนข้อความ)"), Row(choose, _none), _file, Words("ผู้ชมจะเห็นแบบนี้"), _look, buttons]);
        Controls.Add(all);
        CancelButton = cancel;
        ResumeLayout(true);

        _look.Paint += (_, e) => BreakCard.Draw(e.Graphics, _look.ClientSize, Settings.BreakTextOr(_text.Text), _logo);
        _text.Text = text.ReplaceLineEndings("\r\n");
        _text.TextChanged += (_, _) => _look.Invalidate();
        Use(picture);
    }

    void Choose()
    {
        using var dialog = new OpenFileDialog { Filter = "รูปภาพ (PNG, JPG, BMP)|*.png;*.jpg;*.jpeg;*.bmp", RestoreDirectory = true };
        // The program may have been quit by its hotkey meanwhile.
        if (dialog.ShowDialog(this) == DialogResult.OK && !IsDisposed) Use(dialog.FileName);
    }

    void Use(string? picture)
    {
        _logo?.Dispose();
        _logo = BreakCard.Load(_picture = picture);
        _none.Enabled = picture != null;
        _file.Text = picture == null ? "ไม่ได้เลือกรูป ใช้ข้อความด้านบน" : _logo != null ? Path.GetFileName(picture) : "เปิดรูปนี้ไม่ได้ จึงใช้ข้อความแทน: " + Path.GetFileName(picture);
        _file.ForeColor = picture != null && _logo == null ? Color.Firebrick : Color.DimGray;
        _look.Invalidate();
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) _logo?.Dispose();
        base.Dispose(disposing);
    }
}
