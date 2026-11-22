# Shmup Audio Techniques

Nov 19, 2026

## Purpose and scope

Engine-agnostic recipes for the sound side of a 2D shoot-'em-up: how the game logic asks for sound, how effects and music share a
limited mix, how sound is loaded per stage, and how to test it. They come from studying how a 16-bit-era shooter drives its sound
hardware and from rebuilding that against recorded play. The companion documents cover rendering and game logic.

Nothing here depends on any original game's code, data, addresses, music or samples. Every number is an example to tune. Where a recipe
says "old hardware did this", it is there for the idea: a modern engine has no voice limit and no slow link to a sound processor, but
several of the old constraints are what made the sound clear and punchy, and they are cheap to keep on purpose.

## The game logic only emits sound requests

The logic never plays audio. Each logic step it appends small requests to a list: "play effect N", "start song M", "load the sound
set for stage K", "stop everything". The host reads the list after the step and hands it to the audio engine.

- **Why:** the logic stays deterministic and framework-free, the sound engine can be swapped (or muted for tools and tests), and the
  requests are data you can record, compare and replay.
- Use plain ids, not file names or engine objects. A table in the data (one per pack or mod) maps ids to assets, so redrawn or
  remastered sound is an ordinary data layer.
- Give requests a step number. The audio thread plays them at the right moment even when the frame rate and the logic rate differ.
- Keep music requests in the same list as effects. "Start the boss song" is a game event like any other, ordered with the rest.

## Duplicate suppression per step

When many objects ask for the same effect in one step (ten bullets fired, five enemies hit), play it once.

- Rule: drop a request when it equals the last one accepted in the same step. Reset at the start of each step.
- Without it, identical sounds stack: the volume jumps and the attack becomes a click. With it, a wall of shots reads as one strong
  sound per step.
- Variant: one accepted request per effect id per step (not only the last one), or a short per-effect cooldown of a few steps for
  very frequent sounds (shots, pickups).

## A rate-limited queue

The old hardware could take only one request per video frame. A ring buffer collected the requests and a sender passed one on per
frame. That spread bursts out over a few frames, and when the ring was full the oldest request was dropped.

- On a modern engine you do not need the limit for bandwidth, but a small version of it is a useful mixing tool: cap new effect starts
  per step (for example 2-4) and let the rest wait a step or two, or drop them when they are older than a few steps.
- Queue latency is part of the feel. Requests that wait more than about 3-4 steps (50-70 ms) start to feel detached from what caused
  them. Drop such requests rather than playing them late.
- **Clear the queue at screen and mode changes**, so a burst from the last moment of play never sounds over a menu or a fade.

## A voice budget with stealing

The old sound chip had a fixed number of voices (for example 8), shared by music and effects. An effect took a voice from the music
for as long as it played, and the music part on that voice went quiet until the effect ended.

This is the main reason those soundtracks stay clear in busy scenes. Keep it on purpose:

- Give the mix a fixed budget of effect voices (for example 4-6) and mark which music tracks may be borrowed (lead and drums usually
  stay; pads, arpeggios and doubling parts give way).
- Give every effect a priority. A new effect takes a free effect voice, then the oldest lower-priority effect voice, then a borrowable
  music track; when it cannot get any of these, it is not played.
- When the effect ends, the music track comes back at its current note, not from where it stopped, so the song keeps its time.
- Ducking (lowering the music under effects) is the soft modern cousin; stealing is sharper and more readable. Try both.

## Sound sets per stage

The old hardware had little sound memory, so each stage loaded its own set: shared effects, the stage's instruments and the stage's
song. The boss song was a second small load during the stage that kept the instruments and replaced only the song.

- Even without the memory limit, grouping sound by stage keeps loading and memory predictable and gives each stage its own palette
  of instruments.
- Load during a fade or a black screen. If the logic must wait for a load, make the wait part of the flow (a fade that holds until
  the set is ready) rather than a stall in the middle of play.
- A mid-stage load (the boss song) should replace only what changes, and be requested a little before it is needed: the script can
  ask for it during the warning or fly-in.

## Sequenced music rather than streamed audio

The old music was a sequence (notes, instruments, tempo, loops) played by a small program, not a recording. That is why it could share
voices with effects, change tempo, loop exactly and fit in a few kilobytes.

