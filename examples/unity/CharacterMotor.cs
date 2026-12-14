// Unity 6.3 LTS (6000.3), C# 9. Status: untested (no editor was available); API names checked against the 6000.3 scripting reference.
// Integration: add to a GameObject with a CharacterController. Call SetMove, SetJumpHeld and PressJump from your input layer
// (Input System callbacks or legacy input) in Update; all movement runs in FixedUpdate so it is independent of frame rate.
// Timers are fixed-tick counts. The jump is designed from height and time to apex, solved for this tick rate.
using UnityEngine;

[RequireComponent(typeof(CharacterController))]
public sealed class CharacterMotor : MonoBehaviour
{
    [Header("Jump (designer numbers)")]
    [SerializeField] float jumpHeight = 1.2f, timeToApex = 0.4f, minJumpHeight = 0.4f, jumpCutSpeed = 2f, fallGravityMultiplier = 1.3f;
    [Header("Feel")]
    [SerializeField, Min(0)] int coyoteTicks = 6;
    [SerializeField, Min(0)] int bufferTicks = 7;
    [Header("Speed")]
    [SerializeField] float walkSpeed = 4f, sprintSpeed = 7f, crouchSpeed = 2f, groundAcceleration = 50f, groundDeceleration = 60f, airAcceleration = 12f;
    [Header("Body")]
    [SerializeField] float standHeight = 1.8f, crouchHeight = 1.0f, maxFallSpeed = 40f;
    [SerializeField] LayerMask ceilingMask = ~0;

    CharacterController controller;
    Vector3 velocity;                       // metres per second; Y is vertical
    float gravity, launchSpeed, jumpStartY;
    int coyote, buffer;
    bool jumpHeld, jumpActive, crouched, wasGrounded;
    Vector2 move;
    Transform platform; Vector3 platformLastPosition; Quaternion platformLastRotation;
    readonly Collider[] overlap = new Collider[4];

    void Awake()
    {
        controller = GetComponent<CharacterController>();
        // Fixed-step solution: apex lands exactly on tick n with height exactly jumpHeight (v -= g dt; y += v dt).
        float dt = Time.fixedDeltaTime;
        int n = Mathf.Max(2, Mathf.RoundToInt(timeToApex / dt));
        gravity = 2f * jumpHeight / (dt * dt * n * (n - 1));
        launchSpeed = gravity * n * dt;
    }

    public void SetMove(Vector2 axes) => move = Vector2.ClampMagnitude(axes, 1f);
    public void SetJumpHeld(bool held) => jumpHeld = held;
    public void PressJump() => buffer = bufferTicks + 1;     // consumed in FixedUpdate, so a press between ticks is never lost
    public bool Sprint { get; set; }
    public bool WantsCrouch { get; set; }

    void FixedUpdate()
    {
        float dt = Time.fixedDeltaTime;
        if (coyote > 0) coyote--;
        if (buffer > 0) buffer--;
        UpdateCrouch();
        CarryPlatform();

        bool grounded = controller.isGrounded;                   // result of the previous Move
        if (grounded && velocity.y < 0f) { velocity.y = -2f; jumpActive = false; }   // small push keeps contact on slopes
        if (wasGrounded && !grounded && !jumpActive) coyote = coyoteTicks;
        wasGrounded = grounded;

        Vector3 wish = transform.right * move.x + transform.forward * move.y;
        float cap = crouched ? crouchSpeed : (Sprint && move.y > 0.5f ? sprintSpeed : walkSpeed);
        Vector3 horizontal = new Vector3(velocity.x, 0f, velocity.z);
        if (grounded)
        {
            bool speeding = horizontal.magnitude > cap + 0.01f;
            float rate = (wish.sqrMagnitude > 1e-4f && !speeding) ? groundAcceleration : groundDeceleration;
            horizontal = Vector3.MoveTowards(horizontal, wish * cap, rate * dt);
        }
        else if (wish.sqrMagnitude > 1e-4f)
        {
            Vector3 dir = wish.normalized;                        // air control adds speed only up to the cap, so momentum above it is kept
            float airCap = cap * Mathf.Min(wish.magnitude, 1f);   // a half-pushed stick asks for half the speed, as on the ground
            float add = airCap - Vector3.Dot(horizontal, dir);
            if (add > 0f) horizontal += dir * Mathf.Min(airAcceleration * airCap * dt, add);
        }

        if (buffer > 0 && (grounded || coyote > 0))
        {
            velocity.y = launchSpeed; jumpActive = true; jumpStartY = transform.position.y;
            buffer = 0; coyote = 0; grounded = false;
        }
        if (jumpActive && velocity.y > 0f && !jumpHeld)          // released: keep just enough speed to reach the minimum height
        {
            float remaining = Mathf.Max(0f, minJumpHeight - (transform.position.y - jumpStartY)), half = gravity * dt * 0.5f;
            velocity.y = Mathf.Min(velocity.y, Mathf.Max(jumpCutSpeed, half + Mathf.Sqrt(half * half + 2f * gravity * remaining)));
        }
        if (!grounded) velocity.y = Mathf.Max(velocity.y - gravity * (velocity.y < 0f ? fallGravityMultiplier : 1f) * dt, -maxFallSpeed);

        velocity.x = horizontal.x; velocity.z = horizontal.z;
        controller.Move(velocity * dt);                           // Move takes a displacement, so scale by the step here and nowhere else
        if ((controller.collisionFlags & CollisionFlags.Above) != 0 && velocity.y > 0f) velocity.y = 0f;
    }

    void UpdateCrouch()
    {
        if (WantsCrouch) crouched = true;
        else if (crouched && CanStand()) crouched = false;
        float h = crouched ? crouchHeight : standHeight;
        controller.height = h; controller.center = new Vector3(0f, h * 0.5f, 0f);     // feet stay at the transform position
    }

    // Ceiling check: would the standing capsule overlap anything? Test the full standing volume, not just a ray.
    bool CanStand()
    {
        float r = controller.radius - 0.01f;
        Vector3 feet = transform.position;
        Vector3 a = feet + Vector3.up * (r + controller.skinWidth), b = feet + Vector3.up * (standHeight - r);
        int count = Physics.OverlapCapsuleNonAlloc(a, b, r, overlap, ceilingMask, QueryTriggerInteraction.Ignore);
        for (int i = 0; i < count; i++) if (overlap[i] != controller) return false;
        return true;
    }

    void OnControllerColliderHit(ControllerColliderHit hit)
    {
        if (hit.normal.y > 0.5f && hit.collider.attachedRigidbody == null || hit.collider.CompareTag("Platform")) platform = hit.collider.transform;
    }

    // Moving platform: apply the platform's own displacement (including rotation) before the character's move.
    void CarryPlatform()
    {
        if (platform == null) return;
        if (!controller.isGrounded) { velocity += (platform.position - platformLastPosition) / Time.fixedDeltaTime; platform = null; return; }
        Vector3 local = transform.position - platformLastPosition;
        Quaternion delta = platform.rotation * Quaternion.Inverse(platformLastRotation);
        Vector3 moved = platform.position + delta * local - transform.position;
        platformLastPosition = platform.position; platformLastRotation = platform.rotation;
        if (moved.sqrMagnitude > 0f) controller.Move(moved);
    }
}
