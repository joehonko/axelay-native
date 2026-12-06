# Pseudo-3D Shmup Rendering Techniques

Nov 7, 2026 · @R

## Purpose and scope

These are engine-agnostic recipes for giving a 2D shoot-'em-up a pseudo-3D look with flat art: curved ground, background-layer bosses, per-line distortion, and screen sections. They come from studying how 16-bit-era top-view shooters built these effects, then rebuilding them on a modern GPU.

Nothing here depends on any original game's code, data, addresses or art. Every number is an example to tune, not a value to copy. The 16-bit console tricks appear only as the idea behind each effect; the recipes are written for a shader or a sprite batch.

## Frame model: logic writes a frame view, the renderer draws it

Keep game logic and drawing apart. A fixed-step update (60 Hz is a good default) owns all state and produces a small **frame view** each step; the renderer reads only that view.

- **Frame view contents:** layer scroll positions, sprite list (picture id, position, flags), per-row parameters for each layer, palette or tint parameters, screen splits, and HUD values.
- **Per-row parameters are data, not rendering tricks.** Old hardware changed scroll registers between scanlines. Natively, the logic fills small arrays (one entry per row of a reference 240-line screen), uploads them as a 1D texture or uniform buffer, and the shader looks up its row. The same data then works at any output resolution: sample the array by normalised screen Y.
- **Work in a reference resolution.** Logic runs in a fixed virtual space (for example 256 x 224 units). The renderer scales it to the window, so effects defined per reference row stay consistent at 4K.
- **Keep the logic deterministic.** A seeded random generator, integer or fixed-point positions, and no reads of wall-clock time make replays, recordings and networked play exact. Smooth the picture with interpolation in the renderer, not in the logic.

## Curved ground and bending horizon

A flat, top-down ground layer reads as a planet curving away when each screen row samples the layer at a different vertical offset. Rows near the top skip more texture per row, so the ground compresses toward a horizon; a sky gradient fills the space above it.

1. **Build a row curve.** For each screen row y below the horizon, compute the ground's texture row: `v(y) = scroll + f(y)`, where f grows faster near the top (for example `f(y) = k / (y - y_horizon + d)`, or a hand-tuned table). Rows above the horizon draw sky.
2. **Upload it per step** as a 1D array of texture rows. Rebuild it only when the scroll or the curve changes.
3. **Sample in the fragment shader:** `uv.y = curve[screenRow]`, `uv.x = scrollX + (x - centre) * widthScale[screenRow] + centre`. A width scale below 1 near the horizon adds a perspective squeeze; 1 everywhere gives the classic flat-sideways look.
4. **Sky gradient:** a second per-row array of colours (or a gradient texture) drawn behind the ground. Fading the ground's top rows into it hides the horizon seam.
5. **Put objects on the same curve.** Enemies, shots and ground targets keep a flat-world Y in logic; the renderer maps it through a lookup table (flat Y to screen Y) built from the same curve, so sprites ride the bend. Scale sprites by the curve's slope at their row if you want them to shrink with distance.

**Smoothness:** the per-row tables are integers on old hardware, which steps visibly. At high resolution, interpolate between neighbouring rows' values in the shader.

## Parallax and scroll ramps

Two ground layers at different speeds give depth for free: for example, a near layer at 1 px per step and a far layer at about half that, each with its own curve.

- **Ramps instead of jumps.** Store each layer's speed with a target and a per-step change. A script command or an enemy sets the target; the speed eases toward it. Slowing both layers to 0 before a boss makes the arena feel like the ship has arrived somewhere.
- **Gate the boss on the ramp.** The boss's opening state waits until the layer speed is 0, so its entrance always starts from the same place whatever the player did.
- **Sideways follow.** Scrolling the ground a fraction of the ship's horizontal offset, clamped to the layer width, widens the playfield without a camera. For an arena with no walls, leave it unclamped: the ship is pulled back toward the middle by a small fraction of its offset each step (for example 1/32), the scroll takes twice that pull, and the player can fly sideways for ever (see the wrapping arena under background-layer bosses).

## Ground maps from blocks

A top-view stage's ground is long (several thousand pixels) but is built from a small kit, so it fits in little memory and the art team draws pieces, not one huge picture.

**Sizes (examples that work well):**

| Level | Size | How many |
| --- | --- | --- |
| Tile | 8 x 8 px, 16 colours from one of 8 palette rows | 400-800 distinct tiles per layer |
| Block (metatile) | 4 x 4 tiles = 32 x 32 px, stored as finished map entries (tile, palette row, flips, priority) | 200-270 per detailed layer; about 10 for a filler layer |
| Map | one block number per cell, 8 blocks wide (256 px, one screen) or 16 (512 px, two screens for the sideways follow) | 150-400 block rows (5,000-13,000 px) |

**Hiding the seams:**
- **Draw on the block grid.** Every block edge sits on a 32 px line, so the artist designs each block's four edges to continue into its neighbours: shared edge strips (a cliff edge, a road, a shoreline) are drawn once as tiles and reused at the border of every block that needs them. Most seams vanish because the same 8 x 8 tiles meet on both sides.
- **Flip whole blocks.** A map cell carries two flags: mirror (reverse the block's columns and toggle each tile's horizontal flip) and vertical flip (the same for rows). One drawn block gives four, and a mirrored copy placed beside the original always matches at the shared edge. Use it heavily for symmetric terrain (valleys, canals, structures seen from above).
- **Stagger the filler.** A repeating background layer (clouds, sea, rubble) can be just 8 blocks in two rows of four. Lay them like bricks: every pair of rows shifts the pattern sideways by half its width (2 blocks). The repeat then runs diagonally, and the eye no longer finds the grid. Combine with a slower scroll than the ground's so the two repeats drift apart.
- **Reuse runs of rows.** A long map can repeat whole sections (for example the same 48 block rows twice) with a few cells changed; with the flips and the stagger nobody notices, and it halves the map.
- **Detail on top, not in the blocks.** Enemies, ground targets and craters are separate objects or tile edits (next section), so the blocks stay generic and repeatable.

