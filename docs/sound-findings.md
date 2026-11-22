# Sound findings (Milestone 7 research, 2026-11-19)

Research for M7 (audio). Earlier facts: `rom-notes.md` "Sound (Spike E)", decision 0004, `tools/prototypes/spc-render/`, capture
`captures/sound-20261011/`. Tool: `tools/analysis/sound-lists.cs` (reads a list, rebuilds the sound-chip memory it writes, compares with
a captured image).

## 1. Sound-set lists (bank `$01`)
32 lists sit back to back at `$01:8000`-`$8287` (the next list, `$01:8288`, has header `$0001`: a stage data list, not sound).
(Corrected 2026-11-19 in M7 step 1: an earlier count said 33 and "11 lists of three entries"; `RomTools.SoundSets.ReadAll` walks the lists back to back from `$8000` and ends exactly at `$8288` after 32: 1 boot set, 19 of three entries, 12 of one. **Verified**, `SoundSetsTests`.)
**Format (Verified, rebuild below):** a header word `$0002`, then entries until `$FFFF`:
- `$FFFE`, destination word, 24-bit source, size word (9 bytes): bytes sent as they are (`$00:8549`);
- destination word, 24-bit source (5 bytes): the source is a ring-decompressor stream (`$00:859A` -> `$00:866C`, the format already
  ported as `RomTools/RingLz` for stage 2's boss tiles), sent in 128-byte chunks as it unpacks.

What the lists hold:
| List | Entries | What (Hypothesis from the layout) |
|---|---|---|
| `$8000` | raw `$5000` (`$100` from `$1A:F693`), raw `$5100` (`$3C5D` from `$1B:B53B`), lz `$0200` (`$1A:8000`, `$2E00` bytes) | the boot set: the driver at `$0200` plus the first sample directory and samples; uploaded through the boot ROM (`$00:8137`, called at `$00:8CE9`) |
| 19 lists of three entries (`$801B` ... `$80A2`, `$80C6` ... `$8117`, `$8195` ... `$826D`) | raw `$5000` (`$100`), raw `$8D5D` (`$2F7F`-`$4E78`), lz `$3700` (`$1900`) | a sample directory (`$5000`), a sample bank above `$8D5D`, and a song block at `$3700` |
| 12 lists of one entry (`$80BD`, `$8132` ... `$818C`) | lz `$3700` (`$1900`) | a song block only (keeps the samples loaded) |

Six sample banks are used in all (`$1E:8000`, `$1E:B529`, `$1D:8000`, `$1D:B250`, `$1A:A81A`, `$1B:8000`), with their directories at
`$1F:8000/8100/8200`, `$1A:A71A`, `$1A:F793`, `$1A:F893`.

**Verified (2026-11-19, `sound-lists.cs`):** the bytes the lists write equal the captured sound-chip memory byte for byte at all five
loads of `captures/sound-20261011`: `$8000` against image 3 (`$6B5D` bytes), `$8171` against image 4, `$80FC` against 5, `$80E1` against
6, `$801B` against 7 (0 differences each). So the converter can build every sound set from the ROM with code that exists.
**Verified in M7 step 2 (section 5; was a Hypothesis in step 1, `SoundPackTests`):** loads applied one after the other keep every earlier byte except 128-166 bytes in `$0204`-`$03C2`
(the start of the driver), which differ from the boot set in images 5-7 though no load writes them: the driver changes them while it runs
(work variables inside its code block): the emulated chip, run from power-on with the captured commands, changes them identically.

## 2. Who loads which set
- **Boot:** `$00:8CE9` `LDX #$8000`, `JSL $00:8137` (power-on/reset; the boot-ROM handshake `$00:85BD`).
- **Reloads** go through the driver's own receiver (`$00:80A8`: command `$78`, then `$78`/`$FF` on port 0 and the `$CC` kick with
  start address `$3700`, `$00:80D4`). Two ways in: `$00:809A` loads at once (`$40` = `$FF` while it runs); `$00:8115` only stores the
  list in `$02AC` and sets `$40` = `$FF`, and the idle loop (`$00:8120`) loads it later.
