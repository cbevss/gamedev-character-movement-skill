# Testing

How to test movement, with the tests in this repository as the model. Run them with `python tests/run.py`.

## Contents

- [Principles](#principles)
- [Test world](#test-world)
- [Test catalogue](#test-catalogue)
- [Determinism tests](#determinism-tests)
- [Negative controls](#negative-controls)
- [Engine-side tests](#engine-side-tests)
- [Acceptance checklist](#acceptance-checklist)

## Principles

- Test the simulation, not the engine: a pure step function with a test world needs no editor and runs in milliseconds.
- Assert ranges that follow from the design (apex within a tick of travel of the target), not exact floats, except where the design promises exactness (the discrete apex).
- Every test that checks something should be able to fail. Add a negative control that breaks the thing and confirms the test notices.
- Fix tests that are wrong rather than loosening a number until it passes, and write the reason next to any tolerance.

## Test world

[TriangleWorld](../examples/movekit/TriangleWorld.cs) is a triangle soup with helper builders: boxes, ramps, moving platforms, water volumes and climb volumes. Sweeps are exact sphere-triangle tests (face, edge, vertex, front side only). It is slow and simple on purpose, so a failing test is easy to reason about. Engine tests use the engine's colliders instead and are fewer.

## Test catalogue

| Area | Check |
|---|---|
| Jump maths | Discrete apex equals the height on the designed tick; the continuous numbers under-shoot at 60 Hz by about 4 percent |
| Floor | Standing still stays grounded for 10 000 ticks; seams between adjacent floor boxes do not flicker |
| Walls | Stops short by a gap between a fifth of the skin and 1.5 times the skin; no overlap; no tunnelling at high speed; corner slide works |
| Depenetration | A body placed overlapping a wall is pushed out within a few ticks and by no more than the cap |
| Slopes | Walks up a slope under the limit; slides down one over it; holds still on a walkable slope with no input; ground normal follows the slope |
| Stairs | Climbs steps at the limit in one tick each; blocked 5 cm over; descends without airborne ticks; no perching on a rounded edge |
| Jump feel | Held jump reaches the height; tap reaches at least the minimum and under the minimum plus 0.2 m |
| Coyote and buffer | Jump allowed within the window after walking off, refused after; buffered press fires on landing; a press is not remembered past the window |
| Momentum | Speed never exceeds the cap on the ground; air control does not reduce speed above the cap and scales with stick deflection; fall speed is capped |
| Crouch | Cannot stand under a low ceiling; stands when released and clear; stays crouched while the ceiling is present |
| Mantle | A jump at a 1 m ledge lands on top; a ledge above the limit is refused; a low ceiling refuses the mantle |
| Wall run | Starts only above the speed gate and with jump held; ends on the timer and when an obstacle blocks the way; cooldown prevents an immediate restart; wall jump kicks away |
| Swim | Enters at the upper immersion threshold and leaves at the lower; floats near the surface; fast entry loses speed |
| Climb | Moves along the volume; gravity off; jump leaves |
| Platforms | Standing on a moving platform keeps the relative position; rotation carries; leaving adds the platform's velocity |

## Determinism tests

1. Run a fixed move list from a fixed state twice; the hash of the final state must match exactly.
2. Run the same list through the quantised packet path on both sides; the client's predicted state must match the server's.
3. Flip one input bit in the middle; the hash must change.
4. Replay from a mid-run snapshot with the remaining packets; the result must equal the uninterrupted run.
5. Hostile packets: NaN axes (cannot occur after quantisation, but check the decode path), unknown button bits, the minimum signed byte, a full diagonal; the speed must never exceed the cap.

## Negative controls

| Control | Expected |
|---|---|
| Client simulates with raw floats, server with quantised input | States diverge |
| The same jump numbers at 30 Hz instead of 60 Hz | A different apex (shows why the numbers are solved per tick) |
| Skin back-off without the hit-angle divisor | The oblique-gap test fails |
| Step-up without tread validation | The perching test fails |

## Engine-side tests

- Unity: edit-mode tests for the maths and play-mode tests for the controller on a test scene; assert on positions after N `FixedUpdate` calls using `WaitForFixedUpdate`.
- Godot: a headless script that builds a scene, steps `_physics_process` manually, and asserts; the GDScript example is only syntax-checked in this repository.
- Unreal: automation tests or a functional test map with a recorded move list; for networking, run with simulated latency and loss and compare correction counts.
- Rapier: the [rapier.test.ts](../tests/rapier.test.ts) pattern: build a world, call `tick` and `world.step()` in a loop, assert.
- Bevy: drive `FixedUpdate` with `run_schedule` after advancing `Time<Fixed>`, as in the Rust example's tests.

## Acceptance checklist

- The test suite passes with zero warnings.
- The determinism hash test passes on every target architecture that ships.
- A human has played the shipped build on the lowest-spec device, with the fixed step visible in a debug overlay (tick rate, catch-up ticks, grounded flag, mode, speed).
- Jump height, time to apex and speed caps were measured in the build, not only read from config.
