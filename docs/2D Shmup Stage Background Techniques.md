# 2D Shmup Stage Background Techniques

Nov 8, 2026

## Purpose and scope

These are engine-agnostic recipes for the backgrounds of horizontal shoot-'em-up stages: the world scrolls right to left, the ground is flat, and depth comes from layers, per-row and per-column offsets, colour and pacing. It is a companion to *Pseudo-3D Shmup Rendering Techniques*, which covers curved ground, boss layers and the frame model.

Nothing here depends on any original game's code, data, addresses or art. Every number is an example to tune. "Typical" means a sensible starting point for this kind of game, not a measured average across the genre.

**Conventions.** Logic runs at a fixed step in a reference screen (say 320 x 240 units). "Row" and "column" mean reference rows and columns, so effects look the same at any output resolution. A layer's speed is given as a ratio of the **near layer**, the one the ship collides with, at 1.0.

**Frame view for a stage like this.** The logic writes it, and the renderer reads only this:

```
for each layer:   scrollX, scrollY, visible, drawOrder
per-row arrays:   rowOffsetX[layer][row], rowColourAdd[row]
per-column array: columnOffsetY[column]
single values:    playfieldTopRow, fadeLevel, fadeColour, paletteCyclePhase
sprites:          picture, position, depthBucket, flags
```

## 1. Layer structure

Three or four picture layers, plus sprites and the HUD, are enough for almost any stage. Old hardware usually gave two detailed layers and one simple layer that doubled as HUD, stars or water. A modern engine has no such limit, but the same restraint keeps the playfield readable.

| Layer | Job | Speed ratio | Notes |
| --- | --- | --- | --- |
| Backdrop | Sky, space, a colour gradient | 0 to 0.05 | Often a flat gradient with no tiles at all. |
| Far | Stars, distant planets or skyline | 0.1 to 0.3 | Loops. Low contrast. Stars use per-row speeds instead (section 2). |
| Mid | Structures, cave back wall, clouds | 0.4 to 0.6 | Loops or streams. Darker and less saturated than the near layer. |
| Near | Walls, floors, anything solid | 1.0 | Streams from the stage map. Sets the stage's position. |
| Front (optional) | Pipes, foliage, foreground girders | 1.2 to 1.6 | Thin and occasional. See section 5. |

- **A gap between ratios reads as depth.** About 1 : 0.5 : 0.2 separates clearly. Layers at 1 and 0.8 look like one layer that is slipping.
- **Give each layer its own position and accumulator** instead of computing `camera * ratio`. Layers can then stop, start and change speed independently, which sections 6 and 7 rely on.
- **Keep position in fixed point** (for example 16.16) and add the speed each step.
- **Value contrast shows what is solid.** If the player must ask "can I fly through that?", the near layer is too close in brightness to the mid layer.
- **Loop lengths:** make looping layers at least one and a half screens wide, so the repeat is not obvious.

## 2. Per-row effects

Each row of a layer takes its own horizontal offset from an array. How rows are grouped decides what the effect looks like.

| Grouping | Rows per group | Used for |
| --- | --- | --- |
| Single rows, short repeating pattern | 1, repeating every 16 to 30 rows | Starfields |
| Bands | 8 to 40 | Clouds, distant terrain strips |
| Gradient across rows | Each row differs slightly | Floors or ceilings that seem to recede |
| Wave | 1, with the value from a function | Water, heat, distortion |

**Banded starfield.** One sparse texture, and no particles.

1. At stage setup, draw a speed for each entry of a short list (for example 23 entries) from the seeded generator, between about 0.02 and 1.0 px per step and biased toward slow.
2. Each step, add each entry's speed to its own accumulator.
3. Each screen row uses `list[row mod listLength]`.
4. A prime or odd list length hides the repeat. Stars one row tall look fine with neighbouring rows at unrelated speeds, because no star spans two rows.

