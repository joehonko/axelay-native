# Milestone 6: game flow and screens (plan approved 2026-11-16)
### Next session starts here
**Milestone 6 is done (2026-11-19). Next: Milestone 7 (audio), new session on Opus 5.5.** Start from `handover-notes.md` "Carried into
Milestone 7" (what Core already emits as sound commands, the flow screens' sounds still to add, the sound-driver waits, the spc-render
prototype, the sound capture, decision 0004 to decide, open items), research first, then plan mode once for `docs/milestone-7.md`.
Step 10 (below) closed M6: results in `rom-notes.md` ("Milestone 6 results"), roadmap, glossary, CLAUDE.md status, the handover notes.

## Step 10 done (2026-11-19): the wrap-up
**User check (2026-11-19):** the user played from power-on (logo, intro, title, set-up) through all six stages to the ending beside Mesen,
then a second run set to hard through the menu: the game matches. The first run's "CHALLENGE HARD MODE" ending was right: it was started with
`--lives inf` alone, so at normal; the hard ending (the locket closing over the earth) was checked against the capture (`--shot-flow` at
150,500: equal), and `flow-findings.md` now names that picture. One item left open (Hypothesis, in the handover): a small white-over-red line
pair after stage 6's machine block `$24`, moving with the scenery, not in the capture's run. Techniques docs (10a, 10b): endless vertical space
with a wrapping camera (2D doc), top-view ground maps from blocks and the wrapping boss arena (pseudo-3D doc); the starfield was already there.
Tests: 461 (Core 358, RomTools 86, Assets 5, Convert 12), all passing in `sac1384`, none skipped; next free build folder `sac1385`.

## Context
M5 is done (all six stages replay exactly). M6 makes the game run from power-on to the ending: title, options, weapon select, stage intros and transitions, continue and game over, the ending. Today `StageSession` has stand-ins (still picture on game over, 120 steps after a clear, a new game after stage 6).

Research so far (ROM read): the logic step dispatches on mode `$32` through the table at `$00:9E1B` (16 entries, 0..F):
0 `$9E3D`, 1 `$9E91`, 2 `$9F72`, 3 `$9F76` (weapon select), 4 `$9FE1` (weapon select after a clear), 5 `$A146` (stage init and fly-in), 6 `$A2A6` (play), 7 `$A375` (continue / game over, already read in `enemy-findings.md` s.14), 8-A `$A947-$A949` (stubs), B `$A987` (stage clear), C `$A9C7` (ending), D `$A9CB`, E `$AB46`, F `$9C5C`.
Modes 0-2 are probably boot and title (not yet read). Captures: ending from stage 6 `stage-state-57` (mode `$0C` from 138,325), continue and game over in `captures/death-20261024/`, and a power-on-to-stage-1 run in `captures/sound-20261011/` (sound only). No title/menu capture with state.

## Model
Whole M6 on **Opus 5.5**: the title, the intro and the ending (mode 7 staff roll) are new routines to read (roadmap rule). Sonnet 5.5 is not enough for this; I recommend switching the session model before step 1.

## Step 1 done (2026-11-16): the mode map
`docs/flow-findings.md` (the screens, their sub-states, timings, graphics, inputs and exits), captures in
`captures/flow-20261116/` (`tools/mesen/log-flow.lua`, all runs in its `run-all.sh`), rows in `rom-notes.md`
("Game flow (M6 research)"). What it changed in the plan:
- **Two screens the plan did not list:** the Konami logo (mode 0) and a long **intro story** (mode 2, bank 5,
  34 sub-states, about 99 s, seven scenes with text) between the logo and the title; Start skips each. The intro gets its
  own step (new step 6).
- **The demo:** the title times out after 1,024 steps into one of six demos (mode `$0D`: recorded input decompressed to
  `$7F:7000`, one stage each, 3,552 steps of play), then back to the logo. In step 5.
- **Game over** (the countdown running out) restarts at the Konami logo, not the title.
- **"Stage intros"** are not a screen: mode 5 only sets up (no picture), and the fly-in is part of play (already ported).
  The transitions are the weapon select's fades (step 4); old step 6 is replaced by the intro story.
