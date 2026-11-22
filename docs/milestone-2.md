# Milestone 2: native renderer and host (stage 1 backdrop)

Plan approved 2026-10-11, after the scroll research (`scroll-findings.md`). Status per step is ticked here as the work lands; one commit per step.

## Context
Roadmap row M2: a MonoGame host with its own fixed step at 60.0988 Hz and a layered renderer at any resolution, using the route proven in Spike A (`tools/prototypes/bend-gpu/`: layer data plus per-row tables in one pixel shader), with a 256x224 reference mode. The M2 research step (`docs/scroll-findings.md`, commits `d561b99..74f141a`) supplies what was missing: how positions, speeds, the per-row scroll tables and the map-row placement work, including a closed formula `Y(L) = 32 x firstRowRead + 64 + L + curve[L] + P` that lets the renderer draw straight from the pack's maps (`StageGrid`) with no tilemap streaming.

**Exit check (roadmap):** stage 1's backdrop scrolls with the bend and looks right side by side with Mesen2 (user, by eye); a reference-mode picture is comparable to Mesen screenshots by row means (Spike A level, about 23/255 or better, sprites and HUD excluded).

**Scope:** sky gradient, BG1 ground, BG2 clouds, haze, bend, forward scrolling with the original's speeds. Not in M2: ship and sprites (M3), HUD/BG3 text and enemies (M4), sound (M7). Horizontal scroll comes from the ship (open, M3): M2 uses the idle values seen in the capture, plus captured values in the picture check.

This plan is step 1. One commit per step; plan mode again before any step that turns out to need more research.