**Streaming and drawing:**
- Old hardware keeps only a ring of map rows (for example 16 block rows, 512 px) in video memory and writes the next row as the scroll passes each 32 px line, into ring row `(start - n) mod 16`. A native renderer can keep the whole map as a texture or an array of block numbers and look up `block -> tile -> texel` in the shader, so nothing streams at all. If you stream anyway (very long or generated maps), clear rows that leave the ring so old rows cannot wrap back in.
- The curve (above) samples this map, so the block grid gets compressed near the horizon like the rest of the picture; blocks need no special art for that.
- **Pitfall: filtering across tiles.** With linear filtering, or with scaling by a non-integer amount, neighbouring atlas tiles bleed into each other and the block grid shows as faint lines. Expand the map into one large texture at load, or pad each tile in the atlas by one texel, or draw the layer at the reference size first and scale that.

## Destructible ground as tile edits

Walls, buildings and turrets that belong to the ground look best when they are part of the ground layer, not sprites over it. They then bend with the horizon and scroll exactly with the terrain.

- **The enemy owns a rectangle of map cells.** Its logic writes tile ids into the background tilemap: an idle frame, an attack frame, a cracked frame, and finally rubble or blank cells.
- **Animate by swapping tiles on a timer.** A short list of tile pictures per enemy, stepped every few frames, is enough for doors opening or towers collapsing row by row.
- **Use the same map for collision.** A tile flag says solid or not. Shots and the ship test the map cell under them, so a broken wall stops blocking without separate collision shapes.
- **Keep a small logical object for each one.** It holds hit points, a hitbox and the cell address. Destroying it writes the broken tiles and spawns debris sprites at the cell's world position.
- **Map streaming:** if the tilemap is a ring buffer filled ahead of the scroll, write enemy edits into the same buffer and clear cells that scroll out, or old pictures reappear on the next lap.
- **Know how long a patch lasts.** An edit written into a streamed map lives only until the streamer copies those cells from the map again. Sometimes that is exactly what you want: a wreck stamped over a boss's layer disappears by itself when the layer scrolls the next picture in. Decide it on purpose for each edit: keep a list of patches and reapply them after each fetch, or let the fetch wipe them.
- **Damage stamped into a ship drawn as background.** A capital ship can be a background layer with its turrets and pods as small objects riding it. When a part opens, closes or bursts, it writes a small tile picture (open, closed, broken) into the layer at its own place. The hull shows its scars after the part is gone, at the cost of a few rows of tile numbers per part.

## Background-layer bosses

A boss far larger than any sprite budget can be a whole background layer. Its state machine moves it by scrolling that layer, and its moving parts are ordinary sprites that add the layer's movement each step.

&#91;embedded content: background-layer boss · one delta drives every part\]