- **Per stage:** `$00:A0F0`: list = word `$01:8354 + 4 x $1E62`, music command = byte `$01:8356 + 4 x $1E62` (queued through
  `$00:9C0E` at `$00:A115`). Table (stage index 0-6): `$801B`/`$69`, `$8036`/`$6C`, `$8051`/`$6A`, `$806C`/`$6B`, `$8087`/`$69`,
  `$80A2`/`$6C`, `$80BD`/`$6C`; the fourth byte (`$4E`-`$54`) is pushed after the music at `$00:A11F` (corrected in step 3, section 6). Index 6 loads a song only (Hypothesis: the ending).
- **Script sub-command 1** (`$02:BF1E`, already in `ScriptReader.SoundSets`): list = word `$01:E94D + 2 x argument`: 1 `$8132`,
  2 `$813B`, 3 `$8144`, 4 `$814D`, 5 `$8156`, 6 `$80BD`, 7 `$815F`, 8 `$8168` (song-only lists: Hypothesis the boss music of stages 1-6).
- **Fixed callers:** `$00:A094` `$80E1` (`$809A`), `$00:A39E` `$817A`, `$02:FDB0` `$8171` (title), `$04:95E7` `$8117`, `$04:970C`
  `$818C`, `$04:815C` `$815F`, `$04:8188` `$8168`, `$04:9611` `$8183`, `$05:80EB` `$80FC`. Which screen each belongs to is in
  `flow-findings.md` where read (logo, intro, title, set-up, ending); the rest is to be tied to screens in M7 (Hypothesis until then).
- **Song table `$01:859A`** (21 entries of 6 bytes: id byte, music command byte, list word, `$0000`; ends with `$FF`): ids `$4E`-`$67`
  with every stage, boss and screen set, e.g. `$4E` = `$69` + `$801B` (stage 1). **Hypothesis:** the set-up screen's sound test (reader
  not yet found); it is the natural index of the whole soundtrack.

## 3. The command queue
- **Push `$00:9C0E`** (A = command): skipped when equal to `$4C` (the last command pushed); otherwise written to the 256-byte ring
  `$0100` at `$44`, and when the ring is full the oldest is dropped (`$42` += 1). `$4C` is cleared at `$00:8DD9` (Hypothesis: once per
  frame in the NMI), so the same command twice in one frame is sent once.
- **Send `$00:9B82`** (once per NMI, `$00:8E12`): when `$40` holds a command and port 0 echoes it, `$40` is cleared; then `$4A` (a
  command that jumps the queue, set by `$00:9BE8` from the table at `$02AD`: no caller found by a JSL/JSR search, Hypothesis unused or
  called indirectly) or the next queued byte goes to `$40` and port 0. Without an echo, resend every 4 frames, give up after 64. While
  `$40` = `$FF` (a load pending) nothing is sent.
- `$00:9BD2` resets the queue with `$78` as its only entry (called from the mode changes `$00:9F04`, `$9FC2`, `$A0E7`, `$A29C`, `$A810`,
  `$A97D`, `$ABBA`, `$04:9A71`, `$05:D55B`): every set reload is announced with `$78`.

## 4. What this means for the port (input to the M7 plan)
- The converter can write all 32 sets (or the 1 boot set + the distinct pieces) into the base pack with `RingLz` and a list reader; the
  check is the five captured images (equal byte for byte already, through the research tool).
- The boot is best reproduced by running the emulated sound chip from power-on through its boot ROM and doing the game's side of the
  upload handshake against it (the prototype instead started from captured images). The driver's RAM is then the original's by
  construction; the captured images 3-7 check it.
- The queue (push with the per-frame duplicate rule, one send per frame, echo, resend, give-up) is a few lines: Core keeps the push
  rule (deterministic, testable against captured pushes); the host's sound port does the send/echo against the emulator.
- Captures needed: the commands pushed per frame (watch on `$00:9C0E`, or the queue writes) over the flow screens and each stage, to
  replay Core's command list; the existing `log-sound.lua` logs sends (`$9BAC`), not pushes.

## 5. The port handshakes in detail (M7 step 2, 2026-11-19)
Read from the ROM (`dis65816`) and checked by `Axelay.Sound.SoundPort` against the emulated chip (`SoundPortTests`). Port n = `$2140+n`
(main CPU side) = `$F4+n` (sound side). "Wait e" = loop until port 0 reads e.
- **Boot ROM** (64 bytes at sound `$FFC0`, mapped while control bit 7 is set): **Verified**, read from Mesen2 (`emu.read(i,
  emu.memType.spcRom)`, headless); in `SoundChip.BootRom`.
