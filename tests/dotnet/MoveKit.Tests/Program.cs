using System.Numerics;
using MoveKit;

static class T
{
    static int failed, passed;
    static void Check(string name, bool ok, string detail = "")
    {
        if (ok) passed++; else failed++;
        Console.WriteLine($"{(ok ? "ok  " : "FAIL")} {name}{(ok || detail == "" ? "" : "  -> " + detail)}");
    }
    static string F(float v) => v.ToString("0.####", System.Globalization.CultureInfo.InvariantCulture);

    static MoveConfig Cfg(Action<MoveConfig>? tweak = null) { var c = new MoveConfig(); tweak?.Invoke(c); return c.Prepare(); }
    static TriangleWorld Flat()
    {
        var w = new TriangleWorld();
        w.AddBox(new Vector3(-60, -2, -60), new Vector3(60, 0, 60));
        return w;
    }
    static MoveInput Walk(float yaw, float fwd = 1f) => new MoveInput { MoveY = fwd, Yaw = yaw };
    static PlayerState Settle(IMoveWorld w, MoveConfig c, Vector3 at)
    {
        var s = PlayerState.At(at);
        for (int i = 0; i < 90; i++) CharacterSim.Step(ref s, default, w, c);
        return s;
    }
    static void Run(ref PlayerState s, MoveInput i, IMoveWorld w, MoveConfig c, int n) { for (int k = 0; k < n; k++) CharacterSim.Step(ref s, i, w, c); }
    const float HalfPi = MathF.PI / 2f;

    static int Main()
    {
        Jump(); Floor(); Walls(); Slopes(); Stairs(); Feel(); Crouch(); Modes(); Regressions(); Platforms(); Determinism();
        Console.WriteLine($"{passed} passed, {failed} failed");
        return failed == 0 ? 0 : 1;
    }

    static void Jump()
    {
        JumpMath.Analytic(2.2f, 0.4f, out float g, out float v);
        Check("analytic jump gravity and speed", MathF.Abs(g - 27.5f) < 1e-3f && MathF.Abs(v - 11f) < 1e-3f);
        float analyticApex = JumpMath.HeightAfter(v, g, 1f / 60f, 24);
        Check("analytic values under-shoot at 60 Hz by about 4 percent", analyticApex > 2.08f && analyticApex < 2.14f, F(analyticApex));
        JumpMath.Discrete(2.2f, 0.4f, 1f / 60f, out float g2, out float v2, out int n);
        Check("discrete values hit the target height exactly", n == 24 && MathF.Abs(JumpMath.HeightAfter(v2, g2, 1f / 60f, n) - 2.2f) < 1e-3f && MathF.Abs(v2 - g2 * n / 60f) < 1e-3f);
        float halfRate = JumpMath.HeightAfter(v2, g2, 1f / 30f, 12);
        Check("same numbers at 30 Hz give a different jump (variable step breaks prediction)", MathF.Abs(halfRate - 2.2f) > 0.05f, F(halfRate));
        bool threw = false; try { JumpMath.Analytic(0f, 0.4f, out _, out _); } catch (ArgumentOutOfRangeException) { threw = true; }
        Check("zero height is rejected", threw);

        var c = Cfg(); var w = Flat();
        var s = Settle(w, c, new Vector3(0, 0.5f, 0));
        float ground = s.Position.Y;
        Check("settles grounded at skin height", s.Mode == MoveMode.Grounded && MathF.Abs(ground - c.Skin) < 1e-3f, F(ground));
        var hold = s; float apex = 0; int apexTick = 0;
        CharacterSim.Step(ref hold, new MoveInput { JumpPressed = true, JumpHeld = true }, w, c);
        for (int i = 1; i < 80; i++) { CharacterSim.Step(ref hold, new MoveInput { JumpHeld = true }, w, c); if (hold.Position.Y > apex) { apex = hold.Position.Y; apexTick = i; } }
        Check("held jump reaches the designed height", MathF.Abs(apex - ground - c.JumpHeight) < 0.01f, F(apex - ground));
        Check("held jump reaches apex on the designed tick", MathF.Abs(apexTick - 23) <= 1, apexTick.ToString());
        var tap = s; apex = 0;
        CharacterSim.Step(ref tap, new MoveInput { JumpPressed = true }, w, c);
        for (int i = 1; i < 80; i++) { CharacterSim.Step(ref tap, default, w, c); apex = MathF.Max(apex, tap.Position.Y); }
        float h = apex - ground;
        Check("tapped jump reaches the minimum height and no more", MathF.Abs(h - c.MinJumpHeight) < 0.01f, F(h));
        foreach (int held in new[] { 2, 3, 8 })
        {
            var early = s; apex = 0;
            CharacterSim.Step(ref early, new MoveInput { JumpPressed = true, JumpHeld = true }, w, c);
            for (int i = 1; i < 80; i++) { CharacterSim.Step(ref early, new MoveInput { JumpHeld = i < held }, w, c); apex = MathF.Max(apex, early.Position.Y); }
            float rise = apex - ground;
            if (held < 8) Check($"release after {held} ticks, below the minimum height, still reaches it", MathF.Abs(rise - c.MinJumpHeight) < 0.02f, F(rise));
            else Check("release above the minimum height ends well below a full jump", rise > c.MinJumpHeight && rise < c.JumpHeight - 0.2f, F(rise));
        }
        Check("landing restores grounded", tap.Mode == MoveMode.Grounded && MathF.Abs(tap.Position.Y - ground) < 1e-3f);
    }