- **One source of motion.** The boss sets speeds for its layer each step. After the scroll moves, compute the delta (previous minus new position) and add it to every part. Parts never compute the body's position themselves, so nothing drifts.
- **Hitboxes are separate objects.** The body is just pixels. Put invisible hitbox objects where the weak points are and move them with the delta. A hitbox can grow or shrink as the boss sinks or rises.
- **Flatten the horizon for the fight.** Switch the boss layer's row curve to a flat one (every row at the same offset) while it is on screen. Use a second, gentler perspective table for its parts' Y, so they sit on the body instead of on the curved ground.
- **Parts as a small family.** Rotating pieces on an orbit (angle step per frame, radius from a sine table), pods circling a core, emitters that fire on a timer, and columns that spawn segments. Each holds a reference to its parent and dies when the parent enters its destroyed state.
- **An orbit with a near and a far half.** Drive a part with two turning angles: one sine for X, the sum of two sines for Y. When the Y offset is positive the part is in front: draw it before the body. When it is negative, flag it and draw it after the body, so the body covers it. With two passes around one body, flat sprites read as a ring going round it, and nothing is ever hidden by a missing draw.
- **Rising from a surface.** Let one number be the body's height, integrated with an acceleration, and let every part and hitbox read it. While the body crosses the water line, spawn droplets on both sides at a distance that shrinks as it clears; braking with a smaller opposite acceleration gives it weight. Shake the far layer by a random pixel or two beforehand, so the player knows something is coming.
- **Sway by moving the layer, parts by moving against it.** Add a slow sine to the layer's scroll for the sway, and subtract the same amount (in world units) from the body's logical X. The body stays put in the world's terms, and everything attached to it needs no special case. Take any scenery-relative movement from the stage's own scroll position, not from the swayed value, or shots will wobble with the boss.
- **A boss you can circle round: the wrapping arena.** With an unlimited sideways follow (no clamp, see "Sideways follow" above), holding left or right never meets a wall: the ship stays near the middle and the world slides past for ever. A background-layer boss joins in with three rules:
  1. **The follow moves objects too.** Each step, take the sideways scroll's change in whole pixels and add a fraction of it to every object's X, the boss included (for example half, so objects sit between the near ground and the far layer).
  2. **Object X wraps at the screen width.** Keep X as a fixed-point number that wraps at 256 reference pixels (or whatever one lap should be). An object pushed off the right edge comes back on the left, with no special case.
  3. **The boss layer's scroll is computed from the boss's X** every step (`layerScrollX = anchor - bossX`, signed). The picture always sits where the logic says the boss is, so it leaves on one side and slides back in on the other, its parts and hitboxes with it.
  Put a slowly drifting cloud layer underneath that wraps too (at half the follow's speed, say), and the scene reads as flying in circles round the boss, though only one boss and one screen's width of world exist. Shorten the fight's timer while the boss is on the far side if it should not hide there for long.
- **Damage as a repaint.** Keep a damage number and pick the armour's tile picture from it in a few bands, repainted every step so a flash or an animation can't leave the wrong art. Flash by lightening just the few colours used by the hit part toward white with a countdown.
- **A death tear.** Give even and odd screen rows two different sideways offsets and spread them apart over time, while the body sinks and its colours fade. The comb effect costs two numbers and reads as the image coming apart.
- **Rising out of a liquid floor.** Keep the body on its own layer, flat, and show that layer only down to a split line that sits where the body meets the surface; the floor layer shows below. As the body rises, the split line moves down the screen. Hide the join: shift the floor layer's vertical scroll by a few pixels one way above the line and the other way below it (the amount follows a slowly growing wave phase), and between the two let the floor run at plain one-for-one scroll (no perspective compression) for a few dozen rows, so the two halves never show a seam. Darken the last 16 rows of that band with a growing grey subtracted from the floor layer only (0, 1, 2 ... 16 steps of a 31-step ramp) so the seam reads as a shadow where the body stands in the liquid, with the body and its sprites left bright.
- **Arms as chains of sprite blocks.** A limb far larger than a sprite can be a few 3 x 3 grids of 16 x 16 sprites laid along its joints: start at the hand, step back by the elbow's offset twice, then by the shoulder's twice, and draw a grid at each step. Draw only the cells of the grid the step direction reaches (the rows the Y offset reaches and the columns the X offset reaches, more of them as the offset grows) so overlapping grids don't spend the sprite budget twice. A hand is an ordinary multi-piece sprite drawn first.
- **A body that melts.** Give the boss layer one vertical-scroll value per row (a table that starts as the flat value). Each step, for every row from a moving start row down, subtract 1 from its value on a coin flip, with the start row falling to 0. Rows lower on the screen drift further from their true place, so the picture smears into vertical streaks that grow from the bottom up. The same table costs nothing when the body is whole. End it by switching the layer off outright when the smear is done: however long it runs, a random walk leaves a few rows still landing on the art, and those stay as stray dashes.
- **A wreck that opens from the middle out.** When a boss drawn on a tile layer dies, rewrite its tilemap a row pair per step: the row just below the centre line and its mirror just above it, moving outwards. The inner rows get empty tiles; the outer few get a wreck pattern, the upper copy being the lower one flipped vertically, so one small table of tiles serves both. Over a dozen steps, under a cloud of blast sprites and a small random shake of the layer, the body splits open and leaves broken stumps at the top and bottom edges, which the chase that follows scrolls away. It costs no new art layer, only a few rows of tile numbers.
- **Let an object drive the layer.** When a boss's last form is a background layer, keep a normal object as its body: it rides the scenery, takes hits, drifts and slides off like any enemy, and each step the layer's scroll is set from it (`layerX = anchor - bodyX`, `layerY = anchor - bodyY`). All the usual object code then moves the picture, and nothing about the layer needs its own logic.
- **Fade a new form in, then let it breathe.** Bring the next form's colours up by scaling its palette with a weight that grows from 0 to 1 over a few seconds. Afterwards keep the weight pulsing with a triangle wave plus an offset (for example between 0.5 and 1), so the creature seems to breathe. The same weight goes to white for a hit flash.
- **Shake with the layer, not the sprites.** While the core bursts, set the boss layer's vertical offset to a random 0-3 pixels each step. The parts stay steady, so the body seems to shudder under them.
- **A chase to finish.** When the last form breaks, speed the far layer up over a second or two and add a constant sideways drift to everything that rides the scenery. Wreckage and debris stream past, and the stage end starts once the body has slid off the screen.
- **Phases by state number.** Arrive, fade in, first form, recentre, load new art, fade, second form, destroyed, explosions, exit. Give each phase a single entry condition (speed is 0, all parts dead, a timer).

## Per-line wave for entrances and transformations

Shifting every screen row sideways by a different amount makes a layer ripple, tear or shimmer. Use it to hide a boss arriving, changing form, or warping in.

- **Offset table:** `dx(y) = amplitude * sin(y * frequency + phase)`. Advance the phase each step; ramp the amplitude up, hold, then down to 0.
- **Shader:** add `dx[row]` to the layer's texture X. Applied only to the boss layer, the ground stays steady behind it.
- **Swap art behind the effect.** While the wave is strongest (or while a fade runs), replace the boss layer's tiles and palette with the next form's. Keep a fixed number of steps for the load so the logic stays deterministic, even if your engine loads faster.
- **A liquid floor (lava, water) under the bending horizon:** give the floor layer a permanent shimmer: the offset table is one block of 32 rows repeated down the screen (a flat band of rows at the top, none of the wave in the sky), `dx(i) = round(2 * sin(8 * i + 8 * ((scrollBack - scrollFront) mod 32) + phase))`, the phase moving 2 steps per frame. Two pixels of amplitude is enough; it moves the fine texture and the floor reads as liquid. Darken the far rows by subtracting a colour ramp (full strength at the horizon, fading to 0 over 16 rows) instead of adding fog: a hot floor then glows near you and sinks into shadow at a distance. Animate the liquid by cycling a handful of palette entries (a ring of 5 colours, one turn every 8 steps) rather than redrawing tiles.
- **Variants:** a large amplitude on a few rows reads as tearing; a small amplitude on all rows reads as heat haze; offsetting alternate rows in opposite directions reads as an interlaced glitch.

## Screen splits and moving sections

A split is a screen row where the drawing rules change: above it one set of layers and scrolls, below it another. Old hardware used a mid-frame interrupt; natively it is a row threshold in the shader or two draw calls with scissor rectangles.

- **Fixed split:** the HUD or sky band above, the playfield below, each with its own scroll and curve.
- **Moving split:** animate the split row (for example from row 40 to the bottom over several seconds). Draw the region below it from a different scroll or a flat copy of the ground; the picture then looks like a section dropping away or a wall rising.
- **Hide a layer for a beat.** Turning one ground layer off for a few seconds, while the far layer and sprites keep going, reads as a chasm or the floor falling out. Gate it on the split reaching its end so the change is hidden in motion.
- **Keep the split row in the frame view.** The logic decides it; the renderer only applies it, so recordings replay the same picture.

## Hit feedback: flashes, mosaic, fades

A large boss needs feedback that does not depend on sprite flicker.

- **Weighted colour fade:** keep a flash weight that jumps to its maximum on a hit and falls by a fixed step each frame. The shader blends the boss layer's colours toward white or a hit colour by that weight: `colour = mix(base, flash, weight)`.
- **Whiten by channel distance:** a flash that keeps the boss's shading moves each colour channel toward full brightness by a share of its distance: `c' = max - (max - c) * k`, with `k` rising from about 0.6 back to 1 over a few frames (four steps such as 0.62, 0.75, 0.87, 1.0). Dark parts brighten most, so the shape stays readable. A big body split over two colour groups can update one group per frame, alternating, which halves the cost and adds a slight shimmer; the last step lands on the true colours, so nothing stays lit.
- **Flash as a damage gate:** while the flash runs, ignore further hits (or bank them). Continuous fire then gives a steady beat of flashes (for example 8 steps each), the player reads every hit, and the damage rate stays the same whatever the weapon's fire rate.
- **A living core:** a weak point that pulses on its own (two colours scaled by a triangle wave of a counter, for example `t = counter < 128 ? counter : 255 - counter`, scale `2t/256`, a step of 2 per frame) draws the eye to where hits count; switch both colours to black when the core is destroyed.
- **Mosaic pulse:** on a hit, pixelate the boss layer for a few frames by snapping UVs to a block grid (`uv = floor(uv / block) * block`). Pick the block size from 2 to 4 reference pixels with a short random value; take that value from the deterministic generator, so replays stay exact.
- **Phase fades:** fade a palette or tint toward black and back with a counted timer (for example 256 or 384 steps) when the boss arrives or changes form. A counted timer keeps every phase change on the same step each run.
- **Debris and blasts:** short-lived sprites (a timer, a picture that counts down) spawned in a ring of fixed offsets around the destroyed point read as a large explosion without particles.

## Side-scrolling stages

A horizontal stage drops the curved ground, so its depth and drama come from layer speeds, per-row and per-column offsets, section changes, and one big transformed boss. The same frame-view rule applies: each effect is a small array or a few numbers the logic writes and the shader reads.

| Effect | What the player sees | Native recipe |
| --- | --- | --- |
| Banded starfield | Stars at several depths in open space | A short list of per-row speeds (for example 19 rows) repeated down the screen; each row scrolls one star layer at its own speed. One texture, no particles. Pick each row's speed once at the stage start from the seeded generator (a few whole pixels plus a random fraction): every run looks a little different, and replays stay exact. |
| Additive gradient band | A glow or nebula tint over the far layer | A per-row colour added to one layer only (`colour += band[row]`), switched on by the stage script for a section. |
| Sliding wall columns | Blocks of a wall moving up and down independently | A per-column vertical offset array for the wall layer (one entry per 8 or 16 px column). Enemy objects own groups of columns and animate their offsets; collision reads the same offsets. |
| Section changes | Open space, then a corridor, then the arena | Change layer sets, splits and effects at scripted scroll positions, ideally under a short fade or behind a wall, so the swap is never seen mid-frame. |
| Fixed HUD band | The HUD stays put while layers below transform | A split below the HUD rows; every playfield effect starts at that row. |

**A rotating, scaling boss (the affine layer).** One large bitmap drawn with a 2x2 matrix and a centre point gives a boss that turns, leans and grows, with no extra art per angle.

- The logic keeps an angle (tilt) and a scale; the renderer builds the matrix each frame and samples the boss bitmap through it, clamping or wrapping at the edges.
- **Legs, guns and cannons are sprites attached by rotated offsets:** `part = centre + R(tilt) * offset`. Walking legs are two-segment chains with knee angles from a small table; the body rests on whichever foot is down, and falls with gravity when none is.
- **Damage on one weak point only** (a core hitbox that moves with the body) keeps a huge sprite readable. Other parts carry their own hit points and break off with a burst.
- **Death:** sink the body, lose hit points on every part (each bursts in turn), then dissolve the bitmap by clearing it in blocks over a few dozen frames.

**A charged beam.** The beam reads as dangerous because the charge is a full-screen lighting change, not just a sprite.

1. **Charge:** a per-row clip region shaped as a wedge from the cannon (two edges per row, narrowing over time) and an additive colour applied only inside it. A countdown drives both the wedge width and the colour strength, and sparks are thrown from the muzzle along the aim angle with a little randomness.
2. **Fire:** the beam is a chain of segment objects along the cannon's angle, each a hitbox, so it can be cut short by terrain or by the cannon turning.
3. **Colour pulse:** animate one or two palette entries of the beam art with the timer instead of swapping frames.
4. **End:** switch the clip region off on the step the beam ends; a leftover wedge for one frame is very visible.

**A horizontal beam with no art at all.** A straight beam fired along the scroll direction can be nothing but light: a band of screen rows (a top row and a height) times a clip region from the screen's edge to the muzzle, inside which a fixed colour is added to the background layers and the backdrop, never to the sprites, so ships fly through it and stay unlit. Grow the height from 0 to its maximum over the first frames and shrink it at the end (the height follows a triangle of the fire timer, capped), keeping the band centred on the muzzle row; damage the player only while the band is nearly full height and the player is on the muzzle's side within a few rows. A short charge with sparks thrown back from the muzzle warns first. One clip edge and three numbers per frame draw it.

**A wall bolt that fades as it narrows.** A variant of the same light-only beam for a hazard fixed in the scenery (an emitter that rides the scroll and strikes across the corridor at one of two set heights): keep a per-row table of clip edges (left edge, right edge; left above right means "no band on this row") that persists between frames, and let the bolt rewrite only the rows around its centre each frame. One timer drives everything: while it is above a threshold the emitter throws sparks (the warning), below it the half-height is timer / 8 + 1 rows and the added colour is a warm tint whose red is timer / 4 and green timer / 8, so the band thins and darkens together and needs no extra state. Each frame write the band's rows and also clear the two rows just outside it on each side, so a shrinking band erases its own old edges; clear a wide margin when the bolt ends or leaves the screen. Unlike the beam above, add the tint to the sprites as well (those that take part in colour maths), so a ship caught in it is lit; damage the player while they are within the half-height of the centre and on the open side of the emitter. If the emitter's x is off the usable range, keep last frame's edges rather than computing a broken one.

**A flooded level: translucent water with a moving surface.** The water is one extra layer and one number, the water line. Everything else hangs off them.

- **Add the water, don't blend it.** Draw the scene (far wall, near wall, sprites) into one image, then add the water layer's colour on top: `final = min(scene + water, 1)`. Where the layer is empty the scene is unchanged. Because sprites are in the scene, ships and enemies below the surface pick up the tint with no extra work, and dark rock stays visible through it.
- **Keep the HUD out of it.** If the HUD shares the water's layer, split at the HUD's last row: fixed scroll and plain output above, the camera's scroll and the additive pass below.
- **A vertical camera gives the surface something to do.** The camera follows the ship's height by a fraction of the distance each step (a sixteenth, say) and moves the ship back by the same amount, so the ship stays near a comfortable screen height and the world moves instead. At the camera's limits the ship moves freely. The near wall and the water scroll fully, the far wall at about half. The water line on screen is `waterHeight - cameraY`.
- **Waver only below the line.** Give the far wall a per-row sideways offset, zero above the water line and `amplitude * sin(rowAngle + phase)` below it. A few pixels of amplitude and a short repeating period (for example 32 rows) are enough. Advance the phase a little each step, and start `rowAngle` from the far wall's vertical position relative to the camera, so the wave stays attached to the wall as the camera moves. Leaving the near wall straight keeps collision readable and sells the depth. Skip the rows entirely when the line is off the bottom of the screen.
- **Animate the surface as a strip.** Only the top two rows of water tiles are drawn with detail, cycling a few frames every few steps. The body below is one repeated tile, so the water's depth costs nothing.
- **Shimmer by palette.** Rotate a short run of the water's colours by one entry each step; the shimmer needs no new art.
- **Sell the contact with small objects.** When the ship is in a narrow band around the surface, spawn a short-lived splash at the water line under it, with a small random drift up and back. Anything else near the surface (shots, debris) draws a one-step ripple sprite at the water line, a random frame of four. Deep down, a small random chance per step gives bubbles or sparks at the ship.

**Living tails and bodies from one number.** A long creature looks alive with no skeleton and no per-segment state beyond a few values.

- **Tail as a delay line.** Keep a small array of angle offsets. Each step, write a new value at the root (a slow sine) and pass the older values one place down the array, damping each a little. Walk from the body: for each segment, add the delayed offset to a base direction, advance a fixed length along that direction, and draw a small sprite there. The wave then travels down the tail by itself. Slowing the sine or changing the base direction turns the same code into a dying, drooping tail.
- **Snake as a function of position.** Compute each body segment's height as a sine of its own world x, added to the head's base height. Segments spaced evenly along x then follow one curve as they move, with no history at all. A few of them can carry invisible hitboxes that copy the drawn position.
- **Draw before you commit.** Move a temporary position along the chain for drawing and restore the object's real position at the end, so the object's logic never sees the walk.

**A dark interior lit by a searchlight.** Entering a base reads as stepping into the dark when the background is dimmed everywhere except where a light falls.

- **Subtract, don't overlay.** Take a fixed colour off the background layers and the backdrop (`colour = max(colour - dark, 0)`), but only outside a clip region; sprites and the HUD stay untouched. Ramp the dark colour up as the player enters (for example 15 steps of one level, a few frames each) and back down to 0 when the section ends, so nothing pops.
- **Tint the dark.** Subtract less red than green and blue (red at half strength): the shadows go a warm brown instead of grey, which reads as an interior.
- **The light is the clip region.** The searchlight is the same per-row wedge as a charged beam (two edges per row from an apex and two angles), turning towards the player. Inside it the subtraction is skipped, so the full-brightness background shows through as a cone.

**A boss that glows through the scenery.** Draw the boss's last form on a second screen and add it onto the background instead of covering it: `final = min(background + boss, 1)` where the background layer or the empty backdrop is in front, and the boss alone elsewhere. The creature looks translucent and luminous, the scenery stays visible through it, and the HUD (left out of the addition) stays crisp.

- **Switch what goes where per phase.** Keep, per boss phase, three small numbers: the layers on the main screen, the layers on the second screen, and the layers that receive the addition. Swapping them is how one boss changes its look: in a fading phase put only the sprites on the main screen and the background on the second, and the sprites become see-through as they fade; in the solid phase put everything back on the main screen.
- **Sway it per row.** Give the boss layer a horizontal offset per screen row from a 32-row table repeated down the screen: `dx(k) = round(amplitude * sin(phase + 8k))`. Advance the phase slowly with a small amplitude while it idles and jump to a larger amplitude and a faster phase when it is hit, so damage shows as a shudder through the whole body. Take the base position from the step's start so the wave and the body agree.
- **Logic rate can change mid-fight.** If the game runs a logic step every frame in one phase and every other frame elsewhere, a fixed picture delay in steps is wrong in one of them; measure the delay in frames.

**Big machinery as a raster band.** A large machine that slides along a corridor can be the background layer's own tiles shown with a different scroll on a band of rows: above and below the band the layer keeps the corridor's scroll, inside it the machine's. Two numbers (band start and end row) and one extra scroll pair; the machine needs no sprites, and the band can start higher once the machine has moved to the middle of the screen.

**Other transitions worth copying**

- Stage-end fade in fixed steps (for example one brightness level every 16 frames), driven by a countdown in the frame view.
- The boss's entrance: stop the scroll with a ramp, lower the boss into place on visible cables, then release the cables as the fight starts.
- Scenery objects that take the last free object slot, so they never block enemies from spawning.

## Long enemies from one object

A snake or a column of fire looks like many enemies but can be one object with one hitbox and a small list of points, which keeps the object budget for real targets.

- **A body from a position history.** Give the head a ring of about 14 points (position and heading). Every 4th step, write the head into the first point and shift the others along, so the body follows the exact path the head took. Draw only every second point, with a picture chosen by that point's stored heading, so it bends through its turns. Give each snake a different phase of the 4-step cycle to spread the work. When the head dies, keep the list: each point flies off along its own stored heading until it leaves the screen, and the body comes apart along its own shape.
- **A swaying column of flames.** From a base point, draw a row of flames one above the other, about 8 pixels apart, and add one flame every 8 steps of age, up to 8. Offset each sideways by a sine of an angle that advances a little every step and by a fixed extra amount per flame, so a wave climbs the column. Choose each flame's picture from a small table indexed by its place in the column and a repeating cycle. The object itself never moves: only the drawing does.
- **Lift the base, not the flames.** Make the base rise with age by subtracting age x 1 pixel from its screen Y, and the whole column grows out of the chimney as one.

## Menu and between-stage screens

Menus can use the same frame model and the same few effects as play: a tiled background, sprites, one clip region and a colour to add.

- **Translucent panels from sprites.** Put a panel's sprites on a second screen and add them onto the background inside a clip window, so the panel reads as glass over a starfield. A rounded window per row gives rounded boxes with no box art.
- **Highlight a row with added light.** Add a small grey (about a quarter of full brightness) to a band of rows that starts at `firstRow + rowHeight * cursor`. Moving the cursor moves one number, and the highlight needs no art.
- **Pulse the current label** with a triangle wave of the clock on two or three palette entries.
- **Fade to white, not only to black.** For a continue screen, lighten every channel by a counted factor: `c' = max - (max - c) * f`, with f going from 1 to 0. Show the new screen while everything is white, then fade back the other way. Make sure the fade ends at exactly the target: stopping one step short leaves the screen visibly too bright.
- **A countdown that feels alive.** Cycle a ring's colours from a small table indexed by the countdown, and add a handful of short-lived spark objects (each starts on a random roll and runs for about a second). If those rolls come from the game's random generator, see the game-logic note about random draws outside play.
- **Overall brightness as one number**, raised and lowered by a counter, so every screen fades in and out the same way and an options setting can cap it.
- **A title logo revealed through its palette.** Draw the logo from the start but give it its own one or two palette rows, and animate only those rows: first all black with one random entry set to white each frame (the logo's shape twinkles in, a couple of seconds); then every entry the same grey rising from black to white (about two seconds); then each entry blended from white to its real colour by a factor going from 0 to 1 (the white-fade formula above). Any button jumps to the end. No art changes, no sprites moved: the whole fly-in is a few palette writes per frame.
- **A glint across a texture.** Give a metallic texture a palette row ordered as a ramp from dark to light. Every few seconds, rotate the row by one entry a frame for about 15 frames, then put it back: a band of light runs across the material.
- **A studio logo wiped into view by a light beam.** Draw the logo on one layer from the first frame and put a curtain in front of it: a second layer holding a block of the background colour with a thin bright bar along its top edge and a small sparkle (four frames, changed every other step) at the bar's head. The bar slides in from the side (about 8 pixels a step), then the whole curtain scrolls down (about 2 pixels a step), so the bar sweeps the screen and the curtain's edge uncovers the logo behind it. The curtain's tile is the layer's background colour, so when the page later turns white the curtain turns white with it and needs no change. The logo's metal bands are palette rows rotated one entry at a time (three or ten turns, each row at its own pace), and the last effect is two colours (the backdrop and the curtain's) rising to white a few steps before a hold and a fade to black. Everything after the slide-in is palette writes, not art. Load each row's final colours at the step its animation starts, after that step's own rotation, so the rotation does not start from a mismatched row.
- **Attract-mode demos from recorded input.** Record a demo as (buttons, frames held) pairs plus the state the game needs to replay it exactly: the random generator's state, the frame counter, the loadout and the settings that change play. Play it through the normal game logic with the recorded buttons in place of the pad; any real button returns to the title, and the demo ends on its own when the recorded ship loses a life (record past that point). Draw a blinking prompt in the HUD instead of the score line's spare row. If the game's logic is not yet exact everywhere, also end the demo when the recording runs out.

## Story cut-scenes from stills

An opening story of several minutes can be a handful of still pictures brought to life by scrolls, palette work, a few sprites and one zooming layer. Each scene is a set-up (load its pictures and target colours, black screen while it loads), then counted steps; nothing depends on time, so a skip button and replays stay exact.

- **A cheap fade in two halves.** Keep a target palette and a shown palette. Each step move the fade factor by a small amount (for example 4 of 256) and rewrite only half of the shown palette from the target (the first half on odd steps, the second on even ones): half the work per step, and at that speed the alternation cannot be seen. When fading in, copy the whole target once the factor reaches full; when fading out, the last step writes factor 0. Logic that changes colours during a fade should write the target, not the shown palette, or the fade overwrites it.
- **Slide a picture to its place.** Drive a layer's scroll from a counter running down to zero: `scroll = start * counter / length`. The picture glides in and stops exactly at rest, at any frame rate of the logic. Two counters (x and y) with different starts give a diagonal drift, as if the camera settles.
- **A shine on glass or metal.** Put the highlight (a few diagonal streaks) on a second layer added onto the picture, in its own palette row. Fade only that row in, from black to its colours over a few seconds: black adds nothing, so the shine appears without touching the picture.
- **Shade a picture with a second layer.** Subtract half of a second layer from the first (`c = (a - b) / 2` per channel, clamped at 0) to darken parts of a scene, for example the shadow of something huge passing over a city, while that layer scrolls.
- **Lights that flicker.** Swap one palette row between a few prepared rows (window lights, signs) every couple of steps from a counter; no tiles change.
- **A planet that burns.** Blend the planet's 16 colours from their own values towards a red set by a weight rising over two seconds, then from a dark set back to red; meanwhile start an explosion every few steps at a random place on the disc. An explosion is a sprite that counts down through a few frames and whose palette row is reset to bright at each start and darkened by the count as it dies: many explosions share one row and the newest sets its brightness.
- **Two pictures through one row.** When a scene shows one picture and then another on the same layer (a planet, then the ring of fire it becomes), fade that layer's row out, move the layer's scroll to the second picture while it is black, and fade the row in again. Cycle a second row from a small table of colour rows for the fire's glow, and let a few spark sprites start on random rolls.
- **Text that fades in.** Draw the story text on its own layer added onto the scene, in its own palette row, and fade that row in after the picture has slid in. A late reader still sees whole words, and the text needs no typing effect.
- **Rise above the clouds with one zooming layer.** Make the clouds one flat, repeating texture on a layer that can be scaled (an affine layer, or a textured quad). Scroll it down a little each step so the ship seems to climb; then increase the scale step by step (for example from 0.5 to about 1 texel per pixel and beyond) so the clouds shrink away as the ship leaves. Show the clouds at half strength over a dark backdrop (`(backdrop + clouds) / 2`) for a hazy depth, and draw the engine trails as sprites blended the same way, so they glow without hiding the clouds. A scripted list of (step, event) pairs drops small cloud or bird sprites down the screen and swaps a palette row at set moments.
- **Build a large map from blocks at load time.** Store a big repeating texture as a small grid of block numbers plus the blocks (4 x 4 tiles each); expand it into the full tile map once while an earlier scene is still showing, so the next scene's set-up only uploads it.
- **Pitfall: keep a layer's scale and scroll in step.** If the scale is applied at once and the scroll only with the next frame, the picture shows each scroll with the scale of the following step. Copying that matters for exact picture checks; for new work, apply both at the same moment.

## Ending sequence: the hero craft as one affine picture

An ending can show the player's craft large and alive without any 3D model: draw it once as a big flat bitmap on an affine layer (rotation and scale by a 2x2 matrix around a centre point), and let sprites, palettes and a few map edits do the rest. As everywhere, everything is counted steps, so the sequence replays exactly.

- **Fly in by turning and growing.** Drive one counter `t` per step. Angle = `k1 * t` (for example two turns over 512 steps), scale = `s0 - t / 4` (shrinking the texel step makes the picture grow), and slide the scroll a little with it (`h = h0 - t / 8`, `v = t / 16 - v0`) so the craft drifts to its place while it turns. Then a second phase eases the angle back to zero and the scale to 1 texel per pixel over a few hundred steps (`scale = 1 + t2 / 8`, `angle = full turn - t2 / 2` as `t2` counts down): the craft settles, upright, facing the viewer.
- **Build the matrix from an angle and a scale.** `A = cos(a) * s, B = sin(a) * s, C = -sin(a) * s, D = cos(a) * s` (s = texels per pixel); with a quarter-wave table, take each entry as the table value at `angle + offset` (offsets of a quarter turn give cosine from sine) and set its sign from which half of the turn the angle is in. Cheap fixed point is fine: the picture checks only need the same rounding every time.
- **Come out of a white flash.** Start the craft's colours at white and move each channel toward its real value by a weight rising from 0 to 1 over a few seconds (`c = white - (white - colour) * w`). Use the same for the whole screen after an explosion, and for text that "develops" from white.
- **Animated parts by swapping map blocks.** Lights, engine glow or moving panels on the flat craft: keep two versions of a few rows of map entries and write one or the other every other step. The bitmap's tiles stay; only a handful of map cells change, and the affine transform carries them along.
- **A burst of debris.** Keep a pool of a few dozen small sprites. Each step, every free one starts with a small chance (for example 1 in 8) at a random point on a ring around the centre (`x = cx + R cos a, y = cy + R sin a`), moving outward at a random angle times a speed; each counts up through a few frames and frees itself after a set life. Different kinds (sparks, chunks) differ only in frames and life.
- **A staff roll from a sprite font.** Pages of two short lines; write one character every few steps into a row of letter objects (placed once, only their tile changes), then raise the page's colours out of white, hold, fade to black, clear the letters and restore the colours for the next page. The picture behind keeps moving; a tiny vertical shake (`v = sine(step) / 64`) makes the big craft feel powered.
- **Shrink away into the distance.** End by raising the texel step again (the picture shrinks) while the scroll moves it off-centre; when it is a few pixels across, fade out.
- **A planet that turns.** Pre-draw a few maps of the planet at different rotations and switch the layer's map every N steps (for example 16). Twinkle the stars behind it by swapping two palette rows every step.
- **Pitfall: the affine layer before its first matrix.** If the matrix is all zero the layer shows one texel stretched over the screen. Set a sensible matrix (or hide the layer) before the first scene that uses it.

## Display filters as a post pass

A low-resolution game shown on a big window looks either blocky (nearest) or blurry (bilinear). Draw the finished frame into an off-screen target first, then draw that target to the window through one fragment shader. Every filter is a switch in that shader, so any mix is one setting, and "off" skips the pass altogether and draws as before (the picture stays identical).

- **Target size:** a fixed multiple of the logical picture (about 4x) gives the world a little more resolution than the original for effects that scale (a smooth horizon curve) while keeping the shader's maths in source-pixel units. Work in `p = uv * sourceSize`; `s = outputHeight / sourceHeight` is "window pixels per source pixel".
- **Sharp bilinear:** keep each source pixel flat and blend only across a one-window-pixel ramp at its edges. With `d = fract(p) - 0.5` and `range = 0.5 - 0.5 / max(s, 1)`, sample at `floor(p) + (d - clamp(d, -range, range)) * max(s, 1) + 0.5` with a linear sampler. Crisp at any window size, no shimmer at non-integer scales.
- **Scanlines:** darken towards the gap between source lines: `dist = abs(fract(p.y) - 0.5) * 2`, multiply by `1 - k * dist^2`, then lift slightly to repay the lost brightness. Fade `k` to zero below about 1.5 window pixels per line, or the pattern turns into moiré.
- **Shadow mask (aperture grille):** columns of window pixels in threes; each triple lets one of red, green, blue through at full strength and dims the other two by 25-35%. Index with the window pixel `floor(uv.x * outputWidth) mod 3`; fade it out under about 2 window pixels per source pixel, and compensate the average darkening.
- **Soft bloom:** add the bright part of a ring of taps around the pixel: eight directions at about 1.5 and 3.5 source pixels, `max(sample - 0.55, 0)`, summed and scaled by roughly 0.09. One pass, no extra targets; enough to make lasers and explosions glow.
- **Colour grade:** a touch of saturation (lerp from luminance by about 1.1), contrast about a mid-grey pivot (about 1.05) and a faint warm tint (red up, blue down by 2-3%).
- **Order:** sharpen/resample first, then bloom, then scanlines and mask, then grade; clamp at the end. UI overlays (menus, toasts) draw after the pass, straight to the window, so text stays crisp.
- **Gotcha:** every renderer that draws "into the window" must instead draw into the target's rectangle; route the rectangle through one function so the switch is one place.

## A fuller CRT look: beam, halation, decay, smear, curvature

The switches above are cheap approximations. A more convincing tube comes from modelling what the light does, in a short chain of passes. Offer it in two tiers (a light one that keeps the picture clear, a heavy one for the full look) next to the simple filters rather than replacing them. It needs pixels: about 4 window pixels per source line is the minimum to show line gaps and a mask together; 6 or more (1440p and up for a 224-line game) is where it convinces. Check that the window really gets the monitor's resolution: an application that is not DPI-aware is handed a scaled-down back buffer.

- **Beam profile instead of scanline darkening.** Sample the source line's colour at the line's centre (no vertical blending between lines), then weight by a gaussian across the line: `beam = exp(-0.5 * d^2 / sigma^2)` with `d = fract(p.y) - 0.5`. Make sigma grow with the pixel's brightness (for example from 0.20 for black to 0.42 for full white, in source-line units): dark lines stay thin with visible gaps, bright lines swell and fill them, which is what a real beam does and what flat scanlines miss. Multiply by about 1.25 to repay the light, and fade the whole effect out below about 1.5 window pixels per line. Horizontally keep the sharp-bilinear sampling.
- **Halation: a low-resolution blur chain.** Light scatters in the glass, so bright areas wash a wide, faint glow over their neighbours, gaps and mask included. Draw the bright part of the frame (colour times `smoothstep(0.2, 0.8, maxChannel)`) into a target about 1/8 of the 4x picture, taking four taps per texel so one-pixel lines survive the shrink; blur it with a separable nine-tap gaussian across, then down (two texels per tap for a wide spread); add it in the final pass *after* the beam and the mask (0.15-0.3), so the glow fills what they darkened. Three tiny passes cost almost nothing.
- **Phosphor decay: a history target, timed by the clock.** Keep two full-size targets in turn; each draw writes `max(newFrame, lastFrame * decay)` and the rest of the chain reads that. Compute `decay = perStep ^ (elapsedSeconds * stepRate)` from real time, not per draw, or the trail changes with the frame rate when drawing is decoupled from the logic; cut it to zero after about 0.1 s and start from black whenever the effect was off for the previous draw (filter switches, the first frame). A strong `perStep` (about 0.45) is enough to soften every-other-frame flicker and give fast shots a faint tail; keep it off in the light tier.
- **Signal smear.** A composite or RF signal cannot change instantly, so colour lags the beam: mix each pixel with the ones half a pixel and a pixel to its left (for example 0.72 / 0.18 / 0.10). Heavy tier only; text stays readable.
- **Curvature with rounded corners.** Warp the picture's UV in centred coordinates with `c *= 1 + k * c.yx^2` (x grows with y squared and the other way round; k about 0.04), then cut the corners with a rounded-box distance (`q = abs(c) - (1 - r)`, `dist = length(max(q, 0)) - r`, a short smoothstep for an anti-aliased edge) and darken towards the edges (`1 - 0.12 * dot(c, c)`). Everything after the warp, halation and mask too, samples at the warped coordinates; the mask stays in window pixels, as on a real screen.
- **Making the heavy tier clearly different (slot mask, convergence, flicker).** A tier that only adds a little curve reads as the light one. Push it further with cheap, separate effects: stronger curve plus a dark rim just inside the glass edge; a narrower beam for deeper gaps; red and blue sampled a fraction of a source pixel apart, growing towards the sides (`conv = c.x * 0.45`); a slot mask where stripes of 3 (or 6, when a source line is 5+ window pixels tall) pixels are broken by dark slots shifting half a triad on alternate rows, with the gain raised to make up the darkening; a glow two to three times the light tier; a slightly warmer tint; and an interlace-style flicker (every other source row about 10% dimmer, swapping each draw). A faithful triad needs about 4K; at 1080p or 1440p this slot-mask version is the practical one. Numbers are examples to tune by eye.
- **Order:** decay, then halation (both read the decayed frame), then in the final pass curvature, beam, smear, mask, halation add, grade, vignette, clamp.
- **Gotchas:** set the sampler state of extra textures in code (shader-declared sampler states are not honoured everywhere); never draw into a target that is still bound as a texture from the previous pass; check menu text and overlays still draw after the chain, straight to the window.

## Smooth motion on fast screens: blending the last two steps

A fixed-step game at 60 steps a second shows each step two or three times on a 144 Hz screen, unevenly, so motion judders. Keep the logic as it is and let the drawing show a moment between the previous step and the newest one. That costs up to one step of delay (about 17 ms). Guessing ahead instead has no delay but overshoots whenever something turns or jumps.

- **Fraction from the clock.** After the updates, `f = timeSinceNewestStepWasDue / stepLength`, 0-1. Do not project it a refresh ahead: whenever the next step is due before that refresh the projection runs past the newest step, and clamping it there makes the motion uneven again. When the screen runs at exactly the step rate, `f` is always 1. At exactly twice the step rate it is 0.5 on the refresh a step runs and 1 on the next. Use 1 after a pause, a menu or a resize until a step has run, and spread a step that lasts several ticks over its ticks.
- **Offsets, not a blended view.** Draw the newest view as it is plus offsets `(previous - newest) x (1 - f)`. At `f = 1`, or with the option off, every offset is 0 and the picture is exactly the step's. Switching the option then needs no restart: it only zeroes the offsets.
- **Layers.** Blend positions and scrolls, taking differences the short way round the value's wrap (16 bits, or the tilemap's ring). Blend per-line tables (waves, ripples, star rows, column offsets) element by element when both steps have the same table, otherwise snap. Snap flags, colours, palettes, tiles, text and fades: colour steps are part of the look. Blend only the whole-pixel values the logic shows. A hidden sub-pixel scroll would let the layers drift against ground objects placed by whole pixels.
- **Sample at the fraction, exactly.** A layer drawn at sub-pixel positions needs a sample point inside the source pixel. Compute `floor(scroll) + x + floor(within + fract(scroll))` with `within` the position inside the output pixel's source pixel. For a whole scroll this is exactly `scroll + x`, so turning blending off changes no pixel. Anything that picks a table entry by screen column (a per-column vertical offset) must use the same fine position. Otherwise thin vertical lines appear at the column edges.
- **Sprites need an identity.** A hardware-style sprite list has none, so tag every entry with its owner (pool, slot, kind, piece) where the object loops draw it. Match by owner and size, at most a set distance per step (32 pixels, say), wrapping X and Y as the hardware does. **Move each object as one**: take one movement for all of an object's pieces from its first matched piece, and snap the whole object when its pieces moved very differently (its picture changed). Blending the pieces one by one opens seams through shots and enemies. Objects drawn every other step (flicker) use the step before the previous one at half the distance per step.
- **Draw sprites at the output resolution.** A sprite layer painted at the source size moves only in whole source pixels. Draw sprites as quads at the output size, in reverse list order with opaque writes so the first entry still wins a pixel.
- **Cuts snap everything.** These include a new stage or run, a change of view type or screen mode, forced-blank loading steps, and any single value jumping more than a threshold (a respawn, a skip, a map ring jumping).
- **Gotchas:** vsync off on a fast screen draws hundreds of frames a second that tear, and that hides the gain: judge it with vsync on. An affine (rotating) layer sampled at whole output pixels only moves its map position by fractions, so it stays a little steppier than the rest.

