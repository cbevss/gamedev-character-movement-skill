# Performance

Figures are targets to measure against, not measurements. The tested core was not benchmarked, so treat every number here as illustrative until the project's own profile confirms it.

## Contents

- [Cost model](#cost-model)
- [Reducing cost](#reducing-cost)
- [Budgets](#budgets)
- [Memory](#memory)
- [Measuring](#measuring)

## Cost model

One character per tick performs, roughly:

| Work | Queries | Notes |
|---|---|---|
| Ground probe | 1 sphere cast and 1 ray | Every tick |
| Collide and slide | 1 to 4 sphere sweeps | One for free motion; more when sliding |
| Depenetration | 1 overlap query, more only on contact | Usually empty |
| Step-up | Up to 3 sweeps and 1 ray | Only when blocked low |
| Mantle, wall run probes | 2 to 4 rays | Only while airborne and moving |
| Ceiling check | 1 overlap | Only when uncrouching |

A walking character on open ground costs about three queries. A character in a corridor corner can cost ten. Query cost depends on the engine and the geometry, which is why the profile decides.

## Reducing cost

- Skip the probes when nothing can have changed: standing still on a static floor needs one ground query, not the full set.
- Stagger AI characters: simulate far or off-screen characters at half rate with a doubled step, or with a reduced mode set (no wall run, no mantle).
- Use layers and masks so sweeps ignore triggers, small props and other characters unless they matter.
- Use the non-allocating query variants (for example `CapsuleCastNonAlloc`, `OverlapCapsuleNonAlloc` in Unity) with reused buffers; allocation is the usual cause of periodic hitches.
- Keep colliders simple: convex hulls and boxes for the world near characters; avoid sweeping against dense triangle meshes where a primitive would do.
- Batch where the engine allows it (batched ray casts in Unity, shape queries in Godot's `PhysicsDirectSpaceState3D`).
- Cap the iteration count and the step-up attempts; a pathological corner then costs a bounded amount.

## Budgets

| Scenario | Illustrative target |
|---|---|
| Player character | Under 0.2 ms per tick on the lowest target device |
| 100 AI characters | Under 2 ms per tick total on a mid desktop CPU, with staggering |
| Dedicated server with 64 players | Under 10 percent of one core at the tick rate |

Agree the real numbers per platform and test on the weakest one. A fixed 60 Hz tick means a 16.7 ms frame budget in total; movement should be a small slice of the physics budget.

## Memory

State per character is a few hundred bytes (positions, velocities, timers); the cost is in the world queries, not the state. A replay or prediction buffer needs one `MoveInput` and one state snapshot per unacknowledged tick; at 60 Hz and a 250 ms round trip that is about 15 entries per player.

## Measuring

1. Profile with the engine profiler; mark the movement step as its own sample.
2. Count queries per tick per character with a counter in the world wrapper, and log the maximum.
3. Test the worst geometry: a stair-and-corner room full of characters.
4. Watch for periodic spikes (allocation, step-up storms) as well as the average.
5. Re-measure after changing the tick rate; per-tick cost is constant, so the total scales with the rate.