**Cloud or terrain bands.** Divide the layer into bands with speeds that change steadily with distance, for example 0.15, 0.25, 0.4, 0.6 from the horizon outward. Art with soft or empty band edges hides the shear between bands. If a band edge cuts through detailed art, interpolate the offset over a few rows at that edge.

**Receding floor or ceiling.** Interpolate speed across the rows from the slow far edge to the fast near edge. This is the cheapest way to make a flat strip look like a plane.

**Water ripple, heat shimmer.** `dx(row) = amplitude * sin(rowAngle + phase)`.

- Start with an amplitude of 1 to 4 px, a wavelength of 24 to 48 rows, and a phase step that gives a full cycle in about one second.
- **Anchor the wave to the layer.** Compute `rowAngle` from the layer's own vertical position, not the screen row, or the ripple will slide over the art when the camera moves.
- **Limit it to a region:** below a water line, or inside a band of hot air. Rows outside the region get plain scroll.
- Heat looks better with two sines of unrelated wavelengths added together. A single sine looks like water.

**Other things that animate over time:**

- Surface strips cycling 3 to 6 tile frames every few steps.
- Band speeds that change with a slow sine, so clouds seem to billow.
- Palette runs (section 8).

**Sampling.** Use point lookup for bands and stars and interpolate only for waves. Linear filtering across a hard band boundary produces a visible smear.

## 3. Per-column effects: sliding walls and moving blocks

Each column of the near layer gets its own vertical offset, so a piece of a wall can slide while the tiles stay ordinary.

- **Column width:** 8 or 16 reference px. A block is usually 2 to 8 columns wide (16 to 64 px).
- **Index columns by world position, not screen position:** `column = floor(worldX / width) mod count`. The offset then stays attached to the wall as it scrolls. Old hardware worked in screen columns and had to shift the table every few pixels, which is a common source of off-by-one errors in ports.
- **Reset and rewrite every step.** Clear the array to the default offset, then have each live block write its own columns. A block that dies or scrolls away can't leave a stale column behind.

**How offsets animate:**

| Motion | Recipe | Feel |
| --- | --- | --- |
| Patrol | Constant speed, reverse at two limits | Steady, predictable |
| Sine | `offset = amplitude * sin(t + columnIndex * stagger)` | Organic; the stagger makes a wave along the wall |
| Crusher | Fast close, hold, slow retract, on a state timer | Threatening; needs a warning |
| Staged doors | Blocks open one after another as the ship approaches | Corridor pacing |

A short shake or a 15-to-30-step pause before a fast move gives the player a fair warning.

**How collision follows.** One number must drive both the picture and the collision. Two ways work:

1. **The block is a logic object** with a hitbox, and it writes its position into the columns it covers. The hitbox and the art share a source, so they can't disagree. This is the best choice for a handful of blocks, and turrets attached to a block simply read its position.
2. **The map query includes the offset:** `solid(x, y) = mapSolid(x, y - columnOffsetY[column(x)])`. This suits long walls where many columns move and individual hitboxes would be wasteful.

Further rules:

- Update blocks **before** collision in the step, and draw from the same values.
- Decide what happens if the ship is squeezed: an instant kill, damage, or a push out toward the open side. Pushing into another solid must fall back to one of the others.
- The art needs something behind a moved column. Either the block's rows contain empty space, or the far layers show through the gap.
- Clamp texture sampling at column edges, or filtering bleeds one column's art into the next.

If only a few blocks move, textured quads drawn in the near layer's pass may be simpler than a column array. The array pays off when moving columns are part of a continuous tiled wall.

## 4. HUD band

Two layouts work:

- **Reserved band.** The top or bottom rows belong to the HUD and the playfield starts below them. `playfieldTopRow` is one number in the frame view.
- **Overlay.** The playfield covers the whole screen and the HUD sits on top. You get more play area, but HUD elements can hide threats, so make them dim or translucent where the ship is nearby.

The rules that keep it fixed:

