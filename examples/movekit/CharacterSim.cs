// MoveKit simulation: one pure fixed-tick step over a plain-data state. Target: .NET Standard 2.1, C# 9. Status: tested.
// Integration: keep one PlayerState per character, call Step once per fixed tick with the quantised input, then copy
// State.Position to the engine transform (interpolate for rendering). Nothing here reads a clock or a random source.
using System;
using System.Numerics;

namespace MoveKit
{
    public enum MoveMode : byte { Grounded, Airborne, Swimming, Climbing, Mantling, WallRun }

    public struct PlayerState
    {
        public Vector3 Position, Velocity, GroundNormal, WallNormal, MantleFrom, MantleTo, PlatformVelocity;
        public MoveMode Mode;
        public bool Crouched, JumpActive;
        public int GroundSurface, CoyoteTicks, BufferTicks, ModeTicks, WallCooldown;
        public float JumpStartY;
        public uint Tick;

        public static PlayerState At(Vector3 feet) => new PlayerState { Position = feet, Mode = MoveMode.Airborne, GroundNormal = Vector3.UnitY };

        /// <summary>FNV-1a over the exact bits. Two runs agree only if every field agrees to the last bit.</summary>
        public ulong Hash()
        {
            ulong h = 14695981039346656037UL;
            void Mix(uint v) { h = (h ^ v) * 1099511628211UL; }
            void MixF(float f) => Mix((uint)BitConverter.SingleToInt32Bits(f));
            void MixV(Vector3 v) { MixF(v.X); MixF(v.Y); MixF(v.Z); }
            MixV(Position); MixV(Velocity); MixV(GroundNormal); MixV(WallNormal); MixV(PlatformVelocity);
            Mix((uint)Mode); Mix(Crouched ? 1u : 0u); Mix(JumpActive ? 1u : 0u);
            Mix((uint)GroundSurface); Mix((uint)CoyoteTicks); Mix((uint)BufferTicks); Mix((uint)ModeTicks); Mix((uint)WallCooldown);
            MixF(JumpStartY); Mix(Tick);
            return h;
        }
    }

    public sealed class MoveConfig
    {
        public float Dt = 1f / 60f;
        public float Radius = 0.3f, StandHeight = 1.8f, CrouchHeight = 1.0f, Skin = 0.02f;
        public float MaxSlopeDegrees = 50f, StepHeight = 0.4f, SnapDistance = 0.3f;
        public float WalkSpeed = 4f, SprintSpeed = 7f, CrouchSpeed = 2f, GroundAccel = 50f, GroundDecel = 60f, AirAccel = 12f;
        public float JumpHeight = 1.2f, TimeToApex = 0.4f, MinJumpHeight = 0.4f, JumpCutSpeed = 2f, FallGravityMul = 1.3f, MaxFallSpeed = 40f;
        public float CoyoteTime = 0.1f, BufferTime = 0.12f;
        public float MaxMantleHeight = 1.3f, MantleReach = 0.5f, MantleTime = 0.4f, MantleMaxRiseSpeed = 100f;
        public float WallRunMinSpeed = 4f, WallRunTime = 1.0f, WallRunGravityScale = 0.1f, WallProbe = 0.3f, WallJumpOut = 5f, WallRunCooldownTime = 0.4f;
        public float ClimbSpeed = 2f;
        public float SwimSpeed = 3f, SwimAccel = 12f, SwimEnter = 0.65f, SwimExit = 0.45f, SwimJumpSpeed = 4f;
        public int MaxSlideIterations = 4;

        // Derived by Prepare().
        public Shape Standing = null!, Crouching = null!;
        public float Gravity, JumpVelocity, FloorCos;
        public int CoyoteTicksN, BufferTicksN, WallRunTicksN, MantleTicksN, WallCooldownN;

