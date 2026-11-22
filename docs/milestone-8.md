# Milestone 8: options and controls

Planned 2026-11-20 (plan mode, user approved). Model: Sonnet 5.5 (host-side work, no new routines of the original to read). Scope chosen by the user: **options and controls only**. The art workflow for redrawn packs, replacement music per command and new content are left out for now (ideas stay in `handover-notes.md` "Carried into Milestone 8").

Host-side only: everything is in `Axelay.Game`; `Axelay.Core` is untouched, so no replay test can change.

## Starting point
- `Controls.Read` hard-codes keyboard and gamepad buttons.
- `GameHost`: window 3x, resizable, vsync on; host keys Esc, P, N, F2, F5, F12; toasts go in the window title.
- `StageRenderer.Compose(area, smooth)` already has the smooth bend (smooth = on in native mode).

## Steps (one session each, one commit per sub-step)
1. **Settings file and display options.** `Settings` record, JSON in `%AppData%/Axelay/settings.json` (missing or broken = defaults, never throws). Fields: fullscreen, window scale, integer scale, vsync, smooth bend, sound mute/volume, key map, pad map. Hotkeys: F11 or Alt+Enter fullscreen, F10 integer scale, F9 smooth bend vs original lines, F8 vsync; each shows a toast in the title and saves. `--mute` still wins. Tests: round trip, defaults on garbage (decide on the csproj layout whether the pure `Settings` goes where a test can reach it or a small `Axelay.Game.Tests` is added).
2. **Control rebinding.** `Controls.Read` takes a `ControlMap` from Settings; defaults equal today's map. F3 rebind mode (title prompts per button, Esc cancels, pad press rebinds the pad map), F4 resets. A key used for a second button moves it. Tests: default map equals the old behaviour for every key and button; a custom map; the opposite-direction rule unchanged.
3. **Wrap-up.** This doc's results, roadmap M8 row, CLAUDE.md status and Controls line, handover "Carried into Milestone 9", glossary if needed; commit.

## Verification
`dotnet build -c Release`; tests into a fresh folder (`-p:Deterministic=false -o tests/<project>/bin/sac1399`), 496 plus the new ones passing. By hand (the user, exact steps given at the time): fullscreen, integer scale, smooth bend toggle on `--stage 1`, rebind a key and play, restart and see the settings kept, delete or corrupt `settings.json` and see defaults.

## Results (step 3, 2026-11-21)
**Done: options and controls, host-side only (`Axelay.Game`; `Axelay.Core` untouched, so no replay could change).**
- **Step 1:** `Settings` (JSON in `%AppData%/Axelay/settings.json`; missing or broken file = defaults, never throws): fullscreen, window scale, integer scale, vsync, smooth bend, mute, volume, key and pad maps. Applied at start; hotkeys F11 or Alt+Enter (fullscreen), F10 (integer scale), F9 (smooth bend vs the original's lines), F8 (vsync), each toasted in the window title and saved. `--mute` still wins.
- **Step 2:** `ControlMap` (a key and a gamepad button per pad button; defaults equal the old mapping; a key already used by another button swaps with it; host keys cannot be bound; gamepad directions stay on D-pad and left stick); `Controls.Read(keys, pad, map)`; F3 rebind mode (title prompts each of the 12 buttons, a key or pad press binds it, Esc cancels and keeps what was set), F4 resets to defaults. Map saved in the settings file (empty when default).
- **Tests:** 516 passing (Core 362, RomTools 93, Assets 7, Convert 18, Sound 16, Game 20 new), none skipped, build folder `sac1401`.

**Not done (left out by the user's scope choice, 2026-11-20):** the art workflow for redrawn packs, replacement music per command, new content. Ideas are in `handover-notes.md` "Carried into Milestone 9".

**After the wrap-up (2026-11-21), hand checks by the user:** fullscreen and vsync checked; they exposed a bug (each display change reset the back buffer to the window size, so the picture shrank to a corner), fixed by `ApplyDisplay` (buffer = desktop size in fullscreen). Added `ToastOverlay` (5x7 pixel font, top-left message for option changes and the rebind prompt); the user confirmed both work. **Still not checked:** integer scale, bend toggle, rebinding and playing, settings kept after restart, defaults after deleting or corrupting `settings.json`. Unit tests cover the settings round trip, garbage input and the control map, not the window behaviour.

## Next session starts here
Milestone 8 is finished. Next: Milestone 9 (not planned yet; plan mode once, see `handover-notes.md` "Carried into Milestone 9"). First ask the user whether the by-hand checks above passed.