## Implementation checklist and pitfalls

- [ ] Fixed-step logic; rendering reads a frame view and may interpolate between the last two.
- [ ] Every per-row effect (curve, width scale, sky colour, wave offset, split row) is an array in the frame view, uploaded once per step.
- [ ] One random generator, seeded per run, also used by purely visual choices that affect later draws.
- [ ] Boss parts follow a single per-step delta; nothing reads the body's position independently.
- [ ] Tile edits for destructible ground go through one function that also updates collision.
- [ ] Phase changes wait on counted timers or explicit conditions, never on load completion.
- [ ] Record input plus a few named state values per step, and replay them in tests: a moved hitbox or a skipped random draw then shows up as the first step that differs.
- [ ] Compare the whole run's sprite list with the reference, not a handful of frames: a picture left out of an enemy never fails a logic replay, since only its state is checked. Group what is missing by the object types alive at the time.

**Common pitfalls**

- Applying the ground curve to the boss layer: the boss appears to slide on the planet. Flatten it for the fight.
- Rounding sprite Y before the perspective lookup instead of after: parts jitter by a row as they move.
- Letting a load or fade finish on a real-time callback: the boss's timing then varies between machines and replays drift.
- Latching a layer's scroll and its split line on different frames: on the step both change, the new split with the old scroll shows art that is meant to be hidden, for exactly one frame. It reads as a "jump" that is very hard to catch. Delay them together.
