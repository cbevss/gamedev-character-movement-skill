# Compatibility

Status words: `Tested` (a check in `tests/tests.json` compiles or runs it), `Documented, not tested`, `Conceptual`, `Unsupported`, `Needs extra SDK`.

| Target | Version | Status | Evidence |
|---|---|---|---|
| MoveKit engine-neutral core (C#) | .NET 8 test host, netstandard2.1 library, C# 9 | Tested | `tests/dotnet/MoveKit.Tests`, 71 checks, zero warnings |
| Movement tool script | Python 3 standard library | Tested | `tests/test_tool.py`, 11 tests |
| three.js with Rapier | three 0.187.0, `@dimforge/rapier3d-compat` 0.12.0, Node 24 or later | Tested | `tests/rapier.test.ts` (headless, 6 tests) and a strict `tsc` type-check |
| Bevy movement system | bevy 0.20.1, default features off | Tested | `cargo test --locked` in `examples/bevy` (3 tests, no window) |
| Godot CharacterBody3D | 4.8 | Documented, not tested | `gdparse` syntax check only; no editor available |
| Unity CharacterController and kinematic Rigidbody | 6000.3 | Documented, not tested | API names checked on the 6000.3 reference; no editor available |
| Unreal Character Movement Component | 5.9 | Documented, not tested | Saved-move override signatures checked against the 5.9 reference; not compiled |
| Unreal Mover plugin | 5.9 | Conceptual | Epic documents it as Experimental; no code is provided |
| Consoles (PlayStation, Xbox, Switch) | Any | Needs extra SDK | Platform-holder SDK and NDA; see below |
| Godot 3.x, Unity before 6 `velocity` naming | Older | Unsupported | Not checked; names differ |

## Platform story

Movement code has no platform dependency beyond the engine. The portable parts are the step function, the config and the move packet; the engine glue is thin. Differences that do matter across platforms:

| Concern | Detail |
|---|---|
| Floating-point determinism | The same source can give different bits on different CPU architectures or compilers (fused multiply-add, x87 versus SSE, library maths functions). Use the hash test to find out; for lockstep or server-verified play, accept a tolerance on the client and let the server decide, or use fixed-point |
| Frame rate | The fixed step makes speed frame-rate independent. Mobile and web may drop frames, so keep the catch-up clamp |
| Input | Touch needs a virtual stick with dead zone and the same quantisation; gamepads need the dead zone in the input layer (see `gamedev-controller`) |
| Web | Rapier's compat build embeds the WebAssembly, so it works without extra bundler setup; use the standard build if the bundle size matters |

## Consoles

The reference code contains nothing console-specific, but building, running and certifying on PlayStation, Xbox or Switch needs the platform holder's SDK, a developer agreement, and the engine's console support, none of which this skill can provide or test. Check the platform's technical requirements for frame-rate, input latency and suspend or resume behaviour, and re-run the determinism hash on the console build.

## Version policy

Engine API names in this skill were checked on the versions in the table on the dates in [sources](sources.md). When a project uses a different version, re-check the names that appear in [engines](engines.md) against that version's reference before relying on them.
