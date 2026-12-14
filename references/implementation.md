# Implementation

Recipes in the order the workflow uses them. Code names refer to [examples/movekit](../examples/movekit/CharacterSim.cs), which is tested.

## Contents

- [Acceleration, deceleration and momentum](#acceleration-deceleration-and-momentum)
- [Collide and slide](#collide-and-slide)
- [Depenetration](#depenetration)
- [Ground probe and snap](#ground-probe-and-snap)
- [Slopes](#slopes)
- [Stairs and steps](#stairs-and-steps)
- [Jumping](#jumping)
- [Coyote time and input buffering](#coyote-time-and-input-buffering)
- [Sprint and crouch](#sprint-and-crouch)
- [Mantle, climb, swim, wall run](#mantle-climb-swim-wall-run)
- [Moving platforms](#moving-platforms)
- [Move packets and replay](#move-packets-and-replay)
- [Accessibility and input](#accessibility-and-input)

## Acceleration, deceleration and momentum

- Ground: move the horizontal velocity towards `wish * cap` by `rate * dt`, a constant-rate approach that cannot overshoot. Use the acceleration rate while input is held and the cap is not exceeded, and the deceleration rate otherwise, including when the speed is above the cap (after a slide or a launch). That one rule removes the double-decel bug.
- Air: add speed only along the wish direction and only up to the cap (`add = cap - dot(v, dir)`, clamp at zero). Speed above the cap is kept, which is what makes strafe-jump momentum a design choice rather than an accident.
- Momentum on landing: keep the horizontal velocity; let ground friction act through the deceleration rate. Zero it only when the design asks for a hard stop.
- Normalise the wish vector before scaling by the cap; a diagonal must not be faster than a straight line. The server clamps the vector length again.

## Collide and slide

1. Sweep the shape along the remaining displacement. No hit: move all of it and stop.
2. On a hit, move `distance - back`, where `back = skin / clamp(-dot(dir, n), 0.25, 1)`. The division matters: a hit at a shallow angle with a plain skin back-off leaves the body closer than the skin to the surface.
3. Project the remaining displacement (and the velocity) onto the hit plane.
4. Repeat, with an iteration cap of 3 to 5.
5. Creases: after a second plane, slide along the crease (cross product of the two normals). A third distinct plane stops the move for this tick.

Many sweeps skip colliders the shape already overlaps, so a body that starts a tick inside geometry can pass straight through. Unity documents this for `Physics.SphereCast`; its `CapsuleCastAll` instead returns such colliders with distance zero and a normal opposite to the sweep. Check what your engine's query does. Depenetrate before trusting a sweep, and never replace the sweep with an overlap test at the end position.

Cap the per-tick travel below the thinnest collider (or sub-step) so thin floors are not skipped. Ignore hits whose normal points away from the motion (starting inside a back face).

## Depenetration

After sliding, query overlaps and push out along the penetration vector, capped per iteration (about 0.1 m) with two or three passes. The cap stops one bad contact (for example a moving wall) from teleporting the body. Push by `depth + skin * 0.5` so the body ends with a margin and the next sweep does not start in contact.

## Ground probe and snap

- Probe with a short sphere cast downwards: distance at least the step height, scaled up with horizontal speed times the tangent of the slope limit so a fast descent of a ramp does not leave the ground.
- A sphere cast returns the normal of the part it touched. At a step corner that is the edge's blended normal, which can read as a steep slope. Take the face normal from a ray cast at the contact point (or slightly inside it).
- Snap down only when grounded last tick and not moving upward; never snap after a jump, or the jump is cancelled.
- Treat "grounded" as a state with a debounce rather than a raw per-tick flag. Coyote time, below, is that debounce for jumping.

## Slopes

- Walkable when the normal's Y is at least `cos(limit)` (50 degrees is a common default).
- Steeper surfaces are walls: slide along them and do not gain height.
- With no input on a walkable slope, hold position (zero the slide), or the body creeps downhill.
- Walking down a slope follows the surface with snap; walking up loses horizontal speed to the projection onto the slope, which is acceptable unless the design wants constant speed (then rescale the projected velocity).

## Stairs and steps

Sequence: raise by the step height (blocked by a ceiling: raise less), move forward the remaining displacement, drop by the step height plus a margin, then validate.

Validation is what stops perching, where a round foot rests on the edge of a tall step:

1. Cast a ray down at the front of the foot, not the centre.
2. Reject if the tread normal is not walkable.
3. Reject if the tread is higher than the step height above the starting feet.
4. Reject if the lift is outside a small range (about minus 0.05 to half the radius), which means the sphere landed on an edge.
5. Set the final height to the tread height plus skin.

Descending stairs is the snap rule: stay grounded while the ground drops by less than the snap distance.

## Jumping

Design from height `H` and time to apex `T`, not from gravity and speed.

| Integrator | Gravity | Launch speed | Result |
|---|---|---|---|
| Continuous | `2H / T²` | `2H / T` | Exact only in continuous time |
| Semi-implicit Euler, `v -= g dt; y += v dt`, n = round(T / dt) | `2H / (dt² n (n - 1))` | `g n dt` | Apex exactly H on tick n |

With the continuous numbers at 60 Hz a 2.2 m design reaches 2.108 m, about 4 percent low. `scripts/movement_tool.py jump --height 2.2 --time 0.4` prints both sets.

The fixed-step row assumes gravity is also applied on the launch tick: set `v = launch`, apply the release cut, subtract `g dt`, then move. Putting gravity in an `else` branch of the jump test skips it once and the 2.2 m jump reaches 2.39 m.

Variable height: record the start height. While rising with the button released, cap the upward speed at what still reaches the minimum height:

- `remaining = max(0, minHeight - (y - startY))`
- `cut = sqrt(2 g remaining)`; on a fixed step with `v -= g dt; y += v dt`, use `g dt / 2 + sqrt((g dt / 2)² + 2 g remaining)`, which lands on the minimum height instead of slightly under it
- `v = min(v, max(softStop, cut))`, where `softStop` (about 2 m/s) keeps a late release from stopping dead

A tap then gives exactly the minimum hop, and the cap needs no extra state to replay. Two common versions are wrong: setting the speed to zero or a fixed fraction ignores the minimum, and waiting until the minimum height is reached before cutting overshoots it (0.57 m for a 0.4 m design in MoveKit's own earlier version). A heavier gravity multiplier when descending (about 1.3) gives a snappier arc and does not change the apex.

## Coyote time and input buffering

- Coyote ticks: set to the window (about six at 60 Hz) only on the tick the character walks off a ledge without jumping; decrement each tick; clear on jump. Allow the jump while the counter is above zero.
- Buffer ticks: on a jump press set the counter (window plus one, so it lasts a whole window after the decrement); consume on the first tick the jump is allowed; clear on use.
- Both are integers, so replay is exact. Keep the windows short; long windows cause jumps the player did not intend.
- A press on the same tick as landing must jump, not wait a tick.

## Sprint and crouch

- Sprint: raise the speed cap while sprint is held and the character is moving forward; drop it on release, on stopping, in the air if the design says so, or when entering crouch. The acceleration rate does the smoothing.
- Crouch: lower the top of the shape (feet fixed), reduce the cap, optionally reduce the step height.
- Ceiling check on standing: overlap-test the full standing shape at the current position, ignoring the character. A ray from the head misses shoulders and slanted ceilings. While the check fails, stay crouched even if the key is released.
- Offer toggle as well as hold; see the accessibility section.

## Mantle, climb, swim, wall run

- Mantle: cast a ray forward just above step height to find the wall, a ray down from above the wall top to find the ledge, check the ceiling above the target, and overlap-test the standing shape at the target. If all pass, run a scripted path (rise, then over) for a fixed number of ticks with collision off, then return to grounded. The mantle height limit and reach are config values.
- Climb: a volume (ladder, vines) the character enters by moving into it; gravity off, vertical input moves along the volume, jump leaves it.
- Swim: immersion is the fraction of the body under the surface. Enter at 0.65, leave at 0.45. Buoyancy pulls to a float level just below the surface. Damp fast entries with drag so a fall into water does not carry the speed underwater. Leave by mantle when a ledge is in reach.
- Wall run: side probes for a wall, a minimum speed, jump held, reduced gravity, a time limit and a cooldown, and a wall jump with an outward kick. All timers are ticks.

## Moving platforms

- Track the platform under the feet. Each tick, compute its displacement (including rotation, applied to the character's offset from the platform's origin) and move the character by that first; then run the character's own move relative to the platform.
- On leaving, add the platform's velocity to the character's, so a jump off a moving platform keeps the platform's speed.
- In Godot, `platform_on_leave` chooses what to add; in Unity, compute it yourself or parent with care.

## Move packets and replay

A move packet carries only what the server cannot derive. MoveKit's `MovePacket`:

| Field | Type | Notes |
|---|---|---|
| Sequence | ushort | Wraps; compare with wrap-aware arithmetic |
| Yaw | ushort | 65 536 steps per turn, quantised on both sides |
| Move X, Move Y | sbyte | Range -127 to 127; the value -128 is mapped to -127 |
| Vertical | sbyte | Swim and climb axis |
| Buttons | byte | Jump held, jump pressed, sprint, crouch; unknown bits dropped |

Rules: quantise on the client before simulating, so the client predicts with the same numbers the server will receive. The server drops unknown bits, clamps the diagonal length, rejects non-increasing sequences, and limits how many moves it accepts per second (a rate cap prevents speed hacks that send extra moves). Replay after a correction: reset to the server state for the acknowledged sequence, then re-run every unacknowledged packet through the same `Step`.

A correction must carry the whole simulation state, not just the position: position, velocity, movement mode, crouch, ground or platform id, and each mode's own data (wall normal and side, wall-run time, mantle start, target and progress, coyote and buffer counters, cooldowns, jump start height). Any field left out keeps its mispredicted value, and the replay diverges again. Test it by hashing the full state on both sides.

Mode changes such as starting a wall run or a mantle are decided inside `Step` from that state and the input, on both sides. A client-side event or RPC that says "I started a mantle" cannot be replayed and lets the client choose the outcome; send the button, not the result. Replication, snapshots and lag compensation are for `gamedev-multiplayer-sync`.

## Accessibility and input

- Offer hold and toggle for crouch and sprint; remappable bindings; analogue dead zones that the player can change.
- Longer coyote and buffer windows work as an assist option; expose them as a setting rather than hard-coding generous values.
- Do not require rapid repeated presses for core movement; offer hold-to-repeat alternatives.
