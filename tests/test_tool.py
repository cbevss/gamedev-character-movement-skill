"""Tests for scripts/movement_tool.py. Run: python tests/test_tool.py"""
import contextlib
import io
import json
import pathlib
import sys
import tempfile
import unittest

sys.path.insert(0, str(pathlib.Path(__file__).resolve().parent.parent / "scripts"))
import movement_tool as t  # noqa: E402


def run(argv):
    out, err = io.StringIO(), io.StringIO()
    with contextlib.redirect_stdout(out), contextlib.redirect_stderr(err):
        code = t.main(argv)
    return code, out.getvalue(), err.getvalue()


class Jump(unittest.TestCase):
    def test_values(self):
        r = t.jump(2.2, 0.4, 1 / 60)
        self.assertAlmostEqual(r["analytic"]["gravity"], 27.5, 4)
        self.assertAlmostEqual(r["analytic"]["launch_speed"], 11.0, 4)
        self.assertEqual(r["fixed_step"]["ticks_to_apex"], 24)
        self.assertAlmostEqual(r["fixed_step"]["apex_height"], 2.2, 4)
        self.assertTrue(-5 < r["analytic"]["apex_error_percent"] < -3)

    def test_cut_speed_is_the_simulated_speed(self):
        r = t.jump(2.0, 0.5, 1 / 60, min_height=1.99)
        self.assertLess(r["cut"]["speed_when_reached"], 0.6)
        self.assertGreaterEqual(r["cut"]["height_when_reached"], 1.99)
        v, y = r["cut"]["release_at_launch_speed"], 0.0
        while v > 0:
            v -= r["fixed_step"]["gravity"] / 60
            y += max(v, 0) / 60
        self.assertAlmostEqual(y, 1.99, delta=0.005)
        low = t.jump(2.0, 0.5, 1 / 60, min_height=0.5)["cut"]
        self.assertGreater(low["speed_when_reached"], r["cut"]["speed_when_reached"])

    def test_rejects_bad_input(self):
        for bad in [(0, 0.4, 0.01), (1, -1, 0.01), (1, 0.4, 0), (float("nan"), 1, 0.01), (1, 0.01, 0.01)]:
            with self.assertRaises(ValueError):
                t.jump(*bad)
        self.assertEqual(run(["jump", "--height", "0", "--time", "1"])[0], 2)
        self.assertEqual(run(["jump", "--height", "1", "--time", "1", "--min-height", "2"])[0], 2)

    def test_cli_json(self):
        code, out, _ = run(["jump", "--height", "2.2", "--time", "0.4", "--json"])
        self.assertEqual(code, 0)
        self.assertEqual(json.loads(out)["fixed_step"]["ticks_to_apex"], 24)


class Audit(unittest.TestCase):
    def scan(self, name, text):
        return {f["rule"] for f in t.audit_text(text, name)}

    def test_godot_delta(self):
        self.assertIn("MV001", self.scan("a.gd", "func _physics_process(delta):\n\tvelocity = dir * speed * delta\n\tmove_and_slide()\n"))
        self.assertNotIn("MV001", self.scan("a.gd", "func _physics_process(delta):\n\tvelocity.x = dir * speed\n\tmove_and_slide()\n"))

    def test_movement_in_frame_loop(self):
        self.assertIn("MV003", self.scan("a.gd", "func _process(delta):\n\tmove_and_slide()\n"))
        self.assertNotIn("MV003", self.scan("a.gd", "func _physics_process(delta):\n\tmove_and_slide()\n"))

    def test_input_edge_in_fixed_update(self):
        bad = "void FixedUpdate() {\n  if (Input.GetKeyDown(KeyCode.Space)) jump = true;\n}\n"
        good = "void Update() {\n  if (Input.GetKeyDown(KeyCode.Space)) jump = true;\n}\n"
        self.assertIn("MV002", self.scan("a.cs", bad))
        self.assertNotIn("MV002", self.scan("a.cs", good))

    def test_wall_clock_and_random(self):
        self.assertIn("MV004", self.scan("a.cs", "coyoteUntil = Time.time + 0.1f;\n"))
        self.assertIn("MV005", self.scan("a.gd", "var r = randf()\n"))
        self.assertEqual(self.scan("a.cs", "// Time.time in a comment\n"), set())

    def test_unity_velocity_only_in_cs(self):
        self.assertIn("MV006", self.scan("a.cs", "rb.velocity = v;\n"))
        self.assertNotIn("MV006", self.scan("a.gd", "body.velocity = v\n"))

    def test_bevy_schedule(self):
        self.assertIn("MV007", self.scan("a.rs", "app.add_systems(Update, player_movement);\n"))
        self.assertNotIn("MV007", self.scan("a.rs", "app.add_systems(FixedUpdate, player_movement);\n"))

    def test_directory_scan_skips_and_reports_missing(self):
        with tempfile.TemporaryDirectory() as d:
            root = pathlib.Path(d)
            (root / "node_modules").mkdir()
            (root / "node_modules" / "x.cs").write_text("coyote = Time.time;\n")
            (root / "p.cs").write_text("coyote = Time.time;\n")
            (root / "big.cs").write_text("x" * (t.MAX_BYTES + 1))
            (root / "bin.cs").write_bytes(b"\xff\xfe\x00\x01 Time.time")
            found = t.audit([d])
            self.assertEqual({f["file"].split("/")[-1] for f in found}, {"p.cs", "bin.cs"})
            self.assertTrue(all("node_modules" not in f["file"] for f in found))
            self.assertEqual(run(["audit", d])[0], 1)
            self.assertEqual(run(["audit", str(root / "nope")])[0], 2)


if __name__ == "__main__":
    unittest.main()
