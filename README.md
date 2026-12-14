# Character movement skill for Claude Code

A Claude Code skill for building on-foot character movement that feels responsive and stays correct. It covers the physics-facing work (collide and slide, slopes, stairs) and the feel work (jump design, coyote time, buffering), with a tested engine-neutral core.

It targets Unity, Unreal, Godot, three.js with Rapier, and Bevy, and says plainly which parts were run and which were only documented.

## What it covers

- Acceleration, deceleration and momentum
- Collision: collide and slide, depenetration, skin width, ground snap
- Slopes, stairs and step handling
- Jumping designed from height and time to apex, variable height, coyote time, input buffering
- Sprint, crouch with a ceiling check, climb, mantle, swim, wall run
- Movement state machines and moving platforms
- Fixed timestep, determinism, and what a networked move packet contains

## Supported engines and platforms

| Target | Status |
|---|---|
| Engine-neutral C# core (.NET 8) | Tested |
| three.js 0.187 with Rapier 0.12 | Tested |
| Bevy 0.20.1 | Tested |
| Godot 4.8 CharacterBody3D | Documented, not tested |
| Unity 6000.3 | Documented, not tested |
| Unreal 5.9 Character Movement Component | Documented, not tested |
| Unreal Mover (Experimental in 5.9) | Conceptual |
| Consoles | Needs extra SDK |

## Install

You need [Claude Code](https://code.claude.com/docs/en/setup) and Git. Clone the repository, read the script if you like, then run it. It copies files from your clone and downloads nothing.

Windows PowerShell:

```powershell
git clone https://github.com/cbevss/gamedev-character-movement-skill.git
cd gamedev-character-movement-skill
.\install.ps1
```

macOS, Linux or Git Bash:

```bash
git clone https://github.com/cbevss/gamedev-character-movement-skill.git
cd gamedev-character-movement-skill
bash install.sh
```

That installs for every project, into `~/.claude/skills/gamedev-character-movement` (on Windows `%USERPROFILE%\.claude\skills\gamedev-character-movement`), or under `CLAUDE_CONFIG_DIR` if you set it. To install into one project instead, use `.\install.ps1 -Project C:\path\to\game` or `bash install.sh --project /path/to/game`.

Only `SKILL.md`, `LICENSE`, `references/`, `examples/` and `scripts/` are installed. If your PowerShell execution policy blocks local scripts, leave the policy alone: run `install.sh` from Git Bash, or copy those items into the skill folder yourself.

## Update

```bash
git pull
bash install.sh
```

On Windows run `.\install.ps1` after pulling. The installer records the version and a hash of every file it writes. It stops and lists the differences if you have edited the installed copy, if a newer version is installed, or if the folder came from somewhere else. `--force` (`-Force`) backs the old copy up to `~/.claude/skill-backups/` before replacing it. `--status` (`-Status`) shows the installed version and your local changes. `--dry-run` (`-DryRun`) changes nothing.

## Uninstall

```bash
bash install.sh --uninstall
```

On Windows run `.\install.ps1 -Uninstall`. A copy you have edited is kept unless you add `--force`, and then it is backed up.

## Use

Run it by hand with an argument, for example `/gamedev-character-movement fix the stair jitter in my Unity controller`.

Claude also loads it automatically when a request is about character controllers, jumping, ground detection, slopes, stairs, or movement feel.

Example prompts:

- "My Godot character moves slower than expected after I added delta to velocity."
- "Design a jump of 1.2 m with 0.4 s to the apex at 60 Hz and add coyote time."
- "My Unity capsule jitters against walls and sticks on stair edges."
- "Add a crouch with a ceiling check and a mantle to a Bevy character."
- "What does a move packet need for client prediction, and what must the server check?"
- "Should I use Unreal's Mover or the Character Movement Component for a new project?"

## Examples

The [examples](examples/README.md) folder has the engine-neutral C# core and one integration for each engine. `python scripts/movement_tool.py jump --height 2.2 --time 0.4` prints gravity and launch speed for the chosen tick rate, and `python scripts/movement_tool.py audit <folder>` scans a project for movement anti-patterns.

## Testing and validation

[![Validate](https://github.com/cbevss/gamedev-character-movement-skill/actions/workflows/validate.yml/badge.svg)](https://github.com/cbevss/gamedev-character-movement-skill/actions/workflows/validate.yml)

The workflow runs the static checks, the code checks below, and the installer tests on Linux, macOS and Windows.

| Check | Runs in CI |
| --- | --- |
| install test dependencies | Yes |
| type-check the three.js and Rapier example | Yes |
| three.js and Rapier behaviour tests | Yes |
| movement tool tests | Yes |
| movement tool help and exit codes | Yes |
| MoveKit core tests (.NET 8) | Yes |
| godot character motor syntax | No: gdparse is a Python tool that may not be installed |
| bevy movement tests | No: needs a Rust toolchain and a first-time crate download |

Run them yourself with `python tests/validate.py` (needs PyYAML) and `python tests/run.py`.

### Evaluation results

Each task was answered once by a fresh Claude Sonnet agent with the skill and once without it; a separate Claude Sonnet agent graded both answers against the rubric without knowing which was which. Activation was tested by asking an agent to pick from the descriptions of all 30 skills in this family. These are single runs, made inside a Claude Code session rather than with `claude plugin eval`. This is the second round. In the first the skill did not help: 23 of 32 items with it, 23 without. The gaps that round exposed were fixed, then the same tasks were answered again with the skill and both answers graded again, so this result may flatter the skill on these particular tasks. Small corrections followed this round too.

- **Activation:** the expected choice on 12 of 12 prompts, when choosing among all 30 skills in this series.
- **Graded tasks:** rubric items met, by an answer written without the skill and one written with it.

| Task | Without | With |
| --- | --- | --- |
| slide-stairs-jitter | 6 of 8 | 7 of 8 |
| jump-from-height-and-time | 7 of 8 | 8 of 8 |
| networked-movement-premise | 6 of 8 | 8 of 8 |
| moving-platform-slope-swim | 3 of 8 | 5 of 8 |

That is one run per task and arm, so small differences are noise. Prompts, rubrics and per-item grades are in [evals/](evals/).

## Known limitations

- The Unity, Unreal and Godot code was not run in an editor; Godot is syntax-checked only.
- The Unreal example was checked against the 5.9 API reference but not compiled; `AllocateNewMove` had no reference page to check.
- Mover is documented as Experimental in 5.9; no Mover code is provided.
- The collision world in the tests is a triangle soup, not an engine physics scene.
- Floating-point results can differ across CPU architectures; the determinism test shows whether a given build agrees.
- Full netcode (replication, rollback, lag compensation) is out of scope.

## Related skills

- `gamedev-multiplayer-sync` (not published yet)
- `gamedev-authoritative-server` (not published yet)
- [gamedev-camera](https://github.com/cbevss/gamedev-camera-skill)
- `gamedev-vehicle-physics` (not published yet)
- `gamedev-controller` (not published yet)
- `gamedev-replay` (not published yet)

## Contributing

Corrections backed by primary documentation are welcome. See [CONTRIBUTING.md](CONTRIBUTING.md), and [SECURITY.md](SECURITY.md) for private reports.

## License

[MIT](LICENSE). The explanations and code are original. The sources in [references/sources.md](references/sources.md) remain under their owners' terms.
