# Architecture

How to structure a character mover so that it is predictable, testable and replayable. The tested reference is [examples/movekit](../examples/movekit/CharacterSim.cs).

## Contents

- [Layers](#layers)
- [The body shape](#the-body-shape)
- [State and config](#state-and-config)
- [Mode state machine](#mode-state-machine)
- [Order of work in one tick](#order-of-work-in-one-tick)
- [Choosing a controller type](#choosing-a-controller-type)
- [Fixed timestep and rendering](#fixed-timestep-and-rendering)
- [Data layout for many characters](#data-layout-for-many-characters)

## Layers

| Layer | Owns | Must not |
|---|---|---|
| Input | Raw device events, remapping, toggles, latching | Touch the body |
| Intent | Quantised move axes, buttons, yaw (a `MoveInput`) | Hold floats the server cannot reproduce |
| Simulation | `Step(ref state, input, world, config)` | Read a clock, a random source, or engine objects |
| World query | Sweeps, rays, overlaps, platform deltas (an `IMoveWorld`) | Mutate the simulation state |
| Presentation | Transform, animation, camera, sound | Feed back into the simulation |

The simulation takes the world as an interface so the same logic runs against an engine's physics, a test triangle soup, or a server's collision data. MoveKit's `IMoveWorld` has six queries: sphere sweep, ray, penetration depth, platform delta, water level and climb volume.

## The body shape

- Use a stack of spheres from radius to height minus radius, no more than one diameter apart. A capsule is the same thing. The position is the feet, so stand and crouch share an origin and a crouch only changes the top.
- Sphere casts are robust and cheap; box casts are not rotationally symmetric and catch on edges. Use boxes only for fixed-orientation bodies.
- Radius decides what gaps the character fits through. Height decides ceilings. Tune them with the level designers, not with the animator.
- Keep a skin width (0.01 to 0.05 m) between the shape and every surface. Everything that follows assumes it.

## State and config

State is plain data and everything in it is copied by value: position, velocity, mode, ground normal, jump flags and every timer as an integer tick count (`CoyoteTicks`, `BufferTicks`, `ModeTicks`, `WallCooldown`), plus the tick counter. A hash over the exact bits of the state is the cheapest determinism test there is.

Config is immutable at run time and is prepared once: durations in seconds become ticks, the jump numbers are solved for the tick, and the slope limit becomes a cosine. If a designer changes the tick rate, the config is re-prepared and the feel stays the same because the inputs were durations and heights.

## Mode state machine

| Mode | Enter when | Leave when | Gravity |
|---|---|---|---|
| Grounded | Probe finds walkable ground within snap distance and vertical speed is not upward | Ground lost, jump, mantle, climb volume | On, with snap |
| Airborne | Not grounded | Landing, water, climb volume, wall, ledge | On, fall multiplier when descending |
| Swimming | Immersion above 0.65 | Immersion below 0.45, or ledge exit by mantle | Replaced by buoyancy |
| Climbing | Inside a climb volume and moving into it | Jump off, leave the volume, reach the top | Off |
| Mantling | Ledge found in front, jump or forward input | Scripted path complete | Off, no collision during the path |
| Wall run | Airborne, fast enough, wall at the side, jump held | Time out, input released, wall lost, way blocked | Reduced |

Rules: transitions are decided in one function, in a fixed order (forced exits first, then water, climb, mantle, wall run, ground), each mode owns its own acceleration and gravity, a mode change never skips the tick's collision step, and modes are an enum in the state so the hash and the packet can carry them. Hysteresis (different enter and exit thresholds) stops flicker at the boundary. Crouch is a flag, not a mode, because it combines with grounded, airborne and swimming.

## Order of work in one tick

1. Decrement timers; latch buffered jump from the input.
2. Apply the moving platform's displacement for this tick (before the character's own move).
3. Resolve the mode: probe ground, test water and climb volumes, test ledges and walls.
4. Compute the wish velocity from input, acceleration and the speed cap for the mode.
5. Apply jump, cut, gravity.
6. Collide and slide with the combined displacement; run the step-up routine if blocked low.
7. Depenetrate with a capped push.
8. Snap to ground if grounded and descending.
9. Update coyote ticks, the platform link, and the tick counter.

Changing this order changes behaviour. Keep it in one function and cover it with tests.

## Choosing a controller type

| Type | Strong at | Weak at |
|---|---|---|
| Engine kinematic controller (CharacterController, CharacterBody3D, Rapier controller) | Little code; tuned slide and steps | Custom gravity or shape; hard to replay exactly |
| Own collide-and-slide on a kinematic body | Full control; replayable; same code on server | You own the bugs: perching, edge normals, tunnelling |
| Dynamic rigid body with forces | Pushing, ragdoll transitions | Grip, determinism, stairs, slopes; usually the wrong start |
| Engine-prediction component (Unreal CMC) | Built-in prediction and replication | Extension requires its saved-move pattern |

Default advice: use the engine controller until a concrete requirement (replay, custom gravity, server-side identical code) demands your own.

## Fixed timestep and rendering

- Simulate at a fixed rate (50 to 128 Hz is common; 60 or 64 Hz is typical). Render from interpolated positions. The camera follows the interpolated body, never the raw tick position.
- Accumulate frame time, run whole ticks, clamp the number of catch-up ticks per frame (five is a reasonable ceiling) and drop the backlog after a stall rather than chasing it.
- The tick rate is a gameplay constant. Changing it changes the jump unless the jump is solved for the new rate, which is why the numbers are derived from height and time.
- Teleports need an explicit "reset interpolation" call so the renderer does not smear the move.

## Data layout for many characters

For tens of characters an array of structs is fine. For hundreds (crowds, server rooms) keep the state in one contiguous array, run the step as a loop over it, batch the world queries, and give distant or idle characters a cheaper path (no step-up, no wall probe). Budgets are in [performance](performance.md).