        public MoveConfig Prepare()
        {
            if (!(Dt > 0f)) throw new ArgumentException("Dt must be positive");
            Standing = new Shape(Radius, StandHeight); Crouching = new Shape(Radius, CrouchHeight);
            JumpMath.Discrete(JumpHeight, TimeToApex, Dt, out Gravity, out JumpVelocity, out _);
            FloorCos = MathF.Cos(MaxSlopeDegrees * MathF.PI / 180f);
            CoyoteTicksN = (int)MathF.Round(CoyoteTime / Dt); BufferTicksN = (int)MathF.Round(BufferTime / Dt);
            WallRunTicksN = (int)MathF.Round(WallRunTime / Dt); MantleTicksN = Math.Max(1, (int)MathF.Round(MantleTime / Dt));
            WallCooldownN = (int)MathF.Round(WallRunCooldownTime / Dt);
            return this;
        }
    }

    public static class CharacterSim
    {
        static readonly Vector3 Up = Vector3.UnitY;

        static float Finite(float v) => float.IsFinite(v) ? v : 0f;

        static MoveInput Sanitise(in MoveInput raw)
        {
            MoveInput i = raw;
            i.MoveX = Math.Clamp(Finite(i.MoveX), -1f, 1f); i.MoveY = Math.Clamp(Finite(i.MoveY), -1f, 1f);
            i.Vertical = Math.Clamp(Finite(i.Vertical), -1f, 1f); i.Yaw = Finite(i.Yaw);
            float len = MathF.Sqrt(i.MoveX * i.MoveX + i.MoveY * i.MoveY);
            if (len > 1f) { i.MoveX /= len; i.MoveY /= len; }
            return i;
        }

        static Vector3 Forward(float yaw) => new Vector3(MathF.Sin(yaw), 0f, MathF.Cos(yaw));
        static Vector3 Right(float yaw) => new Vector3(MathF.Cos(yaw), 0f, -MathF.Sin(yaw));

        public static bool CanStand(IMoveWorld w, MoveConfig c, Vector3 pos) => !BodyMover.Overlaps(w, c.Standing, pos, 0.002f);

        /// <summary>Advances one fixed tick. The only mutable thing is the state.</summary>
        public static void Step(ref PlayerState s, in MoveInput raw, IMoveWorld w, MoveConfig c)
        {
            MoveInput inp = Sanitise(raw);
            s.Tick++;
            if (s.CoyoteTicks > 0) s.CoyoteTicks--;
            if (s.BufferTicks > 0) s.BufferTicks--;
            if (s.WallCooldown > 0) s.WallCooldown--;
            if (inp.JumpPressed) s.BufferTicks = c.BufferTicksN;

            // Crouch: the stand-up test uses the standing shape at the current position, so a low ceiling keeps the crouch.
            if (inp.Crouch && s.Mode != MoveMode.Mantling && s.Mode != MoveMode.Swimming) s.Crouched = true;
            else if (s.Crouched && CanStand(w, c, s.Position)) s.Crouched = false;
            Shape shape = s.Crouched ? c.Crouching : c.Standing;

            if (s.Mode == MoveMode.Grounded && s.GroundSurface > 0) ApplyPlatform(ref s, w, c, shape);
            else s.PlatformVelocity = Vector3.Zero;

            switch (s.Mode)
            {
                case MoveMode.Grounded: StepGrounded(ref s, inp, w, c, shape); break;
                case MoveMode.Airborne: StepAirborne(ref s, inp, w, c, shape); break;
                case MoveMode.Swimming: StepSwim(ref s, inp, w, c, shape); break;
                case MoveMode.Climbing: StepClimb(ref s, inp, w, c, shape); break;
                case MoveMode.Mantling: StepMantle(ref s, w, c); break;
                case MoveMode.WallRun: StepWallRun(ref s, inp, w, c, shape); break;
            }
            if (s.Mode != MoveMode.Mantling) s.Position = BodyMover.Depenetrate(w, s.Crouched ? c.Crouching : c.Standing, s.Position, c.Skin * 0.5f, 0.1f, 3);
            if (!(float.IsFinite(s.Position.X) && float.IsFinite(s.Position.Y) && float.IsFinite(s.Position.Z))) throw new InvalidOperationException("non-finite position");
        }

