---
name: gamedev-character-movement
description: "Build responsive on-foot character movement: acceleration, momentum, slopes, stairs, coyote time, jump buffering, crouch, climb, mantle, swim, wall run, movement state machines. Use for character controllers, jittery or floaty movement, ground detection bugs. Not for vehicles (gamedev-vehicle-physics) or netcode itself (gamedev-multiplayer-sync)."
license: MIT
metadata:
  author: cbevss
  version: "1.0.0"
---


# Character movement

## Scope and core principle

This skill covers on-foot character movement: acceleration, momentum, collide-and-slide, slopes, stairs, jumping, coyote time, input buffering, sprint, crouch, climb, mantle, swim, wall run, movement state machines, moving platforms, fixed timestep, and what a networked move contains. It does not cover vehicles, cameras, animation, or the full netcode.

Core principle: movement is a pure function of (state, quantised input, world, fixed step). Every timer is a whole number of ticks, nothing reads a wall clock or a random source, and the feel numbers (jump height, time to apex, coyote time) are designer inputs from which gravity and speeds are derived. Everything else in this skill follows from that.

## First questions

Ask only what changes the answer.

1. Which engine and version, and is a built-in controller already in use (Unity CharacterController, Godot CharacterBody3D, Unreal CharacterMovementComponent, Rapier controller)?
2. Is movement single-player, client-predicted, or server-authoritative? That decides how strict the determinism rules are.
3. What is the fixed tick rate, and is it allowed to change at run time?
4. Which abilities are in scope: sprint, crouch, mantle, climb, swim, wall run, moving platforms?
5. Is the symptom a feel problem (floaty, sticky, late jumps) or a correctness bug (tunnelling, jitter, sliding on slopes)?

## Decision tables

| Situation | Choose | Why |
|---|---|---|
| Standard walking character, no custom rules | The engine's built-in controller | It already solves slide, slopes, steps and snap; see [engines](references/engines.md) |
| Custom gravity, odd shapes, or full control of the response | Kinematic body with your own collide-and-slide | Dynamic bodies fight the rules; see [architecture](references/architecture.md) |
| Character must be pushed by physics | Kinematic controller plus explicit impulses to the other body | Keeps the character's own motion deterministic |
| Client prediction needed | Pure step function plus move packet | Replay after a correction must give the same result; see [implementation](references/implementation.md) |
| Unreal and a new project | Character Movement Component today; evaluate Mover separately | Mover is Experimental in the 5.9 docs; say so, and recheck its status for the version in use; see [compatibility](references/compatibility.md) |

| Feel goal | Set | Do not set |
|---|---|---|
| Jump of height H reaching the apex in time T | Gravity and launch speed solved from H, T and the tick | Gravity and speed by hand, then measure |
| Short hop on tap, full jump on hold | On release, cap upward speed at `sqrt(2 g (minHeight - gained))` | Zero, a fixed fraction, or a cut that waits for the minimum height and overshoots |
| Snappy ground, floaty air | High ground acceleration and deceleration, low air acceleration | One speed ramp for both |
| Forgiving ledges | Coyote ticks (about 0.1 s) and buffer ticks (about 0.12 s) | Longer windows that cause phantom jumps |

## Workflow

1. Fix the tick rate and write the config. Exit check: every duration is converted to ticks once, in one place.
2. Build the shape and the sweep: sphere stack or capsule, skin width, iteration cap. Exit check: a sweep into a wall stops one skin short, never inside it, even at an oblique angle.
3. Add the ground probe and snap. Exit check: standing on a slope or stair edge reports the true face normal (use a ray for the normal) and the body does not flicker between grounded and airborne.
4. Add steps and slopes. Exit check: a step up to the configured height succeeds, one a little higher is blocked, a slope beyond the limit is slid down, and a round foot cannot perch on an edge.
5. Add jump with timers. Exit check: `scripts/movement_tool.py jump` agrees with the measured apex and apex tick; a held jump reaches the height and a tap reaches the minimum.
6. Add the modes (crouch, mantle, climb, swim, wall run) as states with explicit entry and exit tests. Exit check: each mode has a test for entering, leaving, and being interrupted.
7. Add moving platforms: apply the platform's displacement before the character's own move. Exit check: standing still on a moving platform stays still relative to it.
8. If networked, define the move packet and replay. Exit check: the same packets replayed from the same state give a bit-identical hash, and hostile packets are clamped.
9. Run `python scripts/movement_tool.py audit <source folder>` on the project and read each finding. Exit check: no finding left unexplained.
10. Measure against the acceptance criteria below.

## Non-negotiable rules