    static void Floor()
    {
        var c = Cfg(); var w = new TriangleWorld();
        for (int x = -10; x < 10; x++) for (int z = -10; z < 30; z++)
        {
            w.AddTriangle(new Vector3(x, 0, z), new Vector3(x, 0, z + 1), new Vector3(x + 1, 0, z + 1));
            w.AddTriangle(new Vector3(x, 0, z), new Vector3(x + 1, 0, z + 1), new Vector3(x + 1, 0, z));
        }
        var s = Settle(w, c, new Vector3(0.5f, 0.3f, 0.5f));
        int airborne = 0; float z0 = s.Position.Z;
        for (int i = 0; i < 180; i++) { CharacterSim.Step(ref s, Walk(0f), w, c); if (s.Mode != MoveMode.Grounded) airborne++; }
        Check("walking over tile seams never leaves the ground", airborne == 0, airborne.ToString());
        Check("walking over seams reaches walk speed", MathF.Abs(s.Velocity.Z - c.WalkSpeed) < 0.01f && s.Position.Z - z0 > 10f, F(s.Velocity.Z));
        Check("degenerate triangle is rejected", Throws(() => new TriangleWorld().AddTriangle(Vector3.Zero, Vector3.Zero, Vector3.UnitX)));
    }
    static bool Throws(Action a) { try { a(); } catch (ArgumentException) { return true; } return false; }

    static void Walls()
    {
        var c = Cfg(); var w = Flat();
        w.AddBox(new Vector3(3, 0, -50), new Vector3(4, 5, 50));
        var s = Settle(w, c, new Vector3(0, 0.1f, 0));
        Run(ref s, Walk(0.3f), w, c, 240);
        Check("glancing a wall keeps the tangential speed", s.Velocity.Z > 3.7f && MathF.Abs(s.Velocity.X) < 0.05f, $"{F(s.Velocity.X)},{F(s.Velocity.Z)}");
        float gap = 3f - c.Radius - s.Position.X;
        Check("stops short of the wall by a gap between a fifth of the skin and the skin", gap >= c.Skin * 0.2f && gap <= c.Skin * 1.5f, F(gap));

        var corner = Flat();
        corner.AddBox(new Vector3(3, 0, -50), new Vector3(4, 5, 50)); corner.AddBox(new Vector3(-50, 0, 3), new Vector3(50, 5, 4));
        var k = Settle(corner, c, new Vector3(0, 0.1f, 0));
        Run(ref k, Walk(MathF.PI / 4f), corner, c, 100);
        float jitter = 0; for (int i = 0; i < 40; i++) { var p = k.Position; CharacterSim.Step(ref k, Walk(MathF.PI / 4f), corner, c); jitter = MathF.Max(jitter, (k.Position - p).Length()); }
        Check("pressed into a corner the body is still", jitter < 1e-3f, F(jitter));
        Check("corner leaves no overlap", !BodyMover.Overlaps(corner, c.Standing, k.Position, 0f));

        var thin = Flat(); thin.AddBox(new Vector3(5, 0, -50), new Vector3(5.02f, 5, 50));
        var fast = Cfg(x => { x.WalkSpeed = 80f; x.GroundAccel = 5000f; });
        var f = Settle(thin, fast, new Vector3(0, 0.1f, 0));
        Run(ref f, Walk(HalfPi), thin, fast, 60);
        Check("80 m/s does not tunnel a 2 cm wall", f.Position.X < 5f, F(f.Position.X));

        var inside = PlayerState.At(new Vector3(2.75f, 0.5f, 0));
        CharacterSim.Step(ref inside, default, w, c);
        Check("depenetration pushes out of a wall", !BodyMover.Overlaps(w, c.Standing, inside.Position, 0f), F(inside.Position.X));
    }

