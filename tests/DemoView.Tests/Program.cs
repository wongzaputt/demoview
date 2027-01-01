using DemoView;

// Exit code 0 = all passed.
int failed = 0, passed = 0;
void Equal<T>(T want, T got, string what)
{
    if (Equals(want, got)) passed++;
    else { failed++; Console.WriteLine($"FAIL: {what}\n  want {want}\n  got  {got}"); }
}
void True(bool ok, string what) => Equal(true, ok, what);

// ---- 3440x1440 main, 1920x1080 extra, zoom 1 ----
View At(double x, double y, double zoom = 1) => ViewMath.Compute(3440, 1440, 1920, 1080, zoom, x, y);
Equal(new View(760, 180, 1920, 1080, 0, 0, 1920, 1080, 1), At(1720, 720), "middle: centred on the mouse");
Equal((0.0, 0.0), (At(0, 0).SrcX, At(0, 0).SrcY), "top left corner");
Equal((1520.0, 360.0), (At(3439, 1439).SrcX, At(3439, 1439).SrcY), "bottom right corner");
Equal(0.0, At(960, 720).SrcX, "still at the left edge at half a view");
Equal(1.0, At(961, 720).SrcX, "starts to move one pixel later");
Equal((0.0, 180.0), (At(5, 720).SrcX, At(5, 720).SrcY), "left edge: only up and down moves");

// ---- the same size: a plain duplicate, until zoomed ----
View Same(double zoom, double x, double y) => ViewMath.Compute(1920, 1080, 1920, 1080, zoom, x, y);
Equal(Same(1, 0, 0), Same(1, 1919, 1079), "same size at zoom 1 never moves");
Equal(new View(480, 270, 960, 540, 0, 0, 1920, 1080, 2), Same(2, 960, 540), "zoom 2 shows half");
Equal((960.0, 540.0), (Same(2, 1919, 1079).SrcX, Same(2, 1919, 1079).SrcY), "zoom 2 bottom right");

// ---- the extra screen is larger, or of another shape ----
Equal(new View(0, 0, 1920, 1080, 0, 0, 2560, 1440, 2560 / 1920.0), ViewMath.Compute(1920, 1080, 2560, 1440, 1, 500, 500), "larger extra screen: enlarged to fill");
Equal(new View(0, 0, 1920, 1080, 0, 60, 1920, 1080, 1), ViewMath.Compute(1920, 1080, 1920, 1200, 1, 9, 9), "16:10 extra screen: black border above and below");
Equal(1080, ViewMath.Compute(2560, 1440, 1080, 1920, 1, 9, 9).DstW, "portrait extra screen is filled across");

// ---- never outside the main screen, always on the extra screen's pixel grid ----
foreach (var (mw, mh) in new[] { (1920, 1080), (2560, 1440), (3440, 1440), (1366, 768) })
    foreach (var z in ViewMath.ZoomSteps)
        for (var i = 0; i <= 200; i++)
        {
            var v = ViewMath.Compute(mw, mh, 1920, 1080, z, mw * i / 200.0, mh * i / 200.0);
            True(v.SrcX >= 0 && v.SrcY >= 0 && v.SrcX + v.SrcW <= mw + 1e-6 && v.SrcY + v.SrcH <= mh + 1e-6, $"{mw}x{mh} zoom {z} step {i} inside");
            True(v.DstX >= 0 && v.DstY >= 0 && v.DstX + v.DstW <= 1920 && v.DstY + v.DstH <= 1080, $"{mw}x{mh} zoom {z} step {i} fits");
            var px = v.SrcX * v.Zoom;
            True(v.SrcX >= mw - v.SrcW - 1e-6 || Math.Abs(px - Math.Round(px)) < 1e-6, $"{mw}x{mh} zoom {z} step {i} on the grid");
        }

// ---- zoom steps ----
Equal(1.25, ViewMath.Step(1, +1), "up from 1");
Equal(3.0, ViewMath.Step(3, +1), "up stays at the top");
Equal(1.5, ViewMath.Step(2, -1), "down from 2");
Equal(1.0, ViewMath.Step(1, -1), "down stays at 1");

