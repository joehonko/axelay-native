# Milestone 0: Research and Decisions (native approach)

**Goal:** Learn enough about the ROM to plan a native port: where and how the data is stored (and compressed), how readable the code is, how the signature effect works and how to reproduce it natively, how to capture gameplay state for replay tests, and which audio route fits. Fix the toolchain. Output is knowledge and decisions, not game code.

Re-planned 2026-10-10 for decision 0003 (native port, personal project). Read `docs/porting-kit/06-native-first.md` and `04-snes-questions.md` before starting. Timebox: roughly 1 to 2 weeks of part-time work; if a spike overruns by 2x, stop and record what blocked it.

Everything learned goes in `docs/rom-notes.md` (Verified/Hypothesis).

**Status: complete (2026-10-11).** Results summary: end of `docs/rom-notes.md`. Items not done were moved to named milestones (marked "Moved to" below).

## Tasks

### 0.1 Housekeeping
- [x] `git init` if needed, `git config core.hooksPath tools/git-hooks`; confirm `git status` does not list the ROM or Mesen.exe, and that the hook still blocks a dummy `test.sfc` (done 2026-10-10: hook path set, dummy blocked and removed, `Mesen/` ignored)
- [x] Confirm .NET SDK version (`dotnet --version`); note it in CLAUDE.md (10.0.401)
- [x] ROM and Mesen live in `Mesen/` inside the project folder, ignored by git

### 0.2 Identify the ROM
- [x] Internal header read (LoROM, 1 MB, no SRAM, USA v1.0, checksum consistent); no copier header in this dump
- [x] Hashes matched against No-Intro (CRC32 `F812B533`); reference version decided
- [x] Confirm in Mesen2 that no coprocessor is used at run time (debugger breakpoints on $2200-$23FF and $3000-$34FF, about 60 s of play, no break; 2026-10-10)

### 0.3 Tooling
- [x] (Lua memory-type names: done, verified by probe 2026-10-10) Mesen2 tour with the ROM: debugger, Event Viewer, Tile/Tilemap/Sprite viewers, Memory Viewer, trace logger, Code/Data Logger, Lua (check the SNES memory-type names in its scripting reference). **Closed 2026-10-11 by use rather than a tour:** M0 relied on the Script Window (15 Lua scripts in `tools/mesen/`: logs, traces, snapshots) and debugger breakpoints (coprocessor check); quirks are in CLAUDE.md. Event Viewer and Code/Data Logger were not needed; picked up when a milestone needs them (CDL measure: M3).
  - Debug menu seen 2026-10-10 (Mesen 2.2.1): Debugger, SPC Debugger, Event Viewer, Memory Viewer, Register Viewer, Trace Logger, Tilemap, Tile, Sprite and Palette viewers, Assembler, Debug Log, Memory Search, Profiler, Script Window, Watch Window, Settings. Code/Data Logger is not in this menu: expected inside the Debugger window (Tools), to be confirmed.
- [x] **Outcome 2026-10-11:** a small offline 65816 disassembler was written after all (`tools/analysis/dis65816.cs`, linear, register widths tracked from REP/SEP only, caveat in its header) and used together with Mesen traces for every routine read in M0 (ship movement, decompressor, sound upload and command sender). The recommendation below was the starting point. Code reader: **recommended** (2026-10-10, awaiting the Mesen tour): use Mesen2's own disassembler, trace logger and Code/Data Logger for live analysis; do not extend the NES `disasm.cs` yet (the 65816 needs width-flag tracking that a static tool gets wrong without runtime state). Revisit at Spike B if the converter needs offline disassembly. Research notes may quote snippets (personal project), game code may not transliterate them

### 0.4 Existing knowledge survey
- [x] Public disassemblies, RAM maps, data-format notes for Axelay and for Konami's SNES sound driver; record link, coverage, trust
- [x] Conclusion: usable disassembly? **No** (see rom-notes, survey 2026-10-10)
- [x] Existing recompilers and decompilers (added 2026-10-10): SNESRecomp, portsdr.com catalogue, snesrev-style decompilations; none covers Axelay (see rom-notes). Evaluated in Spike F.