- For a new game, a tracker or MIDI-like format (or an adaptive-music middleware) keeps these properties: exact loop points, stems
  that can be muted or brought in by game state (intensity layers for the boss, the low-health layer), and songs that move cleanly
  into one another at a bar line.
- Streamed recordings are simpler and sound richer, but stealing, layering and seamless changes then need extra work: separate stems,
  marked loop points and crossfades.

## One shared echo for everything

All voices went through one echo (a delay with feedback and a filter) set per stage. That put music and effects in the same space and
gave each stage its own acoustics: a cave sounds different from open space.

- Recipe: one reverb or echo send bus for all sounds, with its settings in the stage data (delay length, feedback, the filter on the
  repeats, wet level).
- Change it at stage loads, not during play, unless the change is an effect in itself (entering a cave in the middle of a stage).

## The "16-bit warmth"

Much of the period sound comes from low sample rates and a soft interpolation filter when the samples were played back: highs are
rolled off and the attack is slightly rounded.

- To get it on purpose: author or resample instruments at low rates (for example 16-32 kHz), play them back with smooth interpolation
  rather than sharp resampling, and put a gentle low-pass on the instrument bus (for example starting around 8-12 kHz).
- Leave effects that must cut through (warnings, pickups) a little brighter than the music.

## Testing sound without listening

- Record the sound requests per step beside the other replay values. Compare the port's requests with the reference run, step by
  step. This is cheap and exact, and it catches most sound bugs (wrong id, wrong step, missing or doubled request).
- Compare the requests both before and after duplicate suppression: the first catches logic bugs, the second the rule itself.
- Do a mutation check: break the rule on purpose (no suppression, a request one step late) and make sure the test fails.
- Judge the mix itself by ear, against a reference, at a few chosen moments: the start of a stage, a busy fight, the boss, a
  transition. Note what is heard, then look for the cause in the requests first.
- **Set up the listening check so the ear compares like with like.** Put the reference and the build side by side and let only one
  play at a time (pause one while listening to the other); write the checklist per screen in advance (boot jingle, intro, the quiet
  title, options, each stage's music, effects, boss, clear, game over, ending) with one question each, and ask the listener to report
  a difference as "which screen, what each one did, roughly when". When the requests already replay exactly, this check confirms the
  sound engine and the host; it rarely finds logic bugs, so keep it short.
- Turn every "is this how the reference behaves?" doubt left from the exact tests (a quiet screen, music under the pause screen, what
  an option changes) into one question on that checklist, and record the answer as a fact.

## Host side: latency and threading

- Run the mixer on its own audio thread with small buffers. A total latency of about 30-60 ms from request to sound is a good target
  for a shooter; measure it rather than guessing.
- **One buffer per logic step.** Render exactly one step's worth of audio per step and queue it (at 60 steps a second about 16 ms
  each); aim for about 2-3 buffers queued at the device. Requests then land on the step that made them, and the queue length *is* the
  latency.
- **Heavy work off the window thread, submission where the framework wants it.** Some audio APIs expect buffers to be submitted and
  serviced on the main thread. Let the audio thread do the costly part (mixing, synthesis, loading a sound set) and hand finished
  buffers through a lock-free queue; the main thread only submits them. A set load that takes tens of milliseconds then never stalls a
  frame.
- **Measure the low point.** Read the device's queue *before* submitting the new buffers: that is what a new sound waits behind. Read
  after, it looks a buffer or two worse than it is. Log it per frame with the other frame times.
- **Measure latency on the player's own screen, while someone plays.** An unattended run in a hidden or minimised window can be
  throttled by the operating system (fewer updates a second), which makes the queue look much longer than it is in real play. Log one
  real session and read the median, a high percentile and the maximum, not only the mean; a short peak right after start-up (while
  the queue settles after the first load) is normal. Check a high-refresh screen too (for example 144 Hz): the logic then runs on only
  some display frames, and the audio must still be fed per logic step, not per display frame.