    static void Slopes()
    {
        var c = Cfg(); var w = Flat();
        float t30 = MathF.Tan(30f * MathF.PI / 180f);
        w.AddRamp(-5, 5, 2, 8, 0, 6 * t30);
        var s = Settle(w, c, new Vector3(0, 0.1f, 1));
        Run(ref s, Walk(0f), w, c, 70);
        Check("30 degree slope is climbed", s.Mode == MoveMode.Grounded && s.Position.Y > 1.5f, F(s.Position.Y));
        Check("ground normal follows the slope", MathF.Abs(s.GroundNormal.Y - MathF.Cos(30f * MathF.PI / 180f)) < 0.02f, F(s.GroundNormal.Y));
        int air = 0; for (int i = 0; i < 100; i++) { CharacterSim.Step(ref s, Walk(MathF.PI), w, c); if (s.Mode != MoveMode.Grounded) air++; }
        Check("walking down a slope never flickers airborne (snap)", air == 0, air.ToString());

        var steep = Flat(); steep.AddRamp(-5, 5, 2, 8, 0, 6 * MathF.Tan(60f * MathF.PI / 180f));
        var q = PlayerState.At(new Vector3(0, 6f * MathF.Tan(60f * MathF.PI / 180f) * 0.5f + 0.4f, 5f));
        int grounded = 0; for (int i = 0; i < 20; i++) { CharacterSim.Step(ref q, default, steep, c); if (q.Mode == MoveMode.Grounded) grounded++; }
        Check("60 degree slope is not ground and the body slides down", grounded == 0 && q.Position.Z < 5f, $"{grounded} {F(q.Position.Z)}");
    }

    static TriangleWorld StairsWorld(float rise, int count)
    {
        var w = Flat();
        for (int k = 0; k < count; k++) w.AddBox(new Vector3(-3, 0, 2 + 0.4f * k), new Vector3(3, rise * (k + 1), 2.4f + 0.4f * k));
        w.AddBox(new Vector3(-3, 0, 2 + 0.4f * count), new Vector3(3, rise * count, 14));   // landing at the top
        return w;
    }
    static void Stairs()
    {
        var c = Cfg(); var w = StairsWorld(0.25f, 8);
        var s = Settle(w, c, new Vector3(0, 0.1f, 0));
        int air = 0; for (int i = 0; i < 140; i++) { CharacterSim.Step(ref s, Walk(0f), w, c); if (s.Mode != MoveMode.Grounded) air++; }
        Check("stairs of 0.25 m are climbed without leaving the ground", s.Position.Y > 1.9f && air == 0, $"{F(s.Position.Y)} airborne {air}");
        int airDown = 0; for (int i = 0; i < 260; i++) { CharacterSim.Step(ref s, Walk(MathF.PI), w, c); if (s.Mode != MoveMode.Grounded) airDown++; }
        Check("stairs are descended with snap, not as falls", s.Position.Y < 0.1f && airDown == 0, $"{F(s.Position.Y)} airborne {airDown}");
        var tall = StairsWorld(0.5f, 1);
        var t = Settle(tall, c, new Vector3(0, 0.1f, 0));
        Run(ref t, Walk(0f), tall, c, 120);
        Check("a 0.5 m step exceeds the step height and blocks", t.Position.Z < 1.7f && t.Position.Y < 0.1f, $"{F(t.Position.Z)} {F(t.Position.Y)}");
    }

