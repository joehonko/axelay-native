# Milestone 7: audio (plan approved 2026-11-19)
### Next session starts here
**Milestone 7 is done (2026-11-20).** Step 5: the user listened beside Mesen2 from power-on to the ending and heard no difference; the
latency in their session (144 Hz screen) was 49.9 ms median, 66.6 ms p95, none dropped (`sound-findings.md` section 8). Results at the
end of `rom-notes.md` ("Milestone 7 results"). **Next: Milestone 8** (polish and new things), planning first, on Sonnet 5.5; start from
`handover-notes.md` "Carried into Milestone 8". Tests: see the CLAUDE.md status.

**The user's listening check as given in step 5 (kept for a later recheck):**
1. Open Mesen2 (`Mesen\Mesen.exe` in the project folder) and load `Mesen\Axelay (USA).sfc`; leave it on the Konami logo.
2. In PowerShell in the project folder start the port: `dotnet src\Axelay.Game\bin\sac1397\Axelay.Game.dll` (it starts at the Konami
   logo like the console). Place the two windows side by side; only one plays at a time: pause Mesen (its Pause command in the toolbar or menu) while
   listening to the port, and press P in the port (its freeze, which also stops its sound) while listening to Mesen.
3. Power-on: the Konami jingle, then the intro music (does it start with the first picture of the story in both?), then the title: is
   the title silent in Mesen too, after the intro music ends?
4. Set-up screen (title, SET UP): change SOUND to its second value, leave with Start, and play a little of stage 1 in both: does the
   sound change in Mesen (mono, or something else)? Is it the same change in the port? Then set it back.
5. Stage 1 in both (START on the title): the weapon select's sounds and music, the stage music, the shots of each weapon, explosions,
   a hit on the ship, the boss and the stage clear. Press Start to pause: does the music keep playing in Mesen (as in the port)?
6. Game over and continue (lose all lives, or start the port with `--lives 1`): the game-over music and the countdown's ticks.
7. Later stages: port `--stage 2` (to `6`); Mesen: Script window, load `tools\mesen\start-stage.lua`, then Select on the title chooses
   the stage. Listen to each stage's music, its boss and its clear.
8. The ending: port `--ending 1`; Mesen: load the save state `captures\ending-20261117\state-level1\flow-state-138880.mss` (File, Load
   State from file). Listen to the ending's music to the hand-over.
9. Anything that sounds different (a wrong note, timing, a missing or extra sound, crackles or gaps, delay against the picture): tell
   Claude which screen, what you heard in each, and roughly when.

## Context
M6 is done: the game runs from power-on to the ending in silence. M7 adds the original's music and effects. The research for this plan
(`docs/sound-findings.md`, commit `adb0d03`) settled the hard part: all 32 sound-set lists in bank `$01` were rebuilt from the ROM with
the already-ported decompressor (`RomTools/RingLz`) and equal the captured sound-chip memory byte for byte at all five captured loads.
Spike E already showed that a C# sound-chip emulator (`tools/prototypes/spc-render/`) fed those images and the game's command bytes
sounds like Mesen2 to the user. So M7 is mostly productionising: data into the pack, the emulator into its own project, Core emitting
the original's commands with the original's queue rule, the host playing it.

**Decision 0004 is accepted with this plan:** route (c), the sound chip emulated at run time from sound sets in the base pack, as the one
deliberate exception to "no emulated hardware" (the sound program is data; the game talks to it only through command bytes).

## Architecture
- `Axelay.RomTools`: `SoundSets` (list reader for `$01:8000`-`$8287`, raw and `RingLz` entries; the per-stage table `$01:8354`, the
  script table `$01:E94D`, the song table `$01:859A`).
- `Axelay.Convert` -> base pack `sound/`: each distinct piece once (driver, sample directories, sample banks, songs) as `.bin`, and
  `sound.json` (sets by list address: destination + piece; the tables). No ROM at run time.
- `Axelay.Assets`: loads `sound.json` and the pieces (SHA-256 in the manifest as for everything else).
- New `Axelay.Sound` (framework-free, deterministic, no `unsafe`): `Spc700`, `Dsp` (LGPL notice kept), the boot ROM, and a `SoundPort`
  that plays the game's side exactly as `$00:85BD`/`$80D4`/`$8549`/`$860C` and `$00:9B82` do: boot upload, set reloads through the
  driver's receiver, one command per frame with echo, resend every 4 frames, give up after 64, nothing sent while a load is pending.
  Driven per logic step by the host; renders 32 kHz stereo.
