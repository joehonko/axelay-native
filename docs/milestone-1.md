# Milestone 1: ROM reader, converter v1, base pack (stage 1)

Plan approved 2026-10-11, after the stage-layout research (`stage-data-findings.md`). Status per step is ticked here as the work lands; one commit per step.

## Context
The stage-layout research is finished and verified (`docs/stage-data-findings.md`, commits `996863b`..`700893a`): the stage 1 loader, the metatile table, both stage maps and the stage script are understood and match headless Mesen captures. M1 now builds the pipeline the rest of the port depends on (roadmap row M1): read the ROM once, write a **base pack** into `assets/base/` (committed, decision 0003), and load it with no ROM present. Exit criterion: frames and layers from the pack match Mesen2 and the stage 1 snapshot, and a viewer runs from the pack alone.

This plan is written into `docs/milestone-1.md` as its first step. One commit per step. Captures are made headless (CLAUDE.md "Mesen test runner"); the user is asked only to look at pictures.

## Design (follows the earlier port's proven pack layout, `the earlier port's docs`, adapted)
- **`src/Axelay.RomTools`** (only ROM-aware library with Convert): `SnesRom` (LoROM CPU address <-> file offset, header check, SHA-1 against the reference ROM in rom-notes), `Lz` (port of the decompressor `$00:8922`, from `tools/analysis/lz-dump.cs`), `Snes4bpp`/`Snes2bpp` tile decoders, `Bgr555` palette colours, `StageLoader` (reads the loader's call list at `$00:F3A0`/`$F3AC`, as `stage-map.cs` does, instead of hard-coded block addresses), `StageMaps` (BG1 paged 64-wide layout, BG2 plain rows, flip bits), `StageScript` (table `$01:8704`, 5-byte records), `Metasprites` (header + 4-byte pieces, bank `$01`). Readable C#, no `unsafe`.
- **`src/Axelay.Convert`** (console): `Axelay.Convert <rom> <outDir>` writes the base pack; deterministic (sorted, indented camelCase JSON, stable PNG encoding) so regenerating gives byte-identical files; anything not exported goes to `manifest.skipped` with the reason.
- **`src/Axelay.Assets`** (no ROM knowledge): pack model, `Pack.Load(dir)`, `PackValidator` (manifest SHA-256 of every file, sections well-formed), PNG read/write (copy and adapt the earlier port's `PngCodec`/`PngImage`, own code in the sibling project), `StageGrid` helper (tile at (x, y) of a layer = metatile lookup with flips).
- **Pack contents v1 (stage 1)**, documented in `docs/pack-format.md`:
  - `manifest.json`; `palettes/stage1.json` (256 colours as `#RRGGBB` plus the raw 15-bit values);
  - `chr/stage1-bg.png` (BG1/BG2 4bpp tiles as an indexed sheet, pixel = colour index within the 16-colour row), `chr/hud.png` (BG3 2bpp), `chr/stage1-obj.png` (sprite tiles);
  - `stages/stage1/metatiles-bg1.json`, `metatiles-bg2.json` (16 entries each: tile, palette row, priority, flips), `bg1.tmj`/`bg2.tmj` (Tiled maps in stage order, start at the bottom, tile id = metatile + 1, flip flags in Tiled's GID bits) plus `stage.json` (map widths, read direction, layer metatile bases, start rows);
  - `stages/stage1/script.json` (records in order: position, level flags, kind command/object, type, argument, plus the raw 5 bytes);
  - `frames.json` + `frames/*.png` (metasprite frames: ship and the stage 1 enemies, indexed, origin = object X/Y, plus piece layouts).
- **Viewer**: `src/Axelay.PackView` console tool that loads only the pack and writes preview PNGs (whole stage maps, metatile sheets, frame sheet, a stage 1 screen rebuilt at the snapshot's scroll). The interactive window comes with the MonoGame host in M2. Running it with the ROM renamed away proves "runs without the ROM".

## Steps
- [x] 1. `docs/milestone-1.md` (this plan) and `docs/pack-format.md` skeleton.
- [x] 2. **RomTools core**: projects added to `Axelay.slnx`; `SnesRom`, `Lz`, tile and palette decoders. Tests (`tests/Axelay.RomTools.Tests`, SkippableFact without the ROM, never silent pass): the 12 VRAM-matched blocks decode to the bytes of the stage 1 snapshot VRAM; all 155 call sites reach the end marker.
- [x] 3. **Stage 1 graphics and palettes** (short research inside the step): reproduce the loader's VRAM uploads (`$00:F435-$F450`, `$00:92F0`, `$00:92D4`, helper `$00:8805`) and find where stage 1's palette comes from (palette blocks to `$7E:FC00-$FF00`, copied to `$7E:2200`). Verified when the converter's VRAM image of the BG chr areas and its palette equal the snapshot's VRAM/CGRAM bytes (test). Findings to rom-notes.
- [x] 4. **Stage maps and metatiles in RomTools** (port of `stage-map.cs` logic) with tests against the headless capture `captures/mappos-20261011` (block rows match as in the research: 827/904, 674/680; skip without the capture).
- [x] 5. **Stage script in RomTools** (port of `stage-script.cs`), test against `captures/script-20261011` (104/105, the first record explained).
- [x] 6. **Metasprites** (scope narrowed 2026-10-11, see below): piece format read from `$02:AFC8`; the 41 definitions drawn in stage 1 (capture `objs-20261011`) decode; 26 use only the fixed sprite page (tiles 256-511 = `$0C:8000`) and are rendered by the converter from the ROM. **Found:** sprite tiles 0-255 (VRAM `$C000-$DFFF`) are a streaming area refilled while playing from `$7F:0000-$5FFF` (blocks `$0A:ECBB`/`$E29D`, `$0A:8FB0`, `$0A:9FE8`) by `$02:8065/$8083/$80C6/$80DA`, so the ship (`$8785-$896D`) and `$8C25-$8C31` cannot be drawn without porting that streaming: moved to M3 (ship) and M4 (enemies). The pack keeps their layouts and the stream source blocks as tile sheets; `manifest.skipped` lists their frames.
- [x] 7. **Assets + pack format**: model, loader, validator, PNG; `docs/pack-format.md` complete.
- [x] 8. **Convert** writes `assets/base/` (stage 1 only), deterministic; test: two runs give identical files; validator passes.
- [x] 9. **PackView** previews; test: stage 1 screen rebuilt from the pack at the snapshot's scroll equals the reconstruction from the snapshot (tilemap entries exact; picture by row means as in Spike A). User looks at the previews (the one human check).
  Done 2026-10-11: `Axelay.PackView` (references only Axelay.Assets) draws each layer and a frame sheet from the pack; with the ROM renamed away it still runs. Layer pictures equal the research renders the user confirmed (0 differing pixels at 5-bit colour precision). Snapshot tilemaps found in the pack: BG1 28 of 30, BG2 15 of 16 non-flat block rows (misses as in the research). The picture comparison by row means moves to M2 (it needs the bend). User check of the previews (2026-10-11): "enemies look good". The partial-looking brown frames are a spin cycle: each type-$64 object loops `$92FB`->`$92FF`->`$9303` (mirrored `$9307`->`$930B`->`$930F`) every 7-8 frames; their pieces equal the console's OAM entries (headless check).
- [x] 10. **Commit the base pack** (`assets/base/`, staged by name) and check the size; README/CLAUDE.md commands (convert, view).
- [x] 11. **Wrap-up**: rom-notes, roadmap, glossary, CLAUDE.md status and "Carried into Milestone 2", handover names the M2 model (Opus 5.5: the per-row scroll table routine must be read first).

## Verification
- `dotnet build -c Release` and `dotnet test -c Release`: RomTools tests against the ROM and captures (skip, not pass, when missing); Assets tests on a small synthetic pack.
- `Axelay.Convert` twice -> identical `assets/base/`; `PackValidator` clean.
- With `Mesen/Axelay (USA).sfc` temporarily renamed: `Axelay.PackView` still produces all previews.
- User judges the previews (stage maps, frames, rebuilt screen) by eye.

## Not in M1
Other stages (M5), sound sets (M7), the scroll-table routine and the native renderer (M2), enemy behaviour (M4). The pack format leaves room for them.
