# Game flow and screens (M6 step 1 research, 2026-11-16)

The mode map from power-on to the ending: which screen each mode `$32` / sub-state `$34` is, how long it lasts, what it
loads, what input it takes and where it goes. Status per row: **Verified** (capture and ROM agree), **Hypothesis**
(ROM read only, or capture only). Later M6 steps read each screen's routines in depth; this is the map.

## 0. Captures and tools
`captures/flow-20261116/` (git-ignored), made with `tools/mesen/log-flow.lua` in the headless runner
(`tools/mesen/run-headless.sh`; all runs in `captures/flow-20261116/run-all.sh`). Rows: `m` (mode/sub-state change,
with `$36`), `z` (each decompressor call: source, destination, caller), `i` (input), `p` (screenshot, 8 frames after each
`m` row and every 240 frames), `w` (direct page and `$0290-$02AF` every 60 frames). Since M6 step 3 also `s` (one per logic step, at its entry
`$00:9E06`: `$36`, `$32`, `$34`, `$D6`, `$56`, `$F0`, `$F4`, `$1E60`, `$1E62`, `$0E00`, `$0E02`, `$0E10`, `$0326`, `$0E04`; `clear1` and `gameover` were run again
with them, their other rows unchanged). Frames count from power-on, or on from
the loaded save state's number.

| Run | Start | Input | Covers |
|---|---|---|---|
| `poweron` | reset | none | Konami logo, intro story, title, title timeout, demo (stage 1), demo end, back to the logo |
| `skip` | reset | Start at 300 (logo), 900 (intro) | the skips; save state `flow-state-1000.mss` on the title |
| `start` | `skip` 1000 | Start (first taken at 1200), Start on the weapon select (taken at 1900) | title -> weapon select -> stage init -> play |
| `setup` | `skip` 1000 | Down, Start, then Down/Right/Up, Start | title -> set-up screen -> title |
| `clear1` | stage 1 capture's state 5 (15,000) | the stage 1 bot's buttons (`AXELAY_REPLAY`, the capture's `f` rows) | stage 1 clear -> weapon select -> stage 2 start; frames equal the stage capture's |
| `gameover` | the same state | none (the ship dies) | continue screen, countdown runs out, back to the logo |
| `ending` | stage 6 capture's state 54 (137,517) | none | stage 6 clear, the ending, then the weapon select of the next loop |

`AXELAY_REPLAY` is new: feeding a log-stage capture's recorded buttons from one of its save states reproduces it (the
stage 1 clear at 16,800, weapon select sub-state 5 at 17,500, both as in the stage capture). **Verified.**
Tooling note: `emu.createSavestate()` writes an empty file when called from an end-of-frame callback; it works inside an
exec callback (the script saves at the NMI tail `$00:8E16`). `tools/analysis/montage.cs` tiles screenshots into a sheet.

## 1. The mode dispatcher
The logic step (`$00:9E06`) counts `$36` and jumps through the word table `$00:9E1B` by `$32`. Each screen's handler
jumps again through its own table by `$34`. Shared helpers: `$00:ABC7` sets the mode (A) and clears the sub-state;
`$00:ABCC` steps the sub-state. **Verified** (ROM; every mode/sub-state seen in the captures is in these tables).

| `$32` | Handler | Sub-states (table) | Screen |
|---|---|---|---|
| 0 | `$00:9E3D` | 0, 1 (by `$34` directly) | Konami logo |
| 1 | `$00:9E91` | 2 (`$00:9EA0`: `$9EA5`, `$9ED3`) | Title |
| 2 | `$00:9F72` -> `$05:8000` | 0-`$21` (bank 5) | Intro story |
| 3 | `$00:9F76` | 6 (`$00:9F85`: `$9F91 $9FA8 $A094 $A002 $A081 $9FCA`) | Weapon select set-up (new game) |
| 4 | `$00:9FE1` | 9 (`$00:9FF0`: `$A002 $A081 $A094 $A0B3 $A0B7 $A0DE $A0F0 $A109 $A12C`) | Weapon select (after a clear: from 0; new game: from 3; demo: from 6) |
| 5 | `$00:A146` | 2 (`$00:A155`: `$A159 $A1F2`) | Stage set-up (graphics, map) |
| 6 | `$00:A2A6` | 0 | Play (the stage; ported in M3-M5) |
| 7 | `$00:A375` | 9 (`$00:A384`) | Continue screen (`enemy-findings.md` s.14) |
| 8, 9 | `$00:A947`, `$A948` | none (`RTL`) | Unused |
| `$0A` | `$00:A949` | 3 (`$00:A958`: `$A95E $A96F $A976`) | Set-up (options) screen |
| `$0B` | `$00:A987` | one step | Stage clear: next stage, then mode 4, or `$0C` after stage 6 |
| `$0C` | `$00:A9C7` -> `$04:9589` | 0-`$15` (table `$04:959C`) | Ending |
| `$0D` | `$00:A9CB` | one step | Demo set-up |
| `$0E` | `$00:AB46` | 2 (`$00:AB55`: `$AB59 $AB69`) | Demo end |

## 2. The sequence (Verified: captures, screenshots)
Frames are from the `poweron` run unless named.

1. **Konami logo** (mode 0): sub-state 0 to frame 97, sub-state 1 (the animated logo) to 648. Start skips to the intro
   (`skip`: pressed at 300, mode 2 at 301). Graphics: two blocks from bank `$1C`.
2. **Intro story** (mode 2, bank 5, sub-states 0-`$21`, 648-6,598, about 99 s): the locket, the city, the planet
   attacked, the hand, the pilot's text ("After months of ..."), the ship's take-off through clouds, the space scene.
   Start skips to the title (`skip`: pressed at 900, mode 1 at 901). Graphics: several blocks per scene from banks
   `$07`-`$0A`, `$13`, `$1C` (and into `$7E`).
3. **Title** (mode 1): sub-state 0 sets up (graphics from bank `$06`, `$0A`, `$0B`), sub-state 1 runs the logo's
   fly-in and the menu (START / SET UP, the copyright lines, CREDIT n). The fly-in is a little state machine `$0E04`
   0-5 (`$00:B618`, table `$00:B649`); any button while it is at 1-4 jumps it to 4 (the end of the fly-in), and the
   menu takes input only at 5. So the first press during the fly-in is used up: in `start` the Start at 1,100 only
   skipped the fly-in, the one at 1,200 chose; in `setup` one Down at 1,300 or 1,360 (or one Select) was used up and
   Start began a game, two Downs (or Down, Select) then Start opened the set-up screen. **Verified** (ROM, runs).
   Any button also clears the idle counter `$0E02`; after `$400` steps (1,024) without a press, mode `$0D` (the demo).
   Start on START: `$1E62` (stage) = `$0E08`, mode 3; on SET UP (`$0E00` = 1): mode `$0A`. Down moves the cursor
   (Up, Select: not checked; step 5).
4. **Set-up** (mode `$0A`, sub-state 2 runs the screen): button assignment (SHOT, MISSILE, ARM CHANGE x2), TRIGGER
   SPEED, LEVEL, SOUND, BRIGHTNESS, EXIT. Start (in `setup`, at 2,260) returns to the title (mode 1 from sub-state 0,
   all its graphics loaded again). Down moves the cursor (it also visits the four button lines), Right raises a value:
   in `setup` TRIGGER SPEED went up by two steps and LEVEL from NORMAL to HARD (screenshots 1,680, 1,920, 2,160). The
   variables behind each line and their effect on play: not read yet (step 5).
5. **Weapon select** (mode 3 set-up, then mode 4 from sub-state 3): "WEAPON SELECT", the three slots I POD, II SIDE,
   III BAY, the stage number and the AIR / GROUND panel. Sub-state 4 (`$00:A0B7`) runs the selection (`$05:9856`,
   `$05:9865`; carry set = done), then a `$90`-step wait (sub-state 5), a fade (6: also starts the stage's music set
   through `$00:809A`), 7, 8 -> mode 5. In `start` Start was taken at 1,900 (presses at 1,400 and 1,700 were not:
   each slot is confirmed in turn, or the screen ignores input for a while; step 4 reads it).
6. **Stage set-up** (mode 5, 2 sub-states, about 125 steps) then **play** (mode 6). The stage's fly-in is inside mode 6
   (ported in M3-M5).
7. **Stage clear** (`clear1`): play ends at 16,799, mode `$0B` for one step (16,800: stage + 1), mode 4 from sub-state
   0 (16,801): the weapon select for the next stage, its graphics loaded again (`$06` blocks), then mode 5 (17,646), play
   at 17,773.
8. **Continue / game over** (`gameover`, mode 7, 17,250-18,226): sub-states 0-8 as in `enemy-findings.md` s.14; the
   countdown (sub-state 8) runs 649 steps; at 0 `$00:A824` resets the continues and sets mode 0: the game starts over at
   the **Konami logo**, not the title.