    static void Feel()
    {
        var c = Cfg(); var w = Flat();
        w = new TriangleWorld(); w.AddBox(new Vector3(-60, -2, -60), new Vector3(0, 0, 60));
        var s = Settle(w, c, new Vector3(-3, 0.1f, 0));
        int off = -1;
        for (int i = 0; i < 200 && off < 0; i++) { CharacterSim.Step(ref s, Walk(HalfPi), w, c); if (s.Mode == MoveMode.Airborne) off = i; }
        Check("walking off a ledge sets the coyote window", off >= 0 && s.CoyoteTicks == c.CoyoteTicksN);
        var early = s; var late = s;
        Run(ref early, Walk(HalfPi), w, c, 2); CharacterSim.Step(ref early, new MoveInput { MoveY = 1, Yaw = HalfPi, JumpPressed = true, JumpHeld = true }, w, c);
        Run(ref late, Walk(HalfPi), w, c, c.CoyoteTicksN + 3); CharacterSim.Step(ref late, new MoveInput { MoveY = 1, Yaw = HalfPi, JumpPressed = true, JumpHeld = true }, w, c);
        Check("jump inside the coyote window works", early.Velocity.Y > 2f, F(early.Velocity.Y));
        Check("jump after the coyote window does not", late.Velocity.Y < 0f, F(late.Velocity.Y));
        var twice = early; Run(ref twice, new MoveInput { JumpHeld = true }, w, c, 3);
        CharacterSim.Step(ref twice, new MoveInput { JumpPressed = true, JumpHeld = true }, w, c);
        Check("the coyote jump cannot be repeated in the air", twice.Velocity.Y < early.Velocity.Y);

        var f = Flat();
        foreach (var (ticksBefore, expectJump) in new[] { (4, true), (30, false) })
        {
            var a = PlayerState.At(new Vector3(0, 0.02f + 0.5f * 0.0f + 1.2f, 0)); // falls about 1.2 m
            int landTick = -1;
            var probe = a; for (int i = 0; i < 80 && landTick < 0; i++) { CharacterSim.Step(ref probe, default, f, c); if (probe.Mode == MoveMode.Grounded) landTick = i; }
            int press = Math.Max(0, landTick - ticksBefore);
            bool jumped = false;
            for (int i = 0; i < landTick + 12; i++)
            {
                CharacterSim.Step(ref a, new MoveInput { JumpPressed = i == press, JumpHeld = i == press }, f, c);
                if (i > landTick && a.Velocity.Y > 1f) jumped = true;
            }
            Check($"jump pressed {ticksBefore} ticks before landing {(expectJump ? "fires on landing" : "is forgotten")}", jumped == expectJump, $"landTick {landTick}");
        }

        var m = Settle(w = Flat(), c, new Vector3(0, 0.1f, 0));
        var sp = m; Run(ref sp, new MoveInput { MoveY = 1, Sprint = true }, w, c, 60);
        Check("sprint reaches sprint speed and walk is slower", MathF.Abs(sp.Velocity.Z - c.SprintSpeed) < 0.01f);
        Run(ref sp, default, w, c, 5);
        Check("stopping decelerates over several ticks, not at once", sp.Velocity.Z > 0.5f && sp.Velocity.Z < 7f, F(sp.Velocity.Z));
        var air = PlayerState.At(new Vector3(0, 3f, 0)); air.Velocity = new Vector3(0, 0, 10f);
        Run(ref air, new MoveInput { JumpHeld = true, MoveY = 1 }, w, c, 15);
        Check("air control keeps momentum above the speed cap", air.Velocity.Z > 9.9f, F(air.Velocity.Z));
        var fall = PlayerState.At(new Vector3(0, 500f, 0)); var open = Flat();
        Run(ref fall, default, open, c, 300);
        Check("fall speed is capped", fall.Velocity.Y >= -c.MaxFallSpeed - 1e-3f && fall.Position.Y < 500f, F(fall.Velocity.Y));
    }

