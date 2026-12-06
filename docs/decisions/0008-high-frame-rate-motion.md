# 0008: High-frame-rate motion (blending the drawing between logic steps)

Status: Accepted 2026-11-28 (M16 step 1, plan approved by the user).

## Context
The logic runs at the console's rate (about 60 steps a second, `FramePacer`). On a faster screen (120, 144, 240 Hz) or with vsync off, the window draws each step on several refreshes, so motion judders. The user asked for true high-frame-rate motion: every drawn frame shows motion between two logic steps. `CLAUDE.md` allows interpolation or smoothing only through a recorded decision. Research: `docs/milestone-16.md` "Research results".

## Decision
- **The logic does not change.** Same steps, same rate; every replay test passes. Only the drawing blends.
- **Blending, not guessing ahead.** The picture shows a moment between the previous step and the newest one. This delays what is shown by **up to one step (about 16.6 ms)**, so input can feel up to a step later. On a 60 Hz screen (locked) the fraction is always 1: no delay and no change. Extrapolation (no delay) was not chosen: it overshoots on turns and on enemies that jump. Refinement (M16 step 4, 2026-11-29): at refresh rates the game does not lock to (144, 240 Hz, vsync off) the fraction comes from the time since the newest step, not projected a refresh ahead, because a projection runs past the newest step whenever the next one is due before the refresh and then stalls; the motion stays even at the cost of up to one refresh more (about 7 ms at 144 Hz). Locked at 60 or 120 Hz the delay is as stated.
- **What blends:** positions only: layer scrolls and table positions (the bend follows), per-line position tables, side-view layer and star scrolls, the stage 2 boss's mode 7, the stage 4 water camera, and sprites matched by their owner (Core tags each sprite entry with its object; the entries themselves stay as they are). Whole-pixel values only, as the view has them; no sub-pixel scroll (it would make ground objects jitter against the ground).
- **What snaps:** colours, palette, brightness and fades, HUD and text, tile and map changes, flags, all menu screens; and everything at a cut (stage start, a stage or view switch, a flow mode change, forced-blank steps, after a pause or menu) or when a single value jumps (the boss rush skip, a respawn, a boss moving a layer). When unsure, snap.
- **The look is an option.** Off draws exactly today's picture. The renderer gets today's view unchanged plus offsets that are 0 at fraction 1 or with the option off, so "off" is today's picture by construction, and a test checks it. The default is chosen with the user in step 5.
- **No restart.** The user's condition was a restart only if necessary. It is not: the option only zeroes the offsets, so it switches at once, mid-game.
- **Sprites move smoothly** only if their layer is drawn at the picture's size, so the sprite layer moves to the GPU (equal to today's layer at 256x224, tested).

## Consequences
- The picture no longer matches the console frame for frame while the option is on (it shows in-between positions). Picture checks against captures use the option off (fraction 1).
- Shots that flicker (drawn every other step) blend from their last drawn position.
- Objects made of many per-step sprites (explosions, boss parts, the wind laser) blend piece by piece when their owner and piece match, and snap otherwise.
- **Amendment (M18, 2026-12-01):** stage 2's boss moves its mode-7 scroll and centre only every other step, so a plain blend of the last two steps stood still half the time. Those four values now follow the average of two steps (a straight ramp, half a step behind), which also applies at fraction 1 on that screen; only while the option is on. The stage 3 boss's mosaic is a random hit-flash strength each step, so it keeps snapping on purpose. Menu screens keep snapping (CPU-composed, mostly still).
