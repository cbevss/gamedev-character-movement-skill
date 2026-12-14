# Changelog

## [1.0.0] - 2026-12-14

- Skill covering on-foot movement: acceleration, collide and slide, slopes, steps, jumping, coyote time, input buffering, sprint, crouch, climb, mantle, swim, wall run, platforms, fixed timestep and move packets.
- Engine-neutral C# core with 71 passing checks, including determinism and hostile-packet tests.
- Examples for Unity, Unreal, Godot, three.js with Rapier, and Bevy; the three.js and Bevy examples are tested, the others are not.
- `scripts/movement_tool.py` solves jump numbers for a tick rate and audits source for movement anti-patterns.
- Eight reference files, evals and a source table with verification dates.
