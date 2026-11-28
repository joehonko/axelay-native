# Milestone 13: stage 6 picture bugs (missing sprite pictures)

Chosen by the user on 2026-11-28 ("Fix stage 6 bugs", from the open items in `handover-notes.md` "Carried into Milestone 13"). Model: Sonnet 5.5. One session.

## Goal
Close the two stage 6 picture items open since M9: (1) the artifact on the first ceiling turret while the machine `$24` dies, which leaves a mark (Mesen shows none); (2) the small white-over-red line pair near the top left that scrolls away after the machine dies.

## Finding
A research probe (`tests/Axelay.Game.Tests/MissingPictureSweep.cs`, skipped, run by hand) played stage 6 headless with fire held and logged the turrets the machine lets out. The turret logic agrees with the original, but some sprite definitions the enemies draw were **not in the pack**. For a definition the pack lacks, `SpriteDefinitions` draws one blank piece (tile 0, palette 0) so the sprite order stays right. That blank piece shows as a stray tile. The cause is that each stage's `EnemyDefinitions` list in `Axelay.RomTools` held only the definitions seen in one recorded run.
- Stage 6: `$C85B` (the ceiling turret `$1B` aiming straight down, the fifth of `$C84B + 4 x n`, picked when the ship is right below it), the hull part `$C53F`, the carrier shot `$33` moving right `$C963`, the rocket `$1C`/`$E2` headings `$C973`-`$C97F`; by reading the computed draws also `$CA27`-`$CA37`, `$CA53`, `$CA57`, `$CBD7`, `$CADB`, `$D2EF`.
- Stage 3 (normal level and up; not reported by eye): the pod `$38` rising `$B487`-`$B4A3`, the pool A `$3F` flyer `$B523`-`$B55F`.
- Not a bug: a turret the machine lets out keeps its slot's earlier picture word (`+14`) until its first aiming step, as the original does (`$05:B7AE` leaves `+12`/`+14`). The original then draws whatever ROM bytes lie at that address for one step; the port draws its blank. The sweep's `$F0F8`-`$FFFE` entries are these words. Left as is (one step).
Items (1) and (2) were both `$C85B` (a ceiling turret, top of the screen, moving with the scenery): **Verified** by the user's eye check on 2026-11-28 (both gone).

## Steps
| Step | What | Status |
|---|---|---|
| 1 | Sweep all six stages at levels 0-3 (three movement patterns, fire held) and read the computed draws; add the missing definitions to `Stage3Setup`/`Stage6Setup.EnemyDefinitions`; regenerate the base pack | done |
| 2 | Guard test `tests/Axelay.Core.Tests/ComputedPictureTests.cs`: every reachable definition of the computed ranges is in `frames.json` | done |
| 3 | User's eye check: `--stage 6 --skip 17000 --lives inf`, under the ceiling turrets while the machine dies and after | done 2026-11-28: both items gone |
| 4 | Wrap-up: rom-notes, handover notes, roadmap, CLAUDE.md status | done |

## Milestone 13 results
Done 2026-11-28 in one session. Both stage 6 items are gone (the user checked by eye). Tests: 599 passing (Core 380 with the 13 new `ComputedPictureTests`, RomTools 93, Assets 10, Convert 29, Sound 16, Game 71), none failing; 2 skipped on purpose (the probes `SoundAroundBossProbe`, `MissingPictureSweep`). Next free build folder sac1502.

## Next session starts here
**Milestone 13 is finished.** Next: not chosen yet; ask the user (`handover-notes.md` "Carried into Milestone 14").
