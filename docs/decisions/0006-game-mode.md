# 0006: Classic and New game modes

Status: Accepted 2026-11-21 (M9 step 1).

## Context
Until M8 the port plays exactly like the original and every Core replay test pins that. The user wants remixed content (boss rush, harder fire, remixed stages) without giving up the exact game, and without AI art or music (memory `m9-direction`).

## Decision
- `GameMode { Classic, New }` (`Axelay.Core.Flow.GameMode`). **Classic** is the original, exact; every replay test runs in it. **New** may depart from the original; each departure is a recorded decision.
- Core reads the mode through one place only: `GameFlow.PlayMode`, latched from `GameFlow.SelectedMode` when a game starts (`NewGame`, `StartAtPlay`). A running game keeps its mode. Classic code paths do not branch on anything else.
- Default Classic. The host chooses: F6 on the title or the set-up screen (saved in `settings.json` as `gameMode`), or `--mode classic|new` for one run (not saved).
- New mode plays the boss rush (M9 step 5, below).

## New mode's first departure: the boss rush (M9 step 5, 2026-11-21)
User decisions 2026-11-21. In New mode a game is a boss rush (for now New mode is nothing else; later New-mode content becomes its own choice):
- **Nine fights:** stage 1's mid-boss and boss, stage 2's boss, stage 3's mid-boss and boss, stage 4's and stage 5's bosses, stage 6's machine (type `$24`) and boss. `Axelay.Core.Flow.BossRush.Targets`.
- **The skip** (refined 2026-11-22 after the user's play-through): for each fight the run is carried ahead without buttons, the ship held blinking (it cannot be hit), until the boss is in the enemy pools and, for a boss with its own song, until the stage has started that song; the skipped steps' sound requests are dropped. The ship then blinks for $80 steps as after a spawn. From a beaten boss to the next skip the ship cannot be hit either (held blinking), so lives and weapons are as the fight left them; a ship already exploding finishes its death during the skip (the first version put the lives back after a skip, which could undo such a death: removed 2026-11-22).
- **Fades and music:** the picture fades in from black over half a second after each skip (`BossRush.Brightness`, a cap the host applies to the stage's brightness). For a boss with its own song a cue plays as the fade-in starts: the original's music fade-out (`$74`), the song-only load 40 steps later and its start 100 after that (the original's sequence, sooner). Fights without a song (the mid-boss of stage 1 and 3, stage 6's final boss) keep the music playing. A warning before every fight (the original's `$76` and `$5F` over the music) was tried on 2026-11-22 and dropped: too long on the mid-bosses, it broke the music (user).
- **After a fight:** a beaten mid-boss fades out at once (half a second) and the run is carried on to the next fight; a beaten end boss (gone, or the stage won while its record lingers) fades out after 60 steps and the run is carried to its stage clear without sound (no clear fanfare).
- **Weapons:** one weapon select, at the start (and after a continue or a new loop), showing STAGE 1 but offering stage 5's options (everything but the wind laser, which only stage 6 offers and which has no top-view shot). After a stage clear no weapon select: the select's last sub-states (the stage's sound set and music, $20 steps) on a dark screen, as the demos enter a stage; the weapons carry on, and **lost weapons stay lost** from stage to stage (user decision 2026-11-22; the original restores them at each stage start). Losing a life still restores them, as in the original.
- Continues, game over and the ending after stage 6 are the original's; a continue restarts the stage's rush from its first boss.
- Gated by `GameFlow.InBossRush` (New mode, not in a demo); Classic code paths are unchanged and every replay stays exact.

## Backlog for New mode (one per later session)
Boss rush (done, M9 step 5, above); bullet-hell level (denser enemy fire from Core data); remixed stage order or loadouts.