- **After the ending** the game goes on to the weapon select of a second, harder loop ("CHALLENGE HARD MODE"; step 7).

## Step 2 done (2026-11-16): the menu screens' art in the pack
`screens/<name>/screen.json` for `title`, `setup`, `weapon`, `continue` (layers as their set-up leaves them, palettes
`palettes/screen-<name>.json`, sheets `chr/<name>-bg.png` and `-obj.png`, the font = `chr/hud.png`) and `texts.json` (the menu text
records and the tables that choose among them: the title's menu, the set-up's lines, values and button pictures, the continue
screen's texts); `docs/pack-format.md` rows. Code: `Axelay.RomTools` `MenuScreens` and `MenuText`, `BasePackConverter.Screens.cs`,
validator checks, `Axelay.PackView` `MenuScreenPreview` (`--menu`). Research and dumps: `docs/flow-findings.md` section 5
(`log-flow.lua` `AXELAY_DUMP_AT`, `captures/flow-20261116/dumps`), rows in `rom-notes.md`. Verified: every map entry and used tile
equal the dumps (`MenuScreensTests`) except what the screens' logic draws. Left for later steps (each named in screen.json's notes):
- the logic's parts: digits (credit, scores, countdown), the weapon select's panel highlights, weapon name, stage number and its
  sprites, the title's fly-in and its sprites (the logo's gold texture is sprites), the continue ring's sprites (steps 4 and 5);
- palettes that change: weapon select colours 119/120, the continue screen's fade (at the countdown most colours `$0421` above the
  target, row 1 different), the title's rows 2 and 9 in the fly-in (Hypothesis until steps 4/5 read them);
- the weapon select after a stage clear keeps the stage's colours 208-255 (the pack has the new game's: the title's) (Hypothesis);
- `$1F:FE9C`/`$1F:FEC6` (cursor variants of the title menu, a stage select): their readers are not read (Hypothesis).

## Step 3 done (2026-11-16): the flow state machine
`Axelay.Core/Flow/GameFlow` (modes, sub-states, timers, input; `FlowMode`, `FlowSettings`, `FlowState`, `StageStart`), `StageCarry`
moved into Core, `GameProgress` split (`EndRun`, `TakeContinue`, `NextStage`, `NextLoop`, `StartingContinues`). `log-flow.lua` has
per-step `s` rows; `clear1` and `gameover` were run again with them. `FlowReplayTests`: `clear1`, `gameover` and the death capture's
continue exact step for step, six mutation checks caught (`flow-findings.md` section 6, rows in `rom-notes.md`). The game window
runs through the flow (`StageSession` makes each stage's run for it; F5 = a new game through the weapon select; `--boss` starts in
play): the screens between the stages are black stand-ins with the screen's name in the window title. Found: each weapon slot is
confirmed in turn (fire, second fire or Start), Y/X go back; the "ignored" presses of `start` were the first two confirms.
Left for step 4: the weapon select's cursor (Left/Right: the options per slot and the weapon each gives, `$05:9C66`, `$94`/`$92`,
table `$9E26`) and what the confirm writes (`$0330` + 2 x slot, `$033A`), so the loadout comes from the choice (now the run keeps
its loadout; a new game's and a continue's are the default).

