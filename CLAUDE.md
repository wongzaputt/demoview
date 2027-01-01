# DemoView — notes for Claude

Windows tray program (C#, .NET 10, WinForms) for live demonstrations. The extra screen
(Extend mode, not Duplicate) shows the part of the main screen around the mouse, as large as
the extra screen's own resolution. The view follows the mouse and stops at edges and corners.
Talk to the owner in Thai. UI text and README are Thai; code, comments and this file English.

## Owner's decisions (31 Dec 2026)

- Windows only. Target: Windows 11 x64. Windows 10 is not a goal.
- The main screen is where the presenter works (Windows' primary screen).
- Typical hardware: a portable 1920x1080 60 Hz USB-C extra screen; main screens of 1920x1080,
  2560x1440 or 3440x1440.
- 1920x1080 on both: at zoom 1 the picture is a plain duplicate and does not move. That is
  correct; zoom is what makes it follow the mouse there.

## This repository is public

- Nothing private goes in: no names of people, shops or customers, no addresses of servers, no
  passwords or keys, no paths with a user name, no details of the owner's own PCs or purchases.
  What was committed once stays in the history, so check `git diff --staged` before a commit.
- Pictures for the README or an issue: the program films the whole screen. Use an empty desktop
  or `--pattern`, never a screen with real work on it.
- The log holds screen sizes, states and errors only. Never log window titles or pictures, nor the break's words or the name of its file.
- Settings belong to each PC, in `%APPDATA%\DemoView\settings.json`, never in the repository.
- Private notes go in `CLAUDE.local.md`, which git ignores.
- Commit with the owner's GitHub noreply address (`git config user.email`).

## Commands

```
dotnet run --project tests/DemoView.Tests          # checks; exit code 0 = passed
dotnet run --project src/DemoView -- --preview     # no extra screen: ordinary window, 1920x1080
dotnet run --project src/DemoView                  # the real thing, needs an extra screen
dotnet publish src/DemoView -c Release -o dist     # one self-contained DemoView.exe
```

Options: `--preview [WxH]`, `--zoom N` (1 to 3), `--pattern` (test picture instead of capture;
the colour of each pixel encodes its position, see `PatternSource`).
Log: `%LOCALAPPDATA%\DemoView\demoview.log`. Quit a running copy (Ctrl+Alt+X twice) before building:
only one runs at a time and it locks its files.

## Layout

- `src/DemoView.Core/ViewMath.cs` — which part is shown and where: centring, clamping, zoom
  steps, black borders. Pure arithmetic, no Windows. Every change gets a check in
  `tests/DemoView.Tests/Program.cs`.
- `src/DemoView.Core/Follow.cs` — the view over time: quiet zone, soft movement and zoom, the mouse
  always inside the view. Pure arithmetic too, checked in the tests.
- `src/DemoView.Core/Settings.cs` — what is remembered, and correcting bad values (checked in the
  tests). `src/DemoView/SettingsFile.cs` reads and writes it.
- `src/DemoView/TrayApp.cs` — tray menu, hotkeys, start/stop/restart. UI thread.
- `src/DemoView/ViewLoop.cs` — the view thread: newest frame, mouse position, draw. Owns all
  graphics objects.
- `src/DemoView.Core/Shortcuts.cs` — the hotkeys: actions, usual combinations, what is allowed,
  reading and writing. `src/DemoView/Hotkeys.cs` registers them and finds out whether another
  program has one (by asking for it for a moment). `KeysForm.cs` is "ตั้งปุ่มลัด…".
- `src/DemoView.Core/Marks.cs` — ring and clicks: sizes and time. Drawn by the pixel shader in `Gpu.cs`
  over the picture, so neither is ever on the main screen.
- `src/DemoView/Recorder.cs` — one recording, with two threads of its own (pictures, sound). It outlives
  the view thread. `Interop/GpuRecording.cs` makes the pictures, `Interop/Microphone.cs` is WASAPI,
  `Interop/MediaWriter.cs` is Media Foundation (H.264, AAC, fragmented MP4).
- `src/DemoView.Core/Recording.cs` — video size, picture times, `Cuts` (a paused recording: where a moment is in the file), and `SoundTrack`: keeps the sound with
  the picture although the microphone's clock is never exactly right. Pure arithmetic.
- `src/DemoView/HelpForm.cs` — "คู่มือการใช้": every hotkey in Thai. Keep it, the README and
  `Shortcuts.All` in step.
- `src/DemoView/MirrorForm.cs` — small window on the main screen with what the audience sees, or what goes
  into the video (`TrayApp.MirrorsVideo` decides). `Gpu.SetMirror` draws it: a second swap chain, after the extra screen's.
- `src/DemoView/BreakCard.cs` — the picture of the break screen (words, or a file). `BreakForm.cs` is "ตั้งหน้าพัก…".
- `src/DemoView/OutputForm.cs` — the borderless window on the extra screen, or the preview.
- `src/DemoView/Capture/CaptureSession.cs` — Windows.Graphics.Capture of a screen or a window.
  `ScreenSource.cs` is the whole main screen. `WindowSource.cs` is one window, put together from
  its own capture and one for each of its dialogs and menus. `BlankSource.cs` is black.
- `src/DemoView/Interop/AppWindows.cs` — the list of windows, and which belong to one.
- `src/DemoView/Interop/` — `Gpu.cs` (Direct3D 11), `Com.cs`, `Native.cs` (user32, dwmapi),
  `Monitors.cs` (monitor names and ids that survive a replug).

## Rules that are easy to break

- No NuGet packages. COM methods are called by their number in the method table. A wrong number
  crashes the program without an exception, so take numbers and GUIDs from the Windows headers
  or windows-rs, never from memory.
- Everything is in physical pixels (PerMonitorV2). `OutputForm` ignores WM_DPICHANGED on purpose.
- The window on the extra screen must never take the focus from the program being shown.
- Graphics objects are used on the view thread only, controls on the UI thread only. From the
  view thread use `_ui.BeginInvoke`, never `Invoke`: `Stop()` waits for that thread.
- On any screen change the window closes first and starts again 0.8 s later. Otherwise Windows
  moves it over the main screen when the extra one is unplugged.
- The preview and the mirror are excluded from capture (WDA_EXCLUDEFROMCAPTURE), or they film
  themselves. If that fails, the mirror is not shown at all.
- Captured frames must be closed (`WinRt.CloseAndRelease`): the pool has only two.
- Keep-awake belongs to the thread that asks for it: always from the UI thread.
- Hotkeys: Ctrl+Alt+Q belongs to NgernKao, another program of the owner. Do not use it: quit is Ctrl+Alt+X, twice within 2 s (owner, 31 Dec 2026).
- `_film` is a second view loop on no screen (window 0), for the video alone: one window, or the main
  screen while there is no extra one. The audience's `_loop` knows nothing of it. The recorder gets its
  pictures from one of the two, the mirror too (`_film` before `_loop` while there is one). It begins at 1x (everything) with a zoom of its own that is
  not remembered, and ends with the recording. Ctrl+Alt+F10 follows the active window (owner's wish); the
  last picture stays until the next window has sent one. No active one (desktop, taskbar): the last stays.
- Windows' capture calls can wait for ever. Seen on 31 Dec 2026: closing the capture of a tip that was there
  for 0.1 s, about one in a hundred, stopped the video for good. So captures of windows are opened and all
  are ended on threads of their own (`CaptureSession.Open`, `Dispose`), never on a view thread.
- A view thread that does not turn for 5 s is given up and replaced (`ViewLoop.Stuck`, `LookForStuck`).
- Waiting times must not count the time the PC sleeps, or a window is minimized: the clock runs on, and one look
  after waking would find everything late. So `Stuck` counts looks, and `WindowSource.Layer` caps each step.
- The video is always 1920x1080, with black borders (owner's wish, for YouTube), at 8 or 4 Mbit/s: the bit rate
  decides the size of the file. 720p was tried and left out (owner, 1 Jan 2027): small text was hard to read.
  The order of `Recording.BitRates` is in the settings files: add at the end only.
- Paused must never show the live screen: a restart while paused shows black until Ctrl+Alt+P.
- A break covers everything: `Gpu.SetCard` goes before the paused and the live picture, in the mirror and both videos too.
  A new view loop gets the card in its constructor, or the live picture would show for a moment.
- Held (Ctrl+Alt+F) ends by itself when something else is shown or the screens change. Held and break are never remembered.
- The window on the extra screen is painted black before its first picture; Windows would show white.
- One window chosen: nothing else may ever reach the extra screen. Closed or not to be captured:
  black, never back to the whole screen by itself. Every change goes black first, then prepares.
- Recording: the file adds up the lengths of the pictures and of the sound, it does not keep their
  times. A hole in either moves everything after it. So every picture lasts until the next one, and
  missing sound is written as silence. After any change measure the offset in a finished file.
- Times in `Recorder` are of two kinds: the clock, and the place in the file (`_cuts.InFile`), which stands still while the
  recording is paused (Ctrl+Alt+F8). Lengths, picture numbers and samples are always of the second kind. The microphone stays
  open during a pause, so that the first word afterwards is there; what it hears is thrown away, to the sample.
- The view thread never waits for the recording: a picture too many is left out.
- Test recordings hold the room's sound and perhaps the screen: use `--pattern`, delete them, never commit.
- `Gpu.Marks` has the same order as the constants in the shader.
- The chosen window is not remembered either: another start, another window handle.
- Paused and hidden are never remembered: a start must not give a black or missing picture.
- The mirror stays on the main screen, or it would cover the audience's picture.
- The mirror has a panel for each of the two loops, and a new panel for each new loop (`MirrorForm.Renew`). A window can
  have one flip-model swap chain only: a second loop on the same panel gets "access denied" and the mirror is black.
- The mirror changes its height with the shape of the picture (`Settings.WithHeight`). Its place is not remembered
  while it shows a video, nor from a preview.
- Windows drops the mouse lock when another program comes to the front; a timer sets it again.
- Warnings are errors.

## Status

Phase 1 is written (0.1.0) and passed its test on real Windows 11 on 31 Dec 2026, real capture
included. Nothing in the capture code had to be changed. Before that it was tested on Wine with
3440x1440 + 1920x1080 screens and `--pattern`: position exact to the pixel.

Passed on Windows 11, seen by the owner, with the log read after each step:

- Preview: picture, follows the mouse, stops at edges, pointer in it, no yellow border, does not
  show itself. Zoom and quit hotkeys. Video is smooth; about 10% of one core at 3440x1440.
- Real extra screen of the same resolution as the main one (3440x1440 both): fills the screen,
  stays above another program's full-screen window, focus stays on the main screen.
- Main screen at 100% and extra at 150% scale: window size exact, no black border, 99.9% or more
  of the pixels equal to the main screen.
- Unplug and replug, Win+L and back, sleep (S3, a few seconds) and wake. After sleep and lock the
  capture simply goes on, without a restart.
- `dotnet publish`: one DemoView.exe, starts and captures.

Not tested on real hardware yet:

- A main screen with more pixels than the extra one (3440x1440 or 2560x1440 with 1920x1080), where
  the view moves at zoom 1. Only the preview had that. Two equal screens have been tried.
- Main screen at another scale than 100%.
- Unplug and replug within a second or two; a long sleep.

Phase 2, first part, is written (0.2.0): hide (Ctrl+Alt+H), pause (P), mouse lock (L, on from the
start), quit with X twice, help window. Checked on a real extra screen with messages sent to the
program and pixels read back. The owner then used the published DemoView.exe on another PC:
works well, main and extra screen both 1920x1080. Released as v0.2.0.

0.3.0, not released: the mirror (tray menu only, opacity 40 to 100%). Checked on a real extra
screen: never in the picture there, at 40% too; drawing is as fast as without it. The owner
tried it: works well.

0.4.0, not released: settings are remembered. Checked by closing and starting again, with a broken
file too; `--zoom` is for one run and is not remembered.

0.5.0, not released: soft movement (off, little, medium, much) and the quiet zone, moved forward
from phase 3 at the owner's wish. Medium and quiet zone on are the starting values; the owner tried
them and wants them kept. Timed on a real extra screen with `--pattern`: medium settles in about 1 s,
much in about 2 s.

0.6.0, not released: the PC and its screens stay awake while the picture is shown (not while
hidden), and a menu to choose the extra screen. Checked with one extra screen: Windows' own
sleep flags in every state, names, a chosen screen that is not connected. **Not tested: two or
more extra screens.**

0.7.0 and 0.8.0, not released, written in one go at the owner's wish (31 Dec 2026):
- "แสดงอะไร": the whole main screen or one window. Checked on a real extra screen with a test window: menus
  (also beyond its edge), dialogs, covered, resized, minimized, closed, paused. Black about 15 ms after the
  choice, the window after about 80 ms. **Once, not repeated: the whole screen stayed about 2 s after the
  choice.** Cause not found; black first was added after that, and "Slow change" in the log would show it.
- Hotkeys can be changed, with a check for other programs. Checked with a second program that holds some.
- Ring (on), click effect (on), four colours; "whole screen" zoom below 1x, only where the main screen is
  larger. Checked with `--pattern` in a 1920x1080 window on the extra screen.
- **Not tested:** real programs (Office, browsers) as the chosen window, Windows before 24H2, swapped mouse buttons.
- The owner tried the published 0.8.0: works well. Which programs were shown was not said.

0.8.0 was released as v0.8.0 on 31 Dec 2026.

0.9.0, released as v0.9.0 on 31 Dec 2026: recording. Measured in finished files, with a flashing window and a simulated
microphone whose clock was wrong by 0.1%: picture and sound within 30 ms, also after 8 minutes. Also checked: the real
microphone (its times fit within 1 ms), microphone lost and back, extra screen lost, hidden, paused, killed
half way (the file opens, about 1 s lost), stopped at once, quit while recording, the encoder without the
graphics card, colours. Drawing stays at 120 pictures a second. **Not tested:** a full disk, sleep while
recording, editing programs. The owner tried it: works well.

0.10.0, released as v0.10.0 on 31 Dec 2026: without an extra screen the main screen can be recorded, no preview needed; and
the active window alone (Ctrl+Alt+F10), always as 1920x1080. Checked in finished
files, with the extra screen and with its window taken away inside the program: a test window smaller, wider
and equal to the video, covered, with a dialog, zoomed, paused, hidden, closed; the whole main screen too.
The owner's first try stopped for good at a file dialog of a video editor (see the rule about capture calls).
After that: 230 tips, a real file dialog, switching between two programs, switching while paused, a view
thread made stuck on purpose. For about 0.2 s a dialog that just opened is black. **Not tested:** a PC with
no extra screen at all. The owner tried the repaired one: works well.

0.10.1, released as v0.10.1 on 1 Jan 2027: three faults, all made to happen first. A paused picture turned black after a sleep (2 of 3
with the whole program frozen for 12 s); a chosen window that was minimized while the screens changed was black when
restored after 5 s (all of 6 kinds of windows). After the repair 3 of 3 and 30 of 30 are right, and a hung view
thread and a window without a picture are still found after 5 s. Tested in the preview window. **Not tested yet:**
a real sleep, a real unplug. The third: quitting while the question "no extra screen" was open went on as if the answer
was yes, showed the preview for a moment and logged an error (3 of 3; after the repair 0 of 5).

0.11.0, released as v0.11.0 on 1 Jan 2027: a usual and a small video file (menu "ขนาดไฟล์วิดีโอ"). Measured with a made-up 3440x1440 window,
both at once: typing 4.5 and 3.3 Mbit/s, scrolling and moving pictures 8.0 and 4.1; no picture left out.
Text of 9 points looks the same in both, also while scrolling. **Not tested:** real work, by the owner.

0.12.0, released as v0.12.0 on 1 Jan 2027, before the owner could try it (the owner's wish): while the active window is
recorded (Ctrl+Alt+F10) the mirror shows the video's picture, and the audience's again afterwards. Written by Claude in the
chat app while the owner was away from the PC, without Windows. What was changed:
- `TrayApp.cs`: `MirrorsVideo`, `ToggleMirrorVideo` with its menu item, `UpdateMirror` (which loop, words, title),
  `RecordedTime`, `Renew` before each new loop, `Remember` (what is not remembered). The mirror can now be opened in a preview
  too, on the left so that it does not cover it; it shows words there until a video has a picture of its own.
- `MirrorForm.cs`: two panels, `Renew`, height by shape. `Settings.cs`: `MirrorVideo` (true), `WithHeight`. Checks for both.
- HelpForm, README.

Tested on Wine with 3440x1440 + 1920x1080 and `--pattern`, in a copy with the video file writer, `SetWindowDisplayAffinity`
and the hotkeys replaced, and the whole main screen filmed in place of the active window: start and stop 3 times, the menu choice, paused, hidden,
extra screen off and on while recording, preview. The right picture each time, and the window back at its place.

Then tested on Windows 11, with a preview window in the place of the extra screen (none was connected), the mirror's pixels read
back and the finished files read: the real hotkey, two test programs, charmap and a real file dialog, paused, hidden, the mirror
clicked, the menu choice; the mirror over the recorded window and over the whole filmed screen is in neither video. Started and stopped
14 times, down to at once, and the menu choice 20 times in a row: never black. Opacity 40%, moved, resized, started again. 120 pictures a second with the mirror
open and closed, none left out. Three times unplugged and replugged inside the program, both view threads made stuck: the mirror comes back.
One fault found and repaired: around the middle of the screen the mirror did not come back to its place after a recording
(70 pixels off, only when the extra screen has another shape than the video); `MirrorForm._before` now keeps it.
**Not tested yet:** a real extra screen, a real unplug, the owner's own programs. The owner will try it in the week after.

0.13.0, never released by itself, went in together with 0.14.0: hold the view (Ctrl+Alt+F) and the break screen (Ctrl+Alt+B), keys and behaviour agreed with the owner.
Tested on Windows 11 with `--pattern` in the preview window, pixels and finished files read back: held with the mouse far away, zoomed in and
out, paused, released; break over live, paused, hidden, one window, a closed window; view restarted 5 times during a break (black,
then the break, never live); both kinds of video, also begun during a break or with the film loop restarted: no live picture
in between; picture missing, broken, 6000x3000 on its side; quit with the file dialog open; the tests of 0.12.0 again.
The white flash at every start of the window is older and is repaired here too. **Not tested:** a real extra screen, a real unplug, the owner.

0.14.0, released as v0.14.0 on 1 Jan 2027, before it was tried on a real extra screen (the owner's wish): pause the recording (Ctrl+Alt+F8) and go on in the same file. Measured in finished files with a flashing window and
a simulated microphone, three at once, 42 s with about 10 pauses each at random, clock right and wrong by 0.1% both ways: picture
after sound from -19 to 35 ms, no more than without pauses; no flash and no tick from inside a pause; the length right within 0.03 s.
Also: paused before it began, stopped and quit while paused, screens changed and the film loop restarted during a pause, the real
microphone. **Not tested:** the owner, a very long pause, editing programs.

`.github/workflows/build.yml` checks and builds every push to main and every pull request. To
release: set `DvVersion` in `Directory.Build.props`, commit, then push the tag `v` + that version;
the workflow makes the GitHub Release with `DemoView.exe`. Before that its job `attest` signs
where the file came from; only that job may sign. `codeql.yml` checks the C# code, `dependabot.yml` keeps the
actions new. The .exe itself is not signed. README "ความปลอดภัย" lists what the program reads and writes: keep it true.

The log says why the program quit (`Quit: hotkey`, `menu`, `window closed, ...`). If it crashes
without a message, look at `CaptureSession.cs` first, and at the last log line.

## Next

Phases 2 and 3 and recording are done. First the owner tries 0.12.0 to 0.14.0 on a real extra screen (see Status). Nothing is agreed after that. Left out of recording on purpose: the sound of
programs, a camera, cutting.

Start a phase only after the owner has tried the one before it on real screens.