9. **Demo** (`poweron`, 7,702-11,573): mode `$0D` picks the next of six demos (`$1E64` 0-5; each decompresses its own
   block from bank `$1C` or `$11` to `$7F:7000` and sets the stage `$1E62`), then mode 4 from sub-state 6 (no selection),
   mode 5, mode 6 for 3,552 steps, mode `$0E` (fade), then mode 0 (the logo again). The first demo after power-on is stage
   1. **Hypothesis:** the `$7F:7000` blocks are recorded pad input (step 5 checks); which stage each of the six demos
   plays (the code sets `$1E62` = 0 ... 5 per case; only case 1 seen).
10. **Ending** (`ending`, mode `$0C`, sub-states 0-`$15`, 138,758-150,058, about 188 s): the final explosion, the ship
    leaving, the pilot's text ("You have saved the solar system ..."), the ship in mode 7 over space with the staff roll,
    the Earth, "CHALLENGE HARD MODE", then mode 4 from sub-state 0: **the next loop** starts at the weapon select (stage 1,
    harder: Hypothesis until step 7 reads it).

## 3. Graphics loaded per screen (decompressor calls, Verified: `z` rows)
Each call: compressed source -> work-RAM destination (the decompressor `$00:892B`, logged after either entry). Graphics go
through `$7F:8000`-`$7F:FFFF` and are copied to video memory from there; blocks into `$7E`/`$7F:0000-7FFF` are data
(tilemaps, tables). Where each block ends up in video memory (tiles or tilemap, which layer) is step 2's work (the same
method as M1-M5: VRAM dumps and `lz-search`).

| Screen (mode/sub-state) | Blocks |
|---|---|
| Konami logo (0/1) | `$1C:CC21`, `$1C:D6C8` |
| Intro (2/0) | `$1C:DA16`, `$08:C808`, `$13:C76D` |
| Intro (2/5) | `$08:89D9`, `$09:F0C6`, `$09:EAA4` |
| Intro (2/9) | `$09:9B2D`, `$09:B32C` (-> `$7F:A000`), `$09:DA6E`, `$0A:8640` |
| Intro (2/`$0B`) | `$07:AAE1`, `$13:DD8C`, `$09:E27D`, `$09:E4F3`, `$1C:DE2B`, `$1C:DF0E` |
| Intro (2/`$13`) | `$09:C6BD`, `$09:D75F`, `$0A:8A33`, `$0A:8A5B` |
| Intro (2/`$17`) | `$0A:AB9D`, `$09:F80D`, `$1C:E037`, `$07:E330`, `$08:8000` (-> `$7F:A000`), `$0A:8BC2` (-> `$7E:8000`), `$09:EEC3` (-> `$7E:B000`) |
| Title (1/0) | `$06:8000`, `$0A:E29D` (-> `$7F:0000`), `$06:96F0`, `$06:AA49`, `$06:B8FF`, `$06:E092`, `$06:D666`, `$0B:F958`, `$06:EFC6` |
| Set-up (`$0A`/0) | `$06:8000`, `$06:EFC6` (-> `$7E:C000`), `$06:96F0`, `$06:AA49`, `$06:B8FF`, `$0B:F7E5` |
| Weapon select (3/1, also the demo's `$0D`) | `$0A:8FB0` (-> `$7F:2000`), `$0A:9FE8` (-> `$7F:4000`), `$0A:8C6A`: the enemy cycle sources and explosion tiles of play (M4 s.15) |
| Weapon select (3/4 new game, 4/1 after a clear) | `$06:EFC6` (-> `$7E:C000`), `$06:96F0`, `$06:AA49`, `$06:B8FF`, `$06:CAE0`, `$06:D48E`, `$06:EFC6`, `$06:F430`, `$06:8000`, `$06:F731` |
| Continue (7/4) | `$07:AAE1`, `$08:B830`, `$13:DD8C`, `$09:E4F3` (shared with the intro's scene `$0B`) |
| Ending (`$0C`/0) | `$07:A37D`, `$0A:8AA3` (-> `$7E:8000`), `$09:D795` (-> `$7E:B000`) |
| Ending (`$0C`/5) | `$0A:AB9D`, `$1C:DA16`, `$09:FA6B` |
| Ending (`$0C`/8) | `$0E:A206` |
| Ending (`$0C`/`$0C`) | `$0A:8AD4` (-> `$7E:8000`), `$0A:8000` (-> `$7E:B000`), `$08:C808`, `$08:E2B2`, `$09:8000`, `$07:9F40`, `$09:E6D7` |
| Ending (`$0C`/`$15`) | `$0A:8FB0`, `$0A:9FE8`, `$0A:8C6A` (back to play's sources for the next loop) |
| Stage set-up (5/0) | the stage's blocks (M1-M5; ported) |

Many blocks are shared: `$06:96F0`/`$AA49`/`$B8FF` (title, set-up, weapon select: the space background and the menu
font, Hypothesis until step 2 places them), `$06:EFC6`, `$06:8000`; the intro's `$1C:DA16` and `$08:C808` come back in
the ending, its scene `$0B` blocks in the continue screen. Step 2 converts each block once and the screens refer to them.

## 4. Open questions for the later steps
- Title: what `$0E08` (the starting stage) can be set to; the CREDIT count (5 on the first title, 4 after a game
  started: Hypothesis, continues from `$1E5A`, the LEVEL setting; `$00:A824` sets `$1E60` from it).
- Set-up: each line's variable and its effect on play (LEVEL -> rank and continues; TRIGGER SPEED; BRIGHTNESS).
- Weapon select: (the presses at 1,400 and 1,700 in `start` were not ignored: they confirmed slots I and II, section 6) the
  cursor's range and the weapon each place gives, what it writes (`$0E70`/`$0E72`, the weapon
  slots), and the "objects start empty at the stage switch" item from M5.
- Demo: the input format and the six stages.
- Ending: the second loop's differences (hard mode).

## 5. The menu screens' graphics (M6 step 2, 2026-11-16)
Dumps: `log-flow.lua` now takes `AXELAY_DUMP_AT` (frames; writes `dump-<frame>-vram/cgram/oam/wram.bin`, `-state.txt` with the PPU
registers, `-shot.png`). `captures/flow-20261116/dumps/`: `title` (from `skip`'s state, 1,650: the menu shown), `setup` (the `setup` run's
input; 1,600 the set-up screen, also 1,290, 2,200, 2,390), `start` (Start at 1,100 and 1,200; 1,500 the weapon select of a new game),
`gameover` (from `flow-state-15000.mss`; 17,500 fading in, 17,700 the countdown). Checked with `tools/analysis/menu-screens.cs` and
`MenuScreensTests`: every map entry the loads and set-up texts write and every tile the maps use equal the dumps, except what the logic
writes (listed per screen). Code: `Axelay.RomTools` `MenuScreens`, `MenuText`; pack: `screens/<name>/screen.json`, `texts.json`.

| Screen | PPU (mode 1) | Loads (Verified) | Palette | Texts at set-up | Not here (logic, later steps) |
|---|---|---|---|---|---|
| Title | BG1 map 0, BG2 map `$0800`, tiles `$1000` (both); BG3 map `$5800`, font `$5000`; main BG1-3 + sprites (`$212C` = `$17`); sprites `$6000`, second page `$7000` | `$00:B6B3-$B7A3`: BG tiles `$06:96F0`, `$AA49`, `$B8FF`, `$E092` (1024 tiles; `$AA49` is `$1C00` bytes, tiles 480-511 stale, unused), sprites `$06:D666` to `$7000`, BG1 map `$0B:F958` (the logo), BG2 map `$06:EFC6` (space); font `$06:8000` (`$00:E1F5`); `$0A:E29D` to `$7F:0000` (not shown) | `$04:C409` whole (`$00:B69A`); rows 2 and 9 blanked during the fly-in, set again by fly-in state 4 (`$00:B866`) | `$1F:FEA0` (START/SET UP), `$FE4C` (copyright), `$FE8A` (TM on BG1, base `$2B00`), `$FFDE` (CREDIT) | the credit digit (`$1E60` + 1 at `$5B5D`); the logo's gold texture and sparkles are sprites (fly-in, step 5) |
| Set-up | BG1 map `$0800`, tiles `$1000`; BG3 as the title's; main BG1 + BG3 (`$05`); no sprites (video memory cleared by `$00:8015`) | `$00:D6EC-$D787`: BG tiles `$96F0`, `$AA49`, `$B8FF`; BG1 map `$06:EFC6`; BG3 map `$0B:F7E5` (frames, labels); `$06:EFC6` also to `$7E:C000` | list `$01:8429` | lines 4-7 with values (base `$3C00`), the cursor's line (`$2000`) and the cursor `$2025`, the four button pictures (`$1E:FA48`): settings at power-on buttons 1/0/4/5, values 2/1/1/2 | changing the values (step 5) |
| Weapon select | BG1 map 0, BG2 map `$0800`, BG3 map `$5800`, all 32 x 64; tiles `$1000`; main `$17`; colour maths on (adds fixed colour 0) | `$02:F2A7-$F379`: BG tiles `$96F0`, `$AA49`, `$B8FF`, `$CAE0`; sprites `$06:D48E` to `$7000` (50 tiles, then `$96F0`'s tail); BG2 map `$06:EFC6`, BG1 map `$06:F430` (top halves) | list `$01:EC88` over the title's palette (colours 208-255 kept) | none | the panel's highlights (BG1 rows 15-26), weapon name and stage number (BG3), sprites, colours 119/120; `$06:F731` stays in `$7F:8000` as the selection's data |
| Continue | BG1 tiles `$2000` map 0, BG2 tiles `$3000` map `$0400`; main BG1 + BG2 + sprites (`$13`) | sub-states 4-6 (`$00:A4F7-$A6CF`): `$07:AAE1` + `$08:B830` to `$2000` (BG2's tiles = the second half), `$13:DD8C` sprites to `$6000`, the map `$09:E4F3` (continues left; else `$09:E27D`) to word 0, BG2's map cleared | `$04:D2A9`, the fade's target (list `$01:8370` to `$7E:2000`) | `$01:83A9` (1P, HI), `$83C0` (GAME OVER), `$83EA`, `$83F6` (CONTINUE?, CREDIT; with continues left) | scores (`$00:A876`), countdown and credit digits, the ring's sprites, the fade (at 17,700 most colours `$0421` above the target, row 1 different: Hypothesis) |

PackView draws each screen (`Axelay.PackView --menu assets/base <screen> <out.png> [layer:x:y ...]`; the title's BG2 at y 355 as in the
dump): the pictures match Mesen's but for the parts above and the brightness (the dumps show brightness 11 of 15).

## 6. The flow in Core (M6 step 3, 2026-11-16)
`Axelay.Core/Flow/GameFlow` runs the modes step by step (rows in `rom-notes.md`, "Game flow"): one `Step(pad)` is one logic
step, `$36`/`$D6` counted, the new presses worked out as `$00:9DDD` does (`$F4` = the pad and not the last read). In play (5/1, 6)
the stage's `StageRun` steps; when it ends in game over or stage clear the mode switches inside that step (mode 7 / `$0B`), as
`$00:A33E` does. The host makes each stage's run at the set-up step (5/0) from a `StageStart` (stage, `GameProgress`, the clock and
random state, and after a clear the `StageCarry`). `GameProgress` now splits the game over (`EndRun` in the game-over step,
`TakeContinue` in 7/2) and the stage clear (`EndRun`, then `NextStage` in mode `$0B`).
- **What the captures settled:** the `start` run's "ignored" presses at 1,400 and 1,700 confirmed slots I and II (each slot is
  confirmed in turn by fire, second fire or Start); the third confirm ends the choice on the next step. The `clear1` bot confirmed
  with A (17,152), B (17,158), A (17,408); the death capture's bot with three Starts. The continue screen's three waits (26, 15, 4
  steps) are the same in both captures. The countdown draws one random number per step (the ring's sparks), so `$56` after a continue
  depends on when Start came.
- **Replays (`FlowReplayTests`, exact):** `clear1` from the stage clear through the weapon select, the set-up, stage 2's fly-in and
  100 steps of play (mode, sub-state, `$36`, `$1E60`, `$1E62`; outside play also `$D6`, `$56`, `$0E00`, `$0E02`, `$0E10`; in play `$D6`);
  `gameover` from the game over through the 642-step countdown to mode 0 (`$36`, `$D6`, `$56` cleared, `$1E60` back to 5); the death
  capture from its first game over through the continue, the weapon select and stage 1's fly-in into 30 steps of play (no `$0E00`-`$0E10`
  in its l rows). Mutation checks (each caught): the music wait 25 steps (gameover, death), the countdown from `$0A04` (gameover), no
  random draw in the countdown (gameover, death), confirming with Start only (clear1), the selection's wait `$8F` (clear1, death),
  a continue into 3/3 instead of 3/2 (death).
- **Stand-ins until the later steps** (named in the code): the logo, intro, title, set-up screen and demo (steps 5, 6: the logo
  goes to the title at once, Start on the title begins a new game), the weapon select's cursor and the weapons it writes (step 4: the
  run keeps the loadout it had; a new game's and a continue's are the default), the ending (step 7: 120 steps, then the next loop's
  weapon select at stage 1, score kept). The game window draws the screens black with the screen's name and what it takes in the
  window title; the stage's picture stays during the game over's fade (7/0-7/3) and the stage-clear step.
- **Hypothesis:** the hi score survives `$00:A824`'s RAM clear (the clear's range not read); the three waits never last longer
  (the sound driver and the video queue, not modelled); mode 3's 3/0-3/1 (ROM only until step 5's `start` replay).