        static void ApplyPlatform(ref PlayerState s, IMoveWorld w, MoveConfig c, Shape shape)
        {
            Vector3 delta = w.PlatformDelta(s.GroundSurface, s.Position);
            s.PlatformVelocity = delta / c.Dt;
            if (delta.LengthSquared() > 0f)
                s.Position = BodyMover.Slide(w, shape, s.Position, Vector3.Zero, delta, c.Skin, c.FloorCos, 2).Position;
        }

        static void LeaveGround(ref PlayerState s)
        {
            s.Velocity += s.PlatformVelocity; s.PlatformVelocity = Vector3.Zero; s.GroundSurface = 0;
        }

        static float SpeedCap(in PlayerState s, in MoveInput i, MoveConfig c)
            => s.Crouched ? c.CrouchSpeed : (i.Sprint && i.MoveY > 0.5f ? c.SprintSpeed : c.WalkSpeed);

        static void Land(ref PlayerState s, in SweepHit ground, float gap)
        {
            s.Position.Y -= gap; s.Mode = MoveMode.Grounded; s.GroundNormal = ground.Normal; s.GroundSurface = ground.Surface;
            s.Velocity.Y = 0f; s.JumpActive = false; s.ModeTicks = 0;
        }

        static void StartJump(ref PlayerState s, MoveConfig c, float verticalSpeed)
        {
            LeaveGround(ref s);
            s.Velocity.Y = verticalSpeed; s.Mode = MoveMode.Airborne; s.BufferTicks = 0; s.CoyoteTicks = 0;
            s.JumpActive = true; s.JumpStartY = s.Position.Y;
        }

        static void StepGrounded(ref PlayerState s, in MoveInput i, IMoveWorld w, MoveConfig c, Shape shape)
        {
            Vector3 wish = Right(i.Yaw) * i.MoveX + Forward(i.Yaw) * i.MoveY;
            float cap = SpeedCap(s, i, c);
            bool wishing = wish.LengthSquared() > 1e-4f;
            Vector3 hv = new Vector3(s.Velocity.X, 0f, s.Velocity.Z);
            bool speeding = hv.Length() > cap + 0.01f;                // above the cap (sprint released, landing): shed it at the decel rate
            hv = Steer.MoveToward(hv, wish * cap, (wishing && !speeding ? c.GroundAccel : c.GroundDecel) * c.Dt);

            if (s.BufferTicks > 0)
            {
                s.Velocity = hv;
                StartJump(ref s, c, c.JumpVelocity);
                StepAirborne(ref s, i, w, c, shape, true);
                return;
            }

            Vector3 n = s.GroundNormal;
            Vector3 v3 = new Vector3(hv.X, n.Y > 1e-3f ? -(n.X * hv.X + n.Z * hv.Z) / n.Y : 0f, hv.Z);
            Vector3 start = s.Position;
            SlideResult m = BodyMover.Slide(w, shape, start, v3, v3 * c.Dt, c.Skin, c.FloorCos, c.MaxSlideIterations);
            float wanted = hv.Length() * c.Dt;
            float got = new Vector2(m.Position.X - start.X, m.Position.Z - start.Z).Length();
            Vector3 pos = m.Position; Vector3 vel = m.Velocity;
            if (m.HitWall && wanted > 1e-5f && got < wanted * 0.9f && TryStepUp(w, c, shape, start, new Vector3(hv.X, 0f, hv.Z) * c.Dt, out Vector3 stepped)
                && new Vector2(stepped.X - start.X, stepped.Z - start.Z).Length() > got + 1e-4f)
            { pos = stepped; vel = new Vector3(hv.X, 0f, hv.Z); }

            float snap = MathF.Max(c.SnapDistance, hv.Length() * c.Dt * MathF.Sqrt(1f - c.FloorCos * c.FloorCos) / c.FloorCos);
            if (BodyMover.ProbeGround(w, shape, pos, snap, c.Skin, c.FloorCos, out SweepHit ground, out float gap))
            {
                s.Position = pos; Land(ref s, ground, gap); s.Velocity = new Vector3(vel.X, 0f, vel.Z);
            }
            else
            {
                s.Position = pos; s.Velocity = new Vector3(vel.X, 0f, vel.Z);
                LeaveGround(ref s); s.Mode = MoveMode.Airborne; s.CoyoteTicks = c.CoyoteTicksN;
            }
            CheckSwimOrClimb(ref s, i, w, c);
        }