- **Boot upload** (`$00:8137` -> `$83EA` -> `$85BD`, then the block loop): wait for `$BBAA` on ports 0/1; port 1 = 1, port 0 = `$CC`,
  wait `$CC`; port 0 = 0, wait 0 (the boot ROM stores port 1 at the address in ports 2/3, which are 0); transfer counter = 1.
- **Reload** (`$00:80A8`): the queue is emptied (`$42`/`$44`/`$48`/`$4A` = 0); `$80D4`: port 0 = `$78`, wait `$78`; port 0 = `$FF`, wait
  `$FF` **writing `$FF` again on every pass** (`$80E2`-`$80E8`); ports 2/3 = `$3700`, port 1 = 1, port 0 = `$CC` (16-bit write with
  port 1), wait `$CC`; port 0 = 0, wait 0; counter = 1.
- **Blocks** (`$00:8406`): per block `$85E8`: ports 2/3 = destination, port 1 = 1, port 0 = counter + 1, wait it, counter = 0; then per
  byte (`$8549` raw, `$860C` after the ring decompressor, same port traffic): port 1 = byte and port 0 = counter (one 16-bit write),
  wait counter, counter + 1 (8 bits).
- **Start** (`$00:864E`, after the last block): ports 2/3 = **the last block's destination** (so `$0200` for the boot set, `$3700` for a
  reload: both lists end with that block), port 1 = 0, port 0 = counter + 1, wait it, port 0 = 0 (not waited for).
- **Driver behaviour** (emulated run, **Verified** by the images matching): after echoing a command the driver clears its input ports 0/1
  (control `$F1` = `$11` at sound `$18A4`), 7 chip clocks after the echo; its receiver then waits for `$CC` at sound `$1AB0`. A main CPU
  that answered at once would lose the `$FF` and the `$CC`: the original's `$FF` loop re-writes, and its `$CC` kick arrives about 11
  chip clocks after the echo (65816 cycle count of `$80E5`-`$80FE` with SlowROM fetches). `SoundPort` gives every wait 12 chip clocks
  before the main CPU's next write (**Hypothesis**: an estimate; the byte loops are slower in the original, about 21 clocks per byte,
  which changes only how long an upload takes).
- **Sender** (`$00:9B82`, exact): `$40` = 0: send the next; `$40` = `$FF`: nothing; else if port 0 = `$40`: `$0384` = 0, `$40` = 0, send
  the next; else `$0384` + 1, at 64 `$40` = 0 and `$0384` = 0 (nothing sent this frame), otherwise when `$0384` & 3 = 0 a 16-bit write
  of `$40/$41` to ports 0/1 (`$41` is 0 wherever the code was read: **Hypothesis** that nothing else writes it). "Send the next": `$4A`
  if set (not modelled, no caller), else the next queued byte, to `$40` and port 0.
- **Push** (`$00:9C0E`): skipped if equal to `$4C`; else stored at `$0100 + $44`, `$44` + 1, and if it meets `$42` then `$42` + 1 (the
  oldest is dropped). Reset `$00:9BD2`: `$0100` = `$78`, `$42` = 0, `$44` = 1, `$46`/`$48`/`$4A` = 0.
- **The driver's work bytes in `$0204`-`$03C2`** (step 1's Hypothesis): **Verified**: replaying the capture from power-on (boot, the four
  reloads at their frames, the logged commands) the emulated chip equals images 3-7 in every byte any upload so far wrote, these
  included. And the sender sends exactly the 413 logged commands in order.
- **Timing model:** `SoundPort.Step()` runs one step of chip time (1,024,000 / 60.0988 clocks, exact as a fraction) after the sender; an
  upload's chip time comes on top (the game stands still while it runs), so steps count on from the upload's end. With no frames
  between the boot upload and the first reload the driver has not started yet and misses the `$78`; the original has 3 frames there.