// ---- following the mouse over time (3440x1440 main, 1920x1080 extra) ----
Follow New() => new(3440, 1440, 1920, 1080);
const double Frame = 1 / 60.0;
Motion direct = new(0, false), quiet = new(0, true), soft = new(0.25, false), both = new(0.25, true);

var f = New();
foreach (var (x, y) in new[] { (1720, 720), (0, 0), (3439, 1439), (1000, 900) }) Equal(At(x, y), f.Step(1, x, y, Frame, direct), "off: exactly the old way");

f = New();
var rest = f.Step(1, 1720, 720, Frame, quiet);
Equal(rest, f.Step(1, 1720 + 575, 720, Frame, quiet), "quiet zone: rests while the mouse is in the middle 60%");
Equal(rest.SrcX + 24, f.Step(1, 1720 + 600, 720, Frame, quiet).SrcX, "quiet zone: moves by what the mouse goes beyond");
Equal(rest.SrcX + 24, f.Step(1, 1720 + 100, 720, Frame, quiet).SrcX, "quiet zone: does not come back by itself");
Equal(1520.0, f.Step(1, 3439, 720, Frame, quiet).SrcX, "quiet zone: still reaches the edge");

f = New();
f.Step(1, 1200, 720, Frame, soft);
double before = At(1200, 720).SrcX, goal = At(1500, 720).SrcX;
var steps = new List<double>();
for (var i = 0; i < 180; i++) steps.Add(f.Step(1, 1500, 720, Frame, soft).SrcX);
True(steps[0] < before + 30, "soft: starts gently");
True(steps.Zip(steps.Skip(1)).All(p => p.Second >= p.First) && steps.Max() <= goal, "soft: never back, never past the target");
Equal(goal, steps[^1], "soft: arrives exactly");
True(steps.FindIndex(s => s == goal) < 120, "soft: arrives within two seconds");

double After(int perSecond) { var g = New(); g.Step(1, 1200, 720, 0, soft); View v = default; for (var i = 0; i < perSecond / 5; i++) v = g.Step(1, 1500, 720, 1.0 / perSecond, soft); return v.SrcX; }
True(Math.Abs(After(60) - After(240)) <= 1, "soft: the same at 60 and 240 pictures a second");

f = New();
f.Step(1, 1720, 720, Frame, both);
var zooms = new List<double>();
for (var i = 0; i < 180; i++) zooms.Add(f.Step(2, 1720, 720, Frame, both).Zoom);
True(zooms[0] < 1.2 && zooms.Zip(zooms.Skip(1)).All(p => p.Second >= p.First) && zooms.Max() <= 2, "soft: zoom glides up without going past");
Equal(At(1720, 720, 2), f.Step(2, 1720, 720, Frame, both), "soft: zoom arrives exactly, mouse in the middle");

f.Restart();
Equal(At(300, 300), f.Step(1, 300, 300, Frame, soft), "after a pause: at once, no gliding");

var chance = new Random(7);
foreach (var level in Motion.Levels)
    foreach (var isQuiet in new[] { false, true })
    {
        var g = New();
        for (var i = 0; i < 2000; i++)
        {
            double mx = chance.Next(3440), my = chance.Next(1440), z = ViewMath.ZoomSteps[i / 50 % 5];
            var v = g.Step(z, mx, my, Frame, new Motion(level, isQuiet));
            True(mx >= v.SrcX && mx <= v.SrcX + v.SrcW && my >= v.SrcY && my <= v.SrcY + v.SrcH
                && v.SrcX >= 0 && v.SrcY >= 0 && v.SrcX + v.SrcW <= 3440 + 1e-6 && v.SrcY + v.SrcH <= 1440 + 1e-6, $"wild mouse stays in the view, level {level} quiet {isQuiet} step {i}");
        }
    }
var alike = new Follow(1920, 1080, 1920, 1080);
Equal(Same(1, 0, 0), alike.Step(1, 1900, 1000, Frame, both), "same size at zoom 1 still never moves");