        static bool TryStepUp(IMoveWorld w, MoveConfig c, Shape shape, Vector3 pos, Vector3 hdisp, out Vector3 result)
        {
            result = pos; float up = c.StepHeight;
            if (BodyMover.Cast(w, shape, pos, Up, up + c.Skin, out SweepHit ceil)) up = MathF.Max(0f, ceil.Distance - c.Skin);
            if (up < 0.01f) return false;
            Vector3 raised = pos + Up * up;
            SlideResult m = BodyMover.Slide(w, shape, raised, Vector3.Zero, hdisp, c.Skin, c.FloorCos, 2);
            if (m.Moved < 1e-4f) return false;
            if (!BodyMover.ProbeGround(w, shape, m.Position, up, c.Skin, c.FloorCos, out _, out float gap)) return false;
            Vector3 landed = m.Position - Up * gap;
            // A round foot can perch on a tall edge. Measure the tread under the front of the foot with a ray instead.
            Vector3 dir = Vector3.Normalize(hdisp);
            Vector3 front = new Vector3(landed.X, pos.Y + c.StepHeight + 0.15f, landed.Z) + dir * (c.Radius * 0.9f);
            if (!w.Ray(front, -Up, c.StepHeight + 0.25f, out SweepHit tread) || tread.Normal.Y < c.FloorCos) return false;
            float treadY = tread.Point.Y;
            if (treadY - pos.Y > c.StepHeight + 1e-3f) return false;
            float lift = treadY + c.Skin - landed.Y;
            if (lift < -0.05f || lift > c.Radius * 0.5f) return false;
            result = new Vector3(landed.X, treadY + c.Skin, landed.Z); return true;
        }

        static void StepAirborne(ref PlayerState s, in MoveInput i, IMoveWorld w, MoveConfig c, Shape shape, bool skipTransitions = false)
        {
            if (!skipTransitions && s.BufferTicks > 0 && s.CoyoteTicks > 0 && !s.JumpActive)
            { StartJump(ref s, c, c.JumpVelocity); skipTransitions = true; }       // coyote jump: walked off, pressed late
            if (!skipTransitions && CheckSwimOrClimb(ref s, i, w, c)) return;
            if (!skipTransitions && TryEnterMantleOrWallRun(ref s, i, w, c)) return;

            Vector3 wish = Right(i.Yaw) * i.MoveX + Forward(i.Yaw) * i.MoveY;
            Vector3 hv = new Vector3(s.Velocity.X, 0f, s.Velocity.Z);
            if (wish.LengthSquared() > 1e-4f) hv = Steer.AirAccelerate(hv, Vector3.Normalize(wish), SpeedCap(s, i, c) * MathF.Min(wish.Length(), 1f), c.AirAccel, c.Dt);

            float vy = s.Velocity.Y;
            if (s.JumpActive && vy > 0f && !i.JumpHeld)            // released: keep just enough speed to reach the minimum height
                vy = MathF.Min(vy, MathF.Max(c.JumpCutSpeed, JumpMath.CutSpeed(c.Gravity, c.MinJumpHeight - (s.Position.Y - s.JumpStartY), c.Dt)));
            vy -= c.Gravity * (vy < 0f ? c.FallGravityMul : 1f) * c.Dt;
            vy = MathF.Max(vy, -c.MaxFallSpeed);

            Vector3 vel = new Vector3(hv.X, vy, hv.Z);
            SlideResult m = BodyMover.Slide(w, shape, s.Position, vel, vel * c.Dt, c.Skin, c.FloorCos, c.MaxSlideIterations);
            s.Position = m.Position; s.Velocity = m.Velocity;
            if (m.HitCeiling && s.Velocity.Y > 0f) s.Velocity.Y = 0f;
            if (s.Velocity.Y <= 0f && vy <= 0f && BodyMover.ProbeGround(w, shape, s.Position, c.Skin * 2f, c.Skin, c.FloorCos, out SweepHit g, out float gap))
            { Land(ref s, g, gap); s.Velocity = new Vector3(s.Velocity.X, 0f, s.Velocity.Z); }
        }