- **Absorb rate drift by stretching, not by gaps.** When the logic rate and the audio rate do not divide evenly (a logic locked to the
  display's refresh, a slightly fast or slow audio clock), the queue slowly fills or empties. Resample each step's buffer by a tiny
  ratio (at most about 0.5 %, linear interpolation is enough, the phase carried from one buffer to the next) steered by the distance of
  the low point from the target. Far above the target (after a stall that the logic caught up on), drop whole buffers instead.
- **Start playing once the target is queued**, not with the first buffer, or the first second underruns.
- **Leave load time out of the timeline.** If loading a sound set has its own time (a simulated transfer, a decode), do not play the
  audio rendered during it; the game is standing still then, and playing it would push all later sound late.
- **Game pause and host freeze are different.** A debug freeze stops the audio at once (pause the device, drop buffers made while
  frozen). The game's own pause is a design choice: many old games kept the music playing under the pause screen and only stopped new
  effects. Decide it, rather than inheriting whatever the logic happens to do.
- Keep a mute switch for tools, tests and screenshot runs, and a switch that writes what was played to a WAV file: a per-second loudest
  sample from that file shows at once whether sound started where it should, without listening.

## An optional output stage for clarity and width

Old-hardware mixes are dull at the top (low sample rate, soft interpolation) and often near-mono in the middle. A cheap, host-side
output stage after the mixer can undo part of that without touching the sound engine, so the requests and the engine's own output
stay exact and the stage can simply be switched off.

- **Off must be a pass-through**: return the same buffer, so a dump with the stage off equals the engine's output byte for byte.
- **Treble lift**: one high-shelf filter (a biquad), about +4 dB from roughly 3 kHz up. Check by test: low tones keep their level,
  a high tone rises by about the shelf's gain.
- **Width**: split into mid and side, raise the side by about a third, join again. A mono source stays mono under this, so add a
  small room: four damped feedback combs and two all-passes, different lengths for left and right, about 10-15 % wet, fed with
  the mid signal. The two sides then decorrelate and a centred sound gets a little space without a long tail.
- **Safety**: lifting treble and width can push peaks over full scale; finish with a soft limiter (linear up to about 75 % of
  full scale, a tanh bend above it) instead of letting values wrap.
- **State across buffers**: the filters run per buffer on a continuous stream, so every delay and filter memory must be carried
  across calls; test that cutting the input into odd chunk sizes gives the same output as one call.
- Do it on the audio thread before the dump file is written, so a recording is what the player heard; apply it before any
  drift-correction resampler, whose stretch is small enough that linear interpolation does not undo the lift.
- Per-voice panning needs the engine to expose its voices; if it only gives a mixed signal, the mid/side route above is what is
  left.

## Stop, fade and silence are requests too

- Have both a **cut** (stop everything within a frame: at screen changes, before a load) and a **fade-out** (over a few seconds: the
  end of a scene). A screen change that queues the cut first means the next screen starts silent even if its own first request is
  only a fade; a quiet title screen can simply be the result of that order, not a missing song.
- When something "plays silence", check the requests before the sound engine: a fade request on an already quiet mix and a cut queued
  by a mode change look exactly like a broken engine.
- A sound engine that boots needs a few frames before it answers; give it those frames before the first load rather than retrying.
- **Pause is a pair of requests too.** On pause the logic sends one "pause" request: the sound engine plays a short cue and then
  holds the music (for example: stops advancing its sequences and silences the voices) instead of the game muting the output. On unpause one
  "resume" request lets the sequences carry on from where they stood. Send each once, on the change, not every paused step; and a
  developer freeze in the host is a different thing (it stops the audio output itself) that should not ship as the pause button.

## Implementation checklist

1. Logic emits sound requests per step (ids, with the step number); the host plays them. Recorded in replays.
2. Duplicate suppression per step; a small per-step cap on new effect starts; the queue cleared at screen changes.
3. A voice budget with priorities and stealing (or ducking as a softer choice); music tracks marked borrowable.
4. Sound sets per stage, loaded during fades; the boss song requested ahead of time.
5. Sequenced or stem-based music with exact loops and layers driven by game state.
6. One shared echo or reverb bus with per-stage settings.
7. Optional warmth: low-rate instruments, smooth interpolation, a gentle low-pass on the music.
8. Replay tests on the requests and a mutation check; listening checks at chosen moments.
9. Optional output stage (treble shelf, mid/side width, small room, soft limiter), off = pass-through.
10. Host: one buffer per step on an audio thread, 2-3 queued, the low point measured and logged, a small stretch for drift, load time
   left out; a decided pause behaviour; mute and WAV-dump switches; cut and fade-out as separate requests.
