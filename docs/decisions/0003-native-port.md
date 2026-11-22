# 0003: Native port, personal project (supersedes 0001; point 1 partly superseded by 0007)

**Status:** Accepted (2026-10-10, user decision); technical parameters confirmed by Milestone 0 on 2026-10-11 (see "Parameters confirmed by M0" below). **Point 1 ("not for publication") superseded by decision 0007 (2026-11-22);** the rest stands.

## Context
The the earlier NES port port proved the faithful method (PPU model, routines ported against byte-exact replays of RAM and video memory) but its result kept the console's shape: a picture model of tiles and sprite pieces and state that mirrors the original's RAM. That limits new art and content, and a second project (`the earlier native port`) now exists only to undo it. Axelay has not started yet, so it can begin native and skip that detour. Draft decision 0001 ("middle path": faithful PPU model, behavioural gameplay) was written before any evidence and before this goal.

## Options
- **A. Faithful first (as the earlier NES port), modernise later:** most exact, but builds a structure that is later thrown away.
- **B. Native from the start (chosen):** gameplay taken from the original (ported into idiomatic C# where readable), presentation native, assets from packs.
- **C. Recreation from observation only:** fastest start, but misses behaviour held in variables and tables (the the earlier NES port M0 evidence: walking constants lived in RAM variables).

## Decision
1. **Personal project, not for publication.** It does not need to be public-safe. The game must run **without the ROM**: a converter makes the base asset pack once and it is committed. The ROM, the emulator and save states stay out of git.
2. **Presentation is native:** a frame view from the logic (entities, layers, camera, HUD, effects) drawn by a native renderer from packs at any resolution. No PPU model, no emulated VRAM/OAM/CGRAM.
3. **Gameplay follows the original exactly by default:** routines are understood in the emulator and ported into idiomatic C# (entities, typed state); observation-based reimplementation where code is tangled. Departures are recorded decisions.
4. **Verification by gameplay state:** captures hold buttons and the original's gameplay values through a probe map; replays compare the port's state projected to those values. Byte-exact RAM mirroring is not a goal.
5. **Signature effects** (the bending horizon, any scaling or rotation) are explained from the original, then reproduced natively (shader or geometry).

## Consequences
- Skipped compared with the earlier NES port: the PPU model and its per-line register arrays, video update queue and DMA job ports, video-memory replays, byte-exact sprite lists, RAM layout mirroring, set-up-time modelling.
- Still needed: Milestone 0 research (compression, data formats, code readability, the effect, audio), capture tooling and replay tests (lighter: probe values), the converter.
- Risk: without a byte-exact oracle, small timing differences may go unnoticed. Mitigation: probe maps grow as subsystems are ported (frame counters, timers, RNG state, entity tables), and a reference rendering mode at the original 256x224 size allows side-by-side checks with Mesen2 screenshots.
- Hit boxes, timings and behaviour come from the logic and its data, never from image sizes, so new art never changes how the game plays.
- Audio: the SNES sound runs on its own processor. M0 compared the routes; see decision 0004 (the earlier expectation that rendering to files fits best did not hold up).

## Parameters confirmed by M0 (2026-10-11)
- **Renderer technique for the bend:** whole layers as textures plus small per-row tables (vertical scroll per layer, backdrop colour, added colour, layer on/off), composed in one pixel shader; faithful per-row sampling at the original size, interpolated tables at high resolution. Proven by `tools/prototypes/bend-gpu/` (decision 0002 Accepted).
- **Capture format:** CSV rows from Mesen2 Lua scripts: `log-player.lua` (frame, buttons as the game reads them, probe values, full-state rows after save-state loads) for gameplay replays; `log-sound.lua` (sound-set loads, sound-chip images, command bytes) for audio. Snapshot files (`snapshot-frame.lua`) for picture checks.
- **Audio route:** proposed in decision 0004: emulate the sound chip at run time from sound-set images extracted into the pack by the converter; the game emits the original's command bytes. Decided at M7.