        // ---- transitions ----

        static bool Immersed(IMoveWorld w, MoveConfig c, Vector3 pos, out float immersion, out float surfaceY)
        {
            immersion = 0f;
            if (!w.Water(pos + Up * 0.05f, out surfaceY)) return false;
            immersion = Math.Clamp((surfaceY - pos.Y) / c.StandHeight, 0f, 1f);
            return true;
        }

        static bool CheckSwimOrClimb(ref PlayerState s, in MoveInput i, IMoveWorld w, MoveConfig c)
        {
            if (Immersed(w, c, s.Position, out float im, out _) && im >= c.SwimEnter)
            { LeaveGround(ref s); s.Mode = MoveMode.Swimming; s.JumpActive = false; s.ModeTicks = 0; return true; }
            if (i.Vertical > 0.3f && w.ClimbVolume(s.Position + Up * (c.StandHeight * 0.5f), out Vector3 n) && Vector3.Dot(Forward(i.Yaw), -n) > 0.3f)
            { LeaveGround(ref s); s.Mode = MoveMode.Climbing; s.WallNormal = n; s.Velocity = Vector3.Zero; s.JumpActive = false; s.ModeTicks = 0; return true; }
            return false;
        }

        /// <summary>Finds a ledge in front: a wall face above step height, a walkable top within reach, room to stand on it.</summary>
        public static bool FindLedge(IMoveWorld w, MoveConfig c, Vector3 pos, Vector3 facing, out Vector3 target)
        {
            target = pos;
            Vector3 waist = pos + Up * (c.StepHeight + 0.1f);          // just above what stepping handles, so a low ledge face is hit
            if (!w.Ray(waist, facing, c.Radius + c.MantleReach, out SweepHit wall) || MathF.Abs(wall.Normal.Y) > 0.3f || Vector3.Dot(wall.Normal, -facing) < 0.5f) return false;
            Vector3 over = wall.Point - wall.Normal * (c.Radius + 0.05f);
            Vector3 from = new Vector3(over.X, pos.Y + c.MaxMantleHeight + 0.05f, over.Z);
            if (!w.Ray(from, -Up, c.MaxMantleHeight + 0.05f - c.StepHeight, out SweepHit top) || top.Normal.Y < c.FloorCos) return false;
            Vector3 dest = new Vector3(over.X, top.Point.Y + c.Skin, over.Z);
            if (BodyMover.Cast(w, c.Standing, pos, Up, MathF.Max(0f, dest.Y - pos.Y) + c.Skin, out _)) return false;      // ceiling blocks the rise
            if (BodyMover.Overlaps(w, c.Standing, dest, 0.002f)) return false;                                // no room to stand
            target = dest; return true;
        }

        static bool TryEnterMantleOrWallRun(ref PlayerState s, in MoveInput i, IMoveWorld w, MoveConfig c)
        {
            Vector3 fwd = Forward(i.Yaw);
            if (i.JumpHeld && s.Velocity.Y < c.MantleMaxRiseSpeed && FindLedge(w, c, s.Position, fwd, out Vector3 target))
            { BeginMantle(ref s, target); return true; }

            Vector3 hv = new Vector3(s.Velocity.X, 0f, s.Velocity.Z);
            float speed = hv.Length();
            if (s.WallCooldown == 0 && i.JumpHeld && speed >= c.WallRunMinSpeed && s.Velocity.Y > -3f && i.MoveY > 0.3f
                && !BodyMover.ProbeGround(w, c.Standing, s.Position, 1.0f, c.Skin, c.FloorCos, out _, out _))
            {
                Vector3 chest = s.Position + Up * (c.StandHeight * 0.55f);
                for (int side = -1; side <= 1; side += 2)
                {
                    Vector3 dir = Right(i.Yaw) * side;
                    if (w.Ray(chest, dir, c.Radius + c.WallProbe, out SweepHit h) && MathF.Abs(h.Normal.Y) < 0.25f)
                    {
                        Vector3 n = Vector3.Normalize(new Vector3(h.Normal.X, 0f, h.Normal.Z));
                        Vector3 along = Vector3.Cross(Up, n);
                        if (Vector3.Dot(along, hv) < 0f) along = -along;
                        if (Vector3.Dot(along, fwd) < 0.2f) continue;
                        s.Mode = MoveMode.WallRun; s.WallNormal = n; s.ModeTicks = 0; s.JumpActive = false;
                        s.Velocity = new Vector3(along.X * speed, MathF.Max(s.Velocity.Y, 0f) * 0.5f, along.Z * speed);
                        return true;
                    }
                }
            }
            return false;
        }

