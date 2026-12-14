#!/usr/bin/env python3
"""Movement design and audit helper. Standard library only.

  movement_tool.py jump --height 2.2 --time 0.4 --dt 0.016667 [--min-height 0.6] [--json]
      Gravity and launch speed from designer numbers, for the continuous formula and for the fixed-step
      integrator (v -= g*dt; y += v*dt), with the apex error the continuous numbers would give.

  movement_tool.py audit PATH [PATH...] [--json]
      Scans source files (.cs .gd .cpp .h .rs .ts .js) for movement code that breaks prediction or feel.
      Heuristic line and method-scope rules; every finding names a rule and a fix. Exit 0 clean, 1 findings, 2 usage.
"""
import argparse
import json
import math
import os
import re
import sys

MAX_BYTES = 1_000_000
MAX_FILES = 5000
EXTS = {".cs", ".gd", ".cpp", ".h", ".hpp", ".rs", ".ts", ".js"}
SKIP_DIRS = {".git", "node_modules", "target", "bin", "obj", "Library", "Intermediate", "Binaries", ".godot"}


def jump(height, time, dt, min_height=None):
    if not (math.isfinite(height) and math.isfinite(time) and math.isfinite(dt)) or height <= 0 or time <= 0 or dt <= 0:
        raise ValueError("height, time and dt must be positive finite numbers")
    n = round(time / dt)
    if n < 2:
        raise ValueError("time to apex must span at least two ticks")
    g_a, v_a = 2 * height / time ** 2, 2 * height / time
    g_d = 2 * height / (dt * dt * n * (n - 1))
    v_d = g_d * n * dt
    reached = v_a * n * dt - g_a * dt * dt * n * (n + 1) / 2
    out = {
        "analytic": {"gravity": g_a, "launch_speed": v_a, "apex_height_at_dt": reached, "apex_error_percent": 100 * (reached - height) / height},
        "fixed_step": {"gravity": g_d, "launch_speed": v_d, "ticks_to_apex": n, "apex_time": n * dt, "apex_height": v_d * n * dt - g_d * dt * dt * n * (n + 1) / 2},
    }
    if min_height is not None:
        if not 0 < min_height < height:
            raise ValueError("min height must be between 0 and the full height")
        v, y, k = v_d, 0.0, 0
        while y < min_height and k < n:
            v -= g_d * dt
            y += v * dt
            k += 1
        half = g_d * dt / 2
        out["cut"] = {"release_at_launch_speed": half + math.sqrt(half * half + 2 * g_d * min_height), "tick_reaching_min_height": k, "speed_when_reached": v, "height_when_reached": y,
                      "note": "on release cap the upward speed to g dt/2 + sqrt((g dt/2)^2 + 2 g (min height - height gained))"}
    return out


RULES = [
    ("MV001", re.compile(r"velocity\s*\*=?\s*delta|velocity\s*=\s*[^;\n]*\*\s*delta"), None,
     "Godot move_and_slide already scales velocity by the physics step. Keep velocity in m/s."),
    ("MV002", re.compile(r"\b(GetKeyDown|GetButtonDown|WasPressedThisFrame|is_action_just_pressed|JustPressed)\b"), {"FixedUpdate", "_physics_process_unused"},
     "Edge-triggered input read in a fixed step is lost on frames with no tick. Latch it in the frame loop and consume it in the tick."),
    ("MV003", re.compile(r"\b(Update|_process|Tick)\b.*\b(move_and_slide|MovePosition|\.Move\()|\bmove_and_slide\s*\("), {"_process", "Update"},
     "Movement applied in the frame loop varies with frame rate. Run it in FixedUpdate or _physics_process."),
    ("MV004", re.compile(r"\b(Time\.time|Time\.realtimeSinceStartup|OS\.get_ticks_msec|get_ticks_usec|GetTimeSeconds|performance\.now|Date\.now|Instant::now)\b"), None,
     "Wall-clock timers (coyote, buffer, cooldowns) cannot be replayed. Count fixed ticks in the movement state."),
    ("MV005", re.compile(r"\b(Random\.Range|Random\.value|randf|randi|rand\(\)|Math\.random|thread_rng|random_range)\b"), None,
     "Unseeded randomness inside movement breaks replay. Seed from the tick or keep it out of the step."),
    ("MV006", re.compile(r"\b(rb|rigidbody|body)\.velocity\s*[+-]?=|\.velocity\s*=\s*[^=]"), {"__cs_only__"},
     "Unity 6 renamed Rigidbody.velocity to linearVelocity; check the project's Unity version."),
    ("MV007", re.compile(r"add_systems\(\s*Update\s*,[^;]*(move|movement|jump|character|controller)", re.I), None,
     "Bevy movement in Update runs at frame rate. Use FixedUpdate and interpolate the rendered transform."),
    ("MV008", re.compile(r"\bisGrounded\b[^\n]*(&&|\|\|)?[^\n]*\b(jump|Jump)\b|\bis_on_floor\(\)[^\n]*\bjump", re.I), None,
     "Jump gated directly on the ground flag has no coyote time and no buffering. Gate on timers, see the workflow."),
    ("MV009", re.compile(r"\bTime\.(deltaTime|unscaledDeltaTime)\b|\bget_process_delta_time\b|\bGetWorld\(\)->GetDeltaSeconds\b"), {"net_move"},
     "Predicted or networked movement must use the fixed or quantised step carried in the move, not the frame delta."),
]
METHOD = re.compile(r"(?:void|func|fn|function)\s+(\w+)\s*\(|^\s*(?:public|private|protected)?\s*(?:override\s+)?\w[\w<>\[\]]*\s+(\w+)\s*\([^;]*\)\s*\{?\s*$")


