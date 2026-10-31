using UnityEngine;

/// <summary>
/// Put on every enemy bone. Detects bullets (Projectile) and forwards damage to EnemyRagdoll.
/// </summary>
public class EnemyHitbox : MonoBehaviour
{
    public float damageMultiplier = 1f;   // head = 3
    public float bulletDamage = 34f;
    public float hitImpulse = 6f;

    EnemyRagdoll owner;

    void Awake() { owner = GetComponentInParent<EnemyRagdoll>(); }

    void OnCollisionEnter(Collision c)
    {
        if (owner == null) return;
        var proj = c.collider.GetComponent<Projectile>();
        if (proj == null) return;

        Vector3 point = c.contactCount > 0 ? c.GetContact(0).point : transform.position;
        Vector3 dir = proj.transform.forward;   // bullet travel direction

        if (owner.IsDead)
        {
            // corpse: just push the bone that was hit
            var rb = GetComponent<Rigidbody>();
            if (rb) rb.AddForceAtPosition(dir * hitImpulse * 0.5f, point, ForceMode.Impulse);
        }
        else
        {
            owner.TakeDamage(bulletDamage * damageMultiplier, dir * hitImpulse, point);
        }
        Destroy(proj.gameObject);
    }
}
