using UnityEngine;
using UnityEngine.AI;

/// <summary>
/// Runs after the player with a NavMeshAgent and plays a simple procedural run cycle.
/// Climbs ladders whenever the path crosses a NavMeshLink (off-mesh link).
/// Disabled automatically by EnemyRagdoll when the enemy dies.
/// </summary>
[RequireComponent(typeof(NavMeshAgent))]
public class EnemyChaser : MonoBehaviour
{
    public float runSpeed = 4f;
    public float stopDistance = 1.2f;
    public float repathInterval = 0.2f;

    [Header("Run cycle")]
    public float stepsPerMeter = 1.6f;
    public float legSwing = 45f;
    public float armSwing = 35f;
    public float kneeBend = 60f;

    [Header("Ladders")]
    public float climbSpeed = 2.2f;
    public float edgeWalkSpeed = 1.8f;
    public float ladderStandOff = 0.38f;   // distance from the ladder's centre line to the enemy's centre while climbing

    NavMeshAgent agent;
    Transform target;
    float nextRepath;
    float phase;

    // ladder state
    bool climbing, climbUp;
    int climbStage;
    readonly Vector3[] wp = new Vector3[4];   // start -> ladder column (start height) -> ladder column (end height) -> end
    float climbCycle;

    Animator animator;     // optional: Mixamo knight etc.
    Transform visualRoot;  // child model root for subtle natural body lean on turns
    float nextAttack;
    float baseRunSpeed;
    float flankSide;
    float gaitOffset;
    float currentLean;
    float prevYaw;

    Transform upperLegL, upperLegR, lowerLegL, lowerLegR, upperArmL, upperArmR, lowerArmL, lowerArmR;

    void Awake()
    {
        agent = GetComponent<NavMeshAgent>();
        agent.speed = runSpeed;
        agent.stoppingDistance = stopDistance;
        agent.acceleration = 7.5f;
        agent.angularSpeed = 200f;
        agent.autoBraking = true;
        agent.autoTraverseOffMeshLink = false;   // we animate the ladder climb ourselves

        animator = GetComponentInChildren<Animator>();
        if (animator != null && animator.runtimeAnimatorController != null)
        {
            animator.applyRootMotion = false;
            visualRoot = animator.transform;
        }
        else animator = null;
        prevYaw = transform.eulerAngles.y;

        upperLegL = Find("UpperLeg_L"); upperLegR = Find("UpperLeg_R");
        lowerLegL = Find("LowerLeg_L"); lowerLegR = Find("LowerLeg_R");
        upperArmL = Find("UpperArm_L"); upperArmR = Find("UpperArm_R");
        lowerArmL = Find("LowerArm_L"); lowerArmR = Find("LowerArm_R");
    }

    void Start()
    {
        var p = GameObject.FindGameObjectWithTag("Player");
        if (p) target = p.transform;
        agent.avoidancePriority = Random.Range(30, 70);
        baseRunSpeed = runSpeed * Random.Range(0.88f, 1.12f);
        runSpeed = baseRunSpeed;
        agent.speed = runSpeed;
        flankSide = Random.Range(-1f, 1f);
        gaitOffset = Random.Range(0f, Mathf.PI * 2f);
        // Stagger initial repath so enemies don't all turn in lockstep
        nextRepath = Time.time + Random.Range(0f, repathInterval);
    }

