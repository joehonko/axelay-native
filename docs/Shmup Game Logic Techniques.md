# Shmup Game Logic Techniques

Nov 20, 2026

## Purpose and scope

Engine-agnostic recipes for the logic side of a 2D shoot-'em-up: replay testing, collisions, object lifecycle, input, stage scripts, enemy state machines and an affine boss. They come from studying how 16-bit-era shooters are built and from rebuilding one against recorded play. The companion documents cover rendering.

Nothing here depends on any original game's code, data, addresses or art. Every number is an example to tune. Where a recipe says "old hardware did this", it is there for the idea; a modern game can drop the constraint and keep the structure.

## Replay and test harness

Build this first and grow it with every system. It finds in seconds what play-testing finds in hours.

**What to record, per logic step**

- The input as the logic read it: held buttons and the "newly pressed" set. Record the logic's own values, not the device's: a reader one frame off is a very common source of false mismatches.
- A small set of named state values (a probe map): player position and velocity, every object's fields, score, lives, timers, scroll positions, and the random generator's state.
- Optionally the draw list, the palette and per-row tables. Keep these in separate rows, so a picture difference never hides a logic one.
- One row per completed logic step, not per video frame. A step can span more than one frame under load, and a paused game produces frames with no step.

**What to compare**

| Check | Catches | Misses |
|---|---|---|
| All object fields, every step | Wrong behaviour, wrong spawn slot, wrong timing | Anything only drawn |
| Random state at a few points in the step | A missing or extra draw, close to where it happened | Which object caused it |
| Score, lives, scroll, per-row tables | Global rules | Local visuals |
| Draw list over the whole run | Missing and wrong pictures | Things off the recorded path |
| Screenshot compare per row | Layers, colours, splits | Logic |

**How to run it**

- Feed the recorded input to the logic from a known start, compare after every step, and stop at the first difference. Print that step, the field, both values, and the few steps before it. The first difference is nearly always the bug; later ones are its echoes.
- While a system is unwritten, use a stand-in: copy that object's recorded state over the port's each step. Remove stand-ins one type at a time. Count them in the test output, so "no stand-ins left" is a visible milestone.
- Add mutation tests: change one rule on purpose (one per enemy type is a good grain) and assert the replay fails. A replay that cannot fail proves nothing.
- If the recording is missing, the test must report skipped, never passed.
- Record in restartable segments, each loaded from a save point, so a crash costs one segment. Vary what the recording plays: a replay covers only the paths it took.

**Determinism problems to expect**

- **One random generator, and every draw counts.** A purely visual choice (which spark picture) that consumes a number shifts every later result. Either keep visual randomness on its own generator from day one, or treat it as part of the logic and test it.
- **Unported code that draws random numbers.** Its draws move everything after it. Restore the generator from the recording at checkpoints until that code exists, and port types in update order.
- **Stale fields.** Reused records keep what the last occupant left. If behaviour reads a field the spawn did not write, the outcome depends on history. In a new game, clear on allocate.
- **Allocation order.** The slot an object gets depends on who asked first this step, and slot number often decides update and draw order. Fix the update order and test it.
- **Integer width.** Positions that wrap at 16 bits behave differently from unbounded ones near the edges. Pick the width on purpose and use it everywhere.
- **Floats in logic.** Use fixed-point or integers for anything a replay compares.
- **What is shown lags what is computed.** The picture can show values from a step earlier than the logic holds. Take a "shown" snapshot at the top of the step for all of them together. If one value is left out, you get a one-frame glitch that is very hard to catch.
- **A logic replay does not see the picture.** A picture left out of an enemy passes every state check. Compare the draw list over the whole run, not a handful of frames, and group what is missing by the object types alive at the time.
- **A step you can freeze.** Give the host a freeze key and a single-step key. Some bugs last exactly one frame, and only stepping shows them.

## Collision conventions

**Update order in one fixed step** (an order that works; the point is that it never varies):

1. Read input; compute newly pressed.
2. Advance scroll and stage-level effects.
3. Clear the draw list and reset the allocators.
4. Update enemy bullets.
5. Update the player, then weapons (which fire), then player shots.
6. Update enemies.
7. Read the stage script (spawns).
8. Run collisions.
9. Update cosmetic effects.

