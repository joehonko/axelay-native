# Milestone 19: a stronger, more distinct CRT look

Planned 2026-12-01 (plan mode, user approved). Model: Sonnet 5.5. Wish from M18: heavy CRT v2 was too close to light.
Only the heavy filter changed; light, the older filters and all logic are untouched.

## Results (done 2026-12-06)
- Step 1 (`08e6718`): stronger tube (curve, rounder corners, dark rim, darker edges), narrower beam (deeper gaps), red/blue
  convergence error growing towards the sides, more smear, and a slot mask (triads of 3 or 6 window pixels, dark slots shifted
  half a triad on alternate rows, brightness made up).
- Step 2 (`173695e`): glow 0.50 (light 0.18), warmer tint, interlace-style flicker (every other source row 10% dimmer, swapping
  each draw). Test `HeavyCrtGlowIsClearlyStrongerThanLight`.
- Step 3: the user judged it live (`--stage 2`, F7): mostly good, curve a bit too strong; curve lowered from 0.09 to 0.06,
  user: "looks good". Game tests 141 passing; next free build folder sac1596.
- Idea noted, not built: a true shadow-mask triad needs about 4K; the user's screen is 2K, so the slot mask above is the
  practical version.
- Code: `Shaders/Crt2.fx` (`Heavy` branches, `Flicker`), `PostFilter` (`LightGlow`, `HeavyGlow`, flicker phase).

## Next session starts here
M20 is not chosen yet: ask the user (open ideas in `docs/handover-notes.md` "Carried into Milestone 20").