## 6. Who pushes what, and Core's requests (M7 step 3, 2026-11-19)
Captures: `captures/pushes-20261119/` (git-ignored). `log-stage.lua` and `log-flow.lua` write `snd` rows (each call of the push
`$00:9C0E` with A and its caller, the resets `$00:9BD2`, the loads `$00:809A` and `$00:8115`, the receiver `$00:80A8`). The stage
captures were run again segment by segment from their own save states with their own buttons (`AXELAY_SOUND_ONLY`, `AXELAY_STATE_DIR`,
`AXELAY_REPLAY`: the step rows equal the originals'); the flow routes with the same inputs and states (`run-flow.sh`), the long ones
(power-on, the ending at four levels) in 3,000-frame pieces from save states (`run-long.sh`: Mesen ends long runs early, exit 127).
Core (`Axelay.Core.Sound.SoundQueue`) makes the same requests per step; the replays compare them (`SoundCapture`, below).

**The queue rule (Verified, ROM and replays):** `$00:9C0E` compares A with `$4C` (8-bit) and drops it when equal; the NMI clears `$4C`
(16-bit `STZ`, `$00:8DD9`) before the logic step. So a repeat of the last push within a step is dropped, and a 0 is never queued. The
resets and loads leave `$4C`. `$00:80A8` empties the ring (`$42`/`$44` = 0) before a load, so pushes made between `$00:8115` and the
idle loop's upload are lost. The replays compare every push call (before the rule); the rule is unit-tested (`SoundQueueTests`).

**Stage play (Verified: every step of the six stage captures equal, see the table):** the order in a step is the bullets
(`$02:C4C8`), the ship (`$00:BB1A`), the weapons (`$02:8E6C`), the shots (`$02:98E9`), the enemies (`$02:BE58`), the script
(`$02:BE8F`), the collisions and the rest. The port's new sounds:
- fire routines, one push per shot made: straight `$01` (`$02:920C`, side view `$02:91D0`), side shots `$02` per shot (`$02:9294`,
  `$02:92D7`), the side view's dropping shot `$02` (`$02:9252`), laser `$04` (`$02:9835`, `$02:97F1`), spread `$0E` (`$02:97A5`,
  `$02:96CD`), bomb `$15` (`$02:93AB`), wind laser `$0F` (`$02:9580`, before its beams), morning star `$11` (`$02:98DF`), needles `$10`
  when at least one was made (`$02:ABCE`); the bombs of types 7 and 10 push nothing;
- the weapon change (`$02:904D`): `$16`, or `$0A` when the weapon now chosen is lost (bit 7);
- the ship hit (`$00:BF13`, side view `$00:C26C`): `$49` when it is destroyed, `$4A` when it loses the weapon;
- the stage end: top view `$61` at `$0328` = `$1E0`, `$75` at `$78`; side view `$61` at `$1F0`, `$75` at `$88`, neither on the last
  stage (`$00:BB7E`); `$74` at the last stage's win (`$00:B9FF`, already in the stage 6 boss).
- the side view's wall break (stage 4, `$02:9A56`): `$0B`; stage 4's boss death: a queue reset (`$05:D55B`), then `$60`; stage 6's
  opening (section mode `$95`, `$00:D10F`): `$3B` every 16 steps; the script's sub-command that frees the type-`$37` records: `$3C`
  first (`$02:C29C`).

**Flow screens (Verified by the flow replays unless marked):**
| Screen | Requests |
|---|---|
| Konami logo (`$02:FD7B`) | state 0: load `$8171` at once; state 5: `$67` (after a wait for `$40`, none seen) |
| Intro (`$05:8000`) | sub-state 2: `$80FC` for the idle loop; 5: `$6E`, `$63` (after the wait); `$1E`: `$42` when `$0E08` = `$30` |
| Title (mode 1) | sub-state 0: `$76`; the cursor `$3E`; START `$78`, `$3F`; SET UP nothing; the demo's start: reset (`$00:9F04`) |
| Set-up (mode `$0A`) | moves and changed values `$3E`; a changed button code `$3E` (the same code: nothing); the SOUND line: `$72` (first value) or `$73` (second) before the `$3E`; leaving (Start, or other buttons on EXIT): `$72`/`$73` by SOUND, then reset (`$00:A97D`) |
| New game (mode 3) | sub-state 1's end: reset (`$00:9FC2`); 2: load `$80E1` at once, `$6D`, `$55` |
| Weapon select (mode 4) | 2: as mode 3's; 4: moves `$3E`, confirms `$3F` (not the third), the step after the third `$40` (`$05:99BF`), then `$74` (`$00:A0D4`); 5's end: reset; 6: the stage's set at once (`$01:8354 + 4 x $1E62`, after a wait while `$40` = `$FF`); 7: the stage's two commands `$01:8356` and `$01:8357` |
| Continue (mode 7) | 0: `$817A` for the idle loop (`$00:A39E`); 1: after the wait for the upload, `$5D` unless `$1E60` = 1; the countdown's digits `$16`; Start `$3F` (Hypothesis: no capture continues) |
| Demo end (mode `$0E`) | reset (`$00:ABBA`), then the logo's load |
| Ending (mode `$0C`) | 0: load `$8117` at once, `$6E`, `$64`; 1's end: `$8183` for the idle loop; 2: `$65` once the driver is free; 6's end: `$76`; 7's end: load `$818C` at once; 8: `$66`; `$0A`: `$76` at `$0E00` = `$40` on easy (`$1E3A` = 0); the hand-over: reset (`$04:9A71`) |