| Rule | Reason |
|---|---|
| Move in the fixed step (`FixedUpdate`, `_physics_process`, `FixedUpdate` in Bevy, the CMC tick), never in the frame loop | Frame-rate-dependent speed and jump height, and no replay |
| Latch edge-triggered input in the frame loop and consume it in the tick | A press between two ticks is lost, or fires twice, if read in the tick |
| Keep timers as integer ticks | Wall-clock and float timers drift and cannot be replayed |
| Solve gravity and launch speed for the actual integrator and tick, and apply gravity on the launch tick too | The textbook formula under-shoots by several percent at 60 Hz; skipping gravity on the launch tick over-shoots |
| Cast, never teleport, and keep a skin gap; depenetrate before trusting a cast | Overlap at rest gives jitter, and many casts skip colliders the shape already overlaps |
| Ground is walkable when `dot(normal, up) >= cos(limit)`; steeper surfaces are walls to slide along | A raw "touching something below" flag makes steep slopes climbable |
| Snap to ground only if grounded last tick and not moving up, over a limited distance | Otherwise the snap cancels jumps or pulls the body off ledges |
| Decide all mode changes in one function, in a fixed order; each mode owns its acceleration and gravity | Scattered transitions flicker and cannot be replayed |
| Use a ray for the surface normal, a sweep for the distance | A sphere cast returns edge normals at step corners |
| Check the ceiling by overlapping the standing shape before uncrouching | A ray from the head misses geometry at the shoulders |
| Do not multiply velocity by delta in Godot `move_and_slide` | It applies the physics step itself; double scaling slows the body |
| Treat every incoming move as hostile on the server | Forged axes, unknown bits and huge deltas are speed hacks |
| Quantise input identically on client and server | Raw floats on one side diverge from the other |
| Corrections carry the full state: position, velocity, mode, and every mode timer, wall side and mantle progress | A field left out keeps its mispredicted value and the replay diverges again |
| Start wall runs and mantles inside the step, from state and input | A one-shot client event cannot be replayed and trusts the client |
| Label unverified engine API names as unverified | Unreal CMC member signatures change between releases |

## Failure to fix

| Symptom | Likely cause | Fix |
|---|---|---|
| Jitter against walls | Resting inside the surface; no skin gap | Back off by skin divided by the cosine of the hit angle |
| Stuck on stair edges | Edge normal from a sphere cast treated as a wall | Refine the normal with a ray; step up with raise, move, drop, validate |
| Cannot jump off a ledge edge | Ground flag drops on the first airborne tick | Coyote ticks, set only on walking off, cleared on jump |
| Jump lower than designed | Continuous formula used with a discrete integrator | Solve for the discrete tick count |
| Speed differs between machines | Movement in the frame loop or variable delta | Fixed step; accumulate and clamp catch-up steps |
| Slides down gentle slopes | No stop-on-slope rule | Zero horizontal slide on walkable slopes when there is no input |
| Rubber-banding in multiplayer | Client and server step differ | One shared step function; compare hashes; see [troubleshooting](references/troubleshooting.md) |
| Falls through thin floors at high speed | Move longer than the thinnest collider | Sweep, cap the per-tick distance, depenetrate with a cap |

## Acceptance criteria

- Jump apex within 1 percent of the designed height and on the designed tick, at the shipped tick rate.
- A step at the configured height is climbed in one tick; a step 5 cm higher is blocked.
- No frame in which a character standing still on flat ground reports airborne over 10 000 ticks.
- Two runs of the same move list from the same state give identical hashes; changing one input bit changes the hash.
- Hostile packets (NaN axes, unknown bits, sequence jumps) never move a character faster than the speed cap.
- At the target character count, movement costs less than the budget agreed for the platform; see [performance](references/performance.md).

## Read when

| File | Read when |
|---|---|
| [references/architecture.md](references/architecture.md) | Choosing the shape, the state machine and the data layout |
| [references/implementation.md](references/implementation.md) | Writing slide, steps, jump, modes, platforms, packets |
| [references/engines.md](references/engines.md) | Using Unity, Unreal, Godot, three.js with Rapier, or Bevy |
| [references/compatibility.md](references/compatibility.md) | Checking what is tested, documented, or needs an SDK |
| [references/performance.md](references/performance.md) | Budgeting casts, many characters, hitches |
| [references/troubleshooting.md](references/troubleshooting.md) | Diagnosing a symptom |
| [references/testing.md](references/testing.md) | Writing movement tests and acceptance checks |
| [references/sources.md](references/sources.md) | Checking where an engine claim came from |
| [examples/README.md](examples/README.md) | Finding and running the examples |
| [examples/movekit](examples/movekit/CharacterSim.cs) | Copying the tested engine-neutral core |
| [scripts/movement_tool.py](scripts/movement_tool.py) | Solving jump numbers or auditing a project |

## Related skills

| Skill | Use it for | If not installed |
|---|---|---|
| `gamedev-multiplayer-sync` | Replication, snapshots, rollback netcode | Use the move packet and replay rules here and say the transport is out of scope |
| `gamedev-authoritative-server` | Server-held player state and validation | Apply the hostile-input rules here on the server side |
| `gamedev-camera` | Follow and aim cameras fed by this body | Interpolate the rendered position; do not drive physics from the camera |
| `gamedev-vehicle-physics` | Wheeled and flying movement | State that vehicles are out of scope and keep the on-foot body separate |
| `gamedev-controller` | Gamepad dead zones, rebinding, input devices | Do dead zones and remapping in the input layer as described in implementation.md |
| `gamedev-replay` | Deterministic replays built on the move list | Record the quantised move list and the initial state only |
| `gamedev-accessibility` | Toggle crouch, remapping, input timing aids | Use the accessibility notes in implementation.md |
