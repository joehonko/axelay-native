# Milestone 18: filter review and smooth-motion rough spots

Planned 2026-12-01 (plan mode, user approved). Model: Sonnet 5.5 (host-side work, no new routines of the original).
Scope: (4) judge the older display filters, (5) smooth motion's known limits (stage 2 mode-7 boss a little steppier, stage 3
boss mosaic snaps, menu screens snap). Classic logic and replays untouched; filter off and Smooth motion off stay identical.

## Step 1: filter review (done 2026-12-01)
The user tried the filters live (`--stage 2`, F7) and found all of them fine: no changes to sharp bilinear, scanlines,
shadow mask, soft bloom, colour grade or the first CRT. Step 2 of the plan (apply verdicts) is therefore empty.
One wish, for a **later milestone**: the CRT look could be pushed further, since the heavier CRT mostly adds a slight screen
curve over the light one and is not distinct enough. Not done here.
(The offline picture tools such as `--play` do not apply filters, so filters can only be judged in the window.)

## Steps 3-4: smooth motion (done 2026-12-01)
- **Finding (Verified by `Mode7BossProbe`, `AXELAY_BOSS7_PROBE=<file>`):** during stage 2's boss the mode-7 scroll changes only every other step (16,16,17,17,...), while the matrix changes every step. Blending the last two steps held still on every second step and jumped on the next.
- **Fix:** `ViewMotion.Mode7Offsets` takes the older view: scroll and centre follow the average of two steps (offset = (previous - newest)/2 + (older - newest)/2 x keep); `HeldMode7` keeps that lag at fraction 1. Without an older view the plain blend stays. Test `Mode7ScrollMovingEveryOtherStepRampsSmoothly`.
- **Left as is, on purpose:** the stage 3 boss's mosaic is a random hit-flash strength each step (blending random values means nothing); menu screens are CPU-composed and mostly still.
- Tests: Game 140 passing here (sac1593); other projects untouched. Next free build folder sac1594.
- **For the user to check:** stage 2 boss with Smooth motion on, vsync on, on the 144 Hz screen (`--stage 2 --boss`, F1 menu, Smooth motion): the background should now move evenly.

## Next session starts here
M18 is done (the user saw the stage 2 boss smoother, 2026-12-01). The next milestone is not chosen yet: ask the user (ideas: a stronger, more distinct CRT look; bullet-hell level; remixed stage order; art workflow; replacement music; a new public release).
