// MoveKit core. Target: .NET Standard 2.1, C# 9 (the Unity 6.3 level), System.Numerics vectors, Y up.
// Status: tested by tests/dotnet/MoveKit.Tests (dotnet run). Engine code adapts these four queries to its own physics.
// Integration: implement IMoveWorld on top of the engine's sphere cast, ray cast and overlap queries, then call
// CharacterSim.Step once per fixed tick. The position is the feet; the body is a vertical stack of spheres.
using System.Numerics;

namespace MoveKit
{
    public struct SweepHit
    {
        public float Distance;   // how far the sphere centre travelled before contact
        public Vector3 Normal;   // unit, pointing away from the surface
        public Vector3 Point;    // contact point on the surface
        public int Surface;      // 0 for static geometry, a platform id otherwise
    }

    public interface IMoveWorld
    {
        /// <summary>Sweeps a sphere along a unit direction. Starts that already overlap are not reported; use Penetration.</summary>
        bool SweepSphere(Vector3 centre, float radius, Vector3 direction, float distance, out SweepHit hit);

        /// <summary>Casts a thin ray and returns the true face normal. Sphere casts give edge normals on step corners.</summary>
        bool Ray(Vector3 origin, Vector3 direction, float distance, out SweepHit hit);

        /// <summary>Deepest overlap of a sphere with level geometry. push moves the centre out by the overlap depth.</summary>
        bool Penetration(Vector3 centre, float radius, out Vector3 push);

        /// <summary>Displacement of a world point attached to a surface during the tick that was just applied.</summary>
        Vector3 PlatformDelta(int surface, Vector3 point);

        /// <summary>True when the point is under water; surfaceY is the water height.</summary>
        bool Water(Vector3 point, out float surfaceY);

        /// <summary>True inside a climbable volume (ladder, vines); wallNormal points from the wall towards the climber.</summary>
        bool ClimbVolume(Vector3 point, out Vector3 wallNormal);
    }
}
