using UnityEngine;

/// <summary>
/// Receives the animation events baked into the Mixamo knight clips (PlayFootstep, DealDamage, DealKickDamage).
/// DealDamage / DealKickDamage fire on the hit frame of the attack animation and hurt the player if he is in reach.
/// </summary>
public class KnightAnimationEvents : MonoBehaviour
{
    [Tooltip("Optional footstep sounds, one is picked at random on every step.")]
    public AudioClip[] footsteps;
    public float footstepVolume = 0.35f;

    [Header("Attack")]
    public float slashDamage = 10f;
    public float kickDamage = 8f;
    public float reach = 2.6f;          // horizontal distance
    public float reachHeight = 2.2f;    // max height difference (e.g. knight on the roof, player below)

    EnemyRagdoll ragdoll;

    void Awake() { ragdoll = GetComponentInParent<EnemyRagdoll>(); }

    public void PlayFootstep()
    {
        if (footsteps == null || footsteps.Length == 0) return;
        var clip = footsteps[Random.Range(0, footsteps.Length)];
        if (clip != null) AudioSource.PlayClipAtPoint(clip, transform.position, footstepVolume);
    }

    public void DealDamage() { TryHit(slashDamage); }
    public void DealKickDamage() { TryHit(kickDamage); }

    void TryHit(float damage)
    {
        if (ragdoll != null && ragdoll.IsDead) return;
        var hp = PlayerHealth.Instance;
        if (hp == null) return;

        Vector3 to = hp.transform.position - transform.position;
        Vector3 flat = new Vector3(to.x, 0f, to.z);
        if (flat.magnitude > reach || Mathf.Abs(to.y) > reachHeight) return;

        Vector3 fwd = transform.forward; fwd.y = 0f;
        if (flat.sqrMagnitude > 0.01f && Vector3.Dot(fwd.normalized, flat.normalized) < 0.2f) return;   // must be roughly in front

        hp.TakeDamage(damage);
    }
}
