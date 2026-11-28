# Milestone 11: CRT look v2

Roadmap "After publication: CRT look v2" (user decision 2026-11-22). Own shaders written from the ideas (beam profile, halation, phosphor decay, smear, curvature; no copied code), on top of the M9 display filters. Model: Sonnet 5.5. Plan approved 2026-11-22.

## Design
- The M9 filters (`Shaders/Post.fx`, one pass) stay as they are. Two new filters, **CRT v2 light** and **CRT v2 heavy** (`DisplayFilter.CrtLight`, `CrtHeavy`, after `Crt` so saved settings stay valid), go through a new shader `Shaders/Crt2.fx` and, from step 2, a small chain of passes in `PostFilter`.
- Light: beam profile, aperture grille, grade, mild halation. Heavy: adds curvature with rounded corners and vignette, stronger halation, signal smear, phosphor decay.
- UI overlays still draw after the pass, straight to the window.

## Steps
1. `Crt2.fx` single pass: beam profile (gaussian across each source line, wider for bright pixels), aperture grille, grade; heavy adds curvature, rounded corners, vignette. Wiring in `PostFilter`, labels, menu text. Picture tool: `AXELAY_RECORD_FULL=1` with `AXELAY_RECORD=<folder>` saves the full window every 60th draw (at most 20).
2. Halation: downsample and blur chain at low resolution, added in the final pass.
3. Phosphor decay (history target, heavy only) and signal smear; heavy tier complete.
4. Tests (filter cycle, labels, settings round trip) and the techniques document recipe.
5. User judges light and heavy; tuning; wrap-up.

## Log
**Step 1 done (2026-11-22):** both tiers draw (checked from full-size pictures of `--stage 3`'s weapon select). Found: on this PC the window's back buffer is 1536 x 864 in fullscreen (Windows display scaling), about 3.9 window pixels per source line, so the game draws below the monitor's own resolution; the CRT look needs more pixels per line to show a mask well (open item: whether to make the game DPI-aware). Run the pictures with the repo pack (`assets/base` as the first argument), since a stale `%AppData%/Axelay/pack` without the boot ROM shadows it.

**Step 2 done (2026-11-22):** halation chain in `PostFilter.Halation`: the bright part of the 4x target drawn into a 128 x 112 target (four taps per texel), then a nine-tap blur across and down (two texels per tap), added in the final pass after the beam and the mask (light 0.18, heavy 0.30). Techniques `Bright` and `Blur` live in `Crt2.fx`; the glow texture is on sampler 1 (its state set to linear clamp in code, the shader's sampler_state is not relied on). Checked from full-size pictures: a soft glow around the bright lines and text.

**Step 3 done (2026-11-23):** heavy tier complete. Phosphor decay in `PostFilter.Persist`: two full-size history targets in turn, each draw keeps the brighter of the new frame and the last one times `DecayAfter(seconds)` (0.45 per 1/60 s, nothing left after 0.1 s), timed by a clock so it does not depend on the draw rate (draws are not tied to logic steps); starts from black whenever the heavy filter was off for the previous draw. Halation and the final pass read the persisted frame. Signal smear in `Crt2.fx`: each pixel takes 18% and 10% from half and one source pixel to its left. Stills show the smear; the decay needs motion, so it is left for the user's judgement (step 5).

**Step 4 done (2026-11-23):** tests in `Axelay.Game.Tests` (`SettingsTests`: the new filters go after the old ones, labels, file round trip; phosphor decay depends on time, not draws; the cycle's ends updated in `OptionsMenuTests` and `SettingsTests`): 71 passing, 1 skipped (build folders sac1487, sac1488). The menu's filter description was rewritten to fit the panel (a test checks its width). Techniques document: new section "A fuller CRT look: beam, halation, decay, smear, curvature".

**Step 5 done (2026-11-23):** the user played both tiers and judged them good; no tuning needed. Wrap-up below.

## Milestone 11 results
- CRT v2 light and heavy are F7 filters next to the M9 ones (which are unchanged and still not judged by the user). Light: beam profile, aperture grille, halation, grade. Heavy: adds curvature with rounded corners and vignette, signal smear, phosphor decay, stronger halation.
- Code: `src/Axelay.Game/Shaders/Crt2.fx` (techniques `Crt2`, `Bright`, `Blur`, `Persist`), `PostFilter` (`Persist`, `Halation`, `DecayAfter`), `DisplayFilter.CrtLight/CrtHeavy`. Picture tool: `AXELAY_RECORD_FULL=1`.
- Tests: `Axelay.Game.Tests` 71 passing, 1 skipped; the other projects were not changed and not re-run (last full run 577 + the 2 new game tests).
- Recipe: techniques document, "A fuller CRT look: beam, halation, decay, smear, curvature".
- Open: the game gets a scaled-down back buffer (1536 x 864 on the user's fullscreen) because it is not DPI-aware; making it DPI-aware would give the CRT looks more pixels per line.

## Next session starts here
Milestone 11 is complete. The next milestone is not yet chosen (handover notes, "Carried into Milestone 12").