    void Update()
    {
        if (climbing) { UpdateClimb(); return; }
        if (agent.isOnNavMesh && agent.isOnOffMeshLink) { BeginClimb(); return; }

        if (target && agent.isOnNavMesh && Time.time >= nextRepath)
        {
            nextRepath = Time.time + repathInterval;
            Vector3 toEnemy = transform.position - target.position;
            toEnemy.y = 0f;
            float dist = toEnemy.magnitude;

            // Subtle personal flank offset at mid-range so enemies spread out naturally instead of single-file clumping
            Vector3 dest = target.position;
            if (dist > 3.5f)
            {
                Vector3 side = Vector3.Cross(Vector3.up, toEnemy / dist);
                float flankWeight = Mathf.Clamp01((dist - 3.5f) / 6.0f);
                dest += side * (flankSide * 1.8f * flankWeight);
            }
            agent.SetDestination(dest);
        }

        // Natural speed modulation: slight gait rhythm + slow down when turning sharp corners or closing in
        if (agent.isOnNavMesh)
        {
            float gaitWave = 1f + Mathf.Sin(Time.time * 2.2f + gaitOffset) * 0.06f;
            float turnSlowdown = 1f;
            Vector3 desired = agent.desiredVelocity; desired.y = 0f;
            if (desired.sqrMagnitude > 0.25f)
            {
                float angle = Vector3.Angle(transform.forward, desired);
                turnSlowdown = Mathf.Lerp(1f, 0.55f, Mathf.InverseLerp(25f, 110f, angle));
            }
            float closeSlowdown = 1f;
            if (target != null)
            {
                float dToPlayer = Vector3.Distance(transform.position, target.position);
                closeSlowdown = Mathf.Lerp(0.65f, 1f, Mathf.InverseLerp(stopDistance, stopDistance + 2.0f, dToPlayer));
            }
            agent.speed = baseRunSpeed * gaitWave * turnSlowdown * closeSlowdown;
        }

        // Subtle natural body lean into turns
        if (visualRoot != null && Time.deltaTime > 0.0001f)
        {
            float yaw = transform.eulerAngles.y;
            float yawRate = Mathf.DeltaAngle(prevYaw, yaw) / Time.deltaTime;
            prevYaw = yaw;
            float speedFactor = Mathf.Clamp01(agent.velocity.magnitude / Mathf.Max(0.5f, baseRunSpeed));
            float targetLean = Mathf.Clamp(-yawRate * 0.06f, -10f, 10f) * speedFactor;
            currentLean = Mathf.Lerp(currentLean, targetLean, 8f * Time.deltaTime);
            var e = visualRoot.localEulerAngles;
            visualRoot.localRotation = Quaternion.Euler(0f, e.y, currentLean);
        }

        // Smooth natural rotation toward player when close
        if (target && agent.remainingDistance <= stopDistance + 0.35f)
        {
            Vector3 d = target.position - transform.position; d.y = 0;
            if (d.sqrMagnitude > 0.01f)
                transform.rotation = Quaternion.Slerp(transform.rotation, Quaternion.LookRotation(d), 7.5f * Time.deltaTime);
        }

        Animate();
    }

    // ---------------- ladders ----------------
    void BeginClimb()
    {
        var d = agent.currentOffMeshLinkData;
        Vector3 start = transform.position;
        Vector3 end = d.endPos + Vector3.up * agent.baseOffset;
        climbUp = end.y > start.y;

        // the link runs from in front of the ladder to behind it; the ladder sits midway in between
        Vector3 ground = climbUp ? start : end, roof = climbUp ? end : start;
        Vector3 mid = new Vector3((ground.x + roof.x) * 0.5f, 0f, (ground.z + roof.z) * 0.5f);
        Vector3 front = new Vector3(ground.x - roof.x, 0f, ground.z - roof.z).normalized;
        var lz = LadderZone.Nearest(mid);                                   // exact ladder position and facing, when known
        if (lz != null) { mid = new Vector3(lz.ladderCenter.x, 0f, lz.ladderCenter.z); front = lz.outward; }
        Vector3 column = mid + front * ladderStandOff;                      // hug the ladder instead of floating in front of it

        wp[0] = start;
        wp[1] = new Vector3(column.x, start.y, column.z);
        wp[2] = new Vector3(column.x, end.y, column.z);
        wp[3] = end;
        climbFront = front;
        climbStage = 0;
        climbing = true;
    }

    Vector3 climbFront;