def audit_text(text, name):
    findings, scope = [], ""
    for number, line in enumerate(text.splitlines(), 1):
        if len(line) > 2000:
            continue
        code = line.split("//")[0] if not line.lstrip().startswith("#") else line.split("#")[0]
        m = METHOD.search(code)
        if m:
            scope = m.group(1) or m.group(2) or scope
        for rule, pattern, scopes, message in RULES:
            if not pattern.search(code):
                continue
            if rule == "MV002" and scope != "FixedUpdate":
                continue
            if rule == "MV003" and scope not in ("_process", "Update") and "Update" not in scope:
                continue
            if rule == "MV003" and not re.search(r"move_and_slide|MovePosition|\.Move\(", code):
                continue
            if rule == "MV006" and not name.endswith(".cs"):
                continue
            if rule == "MV009" and not (re.search(r"predict|replay|rollback|savedmove|netmove|ServerMove", text, re.I) and scope in ("FixedUpdate", "Step", "Simulate", "Tick", "PhysWalking", "PhysCustom")):
                continue
            if rule == "MV001" and not name.endswith(".gd") and "move_and_slide" not in text:
                continue
            findings.append({"file": name, "line": number, "rule": rule, "message": message})
    return findings


def collect(paths):
    files = []
    for p in paths:
        if os.path.isfile(p):
            files.append(p)
        elif os.path.isdir(p):
            for root, dirs, names in os.walk(p, followlinks=False):
                dirs[:] = [d for d in dirs if d not in SKIP_DIRS]
                files += [os.path.join(root, n) for n in names if os.path.splitext(n)[1] in EXTS]
        else:
            raise FileNotFoundError(p)
        if len(files) > MAX_FILES:
            break
    return files[:MAX_FILES]


def audit(paths):
    found = []
    for f in collect(paths):
        try:
            if os.path.islink(f) or os.path.getsize(f) > MAX_BYTES:
                continue
            with open(f, "r", encoding="utf-8", errors="replace") as fh:
                found += audit_text(fh.read(), f.replace("\\", "/"))
        except OSError as e:
            print(f"skipped {f}: {e}", file=sys.stderr)
    return found


def main(argv=None):
    ap = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    sub = ap.add_subparsers(dest="cmd", required=True)
    j = sub.add_parser("jump", help="gravity and launch speed from height and time")
    j.add_argument("--height", type=float, required=True)
    j.add_argument("--time", type=float, required=True)
    j.add_argument("--dt", type=float, default=1 / 60)
    j.add_argument("--min-height", type=float)
    j.add_argument("--json", action="store_true")
    a = sub.add_parser("audit", help="scan source for movement anti-patterns")
    a.add_argument("paths", nargs="+")
    a.add_argument("--json", action="store_true")
    try:
        args = ap.parse_args(argv)
    except SystemExit as e:
        return 2 if e.code else 0
    try:
        if args.cmd == "jump":
            r = jump(args.height, args.time, args.dt, args.min_height)
            if args.json:
                print(json.dumps(r, indent=2))
            else:
                an, fs = r["analytic"], r["fixed_step"]
                print(f"analytic:   g={an['gravity']:.4f} v0={an['launch_speed']:.4f}; at dt the apex is {an['apex_height_at_dt']:.4f} ({an['apex_error_percent']:+.2f}%)")
                print(f"fixed step: g={fs['gravity']:.4f} v0={fs['launch_speed']:.4f}; apex on tick {fs['ticks_to_apex']} ({fs['apex_time']:.4f} s) at {fs['apex_height']:.4f}")
                if "cut" in r:
                    print(f"cut: a tap caps the upward speed to {r['cut']['release_at_launch_speed']:.4f} at launch")
                    print(f"cut: min height reached on tick {r['cut']['tick_reaching_min_height']} at {r['cut']['height_when_reached']:.4f}, upward speed {r['cut']['speed_when_reached']:.4f}")
            return 0
        found = audit(args.paths)
        if args.json:
            print(json.dumps(found, indent=2))
        else:
            for f in found:
                print(f"{f['file']}:{f['line']}: {f['rule']} {f['message']}")
            print(f"{len(found)} finding(s)")
        return 1 if found else 0
    except (ValueError, FileNotFoundError) as e:
        print(f"error: {e}", file=sys.stderr)
        return 2


if __name__ == "__main__":
    sys.exit(main())