## Step 4 done (2026-11-16): the weapon select, continue and game over screens
`docs/flow-findings.md` section 7, rows in `rom-notes.md`. Commits 4a (the selection's tables in the pack, `selection.json`), 4b (the rules in
Core: `WeaponSelectScreen`, the chosen loadout into `StageStart.Loadout`), 4c (the native drawing: `MenuPicture`, the window HDMA and the
slot band, `--shot-weapon`), 4d (the continue and game over screens: `ContinueScreen`, white fades, scores, digits, ring colours, sparks,
`--shot-continue`; the stage's white fade in 7/3 as a cover over the stage picture). Picture checks: 100 % at 1,500 (dump shot), 17,280
(`clear1`), 17,520, 17,585, 17,760, 18,000 (`gameover`), best of three. The sprite buffers equal the dumps at 1,500 and 17,700 (the flow
captures have no per-step sprite rows, so `AXELAY_OAM_SWEEP` cannot run on them). The flow replays stay exact. Closed: "objects start empty at
the stage switch" (Verified, mode 5's set-up clears them). Left (Hypothesis): the game over without continues has no capture; which routine
loads the weapon select's HDMA list; `$0E12` (the pulse key) is not cleared by the screen. The user checked the screens against Mesen: they match; the transitions were too fast (the original's long steps, now held:
`GameFlow.StepFrames`) and one frame of white flashed at the game over's fade (fixed); after a second continue the first frame of the continue screen showed the earlier countdown's ring (fixed: `ContinueScreen.Hide` at 7/2). `AXELAY_RECORD=<folder>` saves the window each frame.

## Step 5 (2026-11-17): the logo, title, set-up screen and demo (5a, 5b and 5c done)
`docs/flow-findings.md` section 8, rows in `rom-notes.md`, captures `captures/flow-20261117/` (`run-all.sh`, `run-demos.sh`; `log-flow.lua` s rows
with the step-5 fields). 5a (Core: `GameOptions`, `SetupScreen`, `TitleScreen`, `LogoScreen`, `DemoRecording`/`DemoPlayer`, `GameFlow` modes 0, 1,
`$0A`, `$0D`, `$0E` and the demo's play; LEVEL's script skip word in `StageRun`; pack `screens/demo/demos.json`, `screens/title/flyin.json`;
`FlowTitleReplayTests`), 5b (`TitlePicture`, `SetupPicture`, PUSH START in the HUD, `--shot-flow`, the forced blank of the long set-up steps, the
window starts at the Konami logo). Exact: the logo's logic, the title, the set-up screen, the first demo to play step 600, the demo's end.
Pictures 100 % (title, set-up, and 5c: the logo at all seven dump frames; Core `LogoLoad`, `LogoPicture`, `MenuPicture` with 16 x 16 tiles and both scrolls). Open: the first demo's divergence at play step 609 (Hypothesis), the
remaining weapons (a stopgap skips the demos of stages 2-6). Techniques doc: the logo reveal through its palette, the glint, the beam wipe, attract-mode demos.

## Step 6 done (2026-11-17): the unlockable weapons
Routines read and ported for both views (`ship-findings.md` section 10, rows in `rom-notes.md`): `Player/WeaponsUnlockable.cs` (fire routines),
`Objects/PlayerObjectsWeapons.cs` (kinds `$0A`, `$0B`, `$0E`, `$10`, `$13`, `$14`), new sprite routines in `SpriteList` (`$02:B314`, `$B515/B519`,
`$B22E/B232`), the wind laser's bank-`$13` data in `tables.json` (`windLaser`) and its pieces as `$13:xxxx` in `frames.json`. What the view
changes: the wind laser is a beam on a path table in the side view and a plain second shot in the top view; the explosion bomb drops one bomb
(side) or throws two sideways (top); the cluster bombs and orbs differ in speeds, halving and sprite routines; the needles aim at halved
coordinates in the top view and at a different fixed point when no enemy is left. Only weapon 8 (offered by no screen) has no routine.
Captures (headless, no user needed): `captures/weapons-20261117/run-all.sh` (log-stage.lua `AXELAY_LOADOUT` writes the loadout when the stage
loads its weapons, `AXELAY_WEAPON_TEST` pulses fire; s2a/s2b/s2c stage 2, s3a/s3b/s3c stage 3). `WeaponReplayTests`: every step of all six,
0 mismatches, four mutations caught; picture check in section 10. The demos' stopgap is gone (`FlowReplayTests.TitleRunsIntoTheSecondDemo`:
4,000 play steps; the flow replays build stages 1-2 only, so demos 3-6 are checked by playing). For the user's check, `tools/mesen/start-stage.lua`
starts Mesen's game at a later stage (Select on the title) like the port's `--stage n`; the weapon select there offers what that stage has
unlocked (stage 6: all; the wind laser only from stage 6, a side view, so in the first loop it never meets a top view).
**User check (2026-11-17):** the user fired each weapon in a side-view and a top-view stage against Mesen: they match. Step 6 is finished.