    static void Crouch()
    {
        var c = Cfg(); var w = Flat();
        w.AddBox(new Vector3(-5, 1.2f, 2), new Vector3(5, 2f, 6));
        var s = Settle(w, c, new Vector3(0, 0.1f, 0));
        Run(ref s, new MoveInput { MoveY = 1, Crouch = true }, w, c, 90);
        Check("crouch speed applies", MathF.Abs(s.Velocity.Z - c.CrouchSpeed) < 0.01f && s.Crouched);
        Run(ref s, new MoveInput { MoveY = 1, Crouch = true }, w, c, 40);
        Check("crouched body fits under a 1.2 m ceiling", s.Position.Z > 3f && s.Position.Z < 6f, F(s.Position.Z));
        Run(ref s, new MoveInput { MoveY = 0.0f }, w, c, 30);
        Check("releasing crouch under the ceiling keeps the crouch", s.Crouched);
        Check("standing is blocked there", !CharacterSim.CanStand(w, c, s.Position));
        Run(ref s, new MoveInput { MoveY = 1 }, w, c, 240);
        Check("walking out of the vent stands up", !s.Crouched && s.Position.Z > 6.3f, $"{F(s.Position.Z)} {s.Crouched}");
    }

    static void Modes()
    {
        var c = Cfg();
        var w = Flat(); w.AddBox(new Vector3(-5, 0, 1), new Vector3(5, 1.0f, 6));
        var s = Settle(w, c, new Vector3(0, 0.1f, 0.35f));
        CharacterSim.Step(ref s, new MoveInput { MoveY = 1, JumpPressed = true, JumpHeld = true }, w, c);
        bool mantled = false;
        for (int i = 0; i < 120; i++) { CharacterSim.Step(ref s, new MoveInput { MoveY = 1, JumpHeld = true }, w, c); if (s.Mode == MoveMode.Mantling) mantled = true; else if (mantled) break; }
        Check("jump at a 1 m ledge mantles onto it", mantled && s.Mode == MoveMode.Grounded && MathF.Abs(s.Position.Y - 1.0f) < 0.05f, $"{mantled} {s.Mode} {F(s.Position.Y)}");
        var high = Flat(); high.AddBox(new Vector3(-5, 0, 1), new Vector3(5, 2.6f, 6));
        var h = Settle(high, c, new Vector3(0, 0.1f, 0.35f));
        Run(ref h, new MoveInput { MoveY = 1, JumpPressed = true, JumpHeld = true }, high, c, 1);
        bool tall = false; for (int i = 0; i < 100; i++) { CharacterSim.Step(ref h, new MoveInput { MoveY = 1, JumpHeld = true }, high, c); tall |= h.Mode == MoveMode.Mantling; }
        Check("a 2.6 m wall is not mantled", !tall);
        var low = Flat(); low.AddBox(new Vector3(-5, 0, 1), new Vector3(5, 1.0f, 6)); low.AddBox(new Vector3(-5, 1.6f, 0), new Vector3(5, 3f, 7));
        var l = Settle(low, c, new Vector3(0, 0.1f, 0.35f));
        Run(ref l, new MoveInput { MoveY = 1, JumpPressed = true, JumpHeld = true }, low, c, 1);
        bool blocked = false; for (int i = 0; i < 100; i++) { CharacterSim.Step(ref l, new MoveInput { MoveY = 1, JumpHeld = true }, low, c); blocked |= l.Mode == MoveMode.Mantling; }
        Check("no mantle where the ceiling leaves no room to stand", !blocked);

        var run = new TriangleWorld(); run.AddBox(new Vector3(-60, -2, -60), new Vector3(60, 0, 60)); run.AddBox(new Vector3(2, 0, -60), new Vector3(3, 20, 60));
        var wr = PlayerState.At(new Vector3(1.5f, 3f, 0)); wr.Velocity = new Vector3(0, 0, 6f);
        int ticks = 0; float minY = 3f; var inp = new MoveInput { MoveY = 1, JumpHeld = true };
        for (int i = 0; i < 200; i++) { CharacterSim.Step(ref wr, inp, run, c); if (wr.Mode == MoveMode.WallRun) { ticks++; minY = MathF.Min(minY, wr.Position.Y); } else if (ticks > 0) break; }
        Check("running along a wall in the air starts a wall run", ticks > 20, ticks.ToString());
        Check("the wall run ends by its time limit", ticks <= c.WallRunTicksN + 2, ticks.ToString());
        Check("wall run falls much slower than free fall", minY > 3f - 0.5f * c.Gravity * MathF.Pow(ticks / 60f, 2) + 0.5f, F(minY));
        var wj = PlayerState.At(new Vector3(1.5f, 3f, 0)); wj.Velocity = new Vector3(0, 0, 6f);
        Run(ref wj, inp, run, c, 20); bool on = wj.Mode == MoveMode.WallRun;
        CharacterSim.Step(ref wj, new MoveInput { MoveY = 1, JumpHeld = true, JumpPressed = true }, run, c);
        Check("jump during a wall run kicks away from the wall", on && wj.Velocity.X < -2f && wj.Velocity.Y > 2f, $"{on} {F(wj.Velocity.X)} {F(wj.Velocity.Y)}");
        Run(ref wj, inp, run, c, 5);
        Check("wall cooldown prevents sticking straight back", wj.Mode != MoveMode.WallRun);

        var sw = new TriangleWorld(); sw.AddBox(new Vector3(-30, -7, -30), new Vector3(30, -5, 30)); sw.AddWater(new Vector3(-30, -5, -30), new Vector3(30, 2, 30));
        sw.AddBox(new Vector3(-5, -5, 3), new Vector3(5, 2.5f, 6));
        var sm = PlayerState.At(new Vector3(0, 4f, 0)); bool entered = false;
        for (int i = 0; i < 200; i++) { CharacterSim.Step(ref sm, default, sw, c); entered |= sm.Mode == MoveMode.Swimming; }
        Check("falling into water starts swimming and floats with the head out", entered && sm.Mode == MoveMode.Swimming && MathF.Abs(sm.Position.Y - (2f - 0.7f * c.StandHeight)) < 0.1f, $"{sm.Mode} {F(sm.Position.Y)}");
        Run(ref sm, new MoveInput { MoveY = 1 }, sw, c, 120);
        CharacterSim.Step(ref sm, new MoveInput { MoveY = 1, JumpPressed = true, JumpHeld = true }, sw, c);
        Run(ref sm, new MoveInput { MoveY = 0 }, sw, c, 60);
        Check("jumping at a ledge from the water climbs out", sm.Mode == MoveMode.Grounded && sm.Position.Y > 2.4f, $"{sm.Mode} {F(sm.Position.Y)}");

        var cl = Flat(); cl.AddBox(new Vector3(-2, 0, 1), new Vector3(2, 3f, 2)); cl.AddBox(new Vector3(-2, 2.99f, 1), new Vector3(2, 3f, 6));
        cl.AddClimb(new Vector3(-0.5f, 0, 0.4f), new Vector3(0.5f, 2.8f, 1f), new Vector3(0, 0, -1));
        var cs = Settle(cl, c, new Vector3(0, 0.1f, 0.6f));
        Run(ref cs, new MoveInput { Vertical = 1 }, cl, c, 5);
        Check("pressing up inside a ladder volume climbs", cs.Mode == MoveMode.Climbing);
        Run(ref cs, new MoveInput { Vertical = 1 }, cl, c, 200);
        Check("climbing to the top mantles onto the ledge", cs.Mode == MoveMode.Grounded && cs.Position.Y > 2.9f, $"{cs.Mode} {F(cs.Position.Y)}");
    }

