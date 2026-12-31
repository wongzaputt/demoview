namespace DemoView;

// "คู่มือการใช้" in the tray menu: every hotkey and what it does.
public sealed class HelpForm : Form
{
    static readonly (string Keys, string Name, string Text)[] Rows =
    [
        ("Ctrl+Alt+H", "ซ่อน / แสดง (Hide)", "ซ่อนภาพของ DemoView เพื่อให้เห็นหน้าจอที่อยู่ข้างหลังบนจอเสริม กดอีกครั้งเพื่อแสดง ระหว่างซ่อน เมาส์ไปจอเสริมได้"),
        ("Ctrl+Alt+P", "หยุดภาพ (Pause)", "ผู้ชมเห็นภาพเดิมค้างไว้ ระหว่างที่คุณเปิดไฟล์หรือพิมพ์รหัสผ่าน กดอีกครั้งเพื่อแสดงภาพสดต่อ"),
        ("Ctrl+Alt+L", "ล็อกเมาส์ (Lock)", "เมาส์อยู่ในจอหลักเท่านั้น ไม่หลุดไปจอเสริม กดอีกครั้งเพื่อปลดล็อก"),
        ("Ctrl+Alt++", "ซูมเข้า", "ขยายภาพทีละขั้น 1x, 1.25x, 1.5x, 2x, 3x ภาพเลื่อนตามเมาส์"),
        ("Ctrl+Alt+-", "ซูมออก", "ลดขนาดทีละขั้น"),
        ("Ctrl+Alt+0", "กลับเป็น 1x", "เลิกซูมทันที"),
        ("Ctrl+Alt+X", "ออกจากโปรแกรม (Exit)", "กดสองครั้งติดกันภายใน 2 วินาที เพื่อกันการกดพลาด"),
    ];

    const string Start =
        "1.  ต่อจอเสริม กด Win+P แล้วเลือก \"ขยาย\" (Extend)\n" +
        "2.  เปิด DemoView ภาพจากจอหลักจะขึ้นที่จอเสริมเอง\n" +
        "3.  ใช้ปุ่มลัดด้านล่าง หรือคลิกขวาที่ไอคอน DemoView มุมขวาล่างของจอ";

    const string Notes =
        "•  ถ้าสองจอละเอียดเท่ากัน ที่ 1x จะเห็นทั้งจอและภาพไม่เลื่อน ต้องซูมก่อน\n" +
        "•  สีไอคอน: ฟ้า = แสดงสด   ส้ม = หยุดภาพ   เทา = ซ่อน\n" +
        "•  เมนู \"แสดงตัวอย่างจอเสริมบนจอหลัก\": หน้าต่างเล็กที่แสดงสิ่งที่ผู้ชมเห็น โดยผู้ชมไม่เห็นหน้าต่างนี้\n    ปรับความทึบได้ 40–100% จากเมนู\n" +
        "•  เมนู \"ความนุ่มของการเลื่อน\": ยิ่งมาก ภาพยิ่งเลื่อนนุ่ม แต่ตามเมาส์ช้าลง\n" +
        "•  เมนู \"โซนนิ่ง\": ภาพอยู่นิ่งเมื่อเมาส์อยู่กลางภาพ และเลื่อนเมื่อเมาส์ใกล้ขอบ\n" +
        "•  โปรแกรมจำซูม การเลื่อน การล็อกเมาส์ และหน้าต่างตัวอย่างไว้ใช้ครั้งหน้า ส่วนการหยุดภาพและการซ่อนไม่จำ\n" +
        "•  ถ้าสายจอหลุดตอนหยุดภาพ เสียบกลับแล้วจอเสริมจะดำ จนกว่าจะกด Ctrl+Alt+P\n" +
        "•  ถ้าไม่มีจอเสริม โปรแกรมจะรอ และเริ่มเองเมื่อต่อจอ";

    // taken: hotkeys that another program has, as in "Ctrl+Alt+H".
    public HelpForm(IReadOnlyCollection<string> taken, Icon icon)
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
        foreach (var (keys, name, text) in Rows)
        {
            var key = Words(keys, FontStyle.Bold);
            key.BackColor = Color.FromArgb(232, 240, 250);
            key.Padding = new Padding(6, 3, 6, 3);
            table.Controls.Add(key);
            table.Controls.Add(Words(name, FontStyle.Bold));
            var what = Words(taken.Contains(keys) ? text + "\n(ปุ่มนี้ถูกโปรแกรมอื่นใช้อยู่ ให้ใช้เมนูที่ไอคอนแทน)" : text, max: 460);
            if (taken.Contains(keys)) what.ForeColor = Color.Firebrick;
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
}
