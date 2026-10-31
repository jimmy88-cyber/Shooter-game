using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>
/// Adds jumping to the Infima player (Rigidbody + Movement) without touching Movement.cs.
/// Movement resets the vertical velocity to 0 every FixedUpdate, so this component runs right
/// after it and re-applies its own vertical velocity.
/// </summary>
[DefaultExecutionOrder(100)]
[RequireComponent(typeof(Rigidbody), typeof(CapsuleCollider))]
public class PlayerJump : MonoBehaviour
{
    public Key jumpKey = Key.Space;
    public float jumpHeight = 1.3f;       // metres
    public float coyoteTime = 0.1f;       // can still jump just after walking off a ledge
    public float jumpBuffer = 0.12f;      // jump pressed slightly before landing still counts

    Rigidbody rb;
    CapsuleCollider capsule;
    readonly RaycastHit[] hits = new RaycastHit[8];

    float verticalVelocity;
    float lastGroundedTime = -10f;
    float lastJumpPressTime = -10f;

    public bool IsGrounded { get; private set; }
    public bool Suspended;                       // set by PlayerLadder while climbing
    public void ResetVertical() { verticalVelocity = 0f; }

    void Awake()
    {
        rb = GetComponent<Rigidbody>();
        capsule = GetComponent<CapsuleCollider>();
    }

    void Update()
    {
        var kb = Keyboard.current;
        if (kb != null && kb[jumpKey].wasPressedThisFrame) RequestJump();
    }

    public void RequestJump() { lastJumpPressTime = Time.time; }

    void FixedUpdate()
    {
        if (Suspended) { verticalVelocity = 0f; IsGrounded = false; lastGroundedTime = -10f; return; }
        IsGrounded = CheckGround();
        if (IsGrounded) lastGroundedTime = Time.time;

        // standing on something: no downward speed accumulates
        if (IsGrounded && verticalVelocity <= 0f) verticalVelocity = 0f;

        bool canJump = Time.time - lastGroundedTime <= coyoteTime && verticalVelocity <= 0.01f;
        bool wantsJump = Time.time - lastJumpPressTime <= jumpBuffer;
        if (canJump && wantsJump)
        {
            verticalVelocity = Mathf.Sqrt(2f * -Physics.gravity.y * jumpHeight);
            lastJumpPressTime = -10f;
            lastGroundedTime = -10f;
            IsGrounded = false;
        }

        // overwrite the 0 that Movement just wrote
        var v = rb.linearVelocity;
        rb.linearVelocity = new Vector3(v.x, verticalVelocity, v.z);

        // physics adds gravity during this step; mirror it so our value stays correct next step
        if (rb.useGravity) verticalVelocity += Physics.gravity.y * Time.fixedDeltaTime;
    }

    bool CheckGround()
    {
        float radius = capsule.radius * Mathf.Max(transform.lossyScale.x, transform.lossyScale.z) * 0.9f;
        Vector3 origin = capsule.bounds.center;
        float dist = capsule.bounds.extents.y - radius + 0.12f;
        int n = Physics.SphereCastNonAlloc(origin, radius, Vector3.down, hits, dist, ~0, QueryTriggerInteraction.Ignore);
        for (int i = 0; i < n; i++)
        {
            var c = hits[i].collider;
            if (c == null || c.transform.IsChildOf(transform)) continue;
            if (hits[i].normal.y < 0.5f) continue;          // too steep to stand on
            return true;
        }
        return false;
    }
}
