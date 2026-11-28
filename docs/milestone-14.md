# Milestone 14: full code review

Chosen by the user on 2026-11-28 ("Full code review", from `handover-notes.md` "Carried into Milestone 14"). Model: Opus 5.5. One session.

## Goal
Review the whole codebase for correctness bugs first and cleanups second, focusing on code the Mesen2 replays do not cover: the host and renderer, the display filters (M9, M11), DPI (M12), the first-run pack build (M10), settings and controls (M8), the audio thread (M7, M9), pack loading and validation, the sound port, and Core's flow, boss rush, game mode and practice aids.

## Rules
- `/code-review` at medium effort on one folder at a time (no max or ultra).
- Every finding is verified (code read, failing test or concrete case) before it is fixed.
- Exact gameplay stays: a fix that changes Core behaviour needs proof from the original or a recorded decision; without one the finding is recorded, not fixed.
- Test builds go into fresh folders (`-p:Deterministic=false -o tests/<project>/bin/sac<n>`), starting at sac1502.

## Steps
| Step | What | Status |
|---|---|---|
| 0 | This plan | done |
| 1 | Review `src/Axelay.Game` (host, renderers, `PostFilter`/shaders, `DpiAwareness`, settings and controls, audio thread); fix verified findings | done (findings 1.1-1.6 fixed; Game tests 75) |
| 2 | Review `src/Axelay.Assets` and `src/Axelay.Convert` (pack loading, validation, layering, PNG, `PackSetup`, boot ROM, converter); fix verified findings | done (findings 2.1-2.3, 2.5 fixed; Assets 12, Convert 29) |
| 3 | Review `src/Axelay.Sound` (`SoundPort`, `SoundChip`) and Core's non-replayed paths (flow, boss rush, game mode, practice aids); fix verified findings (Core only with proof) | done (finding 3.1 fixed in the host; no Core change) |
| 4 | All six test projects (baseline 599 passing, 2 probes skipped) | done: 605 passing, 2 skipped |
| 5 | Wrap-up: results, roadmap, handover notes, CLAUDE.md status | done |

## Findings
Verdicts: **fixed** (with commit step), **recorded** (left as is, reason given), **not a bug** (checked, reason given).

| # | Where | Finding | Verdict |
|---|---|---|---|
| 1.1 | `GameHost` constructor | A Mute saved in the settings kept the sound output closed, so turning Mute off in F1 gave no sound until a restart (and the line read "no sound device") | **fixed** (step 1): the output opens unless `--mute`; Mute sets the volume to 0 |
| 1.2 | `ControlMap.Reserved` | F1 (menu), F6 (game mode), F7 (filter) could be bound to game buttons, so one press did both | **fixed** (step 1); test `HostFunctionKeysCannotBeBound` |
| 1.3 | `Program` around `ResolvePack` | IO, access or JSON errors during the first-run pack setup (damaged manifest, pack folder in use) crashed with a stack trace | **fixed** (step 1): a plain message, exit code 1 |
| 1.4 | `GameAudio.Dispose` | With `AXELAY_WAV`, the WAV header was written after a timed-out `Join`, while the audio thread might still write | **fixed** (step 1): finished only after the thread has stopped |
| 1.5 | `Program` `--stage`, `--shot-ending` | A bad stage number or a short `--shot-ending` crashed with a stack trace | **fixed** (step 1): checked (1-6), usage line |
| 1.6 | `HostKeys.GameKeys` | Letting go of Alt before Enter after Alt+Enter pressed Start (paused the game) | **fixed** (step 1): Enter held back until released (`HostKeys.HoldEnter`); test `EnterHeldAfterAltEnterIsNotStart` |
| 1.n | `Game` (checked, not bugs) | `GameAudio.Stretch` phase carry, `PostFilter` target binding order, `FramePacer` lock, `Settings` load and sanitising, `OptionsMenu` changes | **not a bug** |
| 2.1 | `PackWriter` constructor | The converter deleted whatever folder it was given as output (`Axelay.Convert rom.sfc .` would wipe the current folder) | **fixed** (step 2): only a pack (has `manifest.json`) or an empty folder is replaced; test `WriterRefusesAFolderThatIsNotAPack` |
| 2.2 | `Pack.FullPath` | `..` written with backslashes passed the stay-inside-the-pack check (a hand-made pack could read outside its folder on Windows) | **fixed** (step 2): both separators; test `PathsWithBackslashDotsAreRefused` |
| 2.3 | `PackSetup.Build` | A rebuild deleted the old pack before moving the new one in, so a failed move left none | **fixed** (step 2): the old pack is set aside and put back if the move fails |
| 2.4 | `PngCodec.Decode` | Suspected: indexed pixels past the palette accepted | **not a bug**: `PngImage.CreateIndexed` already refuses them |
| 2.5 | `Axelay.Convert` `Program` | A bad ROM file or IO error crashed with a stack trace | **fixed** (step 2): a message, exit code 1 |
| 2.6 | `Pack.Load`, `PackSetup.OutdatedMessage` | A pack with another manifest version is reported as unreadable, not as outdated (no rebuild offer) | **recorded**: only version 1 exists; when the version is raised, make an older one an `OutdatedPackException` |
| 2.n | Assets/Convert (checked, not bugs) | `PackValidator` order and checks, `SoundBank` bounds, `BootRomFile` lookup and checksum, PNG filters | **not a bug** |
| 3.1 | `GameHost.Initialize` (practice aids) | With `--mode new` and `--boss` or `--skip`, the first run played as Classic: the session ran ahead before the host set the mode (F5 then used the right one) | **fixed** (step 3): the run-ahead runs again once when the mode differs |
| 3.n | `SoundPort`, Core flow (checked, not bugs) | `SoundPort` sender, ring and uploads; `BossRush` phases, skips and cue; `GameFlow` new game, `StartAtPlay`, `StartAtEnding`, `SetPracticeLevel`, the rush's carried weapons; `StageSession` held lives, run-ahead and the sound of skipped steps (only the last load is played) | **not a bug**; no Core behaviour changed in M14 |

## Milestone 14 results
Done 2026-11-28 in one session (Opus 5.5). `/code-review` at medium effort on `src/Axelay.Game`, then `src/Axelay.Assets` and `src/Axelay.Convert`, then `src/Axelay.Sound` and Core's flow, boss rush and practice-aid paths. 12 findings: 11 fixed, 1 recorded for later (2.6), and 1 that turned out not to be a bug (2.4). No Core behaviour changed, so the replays stay exact. The ones a player could hit: a saved Mute could not be undone without a restart (1.1); F1/F6/F7 could be bound to game buttons (1.2); letting go of Alt before Enter after Alt+Enter paused the game (1.6). The one that could lose data: the converter deleted any folder given as its output (2.1). Tests: 605 passing (Core 380, RomTools 93, Assets 12, Convert 29, Sound 16, Game 75; 6 new regression tests), none failing; 2 skipped on purpose (the probes `SoundAroundBossProbe`, `MissingPictureSweep`). Next free build folder sac1513.
Checked by the user on 2026-11-28 (behaviour a person sees or hears): unmuting after a saved Mute brings the sound back (1.1); Alt+Enter with Alt released first does not pause (1.6). Both work.

## Next session starts here
**Milestone 14 is finished.** Next: not chosen yet; ask the user (`handover-notes.md` "Carried into Milestone 15").
