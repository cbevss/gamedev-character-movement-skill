# Sources

Every claim about an engine API in this skill came from one of these pages or packages, read on the date shown.

| Source | Version or date | Used for | Verified |
|---|---|---|---|
| [Unity CharacterController](https://docs.unity3d.com/6000.3/Documentation/ScriptReference/CharacterController.html) | 6000.3 | `skinWidth`, `stepOffset`, `slopeLimit`, `isGrounded`, `Move`, `SimpleMove` | 2026-12-14 |
| [Unity Rigidbody](https://docs.unity3d.com/6000.3/Documentation/ScriptReference/Rigidbody.html) | 6000.3 | `linearVelocity`, `MovePosition`, interpolation | 2026-12-14 |
| [Unity Physics.ComputePenetration](https://docs.unity3d.com/6000.3/Documentation/ScriptReference/Physics.ComputePenetration.html) | 6000.3 | Depenetration query | 2026-12-14 |
| Unity [Physics.SphereCast](https://docs.unity3d.com/6000.3/Documentation/ScriptReference/Physics.SphereCast.html), [Physics.CapsuleCastAll](https://docs.unity3d.com/6000.3/Documentation/ScriptReference/Physics.CapsuleCastAll.html) | 6000.3 | What a sweep reports when it starts inside a collider | 2026-12-14 |
| [Unity CharacterController.minMoveDistance](https://docs.unity3d.com/6000.3/Documentation/ScriptReference/CharacterController-minMoveDistance.html), [enableOverlapRecovery](https://docs.unity3d.com/6000.3/Documentation/ScriptReference/CharacterController-enableOverlapRecovery.html) | 6000.3 | Small moves being ignored, built-in overlap recovery | 2026-12-14 |
| [Unity Physics.CapsuleCast](https://docs.unity3d.com/6000.3/Documentation/ScriptReference/Physics.CapsuleCast.html) | 6000.3 | Sweep query and the non-allocating variants | 2026-12-14 |
| [Godot CharacterBody3D](https://docs.godotengine.org/en/stable/classes/class_characterbody3d.html) | 4.8 (stable) | Properties and methods, `move_and_slide` delta behaviour, snapping | 2026-12-14 |
| [Godot PhysicsBody3D](https://docs.godotengine.org/en/stable/classes/class_physicsbody3d.html) | 4.8 (stable) | `move_and_collide`, `test_move` | 2026-12-14 |
| [Godot physics interpolation](https://docs.godotengine.org/en/stable/tutorials/physics/interpolation/physics_interpolation_introduction.html) | 4.8 (stable) | Logic in `_physics_process`, `reset_physics_interpolation` | 2026-12-14 |
| [Unreal UCharacterMovementComponent](https://dev.epicgames.com/documentation/en-us/unreal-engine/API/Runtime/Engine/UCharacterMovementComponent), [FSavedMove_Character](https://dev.epicgames.com/documentation/en-us/unreal-engine/API/Runtime/Engine/FSavedMove_Character) | 5.9 | Signatures of every member the sprint example overrides, except `AllocateNewMove` | 2026-12-14 |
| [Unreal Mover overview](https://dev.epicgames.com/documentation/en-us/unreal-engine/mover-in-unreal-engine) | 5.9 | Experimental status, rollback networking, relationship to the Character Movement Component | 2026-12-14 |
| [Unreal UCharacterMoverComponent API](https://dev.epicgames.com/documentation/en-us/unreal-engine/API/Plugins/Mover/UCharacterMoverComponent) | 5.9 | The class derives from `UMoverComponent` | 2026-12-14 |
| [Bevy FixedUpdate](https://docs.rs/bevy/latest/bevy/app/struct.FixedUpdate.html) | 0.20.1 | Schedule name and role | 2026-12-14 |
| [Bevy Time Fixed](https://docs.rs/bevy/latest/bevy/time/struct.Fixed.html) | 0.20.1 | `Time<Fixed>`, 64 Hz default, `from_hz`, `delta_secs` | 2026-12-14 |
| [Rapier JavaScript package](https://www.npmjs.com/package/@dimforge/rapier3d-compat) | 0.12.0 | `KinematicCharacterController` method names, read from the installed type declarations | 2026-12-14 |
| [three.js package](https://www.npmjs.com/package/three) | 0.187.0 | Version pinned for the headless tests | 2026-12-14 |
