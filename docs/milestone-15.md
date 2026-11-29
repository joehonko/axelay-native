# Milestone 15: last accuracy items and the boss rush shot pictures

Chosen by the user on 2026-11-28, in this order: (1) the small items where the port may still differ from the original, (2) a boss rush bug the user found, then (3) true high-frame-rate motion as Milestone 16 (`milestone-16.md`). Model: Opus 5.5 (the user's current model; step 1 reads the original's routines in Mesen).

One session per step (`CLAUDE.md` "Sessions per step"); plan mode once at the start of the milestone, in the step 1 session.

## Step 1: the small accuracy items
Each one: find the cause, fix it if it is a port bug, or record it as the original's behaviour. Keep each to 2-3 tries; if it is not explained by then, record what is known (Hypothesis) and move on.
- **1a. First demo divergence at play step 609.** The first attract-mode demo drifts from the original there; the M9 step 2 run narrowed it to a missing kind-2 death (Hypothesis, `rom-notes.md` "Milestone 9 step 2 results"). Compare the port's enemy deaths around step 609 with the demo capture, find which enemy should die and why the port does not kill it.
- **1b. Stage 6 palette entry 142.** On 4 single steps of `captures/stage6-20261113` (frames 104,307, 105,046, 122,299, 131,556) the capture has `$3A62` where the port shows the engine glow (Hypothesis: a palette list rewrites 142 after the glow on those steps; `rom-notes.md` stage 6 palette replay row). Find the writer and port it, or record why not.
- **1c. Boss warning sound.** The original pushes `$76` and `$5F` before each boss; believed to be the warning (Hypothesis). Needs the user's ears: give exact steps (Mesen with `tools/mesen/start-stage.lua`, and the port with `--boss`) to hear both and confirm. The boss rush dropped them (too long on mid-bosses); if they are the warning, ask the user whether the rush should keep a short one.
Done: each item fixed with a test, or recorded as Verified/Hypothesis in `rom-notes.md`; all tests pass.

### Step 1 results (2026-11-28)
| Item | Result | Status |
|---|---|---|
| 1a | Mesen rerun `captures/demo1-20261128` (work RAM at 8,570-8,582): the port's object pools equal the original's byte for byte; the kind-2 explosion happens in both. The whole first demo (3,531 play steps) now replays; a later change had removed the divergence. `ExactDemoSteps` 600 -> 3,531 | Verified (commit `d667da0`) |
| 1b | Stage 6's section-change lists load after the ship's glow write, so entry 142 shows the list's `$3A62` for that step. `PaletteBuffer.GlowEntryWrites`, `StageRun.GlowCovered`, `ShownGlowColour`; the stage 6 palette replay is exact (no allowance) | Verified (commit `04366d2`) |
| 1c | `$76` is the music fade-out (already Verified by ear); `$5F`, about 150 steps later, is the warning candidate. Listening steps below | **Verified by ear (user, 2026-11-28):** `$5F` is the boss warning, a voice; it plays the same in the original and in the port (Classic). The New mode boss rush drops it (with `$76`); the user chose to keep it out (2026-11-28) |

