# Spike F: recompiler evaluation (SNESRecomp)

Started 2026-10-10. Time box: 2 days of work. Decision 0003 is unchanged; this file only collects evidence. Outcome goes into decision record 0005 (0004 is reserved for audio).

## What it is (F0, read from the project's own files, 2026-10-10)
Sources read: README, LICENSE, `SNES_ACCURACY_BURNDOWN.md`, `docs/GAME_PROJECT_SETUP.md`, `ISSUES.md`, the release list and recent commits of [RetroPortingToolKit/snesrecomp](https://github.com/RetroPortingToolKit/snesrecomp). The pages were read through a summarising fetch tool, not as raw files; re-read the raw files before relying on a detail. Nothing has been downloaded or run.

SNESRecomp translates 65816 code to C ahead of time and links it with a shared runner (PPU, APU/DSP, DMA, cartridge mapping; derived from LakeSnes, with algorithms credited to snes9x). Code it cannot resolve runs in an interpreter tier. It is labelled alpha.

## Evidence table
Status: **Read** = from the project's documents (Hypothesis about how it behaves for us); **Tested** = we ran it; **Open** = not yet.

| # | Question | Evidence so far | Status |
|---|---|---|---|
| a | Does the analyzer run on our ROM (LoROM, no coprocessor) and give a usable function list and call graph? | Plain LoROM is supported. Released CLI command: `snesrecomp build --rom <file> --output <dir>` (writes discovered C, starter bank config, CMake files, runner sources). Its own docs warn that regeneration can produce hundreds of MB of C and take minutes per pass. Axelay is in no game list. | Read; Open |
| b | Does a built runner show the stage 1 picture with the bending horizon, and play the audio? | HDMA is "modeled functionally ... timing-transparent", not verified on scrolling frames; mid-scanline effects not verified; Mode 7 and colour maths implemented but no bit-exact check recorded. Picture is pixel-exact against bsnes only for SMW's title screen. The runner never raises IRQs itself (no H/V timer IRQ engine): the game's own frame driver must deliver NMI and IRQ, so IRQ-timed effects (if Axelay has any) are a risk. Audio: BRR and echo bit-exact against the blargg reference; SPC700 timing described as instruction-stepped, "off-cue" timing unresolved (burndown dated 2026-06-28). | Read; Open |
| c | Could its output replace or shorten the code-reader and ship-movement analysis? | Analyzer tracks M/X width flags and produces C per function. A per-game project still needs function boundaries named in `symbols.toml`, dispatch misses resolved by hand after every run. Unknown how readable the C is for Axelay. | Read; Open |
| d | Could it be a reference or oracle? | Its WRAM is the emulated 128 KB, so variable addresses should match the original (to test). `snesref` compares against a separately supplied libretro core (bsnes GPLv3 or Snes9x non-commercial; neither is on this PC). The README itself says a clean internal co-simulation does not prove picture or audio match hardware. Mesen2 stays the ground truth. | Read; Open |
| e | Real per-game effort, and what the licence allows | Its own setup guide: scaffold gives a buildable exe, "not a working port"; needs function boundaries, dispatch configuration, a frame driver (`src/game_rtl.c`, NMI/IRQ delivery, yield point), validation and a host. The only size hint: Metal Warriors has about 11k lines of per-game runtime code. Licence: **PolyForm Noncommercial 1.0.0** (copyright Matthew Stanley): personal and hobby use allowed, no sublicensing, commercial use needs a separate licence. The generated C is ROM-derived and must not be redistributed (fine for us: never committed). Third-party attribution file exists (LakeSnes MIT, ares-derived ISC). Repo listings that say "unspecified" are wrong. | Read |

## Practical facts for this PC
- Released CLI: `snesrecomp-cli-windows-x86_64.zip`, tag v0.2.0-alpha, published 2026-07-20, 9,798,719 bytes, SHA-256 listed by GitHub: `932c36d5de90f9bb5aa6f9a31c8844eb74149adc1a3d0a8ff5f877340b4911bd`. No Python or Rust needed for the CLI.
- Building the generated C needs CMake, Ninja, a C compiler and SDL3 (or SDL2). **None of these is installed here** (checked: no cmake, ninja, cl, gcc, clang, rust, real python). Building from source needs Python 3.9+, Rust 1.85+ and PyInstaller.
- Project health: about 1,400 commits, 35 in the five days to 2026-10-10, many co-authored by an AI assistant; netplay code (recomp-net) is part of the runner. Quality for a new game is unproven.
- Hygiene: do not run `setup_project.*` (it can create a GitHub repo); use `build` only; run any built program offline-minded; scratch folder `<scratch folder>`, outside the repo.


## F1-F2 results (2026-10-10, tested)
- F1: user allowed the download and a C toolchain install. Downloaded `snesrecomp-cli-windows-x86_64.zip` (9,798,719 bytes) from the official release URL; SHA-256 matches the value GitHub lists (`932c36d5...b4911bd`). It is a PyInstaller bundle (python313.dll inside); its in-zip README is the v0.1.0-era text. Extracted to `<scratch folder>`, run directly: Smart App Control did **not** block it. The ROM was read by path; nothing was copied into the repo.
- F2 (a), **Tested**: `snesrecomp build --rom "Axelay (USA).sfc" --output <scratch>\proj` finished in 2.6 s, no errors. It accepted the ROM as LoROM, 1,048,576 bytes. Output: 9 roots, 162 exact (M/X-variant) functions, 442 call edges, 159 translatable ahead of time, 3 left to the interpreter (reasons: BRK/COP instructions in the range, an unproven callee exit). About 120 distinct entry points in bank `$00` and 2 in bank `$02` (`$02:8001`, `$02:ACDC`); nothing in the other 29 banks. 2.6 MB of C, one `config/bank00.cfg` with only `auto_vectors`.
- Reading of the result (**Hypothesis**): the analyzer only follows direct calls from the vectors. Most of the game is reached through jump tables and indirect jumps, which it does not resolve without per-game dispatch configuration (as its own guide says). Coverage of the real game is therefore small until we feed it addresses (for example from Mesen's Code/Data Logger).
- F2, what the output is: **a static library only** (`snesrecomp_game`), plus runner sources. There is no executable. A playable program needs the game-specific frame driver (`src/game_rtl.c`: boot, yield point, NMI/IRQ delivery) and host, which is real per-game work (the only size reference is about 11k lines for Metal Warriors). So evidence (b) (picture, bend, audio) and part of (d) cannot be obtained within the time box by installing a compiler alone.
- Decision on the toolchain: **not installed.** Compiling the static library teaches us nothing the manifest does not already show, and a runner needs the weeks-scale per-game work above. Asked the user before going further (see Log).
- F4 (c), **Tested by reading**: the generated C for the NMI handler (`I_NMI_M0X0`, `$8DAE`) is a faithful instruction-by-instruction transcription with cycle counters, trace hooks and stack-balance bookkeeping around every operation. Not easier to read than a disassembly. What does help: the manifest (function entries with their M/X widths, call edges, reasons a function is not translatable), which is exactly what the width-flag problem of a static code reader needs.
- Preliminary outcome: **research tool only**, for function lists and M/X widths, to be seeded with Mesen-observed addresses. Not a reference build, not an oracle, no audio value yet. Final wording and decision record 0005 after the Mesen batch (needed to test coverage with the Code/Data Logger and WRAM addresses).

## Outcome (decided 2026-10-10: not pursued, see decisions/0005-recompiler-evaluation.md)
Not decided. Candidates: not useful / research tool only / reference or oracle / basis for the audio route / reason to revise 0003. Decision record 0005 after F2-F4.

## Log
- 2026-10-10: F0 done (reading only). F1 and F2 done (CLI downloaded, hash checked, analyzer run). Toolchain install held back: the CLI makes only a static library, no runnable program. Waiting for the user to confirm skipping it.
- 2026-10-10: user chose to skip the toolchain and the rest of Spike F. Outcome recorded in decision 0005 (research-tool potential only; not pursued).