    void UpdateClimb()
    {
        bool vertical = climbStage == 1;
        Vector3 to = wp[climbStage + 1];
        float spd = vertical ? climbSpeed : edgeWalkSpeed;
        transform.position = Vector3.MoveTowards(transform.position, to, spd * Time.deltaTime);

        // face the ladder while on it, otherwise face where we are walking
        Vector3 look = vertical ? -climbFront : new Vector3(to.x - transform.position.x, 0f, to.z - transform.position.z);
        if (look.sqrMagnitude > 0.0004f)
            transform.rotation = Quaternion.Slerp(transform.rotation, Quaternion.LookRotation(look), 12f * Time.deltaTime);

        if (vertical) PoseClimb(); else Animate();

        if ((transform.position - to).sqrMagnitude < 0.0004f)
        {
            if (climbStage < 2) climbStage++;
            else { climbing = false; agent.CompleteOffMeshLink(); }
        }
    }

    void PoseClimb()
    {
        if (animator != null) { animator.speed = 0.5f; animator.SetFloat("Speed", 1f); return; }   // slow-motion run = climbing
        climbCycle += 5f * Time.deltaTime;
        float s = Mathf.Sin(climbCycle);
        Rot(upperArmL, -150f + s * 25f); Rot(upperArmR, -150f - s * 25f);
        Rot(lowerArmL, -20f);            Rot(lowerArmR, -20f);
        Rot(upperLegL, -s * 35f);        Rot(upperLegR, s * 35f);
        Rot(lowerLegL, Mathf.Max(0f, s) * 50f); Rot(lowerLegR, Mathf.Max(0f, -s) * 50f);
    }

    // ---------------- run cycle ----------------
    void DriveAnimator()
    {
        float v = agent.velocity.magnitude;
        animator.SetFloat("Speed", v, 0.18f, Time.deltaTime);
        // Match run animation playback speed to actual ground velocity to prevent foot sliding
        var st = animator.GetCurrentAnimatorStateInfo(0);
        if (st.IsName("Sword And Shield Run") && v > 0.15f)
            animator.speed = Mathf.Clamp(v / 3.6f, 0.45f, 1.35f);
        else
            animator.speed = 1f;

        bool close = false;
        if (target != null)
        {
            Vector3 d = target.position - transform.position; d.y = 0f;     // real distance, not the agent's path (which is empty right after spawning)
            close = d.magnitude <= stopDistance + 0.6f && v < 0.3f;
        }
        if (close && Time.time >= nextAttack)
        {
            animator.SetTrigger("Attack");
            nextAttack = Time.time + Random.Range(1.6f, 2.4f);
        }
    }

    void Animate()
    {
        if (animator != null) { DriveAnimator(); return; }
        float speed = agent.velocity.magnitude;
        if (speed > 0.1f) phase += speed * stepsPerMeter * Time.deltaTime * Mathf.PI * 2f;
        float amp = Mathf.Clamp01(speed / runSpeed);
        float s = Mathf.Sin(phase) * amp;
        float c = Mathf.Cos(phase) * amp;

        Rot(upperLegL, s * legSwing);
        Rot(upperLegR, -s * legSwing);
        Rot(lowerLegL, Mathf.Max(0f, -c) * kneeBend);   // knee bends backward only
        Rot(lowerLegR, Mathf.Max(0f, c) * kneeBend);
        Rot(upperArmL, -s * armSwing);
        Rot(upperArmR, s * armSwing);
        Rot(lowerArmL, -(0.4f + Mathf.Abs(s)) * armSwing * amp);   // elbows bent forward
        Rot(lowerArmR, -(0.4f + Mathf.Abs(s)) * armSwing * amp);
    }

    static void Rot(Transform t, float xAngle) { if (t) t.localRotation = Quaternion.Euler(xAngle, 0f, 0f); }

    Transform Find(string n)
    {
        foreach (var t in GetComponentsInChildren<Transform>(true)) if (t.name == n) return t;
        return null;
    }
}
