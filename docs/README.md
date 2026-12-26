# Axelay docs: map and precedence

Native remake-style port of Axelay (SNES) in C# that runs from asset packs made from the ROM (decision 0003); published code-only (decision 0007).

## Which document wins
If two documents disagree, the higher one wins:

1. `../CLAUDE.md`: rules, approach summary, layout, status, handoff notes (in the private archive only, not published).
2. `decisions/` (Accepted ones): `0003-native-port.md` is the governing decision.
3. `roadmap.md` and `milestone-0.md`: the current plan.
4. `rom-notes.md`: facts about the original (Verified / Hypothesis / Unknown).
5. `porting-kit/`: reference material from the earlier NES port, read through `porting-kit/06-native-first.md` (private archive only).

## Contents
| Document | What it is | Status |
|---|---|---|
| `roadmap.md` | Milestones M0-M8, principles, gameplay changes, presentation liberties | Current (revised 2026-10-11 from the M0 results) |
| `milestone-0.md` | Research and decisions: tasks 0.1-0.11 and spikes A-F | **Complete** 2026-10-11 (leftovers moved to M1/M3) |
| `rom-notes.md` | Facts about the original (Verified / Hypothesis / Unknown), ending with the M0 results summary | Current; grows every milestone |
| `spike-b-findings.md` | Graphics compression format, block inventory, open questions on stage data | Reference for M1 |
| `milestone-1.md` | M1 plan and progress (RomTools, Convert, Assets, PackView, base pack) | **Complete** 2026-10-11 |
| `pack-format.md` | Asset pack format (version 1) | Current (M1) |
| `stage-data-findings.md` | Stage loader, metatiles, stage maps, stage script: formats and how they were verified | Current (M1 research, 2026-10-11) |
| `milestone-4.md` | M4 plan and progress (enemies, collisions, bosses, HUD, stage end) | **Complete** 2026-10-25 |
| `milestone-5.md` | M5 plan and progress (stages 2-6: per-stage data, side view, picture effects, types, bosses) | **Complete** |
| `handover-notes.md` | Notes carried between milestones (structure, captures, tools, tooling lessons), moved out of CLAUDE.md | Current (2026-10-17); read by section |
| `enemy-findings.md` | Pools, collisions, shared enemy code, score, rank, bosses; the full stage 1 capture | Current (M4 research, 2026-10-17) |
| `stage2-findings.md` | Stage 2: side view, picture sections (starfield, column offsets, mode-7 boss), loader, script types, the stage 2 capture | Current (M5 research, 2026-10-25) |
| `Pseudo-3D Shmup Rendering Techniques.md` | General recipes for the effects learned here, for use outside this port: no original code, data, addresses or art | Current (grows as steps work out new effects) |
| `Shmup Audio Techniques.md` | General recipes for the sound side (sound requests from the logic, duplicate suppression, queue, voice budget and stealing, sound sets per stage, sequenced music, shared echo, warmth, testing), for use outside this port: no original code, data, addresses or music | Current (2026-11-19, M7; grows with M7's later steps) |
| `Shmup Game Logic Techniques.md` | General recipes for the logic side (replay testing, collisions, object lifecycle, input, stage scripts, enemy state machines, the affine boss, scale and bullet targets, hits and respawn, precise movement, stage pacing), for use outside this port: same rules as the rendering recipes. |
| `stage3-findings.md` | Stage 3: top view like stage 1, sky table, the `$55` section, mid-boss `$92`, boss `$41` with its BG1 picture, the stage 3 capture | Current (M5 research, 2026-11-01) |
| `stage4-findings.md` | Stage 4: side-view cave with translucent water (BG3 added onto the sub screen), BG2's ripple, loader, script types, boss `$7E`, the stage 4 capture | Current (M5 research, 2026-11-07) |
| `milestone-2.md` | M2 plan and progress (scroll data in the pack, Core scroll, host, renderer) | **Complete** 2026-10-11 |
| `scroll-findings.md` | Stage scrolling: per-row scroll tables, positions and speeds, row placement, the renderer formula, how they were verified | Current (M2 research, 2026-10-11) |
| `milestone-7.md` | M7 plan and progress (audio: sound sets in the pack, `Axelay.Sound`, commands from Core, host audio) | **Complete** |
| `milestone-6.md`, `milestone-8.md` to `milestone-19.md` | The later milestones: menus and ending, settings and controls, New mode and filters, publication, CRT v2, sharper picture, reviews, smooth motion, Linux and Steam Deck | **Complete** (M10's is in the private archive only) |
| `steam-deck.md` | Players' guide for the Steam Deck | Current (M17) |
| `sound-findings.md` | Sound: the sound-set lists in bank `$01` (rebuilt byte for byte), who loads which set, the command queue | Current (M7 research, 2026-11-19) |
| `glossary.md` | SNES and project terms in plain words | Grows with each milestone (sound terms added 2026-10-11) |
| `decisions/0001-middle-path.md` | Faithful PPU model + behavioural gameplay | **Superseded** by 0003 (kept for history) |
| `decisions/0002-framework.md` | MonoGame DesktopGL | **Accepted** for Axelay 2026-10-10 (task 0.10, Spike A prototype) |
| `decisions/0003-native-port.md` | Native, runs without the ROM, gameplay from the original | **Accepted** (point 1, "personal", superseded by 0007); parameters confirmed by M0 (2026-10-11) |
| `decisions/0004-audio-route.md` | Audio route | **Accepted** 2026-11-19 (M7 plan); proposed 2026-10-11 (Spike E): emulate the sound chip at run time from sound-set images extracted into the pack; decide at M7 |
| `decisions/0005-recompiler-evaluation.md` | Spike F outcome: SNESRecomp not pursued | Accepted 2026-10-10 |
| `decisions/0006-game-mode.md` | Classic mode stays the original; New mode holds remixed content (the boss rush) | **Accepted** (M9) |
| `decisions/0007-publication.md` | Code-only public repository, pack built from the player's ROM, licences, boot ROM, trademark note | **Accepted** 2026-11-22 (M10) |
| `decisions/0008-high-frame-rate-motion.md` | Drawing blends positions between logic steps on fast screens; an option, off = the old picture; no restart | **Accepted** 2026-11-28 (M16) |
| `decisions/0009-linux-and-steam-deck.md` | One AppImage for Linux and the Steam Deck, first run in the window, menu by pad alone | **Accepted** 2026-11-30 (M17) |
| `recomp-evaluation.md` | Spike F evidence table: SNESRecomp read from its sources, tests, outcome | Complete 2026-10-10 |
| `porting-kit/` | Process, lessons, tools, SNES questions, templates | Reference (private archive only); see its README |

## Where to start (next session)
Milestones 0 to 19 are done. The next one is not chosen yet: see `handover-notes.md`, the newest section, and ask the user.

## Known trade-offs of this approach
- **Publication (decision 0007):** this repository is the private archive and commits the generated pack; the public `axelay-native` repository is code-only and made by `tools/public/export-public.ps1`. Konami's art, music and code are not ours to publish. The sound-chip code is an LGPL port and keeps its notice.
- **No byte-exact picture oracle:** the native picture differs from the original by design. Mitigation: probe-value replays for gameplay, plus a 256x224 reference mode for side-by-side checks.
- **Audio** runs on a separate sound chip; Spike E showed a C# emulation of it, fed one command byte per frame, sounds like the original (decision 0004). Remaining risk: porting the sound-data decompressor in the converter (M7).