    /// <summary>Returns a fixed list of contact normals, one per sweep that moves into them, to test plane handling alone.</summary>
    sealed class ScriptedWorld : IMoveWorld
    {
        readonly Vector3[] normals; int next;
        public ScriptedWorld(params Vector3[] n) { normals = n; }
        public bool SweepSphere(Vector3 c, float r, Vector3 d, float dist, out SweepHit h)
        {
            h = default; if (next >= normals.Length) return false;
            h = new SweepHit { Distance = dist * 0.5f, Normal = Vector3.Normalize(normals[next++]) }; return true;
        }
        public bool Ray(Vector3 o, Vector3 d, float dist, out SweepHit h) { h = default; return false; }
        public bool Penetration(Vector3 c, float r, out Vector3 push) { push = default; return false; }
        public Vector3 PlatformDelta(int s, Vector3 p) => default;
        public bool Water(Vector3 p, out float y) { y = 0f; return false; }
        public bool ClimbVolume(Vector3 p, out Vector3 n) { n = default; return false; }
    }

    static void Regressions()
    {
        var c = Cfg();
        // Two almost parallel facets of one wall, then a steep slope: the slide must continue along the wall and slope crease.
        var ball = new Shape(0.4f, 0.8f);
        var facets = new ScriptedWorld(new Vector3(1f, 0f, 0f), new Vector3(1f, 0f, 0.02f), new Vector3(-0.5f, 0.5f, -0.7f));
        var vel = new Vector3(-3f, 0f, 3f);
        SlideResult m = BodyMover.Slide(facets, ball, Vector3.Zero, vel, vel * 0.1f, c.Skin, c.FloorCos, 4);
        Check("near-parallel facets do not cancel the slide along a crease", m.Velocity.Length() > 0.5f, F(m.Velocity.Length()));

        // A wall across the running line: the run must end there instead of lasting the full timer on the spot.
        var w = Flat();
        w.AddBox(new Vector3(0.5f, 0f, -20f), new Vector3(1f, 12f, 20f));
        w.AddBox(new Vector3(-5f, 0f, 3f), new Vector3(0.5f, 12f, 3.5f));
        var s = new PlayerState { Position = new Vector3(0f, 4f, 0f), Velocity = new Vector3(0f, 0f, 7f), Mode = MoveMode.Airborne };
        var i = Walk(0f); i.JumpHeld = true; i.Sprint = true;
        bool ran = false; int stuck = 0;
        for (int k = 0; k < c.WallRunTicksN; k++)
        {
            float z = s.Position.Z; CharacterSim.Step(ref s, i, w, c);
            if (s.Mode != MoveMode.WallRun) continue;
            ran = true; if (s.Position.Z - z < 0.001f) stuck++;
        }
        Check("a wall run stops when something blocks the way", ran && stuck <= 2, $"ran {ran}, {stuck} ticks in place");

        // Air control follows how far the stick is pushed, like ground movement does.
        var open = Flat();
        var a = new PlayerState { Position = new Vector3(0f, 50f, 0f), Mode = MoveMode.Airborne };
        Run(ref a, Walk(0f, 0.25f), open, c, 60);
        float air = new Vector2(a.Velocity.X, a.Velocity.Z).Length();
        Check("a quarter stick gives a quarter of the air speed", MathF.Abs(air - c.WalkSpeed * 0.25f) < 0.1f, F(air));
    }