- **Draw the HUD last, in its own pass, with an identity transform,** and clear any effect state first.
- **Scissor the playfield** to its band, so sprites and shake never leak into the HUD.
- **Start per-row arrays at the first playfield row.** Otherwise a wave's phase changes whenever the band's height does.
- **Exclude the HUD from everything local to the playfield:** shake, wave, additive water, mosaic.
- **Decide fades deliberately.** A stage-end fade usually includes the HUD, and a hit flash doesn't.
- **Bound the ship's movement** below the band in logic, not by clipping the picture.

## 5. Layer priority

A typical order, back to front:

1. Backdrop, far, mid
2. Sprites flagged as behind the near layer (enemies rising from pits, emerging from hatches)
3. Near layer, background part
4. Enemies
5. Player shots
6. Ship
7. Explosions and effects
8. Near layer, in-front part (overhangs the ship passes behind)
9. Front layer
10. Enemy bullets
11. HUD

- **Per-tile priority.** A flag on each near-layer tile says "in front of sprites". Natively, draw the near tilemap twice, discarding flagged tiles in the first pass and unflagged ones in the second. An alternative is to author two separate layers, which is simpler when working in a tile editor.
- **Sprites sort by a depth bucket first,** then by a stable key such as spawn order. Stable sorting prevents two overlapping enemies from swapping places each frame.
- **Enemy bullets go above anything that can hide them.** A player who dies to a bullet they couldn't see blames the game, correctly.
- **Front-layer budget:** keep it to about 10 to 15 percent of the playfield's height at any moment, in short stretches, and away from where bullets are likely to be aimed. Consider making it translucent when the ship is behind it.
- **Don't place enemies or hazards behind the front layer** unless the game shows them another way, such as an outline.
- **Sections can change the order** (a layer moves in front for a stretch). Keep draw order in the frame view.

## 6. Transitions

Trigger section changes by **stage position** (distance scrolled), not by time. Spawns and art changes then stay in sync whatever happens to the speed.

Ways to hide a swap, cheapest first:

| Method | Recipe |
| --- | --- |
| Off-screen streaming | Write new near-layer columns a margin ahead of the screen edge. The player only sees the art arrive. |
| Solid barrier | A wall or dark stretch fills the screen height, and far layers change while nothing shows them. |
| Empty stretch | The near layer ends, and only the far layer shows for a beat. Good for leaving a structure. |
| Colour fade | Brightness or tint steps toward black or white, swap at the extreme, then steps back. |
| Layer off, layer on | One layer disappears as another moves in front of it, gated on a moving split reaching its end. |
| Crossfade | Two far layers blend over 60 to 120 steps. This is native-only and very forgiving. |
| Scenery off, stars on | Turn every scenery layer off for a second or so and show only a starfield (or other per-row backdrop) and the sprites. Behind it, reset the maps and the camera and load the next section's art; then turn the new layers on. Between space and an interior, the jump reads as flying through an opening. |

- **Fades in fixed steps.** One level every 8 to 16 steps, from a counter. It looks deliberate and always takes the same time.
- **Apply a whole change on one step.** Layer set, palette and row arrays all come from one frame view, so no frame shows half of a change.
- **Budget a fixed number of steps for a load,** even if the engine loads faster. Don't let the logic wait on a real-time callback.
- **Ease far layers across a change.** Slow the old far layer to 0 before it is hidden, so its motion doesn't stop abruptly in view.
- **Clear ring-buffer maps** when a section ends. Otherwise old cells can wrap around and reappear in the next section.

## 7. Speed control

- **Ramps.** Each layer has a speed, a target and a step per update. A script command sets the target. A ramp of 0.5 to 2 seconds usually feels right, and shorter feels like a jolt.
- **Fly-in.** Start the stage with the layers very fast and brake to cruise speed. It shows the player the world is moving and hides the map loading in.
- **Script by position.** A changed speed then shifts when things happen, but not where.
- **A speed-up should also space out spawns.** Otherwise the screen simply crowds. Spawning by position largely handles this.
- **Stopping for a boss:**
  1. At the last map position, the script sets the near layer's target to 0.
  2. The far layer can keep drifting slowly, so the ship still seems to be travelling, or stop a little later for a sense of arrival. A creep below one pixel a step (for example 3/16 px, kept in a fixed-point accumulator) is enough. Let the boss end the creep when its fight begins, so the arena stands still.
  3. The boss's opening state waits for the near layer's speed to reach 0.
  4. Build the arena's final screen so it can stand still: no half-tiles or map ends in view.
