# Examples

Every file starts with a comment giving the target version, whether it is tested, and how to integrate it.

| File | Status | Expected behaviour | Run |
|---|---|---|---|
| [movekit](movekit/CharacterSim.cs) | Tested | Engine-neutral movement core: slide, steps, slopes, jump, coyote, buffer, crouch, mantle, wall run, swim, climb, platforms, move packets, state hash | `dotnet run --project tests/dotnet/MoveKit.Tests -c Release` prints 71 checks and `0 failed` |
| [threejs/rapierCharacter.ts](threejs/rapierCharacter.ts) | Tested | Fixed stepper, designed jump, coyote, buffer, autostep with Rapier 0.12.0 | `npm ci --ignore-scripts`, then `node --test tests/rapier.test.ts` |
| [bevy](bevy/src/lib.rs) | Tested | Fixed-step movement system with designed jump, coyote and buffer | `cargo test --locked` in `examples/bevy` |
| [godot/character_motor.gd](godot/character_motor.gd) | Documented, not tested | CharacterBody3D motor with the same rules; syntax-checked | `gdparse examples/godot/character_motor.gd` |
| [unity/CharacterMotor.cs](unity/CharacterMotor.cs) | Documented, not tested | CharacterController motor with the same rules | Add to a GameObject with a CharacterController |
| [unity/KinematicMotor.cs](unity/KinematicMotor.cs) | Documented, not tested | Kinematic Rigidbody collide-and-slide and depenetration | Add to a kinematic capsule and call `Step` from `FixedUpdate` |
| [unreal/SprintMovementComponent.h](unreal/SprintMovementComponent.h) | Documented, not tested | Saved-move sprint for the Character Movement Component; override signatures checked against the 5.9 reference, not compiled | Add to a module and set as the movement class |

The tool in [../scripts/movement_tool.py](../scripts/movement_tool.py) solves jump numbers and audits a project: `python scripts/movement_tool.py --help`.

The engine examples share one design: latch input in the frame loop, count timers in ticks, solve gravity and launch speed for the tick, and apply velocity without double scaling.
