// MoveKit geometry: swept sphere against a one-sided triangle, ray against a triangle, sphere penetration.
// Target: .NET Standard 2.1. Status: tested. Triangles are one-sided (front face = counter-clockwise normal).
using System;
using System.Numerics;

namespace MoveKit
{
    public static class Geometry
    {
        const float Eps = 1e-6f;

        static bool InsideFace(in Tri t, Vector3 p)
        {
            return Vector3.Dot(Vector3.Cross(t.B - t.A, p - t.A), t.N) >= -1e-5f
                && Vector3.Dot(Vector3.Cross(t.C - t.B, p - t.B), t.N) >= -1e-5f
                && Vector3.Dot(Vector3.Cross(t.A - t.C, p - t.C), t.N) >= -1e-5f;
        }

        public static bool RayTriangle(in Tri t, Vector3 o, Vector3 d, float dist, out float tHit)
        {
            tHit = 0f;
            float nd = Vector3.Dot(t.N, d);
            if (nd > -1e-6f) return false;                       // back face or parallel
            float tt = Vector3.Dot(t.N, t.A - o) / nd;
            if (tt < 0f || tt > dist) return false;
            if (!InsideFace(t, o + d * tt)) return false;
            tHit = tt; return true;
        }

        /// <summary>Time of impact of a sphere moving along unit d with the face, edges and corners of a triangle.</summary>
        public static bool SweepSphereTriangle(in Tri tri, Vector3 c, float r, Vector3 d, float dist, out float tOut, out Vector3 nOut, out Vector3 pOut)
        {
            tOut = dist; nOut = default; pOut = default; bool hit = false;
            float nd = Vector3.Dot(tri.N, d);
            float s = Vector3.Dot(tri.N, c - tri.A);
            if (nd < -Eps && s >= r - 1e-4f)
            {
                float t = MathF.Max(0f, (r - s) / nd);
                if (t <= dist)
                {
                    Vector3 p = c + d * t - tri.N * r;
                    if (InsideFace(tri, p)) { tOut = t; nOut = tri.N; pOut = p; return true; }
                }
            }
            for (int i = 0; i < 3; i++)
            {
                Vector3 p0 = i == 0 ? tri.A : i == 1 ? tri.B : tri.C, p1 = i == 0 ? tri.B : i == 1 ? tri.C : tri.A;
                if (SweepEdge(tri, p0, p1, c, r, d, tOut, out float te, out Vector3 ne, out Vector3 pe)) { tOut = te; nOut = ne; pOut = pe; hit = true; }
                if (SweepPoint(tri, p0, c, r, d, tOut, out float tv, out Vector3 nv)) { tOut = tv; nOut = nv; pOut = p0; hit = true; }
            }
            return hit;
        }

        static bool FrontSide(in Tri tri, Vector3 centre, Vector3 normal, Vector3 d)
            => Vector3.Dot(normal, d) < -Eps && Vector3.Dot(tri.N, centre - tri.A) > -1e-4f;

        static bool SweepEdge(in Tri tri, Vector3 p0, Vector3 p1, Vector3 c, float r, Vector3 d, float limit, out float tHit, out Vector3 n, out Vector3 point)
        {
            tHit = 0f; n = default; point = default;
            Vector3 e = p1 - p0; float el2 = Vector3.Dot(e, e);
            Vector3 m = c - p0;
            Vector3 dd = d - e * (Vector3.Dot(d, e) / el2);
            Vector3 mm = m - e * (Vector3.Dot(m, e) / el2);
            float a = Vector3.Dot(dd, dd);
            if (a < 1e-9f) return false;
            float b = Vector3.Dot(mm, dd), cc = Vector3.Dot(mm, mm) - r * r;
            if (cc < 0f) return false;                              // started inside: depenetration's job
            float disc = b * b - a * cc;
            if (disc < 0f) return false;
            float t = (-b - MathF.Sqrt(disc)) / a;
            if (t < 0f || t > limit) return false;
            float u = Vector3.Dot(m + d * t, e) / el2;
            if (u < 0f || u > 1f) return false;
            point = p0 + e * u;
            Vector3 centre = c + d * t;
            n = Vector3.Normalize(centre - point);
            if (!FrontSide(tri, centre, n, d)) return false;
            tHit = t; return true;
        }

        static bool SweepPoint(in Tri tri, Vector3 p, Vector3 c, float r, Vector3 d, float limit, out float tHit, out Vector3 n)
        {
            tHit = 0f; n = default;
            Vector3 m = c - p;
            float b = Vector3.Dot(m, d), cc = Vector3.Dot(m, m) - r * r;
            if (cc < 0f || b > 0f) return false;
            float disc = b * b - cc;
            if (disc < 0f) return false;
            float t = -b - MathF.Sqrt(disc);
            if (t < 0f || t > limit) return false;
            Vector3 centre = c + d * t;
            n = Vector3.Normalize(centre - p);
            if (!FrontSide(tri, centre, n, d)) return false;
            tHit = t; return true;
        }

        static Vector3 ClosestPoint(in Tri t, Vector3 p)
        {
            Vector3 a = t.A, b = t.B, c = t.C, ab = b - a, ac = c - a, ap = p - a;
            float d1 = Vector3.Dot(ab, ap), d2 = Vector3.Dot(ac, ap);
            if (d1 <= 0f && d2 <= 0f) return a;
            Vector3 bp = p - b; float d3 = Vector3.Dot(ab, bp), d4 = Vector3.Dot(ac, bp);
            if (d3 >= 0f && d4 <= d3) return b;
            float vc = d1 * d4 - d3 * d2;
            if (vc <= 0f && d1 >= 0f && d3 <= 0f) return a + ab * (d1 / (d1 - d3));
            Vector3 cp = p - c; float d5 = Vector3.Dot(ab, cp), d6 = Vector3.Dot(ac, cp);
            if (d6 >= 0f && d5 <= d6) return c;
            float vb = d5 * d2 - d1 * d6;
            if (vb <= 0f && d2 >= 0f && d6 <= 0f) return a + ac * (d2 / (d2 - d6));
            float va = d3 * d6 - d5 * d4;
            if (va <= 0f && (d4 - d3) >= 0f && (d5 - d6) >= 0f) return b + (c - b) * ((d4 - d3) / ((d4 - d3) + (d5 - d6)));
            float denom = 1f / (va + vb + vc);
            return a + ab * (vb * denom) + ac * (vc * denom);
        }

        /// <summary>Overlap of a sphere with the front side of a triangle. push is the vector that moves the centre out.</summary>
        public static bool PenetrationDepth(in Tri t, Vector3 c, float r, out Vector3 push, out float depth)
        {
            push = default; depth = 0f;
            float s = Vector3.Dot(t.N, c - t.A);
            if (s < -r || s > r) return false;
            Vector3 q = ClosestPoint(t, c);
            Vector3 off = c - q; float dist = off.Length();
            if (s < 0f)                                   // centre is behind the face: push through to the front
            {
                if (!InsideFace(t, c - t.N * s)) return false;
                depth = r - s; push = t.N * depth; return true;
            }
            if (dist >= r) return false;
            Vector3 dir = dist > 1e-6f ? off / dist : t.N;
            depth = r - dist; push = dir * depth; return true;
        }
    }
}