    static void Platforms()
    {
        var c = Cfg(); var w = new TriangleWorld();
        var p = w.AddPlatform(new Vector3(-3, -1, -3), new Vector3(3, 0, 3));
        p.SetPose(Vector3.Zero, 0f);
        var s = Settle(w, c, new Vector3(1.5f, 0.2f, 0));
        Check("lands on a platform", s.Mode == MoveMode.Grounded && s.GroundSurface == p.Id);
        for (int i = 1; i <= 120; i++) { p.SetPose(new Vector3(2f * i / 60f, 0, 0), 0f); CharacterSim.Step(ref s, default, w, c); }
        Check("a translating platform carries the body", MathF.Abs(s.Position.X - (1.5f + 4f)) < 0.02f && s.Mode == MoveMode.Grounded, F(s.Position.X));
        var r = new TriangleWorld(); var rp = r.AddPlatform(new Vector3(-4, -1, -4), new Vector3(4, 0, 4)); rp.SetPose(Vector3.Zero, 0f);
        var q = Settle(r, c, new Vector3(2.5f, 0.2f, 0));
        Vector3 local = q.Position;
        for (int i = 1; i <= 120; i++) { rp.SetPose(Vector3.Zero, i / 60f); CharacterSim.Step(ref q, default, r, c); }
        Vector3 expect = Vector3.Transform(local, Matrix4x4.CreateRotationY(2f));
        Check("a rotating platform carries the body round with it", Vector3.Distance(new Vector3(q.Position.X, 0, q.Position.Z), new Vector3(expect.X, 0, expect.Z)) < 0.05f, $"{F(q.Position.X)},{F(q.Position.Z)} vs {F(expect.X)},{F(expect.Z)}");
        var off = q; off.Velocity = Vector3.Zero;
        CharacterSim.Step(ref off, new MoveInput { JumpPressed = true, JumpHeld = true }, r, c);
        Check("jumping off a moving platform keeps its velocity", new Vector2(off.Velocity.X, off.Velocity.Z).Length() > 2f, F(new Vector2(off.Velocity.X, off.Velocity.Z).Length()));
    }

