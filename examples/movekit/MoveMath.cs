// MoveKit maths: jump design, velocity approach, and the network move packet. Target: .NET Standard 2.1. Status: tested.
// Integration: JumpMath.Design runs at load time from designer numbers; MovePacket is what a client sends per tick.
using System;
using System.Numerics;

namespace MoveKit
{
    public static class JumpMath
    {
        /// <summary>Continuous solution: g = 2h/t^2, v0 = 2h/t. Exact only for an integrator with no step error.</summary>
        public static void Analytic(float height, float timeToApex, out float gravity, out float velocity)
        {
            if (!(height > 0f) || !(timeToApex > 0f)) throw new ArgumentOutOfRangeException(nameof(height), "height and time must be positive");
            gravity = 2f * height / (timeToApex * timeToApex);
            velocity = 2f * height / timeToApex;
        }

        /// <summary>
        /// Solution for the integrator CharacterSim uses (v -= g dt; y += v dt). The apex lands on tick n = round(t/dt) with
        /// velocity exactly zero and height exactly h: v0 = g n dt, h = g dt^2 n (n-1) / 2.
        /// </summary>
        public static void Discrete(float height, float timeToApex, float dt, out float gravity, out float velocity, out int ticksToApex)
        {
            if (!(height > 0f) || !(timeToApex > 0f) || !(dt > 0f)) throw new ArgumentOutOfRangeException(nameof(height), "height, time and dt must be positive");
            int n = (int)MathF.Round(timeToApex / dt);
            if (n < 2) throw new ArgumentOutOfRangeException(nameof(timeToApex), "needs at least two ticks to apex");
            gravity = 2f * height / (dt * dt * n * (n - 1));
            velocity = gravity * n * dt;
            ticksToApex = n;
        }

        /// <summary>
        /// Upward speed that rises h more under the simulation's integrator. Solves h = v^2/(2g) - v dt/2; as dt goes to 0 this is
        /// sqrt(2 g h). Use it on jump release with h = minimum height - height already gained.
        /// </summary>
        public static float CutSpeed(float gravity, float remaining, float dt)
        {
            float half = gravity * dt * 0.5f;
            return half + MathF.Sqrt(half * half + 2f * gravity * MathF.Max(0f, remaining));
        }

        /// <summary>Upward speed that rises exactly h more under gravity g (continuous): sqrt(2 g h).</summary>
        public static float SpeedForHeight(float gravity, float height) => MathF.Sqrt(2f * gravity * height);

        /// <summary>Height of the semi-implicit Euler jump after n ticks.</summary>
        public static float HeightAfter(float v0, float g, float dt, int n) => v0 * n * dt - g * dt * dt * n * (n + 1) * 0.5f;
    }

    public static class Steer
    {
        public static float Approach(float current, float target, float maxDelta)
        {
            float d = target - current;
            return MathF.Abs(d) <= maxDelta ? target : current + MathF.Sign(d) * maxDelta;
        }

        /// <summary>Moves current towards target by at most maxDelta (vector length). Frame-rate independent when maxDelta = rate * dt.</summary>
        public static Vector3 MoveToward(Vector3 current, Vector3 target, float maxDelta)
        {
            Vector3 d = target - current; float len = d.Length();
            return len <= maxDelta || len < 1e-9f ? target : current + d * (maxDelta / len);
        }

        /// <summary>Quake-style air control: adds speed along wish only up to wishSpeed, so existing momentum above the cap is kept.</summary>
        public static Vector3 AirAccelerate(Vector3 velocity, Vector3 wishDir, float wishSpeed, float accel, float dt)
        {
            float add = wishSpeed - Vector3.Dot(velocity, wishDir);
            if (add <= 0f) return velocity;
            return velocity + wishDir * MathF.Min(accel * wishSpeed * dt, add);
        }
    }

    [Flags]
    public enum MoveButtons : byte { None = 0, JumpPressed = 1, JumpHeld = 2, Sprint = 4, Crouch = 8, All = 15 }

    /// <summary>What the simulation reads. Always build it from a MovePacket, on the client too, so both sides use the same numbers.</summary>
    public struct MoveInput
    {
        public float MoveX, MoveY, Vertical, Yaw;
        public bool JumpPressed, JumpHeld, Sprint, Crouch;
    }

    /// <summary>One tick of input. 8 bytes of payload before the header; quantised so server and client simulate identical values.</summary>
    public struct MovePacket
    {
        public ushort Sequence;      // wraps; the server applies each sequence once
        public ushort Yaw;           // 65536 steps per turn
        public sbyte MoveX, MoveY, Vertical;
        public byte Buttons;

        public static MovePacket Quantise(in MoveInput i, ushort sequence)
        {
            static sbyte Axis(float v) => float.IsNaN(v) ? (sbyte)0 : (sbyte)MathF.Round(Math.Clamp(v, -1f, 1f) * 127f);
            float yaw = float.IsFinite(i.Yaw) ? i.Yaw : 0f;
            float turns = yaw / (2f * MathF.PI); turns -= MathF.Floor(turns);
            var b = MoveButtons.None;
            if (i.JumpPressed) b |= MoveButtons.JumpPressed;
            if (i.JumpHeld) b |= MoveButtons.JumpHeld;
            if (i.Sprint) b |= MoveButtons.Sprint;
            if (i.Crouch) b |= MoveButtons.Crouch;
            return new MovePacket { Sequence = sequence, Yaw = (ushort)((int)(turns * 65536f) & 0xFFFF), MoveX = Axis(i.MoveX), MoveY = Axis(i.MoveY), Vertical = Axis(i.Vertical), Buttons = (byte)b };
        }

        /// <summary>Server side: treats every field as hostile. Unknown button bits are dropped, -128 becomes -127.</summary>
        public MoveInput ToInput()
        {
            static float Axis(sbyte v) => Math.Max(v, (sbyte)-127) / 127f;
            var b = (MoveButtons)(Buttons & (byte)MoveButtons.All);
            float x = Axis(MoveX), y = Axis(MoveY);
            float len = MathF.Sqrt(x * x + y * y);
            if (len > 1f) { x /= len; y /= len; }                 // no diagonal speed bonus from a forged packet
            return new MoveInput
            {
                MoveX = x, MoveY = y, Vertical = Axis(Vertical), Yaw = Yaw * (2f * MathF.PI / 65536f),
                JumpPressed = (b & MoveButtons.JumpPressed) != 0, JumpHeld = (b & MoveButtons.JumpHeld) != 0,
                Sprint = (b & MoveButtons.Sprint) != 0, Crouch = (b & MoveButtons.Crouch) != 0,
            };
        }
    }
}