Movement comes first and collision last, so collisions see the final positions of the step. Collision only **marks** a hit value on each party; the owner reacts in its own update on the next step. This keeps all the consequences of a hit (damage, sound, death, score) in one place, in that object's own code. Objects spawned in step 7 can be hit in step 8, but first update on the next step.

**Shapes and sizes**

- Axis-aligned boxes stored as half-width and half-height per object, tested as `|dx| < halfW and |dy| < halfH`. Boxes are enough for this genre.
- An object with no box (size 0) is skipped, which is also how to make something temporarily invulnerable or intangible.
- The player's box is far smaller than the art: for example a quarter of its width and about a third of its height. Enemy boxes roughly match their bodies. Bullets have a modest box.
- Put big enemies' weak points on separate invisible hitbox objects. The body itself is only pixels.
- Run collisions in logical ground coordinates and apply any perspective only when drawing. The player then never needs to understand the projection, and hits stay consistent with the logic.

**Which checks, in what order**

| Pair | Result |
|---|---|
| Shots vs enemies | Each takes the other's value: the enemy gets the shot's damage, the shot gets the enemy's hit points, so the shot's own code can decide what happens (a piercing shot could survive a weak enemy and stop at a strong one) |
| Shots vs shootable bullets | Bullet removed, small explosion |
| Player vs bullets | First hit ends the loop; light severity |
| Player vs enemies | Heavy severity; both marked |
| Player vs ground | Tile under the player, through a table of solid tiles |

- Make the hit value a small severity number (for example 1 = lose a power-up, 2 = destroyed). Skip the player's checks entirely while it is blinking after a hit.
- **Check half the objects each step** if the budget is tight: odd slots on odd steps, even slots on even steps, with shots and the player taking opposite halves of the bullet list. At 60 steps per second nobody sees the difference, unless a very fast small bullet can skip a thin box. Modern hardware rarely needs it, but it is a cheap way to keep the cost flat.
- Knock-back: on a hit, derive a direction from the angle between the two and put it in the victim's velocity, so normal movement handles the rest.

## Object lifecycle

- **Fixed pools of fixed records.** For example one pool of 32 for bullets and small things, one of 28 for enemies and big things, and a small one for player shots. No allocation during play, and nothing to fragment.
- **A record** holds: type (0 = free), hitbox size, hit points, a hit value, X, Y, two velocities, and about six general-purpose fields whose meaning depends on the type. A typed struct or tagged union is cleaner in a new engine; keep the small fixed size if you want replays to be simple.
- **Dispatch by type:** a table from type to update function, which returns Keep or Free. Freeing is setting the type to 0, so the list never shifts during iteration.
- **A cursor allocator:** each pool keeps a pointer reset to 0 at the start of the step. A search starts at the pointer and leaves it on the slot it found. Once it hits the end, every later request this step fails without searching, which puts a ceiling on the cost.
- **A full pool means the spawn does not happen.** Every spawner must cope with that, and it must not be an error. It is the game's natural limit on bullets, and it keeps a crowded screen fair.
- **A second allocator from the far end** for objects that should not disturb the order of the rest.
- **Slot order is draw order.** Earlier records are in front. Decide which object types belong in which range if layering matters.
- **Parents and children:** a child stores a reference to its parent and checks each step that the slot still holds the expected type (the slot may have been reused). If not, it clears the reference and carries on alone or frees itself.
- **Change type in place** for transformations. An enemy that becomes its own debris keeps its slot and its data.
- **Off-screen removal** in each update, with a margin: an unsigned compare against the visible range plus a margin handles both edges in one test.
- **Cosmetics live elsewhere.** Sparks and smoke go in a cheap separate list with no collision and no effect on the game, which can drop entries freely when full.
- **The sprite budget** is a drawing problem, not a logic one. Rebuild the draw list every step. If the hardware limit forces it, draw each player shot on alternate steps, which reads as a slight transparency and halves the cost.

## Input handling

