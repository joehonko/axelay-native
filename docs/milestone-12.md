# Milestone 12: sharper picture (DPI awareness)

Chosen by the user on 2026-11-24 from the M11 handover candidates. Plan approved 2026-11-24.

## Problem
The game process was not aware of Windows display scaling. On a 1920 x 1080 desktop scaled to 125%, Windows handed it a 1536 x 864 screen in fullscreen and stretched the result: a blurred picture and fewer window pixels per source line for the display filters (found in M11 step 1).

## Change
- `src/Axelay.Game/DpiAwareness.cs`: at the start of `Program.cs`, before any window exists, the process declares itself per-monitor DPI aware (`SetProcessDpiAwarenessContext`, falling back to the older system-wide call). An app manifest would not work: the game runs as `dotnet Axelay.Game.dll`, so the process is dotnet.exe. Windows only; elsewhere nothing changes. `AXELAY_DPI=off` keeps the old behaviour (for comparison); the program prints a line when awareness is not per-monitor.
- No change in `GameHost`: fullscreen already takes the desktop's size, which is now the real one.
- Windowed: the window scale (`WindowScale`) now counts real pixels, so a scale-3 window is smaller on screen than before on a scaled desktop (768 x 672 instead of about 960 x 840 at 125%). Integer scaling stays exact; raise the scale in F1 if wanted.

## Results
- **Verified** (full-size pictures, `--stage 3`, CRT v2 heavy): fullscreen back buffer 1920 x 1080 with the change, 1536 x 864 with `AXELAY_DPI=off`; about 4.8 window pixels per source line instead of 3.9, the line gaps and the mask visibly crisper.
- Tests: `Axelay.Game.Tests` 71 passing, 1 skipped (sac1489); other projects not changed.
- The user checked fullscreen, windowed size, F11 toggling, the F1 menu and the filters by eye (2026-11-27): all right.

## Next session starts here
Milestone 12 is complete. Next milestone not chosen (handover notes, "Carried into Milestone 13").