## 7. The weapon select, continue and game over screens drawn (M6 step 4, 2026-11-16)
Code: `Axelay.Core/Flow/WeaponSelectScreen` and `ContinueScreen` (the frame views `WeaponSelectView`, `ContinueView`), `GameFlow` runs them;
`Axelay.Game` `MenuPicture` (a CPU compositor for the tile screens: mode 1's layer order, sprites, colour maths, brightness),
`WeaponSelectPicture`, `ContinuePicture`, `MenuRenderer`; data `screens/weapon/selection.json`, `screens/continue/countdown.json` and the
`gameover` screen (RomTools `WeaponSelect`, `ContinueScreen`). Picture checks: `--shot-weapon`, `--shot-continue` (CLAUDE.md).

**The weapon select's selection** (`$05:9865`, each step of 4/4; ROM read, checked against the dump at 1,500 and the shots):
- Tables: per stage and slot the weapons offered (`$05:9CD5`; stage 1 one each, 2 adds MACRO's neighbour EXPLOSION BOMB, ... stage 6:
  POD 2/11/5, SIDE 3/10, BAY 7/6/9), names (`$05:9D36`, 16 font characters; ids 1 HEAT BLASTER and 4 FLARE GRENADE and 8 HOMING MISSILE are
  named but offered nowhere), the 4 x 4 pictures (`$05:9E0E`, places `$05:9DF6`), the previews (`$06:F731` in `$7F:8000`, by `$05:9E26`),
  AIR / GROUND (`$1B:F726`, by the mask `$0F80` shifted by the id: ids 5-9 GROUND), the small pictures beside the names (`$01:DD31`, before
  and after confirming).
- Order per step: entries 117-122 back to `$04:C30F`; the current slot's label pulses ( `$03:E228` with the clock's triangle; the lists by
  `$05:99CD`: slot I entries 119-120, II 117-118, III 121-122) once `$0E12` is not 0 (`$0E12` is set on the screen's first step to
  `(presses & $FFF0) - $40E0`, so the first step after power-on does not pulse); the sprites: three rings (`$05:9E4A`, X `$1E00`, Y high
  `$37 + $18 n`), then the chosen slots' frames, last slot first, then the cursor's frame (`$05:9E42`, X `$1800 + $1400 x option`, Y high
  `$84 + $20 x slot`); the cursor's picture lit (high byte `$0E`/`$0D`, else `$12`/`$11`); the current weapon's name (with its small
  picture) and preview; then the input: fire, second fire or Start confirm (`$0330 + 2 x slot` = the id, the next slot's cursor as it was
  left), else B/Y/A/X go back (slot 0: nothing; else the slot's name cleared, the slot before reopened and its `$0330` word cleared), else
  Left/Right move the cursor (wrapping; the old picture goes dark at once, the new one lights on the next step), else the label is drawn.
- **Line effects** (`$00:9655` in the interrupt, the line interrupt `$00:9268`, the HDMA table `$01:82F3` to `$2126/$2127`): above line
  112 the sprites are on the sub screen only and colour maths adds them inside colour window 1 (full width there): the rings show as
  translucent boxes; the window is a rounded box on each slot's row (slot II's narrower); from line `$0E04 = $78 + $20 x slot` for `$1F`
  lines the fixed colour is (7, 7, 7), lightening the current slot's row; none once all three are chosen. Verified: 100 % of the pixels at
  1,500 (the dump's shot) and at 17,280 (`clear1`) with the shot 0-3 steps behind.
- Brightness: `$1E00` = `$0E10 / 4` while it is at most `2 x $1E5E + 7` (4/4 fades in, 4/8 out); 0 from the set-up.
- The loadout: the stage starts with the chosen ids in slots 0-2 (`StageStart.Loadout`).
- **Objects at the stage switch** (M5's open item): mode 5's set-up step clears `$1000-$19FF` (object records), `$1A00-$1DFF` (the sprite
  buffer) and `$0D00-$0DFF` (`$00:DAFA`, `$DB0A`, `$DB1A` from `$00:A159`): every stage starts with them empty, as the port's runs do.
  **Verified** (ROM).

**The continue screen** (mode 7; ROM read, checked against the gameover run and the dump at 17,700):
- 7/3 fades the stage's colours towards white (`$00:D2FF`: each channel `31 - (31 - c) x f / 256`, f = `$0E00`'s low byte); 7/4-7/6 show a
  nearly white screen (the palette as 7/3 left it); 7/7 fades the screen in from white to its colours; it stops one step short (f = `$FC`),
  so the countdown's colours are one level above the target (the dump's "$0421 brighter").