- **Read input once per logic step**, and compute `pressed = held & ~lastHeld` there, once. If you read a "just pressed" test twice in a step, read it before the previous-state update. A key whose edge is tested after that update never fires.
- **Reduce everything to one logical pad** (eight directions plus buttons) before the logic sees it, so keyboard, controller and replay are identical to the game.
- **Stick:** a threshold around 0.5 on each axis, converted to digital directions. A shooter wants 8-way decisions; analogue speed changes the feel and complicates replays. If you want analogue, quantize it into the same record.
- **Opposite directions cancel** to no movement in that axis (a keyboard can press both).
- **Bindings:** one main fire, one secondary, two for weapon changes, Start for pause.

**Movement feel**

- A table from the direction combination to `(dx, dy)` per step. Diagonal is the straight speed x 0.71, so diagonals are not faster.
- **No acceleration:** the speed is constant while a direction is held, and the ship stops at once when released. A shooter needs precise dodging. Put any weight into the art (banking, thrusters) instead.
- **Reject moves at the edge per axis**, keeping the old value rather than clamping; a position just inside the boundary then stays there, with no jitter. Check each axis separately, so sliding along a wall works.
- **An optional centring pull** on X, for a screen wider than the play area: each step, move X toward the centre by about 1/32 of the offset. The player drifts slightly inward, and the camera can follow with a smaller range.
- Use sub-pixel positions (for example 8 fractional bits) in logic, with integer pixels only at draw time.
- Pausing stops the logic clock too, so timers do not advance.

## The stage script

A position-keyed script is a list of records sorted by scroll position: `{ position, kind, argument(s) }`. Each step, the reader dispatches every record whose position has been reached. Kept to a small vocabulary, it can describe a whole stage.

| Family | Commands | Notes |
|---|---|---|
| Spawn | Create object type T, with X and Y from the argument | The bulk of any script; the argument is usually a packed (x, y) |
| Scroll | Set a layer's speed target and ramp rate; stop or restart a layer | Layers ease toward a target by a step each frame |
| Layers | Change the active layer set; show or hide a layer; move a split line; switch the per-row table or picture mode | A change of scenery is a command |
| Assets | Load a tile block or sprite set; copy a colour list; load a sound set | Queue them ahead of need |
| Audio | Play a sound; change the music | |
| Stage routine | Turn a per-stage update function on or off (wave, colour rings, centring) | One flag switches a whole effect |
| Wait | Stop reading until a load finishes | See below |
| Boss | Spawn the boss object and set a "section mode" | |

- **The wait command** ends the reading for this step until a condition holds, such as a load finishing. Treat it as an explicit, counted gate in the script. Never depend on wall-clock loading time, or replays will drift.
- **Section mode** is one global value that says what the stage is doing now (normal, mid-boss, boss). Layers, update code and the renderer switch on it. A boss object sets it on creation and clears it when done, so the script has no boss logic of its own.
- **Bosses take over the scroll.** While a boss is active it can ease the layer speeds down to 0, so the position stops advancing and no more records fire. The last record is usually the boss, and the stage-clear is triggered by the boss's death.
- **Read the script after the enemies update**, so a new object first moves on the next step.
- **Author with a tool that shows a timeline by position.** Positions are stable when pacing changes, which frames are not.

## Enemy state machines

Almost every enemy fits one template:

```
update(record):
    move                        // velocity, or scenery motion, or a path
    if off screen: return Free
    apply damage                // hit value -> hit points; dead -> death handling, return
    switch state:               // one small integer
        each state: count a timer, test a condition, maybe change state or fire
    choose picture from state and timer bits
    draw
    return Keep
```

- **One state integer and one timer field per enemy**, plus a few general fields. Nearly all behaviour needs no more.
- **Timers count down** and act at 0: on expiry, set the state and load the next timer. Age counters that count up are good for windows such as "between ages 96 and 128, open the hatch; between 128 and 192, fire every 4th step".
- **Typical conditions:** timer expired, distance to the player below a value, Y past a line, hit points below a band, parent gone, a global clock modulo N, a random roll with a small chance each step (1 in 64 gives irregular but predictable attacks).
- **Aiming:** 256-unit angles, with an arctangent table for the angle to the player and a sine table for velocity. Homing is "turn the heading by a small rate toward the target angle" rather than recomputing the velocity, so turning has a visible radius.
- **Share work with the clock.** `(clock & 3) == myIndex` spreads expensive or periodic work across objects and steps.
- **Animation from timer bits:** `base + (timer & 12)` gives four pictures changing every four steps, with no animation state at all. Draw at the end of the update, so the picture always matches the final state.
- **Damage bands repaint.** The picture depends on the hit points directly, so it cannot get out of step.
- **Death is a state or a type change**, not a removal: stop the hitbox, award the score, spawn the explosion, and let the record free itself.
- **Bosses are the same template, nested:** a body state, a sub-phase for its current attack, and each limb or part running its own small state machine from the body's update. Attacks wait on counted timers. Conditions like "both arms idle" stop attacks from overlapping.
- **Test each type on its own** with a mutation, as above. Types are small enough that one wrong branch shows up immediately.