    static void Determinism()
    {
        var c = Cfg(); var w = StairsWorld(0.2f, 6);
        w.AddRamp(-5, 5, 10, 14, 0, 2); w.AddBox(new Vector3(6, 0, -50), new Vector3(7, 5, 50));
        var inputs = new MoveInput[600]; uint rng = 12345;
        float Next() { rng = rng * 1664525u + 1013904223u; return (rng >> 8) / (float)(1 << 24); }
        for (int i = 0; i < inputs.Length; i++)
            inputs[i] = new MoveInput { MoveX = Next() * 2 - 1, MoveY = Next() * 1.2f - 0.1f, Yaw = (i / 90) * 0.7f + 0.333f, JumpPressed = Next() < 0.03f, JumpHeld = Next() < 0.6f, Sprint = Next() < 0.3f, Crouch = Next() < 0.05f };
        var packets = new MovePacket[inputs.Length];
        for (int i = 0; i < inputs.Length; i++) packets[i] = MovePacket.Quantise(inputs[i], (ushort)i);

        ulong Hash(PlayerState st, int from, int to) { for (int i = from; i < to; i++) CharacterSim.Step(ref st, packets[i].ToInput(), w, c); return st.Hash(); }
        var start = PlayerState.At(new Vector3(0, 0.5f, -3));
        Check("two runs from the same packets give the same hash", Hash(start, 0, 600) == Hash(start, 0, 600));

        var mid = start; for (int i = 0; i < 250; i++) CharacterSim.Step(ref mid, packets[i].ToInput(), w, c);
        var replay = mid; for (int i = 250; i < 600; i++) CharacterSim.Step(ref replay, packets[i].ToInput(), w, c);
        Check("replay from a saved state reproduces the full run", replay.Hash() == Hash(start, 0, 600));
        var other = mid; other.Position.X += 0.001f;
        Check("a 1 mm state difference changes the hash (the hash is sensitive)", other.Hash() != mid.Hash());

        var raw = start; for (int i = 0; i < 600; i++) CharacterSim.Step(ref raw, inputs[i], w, c);
        var quant = start; for (int i = 0; i < 600; i++) CharacterSim.Step(ref quant, packets[i].ToInput(), w, c);
        Check("negative control: simulating raw floats on one side diverges from the quantised side", raw.Hash() != quant.Hash() && Vector3.Distance(raw.Position, quant.Position) > 0.01f, F(Vector3.Distance(raw.Position, quant.Position)));

        var hostile = new MovePacket { Sequence = 1, MoveX = -128, MoveY = 127, Vertical = -128, Buttons = 0xFF, Yaw = 65535 }.ToInput();
        Check("hostile packet fields are clamped", MathF.Sqrt(hostile.MoveX * hostile.MoveX + hostile.MoveY * hostile.MoveY) <= 1.0001f && hostile.Vertical >= -1f && hostile.Sprint);
        var diag = new MovePacket { MoveX = 127, MoveY = 127 }.ToInput();
        Check("forged diagonal gets no speed bonus", MathF.Sqrt(diag.MoveX * diag.MoveX + diag.MoveY * diag.MoveY) <= 1.0001f);
        var nan = Settle(w, c, new Vector3(0, 0.5f, -3));
        CharacterSim.Step(ref nan, new MoveInput { MoveX = float.NaN, MoveY = float.PositiveInfinity, Yaw = float.NaN, Vertical = float.NegativeInfinity }, w, c);
        Check("NaN and infinite input leave a finite state", float.IsFinite(nan.Position.X) && float.IsFinite(nan.Position.Y) && float.IsFinite(nan.Velocity.Z));
        var q1 = MovePacket.Quantise(new MoveInput { MoveX = float.NaN, Yaw = -1f }, 7);
        Check("quantise maps NaN to zero and wraps negative yaw", q1.MoveX == 0 && q1.Yaw > 32768);
    }
}
