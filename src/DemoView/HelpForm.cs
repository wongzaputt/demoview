namespace DemoView;

// "คู่มือการใช้" in the tray menu: every hotkey and what it does.
public sealed class HelpForm : Form
{
    static readonly (string Action, string Name, string Text)[] Rows =
    [
        (Shortcuts.Hide, "ซ่อน / แสดง (Hide)", "ซ่อนภาพของ DemoView เพื่อให้เห็นหน้าจอที่อยู่ข้างหลังบนจอเสริม กดอีกครั้งเพื่อแสดง ระหว่างซ่อน เมาส์ไปจอเสริมได้"),
        (Shortcuts.Pause, "หยุดภาพ (Pause)", "ผู้ชมเห็นภาพเดิมค้างไว้ ระหว่างที่คุณเปิดไฟล์หรือพิมพ์รหัสผ่าน กดอีกครั้งเพื่อแสดงภาพสดต่อ"),
        (Shortcuts.Hold, "ตรึงมุมมอง (Fix)", "ภาพไม่เลื่อนตามเมาส์ แต่ยังเป็นภาพสด เมาส์ออกนอกภาพได้ ซูมได้จากกลางภาพ กดอีกครั้งเพื่อให้ตามเมาส์ต่อ"),
        (Shortcuts.Break, "หน้าพัก (Break)", "ผู้ชมเห็นข้อความหรือรูปที่ตั้งไว้ ระหว่างที่คุณเตรียมงานบนจอหลัก กดอีกครั้งเพื่อกลับมา"),
        (Shortcuts.Lock, "ล็อกเมาส์ (Lock)", "เมาส์อยู่ในจอหลักเท่านั้น ไม่หลุดไปจอเสริม กดอีกครั้งเพื่อปลดล็อก"),
        (Shortcuts.Ring, "วงรอบเมาส์ (Ring)", "เปิดหรือปิดวงสีรอบเมาส์บนจอเสริม ให้ผู้ชมมองตามได้ง่าย คุณไม่เห็นวงนี้บนจอหลัก"),
        (Shortcuts.Record, "บันทึกวิดีโอ", "เริ่มหรือหยุดบันทึกสิ่งที่ผู้ชมเห็นพร้อมเสียงไมค์ เป็นไฟล์ MP4 ในโฟลเดอร์วิดีโอ ระหว่างบันทึกมีจุดแดงที่ไอคอน พักอยู่เป็นสองขีดแดง"),
        (Shortcuts.RecordWindow, "บันทึกหน้าต่าง", "บันทึกเฉพาะหน้าต่างที่ใช้อยู่ และย้ายตามเมื่อคลิกหน้าต่างอื่น รอบข้างเป็นสีดำ จอเสริมยังแสดงภาพเดิม กดอีกครั้งเพื่อหยุด"),
        (Shortcuts.RecordPause, "พักการบันทึก", "ช่วงที่พักไม่มีทั้งภาพและเสียงในวิดีโอ ผู้ชมยังเห็นภาพตามปกติ กดอีกครั้งเพื่อบันทึกต่อในไฟล์เดิม"),
        (Shortcuts.ZoomIn, "ซูมเข้า", "ขยายภาพทีละขั้น 1x, 1.25x, 1.5x, 2x, 3x ภาพเลื่อนตามเมาส์"),
        (Shortcuts.ZoomOut, "ซูมออก", "ลดขนาดทีละขั้น ถ้าจอหลักละเอียดกว่าจอเสริม ขั้นสุดท้ายคือย่อให้เห็นทั้งจอ"),
        (Shortcuts.ZoomReset, "กลับเป็น 1x", "เลิกซูมทันที"),
        (Shortcuts.Quit, "ออกจากโปรแกรม (Exit)", "กดสองครั้งติดกันภายใน 2 วินาที เพื่อกันการกดพลาด"),
    ];

    const string Start =
        "1.  ต่อจอเสริม กด Win+P แล้วเลือก \"ขยาย\" (Extend)\n" +
        "2.  เปิด DemoView ภาพจากจอหลักจะขึ้นที่จอเสริมเอง\n" +
        "3.  ใช้ปุ่มลัดด้านล่าง หรือคลิกขวาที่ไอคอน DemoView มุมขวาล่างของจอ";