**Patterns worth keeping from a final stage**

- **Set pieces outside the pools.** A capital ship that crosses the screen for a whole section doesn't need a pool slot. Give it one or two fixed records that the stage's own update steps before the enemy loop, active only while a section-mode value says so. Its turrets and pods are ordinary pool enemies that ride it, so the pools keep their full size for the fight.
- **Collide with a set piece's own picture.** While the ship is on screen, switch the ship's and the shots' ground test from the scenery map to the set piece's tilemap: the tile under a point, looked up in a solid-or-not table. The hull then blocks shots exactly where it is drawn, and a part that bursts and stamps a broken tile opens a gap with no extra shape. Switch back when the section mode changes.
- **An enemy that takes the scroll.** A big machine can stop the scroll (set the near layer's speed to 0), push the ship with its own movement, and hand the scroll back with a ramp when it dies. The script stops firing while the position stands still, so nothing else spawns into the fight. Put the scroll's owner in one place (the section mode) so two systems never write the speed in the same step.
- **A mimic.** An enemy that copies the player: each step it reads the same logical pad the ship uses, moves up or down a line when the player does, and fires its own shot or bomb when the player presses fire. It is cheap, it is unsettling, and it is deterministic, because the replay already holds the pad.
- **Blasts that spread.** For a long death, make one blast per step at a random place, but limit the random X to a range that grows with a counter (`x = random mod (base + 4 * count)`). The explosions start at the core and spread over the body, and the run stays reproducible.
- **A boss that leaves.** Give the last form a time limit: when its counter runs out, it takes the same exit as its death, without the points. The stage always ends, and a player who can't finish it still sees the ending.
- **Count the waits you can't model.** A boss that uploads a new sound program, or waits for a video copy, should wait a fixed number of steps measured from the reference, not "until done". Write the measured number down as a constant with a note, so it can be checked again.

## Affine boss layer

A rotating, scaling boss is one textured surface with one 2 x 2 matrix. Old hardware stepped the matrix per pixel. On a GPU, draw a quad and let the UVs do it.

**The maths** (screen point `p`, texture point `t`, pivot `c`, scroll `s`):

```
t = M * (p + s - c) + c
M = | a  b |      a = d = cos(angle) / zoom
    | c' d |      b = sin(angle) / zoom,  c' = -b
```

`M` maps **screen to texture**, so a larger `zoom` means smaller steps through the texture and a bigger picture. To draw on a GPU, compute the four corners with the inverse (screen from texture):

```
p = R(-angle) * zoom * (t - c) + c - s
```

- Keep the pivot on the body's visual centre, or the boss will orbit instead of turning.
- Clamp or discard outside the texture, so the surface has an edge rather than repeating. Keep a transparent border around the art.
- Use point sampling to keep the pixel look. Add a little supersampling if rotation shimmers at scales below 1.
- Keep angle in 256 units and zoom as a fixed-point number in the logic, and only make floats at the draw call, so replays stay exact.

**How the parts attach**

Parts are ordinary sprites, and they read the same angle and centre as the surface:

```
part.screen = centre + R(angle) * (part.localOffset * zoom) - scroll
```

- Give each part a local offset in the body's frame and let one function compute them all, so nothing drifts.
- Parts generally do not rotate their art. Choose from a few pre-drawn frames by angle, as with any turning sprite.
- Compute the matrix, the centre and the parts in the same step and **show them together**. A one-step mismatch between the surface and its parts looks like the parts sliding around.
- Hitboxes are separate objects placed by the same function.
- The body can tilt toward a target at a limited rate per step, and limbs can follow a fraction of the tilt (for example an eighth), so the whole figure leans together. Going the other way, the tilt can follow the mean angle of the legs so the body reacts to them.
- Raise or lower the boss by moving the centre. Fade it in by colour. A cheap break-up on death: each step, clear some of the texture's pixels in a sweep, for example those with odd colour values, then upload it again.
- Limit the surface to a band of the screen with a scissor rect, so the HUD and the floor stay put.

## Game flow and screens

The part of the game outside play (logo, intro, title, options, loadout, continue, ending) is a state machine too. It is worth building as carefully as an enemy, because a replay can check it the same way.

- **Two levels: mode and sub-state.** One mode per screen (logo, intro, title, options, loadout, stage set-up, play, continue, stage clear, ending, demo set-up, demo end) and a small sub-state inside it. Two helpers do nearly all the work: "set mode" (which also resets the sub-state to 0) and "next sub-state". Most screens follow the same pattern: set up, load (a counted number of steps), fade in, run, fade out, hand over.
- **Switch inside the step that decides.** When play ends in a game over or a stage clear, change the mode in that same logic step, so no frame of play runs after the decision.
- **One screen, several entrances.** The loadout screen can be entered at different sub-states: from the start for the next stage, partway in for a new game (its set-up already done), and at the fade-out for a demo (no choice). Entering a state machine partway is cheaper than three copies of a screen.
- **The attract loop.** Logo, then intro, then title. An idle counter on the title, cleared by any button, starts a demo after about 15-20 seconds. The demo is ordinary play fed from a recorded pad stream with a fixed seed. Keep several demos, one per stage, and take them in turn. When the demo ends (a timer, or any press), go back to the logo. Deterministic logic makes demos almost free: a demo is a replay file.
- **Skips without accidents.** Start skips the logo and the intro. While the title's logo is still animating, the first press only jumps the animation to its end, and the menu takes input once it has settled. A player hammering Start through the intro then lands on the title instead of in a game they didn't choose. Work from new presses (`held & ~lastHeld`), never from held buttons.
- **A loadout screen between stages.** Keep a few slots, chosen in turn: left and right move the cursor, any fire button or Start confirms, and the other buttons go back one slot and reopen it. A table per stage says which options each slot offers, which is an easy way to unlock weapons as the game goes on. Remember the cursor per slot, and after the last confirm wait a short fixed time before the fade, so the choice registers.
- **A clean slate at every stage start.** The stage set-up clears every object record and the draw list. What crosses from one stage to the next is only what you name: score, lives, the loadout, difficulty values. Then a stage started from a menu, a continue or a demo always begins the same way.
- **The continue screen.** A countdown (a digit every second or so); Start takes a continue and costs a credit. When it runs out, show the game over screen and then go back to the very start (the logo) with the credits restored, as if the machine had been reset.
- **Random draws outside play count.** If a menu screen's cosmetic effects draw from the game's random generator every step, the random state at the next stage depends on exactly when the player pressed Start. Either give menus their own generator, or record the presses and replay them, as for play.
- **After the ending, a second loop.** Starting again at stage 1 with a higher difficulty and the score kept gives a finished game more life for almost no work. Make difficulty a value carried in the game's progress, not a constant.
- **Replay the flow.** Record the mode, the sub-state and the counters (countdown, idle timer, credits, stage) each step, and compare them like any other state. Mutation checks that catch a wrong wait length or a missing random draw prove the replay is actually looking.

## Scale, bullets and reaction time

Targets for the proportions that decide whether a shooter feels roomy or cramped, to set before any enemy bullet is designed. Each point carries a tag: **Verified** (measured in the studied game, by reading its logic or from recorded play), **Hypothesis** (read from the logic but not yet confirmed by an observation) or **Genre-typical** (common in the genre, not measured here). Every number is a range to tune. Design in ship lengths and seconds, not pixels, so a change of resolution is one scale factor.

- **The hit box is smaller than the art.** The box that bullets test is a rectangle centred on one reference point of the ship, about a third to a half of the visible ship's width and somewhat less than that of its height, slightly taller than wide. Verified for the studied game (near the upper end of that range); Genre-typical: down to a quarter of the width.
- **Name the box sizes full or half, and say so in the constant's name.** The studied game's box is a full width and height centred on the reference point, so its constants are "half extents plus the whole span". Mixing the two silently makes the box twice or half the size you meant. Verified.
- **A bullet is a point.** The test asks whether the bullet's reference point lies inside the ship's box. The bullet's own size is not added. Verified. If you want art-accurate hits, add half the bullet's size to the box, and do it once, in one place.
- **In a pseudo-3D top view the box lives in floor coordinates.** The ship's vertical logic position is mapped to a screen row through a non-linear table that is steeper toward the bottom (the floor recedes). Hits and bounds use the logic position, so on screen the same box looks taller low in the picture than high, and the same stick speed moves the ship farther on screen low than high. The ship's band covers about two thirds of the picture height, from roughly a quarter of the way down to near the bottom. Verified (table and bounds); the sprite's own offset from the reference point is a Hypothesis. A flat side view maps one to one, and there the ship covers nearly the full height.
- **Bullet speeds are low.** The common aimed shot takes a few seconds to cross the screen (about 2 to 4 ship lengths per second); a few boss shots reach about 5; the fastest setting is about twice the slowest. Verified. Genre-typical: 2 to 14 lengths per second, with the fast end only for single telegraphed shots, never walls.
- **The ship outruns the common bullet.** The ship is about 1.2 to 2.5 times faster than an aimed bullet, so dodging is about position and timing, not speed. Verified. Genre-typical: ship at least as fast as medium bullets.
- **Few bullets on screen.** In recorded play, most steps have none or a few, about nine in ten have a handful or fewer, and only a boss fight reaches a couple of dozen. Verified. Targets to start from: a normal moment up to about ten, a peak up to about thirty (Genre-typical: peaks of 40 to 80 in denser games).
- **One shared pool caps it.** Bullets, debris and small effects shared one fixed pool of a few dozen records. The cap shaped the design: patterns are small and well timed. Verified. Decide the cap on purpose and make "pool full" lose the cosmetic effect first, not the bullet.
- **Time to react.** From appearing to reaching the ship's row, give most bullets at least 0.7 to 1 s; fire from above the visible field or from enemies placed high, so the whole height is travel time. Genre-typical; consistent with the speeds above (Verified).
- **Gaps.** Between neighbouring bullets of a spread or wall leave about 2 to 3 ship widths; a deliberate hole 1.5 to 2; below about 1.2 feels unfair. Genre-typical.
- **Why it feels roomy.** Ship and box small against enemies; slow bullets; few of them; the player's area mostly empty because enemies enter from above and beside. Perceived scale: small enemies about the ship's size or less, medium 1.5 to 3 times, large 3 to 5, bosses a third to two thirds of the height. Genre-typical.
- **Pitfall on a new resolution.** Scale the art, the box, the bullets and the speeds together; keep the box a separate number, never "the sprite size". A wider screen adds side room but no travel time, which comes from the height.

## Hits, blink and respawn

- **Weapons act as armour.** A normal hit does not kill: it takes the weapon in use. A hit when that weapon is already gone, or a collision with a heavy enemy, destroys the ship outright. After a loss the game moves to another weapon within about half a second, so the next hit takes that one. All lost weapons come back at the next respawn. Verified.
- **A hit has three effects.** (1) A short recoil of about half a second: a knock-back away from the bullet that fades by halving, with sparks and no player control. (2) A blink of about two seconds in which bullets cannot hit. (3) A sound. Verified. Genre-typical blink length: 1.5 to 3 s.
- **Blink is drawing, not collision.** The ship is skipped every other step while blinking, and the collision test is simply not run. Verified for bullets; whether enemy bodies are also ignored is not confirmed (Hypothesis). The recoil frames still draw while blinking.
- **The life is paid at the end of the explosion.** A destroyed ship explodes for about a second (a fixed number of rounds), spawns debris on the way, and only then loses the life and respawns (or ends the game). The game-over check happens in that same step. Verified.
- **Respawn.** Weapons restored, the ship enters from below the bottom edge near the middle, rises for about half a second to the middle of its band, cannot be hit and is not controllable during the rise, then gets control while the blink runs out (about a second and a half). Verified. Genre-typical: respawn where the player died or at the bottom centre.
- **A rest after a death.** Enemy aggression drops to its minimum for a few seconds after each respawn (see the rank below). Verified.
- **Extra lives** come from score thresholds whose gaps grow. Verified.

## Precise movement

- **The studied game has no slow or focus mode.** No held button, no toggle; the ship's speed is fixed. The only slowdown is forced: a boss's grabbing arm divides the ship's speed by a factor that depends on the difficulty. Verified.
- **The speed is tuned so that gaps can be threaded at full speed.** Crossing the width takes about 1.5 to 2 s, about half a width per second; vertical speed is about equal to horizontal in logic units. Verified. Genre-typical: 1.5 to 2.5 s.
- **No acceleration; diagonals normalised** (about 0.71 on each axis). Verified.
- **A weak pull toward the centre on one axis** (a small fraction of the distance back each step) makes the edges slightly harder to hold than the middle: with a direction held the ship settles a little short of the bounds. Verified. A cheap way to keep the player off the walls; skip it if you want exact control.
- **Buttons.** Fire and second fire are separate; each weapon has a main shot and a second shot. Separate buttons step the selected weapon forward and back. Directions count while held; buttons count only on the step they are first pressed, and auto-fire works by clearing the held button every interval so the next step sees it as new. The interval is a player option. Verified.
- **If you add a precise mode:** make it a held button, not a toggle; speed about 0.4 to 0.6 of normal (Genre-typical); keep it independent of the weapon buttons and of the second shot. Because the studied ship is already slow and threads gaps, a precise mode there would be a convenience, not a need (Hypothesis).

## Stage pacing and difficulty

- **Length.** A stage plays for about 3 to 4 minutes before its boss, plus about 1 to 2 minutes of boss; one stage in the studied game ran about twice that. Verified for the recorded runs (their boss fights are inflated by a bot that lost its weapons).
- **Scroll.** A few dozen screens per stage at about one screen every 5 to 7 s, with the scroll stopped for the boss. Verified for the first stage, Hypothesis for the others.
- **Groups.** About 12 to 20 groups a minute, one every 3 to 5 s; spawns about one a second; a group is a few records at nearby script positions. Verified (counted from the stage scripts).
- **Variety.** About a dozen to twenty enemy types per stage, with three or four making up about half of all spawns. Verified.
- **A mid-boss and an end boss**; the scroll slows or stops for them. Verified.
- **Levels are script data and firing data.** The script marks records that easier levels skip and harder levels add. The level also changes how coarsely enemies aim (a few directions on the easiest, exact on the hardest), how fast their shots fly (half speed on the easiest), whether they fire at a ship that is level with or above them, and how close the ship must be before they stop firing. Verified.
- **The rank.** One number, capped, recomputed every step from a few sums: how far through the stage, which stage, how many weapons the player still has, how many lives, and the player's own settings (the difficulty setting being the largest term). Enemies read it to decide how often they fire (a random draw masked by a threshold the rank sets) and whether a kill leaves a parting shot. It drops to its minimum for a few seconds after every death, and it is held at its maximum once a boss fight drags on. Verified. Losing weapons lowers it, which is a built-in catch-up.
- **Pitfall.** Keep the rank's inputs few and visible to the designer; hidden sums make "why is it so hard here" unanswerable. Genre-typical.

## Implementation checklist

- [ ] Fixed step, deterministic, one update order written down once.
- [ ] Replay harness in place before the first enemy; first difference reported; mutation tests; missing recording is "skipped".
- [ ] Input reduced to one logical pad and read once per step.
- [ ] Fixed pools, a spawn that may fail, no allocation in play.
- [ ] Collisions mark; owners react next step.
- [ ] Script records are position-keyed; loads are counted gates.
- [ ] Every enemy follows the one template.
- [ ] All values the picture shows are snapshotted together.
- [ ] Freeze and single-step keys in the host.
- [ ] Whole-run draw-list comparison for any reference you have.
- [ ] Screens are modes with sub-states; every wait between them is counted; each stage starts from cleared object records.
- [ ] Demos are recorded pad streams with a fixed seed, played through the normal logic.
- [ ] Proportions set in ship lengths and seconds before the first bullet pattern; the hit box a separate, named, full-or-half constant; bullets tested as points or with their size added, on purpose.
- [ ] A hit costs something small first (a weapon) with a short blink; death pays the life at the end of the explosion; the enemy's aggression rests after a death.
- [ ] The difficulty number has few, visible inputs.