- **Vertical position.** Three options, from least to most involved:

| Option | Recipe | When |
| --- | --- | --- |
| None | The background ignores the ship's height | Tight corridors, where exact walls matter |
| Visual drift | `layerY = -shipOffsetFromCentre * factor`, with factors like near 0, mid 0.08, far 0.03 | Open space; it adds depth and has no effect on collision |
| Following camera | The world is taller than the screen. The camera eases toward the ship by 1/8 to 1/24 of the distance per step, and clamps at the limits. Near layer 1.0, mid about 0.5, far about 0.1 | Tall stages where height is part of the level design |
| Wrapping camera | As the following camera, but with no limits: the layers' maps repeat vertically and the camera's position wraps at the map height | Open space with no floor or ceiling; the player can climb or dive for ever |

With a following camera, everything in world coordinates must subtract the camera in one place only. Bullets and enemies stored in screen coordinates need the camera's delta added each step, or they will slide when the ship moves. The ship's own screen position must also account for the camera moving under it, or its controls will feel slippery.

**Wrapping camera: endless vertical space.** A space section feels unbounded when the ship can fly up or down as far as it likes and the scenery keeps coming. It needs no tall map, only a map that tiles vertically and a camera that never stops.

1. **The ship pulls the camera, the camera pulls the ship back.** Each step take the ship's offset from a rest line, `d = (shipScreenY - restY) * k` with `k` about 1/32 (for example a rest line at the playfield's middle). Add `d` to the camera and subtract it from the ship. The ship settles back toward the rest line on its own, and the world scrolls instead: a soft spring, not a hard lock. Holding up keeps the ship a little above the line and the world flowing down past it at the speed the player would have flown. Keep `d` and the camera in fixed point (for example 1/256 px), or small offsets round to nothing and the ship drifts without the camera following.
2. **Wrap the camera, not the world.** Keep the camera as an unbounded number but use `cameraY mod mapHeight` for drawing, with each layer's map a seamless vertical tile (for example 512 px tall, two screens: tall enough that the repeat is not seen at once). The shader samples with wrap addressing, so there is never an edge.
3. **Offset the layers' repeats.** Give the far layer the same camera plus half a map height (for example +256 px), and/or a speed ratio. Then the near and far repeats never line up, which is what the eye catches first.
4. **Objects ride the near layer's camera.** Enemies and bullets read the near layer's vertical scroll (the wrapped value) for their screen position, or keep world Y and subtract the camera in one place, as above. Spawn them relative to the screen, not to the map, since the map position means nothing in a wrapping world.
5. **Per-row effects stay screen-fixed.** A banded starfield (section 2) behind the wrapping layers can ignore the camera completely: its rows are a screen pattern, and stars have no height to betray it. That leaves the near scenery to show the vertical motion and keeps the far stars as a calm, constant reference.
6. **End the section under cover.** When the space section ends (a fade, a searchlight-dark entrance, a wall), reset the camera to 0 behind it and switch to the bounded maps of the next section (section 6).

Pitfall: horizontal streaming still works as usual (columns enter on the right), but the vertical wrap means each streamed column must be written for the whole map height, not only the rows in view.

## 8. Colour effects

**Per-row additive glow.** `colour = min(colour + band[row], 1)`.

- Use it for nebula bands, a light from one edge of the screen, or haze at the horizon.
- Apply it to **one layer only**, usually the far or mid layer. Applied to everything, it lowers contrast and washes out the bullets.
- It can be stepped (6 to 10 flat bands, retro) or smooth (one value per row, or interpolated).
- Additive light vanishes on already-bright art, so paint the layer dark if it will glow.
- **Subtract or multiply for the opposite.** Darkening the top and bottom rows gives a cave or a tunnel feel at almost no cost.

