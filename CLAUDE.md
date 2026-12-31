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
- The log holds screen sizes, states and errors only. Never log window titles or pictures.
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
- `src/DemoView/HelpForm.cs` — "คู่มือการใช้": every hotkey in Thai. Keep it, the README and
  `TrayApp.AddKeys` in step.
- `src/DemoView/MirrorForm.cs` — small window on the main screen with what the audience sees.
  `Gpu.SetMirror` draws it: a second swap chain, after the extra screen's.
- `src/DemoView/OutputForm.cs` — the borderless window on the extra screen, or the preview.
- `src/DemoView/Capture/ScreenSource.cs` — Windows.Graphics.Capture of the main screen.
- `src/DemoView/Interop/` — `Gpu.cs` (Direct3D 11), `Com.cs`, `Native.cs` (user32, dwmapi).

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
- Hotkeys: Ctrl+Alt+Q belongs to NgernKao, another program of the owner. Do not use it: quit is Ctrl+Alt+X, twice within 2 s (owner, 31 Dec 2026).
- Paused must never show the live screen: a restart while paused shows black until Ctrl+Alt+P.
- Paused and hidden are never remembered: a start must not give a black or missing picture.
- The mirror stays on the main screen, or it would cover the audience's picture.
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

`.github/workflows/build.yml` checks and builds every push to main and every pull request. To
release: set `DvVersion` in `Directory.Build.props`, commit, then push the tag `v` + that version;
the workflow makes the GitHub Release with `DemoView.exe`.

The log says why the program quit (`Quit: hotkey`, `menu`, `window closed, ...`). If it crashes
without a message, look at `ScreenSource.cs` first, and at the last log line.

## Next

Phase 2, daily use, what is left:
- choose the extra screen when there are several; keep the PC awake while showing
- choose hotkeys

Phase 3, for the audience:
- highlight ring around the mouse, click effect
- "whole screen" zoom level, below 1x, for 2560 and 3440 main screens (an idea, not yet agreed)

Later (an idea of the owner, not agreed in detail): record the extra screen's picture with the
microphone, for demonstration videos.

Start a phase only after the owner has tried the one before it on real screens.
