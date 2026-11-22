# 0004: Audio route

**Status:** Accepted 2026-11-19 with the M7 plan (`milestone-7.md`); drafted 2026-10-11 from Spike E. Recommendation: route (c), emulate the sound chip at run time from sound-set images in the base pack.

## Context
The SNES sound runs on its own chip: an SPC700 processor and a DSP with 64 KB of their own memory. Axelay uploads a driver, then sets of samples and songs (sound sets) before the title and each stage, and afterwards sends one command byte per frame (music, effects). Decision 0003 lists three routes: (a) render music and effects to audio files in the converter and play them natively, (b) port the sound driver to C#, (c) emulate the sound chip. Facts: `docs/rom-notes.md`, section "Sound".

## Evidence (Spike E)
- **The interface is small.** After a sound set is loaded, everything the game does to the sound is one command byte at a time through a queue (`$7E:0100`, sender `$00:9B82`, echo handshake). Reloads are announced with command `$78` and use the driver's own receiver.
- **Emulation works and sounds right.** A C# SPC700 + DSP (`tools/prototypes/spc-render/`, about 1,000 lines; DSP ported from blargg's snes_spc 0.9.0) started from captured sound-set images and fed the logged commands reproduces the logo jingle, title, menus and stage 1 music with shooting effects. Loudness follows the Mesen2 recording closely, and the user could not hear a real difference.
- **Cost at run time is small:** the prototype renders about 81 s of audio, plus the alignment search, in 14 s (Debug build), well faster than real time.
- No managed (C#) sound-chip library exists, and this PC has no C compiler, so a native library (route (a) with snes_spc) would need extra tooling anyway.

## Where the sound comes from (the game never needs the ROM)
The sound program (Konami's driver, code for the sound chip), the music and the samples are bytes in the ROM like the graphics. The converter extracts them once into the base pack as sound-set images; at run time the game loads a sound set from the pack into the emulated sound chip and sends it command bytes. "Emulated" describes how the sound is played, not where it comes from. The images captured from Mesen2 in Spike E are only the research stand-in until the converter can build them (M7); afterwards they are the check: the converter's images must equal the captured ones byte for byte.

## Options
| | (a) Render to files in the converter | (b) Port the driver | (c) Emulate the sound chip at run time |
|---|---|---|---|
| Faithfulness | Music fine; effects and music no longer interact (the driver's voice stealing, priorities and echo are frozen per file); timing of effects quantised to files | Exact only after porting the driver's SPC700 code and still needs a DSP | Same as the original by construction (verified by ear) |
| Work | Needs an emulator in the converter anyway, plus a list of songs and effects and their lengths and loops | Large: read and port an unknown driver (SPC700 code) and keep a DSP | Done in prototype form; productionise, run on an audio thread, stream |
| Fits the asset packs | Yes (audio files) | Yes (driver data) | Yes: the pack holds sound-set images (what the converter builds by porting the upload lists and the streaming decompressor), not the ROM |
| Replacement music | Easy | Hard | Possible as an extra pack layer: a pack may map a music command to an audio file instead |

## Proposed decision
1. **Route (c).** `Axelay.Core` emits sound command bytes (the same values the original sends, with the original's queue behaviour); `Axelay.Game` feeds them to a C# sound-chip emulator on the audio thread. The converter builds the sound-set images from the ROM (ports the block lists and the decompressor `$00:866C`); the base pack stores them.
2. **Verification:** replay tests compare the command bytes the port emits with the captured ones (cheap, exact). The sound itself is judged by ear against Mesen2, as in this spike.
3. **Route (a) stays possible** as an optional layer for redrawn or replaced music, mapped per command.
4. **Route (b) is not pursued** unless (c) proves unsuitable.

## Consequences
- The DSP code is an LGPL 2.1 port. That is fine for this personal project. If the repo were ever published, keep that file's notice and licence (and see the publication notes in `docs/README.md`).
- The game keeps an emulated sound chip, a deliberate exception to "no emulated hardware" in 0003: the sound program is data from the pack, and the interface to the game is the command byte stream. Confirm this exception at M7.
- Open for M7: port and verify the streaming decompressor and the block lists; the meaning of each command (for naming in Core); audio latency and buffering in MonoGame (DynamicSoundEffectInstance, as on the earlier NES port).