**Corrections:** the stage table's fourth byte (`$01:8357 + 4 x index`, `$4E`-`$54`) *is* read: pushed right after the music byte at
`$00:A11F` (section 2 said it was not; **Verified**). Every fixed load caller of section 2 is now tied to its screen: `$02:FDB0`
`$8171` the logo, `$05:80EB` `$80FC` the intro, `$00:A094` `$80E1` the weapon select, `$00:A39E` `$817A` the continue screen,
`$04:95E7` `$8117`, `$04:9611` `$8183`, `$04:970C` `$818C` the ending; `$04:815C` `$815F` and `$04:8188` `$8168` the final boss
(stage 6: for the idle loop when its second pod dies, `$060A` = `$8008`, and when its third form dies, `$4001`; then `$5B` / `$5C`).

**The song table `$01:859A` and the sound test (Verified by search, meaning Hypothesis):** no instruction in the ROM reads `$859A`
(a byte search for every absolute, long and immediate operand `$859A`, and `$859B`/`$859C`/`$859E` as indexed bases, finds none).
The set-up screen's line 9 (`$0E02`, 0-`$78`) is the sound test's number, but no input reaches line 9 (the cursor wraps over 0-8)
and its handlers push nothing (Left/Right change the number and return; other buttons return at `$00:D7BA`). Hypothesis: a test
screen left unfinished; the table is its index of the soundtrack.

**The SOUND option (Hypothesis):** the screen pushes `$72` for its first value and `$73` for its second; by the option's name these
are the driver's stereo and mono commands. A first check in the emulated chip (step 3) played the title music after each from
power-on and got silence for both, so it decided nothing; step 4 (the host's audio) should check it (left and right equal after
`$73`) once the chip plays from power-on in the game.

**Results:**
| Replay | Steps compared | Requests | Differences |
|---|---|---|---|
| Stage 1 (`stage-20261017`, segments 1-6) | 11,162 | 2,808 | 0 |
| Stage 2 (`stage2-20261025`) | 23,768 | 4,801 | 0 |
| Stage 3 (`stage3-20261101`) | 17,170 | 4,788 | 0 |
| Stage 4 (`stage4-20261107`) | 19,601 | 4,708 | 0 |
| Stage 5 (`stage5-20261108`) | 13,532 | 2,817 | 0 |
| Stage 6 (`stage6-20261113`) | 39,146 | 9,987 | 0 |
| Flow: `poweron` (logo, intro, title, first demo, demo end), `setup`, `setup2`, `clear1` (outside play), `gameover`, the ending at four levels | every step of each replay | | 0 |

Not compared: each rerun segment's last step (its buttons are not in the file the rerun replays) and steps logged twice at one frame
(a step that ran over); `clear1`'s play steps (the replay starts at the stage clear without stage 1's run, so stage 2 starts with the
default auto-fire counter; the stage 2 replay covers them). No step needed the stand-in excuse. The `start` route has no replay of
its own (`setup2` covers the title's START and the weapon select). Mutation checks: `SoundQueueTests`.

## 7. The game plays the sound (M7 step 4, 2026-11-19)
**Why step 3's title try was silent (Verified in the emulated chip, `tools/analysis/sound-silence.cs`):** `$76` is not the title
music. Replaying the 2026-10-11 capture from power-on through `SoundPort` (boot, the logged loads and commands at their frames), the
output is sound where the original plays sound: the logo jingle (`$67`, about 4 s), then silence, then the intro music (`$6E`, `$63`)
until the intro ends; the mode change's queue reset puts `$78` first, which stops all sound at once; the title's `$76` then changes
nothing. With music playing (`$6E`, `$63`), `$76` fades it out over about 6 s and `$78` cuts it off within a frame. So `$76` is a
fade-out (Verified in the emulated driver, whose memory equals the original's at every upload; by ear in step 5) and the title screen
is silent in the original (Hypothesis until the listening check: the same commands, so expected). The emulated chip plays from
power-on: no missing DSP state, master volume (`$7F`/`$7F` once the driver runs) or start command.

**The game host (M7 step 4b):** `Axelay.Game.SoundFeed` plays Core's requests on `SoundPort` one video frame at a time (the step's
requests in order, a deferred load after the step, then the sender and a frame of chip time; held frames of a long step run the
sender and chip time alone); `GameAudio` runs it on an audio thread and submits one 32 kHz stereo buffer per frame to MonoGame.
After the boot upload the feed runs the original's 3 frames before the first step: a reload sooner is not answered (the driver has
not started). From power-on the game plays the logo jingle at 3-5 s and the intro music from 17 s, the same seconds as the capture's
own commands replayed (`AXELAY_WAV`, `tools/analysis/wav-peaks.cs`). Speed: 26 ms of work per second of sound; uploads 10-32 ms
(`tools/analysis/sound-speed.cs`). Latency: about 50 ms queued (three frames), measured in the frame log's `audio_ms`.

