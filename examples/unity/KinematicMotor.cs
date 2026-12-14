// Unity 6.3 LTS (6000.3), C# 9. Status: untested; API names checked against the 6000.3 scripting reference.
// Integration: a CapsuleCollider plus a Rigidbody with isKinematic on. Call Step from FixedUpdate with the desired displacement.
// This is collide-and-slide with depenetration, the part CharacterController does internally. Use it only when you need
// control over the response (custom gravity, orientation, platform rules). Otherwise prefer CharacterController.
using UnityEngine;

[RequireComponent(typeof(Rigidbody), typeof(CapsuleCollider))]
public sealed class KinematicMotor : MonoBehaviour
{
    [SerializeField] float skin = 0.02f, floorCos = 0.64f;       // 0.64 is cos(50 degrees)
    [SerializeField, Range(1, 8)] int iterations = 4;
    [SerializeField] LayerMask mask = ~0;

    Rigidbody body; CapsuleCollider capsule;
    readonly Collider[] overlaps = new Collider[8];

    void Awake()
    {
        body = GetComponent<Rigidbody>(); capsule = GetComponent<CapsuleCollider>();
        if (!body.isKinematic) throw new System.InvalidOperationException("KinematicMotor needs a kinematic Rigidbody");
        body.interpolation = RigidbodyInterpolation.Interpolate;     // smooth rendering between fixed ticks
    }

    void Capsule(Vector3 position, out Vector3 bottom, out Vector3 top, out float radius)
    {
        radius = capsule.radius * Mathf.Max(transform.lossyScale.x, transform.lossyScale.z);
        float half = Mathf.Max(capsule.height * transform.lossyScale.y * 0.5f, radius);
        Vector3 centre = position + transform.rotation * Vector3.Scale(capsule.center, transform.lossyScale);
        bottom = centre + Vector3.down * (half - radius); top = centre + Vector3.up * (half - radius);
    }

    /// <summary>Moves by displacement, sliding along surfaces. Returns true if the final contact was walkable ground.</summary>
    public bool Step(Vector3 displacement, ref Vector3 velocity)
    {
        Vector3 position = body.position; bool floor = false;
        for (int i = 0; i < iterations && displacement.sqrMagnitude > 1e-10f; i++)
        {
            float length = displacement.magnitude; Vector3 dir = displacement / length;
            Capsule(position, out Vector3 a, out Vector3 b, out float r);
            if (!Physics.CapsuleCast(a, b, r - skin, dir, out RaycastHit hit, length + skin, mask, QueryTriggerInteraction.Ignore)) { position += displacement; break; }
            float travel = Mathf.Max(0f, hit.distance - skin);
            position += dir * travel;
            floor |= hit.normal.y >= floorCos;
            displacement = Vector3.ProjectOnPlane(displacement - dir * travel, hit.normal);
            velocity = Vector3.ProjectOnPlane(velocity, hit.normal);
        }
        position = Depenetrate(position);
        body.MovePosition(position);
        return floor;
    }

    Vector3 Depenetrate(Vector3 position)
    {
        for (int pass = 0; pass < 3; pass++)
        {
            Capsule(position, out Vector3 a, out Vector3 b, out float r);
            int n = Physics.OverlapCapsuleNonAlloc(a, b, r, overlaps, mask, QueryTriggerInteraction.Ignore);
            bool moved = false;
            for (int i = 0; i < n; i++)
            {
                Collider other = overlaps[i];
                if (other == capsule) continue;
                if (Physics.ComputePenetration(capsule, position, transform.rotation, other, other.transform.position, other.transform.rotation, out Vector3 dir, out float dist))
                { position += dir * Mathf.Min(dist + skin * 0.5f, 0.1f); moved = true; }   // capped so one bad contact cannot teleport the body
            }
            if (!moved) break;
        }
        return position;
    }
}