        static void BeginMantle(ref PlayerState s, Vector3 target)
        {
            LeaveGround(ref s);
            s.Mode = MoveMode.Mantling; s.MantleFrom = s.Position; s.MantleTo = target; s.ModeTicks = 0;
            s.Velocity = Vector3.Zero; s.JumpActive = false; s.BufferTicks = 0;
        }

        static float Smooth(float t) { t = Math.Clamp(t, 0f, 1f); return t * t * (3f - 2f * t); }

        static void StepMantle(ref PlayerState s, IMoveWorld w, MoveConfig c)
        {
            s.ModeTicks++;
            float t = (float)s.ModeTicks / c.MantleTicksN;
            float rise = Smooth(t / 0.6f), over = Smooth((t - 0.4f) / 0.6f);
            s.Position = new Vector3(s.MantleFrom.X + (s.MantleTo.X - s.MantleFrom.X) * over, s.MantleFrom.Y + (s.MantleTo.Y - s.MantleFrom.Y) * rise,
                                     s.MantleFrom.Z + (s.MantleTo.Z - s.MantleFrom.Z) * over);
            if (s.ModeTicks < c.MantleTicksN) return;
            s.Position = s.MantleTo; s.Velocity = Vector3.Zero;
            if (BodyMover.ProbeGround(w, c.Standing, s.Position, 0.1f, c.Skin, c.FloorCos, out SweepHit g, out float gap)) Land(ref s, g, gap);
            else { s.Mode = MoveMode.Airborne; s.CoyoteTicks = 0; }
        }

        static void StepWallRun(ref PlayerState s, in MoveInput i, IMoveWorld w, MoveConfig c, Shape shape)
        {
            s.ModeTicks++;
            Vector3 chest = s.Position + Up * (c.StandHeight * 0.55f);
            bool wall = w.Ray(chest, -s.WallNormal, c.Radius + c.WallProbe + 0.1f, out SweepHit h) && MathF.Abs(h.Normal.Y) < 0.25f;
            Vector3 hv = new Vector3(s.Velocity.X, 0f, s.Velocity.Z);
            if (i.JumpPressed && wall)
            {
                s.Velocity = hv * 0.8f + s.WallNormal * c.WallJumpOut; s.Velocity.Y = c.JumpVelocity * 0.9f;
                s.Mode = MoveMode.Airborne; s.JumpActive = true; s.JumpStartY = s.Position.Y; s.WallCooldown = c.WallCooldownN; s.BufferTicks = 0;
                StepAirborne(ref s, i, w, c, shape, true); return;
            }
            if (!wall || !i.JumpHeld || i.Crouch || s.ModeTicks > c.WallRunTicksN || hv.Length() < c.WallRunMinSpeed * 0.7f)
            { s.Mode = MoveMode.Airborne; s.WallCooldown = c.WallCooldownN; return; }
            s.WallNormal = Vector3.Normalize(new Vector3(h.Normal.X, 0f, h.Normal.Z));
            float vy = s.Velocity.Y - c.Gravity * c.WallRunGravityScale * c.Dt;
            Vector3 vel = new Vector3(hv.X, vy, hv.Z) - s.WallNormal * 0.5f;
            SlideResult m = BodyMover.Slide(w, shape, s.Position, vel, vel * c.Dt, c.Skin, c.FloorCos, c.MaxSlideIterations);
            // Keep only the speed along the wall that the slide allowed, so an obstacle ends the run instead of stalling it.
            Vector3 along = Vector3.Cross(Up, s.WallNormal);
            float run = Vector3.Dot(m.Velocity, along);
            if (m.HitCeiling) vy = MathF.Min(vy, 0f);
            s.Position = m.Position; s.Velocity = new Vector3(along.X * run, vy, along.Z * run);
            if (BodyMover.ProbeGround(w, shape, s.Position, c.Skin * 2f, c.Skin, c.FloorCos, out SweepHit g, out float gap) && vy <= 0f) Land(ref s, g, gap);
        }