// ---- settings ----
var kept = new Settings { Zoom = 1.5, LockMouse = false, Mirror = true, MirrorOpacity = 60, MirrorBounds = [10, 20, 480, 270] };
var back = Settings.FromJson(kept.ToJson());
Equal((1.5, false, true, 60, "10,20,480,270"), (back.Zoom, back.LockMouse, back.Mirror, back.MirrorOpacity, string.Join(",", back.MirrorBounds!)), "settings: written and read back");
Equal(new Settings(), Settings.FromJson("{}"), "settings: an empty file gives the usual ones");
Equal(new Settings(), Settings.FromJson("{\"Unknown\": 5}"), "settings: names from another version are ignored");
var odd = Settings.FromJson("{\"Zoom\": 99, \"MirrorOpacity\": 0, \"MirrorBounds\": [1, 2, 0, 5]}");
Equal((3.0, 40), (odd.Zoom, odd.MirrorOpacity), "settings: values out of range are corrected");
True(odd.MirrorBounds == null, "settings: a window without a size is ignored");
Equal((3, true), (Settings.FromJson("{\"Smooth\": 9}").Smooth, Settings.FromJson("{\"Smooth\": 9}").QuietZone), "settings: smoothness is corrected");
Equal(1.25, Settings.FromJson("{\"Zoom\": 1.3}").Zoom, "settings: zoom goes to the nearest step");
Equal(100, Settings.FromJson("{\"MirrorOpacity\": 97}").MirrorOpacity, "settings: opacity goes to the nearest step");
True(Settings.FromJson("{}").MirrorVideo, "settings: the mirror shows the video unless told otherwise");
True(!Settings.FromJson(new Settings { MirrorVideo = false }.ToJson()).MirrorVideo, "settings: the mirror's choice is kept");
Equal((1, 0, 0, -1), (Settings.Pick(["a", "b"], "b"), Settings.Pick(["a", "b"], null), Settings.Pick(["a", null], "gone"), Settings.Pick([], "a")), "extra screen: the wanted one, else the first, else none");
Equal((true, (string?)null), (new Settings().KeepAwake, new Settings().ExtraScreen), "settings: awake and automatic from the start");
// ---- whole screen ----
var all = ViewMath.Compute(3440, 1440, 1920, 1080, ViewMath.Whole, 3000, 100);
Equal((0.0, 0.0, 3440.0, 1440.0), (all.SrcX, all.SrcY, all.SrcW, all.SrcH), "whole: everything is visible");
Equal((0, 138, 1920, 804), (all.DstX, all.DstY, all.DstW, all.DstH), "whole: in the middle, with black above and below");
Equal(Same(1, 0, 0), ViewMath.Compute(1920, 1080, 1920, 1080, ViewMath.Whole, 5, 5), "whole: the same as 1x on equal screens");
Equal((0.0, 0.0, 1.0, 1.25), (ViewMath.Step(1, -1, true), ViewMath.Step(0, -1, true), ViewMath.Step(0, +1, true), ViewMath.Step(1, +1, true)), "whole: one step below 1x");
Equal((1.0, 1.0, 1.25), (ViewMath.Step(1, -1), ViewMath.Step(0, -1), ViewMath.Step(0, +1)), "whole: not a step on equal screens");
Equal(0.0, Settings.FromJson("{\"Zoom\": 0}").Zoom, "whole: remembered");
var glide = new Follow(3440, 1440, 1920, 1080);
glide.Step(1, 3000, 700, Frame, both);
for (var i = 0; i < 300; i++) all = glide.Step(ViewMath.Whole, 3000, 700, Frame, both);
Equal((0.0, 3440.0, 1920), (all.SrcX, all.SrcW, all.DstW), "whole: reached softly");