### 0.4b Spike F: recompiler evaluation (added 2026-10-10; time box 2 days, placed early because it may change Spikes C, D and E)
Question: can SNESRecomp (static 65816-to-C recompiler plus a hardware runner, alpha, PolyForm Noncommercial) help as a research tool, a reference build or an audio model? It does not replace decision 0003 (its output keeps the console's RAM and hardware model); any change to 0003 is only proposed. Details and the evidence table: `docs/recomp-evaluation.md`.
- [x] F0 Read the raw README, docs, LICENSE, accuracy burndown and a finished game repo (no downloads) -- **done 2026-10-10**
- [x] F1 Ask the user before any download or toolchain install (released CLI zip; a C toolchain: none is installed on this PC)
- [x] F2 (a) Analyzer on our ROM: function list, call graph, unresolved dispatch, interpreter-fallback share
- [x] F3 (b) skipped by user decision, nothing to run: Built runner: stage 1 picture including the bend, audio; user judges by eye and ear
- [x] F4 (c) partly by reading; Does it shorten the code-reader and ship-movement work? (d) Reference or oracle value (WRAM layout, optional libretro co-simulation)? (e) Real per-game effort
- [x] F5 (decision 0005) Evidence table, then decision record 0005 (0004 stays reserved for audio) with one outcome: not useful / research tool only / reference or oracle / basis for the audio route / reason to revise 0003
- [x] F6 Porting-kit lesson: survey for existing recompilation/decompilation tools before starting a port
- Work area outside the repo (`<scratch folder>`); the tool, its build output and generated C are never committed until we decide.

### 0.5 Spike A: the bending horizon (native renderer viability)
- [x] Explain the effect from the original (done 2026-10-10: per-line vertical scroll of BG1/BG2 from RAM tables, colour-maths haze, per-line backdrop colour, layer enables changed by IRQ at lines 33/37; see rom-notes): BG mode, layers, HDMA channels and tables (Event Viewer, PPU viewers); dump one frame's per-line values
- [x] Note other picture effects the native renderer must cover (done: colour maths add of a per-line fixed colour, brightness 11, IRQ splits; no mosaic/window writes seen in stage 1; other stages unchecked): colour maths (transparency), brightness fades, mosaic, windows; and whether any split depends on an IRQ / H-counter timing rather than HDMA
- [x] Describe it as geometry (done: texture row = line + scroll(line), perspective plane; software render matches the screenshot): what curve, what scaling per line, what scrolls
- [x] Throwaway prototype in MonoGame (done 2026-10-10: `tools/prototypes/bend-gpu/`, one pixel shader with per-row tables; faithful 1x matches the software reconstruction, smooth 4x interpolates the tables; user judged it by eye, see rom-notes): the layer as a texture, the bend as a shader (or a mesh), at 1x and at a high resolution, compared side by side with a Mesen2 screenshot
- **Exit:** a plain-language explanation and a prototype that looks right at both sizes, or a recorded reason why not

### 0.6 Spike B: data and compression (converter viability)
- [x] Graphics (2026-10-10, compressed LZ scheme, see docs/spike-b-findings.md): dump VRAM from a known screen, search the ROM; if not found, trace the DMA source and the routine that fills VRAM; bits per pixel per layer
- [~] **Moved to M1 (2026-10-11)** for the tilemaps and stage script. Stage data:  how layer maps and the stage script / enemy placement are stored (raw or compressed); first confirmed offsets (graphics blocks found; tilemaps and stage script not yet)
- [x] Sprites: how the ship and enemies are composed from OBJ pieces (metasprite tables), so the converter can render whole frames (ship decoded and rendered from ROM data)
- [x] If compressed: identify the scheme; do not build the full decompressor yet (done: format read and verified)
- **Exit:** raw vs compressed per data class, one confirmed offset each, a sketch of the converter's inputs

### 0.7 Spike C: ship movement and code readability (port viability)
- [x] Find the ship's position, speed and input variables in RAM (ship record `$7E:1000`, X `$1006`, Y `$1008`, input word `$0E70`, table `$13:8B34`; see rom-notes)
- [x] Log position and input per frame (holding each direction, diagonals, releasing, firing) (done with log-wram-delta and log-player)
- [x] Trace the routine that moves the ship; judge: short and clear, or tangled? Code/Data Logger over a play session: amount of code executed, number of routines (verdict: short and clear, port into idiomatic C#; Code/Data Logger measure not done)
- [ ] **Moved to M3 (2026-10-11):** Outline the per-frame (NMI) handler: what it does each frame and in what order, how the main loop synchronises to it, how lag frames show up (this defines "one logic step" for replays). Not needed for M0's ship replay, which already passes; needed before full gameplay replays.
- **Exit:** a movement description precise enough to port, and a verdict per area (port into idiomatic C# / reimplement from observation / too early)

### 0.8 Spike D: capturing gameplay state (verification)
- [x] First capture script: frame, buttons as the game reads them, the probe values found so far (ship, frame counter, stage position), full-state rows after save-state loads (work RAM only, size strategy from `03-tools.md`)
- [x] Replay harness skeleton (2026-10-10): capture loader, segments from save-state loads, counter test and ship-position replay test, skippable when the capture is missing
- **Exit (met 2026-10-10):** a capture replays the frame counter and the ship position in a test

### 0.9 Spike E: audio route
- [x] Log the four communication ports (main CPU to sound processor) and capture the driver upload; identify the driver family (done 2026-10-11: `log-sound.lua`, protocol and command queue understood; driver not named, not needed; see rom-notes "Sound")
- [x] Try rendering one song and one effect to WAV (done 2026-10-11: no C# library exists and there is no C compiler, so a C# sound-chip emulator was written, `tools/prototypes/spc-render/`; title, menus and stage 1 with effects sound the same as Mesen2 by ear and by loudness; DSP part LGPL)
- [x] Draft decision 0004 comparing (a) render to files in the converter, (b) port the driver, (c) emulate the sound processor and DSP; decide at M7 (drafted 2026-10-11, recommends (c))

### 0.10 Framework check
- [x] Reconfirm MonoGame DesktopGL for a native layered renderer with shaders (done 2026-10-10: decision 0002 Accepted, details there)

### 0.11 Review and re-plan
- [x] M0 results summary at the end of `docs/rom-notes.md` (2026-10-11)
- [x] Confirm decision 0003's technical parameters (renderer technique, capture format) from the spikes (2026-10-11)
- [x] Revise `docs/roadmap.md`; mark M0 complete in CLAUDE.md and set M1 as current (2026-10-11)

## Out of scope for M0
Building the converter or decompressor, enemies, bosses, menus, audio implementation, production code.

## Suggested working order
0.1-0.4 first (the Mesen2 human batch can run alongside). Then Spike F (recompiler evaluation, time box 2 days), then a short re-plan checkpoint: F may shorten C, D or E. Then Spike B (data) and Spike A (effect), since they decide the converter and the renderer; then C and D together (the movement log is the first capture); E last. Plan mode at the start of each spike.
