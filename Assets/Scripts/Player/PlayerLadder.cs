using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>
/// Ladder climbing for the Infima player. Stand in front of a ladder, look at it and hold W to climb,
/// S to climb down, Space to let go. Runs after Movement and PlayerJump so it can take over velocity.
/// </summary>
[DefaultExecutionOrder(200)]
[RequireComponent(typeof(Rigidbody))]
public class PlayerLadder : MonoBehaviour
{
    public float climbSpeed = 2.6f;
    public float topExitDistance = 0.9f;      // how far onto the roof you step when you reach the top
    [HideInInspector] public float testInput; // lets automated tests drive the climb (-1..1)

    public bool IsClimbing { get; private set; }

    Rigidbody rb;
    CapsuleCollider cap;
    PlayerJump jump;
    LadderZone offered, active;
    float offeredTime = -10f;
    float input;
    bool letGo;

    void Awake()
    {
        rb = GetComponent<Rigidbody>();
        cap = GetComponent<CapsuleCollider>();
        jump = GetComponent<PlayerJump>();
    }

    public void Offer(LadderZone z) { offered = z; offeredTime = Time.time; }
    public void Withdraw(LadderZone z) { if (offered == z) offered = null; }

    void Update()
    {
        input = 0f;
        var kb = Keyboard.current;
        if (kb != null)
        {
            if (kb.wKey.isPressed || kb.upArrowKey.isPressed) input += 1f;
            if (kb.sKey.isPressed || kb.downArrowKey.isPressed) input -= 1f;
            if (kb.spaceKey.wasPressedThisFrame) letGo = true;
        }
        if (testInput != 0f) input = testInput;
    }

    void FixedUpdate()
    {
        if (!IsClimbing)
        {
            bool inZone = offered != null && Time.time - offeredTime < 0.1f;
            if (inZone && !offered.isTop && input > 0.1f && FacingLadder(offered)) Begin(offered, false);
            else if (inZone && offered.isTop && input < -0.1f && FacingEdge(offered)) Begin(offered, true);   // S at the roof edge = climb down
            else { letGo = false; return; }
        }
        Climb();
    }

    bool FacingLadder(LadderZone z)
    {
        var cam = Camera.main;
        Vector3 f = cam != null ? cam.transform.forward : transform.forward;
        f.y = 0f;
        if (f.sqrMagnitude < 0.001f) return false;
        return Vector3.Dot(f.normalized, -z.outward) > 0.35f;
    }

    bool FacingEdge(LadderZone z)
    {
        var cam = Camera.main;
        Vector3 f = cam != null ? cam.transform.forward : transform.forward;
        f.y = 0f;
        if (f.sqrMagnitude < 0.001f) return false;
        return Vector3.Dot(f.normalized, z.outward) > 0.35f;   // looking out over the edge
    }

    float StandOff(LadderZone z) { return z.halfDepth + cap.radius * Mathf.Max(transform.lossyScale.x, transform.lossyScale.z) + 0.1f; }

    void Begin(LadderZone z, bool fromTop)
    {
        active = z;
        if (fromTop)
        {
            Vector3 hold = z.ladderCenter + z.outward * StandOff(z);
            rb.position = new Vector3(hold.x, z.topY - 0.35f, hold.z);   // hang over the edge onto the ladder
        }
        IsClimbing = true;
        letGo = false;
        if (jump != null) jump.Suspended = true;
        rb.useGravity = false;
    }

    void End(bool onRoof)
    {
        IsClimbing = false;
        active = null;
        letGo = false;
        rb.useGravity = true;
        if (jump != null) { jump.Suspended = false; jump.ResetVertical(); }
        rb.linearVelocity = Vector3.zero;
    }

    void Climb()
    {
        if (letGo) { End(false); return; }

        Vector3 hold = active.ladderCenter + active.outward * StandOff(active);   // keep the body against the ladder
        Vector3 p = rb.position;
        p.x = hold.x; p.z = hold.z;

        if (p.y >= active.topY - 0.15f && input > 0.1f)
        {
            // reached the top: step onto the roof
            Vector3 roof = active.ladderCenter - active.outward * topExitDistance;
            rb.position = new Vector3(roof.x, active.topY + 0.05f, roof.z);
            End(true);
            return;
        }
        if (p.y <= active.baseY + 0.02f && input < -0.1f)
        {
            rb.position = new Vector3(hold.x, active.baseY + 0.03f, hold.z);
            End(false);
            return;
        }

        rb.position = p;
        rb.linearVelocity = new Vector3(0f, input * climbSpeed, 0f);
    }
}