// ---- the view held ----
var held = New();
var gentle = new Motion(0.25, true);
var place = held.Step(2, 1700, 700, Frame, gentle);
Equal(place, held.Step(2, 3400, 1400, Frame, gentle, true), "held: the mouse goes far away");
for (var i = 0; i < 200; i++) Equal(place, held.Step(2, 10 * i, 5, Frame, gentle, true), "held: and about");
held.Restart();
Equal(place, held.Step(2, 50, 50, Frame, gentle, true), "held: also after a pause");
var near = place;
for (var i = 0; i < 300; i++) near = held.Step(3, 50, 50, Frame, gentle, true);
True(Math.Abs(near.SrcX + near.SrcW / 2 - place.SrcX - place.SrcW / 2) < 1 && near.Zoom == 3, "held: zoom goes in around the middle");
for (var i = 0; i < 300; i++) near = held.Step(2, 50, 50, Frame, gentle, true);
Equal(place, near, "held: and out again");
var earlier = near;
var jump = 0.0;
for (var i = 0; i < 300; i++)
{
    near = held.Step(2, 50, 50, Frame, gentle);
    jump = Math.Max(jump, Math.Abs(near.SrcX - earlier.SrcX));
    earlier = near;
}
Equal((0.0, 0.0), (near.SrcX, near.SrcY), "let go: to the mouse");
True(jump is > 5 and < 75, $"let go: softly, at most {jump:F0} pixels a picture");
near = held.Step(2, 3400, 1400, Frame, gentle);
True(near.SrcX + near.SrcW > 3400, "let go: afterwards the mouse is always inside again");
held = New();
held.Step(2, 1700, 700, Frame, new Motion(0, false));
held.Step(2, 3000, 700, Frame, new Motion(0, false), true);
Equal(New().Step(2, 3000, 700, Frame, new Motion(0, false)), held.Step(2, 3000, 700, Frame, new Motion(0, false)), "let go without softness: at once");
held = New();
held.Step(1, 1000, 700, Frame, gentle);
for (var i = 0; i < 5; i++) place = held.Step(1, 3000, 700, Frame, gentle);
Equal(place, held.Step(1, 3000, 700, Frame, gentle, true), "held in the middle of a movement: here");
Equal(New().Step(2, 3000, 700, Frame, gentle), New().Step(2, 3000, 700, Frame, gentle, true), "held from the start: where the mouse is");
held = New();
held.Step(2, 1700, 700, Frame, gentle);
held.Step(2, 3400, 700, Frame, gentle, true);
for (var i = 0; i < 5; i++) place = held.Step(2, 3400, 700, Frame, gentle);
Equal(place, held.Step(2, 3400, 700, Frame, gentle, true), "held again on the way back: here");

// ---- the break ----
Equal(("พักสักครู่", (string?)null), (new Settings().BreakText, new Settings().BreakPicture), "break: usual words");
foreach (var none in new[] { "null", "\"\"", "\" \\n \"" }) Equal("พักสักครู่", Settings.FromJson($"{{\"BreakText\": {none}}}").BreakText, "break: never without words");
Equal(300, Settings.BreakTextOr(new string('a', 5000)).Length, "break: not too long");
Equal(("กลับมา 13.00", "C:/a.png"), (Settings.FromJson(new Settings { BreakText = "กลับมา 13.00", BreakPicture = "C:/a.png" }.ToJson()).BreakText, Settings.FromJson(new Settings { BreakPicture = "C:/a.png" }.ToJson()).BreakPicture), "break: remembered");