**The SOUND option (M7 step 4c; Verified in the emulated driver, meaning Hypothesis):** `$72` sets the driver's byte `$0025` to 1,
`$73` to 0 (0 at power-on); nothing else in its memory differs between the two. In the intro music neither makes left equal right
(about 99.9 % of samples differ after either), so the option is not a plain mono switch there, or the byte is read elsewhere (sound
effects, other songs). Core already pushes them where the original does (section 6), so the option reaches the driver in the game as in
the original; what it changes audibly is for the listening check (step 5). **The sound test:** none to build (section 6: line 9 is
unreachable and plays nothing in the original).

**The measured waits against the driver (M7 step 4d):** the waits the port counts (the continue screen's 26 steps for `$817A`, the
ending's 55 steps of sub-state 2 for `$8183`, the weapon select's one step in sub-state 6, the intro's sub-state 5, which took no step
because its long step 2 covers the upload) are the time the original's upload of a pending set takes. That time is set by the main CPU,
not by the driver: in the 2026-10-11 capture the logo set (6,400 bytes, at once) takes 23 frames from the load to its last byte, the
intro set (20,282 bytes, deferred) 65 frames, the weapon select's set (26,744 bytes, at once) 72 frames; the emulated driver takes the
same bytes in 13.8, 36.8 and 47.4 frames' worth of chip clocks with an answer 12 clocks after each echo (`sound-speed.cs`), so the
driver answers well within the main CPU's byte loop (about 46-61 chip clocks per byte in the original). A deferred load also runs only
in the idle time the game's step leaves each frame (the ending's busy sub-state 2 takes 55 steps for 6,400 bytes, the continue screen 26).
So the driver cannot decide these waits without a model of the main CPU's loop and idle time; **they stay counted** (Verified for the
captures by the replays; Hypothesis that they never vary). In the game the deferred upload is done at once after the step that asked for it,
and Core pushes nothing during the counted waits, so the commands go out at the original's frames.

## 8. The listening check (M7 step 5, 2026-11-20)
**By ear (the user, beside Mesen2, with the instructions in `milestone-7.md`):** the port and the original sound the same on every
screen checked: the logo jingle, the intro music starting with the story, the silent title, the SOUND option's change, the weapon
select, the stage music, shots, explosions, hits, bosses and clears, game over and continue, later stages and the ending. Nothing was
reported as different (no wrong notes, timing, missing or extra sounds, crackles, gaps or delay against the picture). So, by ear:
`$76` fades out and the title is silent in both; the game's pause keeps the music playing in both (wrong: corrected in M9 step 7, the pause pushes `$70`/`$71`, which hold the music; rom-notes "Pause"); the SOUND option changes the sound
the same way in both (what it changes is not written down: the driver byte `$0025` stays the only Verified effect, section 7).

**Latency at the user's screen (`AXELAY_FRAMELOG`, 754 s of play, 108,000 updates at about 143 a second, so a 144 Hz screen):**
`audio_ms` median 49.9 ms, mean 51.9 ms, 95th percentile 66.6 ms, maximum 149.8 ms, 0 buffers dropped; mean 49.5 ms after the first
minute. About 3.6 % of updates are above 80 ms, the first of them at startup (about 83 ms while the queue settles after the boot
upload). The 81 ms seen in step 4 came from the throttled hidden window, not from the feed. Target met; no host change.