- `Axelay.Core`: `Sound/SoundQueue` (the push rule of `$00:9C0E`: drop a repeat of the last push within the frame, 256-entry ring, the
  `$78` reset of `$00:9BD2` at mode changes) and a per-step `SoundOutput` (commands pushed this step, set loads requested: at once or
  deferred like `$00:809A`/`$8115`). `StageRun` feeds it from the existing `EnemySystem.Sounds` and adds what is missing (stage music,
  script sets); each `GameFlow` screen adds its own (from `flow-findings.md`).
- `Axelay.Game`: an audio thread with `DynamicSoundEffectInstance` (32 kHz stereo, small buffers), fed by `SoundPort`; pause and the
  host's freeze (P) stop it; the set-up screen's SOUND option and sound test take effect.

## Steps (one session each, one commit per sub-step)
1. **Sound sets in the pack (done 2026-11-19).** `RomTools.SoundSets` + tests (format, the three tables), converter writes `sound/`, Assets loads it;
   `Convert.Tests`: every set built from the pack equals the captured images 3-7 in the bytes it writes (skips without the capture).
   Regenerate the base pack.
2. **`Axelay.Sound` (done 2026-11-19, `b7ac67c`-`1964d5d`; results in `sound-findings.md` section 5).** Move the prototype's SPC700/DSP in, add the boot ROM path and `SoundPort`; tests: from power-on, the boot set
   and the four reloads give the sound-chip memory of images 3-7 in every written range and the driver's start addresses (`$0200`,
   `$3700`); the command echo; a rendered stretch of the title and stage 1 against the prototype's output (sample for sample) as a
   regression check. Retire the prototype (keep its self-test as a unit test).
3. **Commands from Core, replayed (done 2026-11-19; results in `sound-findings.md` section 6).** (a) A capture of what the original pushes: `log-sound.lua` gains push rows (exec watch on
   `$00:9C0E` with A, plus `$00:9BD2` resets and the `$80A8`/`$8115` loads) and runs headless over the flow captures' routes and the
   stage segments from their save states (`run-headless.sh`, `run-stage.sh`). (b) `SoundQueue` + `SoundOutput` in Core; the flow
   screens' sounds; stage music and set loads; tie every fixed list to its screen. (c) Replay tests: per step, Core's pushes and loads
   equal the capture's for the flow (logo to stage 1, set-up and sound test, weapon select, continue/game over, ending at all levels)
   and for each stage; a mutation check. Read the song table's reader and the SOUND option's effect on the driver (Verified or
   Hypothesis).
4. **Sound in the game (done 2026-11-19; results in `sound-findings.md` section 7).** Host audio thread and buffering (latency target about 50 ms, measured with `AXELAY_FRAMELOG`), pause/freeze,
   SOUND option, sound test; check the measured waits (intro sub-state 5, the ending's 55 steps, `$00:8115`'s idle-loop load) against
   the real driver and replace them where the driver now decides (replays must stay exact). `--mute` for picture tools.
5. **Listening check and wrap-up (check done 2026-11-20: everything sounds the same as Mesen2; latency 50 ms median at a 144 Hz screen, none dropped; `sound-findings.md` section 8).** The user plays from power-on and the stages beside Mesen2 and judges by ear (exact instructions
   given then); fix what they hear; techniques doc entry if an effect-relevant recipe came up (probably none: audio is not rendering);
   rom-notes results, roadmap, glossary, CLAUDE.md status, handover "Carried into Milestone 8".

## Verification
- Converter: sets equal the captured images byte for byte (step 1); `Axelay.Sound` boot+reloads equal images 3-7 (step 2).
- Replays: Core's per-step command pushes and set loads equal the new captures on every flow screen and stage (step 3); all earlier
  replays stay exact (476 tests after step 1; build into `tests/<project>/bin/sac<n>`, next n 1388).
- By ear: the user against Mesen2 (step 5), as in Spike E.

## Open going in (Hypotheses)
Which screen uses each fixed list; the song table's reader (sound test); `$00:9BE8`/`$4A` (no caller found); `$4C` cleared once per frame
in the NMI; what the SOUND option sends.