    const string Notes =
        "•  ถ้าสองจอละเอียดเท่ากัน ที่ 1x จะเห็นทั้งจอและภาพไม่เลื่อน ต้องซูมก่อน\n" +
        "•  สีไอคอน: ฟ้า = แสดงสด   ส้ม = หยุดภาพ   เทา = ซ่อน   เขียว = หน้าพัก\n" +
        "•  เมนู \"แสดงตัวอย่างจอเสริมบนจอหลัก\": หน้าต่างเล็กที่แสดงสิ่งที่ผู้ชมเห็น โดยผู้ชมไม่เห็นหน้าต่างนี้\n    ปรับความทึบได้ 40–100% จากเมนู ระหว่างบันทึกหน้าต่าง จะแสดงภาพในวิดีโอแทน (ดูที่แถบชื่อ) เลือกดูภาพผู้ชมได้จากเมนู\n" +
        "•  เมนู \"ความนุ่มของการเลื่อน\": ยิ่งมาก ภาพยิ่งเลื่อนนุ่ม แต่ตามเมาส์ช้าลง\n" +
        "•  เมนู \"โซนนิ่ง\": ภาพอยู่นิ่งเมื่อเมาส์อยู่กลางภาพ และเลื่อนเมื่อเมาส์ใกล้ขอบ\n" +
        "•  เมนู \"แสดงอะไร\": แสดงทั้งจอหลัก หรือเฉพาะหน้าต่างเดียวพร้อมเมนูและกล่องโต้ตอบของมัน\n    ถ้าหน้าต่างนั้นถูกปิด จอเสริมจะดำ จนกว่าจะเลือกใหม่\n" +
        "•  เมนู \"ตั้งหน้าพัก…\": แก้ข้อความ หรือเลือกรูป เช่น โลโก้ ระหว่างพัก วิดีโอเป็นหน้าพักด้วย และไมค์ยังอัดเสียงอยู่ นอกจากจะพักการบันทึกด้วย\n" +
        "•  เมนู \"แสดงการคลิกให้ผู้ชม\": คลิกซ้ายเห็นวงเดียวขยายออก คลิกขวาเห็นสองวง\n" +
        "•  เมนู \"ตั้งปุ่มลัด…\": เปลี่ยนปุ่มลัด และดูว่าปุ่มไหนถูกโปรแกรมอื่นใช้อยู่\n" +
        "•  ระหว่างบันทึก ไมค์อัดเสียงตลอด แม้หยุดภาพหรือซ่อนอยู่ จนกว่าจะพักการบันทึก (ซ่อน = วิดีโอเป็นสีดำ) เลือกไมค์หรือปิดเสียงได้จากเมนู\n" +
        "•  เมนู \"ขนาดไฟล์วิดีโอ\": แบบไฟล์เล็กพอสำหรับงานหน้าจอทั่วไป แบบปกติเหมาะกับภาพเคลื่อนไหวมาก เลือกก่อนเริ่มบันทึก\n" +
        "•  เมนู \"จอเสริมที่ใช้\": เลือกจอเมื่อต่อไว้หลายจอ ถ้าจอที่เลือกไม่ได้ต่ออยู่ จะใช้จอแรกที่พบแทน\n" +
        "•  ระหว่างแสดง เครื่องและจอจะไม่ดับหรือล็อกเองเพราะไม่ได้ใช้งาน ปิดได้จากเมนู\n" +
        "•  โปรแกรมจำค่าที่ตั้งไว้ทั้งหมดไว้ใช้ครั้งหน้า ส่วนการหยุดภาพ การซ่อน การตรึง การพัก และหน้าต่างที่เลือกไม่จำ\n" +
        "•  ถ้าสายจอหลุดตอนหยุดภาพ เสียบกลับแล้วจอเสริมจะดำ จนกว่าจะเลิกหยุดภาพ\n" +
        "•  ถ้าไม่มีจอเสริม โปรแกรมจะรอ และเริ่มเองเมื่อต่อจอ ระหว่างรอ บันทึกวิดีโอได้ทั้งจอหลัก";

    public static string NameOf(string action) => Rows.First(r => r.Action == action).Name;

    // taken: actions whose hotkey another program has.
    public HelpForm(IReadOnlyDictionary<string, Chord?> chords, IReadOnlyCollection<string> taken, Icon icon)
    {
        SuspendLayout();
        Text = "คู่มือการใช้ DemoView";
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

        var table = new TableLayoutPanel { ColumnCount = 3, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, Padding = new Padding(20, 12, 20, 16) };
        void Wide(Control c) { table.Controls.Add(c); table.SetColumnSpan(c, 3); }
        Label Words(string text, FontStyle style = FontStyle.Regular, int max = 0, float size = 10) =>
            new() { Text = text, AutoSize = true, UseMnemonic = false, MaximumSize = new Size(max, 0), Margin = new Padding(3, 6, 14, 6), Font = new Font("Segoe UI", size, style) };

        Wide(Words("เริ่มใช้งาน", FontStyle.Bold, size: 12));
        Wide(Words(Start));
        Wide(Words("ปุ่มลัด (ใช้ได้จากทุกโปรแกรม)", FontStyle.Bold, size: 12));
        foreach (var (action, name, text) in Rows)
        {
            var key = Words(chords[action]?.ToString() ?? "—", FontStyle.Bold);
            key.BackColor = Color.FromArgb(232, 240, 250);
            key.Padding = new Padding(6, 3, 6, 3);
            table.Controls.Add(key);
            table.Controls.Add(Words(name, FontStyle.Bold));
            var what = Words(taken.Contains(action) ? text + "\n(ปุ่มนี้ถูกโปรแกรมอื่นใช้อยู่ เปลี่ยนได้จากเมนู \"ตั้งปุ่มลัด…\")" : text, max: 460);
            if (taken.Contains(action)) what.ForeColor = Color.Firebrick;
            table.Controls.Add(what);
        }
        Wide(Words("ควรรู้", FontStyle.Bold, size: 12));
        Wide(Words(Notes));
        var close = new Button { Text = "ปิด", AutoSize = true, Padding = new Padding(16, 2, 16, 2), Anchor = AnchorStyles.Right, DialogResult = DialogResult.OK };
        close.Click += (_, _) => Close();
        Wide(close);
        Controls.Add(table);
        AcceptButton = CancelButton = close;
        ResumeLayout(true);
    }

    protected override void OnLoad(EventArgs e)
    {
        base.OnLoad(e);
        FitIn(Screen.FromControl(this).WorkingArea);
    }

    // A low screen with a large scale (1080 at 150%): scroll instead of
    // running off the screen.
    public void FitIn(Rectangle area)
    {
        if (Height <= area.Height) return;
        var width = Width + SystemInformation.VerticalScrollBarWidth;
        AutoSize = false;
        AutoScroll = true;
        Bounds = new Rectangle(area.X + Math.Max(0, (area.Width - width) / 2), area.Y, Math.Min(width, area.Width), area.Height);
    }
}
