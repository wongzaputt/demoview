namespace DemoView;

// "ตั้งปุ่มลัด" in the tray menu. The keys are chosen from lists, not pressed:
// a combination that another program has would go there and never arrive here.
public sealed class KeysForm : Form
{
    static readonly (string Text, bool Ctrl, bool Alt, bool Shift)[] Holds =
        [("Ctrl+Alt", true, true, false), ("Ctrl+Shift", true, false, true), ("Ctrl+Alt+Shift", true, true, true), ("ไม่ใช้ปุ่มลัด", false, false, false)];

    readonly List<(string Action, ComboBox Hold, ComboBox Key, Label State)> _rows = [];
    readonly IReadOnlyDictionary<string, Chord?> _before;
    readonly Func<Chord, bool> _isFree;
    readonly Button _save = new() { Text = "บันทึก", AutoSize = true, Padding = new Padding(14, 2, 14, 2) };
    // Another program may start or quit while this window is open.
    readonly System.Windows.Forms.Timer _again = new() { Interval = 2000 };
    bool _filling;

    // save: called with the new keys when the user presses "บันทึก".
    public KeysForm(IReadOnlyDictionary<string, Chord?> now, Func<Chord, bool> isFree, Action<Dictionary<string, Chord?>> save, Icon icon)
    {
        (_before, _isFree) = (now, isFree);
        SuspendLayout();
        Text = "ตั้งปุ่มลัด DemoView";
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

        var table = new TableLayoutPanel { ColumnCount = 4, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, Padding = new Padding(20, 12, 20, 16) };
        table.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        table.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        table.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        table.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 330)); // the words change: the window must not
        void Wide(Control c) { table.Controls.Add(c); table.SetColumnSpan(c, 4); }
        Label Words(string text) => new() { Text = text, AutoSize = true, UseMnemonic = false, Margin = new Padding(3, 8, 14, 6) };

        foreach (var (action, _) in Shortcuts.All)
        {
            var hold = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = 140 };
            hold.Items.AddRange(Holds.Select(h => (object)h.Text).ToArray());
            var key = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = 100, MaxDropDownItems = 16 };
            key.Items.AddRange(Chord.KeyNames.Select(k => (object)k.Name).ToArray());
            var state = new Label { AutoSize = false, Dock = DockStyle.Fill, UseMnemonic = false, TextAlign = ContentAlignment.MiddleLeft, Margin = new Padding(12, 3, 3, 3) };
            hold.SelectedIndexChanged += (_, _) => Check();
            key.SelectedIndexChanged += (_, _) => Check();
            table.Controls.Add(Words(HelpForm.NameOf(action)));
            table.Controls.Add(hold);
            table.Controls.Add(key);
            table.Controls.Add(state);
            _rows.Add((action, hold, key, state));
        }
        var note = Words("โปรแกรมตรวจได้เฉพาะปุ่มลัดที่โปรแกรมอื่นจองไว้กับ Windows และกำลังเปิดอยู่ตอนนี้\nปุ่มลัดภายในโปรแกรม (เช่นใน Excel หรือ Photoshop) ตรวจไม่ได้ และจะใช้ในโปรแกรมนั้นไม่ได้ระหว่างเปิด DemoView");
        note.ForeColor = Color.DimGray;
        Wide(note);

        var usual = new Button { Text = "ค่าเริ่มต้น", AutoSize = true, Padding = new Padding(8, 2, 8, 2) };
        usual.Click += (_, _) => Fill(Shortcuts.Read(null));
        var cancel = new Button { Text = "ยกเลิก", AutoSize = true, Padding = new Padding(8, 2, 8, 2), DialogResult = DialogResult.Cancel };
        cancel.Click += (_, _) => Close();
        _save.Click += (_, _) =>
        {
            Check(); // a program may have taken one since the last look
            if (!_save.Enabled) return;
            save(Chosen());
            Close();
        };
        var buttons = new FlowLayoutPanel { AutoSize = true, Anchor = AnchorStyles.Right };
        buttons.Controls.AddRange([usual, _save, cancel]);
        Wide(buttons);
        Controls.Add(table);
        CancelButton = cancel;
        ResumeLayout(true);
        Fill(now);
        _again.Tick += (_, _) => Check();
        _again.Start();
    }

    void Fill(IReadOnlyDictionary<string, Chord?> chords)
    {
        _filling = true;
        foreach (var (action, hold, key, _) in _rows)
        {
            // Without a hotkey the usual key waits there, in case one is wanted.
            var c = chords[action] ?? Shortcuts.All.First(a => a.Action == action).Usual;
            hold.SelectedIndex = chords[action] == null ? Holds.Length - 1 : Array.FindIndex(Holds, h => (h.Ctrl, h.Alt, h.Shift) == (c.Ctrl, c.Alt, c.Shift));
            key.SelectedIndex = Array.FindIndex(Chord.KeyNames, k => k.Code == c.Key);
        }
        _filling = false;
        Check();
    }

    Dictionary<string, Chord?> Chosen() => _rows.ToDictionary(r => r.Action, r =>
    {
        var (_, ctrl, alt, shift) = Holds[r.Hold.SelectedIndex];
        return ctrl ? new Chord(ctrl, alt, shift, Chord.KeyNames[r.Key.SelectedIndex].Code) : (Chord?)null;
    });

    void Check()
    {
        if (_filling) return;
        var chosen = Chosen();
        var twice = Shortcuts.Twice(chosen.Values);
        var fine = true;
        foreach (var (action, _, key, state) in _rows)
        {
            var c = chosen[action];
            key.Enabled = c != null;
            var (text, color, stops) = c is not { } chord ? ("ใช้จากเมนูที่ไอคอนแทน", Color.DimGray, false)
                : twice.Contains(chord) ? ("ซ้ำกับปุ่มลัดอื่นในหน้านี้", Color.Firebrick, true)
                : chord.Reserved ? ("ปุ่มนี้สงวนไว้ให้โปรแกรมอื่น เลือกปุ่มอื่น", Color.Firebrick, true)
                // One that was taken before may stay: it works once the other program is closed.
                : !_isFree(chord) ? ("โปรแกรมอื่นใช้อยู่ เลือกปุ่มอื่น", Color.Firebrick, chord != _before[action])
                : chord.OftenUsedInPrograms ? ("ว่าง แต่หลายโปรแกรมใช้ปุ่มแบบนี้ภายใน", Color.DarkOrange, false)
                : ("ใช้ได้", Color.SeaGreen, false);
            if (state.Text != text) state.Text = text;
            state.ForeColor = color;
            fine &= !stops;
        }
        _save.Enabled = fine;
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) _again.Dispose();
        base.Dispose(disposing);
    }
}