**1c listening steps (for the user; about 10 minutes):**
1. Port, Classic mode (keeps the original's commands): build once with `dotnet build -c Release`, then run `dotnet src/Axelay.Game/bin/Release/net10.0/Axelay.Game.dll --stage 1 --skip 14800 --lives inf --mode classic`. Stage 1 starts about 5 s before the lead-in; do not touch the keys (or fly and shoot, it does not matter). Listen: first the music fades out over about 6 s (`$76`), then about 2.5 s later a sound plays (`$5F`), then the boss music starts. Note what `$5F` sounds like (a siren, an alarm, a voice?).
2. Mesen (the original): open `Mesen/Mesen.exe`, load `Mesen/Axelay (USA).sfc`, start a game (any weapons), open Debug > Script Window, load `tools/mesen/hold-lives.lua` and press Run (lives held). Play stage 1 to its end boss (about 4 min 15 s of play). Listen for the same order: music fades, then the sound, then the boss music.
3. Tell me: (a) is the sound after the fade a warning (it should sound the same in both)? (b) should the New mode boss rush, which dropped both commands as too long, play just that short sound (no fade) before each fight?

## Step 2: boss rush shot pictures after a death on stage 2
**Found by the user (2026-11-28):** New mode (`--mode new`), stage 1's boss beaten with the first weapon selected, a weapon lost to damage, on to stage 2's boss (the first side-view fight), the ship died: the selected weapon was still right, but its shots were drawn with broken pictures.
**Hypothesis:** the rush carries the top-view loadout (stage 5's options, `BossRush`/`WeaponSelectView.OptionsStage`) into stage 2's side view. Side-view shot pictures come from a sprite page built per weapon slot (`SpritePage.Stage2` with the loadout, tile offset `32 x (slot + 1)` in `BasePackConverter`, and the host's sprite tile loads per stage). After a death the respawn may reload the page for a different loadout or slot order than the one the shots use, or skip a load that the normal stage start (after the weapon select) does.
Plan: reproduce headless (a probe like `MissingPictureSweep`: rush to stage 2's boss, lose a weapon, die, log which weapon tiles are loaded against the selected weapon and the shot definitions drawn), then by eye with the user. Fix it in the host's or Core's load path without changing classic play (the replays must still pass). Also check the other side-view fight (stage 4) and a death on every rush fight.
Done: the shots look right after a death on every rush fight (the user's check), a test for the load, classic replays unchanged.

### Step 2 results (2026-11-28)
**Cause (Verified headless, `RushWeaponPicturesTests`):** not the stage 5 options and not the side view as such. The rush carries a lost weapon into the next stage still marked lost (decision 0006), and the stage start then skipped that slot twice: Core gave the weapon no tile offset (only slots with ids 1-11 get `32 x (slot + 1)`; a lost slot's id has bit `$80`), and the host's sprite page loaded no tiles for it. A respawn gives every weapon back, so after a death the weapon fired again with tile offset 0 (the ship's tiles): broken pictures. It hit any stage after a loss on the stage before, top view too; the user's run was stage 1's boss (loss) into stage 2 (death).
**Fix:** `GameFlow.SetUpStage` hands the run the chosen weapons with the lost bit cleared (the rush loses them again right after, as before), so the setup gives each its tile offset as the weapon select does; the renderers build the sprite page from `SpriteLayer.LoadoutOf` (the three chosen weapons, lost or not). Classic play never starts a stage with a lost weapon (the carry restores them), so it is unchanged.
**Test:** `RushWeaponPicturesTests` (Game tests): on every rush stage (1-6, the side views 2 and 4 included, slots 0-2) a stage started with a lost weapon has its tile offset and its tiles in the page, and still has them after a death and respawn. Without the fix all 7 cases fail ("tile offset at the stage start: 0").
**By-eye check (user): done 2026-11-28, the shots look right after a death (Verified).** Steps used: build (`dotnet build -c Release`), then run `dotnet src/Axelay.Game/bin/Release/net10.0/Axelay.Game.dll --mode new --lives inf`. Start a game, pick any three weapons. At stage 1's mid-boss or boss let one hit land (it destroys the selected weapon; its HUD icon shows it lost), then beat both bosses. On stage 2's boss, let the ship die (a hit while the lost weapon is selected, or two hits). After the respawn select the weapon that was lost and fire: its shots must look as they did on stage 1 (before the fix: broken pictures). For the other side view the same with a loss on stage 3 and a death on stage 4 (`--stage 3`).

## Step 3: wrap-up
`rom-notes.md`, `roadmap.md`, `handover-notes.md` "Carried into Milestone 16", `CLAUDE.md` status; tell the user to start Milestone 16 in a new session.

### Step 3 results (2026-11-28)
Wrap-up done: `rom-notes.md` "Milestone 15 results", `roadmap.md` (M15 done), `handover-notes.md` "Carried into Milestone 16", `CLAUDE.md` status.

## Milestone 15 results
Completed 2026-11-28. All three accuracy items and the boss rush bug are settled:
- **1a** the first demo replays to its end (3,531 play steps); the step-609 divergence is gone (Verified).
- **1b** stage 6 palette entry 142 follows the capture on every step (Verified; ported, not allowed for).
- **1c** `$5F` is the boss warning voice, the same in the original and the port (Verified by ear); the New mode boss rush keeps it out (the user's choice).
- **Step 2** a weapon the boss rush carries in lost now gets its shot pictures at the stage start, so the shots look right after a death (Verified headless and by eye).
New test: `RushWeaponPicturesTests` (Game). Tests: 612 passing (Core 380, RomTools 93, Assets 12, Convert 29, Sound 16, Game 82), 2 probes skipped on purpose; built into sac1532-sac1537. No classic-play behaviour changed apart from 1b's one-step colour.

## Next session starts here
Milestone 15 is finished. Next: **Milestone 16** (`milestone-16.md`, high-frame-rate motion), step 1, plan mode first, in a new session; model Opus 5.5. Next free build folder sac1538.