// ---- hotkeys ----
foreach (var (action, usual) in Shortcuts.All) Equal((Chord?)usual, Chord.Parse(usual.ToString()), $"hotkey {action}: written and read back");
Equal("Ctrl+Alt++", new Chord(true, true, false, 0xBB).ToString(), "hotkey: plus");
Equal(0x6B, new Chord(true, true, false, 0xBB).Twin, "hotkey: plus on the number pad");
foreach (var bad in new[] { null, "", "H", "Ctrl+H", "Alt+Shift+H", "Ctrl+Alt+", "Ctrl+Alt+F12", "Ctrl+Alt+Nothing", "Ctrl+Alt+Q" }) True(Chord.Parse(bad) == null, $"hotkey not allowed: {bad}");
True(Chord.Parse("ctrl+alt+shift+f5") == new Chord(true, true, true, 0x74), "hotkey: small letters are fine");
Chord Alt(char c) => new(true, true, false, c);
var keys = Shortcuts.Read(null);
True(Shortcuts.All.All(a => keys[a.Action] == a.Usual) && Shortcuts.Changes(keys) == null, "hotkeys: usual ones, nothing to write");
keys = Shortcuts.Read(new Dictionary<string, string> { ["Hide"] = "Ctrl+Alt+P", ["Pause"] = "Ctrl+Alt+H", ["Lock"] = "", ["Quit"] = "nonsense", ["Other"] = "Ctrl+Alt+Z" });
Equal(((Chord?)Alt('P'), (Chord?)Alt('H'), (Chord?)null, (Chord?)Alt('X')), (keys["Hide"], keys["Pause"], keys["Lock"], keys["Quit"]), "hotkeys: exchanged, none, unreadable");
Equal("Hide=Ctrl+Alt+P Pause=Ctrl+Alt+H Lock=", string.Join(" ", Shortcuts.Changes(keys)!.Select(k => k.Key + "=" + k.Value)), "hotkeys: only changes are written");
keys = Shortcuts.Read(new Dictionary<string, string> { ["Hide"] = "Ctrl+Alt+X" });
Equal(((Chord?)Alt('X'), (Chord?)null), (keys["Hide"], keys["Quit"]), "hotkeys: never the same one twice");
Equal(1, Shortcuts.Twice([Alt('A'), Alt('B'), Alt('A'), null, null]).Count, "hotkeys: found twice");
Equal("Ctrl+Alt+J", Settings.FromJson(new Settings { Keys = new() { ["Hide"] = "Ctrl+Alt+J" } }.ToJson()).Keys!["Hide"], "hotkeys: in the settings file");

// ---- clicks ----
var clicks = new Clicks();
for (var i = 0; i < 6; i++) clicks.Add(i, 0, i == 5);
Equal((Clicks.Most, 2.0, true), (clicks.Count, clicks[0].X, clicks[3].Right), "clicks: the newest four");
var (size0, strong0) = (clicks[0].Size, clicks[0].Strength);
clicks.Step(0.2);
True(clicks[0].Size > size0 && clicks[0].Strength < strong0 && clicks[0].Strength > 0, "clicks: grow and fade");
clicks.Step(0.4);
Equal(0, clicks.Count, "clicks: gone after half a second");
Equal((32.0, 64.0, 32.0), (MarkStyle.Radius(1080, 1), MarkStyle.Radius(1080, 4), MarkStyle.Radius(1080, 0.5)), "ring: its size");
Equal((0, 2), (Settings.FromJson("{\"MarkColor\": 9}").MarkColor, Settings.FromJson("{\"MarkColor\": 2}").MarkColor), "ring: colour is corrected");