## Step 7 done (2026-11-17): the intro story
Research, results and the sub-state table in `flow-findings.md` section 9, rows in `rom-notes.md`, capture `captures/intro-20261117/poweron`
(`run.sh`; `log-flow.lua` `AXELAY_INTRO_ROWS=1`). 7a: RomTools `IntroScreens` (each scene's set-up replayed on the logo's video memory, the
clouds' mode 7 map built as `$05:904C` does; `IntroScreensTests` equal to the dumps), the pack's `screens/intro-<scene>/screen.json` and
`screens/intro/intro.json`. 7b: Core `IntroScreen` (all 34 sub-states; `DefinitionSprites`), `GameFlow` runs it (the stand-in is gone; any
new press skips), `FlowReplayTests.PowerOnRunsTheIntro` exact on all 5,751 steps, three mutations caught. 7c: Game `IntroPicture` (main and
sub screens, colour maths, mode 7), the window and `--shot-flow captures/intro-20261117/poweron/flow.csv <frame>`; pictures 100 % at 21 of 22
shots (6,000: 99.5 %). Found: the clouds' zoom leads their scroll by one step on screen (Verified, dump at 6,480). Techniques doc: "Story
cut-scenes from stills". **User check (2026-11-17):** the user watched the intro beside Mesen: it matches. Step 7 is finished.

## Step 8 done (2026-11-17): the ending
Research and results in `flow-findings.md` section 10, rows in `rom-notes.md`, captures `captures/ending-20261117` (`run.sh`: normal, easy,
hard, beyond hard via `log-flow.lua` `AXELAY_ENDING_ROWS=1` and `AXELAY_ENDING_LEVEL`). 8a: RomTools `EndingScreens` (four set-ups replayed,
the ship's mode 7 map by `$05:9089`, the earth's five BG1 maps by `$04:A502`, the ship's light rows), pack `screens/ending-<scene>` and
`screens/ending/ending.json`, `EndingScreensTests` equal to the dumps. 8b: Core `EndingScreen` (22 sub-states; the mode 7 matrix `$04:A79D`
with the original's two hardware divisions; debris; the staff roll; the level branches), `GameFlow` runs it after stage 6 and hands over:
LEVEL + 1 (up to 2), the level `$1E3A` = LEVEL + 1 (3 = beyond hard, whose ending stays for good), weapons chosen anew; four mutations caught.
8c: `IntroPicture` draws the ending (full matrix and centre, text and map writes), `--shot-flow` takes the ending captures; 100 % at all 45
ending shots (best of lags 1-4); the pilot's sheet keeps the text's tiles. Practice aid `--ending [0-3]` (and `--shot-ending <steps>
<out.png>`), `GameFlow.StartAtEnding`. Techniques doc: "Ending sequence: the hero craft as one affine picture".
**User check:** asked 2026-11-17 (the four Mesen save states `captures/ending-20261117/state-level<n>/flow-state-138880.mss` against
`--ending <n>`): **the user compared them: it matches.** Step 8 is finished.

## Step 9 done (2026-11-18): the difficulty levels
Every reader of the level `$1E3A` listed against the port, none missing (`flow-findings.md` section 11); practice aids `--level <0-3>` and
`tools/mesen/start-level.lua`; captures `captures/level-20261117/<easy|hard|beyond>` (all six stages to stage 6's clear). Replays: stage 1
at all three levels (`easy1`/`hard1`/`beyond1` in the stage 1 replays) and `LevelReplayTests` stages 2-6 at easy, hard and beyond hard,
15 of 15 exact. Fixes (rows in `rom-notes.md` "Difficulty levels"): `$4C`'s ring of 17, `$94` after an aimed shot at hard and beyond, the
worms' block 1 under `$DE`'s parts list, `$BA` seeded from the `a` rows (9d-9e); stage 6's hull pieces leave `$94` for the diver `$CF`
(`$04:B84C`, `$03:EB73`; 9f, Verified by a Mesen watch). Hypotheses, followed from the captures in the replays only: the load waits, the
bosses' art waits (`$BA` state 3, `$41`'s second load: the decompression's time, 9g) and the dump at a segment's first frame (9h).
**User check (2026-11-18):** the user played at hard and at beyond hard against Mesen: they match. Step 9 is finished.


## Steps (one session each, one commit per sub-step; "Next session starts here" updated at each end)
Firmed up after step 1. Old steps 2-8 kept their order; 6 is now the intro story. Added 2026-11-17 (user decision): a new step 6 for the
unlockable weapons (M3 ported only the starting ones; step 4 made the others selectable, and firing one throws "shot type n is not
ported"); the intro, the ending and the wrap-up moved to 7-9. Added 2026-11-17 after step 8 (user decision): a new step 9 to check the
difficulty levels (every stage capture so far is at normal); the wrap-up moved to 10.
1. **Research: the mode map.** Read modes 0-2, 3/4, 5, B, C, D, E, F and `$00:A824` in the ROM; log mode `$32` and sub-state per frame from a reset to stage 1 (new `tools/mesen/log-flow.lua`, based on `log-stage.lua`/`log-sound.lua`) and with Start/Left/Right/A presses to open the menus. Write `docs/flow-findings.md` and Verified/Hypothesis rows in `rom-notes.md`. Output: a table of screens, their graphics sources (compressed blocks, palettes), inputs and exits. Then `docs/milestone-6.md` with the steps below firmed up.
2. **Converter and pack:** screen art for the menus first (title, set-up, weapon select, continue: the blocks in `flow-findings.md` section 3, their tilemaps, palettes and the menu font) into the base pack (`Axelay.RomTools` + `Axelay.Convert`, `docs/pack-format.md`), validator, PackView sheets. The logo, intro and ending blocks follow in steps 5-7 (each step adds its own, the same way), so this step stays one session.
3. **Flow state machine in Core:** `GameFlow` (deterministic, framework-free) with the mode table of `flow-findings.md` section 1: modes, sub-states, input and timers; replaces the stand-ins in `Axelay.Game/StageSession`. Reuse `GameProgress`, `StageRun`, `StageMode`. Replay the `clear1` run (stage clear `$0B` -> mode 4 from 0 -> 5 -> 6), the `gameover` run (mode 7 to the countdown's end and mode 0) and the death capture's continue, step for step (mode, sub-state, `$1E60`/`$1E62`, countdown). `log-flow.lua` rows are the reference; add per-step rows there if a replay needs more state (fade level, timers).
4. **Weapon select, continue and game over screens:** frame view + renderer (reuse `HudLayer`, `StageRenderer` patterns; sprite sweep on each screen); the selection rules (`$05:9856`/`$9865`, presses ignored in `start`), the fades into the stage. Closes the open item "objects start empty at the stage switch".
5. **Konami logo, title, set-up screen and the demo:** from power-on; the title's 1,024-step timeout, the menu, CREDIT, the set-up screen's lines and what they change (LEVEL, TRIGGER SPEED, button assignment, SOUND, BRIGHTNESS); the six demos (input blocks at `$7F:7000`: format, stages) replayed against `poweron`.
6. **The unlockable weapons:** every shot type the weapon select can give that `Axelay.Core/Player/Weapons.cs` does not port yet (today only
   types 1, 3, 4 and 8, stage 1's loadout; the rest throw `NotSupportedException`). Read which weapon each choice gives (`selection.json`, step 4's
   tables) and each missing type's routine in the player-object code, port it as idiomatic C# like M3's weapons (shots, their sprites and
   collisions, power-ups if any), and draw its shots from the pack (converter frames if any are missing). Verify with a short Mesen capture per
   weapon firing (`log-ship.lua`, a save state with that weapon equipped; the user records them with step-by-step instructions) replayed shot for
   shot as `PlayerObjectReplayTests` does, plus a picture check. **Weapons behave differently in the top-view (bending, "3D") stages and the
   side-view stages (user note 2026-11-17):** read and port both variants of each weapon (paths, sprites, hit rules, anything the stage's view
   changes), check how the existing four types already branch on the view, and capture each weapon once in each view. Exit: no shot type left
   that throws in either view; the user fires each weapon in both kinds of stage against Mesen.
7. **The intro story** (mode 2, bank 5, 34 sub-states): its scenes, text, scrolls and fades, against `poweron`'s shots; Start skips. Techniques doc if a scene uses an effect it lacks.
8. **The ending (mode `$0C`, BG mode 7, staff roll):** replay against the `ending` run (from stage 6's state 54, also `stage-state-57`); native render of the mode 7 picture (check the techniques doc `docs/Pseudo-3D Shmup Rendering Techniques.md` for an entry; add a general recipe if this effect is new); the hand-over into the second loop (hard mode: what changes).
9. **The difficulty levels (easy, hard, and beyond hard from the second loop):** the port already carries the level (`$1E3A`, about two dozen
   Core files branch on it: placement records skipped or added by level flag, enemy fire chances, spread counts, turn rates, the arm's hold, ...),
   but every stage capture of M4/M5 was made at normal, so those branches were ported from reading the code and never replayed (open since
   stage 4: "other difficulties"). First list every place the original reads the level (grep the findings docs and the ROM's readers of
   `$1E3A`/`$0378`) against the port's branches, and port any that are missing. Pre-check (2026-11-17, the pack's `script.json` level flags): no stage places an enemy type at hard or beyond hard that it does not also place at normal (records with flag 2 or 3 per stage: 44, 26, 20, 5, 23, 39; no level-marked commands); 38 of them use an argument never seen at normal, mostly positions, a few possibly modes (stage 1 `$8D` with bit 15, `$60`; stage 3 `$38`, `$52`; stage 5 `$9E`, `$50`, `$A9`): check those branches first. Then capture each stage at easy and at hard (and beyond hard
   required, user note 2026-11-17: beyond hard is the level a hard clear unlocks; reached in the original only through a hard clear, so set the level the way the ending's hand-over sets it): headless where possible (the stage save states with the level byte set the way the set-up screen sets it, a bot or the existing
   recorded inputs with `hold-lives.lua`; check that the level reaches the stage the same way as through the set-up screen), and replay them as
   the stage replays do (`StageRunReplayTests`-style, records, palette, HUD, rank). Add a practice aid to start a game at any level, beyond hard included (a port option like `--stage`, and a Mesen script like `start-stage.lua`), so the user can play it without clearing hard first. Fix mismatches; after 2-3 failed tries on one, record a
   Hypothesis. Exit: every stage replays at easy, hard and beyond hard to its clear, or the gaps are listed as Hypotheses; the user plays a stage or two on hard and on beyond hard
   against Mesen.
10. **Wrap-up:** play-through from power-on to the ending (every weapon available) by the user against Mesen, results in `rom-notes.md`, roadmap, glossary, CLAUDE.md status, "Carried into Milestone 7" in `handover-notes.md`.

Rule kept: after 2-3 failed tries on a mismatch, record the Hypothesis and report instead of a long hunt.

## Verification
- Replay tests (new, skip without captures) per screen against the Mesen logs; mutation checks as in earlier milestones.
- `dotnet test -c Release`, built into a fresh `sac<n>` folder (next 1285); current count 384 must stay green.
- Picture checks with `tools/analysis/shot-compare.cs`, sprite sweep on each screen with sprites.
- User plays from power-on to the ending and compares with Mesen (exit check of M6).

## Critical files
`src/Axelay.Game/StageSession.cs` (stand-ins to replace), `src/Axelay.Core/Stage/GameProgress.cs`, `StageRun.cs`, `src/Axelay.RomTools` and `src/Axelay.Convert` (new screen data), `docs/milestone-6.md` (new), `docs/handover-notes.md`.