## Design
- **Pack (converter, no ROM at run time):** new `stages/stage1/scroll.json`, referenced from `stage.json` (new optional field `scroll`; pack format stays version 1, documented as an M2 addition). Contents, all read from the ROM by `Axelay.RomTools` (new `StageScrollData`, stage 1 addresses verified in the research): per layer the 224-line curve (`$1B:F8D2`/`$1B:FA92` minus line, 9 bits), sky rows (32) and sky value (454), start speed (`$0800`), per-stage speeds after the trigger (`$01:8E7B`) and trigger distance (`$1D0`), the ramp table (`$01:E929`, 9 entries), the backdrop gradient per line (HDMA tables `$1E:FA8C`/`$FAB7`, lines 0-36), the haze per line (`$7E:F400`, source still to find: step 2), screen brightness, BG2-hidden lines (33-36), the BG1 horizontal-split line (36).
- **Core (`Axelay.Core`, deterministic, no framework):** `Stage/StageScroll`: two layers with 24-bit accumulator, speed, ramp (target, step), position `P = -(acc >> 8)`; per step in the original's order (tables from the old position, then advance, then ramps), the per-stage trigger, and the fly-in double step. `Stage/ScriptReader`: walks the stage script records by BG1 position (`$080C` rule from M1) and applies the speed commands 0, 24, 25; other records are counted and left for M4. `FrameView`: per line 0-223 the BG1/BG2 vertical scroll and horizontal scroll, layer visibility, plus the positions; built from `StageScroll` (Core knows no packs: the host passes plain data from `scroll.json` and `script.json`).
- **Host (`src/Axelay.Game`, MonoGame DesktopGL 3.8.5.1, in `Axelay.slnx`):** window, own fixed step with a frame pacer adapted from the earlier NES port (`the earlier port's source`, `PictureFit.cs`; own copy, as M1 did for PNG), `IsFixedTimeStep = false`, vsync. Keys: Esc, P pause, N single step, F2 reference mode (256x224 scaled up, one table entry per line) / native mode (window resolution, tables interpolated between rows: the "smooth bend" liberty in `roadmap.md`), F12 screenshot. Loads `assets/base` only.
- **Renderer (in `Axelay.Game`):** shader from `Bend.fx`, changed to read the maps instead of whole-layer textures (BG2's map is 13,056 px tall, too tall for one texture): per layer a tile-entry texture (BG1 64x960, BG2 32x1632 entries, from `StageGrid.EntryAt`), the BG chr sheet as an index texture, the palette as a 256x1 texture, and the per-line tables (scrolls, visibility, backdrop, haze) as 224x1 textures updated each frame from the `FrameView`. Row lookup uses the closed formula; BG2 line 32 uses `Y - 512` (stale row, as on the console). Shader compiled with the local `dotnet-mgfxc` tool as in the prototype (`dotnet-tools.json` moves to the repo root).
- **Picture check tool:** `Axelay.Game --shot <capture csv> <frame> <out.png>` sets the Core state from a capture "s" row (positions, speeds, horizontal scrolls), renders reference mode off screen and exits; compared with `tools/analysis/png-rows.cs` against the Mesen screenshots in `captures/scroll-20261011/` (frames 300, 1500, 3000).

## Steps
- [x] 1. `docs/milestone-2.md` (this plan).
- [x] 2. **Short research: haze table and brightness.** Done: haze copied from `$01:861A` at the stage load, brightness faded in to `2 x $1E5E + 7` = 11 (`scroll-findings.md` 5b). Who builds `$7E:F400` (no writer during play in capture A, so probably at the stage load: writer trace from slot 1 over the first 120 frames, as `log-ppu-setup.lua`) and where brightness 11 comes from (`$2100` writes in the same run). Findings into `scroll-findings.md` and `rom-notes.md`. If the haze is computed from data, port that; if it is unclear, stop and ask.
- [x] 3. **Converter: `scroll.json`.** Done: `StageScrollData` (RomTools), `ScrollFile` (Assets), tests against the captures (curves byte for byte, haze, backdrop) and a pack round trip. `StageScrollData` in RomTools, writer in Convert, model and loader in Assets, `pack-format.md`. Tests: curves equal the capture's curve rows (skip without the capture), backdrop and haze equal the snapshot's HDMA tables, regenerated pack byte-identical, validator passes. Regenerate `assets/base` and stage the changed files by name.
- [x] 4. **Core: `StageScroll`, `ScriptReader`, `FrameView`.** Done: replay matches all 3,090 complete frames and every table copy; found and ported the idle step after the trigger and the reader starting with normal play (`scroll-findings.md` section 1). Unit tests for the arithmetic; replay test against `captures/scroll-20261011/scroll-20261011-205332.csv` (skips without it): positions, speeds and table values on every logic step from frame 59 (including the fly-in and the BG2 ramp), slowdown frames compared at step boundaries.
- [x] 5. **Host skeleton:** `Axelay.Game` project, window, frame pacer, keys, pack loading, Core stepping, status in the title; draws a flat placeholder. Builds in the solution; runs with `dotnet src/Axelay.Game/bin/Release/net10.0/Axelay.Game.dll` (Smart App Control: if the fresh build is blocked, Debug build).
- [x] 6. **Renderer:** shader and textures as above, reference and native modes, F12 screenshots, `--shot`. Picture check against the three Mesen screenshots by row means (rows 37-223 and the gradient rows; sprites/HUD columns noted), numbers into `milestone-2.md`.
- [x] 7. **User check by eye** (the exit check): run the game next to Mesen playing stage 1 from slot 1; judge scroll speed, bend, haze, the fly-in, reference vs native mode; settle the smooth-bend default (roadmap liberty). Exact click-by-click steps given at that point.
- [x] 8. **Wrap-up:** `rom-notes.md` M2 results, `roadmap.md`, glossary, CLAUDE.md status and "Carried into Milestone 3", commit.

## Verification
- `dotnet build -c Release` and `dotnet test -c Release` pass at every step (ROM/capture tests skip without their files, never silently pass).
- Step 3: the converter's curves equal the captured ones byte for byte; pack regeneration deterministic.
- Step 4: replay test matches positions/speeds/tables on every logic step of the capture (exceptions explained in the test, as in `scroll-model.cs`).
- Step 6: `--shot` pictures vs Mesen screenshots by row means at about the Spike A level or better for the backdrop rows.
- Step 7: the user judges the motion and look side by side with Mesen2.

## Results
### Step 6: picture check (2026-10-11)
`Axelay.Game --shot` against the Mesen screenshots of capture `scroll-20261011` (reference mode, whole picture, mean absolute difference per channel on the 0-255 scale; Mesen's pictures include the HUD, the ship and enemies, ours do not yet):

| Frame | Tables from the "s" row 0 / 1 / 2 back | |
|---|---|---|
| 300 | 13.3 / 14.2 / **12.8** | many sprites on screen |
| 1500 | 11.6 / 9.1 / **6.1** | |
| 3000 | 10.9 / 9.2 / **9.2** | |

Spike A's prototype reached 22.8 on the snapshot. A screenshot shows the tables built two samples earlier (one: the tables are built before the advance; one: the picture on screen is the one drawn during the frame before the sample), so `--shot` defaults to lag 2. Brightness: Mesen's pictures fit `colour x brightness / 15` (31 -> 22 at brightness 11); the prototype's `(n + 1) / 16` was one level too bright and is corrected.

### Step 7: user check, first round (2026-10-11)
The user found everything in order (speeds, fly-in, look, the smooth horizon in native mode) except a thin grey line under the haze band that the original does not have. Cause: the renderer drew every line one scanline too high (the console never shows scanline 0; HDMA tables apply one scanline after they are written; interrupt changes count real scanlines). Fixed (`scroll-findings.md` section 0, "Pixel-exact form"); picture check after the fix (lag 2): frame 300 **12.1**, 1500 **3.5**, 3000 **6.8**.

### Step 7: user check, second round (2026-10-11)
After the fix the user confirmed the picture and motion, chose the smooth (native) mode as the default, and accepted the timing lock to a 60 Hz screen (both recorded in `roadmap.md`, "Liberties in presentation"). **Exit check met; M2 complete.**