// ---- recording ----
Equal(1.0, Recording.Scale(new(1920, 1080)), "video: full HD stays");
Equal(3440 / 1920.0, Recording.Scale(new(3440, 1440)), "video: wide");
Equal(1366 / 1920.0, Recording.Scale(new(1366, 768)), "video: enlarged");
Equal(1920 / 1080.0, Recording.Scale(new(1080, 1920)), "video: upright");
Equal(("3.7", "1.9"), (Gb(0), Gb(1)), "video: size of the files");
Equal((0, 1, 0, 0), (new Settings().Video, Settings.FromJson(new Settings { Video = 1 }.ToJson()).Video, Settings.FromJson("{\"Video\": 2}").Video, Settings.FromJson("{\"Video\": -1}").Video), "video: remembered and corrected");
static string Gb(int kind) => Recording.GigabytesPerHour(Recording.BitRates[kind]).ToString("0.0", System.Globalization.CultureInfo.InvariantCulture);
for (var i = 0L; i < 200000; i += 997) Equal(i, Recording.PictureAt(Recording.TimeOf(i) + 1), "video: picture number and time");
var cuts = new Cuts();
Equal((400L, false, (false, long.MaxValue)), (cuts.InFile(100, 500), cuts.Open, cuts.Piece(500)), "recording paused: not yet");
cuts.Toggle(1000);
Equal((900L, 900L, true), (cuts.InFile(100, 1000), cuts.InFile(100, 5000), cuts.Open), "recording paused: the file stands still");
Equal(((false, 1000L), (true, long.MaxValue)), (cuts.Piece(999), cuts.Piece(1000)), "recording paused: the sound is cut there");
cuts.Toggle(3000);
Equal((900L, 950L, false), (cuts.InFile(100, 3000), cuts.InFile(100, 3050), cuts.Open), "recording goes on without a gap");
Equal((true, 3000L), cuts.Piece(2000), "recording goes on: where");
cuts.Toggle(4000);
cuts.Toggle(4500);
Equal((1900L, 1400L), (cuts.InFile(100, 4500), cuts.InFile(100, 3500)), "recording paused twice");
Equal((500L, 1000L), (cuts.InFile(2000, 3500), cuts.InFile(3000, 4200)), "recording paused before it began: only the rest counts");
var sound = new short[480];
for (var i = 0; i < 480; i++) sound[i] = (short)(i * 10);
var longer = new short[482];
Recording.Stretch(sound, longer);
Equal((0, 4790), (longer[0], longer[481]), "sound: stretched from end to end");
var track = new SoundTrack(48000);
Equal((960, 0, 480), track.Next(960, 480), "sound: begins with silence");
Equal((0, 0, 480), track.Next(1440, 480), "sound: goes on");
Equal((48000, 0, 480), track.Next(1920 + 48000, 480), "sound: a hole is filled");
Equal((0, 480, 0), track.Next(0, 480), "sound: what is far too late is left out");
Equal(500, track.FillTo(track.Written + 500), "sound: silence while nothing comes");
Equal(0, track.FillTo(0), "sound: never back in time");
Equal((0, 100, 380), new SoundTrack(48000).Next(-100, 480), "sound: before the start");
foreach (var wrong in new[] { -300, -60, 60, 300 }) // millionths; an hour each
{
    var clock = new SoundTrack(48000);
    double worst = 0;
    var most = 0;
    for (var i = 0L; i < 360000; i++)
    {
        var at = i * 480 * (1 + wrong / 1e6);
        var (hole, skip, length) = clock.Next((long)at + chance.Next(-50, 50), 480);
        if (i > 0) most = Math.Max(most, Math.Abs(length - 480) + hole + skip);
        worst = Math.Max(worst, Math.Abs(clock.Written - (at + 480)));
    }
    True(worst < 480 && most <= 2, $"sound: a clock wrong by {wrong} stays within 10 ms, was {worst / 48:F1} ms, {most}");
}

var area = new System.Drawing.Rectangle(0, 0, 1920, 1040);
System.Drawing.Rectangle Box(int x, int y, int w, int h) => new(x, y, w, h);
Equal(Box(100, 100, 480, 270), Settings.Inside(Box(100, 100, 480, 270), area), "mirror inside stays");
Equal(Box(1440, 100, 480, 270), Settings.Inside(Box(2500, 100, 480, 270), area), "mirror on the extra screen comes back");
Equal(Box(0, 770, 480, 270), Settings.Inside(Box(-300, 5000, 480, 270), area), "mirror far away comes back");
Equal(Box(0, 0, 1920, 1040), Settings.Inside(Box(int.MaxValue, int.MinValue, 9000, 9000), area), "mirror larger than the screen is shrunk");
Equal(Box(1424, 754, 480, 270), Settings.WithHeight(Box(1424, 823, 480, 201), 270, area), "mirror below: the lower edge stays");
Equal(Box(1424, 823, 480, 201), Settings.WithHeight(Box(1424, 754, 480, 270), 201, area), "mirror below: and back to its place");
Equal(Box(20, 20, 480, 270), Settings.WithHeight(Box(20, 20, 480, 201), 270, area), "mirror above: the upper edge stays");
Equal(Box(20, 20, 480, 1020), Settings.WithHeight(Box(20, 20, 480, 201), 1020, area), "mirror above: grows as far as there is room");

Console.WriteLine($"{passed} passed, {failed} failed");
return failed == 0 ? 0 : 1;