- 7/6 draws 1P and HI (`$00:A876`: six BCD digits from words `$0423`/`$042D`, leading zeros blank, the text's trailing 0) and CREDIT n
  (`$1E60`, word `$075D`).
- Each countdown step: the sparks run and draw (with continues left; `$05:8F4C`: six objects placed by `$05:8868` from `$05:8882`, each runs
  60 steps once started, frame `(count & $3C) / 4` of its set at `$04:EB37`, drawn by `$05:91E7` (Y in 1/128 pixels, a cull) or mirrored by
  `$02:B661`/`$B6CE`/`$B738`), the ring's colour row `($0E02 & $F8) / 8` of `$04:D6AF` into entries 16-31, one random draw (low 5 bits below 6
  start that spark), the digit every 64 steps (`$0E00`'s high byte - 1 at word `$06D6`); Start draws CREDIT one less. Verified: 100 % at 17,520,
  17,585, 17,760 and 18,000 (best of three); the sparks equal the dump's sprite buffer at 17,700 (the step before it, `ContinueScreenTests`).
- Without continues (the game over): the map `$09:E27D`, only 1P/HI and GAME OVER, no sparks and no digits, the ring's colours cycle, 192 steps
  (no capture: **Hypothesis** that it looks as the ROM reads; the `gameover` run had continues left).
- Brightness: mode 7 does not write `$1E00`; the screen keeps play's (11 with BRIGHTNESS 2).

**Sprite checks:** the flow captures have no per-step sprite rows, so the sweep (`AXELAY_OAM_SWEEP`) cannot run on these screens; the sprite
buffers were compared with the dumps instead (1,500: `WeaponSelectScreenTests`, every entry; 17,700: `ContinueScreenTests`).

**Step lengths (M6 step 4, after the user's check):** some of these steps take more than one frame in the original (the step's work
overruns the frame: decompression, the whole-palette fades, waits for the sound driver). The captures' frame numbers per step: weapon select
4/0 (and 3/3) 3 frames, 4/1 (3/4) 55, 4/2 73 (3/2 72), 4/6 59-61; continue 7/3 and 7/7 2 frames a step while they fade (127 frames for 64
steps), 7/4 26, the countdown's last step (`$00:A824`) 9; the stage set-up 5/0 114, 101, 91, 108, 102, 76 frames for stages 1-6.
`GameFlow.StepFrames` gives them and the window holds the picture that long (the logic and the replays are unchanged). `TheWayToTheCountdown
TakesTheOriginalsFrames`: 327 frames from the game over to the countdown, as in the gameover run and the death capture. Fixed with it: the
first step of 7/3 drew one frame of full white (the fade factor was unset); 7/2 leaves the colours as they are.

## 8. Logo, title, set-up screen, demo (M6 step 5, 2026-11-17)
ROM read, then ported and replayed (results at the end of this section). Captures: `captures/flow-20261117/` (`run-all.sh`, `run-demos.sh`: `log-flow.lua` s rows with the step-5 fields `$0E04`-`$1E64`, `$1E50`-`$1E5E`, the ship and lives).
- **Logo** (mode 0, `$00:9E3D`): sub 0 clears `$0E60`/`$0E62`, one step; sub 1 runs `$02:FD7B` (its own state `$0E60` by table
  `$02:FD8F`, 11 entries, states 0-10 as `LogoScreen` describes them: set-up loads `$1C:CC21` and `$1C:D6C8`, `$2105` = `$19`, `$1E20`-`$1E24`, brightness 15) until `$0E62` != 0, or
  Start/Select (`$F4|$F6 & $3000`) at once; then sub 2 waits for `$0296 & 3` = 0 (the sound), brightness 0, mode 2.
- **Title** (mode 1): sub 0 (`$9EA5`) waits while `$40` = `$FF`, clears `$0E02 $0E04 $0E06 $0E08 $1E36 $1E04`, `$00:9D93` (brightness
  `2 x $1E5E + 7`, scrolls 0), `$00:B618` (fly-in state 0), sound `$76`. Sub 1 (`$9ED3`): at fly-in state 5 a Start (pad 1 or 2) ->
  `$00:B9AB` (colours 144-159 from `$04:C529`), then cursor `$0E00` = 1 -> mode `$0A`, else `$1E62` = `$0E08`, sounds `$78`, `$3F`, CREDIT
  digit = `$1E60`, `$0E00` = `$20`, mode 3. Otherwise `$02:ACFF`, `$B618`, `$02:ADF8`, `$0E02`++, at `$400` mode `$0D`.
- **Fly-in `$00:B618`** (`$1E26`-- each call; any press clears `$0E02`, and at states 1-4 jumps to 4 with `$0E06` = 0): state 0 the
  set-up (blocks in section 5, palette `$04:C409`, rows 2 and 9 (`$7E:2240`, `$2320`) zeroed); 1 (`$B7C3`, 128 steps): row 2 zeroed, then
  one random colour (`$02:BC15` & 31 -> byte table `$00:8409` -> entry of row 2) white: sparkles; 2 (`$B7F1`, 128): the gold sprite
  (`$B94F`: object `$1000`, X `$4000`, Y `$1F00`, definition `$F577`, `$05:91E7`), rows 2 and 9 grey `v | v<<5 | v<<10`, v = `$0E06 / 4`,
  plus a sparkle; 3 (`$B845`, 128): sprite, rows 2 and 9 entries 1-15 from `$04:C40B`/`$C52B` towards white by `$D2FF` with factor
  `$0E06 x 2`; 4 (`$B866`): sprite, whole palette `$04:C409` again, the texts (`$1F:FEA0`, `$FE4C`, `$FE8A` base `$2B00`, `$FFDE`), CREDIT
  `$1E60 + 1` at `$5B5D`, cursor 0; 5 (`$B8C1`): sprite, `$B964` (row 9 cycles: 16 colours of `$04:C529` rotated by `$36 & $FF` while
  below 15), Down/Select = cursor + 1, Up = - 1 (wrap at 2), text `$1F:FE9C[cursor]`, sound `$3E`.
- **Demo** (`$0D`, `$00:A9CB`): `$1E64` + 1 mod 6; 1 -> stage 1 `$1C:E131`, 2 -> 2 `$1C:E3FA`, 3 -> 3 `$1C:E8C0`, 4 -> 4 `$1C:EBCC`,
  5 -> 5 `$11:A000`, 0 -> 6 `$11:A26F`, to `$7F:7000`, word 0 = the stage; `$1E36` = 1, `$7F:7032` + 1, brightness 0, `$00:D66B` (buttons
  from `$1E50-$1E56` by `$00:857A`), `$DB36`, `$DB2A`, `$0E10` = `(2 x $1E5E + 7) x 4`, mode 4/6. Block header (`$00:A16A`, mode 5/0):
  +0 stage, +2 `$1E38` (rapid fire), +4 `$1E3A`, +6 `$56`, +8 `$D6`, +A.. `$0330-$0351` (17 words), then `$1E34` = 4 bytes on: the input
  list of (pad word, steps) pairs; buttons `$0E74-$0E7A` = B, A, R, L. The fly-in's end (`$A1F2`) sets `$D6` = `$7F:7008` again.
- **Demo play** (mode 6 with `$1E36`, `$00:A211`): PUSH START text (`$01:8379`/`$8384` by `$D6 & $20`), no pause; any real button
  (`$F0|$F2`) -> `$1E36` = 0, screen cleared, mode 1 (title). Else the entry's count - 1, at 0 the next pair; `$F0` = `$F2` = the pad
  (`$F4` stays the real presses). The ship's death in the demo (`$00:BD2D`, `$C10B`, after lives - 1) sets `$0326` = 4 instead of the
  respawn: mode `$0E`. **Demo end** (`$0E`, `$AB46`): `$0E00` = `(2 x $1E5E + 7) x 4`, then - 1 a step, brightness `$0E00 / 4`; when that is 0 (`$00:AB75`)
  the screen cleared, `$36`, `$D6`, `$56` and `$0E00`-`$0E10` 0, mode 0 (Verified, `poweron` replay).
- **Set-up screen** (mode `$0A`, `$00:A949`): sub-state 0 `$00:D698` (`$0E00`, `$0E02`, `$0E04` = 0, the graphics, brightness `$00:9D93`; 52
  frames, forced blank), 1 `$00:D788` (lines 4-7 with their values, the cursor's line), 2 `$00:D7CE` the input from the pad that opened it
  (`($FA)`): Start leaves (`$1E60` = 7 - 2 x `$1E5A`, sound `$72`/`$73` by SOUND, mode 1); Up / Down or Select move `$0E00` over 0-8 (wrap);
  Left / Right step `$1E50 + 2 x line` through `$01:8568` values (6, 6, 6, 6, 5, 3, 2, 5; line 9, the sound test `$0E02`, `$78`; no input
  reaches line 9); else on lines 0-3 A, B, X, Y, R, L (in that order) become the line's code; on line 8 (EXIT) the other buttons leave too.
  Drawing a value also sets `$1E00` (BRIGHTNESS shows at once). Codes to pads: `$01:857A` (A, B, X, Y, R, L); `$00:D66B` copies them to
  `$0E74`-`$0E7A` at a new game, `$00:DB36` copies TRIGGER SPEED to `$1E38` and LEVEL to `$1E3A`; `$00:DC1C` sets the script's skip word
  `$0378` = (`$1E3A` + 1) x `$4000` - 1 (easy skips the records with level flag 1, hard adds those with flag 2). **Verified** (`setup`,
  `setup2` replays).
- **Long steps** (frames): the logo's set-up (state 0) 39, the title's set-up 79, the set-up screen's 52 (all three in forced blank), the
  demo set-up 32, mode 3 sub-state 1's last step 22, the demo end's last 11. `GameFlow.StepFrames`, `StepBlanks`.

**Results (M6 step 5):** `FlowTitleReplayTests` replay exactly, step for step (mode, sub-state, `$36`, `$D6`, `$56`, `$0E00`-`$0E10`, `$1E60`,
`$1E62`, the settings, the fly-in state, `$1E26`, the logo's state and scrolls, `$1E00`): the logo from the first step to the intro (513 steps),
the title from its set-up through the fly-in and 1,024 idle steps into the first demo (demo set-up, mode 4/6-8, stage set-up, fly-in) and 600
steps of its play (ship X/Y, lives, `$56`), the demo's end back to the logo, and both set-up runs (`setup2`: the menu, every kind of set-up
input, the title again and a new game with the changed buttons into the weapon select). Pictures (`--shot-flow`): title 100 % at 6,760,
6,900, 7,100, 7,650, set-up 100 % at 1,500 and 2,500 (`setup2` dumps), best of the screenshot's 1-3 step lag.
- **Closed in M15 step 1a (Verified):** the whole first demo now replays (3,531 play steps; `rom-notes.md` "Milestone 15 step 1 results").
  What was seen before: the first demo parted from the original at play step 609 (frame 8,580): the original drew three random numbers the port
  did not, and the RAM dump at 9,000 has one more enemy `$4C` than the port (the others equal); the ship's X and Y stay equal to about step
  3,000. Not explained by the rank's inputs, the script's skip word, the buttons or the auto-fire counter (all equal). The demos of stages 2-6
  fire weapons whose shot routines are not ported (ids 5, 6, 9, 10, 11: shot types 6 in the side view, 7, 9, 10, 15, 16); the port skips those
  demos for now (`GameFlow` `Playable`), and `TitleRunsIntoTheSecondDemo` skips until weapon 6 is ported. Stage 6's demo is not in the
  captures (the runs end in the fifth cycle).
- **The logo's picture (5c, verified):** BG2 (8 x 8 tiles, 64 x 64 map, only the first screen written) holds the logo; BG1 (16 x 16 tiles, `$2105` = `$19`, 64 x 64 map, first screen written) holds a curtain in front of it: tile 2 over rows 1-15 (its colour is the black the white rise later lightens: Hypothesis, the pictures agree), a row of beam tiles (tile 4, palette 3) and the beam's head at map word `$0030` (the four frames of `$01:ECA7`, changed every other step of state 1). Hardware vertical scroll of BG1 is `$1E22` - 1 (as the title's), BG2's is 0; BG1 wraps at 1,024 pixels, BG2 at 512. The curtain slides in (state 1) and falls down the screen (state 3: after 129 steps its map rows leave the screen, the logo stays). The "task interpreter" programs are palette programs (bank 1: `$ECE5` the set-up, `$ED03` row 1, `$ED0C` row 2, `$ECFA` row 0); a program started in a step writes its colours after that step's rotations (the interpreter `$00:8A3D` runs after the state; Verified: the palette equals the CGRAM dumps at all seven dump frames, test `PowerOnLogoPaletteEqualsTheDumps`). The picture (`LogoPicture`, `MenuPicture` with 16 x 16 tiles, both scrolls and wraps) equals Mesen's shot at every dump frame (100 % at the usual 3-step lag; `--shot-flow`).

## 9. The intro story (M6 step 7, 2026-11-17)
ROM read (`$05:8000`-`$05:92D9`: the dispatcher `$05:8000`, its table `$05:801F`, 34 sub-states), then replayed. Capture
`captures/intro-20261117/poweron` (`run.sh`: power-on to 6,700 with `log-flow.lua` `AXELAY_INTRO_ROWS=1`: per step `x` rows (`$0E0A`, `$0E0C`,
`$0E0E`, `$6A`, `$1E04`, `$0E12`) and, when they change, `c` (the shown palette `$7E:2200`), `t` (the fades' target `$7E:2000`), `b` (the sprite
buffer `$1A00-$1BFF`, `$1D80-$1D9F`), `o` (the object slots `$15B8-$1737`); dumps at 700, 960, 1200, 1440, 1800, 2400, 2810, 3000, 3360, 4080,
4700, 4800, 5100, 5760, 5990, 6240, 6480). The intro's frames and sub-states are the same as in the `flow-20261117` run (deterministic).

**Every step** (`$05:8000`): a new press of any button on either pad (`$F4 | $F6`) skips (`$05:82A1`: sound `$78`, then as sub-state `$21`);
else the fade `$05:8064`, then the sub-state. **The fade** (`$0E02`): `$8000` starts a fade in (`$05:80CC`), `$0100` a fade out (`$80C5`); each
step + 4 (in) or - 4 (out); the new low byte scales (`$00:D2A8`: channel x f / 256) half the palette from the target `$7E:2000` into the shown
`$7E:2200`: entries 0-127 when the clock `$D6` is odd, 128-255 when even. At `$8100` the whole target is copied and `$0E02` = 0; a fade out
ends with factor 0 (black) and `$0E02` = 0. `$80D3` waits for `$0E02` = 0, `$80DD` counts `$0E00` down to 0.

| Sub | Routine | Scene | What it does (Verified: ROM and the capture's m/s/x rows) |
|---|---|---|---|
| 0 | `$8311` | locket | set-up (below), fade in |
| 1, 4, 6, 8, `$14`, `$16`, `$1B` | `$80D3` | | wait for the fade |
| 2 | `$80E8` | | sound driver upload `$00:8115` (`$80FC`), one step |
| 3 | `$840D` | locket | `$0E00` from `$140` down; at `$13E` BG2 joins the sub screen (`$212D` = 2); while `$0E00` >= `$40`: colours 32-47 = target x ((`$0E00` - `$40`) xor `$FF`) / 256 (the shine fades in); at 0 fade out |
| 5 | `$8110` | city | waits while the sound driver is busy (`$40` = `$FF`), set-up, fade in, sounds `$6E`, `$63` |
| 7 | `$84F6` | city | `$0E00` from `$200` down (at `$70` fade out): BG2 scroll H = (`$0E00`/2) x `$E0` / 256, V = (`$0E00`/2) x `$A0` / 256 (the picture slides to its place) |
| 9 | `$853D` | city2 | set-up, fade in |
| `$0A` | `$85EC` | city2 | `$0E00` from `$400` down (at `$70` fade out): BG2 H = `$FF` - `$0E00`/4, V = `$108` - `$0E00`/8; while `$0E00` >= `$30`: `$0E04` + 1 mod 24 picks one of six rows (`$01:F75E`: rows 1, 8-12 of the scene's palette item `$04:D0C5`) for colours 16-31: into the shown palette, or the target while a fade runs |
| `$0B` | `$86AA` | planet | set-up, fade in; then `$0C` counts `$C0` steps |
| `$0D` | `$87CB` | planet | sprites; explosions start (`$8FF7`) and run (`$8F4C`); `$0E00` + 1: colours 0-15 = blue (`$04:D2AB`) mixed to red (`$04:D5AD`) by 2 x `$0E00` / 256 (`$00:D36F`); at `$80`: colours 48-63 = 0, `$0E00` = `$C0` |
| `$0E` | `$89A6` | planet | sprites; explosions start while `$0E00` >= `$40`, run; `$0E00` - 1 (192 steps) |
| `$0F` | `$8815` | planet | explosions run; colours 0-15 = dark (`$04:D68D`) mixed to red by (`$FE` - 2 x `$0E00`) / 256; at `$80`: `$0E00` = `$40`, BG2 and sprites on the sub screen (`$212D` = `$12`), the six sparks placed (`$05:8882`, as the continue screen); then `$10` counts `$40` steps |
| `$11` | `$88E1` | planet | sparks run; `$0E06` + 1: colours 48-63 (the ring) fade in (`$0E06` < `$100`), out (`$120`-`$21F`), BG2 H = `$100` at `$220`, in again (`$220`-`$31F`), out (`$340`-`$43F`); BG1 H = `$100`; `$0E00` + 1 mod `$4D`: ring colour row (`$0E00` & `$F8`)/8 of `$04:D6AF` to colours 16-31; a random number below 6 starts that spark. At `$440`: BG1 and sprites main (`$212C` = `$11`), no sub screen, no colour maths; then fade out |
| `$12` | `$89B1` | planet | sparks run while the fade runs |
| `$13` | `$89B5` | hand | set-up (sprites cleared), fade in |
| `$15` | `$8A7F` | hand | `$0E00` + 1: the hand (sprite definitions `$04:EC97` to `$1F`, `$EC9B` to `$2F`, `$EC9F` on) at X `$4000`, Y `$3800`; from `$80` it moves: `$0E04` += 4 x (`$0E00` - `$80`), Y = (`$0E04` + `$7000`) / 2; at `$100` fade out |
| `$17` | `$8AEA` | pilot | set-up: the palette into target and shown palette (no fade) |
| `$18` | `$8BED` | pilot | `$0E00` + 1: to `$100` BG1 H = `$0E00` (the pilot slides in); at `$102` BG2 on the sub screen; colours 48-63 (the text) = target x (`$0E00` & `$FF`) / 256; at `$200` next |
| `$19` | `$8222` | pilot | `$0E00` from `$100` down; at 0 `$05:904C` builds the clouds' mode 7 map in work RAM |
| `$1A` | `$8230` | pilot | fade out |
| `$1C` | `$8C34` | clouds | set-up: mode 7 (`$1E04` = 7), matrix A = D = `$80`, centre (`$80`, `$300`), BG1 H `$40`; `$0E00` = `$180`, `$0E04` = `$C0`, `$0E06` = `$9000`, `$0E08` = `$8000` |
| `$1D` | `$8D0C` | clouds | target 128-143 = `$04:DCFD`; `$0E08` + 2 fades colour rows 0, 1, 8, 9, 12 in (factor its low byte; at `$8100` stops); `$0E00` + 1, BG1 V = -`$0E00`; the script `$9133`; the ship (X `$4000`, `$0E04` - 1, Y `$0E06` -= `$0E04`; frames `$EE23`/`$EE27` by `$D6` & 4); at `$0E04` = 0: `$0E08` = `$100` |
| `$1E` | `$8DAE` | clouds | scroll, script, the ship at rest; `$0E08` - 1: at `$30` sound `$42`, below it the ship's frames `$EE2B`/`$EE2F`/`$EE33` (`$0E10` + 1 mod 12) |
| `$1F` | `$8E1D` | clouds | `$0E08` + 2 into matrix A and D (the clouds recede); scroll, script; the ship flies off (`$0E04` += 4, Y -= `$0E04`; `$EE37`/`$EE3B`) with two columns of beam pieces (`$EE3F`/`$EE43`) below it to Y `$9000`; when Y + `$1000` is negative: `$0E0A` = `$100` |
| `$20` | `$8267` | clouds | `$0E0A` - 4: rows 0, 1, 8, 9, 12 = target x `$0E0A` / 256; matrix + 2, scroll; only the beams (X `$3B80`, frames `$EE53` - (`$0E0A`/16 & `$C`)); below 0 next |
| `$21` | `$82A1` | | sound `$78`; main and sub screen off, brightness 0, sprites cleared, mode 1 (the title) |

- **The script** `$05:9133` (clouds): `$0E0C` + 1; while it reached the next `$13:8B74` entry (step, value): value bit 15: colours 128-143 of the
  shown palette = `$04:DCBD` + 32 x (value & `$F`); else an object in slot (value high byte / `$18`): X `$2000` or `$6000` (by bit 3 of the slot's address
  `$15B8` + the high byte), Y `$E000`, frame `$04:EE0B` + 4 x (value & `$F`). Each step the six slots move Y + `$400` and are drawn, until Y's top nibble is `$C`.
- **Explosions** `$8FF7`/`$8F4C` (planet): `$0E0A` counts 16 steps between starts; a start takes the first free of 16 slots (`$02:AE4F`), X =
  (random & `$1FFF`) + `$3000`, Y = ((random & `$3FFF`) + `$4000`) / 2, count `$80`, and copies target colours 208-223 to shown 224-239. A slot
  counts down: frames `$04:EBAF` + ((n / 2) & `$C`) above `$1F`, then `$EBBF` + .., with colours 224-239 = shown 208-223 x (8 n & `$FF`) / 256.
  Sparks (state 2) as the continue screen (section 7).
- **Sprites** `$05:91E7` draws a definition at an object (X, Y in 1/128 pixels), all pieces 16 x 16 (the hi table's size bits), skipping a piece
  whose dy / 2 + Y high byte + 8 is `$78` or more; the mirrored variants `$02:B661`/`$B6CE`/`$B738` (sparks).
- **The scenes' graphics** (RomTools `IntroScreens`): each set-up's decompress/upload steps (`LoadRoutines`), run one after the other on the
  logo's video memory (the reset clears all of it, `$00:8B9C` -> `$00:8015`); the locket clears words 0-`$2000` and `$5800-$6000` first; the
  pilot's screen list `$01:8288` decompresses `$07:BED2` (RingLz) to `$7F:8000` (Hypothesis for the list's kind 1 format; Verified by the
  result: the clouds' mode 7 pixels equal the dumps); the clouds send `$7F:8000` to the high bytes of words 0-`$3FFF` (`$00:8869`) and the
  map `$7F:C000` built by `$05:904C` to the low bytes (`$00:883A`). Verified: every byte equals the dumps of each scene (`IntroScreensTests`),
  except `$7F:BD00-$BFFF`, sent along by city2's and the pilot's `$4000`-byte uploads: no block writes it (power-on contents); no map uses
  those tiles (the converter checks that every used tile is known).
- **Layers** (PPU words of the set-ups): locket BG1 (map 32 x 32 at 0, tiles `$2000`) with BG2 (64 x 64 at `$1000`, tiles `$4000`) added on
  the sub screen; city BG1 minus half of BG2 (`$2131` = `$C1`); city2 BG1 and BG2; planet BG1 (64 x 64) plus sprites (then BG2) added; hand
  BG1, BG2, sprites; pilot BG1 plus BG2 (the text); clouds mode 7: the main screen has only sprites and the backdrop, the mode 7 layer on the sub
  screen, added and halved to the backdrop and to sprites of palettes 4-7 (`$2131` = `$70`).

**Results (M6 step 7):** `FlowReplayTests.PowerOnRunsTheIntro` replays power-on through the logo and all 5,751 intro steps into the title
exactly, every step: mode, sub-state, `$36`, `$D6`, `$56`, `$0E00`-`$0E10`, `$0E0A`-`$0E0E`, `$1E00`, the scrolls, the shown palette and the
target (all 256 colours) and the whole sprite buffer; three mutations (the fade's halves, the explosions' colour factor, the clouds' objects'
speed) are caught. Pictures (`IntroPicture`, `--shot-flow captures/intro-20261117/poweron/flow.csv <frame>`): 21 of 22 Mesen shots from 720 to
6,480 equal at 100 % (best of lags 1-4; 720 needs 4), 6,000 at 99.5 % (a cloud sprite during the fade: which step's palette the shot shows).
**Verified:** the clouds' matrix leads the scroll by one step on screen (`$05:8E1D` writes `$211B`/`$211E` during the step, the scroll goes
through `$1E22` and the NMI; the dump at 6,480 holds the matrix of step 6,479 and the scroll of 6,478): `IntroView.Mode7Scale` is the matrix
the next picture shows. Not modelled: the sound driver's wait in sub-state 5 (`$40` = `$FF`; it took no step in the capture: Hypothesis that it
never does at power-on) and the sounds (M7).

## 10. The ending (M6 step 8, 2026-11-17)
ROM read (`$04:9589`-`$04:A862`: the dispatcher, its table `$04:959C`, 22 sub-states, the helpers), then replayed. Captures
`captures/ending-20261117` (`run.sh`: from `flow-20261116/flow-state-137517.mss`, stage 6's boss, to the next loop's weapon select;
`log-flow.lua` `AXELAY_ENDING_ROWS=1`: the intro's rows plus per step `e` (`$0E12`-`$0E20`: centre Y, angle, two scales, the matrix A-D;
`$1E3A`, `$1E5A`) and `q` (the objects `$1018`-`$15E7` when they change); `AXELAY_ENDING_LEVEL=n` sets `$1E3A` and `$1E5A` at the ending's
first step): `normal` (as the save state has it, `$1E3A` = 1), `level0` (easy), `level2` (hard), `level3` (beyond hard); dumps in `normal`
(138,800-149,700) and in the level runs (148,700-151,100).

**Every step** (`$04:9589`): the intro's fade (`$05:8064`), then the sub-state. No button skips the ending. The level `$1E3A` picks the branches.

| Sub | Routine | What it does (Verified: ROM and the four captures' s/x/e/c/t/b rows) |
|---|---|---|
| 0 | `$95C8` | set-up "ship" (`$04:9BAA`, 112 frames): mode 7, the main screen sprites, BG1 on the sub screen added and halved (`$2131` = `$70`); shown 128-207 = `$04:E227`, shown 1-48 white; `$1E00` = 0; objects cleared; sounds `$6E`, `$64` |
| 1 | `$95FD` | `$1E00` = 2 x BRIGHTNESS + 7; the planet's two edges (`$04:F207` at Y `$2000`, `$F20B` at `$6000`) slide right from X `$6000` by `$10` a step; colour 0 white; debris (`$0105`); `$0E00` + 1 mod 24 picks target colours 96 + 2 (`$0E00` & `$18`) .. + 15 for shown 128-143. At X `$8800`: main screen off, BG1 and sprites on the sub screen, the sound driver's upload |
| 2 | `$961C` | the ship nears: `$0E00` + 1 to `$200`: angle `$0E14` = 2 (`$0E00` & `$FF`), scales `$0E16` = `$0E18` = `$180` - `$0E00`/4, BG1 H `$40` - `$0E00`/8, V `$0E00`/16 - `$20`, centre (`$70`, `$80`); shown 1-47 = the target whitened by (`$0E00`/2) & `$FF` (`$00:D29C`); debris (`$0104`); the ship's map rows (`$04:A575`); sound `$65` once the sound driver is free (55 steps in: Hypothesis, the same in all four captures) |
| 3 | `$964A` | `$0E00` + 1 to `$100`: angle `$0E00`, scales `$100` - `$0E00`/4; shown 128-207 and colour 0 out of white by `$0E00`; the flame `$F20F` on odd steps; debris (`$0004`) |
| 4 | `$9668` | `$0E04` from `$200` down: scales `$0E04`/8 + `$80`, angle `$200` - `$0E04`/2; fade out at `$80`; at 0 next (the matrix is then the identity) |
| 5 | `$96D4` | set-up "pilot" (17 frames), fade in |
| 6 | `$96DF` | every 8 steps one entry of `$13:8C00` ([map word, tile]: a 16 x 16 character as two map words over two rows; tile bit 15: one word a row) into BG1's map through the video-memory queue; at the end sound `$76`, `$0E00` = `$200` |
| 7 | `$96F6` | `$0E00` down; fade out at `$100`; at 0 a sound upload (`$00:809A`, 28 frames) |
| 8 | `$9714` | set-up "staff" (11 frames): mode 7 again (the ship's picture, the matrix as sub-state 4 left it), BG1 and sprites main; the sprite font; sound `$66` |
| 9 | `$972E` | the staff roll `$04:A0AF` (below); the ship's map rows; debris (`$0202`); the flame `$F387` at the centre; BG1 V = (sine `$01:E129`[`$D6`] - 1 unless 0) >> 6 (the picture shakes) |
| `$0A` | `$9780` | `$0E00` + 1: scales `$80` - (`$0E00`/4 + `$0E00`/8), BG1 H `$20` - 2 `$0E00` (the ship shrinks and goes); `$04:A5CC` map rows. At `$100`: easy: shown 128-159 = `$04:E953`, sub-state `$12`; else fade out, BG1 off the main screen, next |
| `$0B` | `$981E` | debris and flame until the fade ends |
| `$0C` | `$984A` | set-up "earth" (51 frames), fade in; the ship object at (`$2300`, `$A000`), speed (`$A0`, -`$20`) |
| `$0D` | `$9858` | colours 0-31 = `$04:C9D5` x 0; `$0E00` + 1, below `$1C0`: BG2 H = `$0E00`/8, BG1 H = that - `$38`; stars: shown 128-143 and 144-159 from `$04:CAD3` and `$CAF3`, swapped on even steps; the ship (`$04:A4A7`): X speed - 1 a step, the next of 16 frames (`$04:F49B` + 4 n, 8 x 8 pieces, drawn at half Y) every `$2C` steps (from the tenth every 8, Y speed 0); after 16: normal: shown 128-143 = `$04:CAD5`, sub-state `$14`; hard: next |
| `$0E` | `$98EA` | hard: colours 0-31 = `$C9D5` x `$0E00` / 256 over 256 steps; then sprites main, BG1 and BG2 sub, colours 128-143 black |
| `$0F` | `$9921` | hard: every 16 steps BG1's map moves on (`$2107` = `$0E00`/4 + 8: the locket closes over the earth, five maps; the user identified the picture 2026-11-19); at `$50` the text (tile codes `$01:F319`: 13 at (`$2800`, `$C400`), 20 at (`$1C00`, `$D000`); beyond hard also 13 + 13 from `$01:F33A` at X `$4A00`, Y `$1000` and `$1C00`) |
| `$10` | `$9A0B` | hard: shown 128-143 = `$CAD5` x `$0E00` / 256 for 256 steps; `$300` steps in all |
| `$11` | `$9A41` | `$1E3A` = 2: the hand-over (22 frames); beyond hard (3): nothing, for good (the game's real end) |
| `$12` | `$9A7C` | easy: "CHALLENGE NORMAL MODE." (`$01:F368`, ASCII through `$04:A2C7`, palette 1) shown while `$D6` & `$10`; debris and flame; at `$200` fade out |
| `$13` | `$9AF3` | easy: debris and flame; at the fade's end the hand-over |
| `$14` | `$9B1F` | normal: "CHALLENGE HARD MODE" (tile codes `$01:F354`) blinks the same way; at `$200` target colours 0-31 black, fade out |
| `$15` | `$9B82` | normal: at the fade's end the hand-over |

- **The hand-over** `$04:9A4A`: `$0320`-`$0371` cleared (weapons: the next loop chooses anew), the curves and play's graphics reloaded (`$00:ACD1`,
  `$00:DB7A`), `$1E5A` (LEVEL) = LEVEL + 1 unless that is 3, `$1E3A` = LEVEL + 1 (3 after a loop at hard: beyond hard, `$0378` = `$FFFF`), stage 1,
  mode 4 from sub-state 0. Score, hi score, lives and continues stay. **Verified** (e rows after the hand-over in the three runs that hand over).
- **The mode 7 matrix** `$04:A79D`: for each of A, B, C, D (scale `$0E16` for A, B, `$0E18` for C, D): the value `$13:88F4`[((`$0E14` & `$FF`) x 2 +
  `$13:88EC`[k]) & `$1FF`] (a sine-like table) times the scale / `$8000`, reckoned as `$04:A7EF` does with two 16 / 8-bit hardware divisions
  (`$8000` / scale, then value / 2 by that, each divisor brought under 256 by shifting both numbers; a zero divisor gives `$FFFF`), negated when
  (`$0E14` + `$13:88E4`[k]) & `$1FF` >= `$100`. The NMI (`$00:9450`) writes `$0E1A`-`$0E20` and the centre `$0E10`, `$0E12` to the registers.
  Before sub-state 2 the matrix is 0 (the picture is one point of the map) and the centre is what the last stage left. **Verified** (e rows).
- **Debris** `$04:9E93` (28 objects at `$1018`): a free one starts with chance 1/8: a random a; speed n x `$01:E529`[a + `$80`] and
  n x 2 `$E529`[(a + `$80` ^ `$80`) + `$40`] / 2 (n: the argument's low nibble); place X = `$E129`[a] x 128 + `$0C00`, Y = 2 `$E129`[(a ^ `$80`) + `$40`]
  x 64 + `$5000`; kind = the argument's high byte & 3. It moves from the next step and counts up: kind 0 to `$28` (frames `$04:F34F` + (n / 2 & `$1C`)),
  2 to `$50` (`$F473` + (n / 4 & `$1C`)), 1 and 3 to `$20` (`$F33F` + (n / 2 & `$C`)), 8 x 8 pieces (`$05:9260`).
- **The staff roll** `$04:A0AF` (`$0E04` steps): 32 letter objects (`$12B8`, two rows of 16 at Y `$4000` and `$5000`, X `$3C00` + `$400` k) drawn as
  8 x 8 sprites (`$04:A0E2`); per page of `$1A:F993` (16 pages of two 16-character lines): line 1 then line 2, a character every 4 steps (`$04:A2C7`
  maps ASCII to the font; palette 1, then 0); the colours come out of white (`$04:E953`, `$E973`, + 4 a step), held `$90` steps, fade to black,
  the letters cleared, the colours back.
- **The ship's map rows** (`$04:A575`, `$04:A5CC`): mode 7 map bytes rewritten through the video-memory queue from the ship scene's blocks, two
  variants each by `$D6`'s lowest bit. The pack keeps the four variants (`shipPatches`).
- **Graphics** (RomTools `EndingScreens`; `EndingScreensTests`: every byte the replay writes equals the dumps, except the logic's text and map rows):
  ship: `$07:A37D` (sprites), `$0A:8AA3` and `$09:D795` (blocks), the map built by `$05:9089` (8 x 8 blocks of 4 x 4 tiles at the map's top left),
  the pixels from the screen list `$01:8292` (RingLz `$07:8000`); pilot `$0A:AB9D`, `$1C:DA16`, `$09:FA6B`; staff `$0E:A206` (the font); earth
  `$0A:8AD4`, `$0A:8000`, `$08:C808`, `$08:E2B2`, `$09:8000`, `$07:9F40`, `$09:E6D7` and five BG1 maps by `$04:A502`. The earth's BG1 rows 28-31
  hold stale words (the ship's map bytes); two of their tiles no replayed load wrote (Hypothesis: blank; drawn as tile 0).

**Results (M6 step 8):** `FlowReplayTests.StageSixClearRunsTheEnding` replays stage 6's clear, the whole ending and the hand-over exactly at all
four levels, every step: mode, sub-state, `$36`, `$D6`, `$56`, `$0E00`-`$0E10`, `$1E00`, the scrolls, `$0E0A`, `$0E12`-`$0E20`, `$1E3A`, `$1E5A`, the
shown palette and the target (all 256 colours) and the sprite buffer. Four mutations (the matrix's doubling, the staff roll's hold, the earth
ship's frame rate, a debris kind's life) are caught. Not modelled: the sounds (M7); the colours the last stage leaves (shown 49-127 and 208-255,
target 208-255: written by the stage's palette programs in the NMI during the set-up step) start black in the port (Hypothesis: the ending
never shows them; the replay sets them from the capture).
**Pictures (M6 step 8c):** `IntroPicture` draws the ending too (`Paint(EndingView)`: the full mode 7 matrix and centre, the earth's five BG1
maps, the pilot's text written into BG1, the ship's light rows into the mode 7 map); `--shot-flow captures/ending-20261117/<run>/flow.csv <frame>`
starts at stage 6's clear like the replay. All 25 shots of `normal` (138,878-149,981) and the 20 ending shots of `level0`, `level2`, `level3` equal
Mesen's at 100 % (best of lags 1-4: the debris and the fades show a step or more later in the shots, as in the intro). The pilot's sheet needs
the text's tiles (the converter keeps them: `minTiles`).

## 11. The difficulty levels (M6 step 9, 2026-11-17)
**Where the level is set:** the set-up screen's LEVEL line is `$1E5A` (0 easy, 1 normal, 2 hard); its exit sets the continues to 7 - 2 x LEVEL
(`$00:D878`); a new game copies LEVEL into the level `$1E3A` (`$00:DB36`, store `$DB41`); a demo takes it from its header (`$00:A183`); the
ending's hand-over sets `$1E3A` = LEVEL + 1 (`$04:9A6B`, so 3, "beyond hard", only after a hard loop). Each stage start makes the script's skip
word `$0378` = (`$1E3A` + 1) x `$4000` - 1 (`$00:DC1C`/`$DC28`): `$3FFF` easy, `$7FFF` normal, `$BFFF` hard, `$FFFF` beyond hard; the script
reader `$02:BEA1` skips records whose trigger word is at or above it. **Verified** (the level runs below: `S` rows and `e` rows).

**Every reader of `$1E3A` in the ROM** (all absolute and long loads, stores, compares and index loads of `$1E3A`, and of `$0378` and `$1E5A`,
found by a byte search of the ROM, each read in the listing; `$0C:B42E` is data) and the port's branch for it. **Verified** (ROM; the level
replays below run each of them that the captures reach):

| ROM | What it does | Port |
|---|---|---|
| `$00:C302` | the ship slowed while the final boss's arm holds it: half, a quarter, an eighth | `Ship.SpeedSetting` |
| `$02:81A2` | stage 4's `$8E`-group timer `$90` = level x 8 + 4 rounds | `Stage4Types` (rounds) |
| `$02:B7B2` | hit points: easy -1/4, normal, hard +1/4, beyond hard +1/2 | `EnemySystem.ScaleHitPoints` |
| `$02:B84F` | the rank's sum: 48 x level | `Rank.Step` |
| `$02:C32C` | enemy fire by level (`$02:C327`) | `EnemySystem` fire |
| `$02:C8F5` | stage 3 boss: fire mask `$0F` at hard and up, else `$1F` | `Stage3Boss` |
| `$02:D332` | stage 3 late types: fire mask table by level | `Stage3LateTypes.FireMask` |
| `$02:EB33`, `$02:F196`, `$02:FCBA` | stage 6 types: fire every 16 or 8 steps; table index + level x 16; speed x 1.5 or x 2.5 at hard and up | `Stage6Types` |
| `$03:85D6`, `$03:8EBD` | stage 4: ring steps by level; timer `$64` - level x `$20` | `Stage4Types` |
| `$03:9761` | stage 5: parts level + 4 | `Stage5Types` |
| `$03:AA9C` | stage 3 boss: speed x 3 (easy) or x 4 | `Stage3Boss` |
| `$03:B28C` | mid-boss spread table by level | `EnemySystem` (`midBossSpread`) |
| `$03:BAAC`, `$03:EA59`, `$05:E147`, `$05:E40C`, `$05:E8DB` | stage 1 types: timers, sweep, pods 2 or 4, fire masks, ring steps | `Stage1Types` |
| `$03:D1A0`, `$03:D1C5`, `$03:D364`, `$03:FCE8`, `$03:FDD0` | stage 6 types: delays, turn rates, wave tables, fire | `Stage6Types` |
| `$03:DDB3`, `$03:E187` | final boss: level + 1 shots; fire mask by level | `FinalBoss` |
| `$03:E687` | mid-boss missiles 2 x (level + 1) | `MidBoss` |
| `$04:88DF`, `$04:8C7D`, `$04:8D00`, `$04:8E60`, `$04:9052` | stage 6 boss: fire mask; the drones' idle/fire/home/lunge by level; probes 3 - level | `Stage6Boss` |
| `$05:ABE4`-`$AC0E` | stage 6 machine: turrets added at normal and up, more at hard and up | `Stage6Types` (`MakeTurret`) |
| `$05:B568` | stage 6: a value x 2, x 3 or x 4 by level | `Stage6Types` |
| `$05:C59C` | stage 5 boss: nothing at easy | `Stage5Boss` |
| `$05:D3F3`, `$05:D3FF` | stage 4 boss: swimmers at beats `$80` (hard and up) and `$90` (normal and up) | `Stage4Boss` |
| `$04:97B6`-`$9A6B` | the ending's branches and hand-over (section 10) | `EndingScreen` |
| `$00:8C85`, `$00:8D03`, `$00:DA28` (`$1E5A`) | the set-up screen's LEVEL line | `SetupScreen` |

No reader was missing in the port. The pre-check of the scripts (the level flags of the records, step 9 in `milestone-6.md`) found no enemy
type placed only at hard or beyond hard; the records only hard adds are checked by the level replays.

**Practice aids:** the port's `--level <0-3>` (`GameFlow.SetPracticeLevel`: LEVEL and the continues as the set-up screen sets them, HARD for 3,
and every new game at that level); Mesen `tools/mesen/start-level.lua` (Select on the title steps the level; beyond hard writes `$1E3A` = 3
during the weapon select as the hand-over does).

**Captures** `captures/level-20261117/` (`run-flow.sh`, then `run-all.sh`): from the title state `flow-20261116/skip`, the set-up screen's LEVEL
line set with Left (easy) or Right (hard), then a new game; beyond hard is the hard run with `$1E3A` = 3 written during the weapon select
(`log-flow.lua` `AXELAY_LEVEL_SET`), as the hand-over leaves it. Each saves `flow-state-3180.mss` at stage 1's start (mode 5;
`S` row: `$1E3A`/`$1E5A` = 0/0, 2/2, 3/2), from which `log-stage.lua` (`AXELAY_START_STATE`, bot input, lives held at 3) plays all six stages
in segments of 2,500 frames.