**Additive or translucent whole-layer effects.** For water or glass, composite the scene including sprites, then add or blend the effect layer on top, so everything inside it picks up the tint. See the flooded-level recipe in the pseudo-3D note.

**Palette cycling.** Shift a run of 4 to 8 palette entries by one every few steps.

- Uses: shimmering water, running lights, flowing energy, conveyor belts, warning stripes.
- Keep art indexed with a palette texture and it's a single uniform. With RGBA art, keep a separate index mask for the animated areas, or fake it by scrolling a small gradient through them.
- A single entry set randomly on rare steps gives twinkling lights. Use the deterministic generator if the draw can affect anything else.

**Tint per section.** Lerp the whole palette toward a section's colours in fixed steps. A stage can move from dawn to dusk with no new art.

**Alarm pulse.** Add red to one or two layers using a triangle wave. It works for sections with a timer or a boss about to arrive, and never reduces bullet contrast if the bullets aren't included.

## 9. Pitfalls

**Layers and scroll**

- Layer speeds too close together, or all exact multiples of each other: the layers visibly lock into step.
- Rounding each layer's position separately at low resolution: layers jitter against each other during slow scrolling. At high resolution, either let slow layers move at sub-pixel precision or snap every layer to the same reference pixel grid, and pick one.
- Interpolating rendered positions across a loop's wrap: the layer flies backward for one frame. Unwrap before interpolating.
- Tile seams at non-integer scale. Clamp or pad the atlas, or render the layer to a reference-size target and scale that.

**Row and column effects**

- A wave computed from the screen row while the camera moves: the ripple swims over the art.
- Effect arrays indexed from the top of the window instead of the top of the playfield: everything shifts when the HUD changes.
- Sliding columns indexed by screen position: walls jump by one column at every column boundary.
- Offsets that replace the scroll instead of adding to it (or the reverse): a block jumps when the camera moves.
- A collision test run before blocks move: the ship dies on a gap that is visibly open, by one step.
- Stale columns after a block dies, when the array isn't reset each step.

**Readability**

- A near layer the same brightness as the mid layer: the player can't tell what is solid.
- Busy far layers behind bullets. Bullets need a value and colour that no background layer uses.
- Additive glow reaching the near layer or the sprites: bright art clips to white and detail disappears.
- A front layer hiding bullets or the ship.
- A strong full-screen wave during tight dodging. Save big distortion for moments without bullets.

**Pacing and transitions**

- Triggers based on time instead of position: pausing or slowing the scroll desynchronises the art from its enemies.
- A boss starting before the scroll has stopped: it starts from a different place each time.
- A layer that stops dead instead of ramping, or a far layer that keeps moving while the near one stops with no reason in the art.
- Enemies placed relative to the screen during a camera move, then appearing to skate over the ground.
- Enemies attached to the near layer forgetting the layer's movement once the speed changes. Attached objects add the layer's delta every step.
- Relying on art the previous section or stage left loaded. It works in a straight play-through and breaks when the stage is started from a menu, a continue, a demo or a debug jump. Every section loads every picture it draws.
- Layer speeds owned by two systems at once (the script and a big enemy that stops the scroll). Give the scroll one owner per section and hand it over explicitly.

## Implementation checklist

- [ ] Each layer has its own fixed-point position, speed, target and ramp.
- [ ] Row and column effects are arrays in the frame view, with neutral defaults, written fresh each step.
- [ ] Column offsets use world columns, are reset each step, and are updated before collision.
- [ ] Section changes are keyed by stage position and applied on one step.
- [ ] Draw order is data, and sprite sorting is stable.
- [ ] The HUD is the last pass, unaffected by playfield effects.
- [ ] Enemy bullets stay above every layer, and no layer shares their colours.
- [ ] Fades and loads run on counted steps.
