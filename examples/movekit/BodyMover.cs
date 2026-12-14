// MoveKit body queries: sphere-stack shape, multi-sphere cast, depenetration, collide-and-slide, ground probe.
// Target: .NET Standard 2.1. Status: tested. Integration: these only call IMoveWorld, so they port to any physics engine.
using System;
using System.Numerics;

namespace MoveKit
{
    /// <summary>A vertical capsule approximated by spheres at most one diameter apart. Position is the feet.</summary>
    public sealed class Shape
    {
        public readonly float Radius, Height;
        public readonly float[] Offsets;
        public Shape(float radius, float height)
        {
            if (!(radius > 0f) || !(height >= 2f * radius)) throw new ArgumentException("height must be at least two radii");
            Radius = radius; Height = height;
            float span = height - 2f * radius;
            int n = span < 1e-4f ? 1 : (int)MathF.Ceiling(span / (2f * radius)) + 1;
            Offsets = new float[n];
            for (int i = 0; i < n; i++) Offsets[i] = n == 1 ? radius : radius + span * i / (n - 1);
        }
    }

    public struct SlideResult
    {
        public Vector3 Position, Velocity;
        public bool HitWall, HitFloor, HitCeiling;
        public Vector3 LastNormal;
        public float Moved;            // length actually travelled
    }

    public static class BodyMover
    {
        public static bool Cast(IMoveWorld w, Shape s, Vector3 pos, Vector3 dir, float dist, out SweepHit best)
        {
            best = default; bool any = false; float bd = float.MaxValue;
            for (int i = 0; i < s.Offsets.Length; i++)
            {
                if (w.SweepSphere(pos + new Vector3(0f, s.Offsets[i], 0f), s.Radius, dir, dist, out SweepHit h) && h.Distance < bd)
                { bd = h.Distance; best = h; any = true; }
            }
            return any;
        }

        /// <summary>Pushes the body out of overlaps. Each iteration is capped, so a bad contact cannot teleport the body.</summary>
        public static Vector3 Depenetrate(IMoveWorld w, Shape s, Vector3 pos, float margin, float maxPerIteration, int iterations)
        {
            for (int it = 0; it < iterations; it++)
            {
                Vector3 worst = Vector3.Zero; float depth = 0f;
                for (int i = 0; i < s.Offsets.Length; i++)
                    if (w.Penetration(pos + new Vector3(0f, s.Offsets[i], 0f), s.Radius, out Vector3 push) && push.Length() > depth) { worst = push; depth = push.Length(); }
                if (depth <= 1e-5f) break;
                float step = MathF.Min(depth + margin, maxPerIteration);
                pos += worst / depth * step;
            }
            return pos;
        }

        public static bool Overlaps(IMoveWorld w, Shape s, Vector3 pos, float tolerance)
        {
            for (int i = 0; i < s.Offsets.Length; i++)
                if (w.Penetration(pos + new Vector3(0f, s.Offsets[i], 0f), s.Radius - tolerance, out _)) return true;
            return false;
        }

        static Vector3 Clip(Vector3 v, Vector3 n) { float into = Vector3.Dot(v, n); return into < 0f ? v - n * into : v; }

        /// <summary>
        /// Moves by disp and slides along what it hits. Stops short of surfaces by skin. Clips velocity on the same planes.
        /// Two planes are resolved along their crease; three stop the move.
        /// </summary>
        public static SlideResult Slide(IMoveWorld w, Shape s, Vector3 pos, Vector3 vel, Vector3 disp, float skin, float floorCos, int maxIterations)
        {
            var r = new SlideResult { Position = pos, Velocity = vel };
            Vector3 p0 = default, p1 = default; int planes = 0;
            for (int it = 0; it < maxIterations; it++)
            {
                float len = disp.Length();
                if (len < 1e-5f) break;
                Vector3 dir = disp / len;
                if (!Cast(w, s, r.Position, dir, len + skin, out SweepHit h)) { r.Position += disp; r.Moved += len; break; }
                float back = skin / Math.Clamp(-Vector3.Dot(dir, h.Normal), 0.25f, 1f);   // keep a perpendicular gap of about one skin even on oblique hits
                float travel = MathF.Max(0f, h.Distance - back);
                r.Position += dir * travel; r.Moved += travel;
                Vector3 rest = disp - dir * travel, n = h.Normal;
                r.LastNormal = n;
                if (n.Y >= floorCos) r.HitFloor = true; else if (n.Y < -0.7f) r.HitCeiling = true; else r.HitWall = true;
                // Only a distinct plane counts as the second one: facets of one curved wall must not leave p1 unset.
                if (planes == 0) { p0 = n; planes = 1; }
                else if (Vector3.Dot(n, p0) < 0.999f) { p1 = n; planes = 2; }
                disp = Clip(rest, n); r.Velocity = Clip(r.Velocity, n);
                if (planes == 2 && Vector3.Dot(disp, p0) < -1e-5f)
                {
                    Vector3 crease = Vector3.Cross(p0, p1);
                    float cl = crease.Length();
                    if (cl < 1e-4f) { disp = Vector3.Zero; r.Velocity = Vector3.Zero; break; }
                    crease /= cl;
                    disp = crease * Vector3.Dot(rest, crease); r.Velocity = crease * Vector3.Dot(r.Velocity, crease);
                    // a third plane in the same move means a corner: stop
                    if (it == maxIterations - 1) { disp = Vector3.Zero; }
                }
            }
            return r;
        }

        /// <summary>Casts down and returns the walkable ground, using a ray for the true face normal when the sphere hit an edge.</summary>
        public static bool ProbeGround(IMoveWorld w, Shape s, Vector3 pos, float dist, float skin, float floorCos, out SweepHit ground, out float gap)
        {
            ground = default; gap = 0f;
            if (!Cast(w, s, pos, new Vector3(0f, -1f, 0f), dist + skin, out SweepHit h)) return false;
            Vector3 n = h.Normal;
            if (n.Y < floorCos && w.Ray(h.Point + new Vector3(0f, 0.05f, 0f), new Vector3(0f, -1f, 0f), 0.15f, out SweepHit ray)) n = ray.Normal;
            if (n.Y < floorCos) return false;
            h.Normal = n; ground = h; gap = MathF.Max(0f, h.Distance - skin);
            return true;
        }
    }
}