        static void StepClimb(ref PlayerState s, in MoveInput i, IMoveWorld w, MoveConfig c, Shape shape)
        {
            s.ModeTicks++;
            bool inside = w.ClimbVolume(s.Position + Up * (c.StandHeight * 0.5f), out Vector3 n);
            if (i.JumpPressed)
            {
                s.Velocity = n * 3f; s.Velocity.Y = c.JumpVelocity * 0.7f; s.Mode = MoveMode.Airborne; s.JumpActive = true;
                s.JumpStartY = s.Position.Y; s.BufferTicks = 0; s.CoyoteTicks = 0; return;
            }
            if (!inside || i.Crouch)
            {
                Vector3 facing = -s.WallNormal;
                if (!inside && i.Vertical > 0f && FindLedge(w, c, s.Position, facing, out Vector3 top)) { BeginMantle(ref s, top); return; }
                s.Mode = MoveMode.Airborne; s.Velocity = Vector3.Zero; return;
            }
            s.WallNormal = n;
            Vector3 vel = new Vector3(0f, i.Vertical * c.ClimbSpeed, 0f);
            SlideResult m = BodyMover.Slide(w, shape, s.Position, vel, vel * c.Dt, c.Skin, c.FloorCos, 2);
            s.Position = m.Position; s.Velocity = vel;
            if (i.Vertical < 0f && BodyMover.ProbeGround(w, shape, s.Position, c.Skin * 2f, c.Skin, c.FloorCos, out SweepHit g, out float gap)) Land(ref s, g, gap);
        }

        static void StepSwim(ref PlayerState s, in MoveInput i, IMoveWorld w, MoveConfig c, Shape shape)
        {
            s.ModeTicks++;
            if (!Immersed(w, c, s.Position, out float im, out float surface) || im < c.SwimExit)
            {
                s.Mode = MoveMode.Airborne; s.CoyoteTicks = 0;
                if (BodyMover.ProbeGround(w, shape, s.Position, c.Skin * 3f, c.Skin, c.FloorCos, out SweepHit g, out float gap)) Land(ref s, g, gap);
                return;
            }
            if (i.JumpPressed)
            {
                if (FindLedge(w, c, s.Position + Up * (c.StandHeight * 0.3f), Forward(i.Yaw), out Vector3 top)) { BeginMantle(ref s, top); return; }
                s.Velocity.Y = c.SwimJumpSpeed;
            }
            Vector3 wish = Right(i.Yaw) * i.MoveX + Forward(i.Yaw) * i.MoveY;
            float floatY = surface - 0.7f * c.StandHeight;                 // chest at the surface keeps the head out
            float targetY = i.Vertical * c.SwimSpeed;
            if (i.Vertical <= 0.01f && i.Vertical >= -0.01f) targetY = Math.Clamp((floatY - s.Position.Y) * 3f, -1.5f, 1.5f);
            else if (i.Vertical > 0f && s.Position.Y >= floatY) targetY = 0f;
            Vector3 target = new Vector3(wish.X * c.SwimSpeed, targetY, wish.Z * c.SwimSpeed);
            Vector3 cur = s.Velocity;
            if (cur.Length() > c.SwimSpeed * 1.5f) cur *= MathF.Exp(-8f * c.Dt);   // water drag on a fast entry
            Vector3 vel = Steer.MoveToward(cur, target, c.SwimAccel * c.Dt);
            SlideResult m = BodyMover.Slide(w, shape, s.Position, vel, vel * c.Dt, c.Skin, c.FloorCos, c.MaxSlideIterations);
            s.Position = m.Position; s.Velocity = m.Velocity;
        }
    }
}
