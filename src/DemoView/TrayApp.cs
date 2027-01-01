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
    readonly ToolStripMenuItem _hideItem, _pauseItem, _lockItem, _holdItem, _breakItem, _mirrorItem, _mirrorVideoItem;
    readonly ToolStripMenuItem _opacityItem = new("ความทึบของหน้าต่างตัวอย่าง");
    readonly ToolStripMenuItem _smoothItem = new("ความนุ่มของการเลื่อน"), _quietItem, _awakeItem, _screenItem = new("จอเสริมที่ใช้"), _showItem = new("แสดงอะไร"), _colorItem = new("สีของวงรอบเมาส์"), _ringItem, _clicksItem, _quitItem, _recordItem, _recordWindowItem, _recordPauseItem, _microphoneItem = new("ไมโครโฟน"), _videoItem = new("ขนาดไฟล์วิดีโอ");
    nint _only; // the window that is shown; 0 = the whole main screen
    int _opacity; // per cent
    readonly Icon _live = TrayIcon(Color.FromArgb(60, 170, 255)), _pausedIcon = TrayIcon(Color.FromArgb(255, 150, 40)), _hiddenIcon = TrayIcon(Color.Gray), _breakIcon = TrayIcon(Color.FromArgb(70, 210, 110));
    readonly Icon _liveRec = TrayIcon(Color.FromArgb(60, 170, 255), true), _pausedRec = TrayIcon(Color.FromArgb(255, 150, 40), true), _hiddenRec = TrayIcon(Color.Gray, true), _breakRec = TrayIcon(Color.FromArgb(70, 210, 110), true);
    readonly Icon _liveHalt = TrayIcon(Color.FromArgb(60, 170, 255), true, true), _pausedHalt = TrayIcon(Color.FromArgb(255, 150, 40), true, true), _hiddenHalt = TrayIcon(Color.Gray, true, true), _breakHalt = TrayIcon(Color.FromArgb(70, 210, 110), true, true);
    readonly System.Windows.Forms.Timer _save = new() { Interval = 1000 };
    Settings _settings = SettingsFile.Load();
    Dictionary<string, Chord?> _chords;
    HelpForm? _help;
    KeysForm? _keysForm;
    BreakForm? _breakForm;
    readonly Dictionary<Size, BreakCard> _cards = []; // made once, so that a break begins at once
    Recorder? _recorder; // until its file is finished
    bool _finishing;
    // A picture for the video alone, on no screen: one window, or the main
    // screen while there is no extra one. The audience's picture stays as it is.
    ViewLoop? _film;
    bool _filming;
    nint _filmed; // as _only
    double _filmZoom;
    int _filmFailures;
    long _filmStartedAt;
    readonly System.Windows.Forms.Timer _clock = new() { Interval = 1000 }, _watch = new() { Interval = 1000 };
    MirrorForm? _mirror;
    Rectangle _main;
    Size _output = new(1920, 1080);
    string _state = "";
    bool _hidden, _paused, _held, _break, _lock, _mouseKept;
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
        _chords = Shortcuts.Read(_settings.Keys);
        _ui.CreateControl();
        _ = _ui.Handle; // so BeginInvoke works from the view thread

        _hideItem = new("ซ่อนภาพบนจอเสริม", null, (_, _) => ToggleHidden());
        _pauseItem = new("หยุดภาพชั่วคราว", null, (_, _) => TogglePaused());
        _holdItem = new("ตรึงมุมมอง (ภาพไม่ตามเมาส์)", null, (_, _) => ToggleHold());
        _breakItem = new("หน้าพัก", null, (_, _) => ToggleBreak());
        _lockItem = new("ล็อกเมาส์ไว้ในจอหลัก", null, (_, _) => ToggleLock());
        _mirrorItem = new("แสดงตัวอย่างจอเสริมบนจอหลัก", null, (_, _) => ToggleMirror());
        _mirrorVideoItem = new("ตัวอย่างแสดงภาพในวิดีโอ ระหว่างบันทึกหน้าต่าง", null, (_, _) => ToggleMirrorVideo());
        foreach (var (name, level) in new[] { ("ปิด (ตามเมาส์ทันที)", 0), ("น้อย", 1), ("กลาง", 2), ("มาก", 3) })
            _smoothItem.DropDownItems.Add(new ToolStripMenuItem(name, null, (_, _) => SetMotion(level, _settings.QuietZone)) { Tag = level });
        _quietItem = new("โซนนิ่ง (เลื่อนเมื่อเมาส์ใกล้ขอบภาพ)", null, (_, _) => SetMotion(_settings.Smooth, !_settings.QuietZone));
        _ringItem = new("วงรอบเมาส์ให้ผู้ชม", null, (_, _) => ToggleRing());
        _clicksItem = new("แสดงการคลิกให้ผู้ชม", null, (_, _) => SetMarks(_settings with { Clicks = !_settings.Clicks }));
        foreach (var (name, color) in new[] { ("เหลือง", 0), ("แดง", 1), ("เขียว", 2), ("ฟ้า", 3) })
            _colorItem.DropDownItems.Add(new ToolStripMenuItem(name, null, (_, _) => SetMarks(_settings with { MarkColor = color })) { Tag = color });
        _recordItem = new("บันทึกวิดีโอ", null, (_, _) => ToggleRecording());
        _recordWindowItem = new("บันทึกหน้าต่างที่ใช้อยู่", null, (_, _) => RecordActive());
        _recordPauseItem = new("พักการบันทึก", null, (_, _) => PauseRecording());
        foreach (var (name, kind) in new[] { ("1080p ปกติ", 0), ("1080p ไฟล์เล็ก", 1) })
            _videoItem.DropDownItems.Add(new ToolStripMenuItem($"{name}  (ไม่เกินราว {Recording.GigabytesPerHour(Recording.BitRates[kind]).ToString("0.0", CultureInfo.InvariantCulture)} GB ต่อชั่วโมง)", null, (_, _) => SetVideo(kind)) { Tag = kind });
        _watch.Tick += (_, _) => LookForStuck();
        _watch.Start();
        _clock.Tick += (_, _) => ShowState();
        _quitItem = new("ออกจากโปรแกรม", null, (_, _) => Quit("menu"));
        _awakeItem = new("กันเครื่องหลับระหว่างแสดง", null, (_, _) => ToggleAwake());
        foreach (var percent in new[] { 100, 90, 80, 70, 60, 50, 40 })
            _opacityItem.DropDownItems.Add(new ToolStripMenuItem(percent + "%" + (percent == 100 ? " (ทึบ)" : percent == 40 ? " (จางที่สุด)" : ""), null, (_, _) => SetOpacity(percent)) { Tag = percent });
        AddKeys();
        BuildMenu();
        SetKeys();
        _save.Tick += (_, _) => SaveNow();
        _mouse.Tick += (_, _) => KeepMouse();
        _quitOnce.Tick += (_, _) => { _quitOnce.Stop(); Balloon("ถ้าต้องการออกจากโปรแกรม ให้กด " + _chords[Shortcuts.Quit] + " สองครั้งติดกัน"); };
        _restart.Tick += (_, _) => { _restart.Stop(); StartView(false); };
        SystemEvents.DisplaySettingsChanged += OnDisplayChanged;
        SystemEvents.PowerModeChanged += OnPower;
        _icon.Visible = true;
        // After Application.Run has begun, so that Quit works from here too.
        _ui.BeginInvoke(() =>
        {
            StartView(true);
            if (!_closing && _settings.Mirror && _preview == null) ToggleMirror();
            if (!_closing) TellTaken();
        });
    }

    void BuildMenu()
    {
        var menu = new ContextMenuStrip();
        menu.Items.Add(_status);
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add(_showItem);
        _showItem.DropDownItems.Add("…");
        menu.Items.AddRange(new ToolStripItem[] { _hideItem, _pauseItem, _holdItem, _breakItem, _lockItem, _mirrorItem, _mirrorVideoItem, _opacityItem });
        menu.Items.Add(new ToolStripSeparator());
        foreach (var z in ViewMath.ZoomSteps.Prepend(ViewMath.Whole))
        {
            var item = new ToolStripMenuItem(z == ViewMath.Whole ? "เห็นทั้งจอ (ย่อให้พอดี)" : "ซูม " + ZoomText(z), null, (_, _) => SetZoom(z)) { Tag = z };
            _zoomItems.Add(item);
            menu.Items.Add(item);
        }
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.AddRange(new ToolStripItem[] { _smoothItem, _quietItem });
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.AddRange(new ToolStripItem[] { _ringItem, _clicksItem, _colorItem });
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.AddRange(new ToolStripItem[] { _screenItem, _awakeItem });
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.AddRange(new ToolStripItem[] { _recordItem, _recordWindowItem, _recordPauseItem, _videoItem, _microphoneItem, new ToolStripMenuItem("เปิดโฟลเดอร์วิดีโอ", null, (_, _) => OpenVideos()) });
        _microphoneItem.DropDownItems.Add("…");
        _screenItem.DropDownItems.Add("…"); // so that it has an arrow; filled when the menu opens
        menu.Opening += (_, _) => { ListScreens(); ListWindows(); ListMicrophones(); ShowZoom(); _keys.Retry(); };
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add(new ToolStripMenuItem("ตั้งปุ่มลัด…", null, (_, _) => ChooseKeys()));
        menu.Items.Add(new ToolStripMenuItem("ตั้งหน้าพัก…", null, (_, _) => SetBreak()));
        menu.Items.Add(new ToolStripMenuItem("คู่มือการใช้", null, (_, _) => ShowHelp()));
        menu.Items.Add(_quitItem);
        _icon.ContextMenuStrip = menu;
        ShowState();
        ShowZoom();
        ShowMotion();
        ShowMarks();
        ShowVideo();
    }

    void AddKeys()
    {
        _keys.Add(Shortcuts.ZoomIn, () => StepZoom(+1));
        _keys.Add(Shortcuts.ZoomOut, () => StepZoom(-1));
        _keys.Add(Shortcuts.ZoomReset, () => SetZoom(1));
        _keys.Add(Shortcuts.Hide, ToggleHidden);
        _keys.Add(Shortcuts.Pause, TogglePaused);
        _keys.Add(Shortcuts.Hold, ToggleHold);
        _keys.Add(Shortcuts.Break, ToggleBreak);
        _keys.Add(Shortcuts.Lock, ToggleLock);
        _keys.Add(Shortcuts.Quit, QuitKey);
        _keys.Add(Shortcuts.Ring, ToggleRing);
        _keys.Add(Shortcuts.Record, ToggleRecording);
        _keys.Add(Shortcuts.RecordWindow, RecordActive);
        _keys.Add(Shortcuts.RecordPause, PauseRecording);
    }

    static string ZoomText(double z) => z == ViewMath.Whole ? "whole" : z.ToString("0.##", CultureInfo.InvariantCulture) + "x";

    void SetZoom(double zoom)
    {
        SetFilmZoom(zoom);
        if (_loop == null && _film != null) { ShowZoom(); return; } // only for this recording
        SetViewZoom(zoom);
    }

    void SetFilmZoom(double zoom)
    {
        _filmZoom = zoom;
        if (_film != null) _film.Zoom = zoom;
    }

    void SetViewZoom(double zoom)
    {
        _zoom = zoom;
        if (_loop != null) _loop.Zoom = zoom;
        ShowZoom();
        _settings = _settings with { Zoom = zoom }; // here only: --zoom is for one run
        Remember();
    }

    // Whether seeing everything needs a smaller picture. A window: perhaps.
    bool WholeIsSmaller => (_loop != null || _film == null) && (_only > 0 || ViewMath.Fit(_main.Width, _main.Height, _output.Width, _output.Height) < 0.999);

    // The video has a zoom of its own: it begins with everything.
    void StepZoom(int direction)
    {
        if (_film != null) SetFilmZoom(ViewMath.Step(_filmZoom, direction));
        if (_loop == null && _film != null) ShowZoom();
        else SetViewZoom(ViewMath.Step(_zoom, direction, WholeIsSmaller));
    }

    static string VideoFolder => Environment.GetFolderPath(Environment.SpecialFolder.MyVideos) is { Length: > 0 } videos ? videos
        : Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);

    void ToggleRecording()
    {
        if (_finishing) return;
        if (_recorder != null)
        {
            _finishing = true;
            _recorder.Stop();
            ShowState();
            return;
        }
        // What the audience sees, or would see: a chosen window stays the only one.
        Record(_form == null, _only);
    }

    // The window being worked in, and the next one as soon as that is active.
    void RecordActive()
    {
        if (_recorder != null) ToggleRecording();
        else Record(true, ViewLoop.ActiveWindow);
    }

    // Nothing goes into the video until the next time; the audience sees everything.
    void PauseRecording()
    {
        if (_finishing) return;
        if (_recorder == null) { Balloon("ยังไม่ได้บันทึกวิดีโอ จึงไม่มีอะไรให้พัก"); return; }
        _recorder.TogglePause();
        ShowState();
    }

    void Record(bool film, nint window)
    {
        if (_restart.Enabled) return; // the screens are changing: in a moment
        var folder = VideoFolder;
        var file = Path.Combine(folder, $"DemoView {DateTime.Now.ToString("yyyy-MM-dd HH.mm.ss", CultureInfo.InvariantCulture)}.mp4");
        if (Recorder.Free(folder) < 1_000_000_000) { Balloon("ที่ว่างในดิสก์เหลือไม่ถึง 1 GB จึงไม่เริ่มบันทึก"); return; }
        var microphone = _settings.Microphone;
        Recorder? recorder = null;
        recorder = _recorder = new Recorder(file, Recording.VideoSize, Recording.BitRates[_settings.Video], microphone == "" ? null : () => new Microphone(microphone),
            (news, text) => _ui.BeginInvoke(() => { if (ReferenceEquals(recorder, _recorder)) OnRecorder(news, text); }));
        if (film)
        {
            (_filming, _filmed, _filmZoom, _filmFailures) = (true, window, 1, 0);
            StartFilm();
        }
        else _loop!.Recorder = recorder;
        _clock.Start();
        ShowState();
        if (_hidden) Balloon("ซ่อนภาพอยู่ วิดีโอจึงเป็นสีดำ จนกว่าจะเลิกซ่อน");
        else if (_break) Balloon("อยู่หน้าพัก วิดีโอจึงเป็นหน้าพัก จนกว่าจะกลับมา");
        else if (_paused && film) Balloon("หยุดภาพอยู่ วิดีโอจึงเป็นสีดำ จนกว่าจะเลิกหยุดภาพ");
    }

    void OnRecorder(Recorder.News news, string text)
    {
        if (_closing) return;
        if (news == Recorder.News.NoMicrophone) { Balloon("ไม่มีเสียงจากไมโครโฟน ยังบันทึกภาพต่อ\nตรวจว่าไมค์ต่ออยู่ และ Windows อนุญาตให้โปรแกรมใช้ไมค์"); return; }
        if (news == Recorder.News.MicrophoneBack) { Balloon("ไมโครโฟนกลับมาแล้ว บันทึกเสียงต่อ"); return; }
        var name = Path.GetFileName(_recorder!.File);
        _recorder = null;
        _finishing = false;
        _clock.Stop();
        if (_loop != null) _loop.Recorder = null;
        _filming = false;
        StopFilm();
        if (_loop == null) LetGo(); // nothing is shown: the next video follows the mouse
        ShowZoom();
        ShowState();
        if (_mirror?.Visible == true) Remember(); // moved meanwhile, perhaps
        Balloon(news switch
        {
            Recorder.News.Saved => $"บันทึกวิดีโอแล้ว: {name}\nอยู่ในโฟลเดอร์วิดีโอ",
            Recorder.News.DiskFull => $"ดิสก์ใกล้เต็ม จึงหยุดบันทึก ส่วนที่อัดไว้อยู่ใน {name}",
            _ => "บันทึกวิดีโอไม่ได้หรือหยุดกลางคัน ส่วนที่อัดไว้แล้วอาจยังเปิดดูได้\n" + text,
        });
    }

    // For the next recording.
    void SetVideo(int kind)
    {
        _settings = _settings with { Video = kind };
        ShowVideo();
        Remember();
    }

    void ShowVideo()
    {
        foreach (ToolStripMenuItem i in _videoItem.DropDownItems) i.Checked = (int)i.Tag! == _settings.Video;
    }

    void ListMicrophones()
    {
        var all = Microphone.All();
        var wanted = _settings.Microphone;
        void Choose(string? id)
        {
            _settings = _settings with { Microphone = id };
            Remember();
        }
        var items = new List<ToolStripItem>
        {
            new ToolStripMenuItem("ตามที่ Windows ตั้งไว้", null, (_, _) => Choose(null)) { Checked = wanted == null },
            new ToolStripMenuItem("ไม่บันทึกเสียง", null, (_, _) => Choose("")) { Checked = wanted == "" },
            new ToolStripSeparator(),
        };
        foreach (var (id, name) in all) items.Add(new ToolStripMenuItem(name.Replace("&", "&&"), null, (_, _) => Choose(id)) { Checked = id == wanted });
        if (!string.IsNullOrEmpty(wanted) && all.All(m => m.Id != wanted)) items.Add(new ToolStripMenuItem("ไมค์ที่เลือกไว้ (ไม่ได้ต่ออยู่)") { Checked = true, Enabled = false });
        foreach (var old in _microphoneItem.DropDownItems.Cast<ToolStripItem>().ToList()) old.Dispose();
        _microphoneItem.DropDownItems.AddRange(items.ToArray());
        _microphoneItem.Enabled = _recorder == null;
    }

    static void OpenVideos()
    {
        try { Process.Start(new ProcessStartInfo(VideoFolder) { UseShellExecute = true })?.Dispose(); }
        catch (System.ComponentModel.Win32Exception e) { Log.Write("Folder not opened: " + e.NativeErrorCode); }
    }

    // Asleep, nothing is recorded: hours of a still picture are no use.
    void OnPower(object? sender, PowerModeChangedEventArgs e)
    {
        if (e.Mode == PowerModes.Suspend) _ui.BeginInvoke(() => { if (_recorder != null && !_finishing) ToggleRecording(); });
    }

    void ToggleRing() => SetMarks(_settings with { Ring = !_settings.Ring });

    MarkStyle MarksNow => new(_settings.Ring, _settings.MarkColor, _settings.Clicks);

    void SetMarks(Settings changed)
    {
        _settings = changed;
        foreach (var l in Loops) l.Marks = MarksNow;
        ShowMarks();
        Remember();
    }

    void ShowMarks()
    {
        (_ringItem.Checked, _clicksItem.Checked) = (_settings.Ring, _settings.Clicks);
        foreach (ToolStripMenuItem i in _colorItem.DropDownItems) i.Checked = (int)i.Tag! == _settings.MarkColor;
    }

    // Every screen but the main one, from left to right.
    static List<(Screen Screen, string? Id, string Name)> ExtraScreens()
    {
        var known = Monitors.All();
        return Screen.AllScreens.Where(s => !s.Primary).OrderBy(s => s.Bounds.X).ThenBy(s => s.Bounds.Y)
            .Select(s => known.TryGetValue(s.DeviceName, out var m) ? (s, (string?)m.Id, m.Name) : (s, null, "")).ToList();
    }

    void ListScreens()
    {
        var screens = ExtraScreens();
        var items = new List<ToolStripItem>
        {
            new ToolStripMenuItem("อัตโนมัติ (จอแรกที่พบ)", null, (_, _) => ChooseScreen(null)) { Checked = _settings.ExtraScreen == null },
        };
        foreach (var (screen, id, name) in screens)
        {
            var text = $"{(name == "" ? "จอเสริม" : name)}  {screen.Bounds.Width}x{screen.Bounds.Height}  ({Side(screen.Bounds)})";
            items.Add(new ToolStripMenuItem(text.Replace("&", "&&"), null, (_, _) => ChooseScreen(id)) { Checked = id != null && id == _settings.ExtraScreen, Enabled = id != null });
        }
        if (_settings.ExtraScreen is { } wanted && screens.All(s => s.Id != wanted))
            items.Add(new ToolStripMenuItem("จอที่เลือกไว้ (ไม่ได้ต่ออยู่)") { Checked = true, Enabled = false });
        foreach (var old in _screenItem.DropDownItems.Cast<ToolStripItem>().ToList()) old.Dispose();
        _screenItem.DropDownItems.AddRange(items.ToArray());
        _screenItem.Enabled = _preview == null;
    }

    // Where a screen is, seen from the main one.
    static string Side(Rectangle r)
    {
        var main = Screen.PrimaryScreen!.Bounds;
        return r.Left >= main.Right ? "ด้านขวา" : r.Right <= main.Left ? "ด้านซ้าย" : r.Bottom <= main.Top ? "ด้านบน" : "ด้านล่าง";
    }

    void ListWindows()
    {
        var items = new List<ToolStripItem>
        {
            new ToolStripMenuItem("ทั้งจอหลัก", null, (_, _) => ShowOnly(0)) { Checked = _only == 0 },
            new ToolStripSeparator(),
        };
        if (_only == ViewLoop.NoWindow) items.Add(new ToolStripMenuItem("หน้าต่างที่เลือกไว้ปิดไปแล้ว (จอเสริมเป็นสีดำ)") { Checked = true, Enabled = false });
        foreach (var (window, title) in AppWindows.All())
        {
            var text = title.Length > 60 ? title[..60] + "…" : title;
            items.Add(new ToolStripMenuItem(text.Replace("&", "&&"), null, (_, _) => ShowOnly(window)) { Checked = window == _only });
        }
        foreach (var old in _showItem.DropDownItems.Cast<ToolStripItem>().ToList()) old.Dispose();
        _showItem.DropDownItems.AddRange(items.ToArray());
    }

    // Not remembered: the next start shows the whole main screen.
    void ShowOnly(nint window)
    {
        _only = window;
        LetGo();
        ShowZoom();
        if (_loop != null) _loop.Window = window;
        ShowState();
    }

    void WindowGone(nint window)
    {
        if (window != _only) return; // another one was chosen meanwhile
        ShowOnly(ViewLoop.NoWindow);
        Balloon("หน้าต่างที่แสดงอยู่ปิดไปแล้วหรือแสดงไม่ได้ จอเสริมเป็นสีดำ\nเลือกใหม่ได้จากเมนู \"แสดงอะไร\"");
    }

    void ChooseScreen(string? id)
    {
        if (id == _settings.ExtraScreen) return;
        var before = _form?.Bounds;
        _settings = _settings with { ExtraScreen = id };
        Remember();
        var screens = ExtraScreens();
        var now = Settings.Pick(screens.Select(s => s.Id).ToList(), id);
        if (_preview == null && now >= 0 && screens[now].Screen.Bounds != before) StartView(false);
    }

    void ToggleAwake()
    {
        _settings = _settings with { KeepAwake = !_settings.KeepAwake };
        KeepAwake();
        Remember();
    }

    // Only while the audience is looking or a video is recorded: hidden or
    // waiting, the PC may sleep.
    void KeepAwake()
    {
        _awakeItem.Checked = _settings.KeepAwake;
        Native.KeepAwake(_settings.KeepAwake && !_closing && (_recorder != null || (!_hidden && _preview == null && _form != null)));
    }

    Motion MotionNow => new(Motion.Levels[_settings.Smooth], _settings.QuietZone);

    void SetMotion(int smooth, bool quiet)
    {
        _settings = _settings with { Smooth = smooth, QuietZone = quiet };
        foreach (var l in Loops) l.Motion = MotionNow;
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
        if (_main.IsEmpty) return; // the screens are not known yet
        var zoom = ViewMath.Known(_loop == null && _film != null ? _filmZoom : _zoom, WholeIsSmaller);
        foreach (var i in _zoomItems) i.Checked = Math.Abs((double)i.Tag! - zoom) < 0.001;
        _zoomItems[0].Enabled = WholeIsSmaller;
    }

    void ToggleHidden()
    {
        _hidden = !_hidden;
        if (_hidden) _form?.Hide();
        foreach (var l in Loops) l.Hidden = _hidden;
        if (!_hidden) _form?.Show();
        ShowState();
        KeepMouse();
    }

    // The view stays where it is; the picture goes on.
    void ToggleHold()
    {
        if (!Loops.Any()) { Balloon("ยังไม่ได้แสดงภาพ จึงไม่มีมุมมองให้ตรึง"); return; }
        _held = !_held;
        foreach (var l in Loops) l.Held = _held;
        ShowState();
        if (_held && SeesWhole) Balloon("ตรึงมุมมองแล้ว แต่ตอนนี้เห็นทั้งจออยู่ จะเห็นผลเมื่อซูม");
    }

    // For another picture: the old place means nothing there.
    void LetGo()
    {
        _held = false;
        foreach (var l in Loops) l.Held = false;
    }

    // Nothing is outside the view. Not known for a window.
    bool SeesWhole
    {
        get
        {
            var (shown, output, zoom) = _loop != null ? (_only, _output, _zoom) : (_filmed, FilmSize, _filmZoom);
            var z = ViewMath.Effective(_main.Width, _main.Height, output.Width, output.Height, zoom);
            return shown == 0 && _main.Width * z < output.Width + 1 && _main.Height * z < output.Height + 1;
        }
    }

    // Hidden: then it is to be seen now. A paused picture is still there afterwards.
    void ToggleBreak()
    {
        _break = _hidden || !_break;
        ShowCard();
        if (_hidden) ToggleHidden(); else ShowState();
        if (_break && _recorder is { Paused: false }) Balloon("วิดีโอเป็นหน้าพักด้วย" + (_settings.Microphone == "" ? "" : " แต่ไมค์ยังอัดเสียงอยู่") + "\nถ้าไม่ต้องการช่วงพักในวิดีโอ ให้พักการบันทึกด้วย" + (_chords[Shortcuts.RecordPause] is { } k ? $" ({k})" : ""));
    }

    void ShowCard()
    {
        if (_loop != null) _loop.Card = CardFor(_output);
        if (_film != null) _film.Card = CardFor(FilmSize);
    }

    // Null = no break now.
    BreakCard? CardFor(Size size) => _break ? MakeCard(size) : null;

    BreakCard MakeCard(Size size)
    {
        if (!_cards.TryGetValue(size, out var card)) _cards[size] = card = BreakCard.Make(size, _settings.BreakText, _settings.BreakPicture);
        return card;
    }

    void SetBreak()
    {
        if (_breakForm == null)
        {
            _breakForm = new BreakForm(_settings.BreakText, _settings.BreakPicture, (text, picture) =>
            {
                _settings = _settings with { BreakText = Settings.BreakTextOr(text), BreakPicture = picture };
                _cards.Clear();
                ShowCard();
                Remember();
            }, _icon.Icon!);
            _breakForm.FormClosed += (_, _) => _breakForm = null;
            _breakForm.Show();
        }
        _breakForm.Activate();
    }

    void TogglePaused()
    {
        _paused = !_paused;
        foreach (var l in Loops) l.Paused = _paused;
        ShowState();
    }

    // What the audience sees, small, on the main screen; while a video has a
    // picture of its own, that one. It is never in the picture itself: if Windows
    // cannot leave it out, it is not shown.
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
        else if (_mirror.LeftOut)
        {
            // Both begin at the lower right; the preview is to be seen too.
            if (_preview != null && _form != null && _mirror.Bounds.IntersectsWith(_form.Bounds))
                _mirror.Left = Screen.PrimaryScreen!.WorkingArea.Left + 16;
            _mirror.Show();
        }
        else Balloon("Windows เครื่องนี้กันหน้าต่างตัวอย่างออกจากจอเสริมไม่ได้ จึงไม่เปิดให้");
    }

    void SetOpacity(int percent)
    {
        _opacity = percent;
        UpdateMirror();
        Remember();
    }

    void ToggleMirrorVideo()
    {
        _settings = _settings with { MirrorVideo = !_settings.MirrorVideo };
        UpdateMirror();
        Remember();
    }

    // Without an extra screen there is only the video's picture to see, and a
    // preview window shows the audience's already.
    bool MirrorsVideo => _filming && (_settings.MirrorVideo || _form == null || _preview != null);

    void UpdateMirror()
    {
        foreach (ToolStripMenuItem i in _opacityItem.DropDownItems) i.Checked = (int)i.Tag! == _opacity;
        _mirrorVideoItem.Checked = _settings.MirrorVideo;
        _mirrorItem.Checked = _mirror?.Visible == true;
        if (_mirror == null) return;
        _mirror.Opacity = _opacity / 100.0;
        var video = MirrorsVideo;
        var from = video ? _film : _loop;
        var live = _mirror.Visible && !_hidden && from != null && (video || _preview == null);
        var words = _hidden ? (video || _form == null ? "ซ่อนอยู่ วิดีโอเป็นสีดำ" : "ซ่อนอยู่ ผู้ชมเห็นหน้าจอที่อยู่ข้างหลัง")
            : video ? "กำลังเตรียมภาพ…"
            : _preview != null ? "หน้าต่างจำลองแสดงภาพของผู้ชมอยู่แล้ว\nภาพในวิดีโอจะขึ้นที่นี่ เมื่อบันทึกหน้าต่างที่ใช้อยู่"
            : "ยังไม่ได้แสดงบนจอเสริม";
        var halt = _recorder is { Paused: true };
        var title = video
            ? $"ภาพในวิดีโอ ● {RecordedTime}" + (halt ? " — พักการบันทึกอยู่" : "") + (_hidden ? " — ซ่อนอยู่" : _break ? " — หน้าพัก" : _paused ? " — หยุดภาพอยู่" : _filmed == ViewLoop.NoWindow ? " — จอดำ ไม่มีหน้าต่างที่เลือก" : "")
            : "ผู้ชมเห็น — " + (_hidden ? "ซ่อนอยู่" : _break ? "หน้าพัก" : _paused ? "หยุดภาพอยู่" : !live ? (_preview != null ? "ดูที่หน้าต่างจำลอง" : "รอจอเสริม") : _only == 0 ? "แสดงสด" : _only == ViewLoop.NoWindow ? "จอดำ ไม่มีหน้าต่างที่เลือก" : "แสดงสด เฉพาะหน้าต่าง") + (_held ? " • ตรึงมุมมอง" : "") + (halt ? " • พักการบันทึกอยู่" : _recorder != null ? " • กำลังบันทึกวิดีโอ" : "");
        _mirror.ShowPicture(live, video, video ? FilmSize : _output, words, title);
        foreach (var l in Loops) l.Mirror = live && l == from ? _mirror.Picture(video) : 0;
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
            // Not from a preview, which is a trial, nor the shape of a video.
            Mirror = _preview == null && _mirror is { } shown ? shown.Visible : _settings.Mirror,
            MirrorBounds = _preview == null && !MirrorsVideo && _mirror is { } m ? [m.Left, m.Top, m.Width, m.Height] : _settings.MirrorBounds,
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
        _keys.Retry();
        if (_help == null)
        {
            _help = new HelpForm(_chords, _keys.Taken, _icon.Icon!);
            _help.FormClosed += (_, _) => _help = null;
            _help.Show();
        }
        _help.Activate();
    }

    void ChooseKeys()
    {
        if (_keysForm == null)
        {
            _keysForm = new KeysForm(_chords, _keys.IsFree, chords =>
            {
                _chords = chords;
                _settings = _settings with { Keys = Shortcuts.Changes(chords) };
                SetKeys();
                TellTaken();
                _help?.Close(); // it shows the old ones
                Remember();
            }, _icon.Icon!);
            _keysForm.FormClosed += (_, _) => _keysForm = null;
            _keysForm.Show();
        }
        _keysForm.Activate();
    }

    void SetKeys()
    {
        _keys.Set(_chords);
        string? Text(string action) => _chords[action]?.ToString();
        _hideItem.ShortcutKeyDisplayString = Text(Shortcuts.Hide);
        _pauseItem.ShortcutKeyDisplayString = Text(Shortcuts.Pause);
        _holdItem.ShortcutKeyDisplayString = Text(Shortcuts.Hold);
        _breakItem.ShortcutKeyDisplayString = Text(Shortcuts.Break);
        _lockItem.ShortcutKeyDisplayString = Text(Shortcuts.Lock);
        _ringItem.ShortcutKeyDisplayString = Text(Shortcuts.Ring);
        _recordItem.ShortcutKeyDisplayString = Text(Shortcuts.Record);
        _recordWindowItem.ShortcutKeyDisplayString = Text(Shortcuts.RecordWindow);
        _recordPauseItem.ShortcutKeyDisplayString = Text(Shortcuts.RecordPause);
        _quitItem.ShortcutKeyDisplayString = Text(Shortcuts.Quit) is { } quit ? quit + " สองครั้ง" : null;
        _zoomItems.Find(i => (double)i.Tag! == 1)!.ShortcutKeyDisplayString = Text(Shortcuts.ZoomReset);
    }

    void TellTaken()
    {
        if (_keys.Taken.Count > 0)
            Balloon("ปุ่มลัดถูกโปรแกรมอื่นใช้อยู่: " + string.Join(", ", _keys.Taken.Select(a => _chords[a])) + "\nเปลี่ยนได้จากเมนู \"ตั้งปุ่มลัด…\" ที่ไอคอนนี้");
    }

    void StartView(bool first)
    {
        StopView();
        LetGo();
        var main = Screen.PrimaryScreen!;
        _main = main.Bounds;
        var screens = ExtraScreens();
        var chosen = Settings.Pick(screens.Select(s => s.Id).ToList(), _settings.ExtraScreen);
        var extra = chosen < 0 ? null : screens[chosen].Screen;
        if (_preview == null && extra == null)
        {
            if (_filming) StartFilm();
            Status("ไม่พบจอเสริม กำลังรอ…");
            if (!first) return; // it was unplugged: come back when it is plugged in
            var answer = MessageBox.Show(
                "ไม่พบจอเสริม\n\nถ้าต่อจอไว้แล้ว ให้กด Win+P แล้วเลือก \"ขยาย\" (Extend)\n\n" +
                "ต้องการทดลองโดยเปิดหน้าต่างจำลองจอเสริมขนาด 1920x1080 หรือไม่?\n(ตอบ \"ไม่\" โปรแกรมจะรอจนกว่าจะต่อจอเสริม ระหว่างรอบันทึกวิดีโอจอหลักได้จากไอคอน)",
                "DemoView", MessageBoxButtons.YesNoCancel, MessageBoxIcon.Information);
            if (_closing) return; // quit by hotkey or menu meanwhile: the answer is then "yes" by itself
            if (answer == DialogResult.Cancel) { Quit("no extra screen, cancelled"); return; }
            if (answer == DialogResult.Yes) _preview = new Size(1920, 1080);
            StartView(false); // a screen may have been plugged in meanwhile
            return;
        }

        var output = _preview is { } size ? new Rectangle(Point.Empty, size) : extra!.Bounds;
        _output = output.Size;
        MakeCard(_output);
        ShowZoom();
        Log.Write($"Start: main {main.Bounds}, extra {output}{(_preview != null ? " (preview)" : "")}, zoom {ZoomText(_zoom)}");
        var form = new OutputForm(output, _preview != null);
        form.FormClosed += (_, e) => { if (ReferenceEquals(form, _form)) Quit("window closed, " + e.CloseReason); }; // the preview's X
        _form = form;
        if (!_hidden) { form.Show(); form.Update(); }
        _startedAt = Stopwatch.GetTimestamp();
        _mirror?.Renew(false);
        _loop = new ViewLoop(form.Handle, main.Bounds, output.Size, _zoom, MotionNow, MarksNow, _paused, _hidden, CardFor(output.Size), _options.Pattern, _only,
            w => _ui.BeginInvoke(() => { if (ReferenceEquals(form, _form)) WindowGone(w); }),
            e => _ui.BeginInvoke(() => { if (ReferenceEquals(form, _form)) OnFailed(e); }));
        if (_filming) StartFilm(); else _loop.Recorder = _recorder;
        Status($"จอหลัก {main.Bounds.Width}x{main.Bounds.Height} → {(_preview != null ? "จำลอง" : "จอเสริม")} {output.Width}x{output.Height}");
        KeepMouse();
    }

    IEnumerable<ViewLoop> Loops => new[] { _loop, _film }.OfType<ViewLoop>();

    // One window: exactly the video's pixels, so small text stays sharp.
    Size FilmSize => _filmed == 0 ? _main.Size : Recording.VideoSize;

    void StartFilm()
    {
        _main = Screen.PrimaryScreen!.Bounds;
        _filmStartedAt = Stopwatch.GetTimestamp();
        _mirror?.Renew(true);
        ViewLoop? film = null;
        film = _film = new ViewLoop(0, _main, FilmSize, _filmZoom, MotionNow, MarksNow, _paused, _hidden, CardFor(FilmSize), _options.Pattern, _filmed,
            w => _ui.BeginInvoke(() => { if (ReferenceEquals(film, _film)) FilmedGone(w); }),
            e => _ui.BeginInvoke(() => { if (ReferenceEquals(film, _film)) FilmFailed(); }));
        (_film.Recorder, _film.Held) = (_recorder, _held);
        ShowZoom();
        UpdateMirror();
    }

    void StopFilm()
    {
        _film?.Stop();
        _film = null;
    }

    // The video is black from here, never another window.
    void FilmedGone(nint window)
    {
        if (window != _filmed) return;
        _filmed = ViewLoop.NoWindow;
        ShowState();
        Balloon("หน้าต่างที่บันทึกอยู่ปิดไปแล้วหรือบันทึกไม่ได้ วิดีโอเป็นสีดำ ไมค์ยังอัดอยู่\nกดปุ่มบันทึกอีกครั้งเพื่อหยุด");
    }

    void LookForStuck()
    {
        if (_closing) return;
        foreach (var l in Loops) l.Look();
        if (_film is { Stuck: true })
        {
            Log.Write("The picture for the video is stuck: started again");
            FilmFailed();
        }
        if (_loop is { Stuck: true }) OnFailed(new TimeoutException("The view is stuck"));
    }

    // The video keeps its last picture until this works again.
    async void FilmFailed()
    {
        if (Stopwatch.GetElapsedTime(_filmStartedAt).TotalSeconds > 10) _filmFailures = 0;
        StopFilm();
        UpdateMirror();
        if (++_filmFailures > 5)
        {
            if (_recorder != null && !_finishing) ToggleRecording(); // keeps what there is
            return;
        }
        await Task.Delay(1000);
        if (_filming && _film == null && !_restart.Enabled && !_closing) StartFilm();
    }

    void StopView()
    {
        _loop?.Stop();
        _loop = null;
        StopFilm();
        var form = _form;
        _form = null; // first, so closing it is not taken for the user's X
        form?.Close();
        form?.Dispose();
        KeepMouse();
        UpdateMirror();
        KeepAwake();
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
        if (_loop == null && _film == null && !_restart.Enabled && _preview == null && Screen.AllScreens.Length < 2) return; // still waiting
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

    string RecordedTime => _recorder?.Elapsed is { } t ? t.ToString(t.TotalHours >= 1 ? @"h\:mm\:ss" : @"m\:ss", CultureInfo.InvariantCulture) : "";

    void ShowState()
    {
        (_hideItem.Checked, _pauseItem.Checked, _lockItem.Checked, _holdItem.Checked, _breakItem.Checked) = (_hidden, _paused, _lock, _held, _break);
        _status.Text = _state;
        var rec = _recorder != null;
        var halt = _recorder is { Paused: true };
        Icon Of(Icon plain, Icon recording, Icon halted) => halt ? halted : rec ? recording : plain;
        _icon.Icon = _hidden ? Of(_hiddenIcon, _hiddenRec, _hiddenHalt) : _break ? Of(_breakIcon, _breakRec, _breakHalt) : _paused ? Of(_pausedIcon, _pausedRec, _pausedHalt) : Of(_live, _liveRec, _liveHalt);
        (_recordPauseItem.Enabled, _recordPauseItem.Checked) = (rec && !_finishing, halt);
        var time = RecordedTime;
        _recordItem.Checked = rec;
        _recordWindowItem.Enabled = !rec;
        _videoItem.Enabled = !rec; // a file keeps what it began with
        _recordItem.Enabled = !_finishing;
        _recordItem.Text = _finishing ? "กำลังปิดไฟล์วิดีโอ…" : rec ? "หยุดบันทึกวิดีโอ  " + time : _form == null && _only == 0 ? "บันทึกวิดีโอจอหลัก" : "บันทึกวิดีโอ";
        var tip = "DemoView — " + (rec ? $"{(halt ? "พักการบันทึก" : "กำลังบันทึก")}{(!_filming ? "" : _filmed == 0 ? "จอหลัก" : _filmed == ViewLoop.ActiveWindow ? "หน้าต่างที่ใช้อยู่" : "เฉพาะหน้าต่าง")} {time} — " : "") + (_hidden ? "ซ่อนอยู่ — " : "") + (_break ? "หน้าพัก — " : "") + (_held ? "ตรึงมุมมอง — " : "") + (_only == 0 ? "" : _only == ViewLoop.NoWindow ? "จอดำ ไม่มีหน้าต่างที่เลือก — " : "เฉพาะหน้าต่าง — ") + (_paused ? "หยุดภาพอยู่ — " : "") + _state;
        _icon.Text = tip.Length > 120 ? tip[..120] : tip;
        UpdateMirror();
        KeepAwake();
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
        _keysForm?.Close();
        _breakForm?.Close();
        SystemEvents.DisplaySettingsChanged -= OnDisplayChanged;
        SystemEvents.PowerModeChanged -= OnPower;
        _clock.Stop();
        _recorder?.Stop();
        StopView();
        // Its thread finishes the file even when this takes longer.
        if (_recorder?.Wait(10_000) == false) Log.Write("Still finishing the video");
        _mirror?.Dispose();
        _keys.Dispose();
        _icon.Visible = false;
        _icon.Dispose();
        Log.Write("Quit: " + why);
        ExitThread();
    }

    // Two screens, the small one lit: blue live, orange paused, grey hidden, green a break. Drawn here: no file to ship.
    // A red dot while a video is recorded, two red bars while that is paused.
    static Icon TrayIcon(Color lit, bool recording = false, bool halted = false)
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
            if (recording)
            {
                g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
                g.FillEllipse(Brushes.White, 0, 13, 18, 18);
                if (!halted) g.FillEllipse(Brushes.Red, 2, 15, 14, 14);
                else g.FillRectangles(Brushes.Red, [new Rectangle(4, 17, 4, 10), new Rectangle(10, 17, 4, 10)]);
            }
        }
        return Icon.FromHandle(bmp.GetHicon()); // lives as long as the program
    }
}
