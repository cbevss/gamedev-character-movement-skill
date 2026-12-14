# Engines

Per-engine notes. Names were checked against the pages listed in [sources](sources.md) unless marked unverified. Code is in [examples](../examples/README.md).

## Contents

- [Unity 6000.3](#unity-60003)
- [Unreal Engine 5.9](#unreal-engine-59)
- [Godot 4.8](#godot-48)
- [three.js with Rapier](#threejs-with-rapier)
- [Bevy 0.20](#bevy-020)

## Unity 6000.3

Status: documented, not tested (no editor was available). Example: [CharacterMotor.cs](../examples/unity/CharacterMotor.cs), [KinematicMotor.cs](../examples/unity/KinematicMotor.cs).

| Topic | Fact |
|---|---|
| Built-in controller | `CharacterController` has `skinWidth`, `stepOffset`, `slopeLimit`, `minMoveDistance`, `isGrounded`, `collisionFlags` |
| Moving | `Move(Vector3)` takes a displacement (already scaled by the step). `SimpleMove` ignores Y and applies gravity itself, so it cannot jump |
| `isGrounded` | Reflects the previous `Move`; read it before the next move and push down slightly (a small negative Y) to keep contact |
| Callbacks | `OnControllerColliderHit` on the `MonoBehaviour` for pushes and platform detection |
| Kinematic body | A `Rigidbody` with `isKinematic`, moved with `MovePosition` in `FixedUpdate`; enable interpolation for rendering and follow cameras |
| Velocity name | `Rigidbody.linearVelocity` in Unity 6 (the older `velocity` name is the pre-6 spelling) |
| Queries | `Physics.CapsuleCast`, `CapsuleCastNonAlloc`, `OverlapCapsuleNonAlloc`, `ComputePenetration` |
| What `CharacterController` leaves to you | Moving platforms, coyote time and buffering, crouch clearance, custom slope sliding. Slide, slope limit, step offset, skin width and overlap recovery (`enableOverlapRecovery`) are built in |
| `minMoveDistance` | Moves shorter than this are ignored, so set it to 0 when small per-tick motion goes missing |
| Pitfall | Do not call `Physics.SyncTransforms` inside `FixedUpdate` per character; it is costly |

Input: latch presses in `Update` and consume them in `FixedUpdate`. `Time.fixedDeltaTime` is the tick; solve the jump for it at start-up. A `CharacterController` cannot be resized from its transform scale; set `height` and `center` and keep the feet fixed. CharacterController is not deterministic across machines or versions, so use your own step for server-authoritative play.

## Unreal Engine 5.9

Status: documented, not tested. Example: [SprintMovementComponent.h](../examples/unreal/SprintMovementComponent.h) and [.cpp](../examples/unreal/SprintMovementComponent.cpp).

| Topic | Fact |
|---|---|
| Character Movement Component (CMC) | The production movement and prediction system for `ACharacter`; supported for the foreseeable future according to Epic |
| Mover | Plugin documented as Experimental in 5.9, with a warning to use caution when shipping; supports rollback networking through the Network Prediction plugin or Chaos Networked Physics; intended as the next-generation replacement. `UCharacterMoverComponent` derives from `UMoverComponent` |
| Choice today | CMC for shipping work; Mover for evaluation and prototypes, with its upgrade guide ("Upgrade to Mover Plugin 5.9") in hand |
| Extension pattern | A saved-move subclass carrying your input bits in the compressed flags, a CMC override reading them, and a prediction-data class that allocates your saved move; custom modes through a custom movement mode value and the physics function for it |
| Checked | Every override in the example matches the 5.9 reference for [UCharacterMovementComponent](https://dev.epicgames.com/documentation/en-us/unreal-engine/API/Runtime/Engine/UCharacterMovementComponent) and [FSavedMove_Character](https://dev.epicgames.com/documentation/en-us/unreal-engine/API/Runtime/Engine/FSavedMove_Character). `AllocateNewMove` had no reference page: confirm it in the engine header |

Rules specific to CMC: put every predicted input in the saved move, never in actor state; do not combine moves with different wishes; mirror the same state on the server through the compressed flags. Units are centimetres, so speeds in the example are 100 times the metre values elsewhere.

## Godot 4.8

Status: documented, not tested in the editor; [character_motor.gd](../examples/godot/character_motor.gd) is syntax-checked with `gdparse`.

| Topic | Fact |
|---|---|
| Node | `CharacterBody3D`; call `move_and_slide()` from `_physics_process` |
| Velocity | Keep `velocity` in metres per second. `move_and_slide` applies the physics step itself, so multiplying by delta slows the body |
| Floor properties | `floor_max_angle`, `floor_snap_length`, `floor_stop_on_slope`, `floor_constant_speed`, `floor_block_on_wall`, `up_direction`, `wall_min_slide_angle`, `max_slides`, `safe_margin`, `slide_on_ceiling` |
| Modes | `motion_mode` is `GROUNDED` or `FLOATING` (use floating for swimming, flying or top-down) |
| Platforms | `platform_floor_layers`, `platform_on_leave` (`ADD_VELOCITY`, `ADD_UPWARD_VELOCITY`, `DO_NOTHING`), `get_platform_velocity()` |
| Queries | `is_on_floor`, `is_on_floor_only`, `get_floor_normal`, `get_last_motion`, `get_real_velocity`, `apply_floor_snap` |
| Lower level | `move_and_collide(motion, test_only, safe_margin, recovery_as_collision, max_collisions)` and `test_move(...)` for the crouch ceiling check |
| Settings | `physics/common/physics_ticks_per_second`, `physics_jitter_fix`, `physics_interpolation` |

Snapping is not applied while the body moves along `up_direction`, which is why a jump is not cancelled by `floor_snap_length`. With physics interpolation on, move logic stays in `_physics_process` and call `reset_physics_interpolation()` after a teleport. Input events handled in `_unhandled_input` are the place to latch presses.

## three.js with Rapier

Status: tested headless with `node --test`; no rendering is exercised. Example: [rapierCharacter.ts](../examples/threejs/rapierCharacter.ts) with [tests/rapier.test.ts](../tests/rapier.test.ts). Versions: three 0.187.0, `@dimforge/rapier3d-compat` 0.12.0.

- three.js has no physics. Rapier's `KinematicCharacterController` provides collide-and-slide: `setUp`, `setOffset`, `setSlideEnabled`, `enableAutostep(maxHeight, minWidth, includeDynamicBodies)`, `setMaxSlopeClimbAngle`, `setMinSlopeSlideAngle`, `enableSnapToGround(distance)`, `computeColliderMovement(collider, desired)`, `computedMovement()`, `computedGrounded()`, `computedCollision(i)`, `setApplyImpulsesToDynamicBodies`, `setCharacterMass`.
- The controller moves nothing: read `computedMovement()` and apply it with `setNextKinematicTranslation` on a kinematic body, then step the world.
- Apply gravity every tick, grounded or not. A body that requests zero downward movement gives the controller nothing to hit, and `computedGrounded()` flickers; the example also treats "downward motion was cut short" as grounded because the flag can lag by one tick.
- Run the physics at a fixed rate with an accumulator and a clamp ([FixedStepper](../examples/threejs/rapierCharacter.ts)); copy the interpolated position to the mesh.
- Initialise Rapier once with `await RAPIER.init()` before creating a world.

## Bevy 0.20

Status: tested with `cargo test` (bevy 0.20.1 with default features off, so only the app, ecs, time and math crates build). No window or physics plugin is exercised. Example: [examples/bevy](../examples/bevy/src/lib.rs).

- Schedules: `FixedUpdate` for movement, `FixedPostUpdate` for reacting to it, `RunFixedMainLoop` with its `RunFixedMainLoopSystems` sets for ordering variable-rate systems around the fixed loop. The clock is `Time<Fixed>` (default 64 Hz; `Time::<Fixed>::from_hz`), read with `delta_secs()`.
- Bevy core has no character controller. Use a physics plugin that ships one for your Bevy version (for example Avian or Rapier); check that the plugin release targets the Bevy version in use, because that mapping was not verified here.
- Interpolate the rendered transform between fixed ticks, or the body steps visibly at fixed-tick boundaries.
- Input: write the wish and the latched press from a frame-rate system; consume them in the fixed system and clear them there.
