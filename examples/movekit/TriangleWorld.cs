// MoveKit reference world: static triangles plus rigid platforms, water boxes and climb boxes.
// Target: .NET Standard 2.1. Status: tested. Brute force on purpose: it is the oracle for the tests and a stand-in for
// an engine physics scene. Do not ship it as a level collision system; use the engine's broad phase.
using System;
using System.Collections.Generic;
using System.Numerics;

namespace MoveKit
{
    public readonly struct Tri
    {
        public readonly Vector3 A, B, C, N;
        public Tri(Vector3 a, Vector3 b, Vector3 c)
        {
            Vector3 cross = Vector3.Cross(b - a, c - a);
            if (!(cross.LengthSquared() > 1e-12f)) throw new ArgumentException("degenerate triangle");
            A = a; B = b; C = c; N = Vector3.Normalize(cross);
        }
        public Tri Transform(Matrix4x4 m) => new Tri(Vector3.Transform(A, m), Vector3.Transform(B, m), Vector3.Transform(C, m));
    }

    public sealed class Platform
    {
        public readonly int Id;
        public readonly Tri[] Local;
        public Tri[] World;
        public Vector3 Position;
        public float Yaw;
        Matrix4x4 current, previous;
        public Platform(int id, Tri[] local) { Id = id; Local = local; World = (Tri[])local.Clone(); current = previous = Matrix4x4.Identity; }

        public void SetPose(Vector3 position, float yaw)
        {
            previous = current;
            Position = position; Yaw = yaw;
            current = Matrix4x4.CreateRotationY(yaw) * Matrix4x4.CreateTranslation(position);
            for (int i = 0; i < Local.Length; i++) World[i] = Local[i].Transform(current);
        }

        public Vector3 DeltaOf(Vector3 point)
        {
            if (!Matrix4x4.Invert(previous, out Matrix4x4 inv)) return Vector3.Zero;
            Vector3 local = Vector3.Transform(point, inv);
            return Vector3.Transform(local, current) - point;
        }
    }

    public sealed class TriangleWorld : IMoveWorld
    {
        readonly List<Tri> statics = new List<Tri>();
        readonly List<Platform> platforms = new List<Platform>();
        readonly List<(Vector3 Min, Vector3 Max)> water = new List<(Vector3, Vector3)>();
        readonly List<(Vector3 Min, Vector3 Max, Vector3 Normal)> climb = new List<(Vector3, Vector3, Vector3)>();

        public void AddTriangle(Vector3 a, Vector3 b, Vector3 c) => statics.Add(new Tri(a, b, c));
        public void AddWater(Vector3 min, Vector3 max) => water.Add((min, max));
        public void AddClimb(Vector3 min, Vector3 max, Vector3 normal) => climb.Add((min, max, Vector3.Normalize(normal)));

        /// <summary>Closed box with outward normals.</summary>
        public static Tri[] BoxTris(Vector3 min, Vector3 max)
        {
            Vector3 p(float x, float y, float z) => new Vector3(x, y, z);
            Vector3 a = p(min.X, min.Y, min.Z), b = p(max.X, min.Y, min.Z), c = p(max.X, min.Y, max.Z), d = p(min.X, min.Y, max.Z);
            Vector3 e = p(min.X, max.Y, min.Z), f = p(max.X, max.Y, min.Z), g = p(max.X, max.Y, max.Z), h = p(min.X, max.Y, max.Z);
            return new[]
            {
                new Tri(e, h, g), new Tri(e, g, f),   // top, +Y
                new Tri(a, b, c), new Tri(a, c, d),   // bottom, -Y
                new Tri(a, e, f), new Tri(a, f, b),   // -Z
                new Tri(d, c, g), new Tri(d, g, h),   // +Z
                new Tri(a, d, h), new Tri(a, h, e),   // -X
                new Tri(b, f, g), new Tri(b, g, c),   // +X
            };
        }

        public void AddBox(Vector3 min, Vector3 max) => statics.AddRange(BoxTris(min, max));

        /// <summary>Wedge: top surface rises from y0 at z=zMin to y1 at z=zMax over the x range.</summary>
        public void AddRamp(float x0, float x1, float z0, float z1, float y0, float y1)
        {
            Vector3 a = new Vector3(x0, y0, z0), b = new Vector3(x1, y0, z0), c = new Vector3(x1, y1, z1), d = new Vector3(x0, y1, z1);
            statics.Add(new Tri(a, d, c)); statics.Add(new Tri(a, c, b)); // normal up and back
        }

        public Platform AddPlatform(Vector3 boxMin, Vector3 boxMax)
        {
            var p = new Platform(platforms.Count + 1, BoxTris(boxMin, boxMax));
            p.SetPose(Vector3.Zero, 0f); p.SetPose(Vector3.Zero, 0f);
            platforms.Add(p);
            return p;
        }

        IEnumerable<(Tri T, int Id)> All()
        {
            foreach (Tri t in statics) yield return (t, 0);
            foreach (Platform p in platforms) foreach (Tri t in p.World) yield return (t, p.Id);
        }

        public bool SweepSphere(Vector3 c, float r, Vector3 d, float dist, out SweepHit hit)
        {
            hit = default; float best = float.MaxValue; bool found = false;
            foreach ((Tri t, int id) in All())
            {
                if (Geometry.SweepSphereTriangle(t, c, r, d, dist, out float tt, out Vector3 n, out Vector3 pt) && tt < best)
                { best = tt; hit = new SweepHit { Distance = tt, Normal = n, Point = pt, Surface = id }; found = true; }
            }
            return found;
        }

        public bool Ray(Vector3 o, Vector3 d, float dist, out SweepHit hit)
        {
            hit = default; float best = float.MaxValue; bool found = false;
            foreach ((Tri t, int id) in All())
            {
                if (Geometry.RayTriangle(t, o, d, dist, out float tt) && tt < best)
                { best = tt; hit = new SweepHit { Distance = tt, Normal = t.N, Point = o + d * tt, Surface = id }; found = true; }
            }
            return found;
        }

        public bool Penetration(Vector3 c, float r, out Vector3 push)
        {
            push = Vector3.Zero; float deepest = 0f;
            foreach ((Tri t, int _) in All())
            {
                if (Geometry.PenetrationDepth(t, c, r, out Vector3 p, out float depth) && depth > deepest) { deepest = depth; push = p; }
            }
            return deepest > 0f;
        }

        public Vector3 PlatformDelta(int surface, Vector3 point) => surface > 0 && surface <= platforms.Count ? platforms[surface - 1].DeltaOf(point) : Vector3.Zero;

        public bool Water(Vector3 p, out float surfaceY)
        {
            foreach (var w in water)
                if (p.X >= w.Min.X && p.X <= w.Max.X && p.Z >= w.Min.Z && p.Z <= w.Max.Z && p.Y >= w.Min.Y && p.Y <= w.Max.Y) { surfaceY = w.Max.Y; return true; }
            surfaceY = 0f; return false;
        }

        public bool ClimbVolume(Vector3 p, out Vector3 n)
        {
            foreach (var v in climb)
                if (p.X >= v.Min.X && p.X <= v.Max.X && p.Y >= v.Min.Y && p.Y <= v.Max.Y && p.Z >= v.Min.Z && p.Z <= v.Max.Z) { n = v.Normal; return true; }
            n = Vector3.Zero; return false;
        }
    }
}
